using RNAssistant.Core.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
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
        private static void SharedMarkdownLifecycle()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var a = NewSession(adapter);
                executor.BindResourceAuthority(a);
                var journal = new ConversationJournal(paths, "document:" + a.DocumentAuthorityId);
                IConversationStore store = journal;
                var resources = new ResourceJournal(paths);
                var artifacts = new DocumentArtifactStore(resources, resources, executor.Payloads);
                var links = new ArtifactWorkingSetService(artifacts, resources);
                var library = new ArtifactCatalogService(new DocumentAuthorityRegistry(paths), artifacts, links, resources, executor.Payloads);
                Action<ChatSession> persist = chat => store.Commit(chat, new ConversationCommit());
                var catalog = executor.GetControllerTools().ToList();
                Func<ChatSession, string, string, ToolRunResult> save = (chat, targetName, markdown) =>
                    executor.ExecuteManual(Command(ResourceMutationToolCatalog.Write, "target", targetName, "content", markdown),
                        catalog, new AppSettings(), false, true, chat);
                var body = "# Архитектура\r\n\r\n" + new string('Ж', 40000) + "\n```csharp\nvar path = @\"C:\\docs\";\n```\n";
                var created = save(a, "note: Architecture.md", body);
                AssertTrue(created.Success, "native authored Markdown creation: " + created.Message);
                var first = a.Artifacts.Single(item => item.Kind == ChatArtifactKinds.Markdown);
                var exact = ChatResourceUri.CreateArtifactRevision(a, first);
                var logical = MarkdownDocumentIdentity.Identity(a, MarkdownDocumentIdentity.LogicalId(first.Id));
                var target = (string)JObject.Parse(created.DataJson)["target"];
                AssertTrue(!created.DataJson.Contains(body) && !created.DataJson.Contains("rna://"), "model result is compact and semantic");
                AssertTrue(string.IsNullOrEmpty(a.ActivePlanDocumentArtifactId) && string.IsNullOrEmpty(a.ActiveHtmlArtifactId), "MD never occupies Plan or HTML selection");
                a.Messages.Add(new ChatMessage { Role = "assistant", Content = "Documentation", ResourceRefs = new List<ResourceRef> { exact } });
                store.Commit(a, new ConversationCommit(a.Messages));
                var b = NewSession(adapter); b.DocumentAuthorityId = a.DocumentAuthorityId;
                var found = executor.ResourceGateway.Find(b, "Architecture", "document");
                AssertEqual(target, found.Items.Single().Target, "another chat discovers the same exact target");
                AssertContains(found.Items.Single().Description, "Architecture.md", "the note description is available for discovery");
                links.Change(b, LinkRequest(b, exact.Uri, false), persist);
                b = store.Load(b.Id);
                var currentRead = executor.ResourceGateway.Read(b, new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 32000 });
                var reconstructed = currentRead.Result.Text;
                var page = currentRead;
                for (var count = 0; page.Result.NextCursor != null && count < 8; count++)
                {
                    page = executor.ResourceGateway.Read(b, new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 32000, Cursor = page.Result.NextCursor });
                    reconstructed += page.Result.Text;
                }
                AssertTrue(page.Result.Complete, "bounded Markdown pages reach a complete representation");
                AssertEqual(body, reconstructed, "complete Unicode Markdown survives another chat and reload");
                AssertTrue(currentRead.Result.Resource.Dependencies.Any(item => item.Kind == "current-state" && item.Resource.Identity.Equals(logical)), "reads carry the shared logical-head dependency");
                var updated = save(b, target, "# Updated\n\nSecond version.\n");
                AssertTrue(updated.Success, "second chat edits the same MD: " + updated.Message);
                var currentTarget = (string)JObject.Parse(updated.DataJson)["target"];
                var stale = save(a, target, "# Must not overwrite");
                AssertTrue(!stale.Success, "an old semantic snapshot target is rejected: " + stale.DataJson);
                AssertEqual("resource_target_not_found", (string)JObject.Parse(stale.DataJson)["code"], "the missing exact target is reported");
                AssertEqual(1, library.List(b, new ArtifactCatalogRequest { Scope = "document", ChatId = b.Id })
                    .Items.Count(item => item.Kind == ChatArtifactKinds.Markdown), "stale writes cannot create a second note");
                AssertEqual(body, artifacts.Read(ConversationMetadata.From(b), exact).InlineText, "first revision remains exact");
                AssertContains(executor.ResourceGateway.Read(b, new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 128 }).Result.Text,
                    "# Архитектура", "common Gateway still reads historical Markdown after logical-head drift");
                var head = artifacts.CurrentSnapshot(b, logical);
                AssertTrue(head.Uri != exact.Uri, "edit publishes a new shared head");
                var c = NewSession(adapter); c.DocumentAuthorityId = b.DocumentAuthorityId;
                var writers = new[] { b, c }.Select((chat, index) => Task.Run(() => save(chat, currentTarget, "# Writer " + index))).ToArray();
                Task.WaitAll(writers);
                AssertEqual(1, writers.Count(task => task.Result.Success), "competing MD writers publish one child");
                AssertEqual(3, artifacts.SnapshotHistory(ConversationMetadata.From(b), MarkdownDocumentIdentity.LogicalId(first.Id)).Count, "stale refusal adds no revision");
                var current = artifacts.Read(ConversationMetadata.From(b), artifacts.CurrentSnapshot(b, logical));
                currentTarget = ResourceGatewayService.IntentTarget(new ResourceDescriptor { Kind = current.Kind, Title = current.Title, CreatedUtc = current.CreatedUtc });
                var restored = executor.ExecuteManual(Command(ResourceMutationToolCatalog.Restore, "target", currentTarget, "version", 1),
                    catalog, new AppSettings(), false, true, b);
                AssertTrue(restored.Success, "restore through the same document authority: " + restored.Message);
                var restoredRef = artifacts.CurrentSnapshot(b, logical);
                var restoredArtifact = artifacts.Read(ConversationMetadata.From(b), restoredRef);
                AssertEqual(body, restoredArtifact.InlineText, "restore preserves every source character");
                AssertEqual(current.Id, restoredArtifact.ParentArtifactId, "restore advances causal parent");
                AssertEqual(exact.Uri, executor.ResourceAuthority.Revisions.GetRevision(executor.ResourceAuthority.Scope(b, true), restoredRef).RestoredFrom.Uri,
                    "restore retains exact source provenance");
                var independent = library.Import(b, System.Text.Encoding.UTF8.GetBytes("# Independent"), "Architecture.md",
                    "text/markdown", Guid.NewGuid().ToString("N"));
                AssertEqual(first.Title, independent.Title, "independent Markdown documents can share a title");
                AssertEqual(2, library.List(b, new ArtifactCatalogRequest { Scope = "document", ChatId = b.Id }).Items.Count(item => item.Kind == ChatArtifactKinds.Markdown), "independent MD resources remain distinct");
                // Older builds could create a note whose literal title is a stale target.
                var collision = artifacts.ImportAuthored(b, null, target.Substring("note: ".Length), "# Separate",
                    ChatArtifactKinds.Markdown, Guid.NewGuid().ToString("N"));
                AssertTrue(!save(b, target, "# Wrong document").Success, "a dated target never binds by title alone");
                var collisionId = MarkdownDocumentIdentity.LogicalId(collision.Id);
                AssertEqual(1, artifacts.SnapshotHistory(ConversationMetadata.From(b), collisionId).Count,
                    "the same-title note did not receive the stale edit");
                var collisionTarget = executor.ResourceGateway.Find(b, "Architecture", "document").Items
                    .Single(item => item.Reference.Uri == ChatResourceUri.CreateArtifactRevisionUri(b, collision)).Target;
                var recovered = save(b, collisionTarget, "# Recovered");
                AssertTrue(recovered.Success, "the same-title note remains editable by its full target: " + recovered.Message);

                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths), artifacts);
                var original = ingestion.Stage(ConversationMetadata.From(b), "uploaded.md", "text/markdown", System.Text.Encoding.UTF8.GetBytes("# Immutable original"));
                var originalMessage = new ChatMessage { Role = "user", Content = "Original", Attachments = ingestion.LoadDrafts(b, new[] { original.Id }).ToList() };
                b.Messages.Add(originalMessage); ingestion.CommitAndLink(b, originalMessage, 0);
                var originalTarget = executor.ResourceGateway.Find(b, "uploaded.md", "document").Items.Single().Target;
                AssertTrue(!save(b, originalTarget, "# Must stay original").Success, "a .md extension never grants mutation authority to an uploaded original");
                store.Commit(b, ConversationCommit.UserInput(originalMessage));
                var fork = ForkSharedJournal(paths, journal, resources, store.Load(a.Id), 1);
                AssertEqual(exact.Uri, store.Load(fork.Id).Messages.Single().ResourceRefs.Single().Uri, "fork retains historical document identity");
                b = OpenDocumentJournal(paths, b).Load(b.Id);
                AssertEqual(4, artifacts.SnapshotHistory(ConversationMetadata.From(b), MarkdownDocumentIdentity.LogicalId(first.Id)).Count,
                    "library reload reconstructs complete committed MD history");
                AssertTrue(b.Artifacts.Any(item => item.Id == restoredArtifact.Id) &&
                    b.Artifacts.Where(item => MarkdownDocumentIdentity.LogicalId(item.Id) != null).All(item => item.InlineText == null),
                    "opening a chat retains the linked Markdown metadata without loading bodies");
                links.Change(b, LinkRequest(b, restoredRef.Uri, true), persist);
                AssertTrue(ArtifactWorkingSet.IsDetached(b, restoredArtifact), "unlink applies to the entire logical MD");
                AssertEqual(restoredRef.Uri, artifacts.CurrentSnapshot(b, logical).Uri, "unlink preserves document head");
                AssertTrue(store.Delete(a.Host, a.DocumentKey, a.Id), "delete the originating chat before collection");
                var gc = CasService(paths, new ChatStore(paths), new VbaJournalStore(paths), () => StorageProtector.None).Collect();
                AssertTrue(gc.Completed && gc.Health.MissingBlobCount == 0, "origin deletion and GC preserve document bytes");
                var reopened = new ResourceJournal(paths);
                var retained = new DocumentArtifactStore(reopened, reopened, new ChatBlobStore(paths));
                AssertEqual(body, retained.Read(ConversationMetadata.From(b), exact).InlineText, "history survives a fresh store");
                var foreign = NewSession(adapter); foreign.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                RuntimeThrows<System.IO.InvalidDataException>(() => artifacts.Read(ConversationMetadata.From(foreign), exact));
                links.Change(c, LinkRequest(c, restoredRef.Uri, false), persist);
                System.IO.File.Delete(executor.Payloads.PathFor(restoredArtifact.ContentSha256));
                RuntimeThrows<System.IO.InvalidDataException>(() => artifacts.Read(ConversationMetadata.From(c), restoredRef));
                links.Change(c, LinkRequest(c, restoredRef.Uri, true), persist);
                AssertTrue(ArtifactWorkingSet.IsDetached(c, restoredArtifact), "missing MD bytes never prevent unlinking the chat reference");
                AssertEqual(0, resources.Unresolved().Count, "all MD effects and refusals are terminal");
            });
        }

        private static void SharedMarkdownImportedRevision()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.BindResourceAuthority(session);
                var resources = new ResourceJournal(FixturePaths.Value);
                var artifacts = new DocumentArtifactStore(resources, resources, executor.Payloads);
                var library = new ArtifactCatalogService(new DocumentAuthorityRegistry(FixturePaths.Value), artifacts,
                    new ArtifactWorkingSetService(artifacts, resources), resources, executor.Payloads);
                const string original = "# Imported\r\n\r\nИсходный текст\r\n";
                var imported = library.Import(session, System.Text.Encoding.UTF8.GetBytes(original), "Guide.md",
                    "text/markdown", Guid.NewGuid().ToString("N"));
                var logical = MarkdownDocumentIdentity.Identity(session, MarkdownDocumentIdentity.LogicalId(imported.Id));
                var tools = executor.GetControllerTools().ToList();
                var target = executor.ResourceGateway.Find(session, imported.Title, "document").Items.Single().Target;
                var edit = executor.ExecuteManual(Command(ResourceMutationToolCatalog.Write, "target", target, "content", "# Edited"),
                    tools, new AppSettings(), false, true, session);
                AssertTrue(edit.Success, "an imported note can be edited without a description: " + edit.Message);
                var edited = executor.ResourceGateway.Find(session, imported.Title, "document").Items.Single();
                AssertEqual(imported.Title, edited.Description, "the first edit uses the title as the description");

                var restore = executor.ExecuteManual(Command(ResourceMutationToolCatalog.Restore, "target", edited.Target, "version", 1),
                    tools, new AppSettings(), false, true, session);
                AssertTrue(restore.Success, "restore the original import: " + restore.Message);
                var restored = artifacts.Read(ConversationMetadata.From(session), artifacts.CurrentSnapshot(session, logical));
                AssertEqual(original, restored.InlineText, "restore preserves the imported text and line endings");
                var again = executor.ExecuteManual(Command(ResourceMutationToolCatalog.Write,
                    "target", (string)JObject.Parse(restore.DataJson)["target"], "content", "# Revised"),
                    tools, new AppSettings(), false, true, session);
                AssertTrue(again.Success, "the restored import remains editable: " + again.Message);
            });
        }

        private static void SharedMarkdownKernelReplay()
        {
            WithOfficeJournalScope("Word", ".docx", (paths, adapter, identities, router, sessions) =>
            {
                IConversationStore store = router;
                var resources = new ResourceJournal(paths);
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    resourceAuthorityStore: resources, resourceMutationJournal: resources,
                    resourceOrigin: router.MutationOrigin, persistResourceFacts: store.Commit);
                var body = "# Detailed documentation\r\n" + new string('x', 40000) + "\nEnd.\n";
                var responses = new Queue<string>(new[] {
                    ModelProtocolWire.WriteAcceptedCall("Save the requested complete documentation.",
                        "I will save the complete documentation as a reusable Markdown document.",
                        new ConversationToolCall { Name = ResourceMutationToolCatalog.Write,
                            Arguments = new JObject { ["target"] = "note: Detailed.md", ["content"] = body } }) });
                var session = sessions.CreatePersistentChat("Markdown");
                var finishCount = 0;
                var service = new ConversationRunService(adapter, executor, store, router,
                    (settings, messages, options, stream, token) => Task.FromResult(new LlmCompletionResult {
                        Content = responses.Count > 0 ? responses.Dequeue() : ++finishCount == 1
                            ? ScriptedVerifiedFinish(session, "The document save completed.", "Documentation saved.",
                                "Detailed documentation was saved.", ResourceMutationToolCatalog.Write)
                            : throw new InvalidOperationException("Unexpected model request after Markdown finish.")
                    }), null);
                var result = service.ExecuteWithApprovalsAsync(ChatModes.Agent, "Create detailed Markdown documentation.", session, NewContext(adapter),
                    new AppSettings { AutoConfirmToolActions = true, ContextWindowOverrideTokens = 131072 },
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), null).GetAwaiter().GetResult();
                AssertEqual(RunViewLifecycles.Completed, result.RunViewState.Lifecycle, "the agent writes Markdown through core.write: " + result.AssistantText);
                AssertEqual(1, finishCount, "Markdown run accepts one evidence-citing finish");
                var replayed = AssertKernelReplay(session, OpenDocumentJournal(FixturePaths.Value, session));
                var owner = new DocumentArtifactStore(resources, resources, executor.Payloads);
                var artifact = replayed.Artifacts.Single(item => item.Kind == ChatArtifactKinds.Markdown);
                AssertTrue(artifact.InlineText == null, "replay remains metadata-only for Markdown");
                AssertEqual(body, owner.Read(ConversationMetadata.From(replayed), ChatResourceUri.CreateArtifactRevision(replayed, artifact)).InlineText,
                    "large accepted-call text survives publication, event replay and exact CAS read");
                AssertTrue(replayed.ArtifactLinks.Any(link => !link.Detached && link.Reference.Uri == ChatResourceUri.CreateArtifactRevisionUri(replayed, artifact)),
                    "the agent persists a document link without duplicate body ownership");
            });
        }

        private static void SharedMarkdownPreparedGuards()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var definition = executor.GetControllerTools().Single(item => item.Id == ResourceMutationToolCatalog.Write);
                var runtime = executor.CreateNativeRuntime(session, new[] { definition },
                    new AppSettings { AutoConfirmToolActions = true }, ChatModes.Agent, false, manualRun: true);
                var records = new List<ToolExecutionRecord>();
                foreach (var id in new[] { "batch-a", "batch-b" })
                {
                    var call = new ToolCall(id, definition.Id, new JObject {
                        ["target"] = "note: " + id + " [created yesterday]", ["content"] = "# Content"
                    }.ToString(Formatting.None));
                    var batchContext = new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "same-model-step", DateTime.UtcNow, false, 2);
                    var record = runtime.ExecuteAsync(batchContext, CancellationToken.None).GetAwaiter().GetResult();
                    AssertEqual(ToolExecutionOutcome.Ok, record.Outcome, "two calls in one model step remain independent: " + record.Result?.Message);
                    AssertTrue(ReferenceEquals(batchContext, record.Context), "preparation preserves the kernel execution identity");
                    records.Add(record);
                }
                AssertEqual(2, session.Artifacts.Select(item => MarkdownDocumentIdentity.LogicalId(item.Id)).Distinct().Count(), "operation receipts include runtime call identity");
                var target = (string)JObject.Parse(records[0].Result.DataJson)["target"];
                var args = new JObject { ["target"] = target, ["content"] = "# Next" }.ToString(Formatting.None);
                var staleCall = new ToolCall("stale-prepared", definition.Id, args);
                var approval = executor.CreateNativeRuntime(session, new[] { definition }, new AppSettings(), ChatModes.Agent, false,
                    (execution, preparation) => "pending", manualRun: true);
                var pending = ExecuteNative(approval, staleCall, approval.Describe(staleCall));
                AssertEqual(ToolExecutionOutcome.AwaitingConfirmation, pending.Outcome, "prepare the observed Markdown base: " + pending.Result?.Message);
                var winnerCall = new ToolCall("winner", definition.Id, args);
                var winner = ExecuteNative(runtime, winnerCall, runtime.Describe(winnerCall));
                AssertEqual(ToolExecutionOutcome.Ok, winner.Outcome, "intervening writer succeeds: " + winner.Result?.Message);
                var rejected = approval.ExecuteAsync(new ToolExecutionContext(staleCall, pending.Context.Policy,
                    "run", "turn", staleCall.Id, DateTime.UtcNow, true, 1, pending.PreparedStateJson),
                    CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolDispatchEvidence.NotDispatched, rejected.Evidence.Dispatch, "stale approval never dispatches");
                AssertContains(rejected.Result.DataJson, "RESOURCE_REVISION_CHANGED", "exact prepared base is rechecked");
                session.MutationPolicy = MutationPolicy.Deny;
                var readOnly = executor.CreateNativeRuntime(session, new[] { definition }, new AppSettings(), ChatModes.Agent, false);
                var deniedCall = new ToolCall("denied", definition.Id, new JObject {
                    ["target"] = "note: New", ["content"] = "# Denied"
                }.ToString(Formatting.None));
                var denied = ExecuteNative(readOnly, deniedCall, readOnly.Describe(deniedCall));
                AssertEqual(ToolExecutionOutcome.Error, denied.Outcome, "Deny remains read-only");
                AssertEqual(ToolDispatchEvidence.NotDispatched, denied.Evidence.Dispatch, "Deny stops creation before dispatch");
                AssertEqual(0, new ResourceJournal(FixturePaths.Value).Unresolved().Count, "stale preparation never crosses dispatch");
            });
        }

        private static void SharedMarkdownFailedLink()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    persistResourceFacts: (saved, commit) => { throw new System.IO.IOException("Injected link save failure."); });
                var session = NewSession(adapter);
                var definition = executor.GetControllerTools().Single(item => item.Id == ResourceMutationToolCatalog.Write);
                var runtime = executor.CreateNativeRuntime(session, new[] { definition }, new AppSettings { AutoConfirmToolActions = true },
                    ChatModes.Agent, false, manualRun: true);
                var call = new ToolCall("md-failed-link", ResourceMutationToolCatalog.Write,
                    new JObject { ["target"] = "note: Guide", ["content"] = "# Guide\nRetained" }.ToString(Formatting.None));
                var failure = RuntimeThrows<System.IO.IOException>(() => ExecuteNative(runtime, call, runtime.Describe(call)));
                AssertEqual("Injected link save failure.", failure.Message, "publication reached the chat-link save");
                session.Artifacts.Clear(); session.ArtifactLinks.Clear();
                var retry = ExecuteNative(runtime, call, runtime.Describe(call));
                AssertContains(retry.Result.DataJson, "markdown_attempt_already_published", "lost chat link cannot replay a published operation");
                AssertEqual(ToolDispatchEvidence.NotDispatched, retry.Evidence.Dispatch, "duplicate creation rejected before dispatch");
                var owner = new DocumentArtifactStore(executor.ResourceAuthority.Store, executor.ResourceAuthority.Revisions, executor.Payloads);
                var metadata = ConversationMetadata.From(session);
                var published = owner.List(metadata).Single();
                AssertEqual("# Guide\nRetained", owner.Read(metadata, ChatResourceUri.CreateArtifactRevision(session, published)).InlineText,
                    "one complete publication survives the failed chat link");
            });
        }
    }
}
