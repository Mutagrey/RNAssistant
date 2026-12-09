using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static ToolRunResult WriteSharedHtmlFixture(OfficeToolExecutor executor, ChatSession session, string content)
        {
            try
            {
                executor.MutateLocalResources(session, "html.source.write", new Dictionary<string, object> { ["path"] = "index.html" },
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", content, true));
                return new ToolRunResult { Success = true };
            }
            catch (Exception ex) { return new ToolRunResult { Success = false, Message = ex.Message }; }
        }

        private static void SharedHtmlExplicitTargetsAcrossAgents()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var owner = HtmlFixtureOwner(executor);
                var links = new ArtifactWorkingSetService(owner, executor.ResourceMutations);
                var catalog = executor.GetControllerTools().ToList();
                var settings = new AppSettings { AutoConfirmToolActions = true };
                var author = NewSession(adapter);
                var reader = NewSession(adapter); reader.DocumentAuthorityId = author.DocumentAuthorityId;
                Action<ChatSession, ToolInvocation> run = (chat, command) => {
                    var result = executor.ExecuteManual(command, catalog, settings, false, true, chat);
                    AssertTrue(result.Success, command.ToolId + ": " + result.Message);
                };
                run(author, Command("html.workspace.create", "title", "Chess"));
                reader.DocumentAuthorityId = author.DocumentAuthorityId;
                var scope = "document:" + reader.DocumentAuthorityId;
                IConversationStore chats = new ConversationJournal(FixturePaths.Value, scope);
                var original = author.Artifacts.Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                var workspace = HtmlWorkspaceTargets.Workspace(owner, author, original);
                Func<string, string> target = path => "HTML file: " + path + " in " + workspace;
                Func<string, string> read = path => executor.ResourceGateway.ReadWhole(reader,
                    executor.ResourceGateway.ResolveIntentTarget(reader, target(path), true).Reference, "source").Result.Text;
                run(author, Command("core.write", "target", target("index.html"), "content", "<main>shared</main>"));
                run(author, Command("core.write", "target", target("style.css"), "content", "body{color:red;}"));
                AssertTrue(string.IsNullOrEmpty(author.ActiveHtmlArtifactId), "model creation never selects the author's UI");
                AssertTrue(executor.ResourceGateway.Find(reader, "index.html", "html").Items.Any(item => item.Target.Contains(workspace)),
                    "another agent discovers the shared current source without linking: " + JsonConvert.SerializeObject(executor.ResourceGateway.Find(reader, "index.html", "html")));
                var firstMember = executor.ResourceGateway.ResolveIntentTarget(reader, target("index.html"), true).Descriptor;
                AssertEqual("<main>shared</main>", read("index.html"), "unselected reader reads the current file");
                run(reader, Command("html.workspace.create", "title", "Other"));
                var other = reader.Artifacts.Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                var otherTarget = HtmlWorkspaceTargets.Workspace(owner, reader, other);
                run(reader, Command("core.write", "target", "HTML file: index.html in " + otherTarget, "content", "<main>local</main>"));
                var otherHead = owner.CurrentSnapshot(reader, HtmlWorkspaceIdentity.Identity(reader, HtmlWorkspaceIdentity.LogicalId(other.Id)));
                links.Change(reader, LinkRequest(reader, otherHead.Uri, false), chat => chats.Commit(chat, new ConversationCommit()));
                var selection = reader.ActiveHtmlArtifactId;
                RuntimeThrows<ResourceRequestException>(() => executor.ResourceGateway.ResolveIntentTarget(reader, "HTML file: index.html", true));
                var pending = PrepareVbaNative(executor, reader, Command("core.patch", "targets",
                    PatchTargets(PatchSection(target("index.html"), EditSet(Edit("shared", "edited"))))));
                AssertEqual(ToolExecutionOutcome.AwaitingConfirmation, pending.Record.Outcome, "shared source prepares without selecting it");
                run(author, Command("core.write", "target", target("style.css"), "content", "body{color:green;}"));
                var confirmed = ConfirmVbaNative(pending);
                AssertEqual(ToolExecutionOutcome.Ok, confirmed.Outcome, "sibling changes survive a prepared edit: " + confirmed.Message + " " + confirmed.Result?.DataJson);
                AssertEqual("body{color:green;}", read("style.css"), "latest aggregate preserves the other agent's CSS");
                AssertEqual("<main>edited</main>", read("index.html"), "shared source was changed");
                AssertEqual(selection, reader.ActiveHtmlArtifactId, "writing another workspace never changes selected UI");
                AssertEqual("<main>local</main>", reader.HtmlWorkspace.Files.Single().Content, "selected editor projection remains intact");
                var stale = PrepareVbaNative(executor, reader, Command("core.patch", "targets",
                    PatchTargets(PatchSection(target("index.html"), EditSet(Edit("edited", "stale"))))));
                run(author, Command("core.write", "target", target("index.html"), "content", "<main>newer</main>"));
                run(author, Command("core.write", "target", target("index.html"), "content", "<main>edited</main>"));
                var rejected = ConfirmVbaNative(stale);
                AssertEqual(ToolExecutionOutcome.Error, rejected.Outcome, "same-file ABA conflicts");
                AssertTrue(!rejected.MayHaveDispatched, "conflict happens before dispatch");
                AssertEqual("<main>shared</main>", executor.ResourceGateway.ReadWhole(reader,
                    executor.ResourceGateway.ResolveIntentTarget(reader, firstMember.SnapshotTarget).Reference, "source").Result.Text,
                    "historical target remains exact");
                var historical = PrepareVbaNative(executor, reader, Command("core.write", "target", firstMember.SnapshotTarget, "content", "bad")).Record;
                AssertEqual(ToolExecutionOutcome.Error, historical.Outcome, "history is never a mutation target");
                var foreign = NewSession(adapter); foreign.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                RuntimeThrows<ResourceRequestException>(() => executor.ResourceGateway.ResolveIntentTarget(foreign, target("index.html"), true));
                chats.Commit(reader, new ConversationCommit());
                chats = new ConversationJournal(FixturePaths.Value, scope);
                reader = chats.Load(reader.Id);
                AssertEqual("<main>edited</main>", read("index.html"), "stable target survives restart without changing selection");
                run(reader, Command("html.data.write", "workspace", workspace, "name", "rows", "json", "{\"value\":1}"));
                run(reader, Command("html.data.bind", "workspace", workspace, "name", "markup",
                    "target", executor.ResourceGateway.ResolveIntentTarget(reader, target("index.html"), true).Descriptor.CurrentTarget, "view", "source", "policy", "head"));
                run(reader, Command("html.data.freeze", "workspace", workspace, "name", "markup"));
                var boundRoot = executor.ResourceGateway.ResolveIntentTarget(reader, workspace, true).Reference;
                var boundBody = JsonConvert.DeserializeObject<HtmlWorkspaceSnapshot>(owner.Read(ConversationMetadata.From(reader), boundRoot).InlineText);
                AssertEqual("exact", boundBody.DataSources.Single(item => item.Name == "markup").Binding.Policy, "freeze uses explicit workspace");
                run(reader, Command("html.assets.publish", "workspace", workspace, "id", "chess-assets", "version", "1.0.0",
                    "title", "Chess assets", "description", "Shared chess source", "files", new JArray("index.html")));
                run(author, Command("html.assets.list", "query", "chess-assets"));
                run(author, Command("html.workspace.create", "title", "Imported"));
                var imported = author.Artifacts.Last(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                var importTarget = HtmlWorkspaceTargets.Workspace(owner, author, imported);
                run(author, Command("html.assets.import", "workspace", importTarget, "id", "chess-assets", "version", "1.0.0"));
                AssertEqual("<main>edited</main>", executor.ResourceGateway.ReadWhole(author,
                    executor.ResourceGateway.ResolveIntentTarget(author, "HTML file: index.html in " + importTarget, true).Reference, "source").Result.Text,
                    "assets import uses its explicit workspace");
                AssertEqual(selection, reader.ActiveHtmlArtifactId, "data and asset publication preserve UI selection");
                var creating = PrepareVbaNative(executor, reader, Command("core.write", "target", target("race.js"), "content", "old"));
                run(author, Command("core.write", "target", target("race.js"), "content", "new"));
                var createConflict = ConfirmVbaNative(creating);
                AssertTrue(createConflict.Outcome == ToolExecutionOutcome.Error && !createConflict.MayHaveDispatched, "concurrent creation fails before dispatch");
                var deleting = PrepareVbaNative(executor, reader, Command("resources.delete", "target", target("race.js")));
                run(author, Command("core.write", "target", target("style.css"), "content", "body{color:blue;}"));
                AssertEqual(ToolExecutionOutcome.Ok, ConfirmVbaNative(deleting).Outcome, "delete preserves sibling edits");
                var missingWorkspace = executor.ExecuteManual(Command("html.data.write", "name", "bad", "json", "{}"), catalog, settings, false, true, reader);
                AssertTrue(!missingWorkspace.Success, "data mutation cannot infer the selected workspace");
                var selectedHead = executor.ResourceGateway.ResolveIntentTarget(reader, workspace, true).Reference;
                links.Change(reader, LinkRequest(reader, selectedHead.Uri, false), chat => chats.Commit(chat, new ConversationCommit()));
                run(author, Command("core.write", "target", target("index.html"), "content", "<main>from another agent</main>"));
                var latest = executor.ResourceGateway.ResolveIntentTarget(reader, workspace, true).Reference;
                AssertTrue(!reader.Artifacts.Any(item => ChatResourceUri.CreateArtifactRevision(reader, item).Uri == latest.Uri),
                    "reader has not linked the other agent's new snapshot");
                HtmlWorkspaceEditorResourceService.RefreshSelected(reader, owner);
                AssertEqual("<main>from another agent</main>", reader.HtmlWorkspace.Files.Single(item => item.Path == "index.html").Content,
                    "selected view refreshes a publication absent from this chat's artifact list");
            });
        }

        private static SavedVersionRecord SaveHtmlCheckpoint(DocumentArtifactStore store, ChatSession chat, string operation)
        {
            var owner = ConversationMetadata.From(chat); var logical = HtmlWorkspaceIdentity.LogicalId(chat.ActiveHtmlArtifactId);
            return store.SaveHtmlVersion(owner, logical, store.HtmlVersionState(owner, logical).StateRevision,
                store.CurrentHtmlSnapshot(owner, logical).Uri, operation, new SavedVersionActor { Kind = SavedVersionActorKind.User }).Version;
        }

        private static void SharedHtmlSavedHistoryFollowsDocument()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) => {
                var paths = FixturePaths.Value; var registry = new DocumentAuthorityRegistry(paths);
                var owner = HtmlFixtureOwner(executor);
                var links = new ArtifactWorkingSetService(owner, executor.ResourceMutations);
                var catalog = new ArtifactCatalogService(registry, owner, links, executor.ResourceAuthority.Store, executor.Payloads);
                var author = NewSession(adapter);
                author.DocumentAuthorityId = registry.Resolve("word", "source", System.IO.Path.Combine(paths.Root, "source.docx")).Id;
                AssertTrue(WriteSharedHtmlFixture(executor, author, "<h1>first</h1>").Success, "initial publication");
                var first = SaveHtmlCheckpoint(owner, author, "first");
                var reader = NewSession(adapter);
                reader.DocumentAuthorityId = registry.Resolve("word", "reader", System.IO.Path.Combine(paths.Root, "reader.docx")).Id;
                var metadata = catalog.SourceMetadata(ConversationMetadata.From(reader), author.DocumentAuthorityId);
                var service = new DocumentHtmlVersionService(paths, owner);
                var target = service.Resolve(metadata, new BrowserResolveRequest {
                    OwnerScope = new BrowserOwnerScope { Kind = BrowserOwnerKind.Document, ScopeId = author.DocumentAuthorityId, ChatId = reader.Id },
                    Locator = BrowserLocalLocator.ForResource(HtmlWorkspaceIdentity.LogicalId(author.ActiveHtmlArtifactId), first.VersionId) }).Target;
                var request = new BrowserVersionRequest { Target = target, Limit = 50 };
                AssertEqual(1, service.Versions(metadata, request).Items.Count, "exact saved entry readable from another document without replay");
                var writer = NewSession(adapter); writer.DocumentAuthorityId = author.DocumentAuthorityId;
                IConversationStore chats = new ConversationJournal(paths, "document:" + writer.DocumentAuthorityId);
                links.Change(writer, LinkRequest(writer, first.ContentReference.Uri, false),
                    chat => chats.Commit(chat, new ConversationCommit()));
                for (var i = 2; i <= 51; i++) {
                    AssertTrue(WriteSharedHtmlFixture(executor, writer, "<h1>version " + i + "</h1>").Success, "publication " + i);
                    SaveHtmlCheckpoint(owner, writer, "checkpoint-" + i);
                }
                var page = service.Versions(metadata, request);
                AssertEqual(50, page.Items.Count, "bounded checkpoint metadata page");
                AssertTrue(page.Items[0].Current && page.Items[0].Ordinal == 51, "current exact checkpoint is labelled");
                request.Cursor = page.Cursor;
                AssertEqual(first.VersionId, service.Versions(metadata, request).Items.Single().VersionId, "old saved entry remains addressable");
                AssertTrue(WriteSharedHtmlFixture(executor, writer, "<h1>automatic head</h1>").Success, "automatic publication");
                AssertEqual(1, service.Versions(metadata, request).Items.Count, "technical revision does not change checkpoint cursor");
                SaveHtmlCheckpoint(owner, writer, "checkpoint-52");
                SavedFailure(() => service.Versions(metadata, request), "version_state_changed");
                request.Cursor = null; page = service.Versions(metadata, request); request.Cursor = page.Cursor;
                AssertEqual(2, service.Versions(metadata, request).Items.Count, "restarting sees the new checkpoint");
                AssertEqual(first.ContentReference.Uri, target.ResourceUri, "history never retargets the displayed snapshot");
                AssertTrue(reader.Artifacts.Count == 0 && reader.ActiveHtmlArtifactId == null, "metadata read never attaches content or changes selection");
                target.OwnerScope.ScopeId = reader.DocumentAuthorityId;
                RuntimeThrows<InvalidOperationException>(() => service.Versions(metadata, request));
                RuntimeThrows<InvalidOperationException>(() => catalog.SourceMetadata(ConversationMetadata.From(reader), "missing-document"));
            });
        }

        private static void SharedHtmlMetadataPagesPreserveDescriptors()
        {
            WithTempPaths(paths =>
            {
                var snapshot = new HtmlWorkspaceSnapshot { Id = "paging", ActiveFileId = "b" };
                snapshot.Files.Add(new HtmlWorkspaceFile { Id = "a", Path = "a.js", Content = "Привет 😀" });
                snapshot.Files.Add(new HtmlWorkspaceFile { Id = "b", Path = "b.js", Content = "active" });
                snapshot.Files.Add(new HtmlWorkspaceFile { Id = "c", Path = "empty.js", Content = "" });
                snapshot.DataSources.Add(new HtmlWorkspaceDataSource { Id = "rows", Name = "Rows",
                    Binding = new HtmlWorkspaceDataBinding { Resource = new ResourceRef("rna://catalog/skills/test/body", "r1"),
                        Policy = "exact", View = "text", ViewPath = "$" } });
                var artifact = new ChatArtifact { Id = "paging", Kind = ChatArtifactKinds.HtmlWorkspace,
                    Revision = 1, InlineText = JsonConvert.SerializeObject(snapshot) };
                var session = new ChatSession { ActiveHtmlArtifactId = artifact.Id,
                    Artifacts = new List<ChatArtifact> { artifact } };
                var catalog = new ChatHtmlResourceCatalog(null, new ChatBlobStore(paths));
                var expected = catalog.DescribeMembers(session, artifact)
                    .OrderByDescending(item => item.Metadata["active"] == "true")
                    .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase).ToList();
                var revision = ResourceReadCursor.CollectionRevision(expected, "source:0");
                var binding = ResourceReadCursor.ListBinding(ChatArtifactResourceProvider.ProviderName, null);
                var first = catalog.List(session, null, null, 1, "source");
                AssertEqual("b.js", first.Items.Single().Title, "active file remains first");
                var page = first;
                for (var index = 0; index < expected.Count; index++)
                {
                    AssertEqual(expected.Count, page.Total, "each page reports the whole collection");
                    AssertEqual(ResourceReadCursor.CreateRevisionBound(index, revision, binding), page.Cursor,
                        "cursor identity is byte-for-byte identical to complete metadata");
                    AssertTrue(JToken.DeepEquals(JObject.FromObject(expected[index]), JObject.FromObject(page.Items.Single())),
                        "paged descriptors preserve UTF-8 byte lengths, content hashes, raw capability and binding metadata");
                    if (index + 1 < expected.Count) page = catalog.List(session, null, page.NextCursor, 1, "source");
                }
                AssertTrue(page.NextCursor == null && !page.Truncated, "last page ends the collection");
                snapshot.Files[2].Content = "changed outside the returned page";
                artifact.InlineText = JsonConvert.SerializeObject(snapshot);
                ResourceRequestException changed = null;
                try { catalog.List(session, null, first.NextCursor, 1, "source"); }
                catch (ResourceRequestException ex) { changed = ex; }
                AssertEqual("resource_revision_changed", changed?.ErrorCode,
                    "unreturned member metadata still invalidates continuation");
            });
        }

        private static void SharedHtmlTextDiscoveryViews()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var owner = HtmlFixtureOwner(executor);
                var links = new ArtifactWorkingSetService(owner, executor.ResourceMutations);
                var catalog = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var a = NewSession(adapter);
                var html = "<!--" + new string('x', 145000) + "--><main>late-html-marker</main>";
                AssertTrue(WriteSharedHtmlFixture(executor, a, html).Success, "long HTML published");
                AssertTrue(executor.ExecuteManual(Command(HtmlWorkspaceToolCatalog.WriteDataToolId, "workspace", HtmlWorkspaceTargets.Workspace(owner, a, a.Artifacts.Last()), "name", "sales", "json", "{\"secret\":\"bound-value-only\"}"),
                    catalog, new AppSettings(), false, false, a).Success, "bound JSON published");
                HtmlWorkspaceEditorResourceService.RefreshSelected(a, owner);
                var parent = ChatResourceUri.CreateArtifactRevision(a, a.Artifacts.Single(item => item.Id == a.ActiveHtmlArtifactId));
                var b = NewSession(adapter); b.DocumentAuthorityId = a.DocumentAuthorityId;
                IConversationStore chats = new ConversationJournal(paths, "document:" + b.DocumentAuthorityId);
                links.Change(b, LinkRequest(b, parent.Uri, false), chat => chats.Commit(chat, new ConversationCommit()));
                var provider = new ChatArtifactResourceProvider(payloads: executor.Payloads, documentArtifacts: owner);
                var authority = executor.ResourceAuthority.Store;
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(b.DocumentAuthorityId));
                var memberDescriptor = provider.List(b, ChatHtmlResourceCatalog.FileKind, null, 20).Items.Single();
                var beforeHead = Newtonsoft.Json.JsonConvert.SerializeObject(authority.GetHead(scope, memberDescriptor.Reference.Identity));
                var beforeGeneration = authority.Capture(scope).Generation;
                var found = provider.Search(b, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600);
                AssertEqual(beforeGeneration, authority.Capture(scope).Generation, "text search does not publish authority changes");
                var match = found.Matches.Single();
                AssertTrue(match.MatchOffset > 128000 && !found.ScanTruncated && found.UnavailableResources == 0, "shared HTML search reaches late source content");
                AssertEqual(ResourceRepresentations.Source, match.Representation, "file search remains source-code search");
                AssertEqual(null, match.SectionTitle, "HTML source is not parsed as Markdown or executed");
                var read = provider.Read(b, new ResourceReadRequest { Reference = match.Reference, Representation = ResourceRepresentations.Source,
                    Cursor = ResourceReadCursor.CreateImmutable(match.SnippetOffset, ResourceReadCursor.ReadBinding(match.Reference.Uri, ResourceRepresentations.Source)), MaxChars = match.Snippet.Length });
                AssertEqual(match.Snippet, read.Result.Text, "member snippet round-trips to exact source read");
                var gateway = new ResourceGatewayService(new[] { provider });
                AssertEqual("html", gateway.Find(b, "late-html-marker", "html").Items.Single().Scope, "document-owned member remains in model HTML scope");
                var data = provider.List(b, ChatHtmlResourceCatalog.DataKind, null, 20).Items.Single();
                var binding = provider.Read(b, new ResourceReadRequest { Reference = data.Reference, MaxChars = 2000 }).Result.Text;
                var bindingMatch = provider.Search(b, "view", ChatHtmlResourceCatalog.DataKind, 20, 600).Matches.Single();
                AssertEqual(binding.Substring(bindingMatch.SnippetOffset, bindingMatch.Snippet.Length), bindingMatch.Snippet, "data member search indexes the binding JSON");
                AssertEqual(0, provider.Search(b, "bound-value-only", ChatHtmlResourceCatalog.DataKind, 20, 600).Matches.Count, "search never dereferences bound data as member content");
                var memberKey = ResourceUri.Parse(match.Reference.Uri).Segments[7];
                var view = executor.ResourceAuthority.Revisions.GetView(scope, parent, "artifact-member-text-index-v1:member/file/" + memberKey);
                AssertEqual(parent.Uri, view.Reference.Uri, "member index is retained under its published parent");
                AssertTrue(view.Coverage.Kind == ResourceCoverageKinds.CharacterRange && view.Coverage.Path == "member/file/" + memberKey,
                    "member index cannot claim whole-parent coverage");
                AssertEqual(beforeHead, Newtonsoft.Json.JsonConvert.SerializeObject(authority.GetHead(scope, match.Reference.Identity)), "search leaves the existing authority head unchanged");
                System.IO.File.Delete(executor.Payloads.PathFor(view.Payload.Sha256));
                AssertEqual(1, provider.Search(b, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count, "missing member manifest is regenerated from exact aggregate");
                var partPath = executor.Payloads.PathFor(view.Parts[0].Sha256);
                var originalPart = System.IO.File.ReadAllBytes(partPath);
                System.IO.File.WriteAllText(partPath, "corrupt member part");
                var corrupt = provider.Search(b, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600);
                AssertTrue(corrupt.Matches.Count == 0 && corrupt.UnavailableResources == 1,
                    "a corrupt retained part makes the member unavailable");
                AssertEqual("corrupt member part", System.IO.File.ReadAllText(partPath), "CAS preserves the conflicting bytes");
                System.IO.File.WriteAllBytes(partPath, originalPart);
                var gc = JournalCasService(paths, StorageProtector.None).Collect();
                AssertTrue(gc.Completed && gc.Health.MissingBlobCount == 0, "parent retains derived member bytes through GC");
                var reopened = new ResourceJournal(paths);
                provider = new ChatArtifactResourceProvider(payloads: executor.Payloads,
                    documentArtifacts: new DocumentArtifactStore(reopened, reopened, executor.Payloads));
                AssertEqual(1, provider.Search(b, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count, "member index survives owner restart");
                AssertTrue(WriteSharedHtmlFixture(executor, b, "<main>replacement</main>").Success, "new HTML revision published");
                AssertEqual(0, provider.Search(b, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count, "current member search excludes the old index");
                var stale = provider.Search(a, "late-html-marker", ChatHtmlResourceCatalog.FileKind, 20, 600);
                AssertTrue(stale.UnavailableResources == 0 && stale.Matches.Count == 0, "discovery follows shared publication regardless of stale selection");
                AssertEqual(html.Substring(0, 1000), provider.Read(a, new ResourceReadRequest { Reference = match.Reference, MaxChars = 1000 }).Result.Text,
                    "historical member reads stay exact");
                var current = b.Artifacts.Single(item => item.Id == b.ActiveHtmlArtifactId);
                System.IO.File.Delete(executor.Payloads.PathFor(current.ContentSha256));
                found = provider.Search(b, "replacement", ChatHtmlResourceCatalog.FileKind, 20, 600);
                AssertTrue(found.UnavailableResources == 1 && found.Matches.Count == 0, "member search cannot conceal missing parent bytes");
            });
        }

        private static void SharedHtmlTextDiscoveryDrift()
        {
            foreach (var scenario in new[] { "selection", "generation", "unavailable" })
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                AssertTrue(WriteSharedHtmlFixture(executor, session, "<main>needle</main>").Success, "HTML race fixture published");
                var selected = session.ActiveHtmlArtifactId;
                var authority = executor.ResourceAuthority.Store;
                var counted = new DiscoveryPageStore(authority, executor.ResourceAuthority.Revisions);
                counted.ViewRegistered = view =>
                {
                    if (!view.View.StartsWith("artifact-member-text-index-v1:")) return;
                    counted.ViewRegistered = null;
                    if (scenario == "selection") { session.ActiveHtmlArtifactId = null; return; }
                    if (scenario == "unavailable") throw new System.IO.IOException("Injected member index registration failure.");
                    var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId));
                    var before = authority.Capture(scope);
                    var identity = new ResourceIdentity(ResourceUri.Create("state", scope.Kind, scope.Id, "test-html-index-drift"));
                    authority.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                        new[] { new ResourceHeadChange(identity, null, ResourceHeadState.Unknown(identity, before.Generation + 1, "test-drift")) }, AuthorityCommitReason.DerivedPublication));
                };
                var provider = new ChatArtifactResourceProvider(payloads: executor.Payloads,
                    documentArtifacts: new DocumentArtifactStore(counted, counted, executor.Payloads));
                if (scenario == "unavailable")
                {
                    var partial = provider.Search(session, "needle", null, 20, 600);
                    AssertTrue(partial.UnavailableResources == 1 && partial.Matches.Count == 0, "combined resource search preserves member index failure");
                }
                else
                {
                    if (scenario == "selection")
                    {
                        AssertEqual(1, provider.Search(session, "needle", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count,
                            "selection change does not invalidate shared discovery");
                    }
                    else AssertEqual(1, provider.Search(session, "needle", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count,
                        "unrelated authority publication does not invalidate HTML search");
                }
                session.ActiveHtmlArtifactId = selected;
                AssertEqual(1, provider.Search(session, "needle", ChatHtmlResourceCatalog.FileKind, 20, 600).Matches.Count, "fresh search succeeds after drift");
            });
        }

        private static void SharedHtmlSequentialSnapshotsAndCursors()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var owner = HtmlFixtureOwner(executor);
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var css = "body { color: red; }\n/*" + new string('x', 256) + "*/";
                AssertTrue(executor.ExecuteManual(Command("html.workspace.create", "title", "Sequential"),
                    tools, new AppSettings { AutoConfirmToolActions = true }, false, false, session).Success, "named workspace created");
                var root = session.Artifacts.Last(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                var scope = "document:" + session.DocumentAuthorityId;
                IConversationStore store = new ConversationJournal(FixturePaths.Value, scope);
                var workspace = HtmlWorkspaceTargets.Workspace(owner, session, root);
                foreach (var file in new[] { new[] { "index.html", "<main>old</main>" }, new[] { "styles.css", css } })
                    AssertTrue(executor.ExecuteManual(Command("core.write", "target", "HTML file: " + file[0] + " in " + workspace, "content", file[1]),
                        tools, new AppSettings { AutoConfirmToolActions = true }, false, false, session).Success, "baseline file published");
                var provider = new ChatArtifactResourceProvider(payloads: executor.Payloads, documentArtifacts: owner);
                var beforeCss = provider.List(session, ChatHtmlResourceCatalog.FileKind, null, 20).Items.Single(item => item.Title == "styles.css").Reference;
                var firstPage = provider.Read(session, new ResourceReadRequest { Reference = beforeCss, Representation = "source", MaxChars = 128 }).Result;
                AssertTrue(firstPage.NextCursor != null, "cursor fixture has a second page");
                var published = owner.CurrentSnapshot(session, HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(root.Id)));
                new ArtifactWorkingSetService(owner, executor.ResourceMutations)
                    .Change(session, LinkRequest(session, published.Uri, false), chat => store.Commit(chat, new ConversationCommit()));
                var baseline = session.ActiveHtmlArtifactId;
                var runtime = executor.CreateNativeRuntime(session, tools, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                const string runId = "html-sequential-run";
                var authored = new List<string>();
                foreach (var edit in new[] { new[] { "styles.css", "red", "green" }, new[] { "index.html", "old", "updated" } })
                {
                    var call = new ToolCall("edit-" + authored.Count, ResourceMutationToolCatalog.Patch,
                        PatchArguments("HTML file: " + edit[0], EditSet(Edit(edit[1], edit[2]))).ToString());
                    var result = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), runId, "turn", call.Id,
                        DateTime.UtcNow, false, 4), System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    AssertEqual(ToolExecutionOutcome.Ok, result.Outcome, "sequential patch published");
                    AssertEqual(ToolEffectEvidence.VerifiedChange, result.Evidence.Effect, "each patch has verified publication evidence");
                    HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                    authored.Add(session.ActiveHtmlArtifactId);
                }
                store.Commit(session, new ConversationCommit());
                store = new ConversationJournal(FixturePaths.Value, scope);
                session = store.Load(session.Id);
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                AssertEqual(authored.Last(), session.ActiveHtmlArtifactId, "restart selects the latest sequential snapshot");
                AssertEqual("<main>updated</main>", session.HtmlWorkspace.Files.Single(item => item.Path == "index.html").Content, "HTML update survives restart");
                AssertEqual(css.Replace("red", "green"), session.HtmlWorkspace.Files.Single(item => item.Path == "styles.css").Content, "later HTML write preserves earlier CSS edit");
                var afterCss = provider.List(session, ChatHtmlResourceCatalog.FileKind, null, 20).Items.Single(item => item.Title == "styles.css").Reference;
                var oldRemainder = provider.Read(session, new ResourceReadRequest { Reference = beforeCss, Representation = "source", Cursor = firstPage.NextCursor, MaxChars = 1000 }).Result;
                AssertEqual(css, firstPage.Text + oldRemainder.Text, "historical cursor remains pinned to old exact source");
                RuntimeThrows<ResourceRequestException>(() => provider.Read(session, new ResourceReadRequest {
                    Reference = afterCss, Representation = "source", Cursor = firstPage.NextCursor, MaxChars = 100 }));
                var current = owner.CurrentSnapshot(session,
                    HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId)));
                AssertEqual(session.ActiveHtmlArtifactId, owner.Read(ConversationMetadata.From(session), current, false).Id, "selected snapshot equals the document's published head");
                AssertEqual(baseline, session.Artifacts.Single(item => item.Id == authored[0]).ParentArtifactId, "first edit retains the exact original baseline");
                AssertEqual(authored[0], session.Artifacts.Single(item => item.Id == authored[1]).ParentArtifactId, "second edit advances the first snapshot");
            });
        }

        private static void SharedHtmlRunChangesSurviveRestart()
        {
            WithNativeToolFixture(fixture =>
            {
                var executor = fixture.Executor;
                var session = fixture.Session;
                var owner = HtmlFixtureOwner(executor);
                IConversationStore store = fixture.Router;
                var targets = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var file in new[] { new[] { "index.html", "html", "<main>old</main>" },
                    new[] { "styles.css", "css", "body { color: red; }" } })
                {
                    executor.MutateLocalResources(session, "html.source.write",
                        new Dictionary<string, object> { ["path"] = file[0] },
                        () => HtmlWorkspaceToolService.UpsertFile(session, file[0], file[1], file[2], file[0] == "index.html"));
                }
                var root = session.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId);
                var workspace = HtmlWorkspaceTargets.Workspace(owner, session, root);
                foreach (var path in new[] { "index.html", "styles.css" })
                    targets[path] = ResourceGatewayService.IntentTarget(executor.ResourceGateway
                        .ResolveIntentTarget(session, "HTML file: " + path + " in " + workspace, true).Descriptor);
                var baseline = session.ActiveHtmlArtifactId;
                var siblingSource = executor.ResourceGateway.ResolveIntentTarget(session, targets["index.html"]).Reference;
                Func<string, string, string, string> patch = (path, find, text) =>
                    NativeCall(ResourceMutationToolCatalog.Patch, PatchArguments(targets[path], EditSet(Edit(find, text))));
                Func<string, string> read = path => NativeCall("core.read", new JObject {
                    ["target"] = targets[path], ["representation"] = "source" });
                Func<string[], int, ChatTurnResult> run = (script, patches) => RunNativeToolScript(fixture, script, () =>
                    ScriptedVerifiedFinish(fixture.Session, "Report the verified file patches.", "File patches verified.",
                        "Exact HTML source changes.", Enumerable.Repeat(ResourceMutationToolCatalog.Patch, patches).ToArray()));
                var authority = executor.ResourceAuthority;
                Func<ChatSession, RunChangesService> changes = actor => new RunChangesService(artifact =>
                    RunChangesService.ReadRetainedSource(actor, artifact, fixture.Router.LoadArtifactBody, executor.ResourceGateway),
                    null, null, authority);
                var first = RunNativeToolScript(fixture, new[] { read("styles.css"), patch("styles.css", "red", "green"),
                    read("index.html"), patch("index.html", "old", "updated") }, () =>
                    ScriptedVerifiedFinish(session, "Report the verified file patches.", "File patches verified.", "Exact CSS and HTML changes.",
                        ResourceMutationToolCatalog.Patch, ResourceMutationToolCatalog.Patch), onRequest: (remaining, messages) =>
                    {
                        if (remaining != 2) return;
                        var source = messages.Single(message => message.SyntheticResourceObservation &&
                            message.Content.Contains("body { color: green; }"));
                        AssertContains(source.Content, targets["styles.css"], "next model request receives the verified semantic source");
                    });
                AssertEqual(RunViewLifecycles.Completed, first.RunViewState.Lifecycle, "first run completes both source changes");
                var originalChat = session.Id;
                var firstRun = session.LastRun.RunId;
                var activities = session.Messages.Where(item => item.RunId == firstRun &&
                    item.Activity?.ToolId == ResourceMutationToolCatalog.Patch).ToArray();
                AssertEqual(2, activities.Length, "both patch activities have exact identities");
                var firstResult = session.Messages.First(item => item.RunId == firstRun &&
                    item.ToolName == ResourceMutationToolCatalog.Patch && item.ResourceEffect?.Targets?.Count > 0);
                var firstEffect = firstResult.ResourceEffect;
                var receipt = fixture.Journal.LinkedResourceOutcome(session.Id, firstRun, firstResult.ToolCallId);
                var cssProof = firstEffect.Targets.Single();
                AssertTrue(ConversationJournal.PatchAfterIsPublished(cssProof, receipt), "same-file prepared impact supports its exact after-state");
                var aggregateAfter = receipt.Effect.Impacts.Single(impact => impact.Identity.Equals(receipt.Fact.Attempt.Target)).After;
                AssertTrue(!ConversationJournal.PatchAfterIsPublished(new ResourceTargetEffect { Source = cssProof.Source, After = aggregateAfter }, receipt),
                    "a valid aggregate-head receipt is not proof of the exact file after-state");
                AssertTrue(!ConversationJournal.PatchAfterIsPublished(new ResourceTargetEffect { Source = siblingSource, After = cssProof.After }, receipt),
                    "a sibling's source cannot use the CSS member proof");
                var wrongRevision = new ResourceRef(cssProof.Source.Uri, "999999");
                AssertTrue(!ConversationJournal.PatchAfterIsPublished(new ResourceTargetEffect { Source = wrongRevision, After = aggregateAfter }, receipt),
                    "a mismatched member revision cannot fall back to the aggregate receipt");
                var foreign = NewSession(fixture.Adapter); foreign.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                AssertEqual("RESOURCE_ACCESS_DENIED", RuntimeThrows<ResourceRequestException>(() =>
                    executor.ResourceAuthority.ScopeFor(foreign, firstEffect.Targets[0].After, false)).ErrorCode,
                    "HTML member references cannot cross document authority");
                var later = store.CreateTransient(session.Host, session.DocumentKey, session.DocumentTitle, "Later writer",
                    session.DocumentAuthorityId);
                store.Commit(later, new ConversationCommit());
                fixture.Session = later;
                AssertEqual(RunViewLifecycles.Completed, run(new[] { read("styles.css"), patch("styles.css", "green", "blue") }, 1)
                    .RunViewState.Lifecycle, "second chat deliberately changes the same CSS to a new head");
                var laterRun = later.LastRun.RunId;
                var live = executor.ResourceGateway.ResolveIntentTarget(later, targets["styles.css"]).Reference;
                AssertEqual("body { color: blue; }", executor.ResourceGateway.ReadWhole(later, live, "source").Result.Text,
                    "live head really differs from the original after-state");

                fixture.Journal.Rebuild();
                var resources = new ResourceJournal(fixture.Paths);
                authority = new ResourceAuthorityService(resources, resources, resources, new ChatBlobStore(fixture.Paths));
                IConversationStore reopened = new ConversationJournal(fixture.Paths, "document:" + session.DocumentAuthorityId);
                fixture.Session = session = reopened.Load(originalChat);
                later = reopened.Load(later.Id);
                // A bounded presentation may omit verbose activity data. Do
                // not rewrite these immutable kernel facts in the journal.
                foreach (var activity in session.Messages.Where(item => activities.Any(original => original.Id == item.Id)))
                    activity.Activity.DataJson = null;
                var result = changes(session).Read(session, firstRun);
                AssertEqual(2, result.Items.Count, "a bounded activity projection and rebuilt journal preserve both changes");
                var html = result.Items.Single(item => item.Title == targets["index.html"]);
                AssertEqual("<main>old</main>", html.Before, "HTML baseline stays exact");
                AssertEqual("<main>updated</main>", html.After, "HTML after-state stays exact");
                var css = result.Items.Single(item => item.Title == targets["styles.css"]);
                AssertEqual("body { color: red; }", css.Before, "CSS baseline stays exact");
                AssertEqual("body { color: green; }", css.After, "historical CSS must not follow the blue head");
                var laterCss = changes(later).Read(later, laterRun).Items.Single();
                AssertEqual("body { color: green; }", laterCss.Before, "second run starts from the original after-state");
                AssertEqual("body { color: blue; }", laterCss.After, "second run owns the blue revision");

                for (var index = 0; index < activities.Length; index++)
                {
                    var activity = session.Messages.Single(item => item.Id == activities[index].Id);
                    AssertEqual<string>(null, activity.Activity.DataJson, "the diff does not need the projected activity body");
                    var perCall = changes(session).Read(session, firstRun, activity.Activity.ToolCallId).Items.Single();
                    AssertEqual(targets[index == 0 ? "styles.css" : "index.html"], perCall.Title, "call attribution is exact");
                    AssertEqual(index == 0 ? css.After : html.After, perCall.After, "per-call view uses the same historical bytes");
                    var artifact = session.Artifacts.Single(item => item.SourceMessageId == activity.Id && item.Kind == ChatArtifactKinds.HtmlWorkspace);
                    var retained = owner.Read(ConversationMetadata.From(session), ChatResourceUri.CreateArtifactRevision(session, artifact), false);
                    AssertEqual(firstRun, retained.RunId, "run identity is retained in the immutable publication");
                    AssertEqual(activity.Id, retained.SourceMessageId, "activity identity survives the rebuilt journal");
                }
                fixture.Session = session = reopened.Load(originalChat);
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                var selected = session.ActiveHtmlArtifactId;
                AssertEqual(RunViewLifecycles.Completed, run(new[] { read("index.html"), patch("index.html", "updated", "updated") }, 1)
                    .RunViewState.Lifecycle, "later no-op run completes");
                var noOpRun = session.LastRun.RunId;
                var noOp = session.Messages.Single(item => item.RunId == noOpRun &&
                    item.Activity?.ToolId == ResourceMutationToolCatalog.Patch).Activity;
                AssertEqual(ToolEffectEvidence.VerifiedNoChange, noOp.ExecutionEvidence.Effect, "later patch is a verified no-op");
                AssertTrue(fixture.Journal.LinkedResourceOutcome(session.Id, noOpRun, noOp.ToolCallId) == null,
                    "no resource publication is invented for the verified no-op");
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                AssertEqual(selected, session.ActiveHtmlArtifactId, "no-op keeps the same working snapshot");
                AssertEqual(ResourceTargetStatus.Unchanged, changes(session).Read(session, noOpRun).Items.Single().TargetStatus,
                    "no-op retains its own unchanged status");
                AssertEqual(2, changes(session).Read(session, firstRun).Items.Count, "no-op leaves original run attribution intact");
                AssertTrue(session.Artifacts.Single(item => item.Id == baseline).RunId != firstRun, "baseline is never reassigned");
                fixture.Journal.Rebuild();
                var finalChat = reopened.Load(originalChat);
                AssertEqual(ResourceTargetStatus.Unchanged, changes(finalChat).Read(finalChat, noOpRun).Items.Single().TargetStatus,
                    "journal replay accepts the same no-write terminal without inventing a publication");
            });
        }

        private static void SharedHtmlFailedLinkDoesNotReplay()
        {
            foreach (var failAfterFlush in new[] { false, true })
            WithOfficeJournalScope("Word", ".docx", (paths, adapter, identities, router, sessions) =>
            {
                var session = sessions.CreatePersistentChat("HTML lost link");
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId));
                var journalScope = "document:" + session.DocumentAuthorityId;
                var journal = new ConversationJournal(paths, journalScope);
                var resources = new ResourceJournal(paths);
                var blobs = new ChatBlobStore(paths);
                var linkAttempts = 0;
                var injected = 0;
                ResourceAuthorityCommit firstPublication = null;
                string firstOutcomeHash = null;
                string errorMessage = failAfterFlush ? "Injected lost chat link acknowledgement." : "Injected interruption before chat link append.";
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    resourceAuthorityStore: resources, resourceMutationJournal: resources,
                    persistResourceFacts: (saved, commit) =>
                    {
                        linkAttempts++;
                        firstPublication = resources.Capture(scope).Commits.Single(item =>
                            item.Effect?.Operation == HtmlWorkspaceToolCatalog.CreateToolId);
                        firstOutcomeHash = resources.Attempt(scope, firstPublication.MutationAttemptId).Position.Hash;
                        if (!failAfterFlush)
                        {
                            injected++;
                            throw new System.IO.IOException(errorMessage);
                        }
                        journal.Journal.Fault = point => {
                            if (point != "after_flush") return;
                            journal.Journal.Fault = null;
                            injected++;
                            throw new System.IO.IOException(errorMessage);
                        };
                        ((IConversationStore)journal).Commit(saved, commit);
                    });
                var definition = executor.GetControllerTools().Single(item => item.Id == HtmlWorkspaceToolCatalog.CreateToolId);
                var runtime = executor.CreateNativeRuntime(session, new[] { definition }, new AppSettings(), ChatModes.Agent, false, manualRun: true);
                var call = new ToolCall("html-link-failure", HtmlWorkspaceToolCatalog.CreateToolId, "{\"title\":\"Retained\"}");
                var interrupted = RuntimeThrows<System.IO.IOException>(() => ExecuteNative(runtime, call, runtime.Describe(call)));
                AssertEqual(errorMessage, interrupted.Message, "only the requested chat link boundary was faulted");
                AssertEqual(1, injected, "there is one injected interruption");
                AssertEqual(1, linkAttempts, "resource publication precedes the single chat link attempt");

                var reopened = new ConversationJournal(paths, journalScope);
                IConversationStore chats = reopened;
                var recovered = chats.Load(session.Id);
                var freshResources = new ResourceJournal(paths);
                var owner = new DocumentArtifactStore(freshResources, freshResources, blobs);
                var metadata = ConversationMetadata.From(recovered);
                var artifact = owner.List(metadata).Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                AssertEqual("Retained", artifact.Title, "the owner can discover the published HTML from the freshly loaded chat");
                var exact = ChatResourceUri.CreateArtifactRevision(recovered, artifact);
                AssertEqual(failAfterFlush, recovered.Artifacts.Any(item => item.Id == artifact.Id),
                    "only a flushed chat link is present after restart");
                var receipt = freshResources.Attempt(scope, firstPublication.MutationAttemptId);
                AssertEqual(firstPublication.CommitId, receipt.CommitId, "restart recovers the original exact publication receipt");
                AssertEqual(firstOutcomeHash, receipt.Position.Hash, "recovery reads the same durable outcome record");
                AssertEqual(MutationAttemptState.Resolved, receipt.Fact.Attempt.State, "the resource effect is not a pending write");
                var logical = HtmlWorkspaceIdentity.LogicalId(artifact.Id);
                AssertEqual(exact.Uri, owner.CurrentHtmlSnapshot(metadata, logical).Uri, "working head names the same immutable HTML snapshot");
                AssertEqual(0, JsonConvert.DeserializeObject<HtmlWorkspaceSnapshot>(owner.Read(metadata, exact).InlineText).Files.Count,
                    "the exact initial workspace body is readable");

                var restartedExecutor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    resourceAuthorityStore: freshResources, resourceMutationJournal: freshResources);
                var restarted = restartedExecutor.CreateNativeRuntime(recovered, new[] { definition }, new AppSettings(),
                    ChatModes.Agent, false, manualRun: true);
                var resourceWrites = freshResources.Journal.WrittenBytes;
                var retry = ExecuteNative(restarted, call, restarted.Describe(call));
                AssertContains(retry.Result.DataJson, "html_attempt_already_published", "same addressed operation cannot execute after restart");
                AssertEqual(ToolDispatchEvidence.NotDispatched, retry.Evidence.Dispatch, "recovery never replays the mutation");
                new ArtifactWorkingSetService(owner, freshResources).Change(recovered, LinkRequest(recovered, exact.Uri, false),
                    actor => chats.Commit(actor, new ConversationCommit()));
                var linked = ((IConversationStore)new ConversationJournal(paths, journalScope)).Load(recovered.Id);
                AssertEqual(artifact.Id, linked.ActiveHtmlArtifactId, "the exact recovered publication can be linked without a resource write");
                AssertEqual(resourceWrites, freshResources.Journal.WrittenBytes, "neither retry nor chat reattachment appends a resource event");
                var after = freshResources.Capture(scope);
                AssertEqual(firstPublication.CommitId, after.FindMutationCommit(firstPublication.MutationAttemptId).CommitId,
                    "recovery does not replace the operation receipt");
                AssertEqual(1, after.Commits.Count(item => item.Effect?.Operation == HtmlWorkspaceToolCatalog.CreateToolId),
                    "no second creation crosses dispatch or publication");
                AssertEqual(1, owner.SnapshotHistory(ConversationMetadata.From(linked), logical).Count,
                    "reattachment does not manufacture another HTML revision");
            });
        }

        private static void SharedHtmlPublicationAndSelection()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var owner = HtmlFixtureOwner(executor);
                var links = new ArtifactWorkingSetService(owner, executor.ResourceMutations);
                var pickerCatalog = new ArtifactCatalogService(new DocumentAuthorityRegistry(paths), owner, links,
                    executor.ResourceAuthority.Store, executor.Payloads);
                var catalog = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var a = NewSession(adapter);
                Func<ChatSession, string, ToolRunResult> write = (session, html) => WriteSharedHtmlFixture(executor, session, html);
                var created = write(a, "<main>first</main>");
                AssertTrue(created.Success, "native HTML publication: " + created.Message);
                var first = a.Artifacts.Single(item => item.Id == a.ActiveHtmlArtifactId);
                var firstRef = ChatResourceUri.CreateArtifactRevision(a, first);
                AssertEqual(a.DocumentAuthorityId, first.DocumentAuthorityId, "HTML snapshot is document-owned before result projection");
                var dataWrite = executor.ExecuteManual(Command(HtmlWorkspaceToolCatalog.WriteDataToolId,
                    "workspace", HtmlWorkspaceTargets.Workspace(owner, a, first), "name", "sales", "json", "{\"total\":42}"), catalog, new AppSettings(), false, false, a);
                AssertTrue(dataWrite.Success, "native bound JSON publication: " + dataWrite.Message);
                HtmlWorkspaceEditorResourceService.RefreshSelected(a, owner);
                var selected = a.Artifacts.Single(item => item.Id == a.ActiveHtmlArtifactId);
                var selectedRef = ChatResourceUri.CreateArtifactRevision(a, selected);
                var logicalId = HtmlWorkspaceIdentity.LogicalId(selected.Id);
                var logical = HtmlWorkspaceIdentity.Identity(a, logicalId);
                AssertEqual(selectedRef.Uri, owner.CurrentSnapshot(a, logical).Uri, "one shared current head");
                AssertTrue(executor.ResourceAuthority.Store.Capture(executor.ResourceAuthority.Scope(a, false)).Heads.Values
                    .All(entry => !entry.Identity.Uri.EndsWith("/html-workspace")), "no conversation HTML head is published");
                var journalScope = "document:" + a.DocumentAuthorityId;
                IConversationStore chats = new ConversationJournal(paths, journalScope);
                Action<ChatSession> save = chat => chats.Commit(chat, new ConversationCommit());
                a.Messages.Add(new ChatMessage { Role = "assistant", Content = "HTML", ResourceRefs = new List<ResourceRef> { firstRef }, HtmlWorkspaceCheckpoint = firstRef });
                chats.Commit(a, new ConversationCommit(a.Messages));
                var b = NewSession(adapter); b.DocumentAuthorityId = a.DocumentAuthorityId;
                var picker = pickerCatalog.List(b, new ArtifactCatalogRequest { Scope = "document", ChatId = b.Id });
                AssertEqual(1, picker.Items.Count(item => item.Kind == ChatArtifactKinds.HtmlWorkspace), "picker exposes one current revision per workspace");
                links.Change(b, LinkRequest(b, selectedRef.Uri, false), save);
                chats = new ConversationJournal(paths, journalScope);
                var bodies = (IConversationArtifactBodyReader)chats;
                b = chats.Load(b.Id);
                HtmlWorkspaceEditorResourceService.RefreshSelected(b, owner);
                AssertEqual(selected.Id, b.ActiveHtmlArtifactId, "selection survives restart from exact document references");
                AssertEqual("<main>first</main>", b.HtmlWorkspace.Files.Single().Content, "second chat reconstructs selected HTML from CAS");
                var dataRef = b.HtmlWorkspace.DataSources.Single().Binding.Resource;
                AssertEqual("{\"total\":42}", owner.Read(ConversationMetadata.From(b), dataRef).InlineText, "JSON binding survives the actor change");
                var provider = new ChatArtifactResourceProvider(payloads: new ChatBlobStore(paths), documentArtifacts: owner);
                var member = provider.List(b, ChatHtmlResourceCatalog.FileKind, null, 20).Items.Single().Reference;
                var resolved = provider.ResolveIdentity(b, member.Identity);
                AssertEqual(member.Uri, resolved.Uri, "HTML member identity round-trips with document owner");
                AssertEqual("<main>first</main>", provider.Read(b, new ResourceReadRequest { Reference = member, MaxChars = 1000 }).Result.Text,
                    "exact member reads use the shared provider/CAS path");
                var stale = chats.Load(a.Id);
                HtmlWorkspaceEditorResourceService.RefreshSelected(stale, owner);
                var updated = write(b, "<main>second</main>");
                AssertTrue(updated.Success, "second chat edit: " + updated.Message);
                var head = b.Artifacts.Single(item => item.Id == b.ActiveHtmlArtifactId);
                var rejected = write(stale, "<main>must not win</main>");
                AssertTrue(!rejected.Success, "old source chat cannot overwrite the shared head");
                AssertEqual(head.Id, b.ActiveHtmlArtifactId, "stale mutation changes no selected snapshot");
                var headRef = owner.CurrentSnapshot(b, logical);
                AssertEqual(head.Id, owner.Read(ConversationMetadata.From(b), headRef).Id, "current document head survives stale writer");
                AssertEqual("<main>first</main>", JObject.Parse(owner.Read(ConversationMetadata.From(b), firstRef).InlineText)["Files"][0]["Content"].Value<string>(),
                    "historical snapshot remains immutable after the cross-chat write");
                var fork = NewSession(adapter); fork.DocumentAuthorityId = a.DocumentAuthorityId; fork.ParentSessionId = b.Id;
                fork.Messages = ChatCloneService.CloneMessages(a.Messages);
                ChatCloneService.PrepareForkResources(b, fork, bodies.LoadArtifactBody, new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                AssertEqual(b.ActiveHtmlArtifactId, fork.ActiveHtmlArtifactId, "fork preserves the selected shared revision instead of restoring an old message checkpoint");
                AssertEqual(firstRef.Uri, fork.Messages.Single().HtmlWorkspaceCheckpoint.Uri, "fork keeps old message evidence exact");
                AssertEqual(headRef.Uri, owner.CurrentSnapshot(b, logical).Uri, "fork never publishes a shared rollback");
                chats.Delete(a.Host, a.DocumentKey, a.Id);
                AssertEqual("{\"total\":42}", owner.Read(ConversationMetadata.From(b), dataRef).InlineText, "origin chat deletion does not remove shared binding bytes");
                var prior = head.Id;
                executor.MutateLocalResources(b, "html.workspace.restore", new Dictionary<string, object> { ["snapshotId"] = first.Id }, () => {
                    HtmlWorkspaceArtifactService.RestoreAsRevision(b, first.Id); return true;
                });
                var restored = b.Artifacts.Single(item => item.Id == b.ActiveHtmlArtifactId);
                AssertTrue(restored.Id != first.Id && restored.Revision > head.Revision, "restore creates a new causal revision");
                AssertEqual(prior, restored.ParentArtifactId, "restore parent is the previous shared head");
                AssertEqual(first.Id, (string)JObject.Parse(restored.MetadataJson)["restoredFromArtifactId"], "restore records its exact source");
                AssertEqual("<main>first</main>", b.HtmlWorkspace.Files.Single().Content, "restored aggregate is verified");
                save(b);
                b = chats.Load(b.Id);
                HtmlWorkspaceEditorResourceService.RefreshSelected(b, owner);
                AssertEqual(1, b.Artifacts.Count(item => item.Kind == ChatArtifactKinds.HtmlWorkspace && item.InlineText != null),
                    "shared HTML restart loads only the active body, including after restore");
                b.Artifacts.RemoveAll(item => item.Id == first.Id);
                HtmlWorkspaceArtifactService.RebuildNavigation(b);
                AssertEqual(HtmlWorkspaceRecoveryIssues.ParentArtifactMissing, b.HtmlWorkspaceRecovery.Issue,
                    "missing restore navigation source is explicit instead of falling back to causal history");
                AssertTrue(b.HtmlWorkspaceRecovery.CanMutate, "readable active content survives missing undo metadata");
                b = chats.Load(b.Id);
                HtmlWorkspaceEditorResourceService.RefreshSelected(b, owner);
                var redoId = b.HtmlWorkspace.RedoBranches.Single().Id;
                AssertEqual(head.Id, redoId, "redo survives restart and retains the former content revision");
                executor.MutateLocalResources(b, "html.workspace.redo", new Dictionary<string, object> { ["snapshotId"] = redoId },
                    () => { HtmlWorkspaceArtifactService.RestoreAsRevision(b, redoId, true); return true; });
                var redone = b.Artifacts.Single(item => item.Id == b.ActiveHtmlArtifactId);
                AssertEqual(restored.Id, redone.ParentArtifactId, "redo advances the causal head instead of selecting an old one");
                AssertEqual("<main>second</main>", b.HtmlWorkspace.Files.Single().Content, "redo restores content");
                AssertEqual(0, b.HtmlWorkspace.RedoBranches.Count, "redo consumes the pending branch");
                var restoredRef = ChatResourceUri.CreateArtifactRevision(b, redone);
                links.Change(b, LinkRequest(b, restoredRef.Uri, true), save);
                AssertTrue(string.IsNullOrEmpty(b.ActiveHtmlArtifactId), "unlink clears only the chat selection");
                AssertEqual(restoredRef.Uri, owner.CurrentSnapshot(b, logical).Uri, "unlink never rewinds or deletes the shared head");
                var oldPrompt = new ChatMessage { Role = "user", Content = "Earlier request", HtmlWorkspaceCheckpoint = firstRef };
                b.Messages.Add(oldPrompt);
                new ChatHistoryEditService(_ => { }, (_, reason) => { }, bodies.LoadArtifactBody)
                    .RewriteUserMessage(b, b.Id, oldPrompt.Id, -1, "Rewritten request");
                AssertTrue(string.IsNullOrEmpty(b.ActiveHtmlArtifactId), "dialogue rewrite cannot resurrect detached shared HTML");
                chats.Commit(b, new ConversationCommit(b.Messages));
                var detachedFork = NewSession(adapter); detachedFork.DocumentAuthorityId = b.DocumentAuthorityId; detachedFork.ParentSessionId = b.Id;
                detachedFork.Messages = ChatCloneService.CloneMessages(b.Messages);
                ChatCloneService.PrepareForkResources(b, detachedFork, bodies.LoadArtifactBody, new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                AssertTrue(string.IsNullOrEmpty(detachedFork.ActiveHtmlArtifactId), "fork cannot resurrect detached shared HTML from an old checkpoint");
                AssertTrue(write(b, "<main>independent</main>").Success, "an unselected chat can create another workspace");
                AssertEqual(2, pickerCatalog.List(b, new ArtifactCatalogRequest { Scope = "document", ChatId = b.Id }).Items.Count(item => item.Kind == ChatArtifactKinds.HtmlWorkspace),
                    "independent workspaces coexist in the document");
                var c = NewSession(adapter); c.DocumentAuthorityId = b.DocumentAuthorityId;
                links.Change(c, LinkRequest(c, ChatResourceUri.ResolveArtifactRevision(b, b.ActiveHtmlArtifactId).Uri, false), save);
                var writers = new[] { b, c }.Select((chat, index) => Task.Run(() => write(chat, "<main>writer " + index + "</main>"))).ToArray();
                Task.WaitAll(writers);
                AssertEqual(1, writers.Count(task => task.Result.Success), "simultaneous writers publish only one child from the same base");
                AssertEqual(1, writers.Count(task => !task.Result.Success && task.Result.Message.Contains("changed after preparation")), "loser is rejected before dispatch");
                var gc = JournalCasService(paths, StorageProtector.None).Collect();
                AssertTrue(gc.Completed && gc.Health.MissingBlobCount == 0, "shared HTML and JSON survive origin deletion and CAS collection");
                AssertContains(owner.Read(ConversationMetadata.From(b), firstRef).InlineText, "first", "historical HTML remains readable after GC");
                var winner = new[] { b, c }.Single(chat => chat.Artifacts.Single(item => item.Id == chat.ActiveHtmlArtifactId).Revision == 2);
                var missing = winner.Artifacts.Single(item => item.Id == winner.ActiveHtmlArtifactId);
                System.IO.File.Delete(executor.Payloads.PathFor(missing.ContentSha256));
                links.Change(winner, LinkRequest(winner, ChatResourceUri.CreateArtifactRevision(winner, missing).Uri, true), save);
                AssertTrue(string.IsNullOrEmpty(winner.ActiveHtmlArtifactId), "missing HTML body does not prevent unlinking");
                AssertEqual(0, executor.ResourceMutations.Unresolved().Count, "publication and refusals leave no unknown attempt");
            });
        }
    }
}
