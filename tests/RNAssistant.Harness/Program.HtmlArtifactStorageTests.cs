using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        // Legacy chat projection fixtures only. Production restore/redo uses the
        // document publication owner and creates a new causal revision.
        private static void RestoreHtmlFixtureSnapshot(ChatSession session, string snapshotId)
        {
            var snapshot = session.HtmlWorkspace.History.FirstOrDefault(item => item.Id == snapshotId);
            if (snapshot == null || !HtmlWorkspaceArtifactService.Restore(session, snapshot.Id))
                throw new InvalidOperationException("The fixture snapshot is unavailable.");
        }

        private static void RedoHtmlFixtureSnapshot(ChatSession session, string snapshotId)
        {
            var branches = HtmlWorkspaceNavigationService.GetRedoBranches(session);
            if (string.IsNullOrWhiteSpace(snapshotId) && branches.Count > 1)
                throw new InvalidOperationException("The fixture has multiple branches; an explicit branch is required.");
            var branch = string.IsNullOrWhiteSpace(snapshotId) ? branches.SingleOrDefault() : branches.FirstOrDefault(item => item.Id == snapshotId);
            if (branch == null || !HtmlWorkspaceArtifactService.Restore(session, branch.Id))
                throw new InvalidOperationException("The fixture branch is unavailable.");
        }

        private static void UploadedHtmlDocumentImport()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var author = NewSession(adapter);
                executor.BindResourceAuthority(author);
                var fixture = new WorkingSetFixture(paths, author);
                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths), fixture.Artifacts);
                var text = "<main>Пример🙂</main>\r\n" + new string('x', 33000);
                var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
                var draft = ingestion.Stage(ConversationMetadata.From(author), "landing.html", "text/html", bytes);
                var message = new ChatMessage { Role = "user", Content = "Original",
                    Attachments = ingestion.LoadDrafts(author, new[] { draft.Id }).ToList() };
                author.Messages.Add(message);
                ingestion.CommitAndLink(author, message, 0);
                fixture.Chats.Commit(author, ConversationCommit.UserInput(message));
                var original = message.ResourceRefs.Single();
                var reader = NewSession(adapter);
                reader.DocumentAuthorityId = author.DocumentAuthorityId;
                fixture.Links.Change(reader, LinkRequest(reader, original.Uri, false), fixture.SaveLinks);
                reader = fixture.Chats.Load(reader.Id);
                AssertEqual(0, reader.Messages.Count, "the linked chat has no copy of the upload message");
                var request = new HtmlWorkspaceImportPayload { ChatId = reader.Id, ExpectedSessionRevision = reader.Revision,
                    ExpectedActiveHtmlArtifactId = "", SourceResourceUri = original.Uri, TargetPath = "index.html" };
                UploadedHtmlImportResult Import(ChatSession chat)
                {
                    return UploadedHtmlResourceService.Import(executor, chat, request, () =>
                    {
                        HtmlWorkspaceEditorResourceService.RefreshSelected(chat, fixture.Artifacts);
                        HtmlWorkspaceActionGuard.Validate(chat, request);
                    });
                }
                var imported = Import(reader);
                fixture.SaveLinks(reader);
                var reopened = OpenDocumentJournal(paths, reader).Load(reader.Id);
                AssertEqual(imported.RevisionArtifactId, reopened.ActiveHtmlArtifactId, "the imported revision is published");
                AssertEqual(text, reopened.HtmlWorkspace.Files.Single().Content, "exact decoded HTML survives restart");
                var head = ArtifactLibraryProjectionService.Project(reopened).Heads.Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                AssertEqual(original.Uri, head.DerivedFromResourceUri, "the published project retains the exact upload reference");

                var metadata = ConversationMetadata.From(reopened);
                var logical = HtmlWorkspaceIdentity.LogicalId(reopened.ActiveHtmlArtifactId);
                var beforeConflict = fixture.Artifacts.CurrentHtmlSnapshot(metadata, logical);
                request.ExpectedSessionRevision = reopened.Revision;
                request.ExpectedActiveHtmlArtifactId = reopened.ActiveHtmlArtifactId;
                var conflict = RuntimeThrows<InvalidOperationException>(() => Import(reopened));
                AssertTrue(conflict.Message.Contains("already contains this path"), conflict.Message);
                AssertEqual(beforeConflict.Uri, fixture.Artifacts.CurrentHtmlSnapshot(metadata, logical).Uri, "collision preserves the published revision");
                AssertEqual(0, fixture.Resources.Unresolved().Count, "rejected import leaves no pending mutation");

                var edit = WriteSharedHtmlFixture(executor, reopened, "<h1>edited</h1>");
                AssertTrue(edit.Success, edit.Message);
                fixture.SaveLinks(reopened);
                var edited = OpenDocumentJournal(paths, reopened).Load(reopened.Id);
                AssertEqual("<h1>edited</h1>", edited.HtmlWorkspace.Files.Single().Content, "edit survives restart");
                var editedHead = ArtifactLibraryProjectionService.Project(edited).Heads.Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                AssertEqual(original.Uri, editedHead.DerivedFromResourceUri, "edited project retains the original upload after restart");

                request.ExpectedSessionRevision = edited.Revision;
                request.ExpectedActiveHtmlArtifactId = edited.ActiveHtmlArtifactId;
                request.TargetPath = "copy.html";
                Import(edited);
                AssertEqual(logical, HtmlWorkspaceIdentity.LogicalId(edited.ActiveHtmlArtifactId), "retry adds to the selected project");
                AssertEqual("<h1>edited</h1>", edited.HtmlWorkspace.Files.Single(file => file.Path == "index.html").Content, "existing edit survives import");
                AssertEqual(text, edited.HtmlWorkspace.Files.Single(file => file.Path == "copy.html").Content, "new path receives the original");
                AssertTrue(fixture.Artifacts.ExportBytes(author, original).SequenceEqual(bytes), "original bytes retain their BOM");
            });
        }

        private static void UploadedHtmlImportPreservesExactSource()
        {
            WithTempPaths(paths =>
            {
                var session = NewSession(FakeOfficeAdapter.ForHost("Word"));
                var sourceText = "<!doctype html><main data-safe=\"yes\">Пример🙂" + new string('x', 33000) + "</main>";
                var attachmentStore = new AttachmentStore(paths);
                var attachment = attachmentStore.Import(
                    "landing.html",
                    "text/html; charset=utf-8",
                    Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sourceText)).ToArray(),
                    session.Id);
                var message = new ChatMessage
                {
                    Id = "uploaded-html-message",
                    Role = "user",
                    Content = "HTML upload",
                    Attachments = new List<ChatAttachment> { attachment }
                };
                session.Messages.Add(message);
                attachmentStore.CommitToCas(message);
                ChatResourceReferenceService.LinkMessageResources(session, 0);
                var sourceArtifact = session.Artifacts.Single(item => item.Id == "attachment_" + attachment.Id);
                var sourceUri = ArtifactUri(session, sourceArtifact);
                var sourceMetadata = sourceArtifact.MetadataJson;
                var sourceHash = sourceArtifact.ContentSha256;
                var sourceArtifactCount = session.Artifacts.Count;
                var reads = 0;
                string replacement = null;
                var gateway = new ResourceGatewayService(null, (item, max) =>
                {
                    reads++;
                    return replacement ?? attachmentStore.ReadExtractedText(item, max);
                });
                Func<string, string, UploadedHtmlImportResult> import = (expected, path) =>
                    UploadedHtmlResourceService.Prepare(gateway, session, sourceUri, expected, path)();
                var viewer = new ArtifactViewerService(gateway);
                using (var plane = new ResourceDataPlaneService(gateway))
                {
                    var preview = viewer.ReadPage(session, sourceUri, null, plane);
                    AssertEqual(sourceUri, preview.ResourceUri, "preview retains the exact source URI");
                    AssertEqual("text", preview.ViewerKind, "uploaded HTML is inert text, never rendered HTML or Markdown");
                    AssertEqual(RNAssistant.Application.Contracts.BrowserTargetKind.HtmlResource, preview.BrowserTarget.Kind, "raw HTML resolves to source-only target");
                    AssertTrue(preview.BrowserTarget.Capabilities.Source && !preview.BrowserTarget.Capabilities.Preview &&
                        !preview.BrowserTarget.Capabilities.Edit && !preview.BrowserTarget.Capabilities.CreateProject, "raw source does not acquire project authority");
                    AssertEqual("HtmlResource", (string)JObject.FromObject(preview)["browserTarget"]["kind"], "typed browser target wire");
                    AssertEqual(attachment.ExtractedTextSha256, preview.ContentSha256, "preview pins the extracted text, not binary hash");
                    AssertTrue(preview.ContentSha256 != sourceHash, "UTF-8 BOM distinguishes original and text payloads");
                    AssertTrue(JObject.FromObject(preview)["text"] == null, "preview bridge has no text body");
                    AssertEqual(32000, preview.ReturnedCharacters, "uploaded HTML preview is bounded");
                    AssertEqual(sourceText.Length, preview.TotalCharacters, "preview reports the complete source length");
                    AssertTrue(preview.Truncated && !preview.Complete, "bounded source is explicitly labelled truncated");
                    var firstText = ReadViewerBatch(plane, preview);
                    plane.Close(session.Id, "viewer", preview.Data.LeaseId);
                    var next = viewer.ReadPage(session, sourceUri, preview.NextCursor, plane);
                    AssertEqual(32000, next.Offset, "HTML continuation is contiguous and exact");
                    AssertEqual(sourceText, firstText + ReadViewerBatch(plane, next), "shared data plane preserves exact decoded source");
                    plane.Close(session.Id, "viewer", next.Data.LeaseId);
                    RuntimeThrows<InvalidOperationException>(() => viewer.ReadPage(new ChatSession { Id = "other" }, sourceUri, null, plane));
                }
                AssertEqual(sourceArtifactCount, session.Artifacts.Count, "preview creates no artifact revision");
                AssertEqual(0, session.HtmlWorkspace.Files.Count, "preview never inserts uploaded HTML into the workspace");

                var beforeRejected = reads;
                attachment.TextTruncated = true;
                RuntimeThrows<InvalidOperationException>(() => import("", "truncated.html"));
                attachment.TextTruncated = false;
                var textBytes = attachment.ExtractedTextByteLength;
                attachment.ExtractedCharCount = checked((int)textBytes.Value + 1);
                RuntimeThrows<InvalidOperationException>(() => import("", "inconsistent-count.html"));
                attachment.ExtractedCharCount = sourceText.Length;
                attachment.ExtractedTextByteLength = 2L * 1024 * 1024;
                RuntimeThrows<InvalidOperationException>(() => import("", "oversized-payload.html"));
                attachment.ExtractedTextByteLength = null;
                RuntimeThrows<InvalidOperationException>(() => import("", "unretained.html"));
                AssertEqual(beforeRejected, reads, "truncated, inconsistent and unretained sources fail before body hydration");
                attachment.ExtractedTextByteLength = textBytes + 1;
                RuntimeThrows<InvalidOperationException>(() => import("", "wrong-length.html"));
                attachment.ExtractedTextByteLength = textBytes;
                replacement = sourceText.Substring(0, sourceText.Length - 1) + "!";
                RuntimeThrows<InvalidOperationException>(() => import("", "corrupt.html"));
                replacement = string.Empty;
                RuntimeThrows<InvalidOperationException>(() => import("", "missing.html"));
                replacement = null;
                AssertEqual(sourceArtifactCount, session.Artifacts.Count, "failed text integrity appends no revision");
                AssertEqual(0, session.HtmlWorkspace.Files.Count, "failed text integrity mutates no workspace file");
                var beforeImport = reads;
                var imported = import(string.Empty, "pages/landing.html");
                AssertEqual(2, reads - beforeImport, "import consumes exact bounded Gateway pages, not an attachment callback");
                AssertEqual("pages/landing.html", imported.ImportedPath, "explicit import target path");
                AssertEqual(sourceUri, imported.ImportedFromResourceUri, "import result retains exact provenance");
                AssertEqual(sourceText, session.HtmlWorkspace.Files.Single().Content, "import uses the complete decoded source");
                AssertEqual(sourceHash, sourceArtifact.ContentSha256, "immutable original hash is unchanged");
                AssertEqual(sourceMetadata, sourceArtifact.MetadataJson, "immutable original metadata is unchanged");
                var importedRevision = session.Artifacts.Single(item => item.Id == imported.RevisionArtifactId);
                var importedMetadata = JObject.Parse(importedRevision.MetadataJson);
                AssertEqual(sourceUri, (string)importedMetadata["importedFromUri"], "revision records exact source URI");
                AssertTrue(importedRevision.RelatedArtifactIds.Contains(sourceArtifact.Id),
                    "revision keeps source artifact reachable");
                var importedHead = ArtifactLibraryProjectionService.Project(session).Heads
                    .Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                AssertEqual(sourceUri, importedHead.DerivedFromResourceUri, "library exposes import provenance");

                HtmlWorkspaceToolService.UpsertFile(
                    session,
                    "pages/landing.html",
                    "html",
                    sourceText.Replace("yes", "edited"),
                    true);
                var editedHead = ArtifactLibraryProjectionService.Project(session).Heads
                    .Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                AssertEqual(sourceUri, editedHead.DerivedFromResourceUri, "descendant revisions retain import provenance");

                var artifactCount = session.Artifacts.Count;
                var fileCount = session.HtmlWorkspace.Files.Count;
                RuntimeThrows<InvalidOperationException>(() =>
                    import("stale-active", "pages/other.html"));
                AssertEqual(artifactCount, session.Artifacts.Count, "stale import appends no revision");
                AssertEqual(fileCount, session.HtmlWorkspace.Files.Count, "stale import mutates no file");
                RuntimeThrows<InvalidOperationException>(() =>
                    import(session.ActiveHtmlArtifactId, "pages/landing.html"));
                AssertEqual(artifactCount, session.Artifacts.Count, "path collision appends no revision");
            });
        }

        private static void HtmlWorkspaceBranchesUseUniqueMonotonicRevisions()
        {
            var session = new ChatSession();
            HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "root", true);
            var rootId = session.ActiveHtmlArtifactId;
            AssertEqual(1, session.Artifacts.Single(item => item.Id == rootId).Revision, "root revision");

            HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch A", true);
            var branchAId = session.ActiveHtmlArtifactId;
            AssertEqual(2, session.Artifacts.Single(item => item.Id == branchAId).Revision, "first branch revision");
            HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch A child", true);
            var branchAChildId = session.ActiveHtmlArtifactId;
            AssertEqual(3, session.Artifacts.Single(item => item.Id == branchAChildId).Revision, "first branch child revision");

            RestoreHtmlFixtureSnapshot(session, rootId);
            HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch B", true);
            var branchBId = session.ActiveHtmlArtifactId;
            var branchB = session.Artifacts.Single(item => item.Id == branchBId);
            AssertEqual(4, branchB.Revision, "alternative branch uses the next global revision");
            AssertEqual(rootId, branchB.ParentArtifactId, "alternative branch keeps the exact active parent");

            RestoreHtmlFixtureSnapshot(session, rootId);
            AssertEqual(2, session.HtmlWorkspace.RedoBranches.Count, "both direct branches remain available");
            RedoHtmlFixtureSnapshot(session, branchBId);
            HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "branch B child", true);
            var branchBChildId = session.ActiveHtmlArtifactId;
            var branchBChild = session.Artifacts.Single(item => item.Id == branchBChildId);
            AssertEqual(5, branchBChild.Revision, "continued alternative branch remains globally monotonic");
            AssertEqual(branchBId, branchBChild.ParentArtifactId, "continued branch keeps the exact parent");
            AssertEqual("1,2,3,4,5", string.Join(",", session.Artifacts
                .Where(item => item.Kind == ChatArtifactKinds.HtmlWorkspace)
                .Select(item => item.Revision)
                .OrderBy(revision => revision)), "workspace revisions are unique and monotonic");

            var library = ArtifactLibraryProjectionService.Project(session).Heads
                .Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
            AssertEqual(branchBChildId, library.ArtifactId, "library uses the explicit active branch head");
            AssertEqual(5, library.HistoryCount, "library counts the complete branch lineage");
            var exactHistory = ArtifactLibraryProjectionService.History(session, new ArtifactLibraryHistoryRequest
            { ChatId = session.Id, ExpectedSessionRevision = session.Revision, HeadArtifactId = library.ArtifactId });
            AssertEqual("branch", exactHistory.Items.Single(item => item.ArtifactId == branchAId).Relation,
                "inactive first branch remains explicit");
            AssertEqual("branch", exactHistory.Items.Single(item => item.ArtifactId == branchAChildId).Relation,
                "inactive first branch descendant remains explicit");

            var incompatible = new ChatSession();
            incompatible.Artifacts.Add(new ChatArtifact
            {
                Id = "duplicate-revision-a",
                Kind = ChatArtifactKinds.HtmlWorkspace,
                Revision = 1
            });
            incompatible.Artifacts.Add(new ChatArtifact
            {
                Id = "duplicate-revision-b",
                Kind = ChatArtifactKinds.HtmlWorkspace,
                Revision = 1
            });
            var artifactCount = incompatible.Artifacts.Count;
            var error = RuntimeThrows<InvalidOperationException>(() =>
                HtmlWorkspaceToolService.UpsertFile(incompatible, "index.html", "html", "must not write", true));
            AssertTrue(error.Message.IndexOf("ambiguous", StringComparison.OrdinalIgnoreCase) >= 0,
                "ambiguous lineage requires reset");
            AssertEqual(artifactCount, incompatible.Artifacts.Count, "rejected lineage appends no artifact");
            AssertEqual(0, incompatible.HtmlWorkspace.Files.Count, "rejected lineage mutates no workspace file");
        }

        private static void HtmlResourceReferencesSurviveArchivalAndBoundedReads()
        {
            WithNativeToolFixture(fixture =>
            {
                var executor = fixture.Executor;
                var session = fixture.Session;
                IConversationStore store = fixture.Router;
                var owner = HtmlFixtureOwner(executor);
                var skill = LoadSkillResponse("skills.html.workspace.authoring");
                var created = RunNativeToolScript(fixture, new[] {
                    skill, NativeCall("html.workspace.create", new JObject { ["title"] = "Archive" })
                }, () => ScriptedVerifiedFinish(session, "Create the workspace.", "Created.", "Workspace created.", "html.workspace.create"));
                AssertEqual(RunViewLifecycles.Completed, created.RunViewState.Lifecycle, "Create workspace: " + created.AssistantText);
                var root = owner.List(ConversationMetadata.From(session)).Single(item => item.Kind == ChatArtifactKinds.HtmlWorkspace);
                new ArtifactWorkingSetService(owner, executor.ResourceMutations).Change(session,
                    LinkRequest(session, ChatResourceUri.CreateArtifactRevisionUri(session, root), false),
                    chat => store.Commit(chat, new ConversationCommit()));
                var target = "HTML file: index.html in " + HtmlWorkspaceTargets.Workspace(owner, session, root);
                const string prefix = "<!doctype html><html><body>before";
                var source = prefix + new string('x', 32000 - prefix.Length - "</body>".Length) + "</body></html>\r\n";
                var gateway = executor.ResourceGateway;
                var written = RunNativeToolScript(fixture, new[] {
                    skill, NativeCall("core.write", new JObject { ["target"] = target, ["content"] = source })
                }, () => ScriptedVerifiedFinish(session, "Save the source.", "Saved.", "File created.", "core.write"));
                AssertEqual(RunViewLifecycles.Completed, written.RunViewState.Lifecycle, "Write HTML: " + written.AssistantText);

                var published = gateway.Find(session, "index.html", "html").Items.Single(item => item.Type == "HTML file").Target;
                var original = gateway.ResolveIntentTarget(session, published).Reference;
                var first = gateway.Read(session, new ResourceReadRequest { Reference = original,
                    Representation = "source", MaxChars = 32000 }).Result;
                var tail = gateway.Read(session, new ResourceReadRequest { Reference = original,
                    Representation = "source", MaxChars = 32000, Cursor = first.NextCursor }).Result;
                AssertEqual(9, tail.ReturnedCharacters, "the final page contains nine characters");
                AssertEqual(source, first.Text + tail.Text, "a nine-character page does not replace the complete source");
                AssertEqual(ResourceCoverageKinds.CharacterRange, gateway.Evidence(session, tail).Single().Coverage.Kind,
                    "the final page is not whole-source evidence");

                var result = RunNativeToolScript(fixture, new[] {
                    skill,
                    NativeCall("core.read", new JObject { ["target"] = published, ["representation"] = "source" }),
                    NativeCall("core.patch", PatchArguments(published, EditSet(Edit("before", "after!"))))
                }, () => ScriptedVerifiedFinish(session, "Report the HTML edit.", "Updated index.html.",
                    "HTML source updated.", "core.read", "core.patch"));
                AssertEqual(RunViewLifecycles.Completed, result.RunViewState.Lifecycle, "Read and patch HTML: " + result.AssistantText);
                var tools = new[] { "core.write", "core.read", "core.patch" };
                var activities = session.Messages.Where(item => tools.Contains(item.Activity?.ToolId)).ToArray();
                AssertEqual(3, activities.Length, "all three tool activities are recorded");
                var expectedReferences = activities.ToDictionary(item => item.Id, item =>
                    item.ResourceRefs.Select(reference => reference.Uri + "@" + reference.Revision).ToArray());
                AssertTrue(activities.All(item => item.ResourceRefs.Any() && item.ResourceRefs.All(reference => reference.IsExact)),
                    "runtime supplies exact resource links");
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, owner);
                store.Commit(session, new ConversationCommit());
                var reopened = OpenDocumentJournal(fixture.Paths, session).Load(session.Id);
                foreach (var current in new[] { session, reopened })
                {
                    var read = current.Messages.Single(item => item.ToolName == "core.read" && item.ExecutionProgress != null);
                    AssertTrue(read.ResultPayload != null && read.ResultBody?.Kind == ToolResultBodyKind.ResourceText,
                        "the journal retains the exact read body in CAS");
                    AssertEqual(source, executor.Payloads.ReadText(read.ResultPayload.ToBlobReference()),
                        "the archived read retains the original HTML");
                    var activity = current.Messages.Single(item => item.Activity?.ToolId == "core.read").Activity;
                    AssertTrue(activity.DataJson == null && !read.Content.Contains(prefix),
                        "the activity and terminal metadata omit the inline source");
                    var presentation = new ToolResultPresentationService(null, executor.Payloads)
                        .Read(current, read.RunId, read.ToolCallId);
                    AssertContains(presentation.RawJson, prefix, "details load the original source from the retained read");
                    ChatResourceReferenceService.LinkMessageResources(current, 0);
                    ChatResourceReferenceService.LinkMessageResources(current, 0);
                    foreach (var expected in expectedReferences)
                    {
                        var message = current.Messages.Single(item => item.Id == expected.Key);
                        AssertTrue(expected.Value.SequenceEqual(message.ResourceRefs.Select(item => item.Uri + "@" + item.Revision)),
                            "relink preserves exact write/read/patch references without duplication or body hydration");
                    }
                    AssertEqual(source.Replace("before", "after!"), current.HtmlWorkspace.Files.Single().Content,
                        "save and replay preserve the complete HTML after a bounded read and patch");
                    var historical = gateway.ReadWhole(current, original, "source").Result;
                    AssertEqual(source, historical.Text, "historical reference still reads the complete original source");
                }

                // Simulate the interval after terminal commit and before the model-facing message is projected.
                var terminal = reopened.Messages.Single(item => item.ToolName == "core.read" && item.ExecutionProgress != null);
                reopened.Messages.Remove(terminal);
                var interrupted = new ToolResultPresentationService(null, executor.Payloads)
                    .Read(reopened, terminal.RunId, terminal.ToolCallId, fixture.Router);
                AssertContains(interrupted.RawJson, prefix, "the exact journal result remains available after interrupted projection");
                AssertTrue(fixture.Journal.ReadActivitySource(reopened.Id, terminal.RunId, terminal.ToolCallId, "other") == null,
                    "another activity cannot claim the retained source");
            });
        }

        private static void HtmlWorkspaceMessagesUseCanonicalResourceReferences()
        {
            var empty = new ChatSession();
            var emptyId = HtmlWorkspaceArtifactService.CaptureCurrent(empty, "Before chat turn");
            AssertTrue(string.IsNullOrWhiteSpace(emptyId), "empty pre-turn workspace needs no artifact");
            AssertEqual(0, empty.Artifacts.Count, "empty pre-turn workspace creates no artifact");

            var session = new ChatSession();
            var executor = new HtmlWorkspaceToolService();
            var write = new ToolInvocation { ToolId = HtmlWorkspaceToolCatalog.WriteFileToolId };
            write.Arguments["path"] = "index.html";
            write.Arguments["content"] = "<h1>Report</h1>";
            var htmlMutation = HtmlWorkspaceMutation.ForEditor(session);
            var writeResult = executor.Execute(
                write.ToolId, write.Arguments, htmlMutation, delegate { },
                CancellationToken.None);
            htmlMutation.ProjectEditor();
            AssertEqual(HtmlWorkspaceOutcomeStatus.Ok, writeResult.Status,
                "html mutation succeeds");
            var revisionId = session.ActiveHtmlArtifactId;

            var writeMessage = new ChatMessage
            {
                Role = "assistant",
                RunId = "html-origin-run",
                HtmlWorkspaceCheckpoint = HtmlCheckpoint(session, revisionId),
                Activity = new ChatActivity { ToolId = write.ToolId, DataJson = writeResult.Data.ToString(Newtonsoft.Json.Formatting.None) }
            };
            var published = session.Artifacts.Single(item => item.Id == revisionId);
            published.RunId = writeMessage.RunId;
            published.SourceMessageId = writeMessage.Id;
            var fileResource = new ResourceGatewayService()
                .List(session, "chat", ChatHtmlResourceCatalog.FileKind, null, 10)
                .Items.Single();
            var read = new ToolInvocation
            {
                ToolId = ResourceToolCatalog.ReadToolId,
                Arguments = { ["target"] = "HTML file: index.html", ["representation"] = "source" }
            };
            var readResult = ReadResource(
                new ResourceGatewayService(),
                session,
                fileResource.Reference.Uri,
                "source",
                null,
                8000).Result;
            var readMessage = new ChatMessage
            {
                Role = "assistant",
                HtmlWorkspaceCheckpoint = HtmlCheckpoint(session, revisionId),
                ResourceRefs = new List<ResourceRef> { fileResource.Reference.Copy() },
                Activity = new ChatActivity { ToolId = read.ToolId, DataJson = Newtonsoft.Json.JsonConvert.SerializeObject(readResult) }
            };
            var duplicateMutationMessage = new ChatMessage
            {
                Role = "assistant",
                RunId = writeMessage.RunId,
                HtmlWorkspaceCheckpoint = HtmlCheckpoint(session, revisionId),
                Activity = new ChatActivity { ToolId = HtmlWorkspaceToolCatalog.WriteFileToolId, DataJson = writeResult.Data.ToString(Newtonsoft.Json.Formatting.None) }
            };
            session.Messages.Add(writeMessage);
            session.Messages.Add(duplicateMutationMessage);
            session.Messages.Add(readMessage);

            writeMessage.Activity.DataJson = null;
            ChatResourceReferenceService.LinkMessageResources(session, 0);

            AssertTrue(ReferencesArtifact(session, writeMessage, revisionId), "published origin links its canonical revision without an inline result body");
            AssertTrue(!ReferencesArtifact(session, duplicateMutationMessage, revisionId), "copied mutation JSON cannot claim another activity's revision");
            AssertEqual(fileResource.Reference.Uri, readMessage.ResourceRefs.Single().Uri,
                "html read preserves its exact member without promoting the checkpoint to a root mutation reference");
        }
    }
}
