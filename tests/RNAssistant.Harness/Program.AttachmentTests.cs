using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Services;
using RNAssistant.Office.Contracts;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void AttachmentExtractsOfficeFormats()
        {
            var word = OfficeZip(new Dictionary<string, string> {
                { "word/document.xml", "<w:document xmlns:w='w'><w:body><w:p><w:r><w:t>Oil production</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>Issue</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>Decision</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>" }
            });
            AssertContains(AttachmentStore.ReadContent("report.docx", word).Text,
                "Oil production", "Word paragraph");
            AssertContains(AttachmentStore.ReadContent("report.docx", word).Text,
                "Issue | Decision", "Word table cells");
            var workbook = OfficeZip(new Dictionary<string, string> {
                { "xl/workbook.xml", "<workbook xmlns:r='rel'><sheets><sheet name='Field A' r:id='r1'/></sheets></workbook>" },
                { "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>" },
                { "xl/sharedStrings.xml", "<sst><si><t>Shutdown</t></si></sst>" },
                { "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row><c r='B2' t='s'><v>0</v></c></row></sheetData></worksheet>" }
            });
            var cells = AttachmentStore.ReadContent("issues.xlsx", workbook).Text;
            AssertContains(cells, "[Sheet: Field A]", "Excel sheet provenance");
            AssertContains(cells, "B2=Shutdown", "Excel shared string and address");
            var slides = OfficeZip(new Dictionary<string, string> {
                { "ppt/slides/slide2.xml", "<p:sld xmlns:p='p' xmlns:a='a'><a:p><a:r><a:t>Decision</a:t></a:r></a:p></p:sld>" },
                { "ppt/notesSlides/notesSlide2.xml", "<p:notes xmlns:p='p' xmlns:a='a'><a:p><a:r><a:t>Follow up</a:t></a:r></a:p></p:notes>" }
            });
            var deck = AttachmentStore.ReadContent("review.pptx", slides).Text;
            AssertContains(deck, "Decision", "slide text");
            AssertContains(deck, "Follow up", "speaker notes");
            var rejected = false;
            try { AttachmentStore.ReadContent("wrong.docx", workbook); }
            catch (InvalidOperationException) { rejected = true; }
            AssertTrue(rejected, "extension mismatch is not silently accepted");
        }

        private static byte[] OfficeZip(IDictionary<string, string> entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    foreach (var entry in entries)
                    {
                        using (var writer = new StreamWriter(zip.CreateEntry(entry.Key).Open()))
                            writer.Write(entry.Value);
                    }
                return stream.ToArray();
            }
        }

        private static void AttachmentPreservesSpreadsheetOriginals()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var zip = OfficeZip(new Dictionary<string, string> { { "xl/workbook.bin", "binary workbook fixture" } });
                var ole = new byte[] { 0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1, 1, 2 };
                foreach (var format in new[] {
                    new { Name = "data.xlsm", Bytes = zip, Mime = "application/vnd.ms-excel.sheet.macroEnabled.12" },
                    new { Name = "data.xlsb", Bytes = zip, Mime = "application/vnd.ms-excel.sheet.binary.macroEnabled.12" },
                    new { Name = "data.ods", Bytes = zip, Mime = "application/vnd.oasis.opendocument.spreadsheet" },
                    new { Name = "data.xls", Bytes = ole, Mime = "application/vnd.ms-excel" },
                    new { Name = "data.xlt", Bytes = ole, Mime = "application/vnd.ms-excel" },
                    new { Name = "data.xltx", Bytes = zip, Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.template" },
                    new { Name = "data.xltm", Bytes = zip, Mime = "application/vnd.ms-excel.template.macroEnabled.12" },
                    new { Name = "data.xlam", Bytes = zip, Mime = "application/vnd.ms-excel.addin.macroEnabled.12" }
                })
                {
                    var staged = store.Import(format.Name, "application/octet-stream", format.Bytes, "spreadsheet-chat");
                    AssertEqual("file", staged.Kind, format.Name + " is an exact raw original");
                    AssertEqual(format.Mime, staged.ContentType, format.Name + " MIME");
                    AssertTrue(store.ReadBytes(staged).SequenceEqual(format.Bytes), format.Name + " keeps all bytes");
                    AssertEqual(null, staged.ExtractedTextPath, format.Name + " is not falsely described as extracted text");
                }
                RuntimeThrows<InvalidOperationException>(() => store.Import("fake.xlsb", "application/octet-stream",
                    System.Text.Encoding.UTF8.GetBytes("not a workbook"), "spreadsheet-chat"));
                AssertEqual("text", store.Import("data.fods", "application/xml",
                    System.Text.Encoding.UTF8.GetBytes("<office:document/>"), "spreadsheet-chat").Kind,
                    "flat ODS remains a text original");
            });
        }

        private static void AttachmentImportCommitDelete()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var attachment = store.Import(
                    "notes.txt",
                    "text/plain",
                    System.Text.Encoding.UTF8.GetBytes("hello attachment"),
                    "chat-a");
                store.SaveDraftMetadata(attachment);
                var drafts = store.LoadDrafts(new[] { attachment.Id }, "chat-a");
                AssertEqual(1, drafts.Count, "draft count");
                AssertEqual("hello attachment", drafts[0].ExtractedText, "extracted text");
                AssertEqual(0, Directory.GetFiles(paths.ChatBlobDirectory, "*.blob", SearchOption.AllDirectories).Length,
                    "staging and draft reads do not write CAS before send");
                var wrongChatRejected = false;
                try
                {
                    store.LoadDrafts(new[] { attachment.Id }, "chat-b");
                }
                catch (InvalidOperationException)
                {
                    wrongChatRejected = true;
                }
                AssertTrue(wrongChatRejected, "resource draft is scoped to its chat");

                var stagedPath = Path.Combine(paths.AttachmentDirectory, attachment.RelativePath);
                var originalPath = attachment.RelativePath;
                attachment.RelativePath = Path.Combine("staging", attachment.Id + ".meta.json");
                store.SaveDraftMetadata(attachment);
                RuntimeThrows<InvalidOperationException>(() => store.LoadDrafts(new[] { attachment.Id }, "chat-a"));
                attachment.RelativePath = originalPath;

                var originalSidecar = attachment.ExtractedTextPath;
                attachment.ExtractedTextPath = Path.Combine("staging", attachment.Id + ".meta.json");
                store.SaveDraftMetadata(attachment);
                RuntimeThrows<InvalidOperationException>(() => store.LoadDrafts(new[] { attachment.Id }, "chat-a"));
                attachment.ExtractedTextPath = originalSidecar;
                store.SaveDraftMetadata(attachment);

                File.AppendAllText(stagedPath, " changed");
                RuntimeThrows<InvalidOperationException>(() => store.LoadDrafts(new[] { attachment.Id }, "chat-a"));
                var message = new ChatMessage { Role = "user", Content = "analyze", Attachments = drafts };
                RuntimeThrows<InvalidOperationException>(() => store.CommitToCas(message));
                File.WriteAllBytes(stagedPath, System.Text.Encoding.UTF8.GetBytes("hello attachment"));

                store.CommitToCas(message);
                AssertTrue(store.ReadBytes(message.Attachments[0]).Length > 0, "committed bytes");
                AssertTrue(File.Exists(Path.Combine(paths.AttachmentDirectory, "staging", attachment.Id + ".meta.json")), "draft retained until durable save");
                store.DeleteDrafts(message);
                AssertTrue(!File.Exists(Path.Combine(paths.AttachmentDirectory, "staging", attachment.Id + ".meta.json")), "draft deleted after durable save");
                AssertTrue(store.ReadBytes(message.Attachments[0]).Length > 0, "committed bytes survive draft cleanup");
                store.DeleteMessage(message);
                AssertTrue(store.ReadBytes(message.Attachments[0]).Length > 0,
                    "logical delete does not remove shared immutable blob");
                AssertTrue(!string.IsNullOrWhiteSpace(message.Attachments[0].ContentSha256),
                    "committed attachment has content hash");
                AssertTrue(string.IsNullOrWhiteSpace(message.Attachments[0].DraftChatId),
                    "staging ownership is removed from committed resource metadata");
            });
        }

        private static void HtmlVisualSelectionPinsSourceAndRejectsStaleDraft()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var session = NewSession(FakeOfficeAdapter.ForHost("Excel"));
                session.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var source = new ChatArtifact { Id = "html_ws_" + new string('a', 64) + "_r1_12345678", Kind = ChatArtifactKinds.HtmlWorkspace,
                    Title = "Sample page", Revision = 1, DocumentAuthorityId = session.DocumentAuthorityId, InlineText = "{}", MimeType = "application/json" };
                session.Artifacts.Add(source);
                session.ActiveHtmlArtifactId = source.Id;
                var exact = ChatResourceUri.CreateArtifactRevision(session, source);
                var documents = new ChatStore(paths).DocumentArtifacts;
                documents.RetainAuthoredSnapshot(session, source, "selection-fixture", "selection-fixture");
                var authority = new ResourceAuthorityStore(paths); var scope = new ResourceAuthorityScopeId("document", session.DocumentAuthorityId);
                authority.Publish(new ResourceAuthorityCommit("selection-fixture", scope, 0, 1, null,
                    new[] { new ResourceHeadChange(exact.Identity, null, ResourceHeadState.Known(exact, 1, "fixture")) }, AuthorityCommitReason.InitialObservation));
                var selection = new HtmlVisualSelection {
                    Tag = "button", StableUiId = "save", Selector = "html > body > button:nth-of-type(1)",
                    Attributes = new Dictionary<string, string> { { "data-ui-id", "save" } },
                    Ancestry = new List<HtmlVisualAncestor> { new HtmlVisualAncestor { Tag = "body",
                        Attributes = new Dictionary<string, string>() } }, TextExcerpt = "Save",
                    Rect = new HtmlVisualRect { X = 10, Y = 20, Width = 80, Height = 30 },
                    Viewport = new HtmlVisualViewport { Width = 800, Height = 600, Dpr = 1 }
                };
                var bytes = HtmlVisualSelectionPolicy.Capture(selection, source.Title);
                AssertTrue(!System.Text.Encoding.UTF8.GetString(bytes).Contains(exact.Uri),
                    "model-facing selection body contains no runtime URI");
                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths),
                    new ChatStore(paths).DocumentArtifacts);
                var capture = new BrowserAnnotationCapture { Owner = new BrowserOwnerScope { Kind = BrowserOwnerKind.Document,
                    ScopeId = session.DocumentAuthorityId, ChatId = session.Id }, Source = exact,
                    Page = new HtmlVisualSourcePage { Path = "index.html", ContentRevision = source.Id + ":1" } };
                var request = new BrowserAnnotationRequest { Generation = 3, Selection = selection };
                var acceptedWire = JsonConvert.DeserializeObject<BrowserAnnotationRequest>(JsonConvert.SerializeObject(request));
                AssertEqual("save", acceptedWire.Selection.StableUiId, "Browser uses the shared Core selection contract");
                var draft = ingestion.StageBrowserVisualSelection(session, capture, request);
                AssertEqual(exact.Uri, ingestion.LoadDrafts(session, new[] { draft.Id }).Single().VisualSelectionSource.Uri,
                    "draft retains exact host-selected source");
                request.Comment = "Make the button green";
                request.AnnotationNumber = 2;
                var annotated = ingestion.StageBrowserVisualSelection(session, capture, request);
                var annotation = HtmlVisualSelectionPolicy.ReadAnnotation(new AttachmentStore(paths).ReadBytes(annotated));
                AssertEqual("Make the button green", annotation.Comment,
                    "the user's comment is in the immutable model-readable selection body");
                AssertEqual(2, annotation.AnnotationNumber, "the UI number belongs to the same body");
                request.Comment = "";
                request.AnnotationNumber = 3;
                var elementOnly = ingestion.StageBrowserVisualSelection(session, capture, request);
                AssertEqual("", HtmlVisualSelectionPolicy.ReadAnnotation(new AttachmentStore(paths).ReadBytes(elementOnly)).Comment,
                    "an element-only annotation keeps its intentionally empty comment");
                var elementOnlyDrafts = ingestion.LoadDrafts(session, new[] { elementOnly.Id });
                AssertEqual(VisualAnnotationSourceWorkflow.ElementOnlyTask,
                    VisualAnnotationSourceWorkflow.UserText("", elementOnlyDrafts),
                    "attachment-only submission has an explicit visible task");
                AssertTrue(ContextCompactionRuntime.IsReplayMessage(new ChatMessage { Role = "user", Content = "",
                    Attachments = elementOnlyDrafts.ToList() }),
                    "an accepted attachment-only turn remains in replay");
                request.Comment = new string('x', 2049);
                RuntimeThrows<InvalidOperationException>(() => ingestion.StageBrowserVisualSelection(session, capture, request));
                request.Comment = null;
                request.AnnotationNumber = 0;
                capture.Source = new ResourceRef(exact.Uri, "2");
                RuntimeThrows<InvalidOperationException>(() => ingestion.StageBrowserVisualSelection(session, capture, request));
                capture.Source = exact;
                session.ActiveHtmlArtifactId = "other-snapshot";
                AssertEqual(exact.Uri, ingestion.LoadDrafts(session, new[] { draft.Id }).Single().VisualSelectionSource.Uri,
                    "active editor selection cannot redirect an exact Browser annotation");
                session.ActiveHtmlArtifactId = source.Id;
                source.Revision = 2;
                AssertEqual("1", ingestion.LoadDrafts(session, new[] { draft.Id }).Single().VisualSelectionSource.Revision,
                    "a later projection keeps the annotation on its original published revision");
                var documentId = session.DocumentAuthorityId; session.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                RuntimeThrows<InvalidOperationException>(() => ingestion.LoadDrafts(session, new[] { draft.Id })); session.DocumentAuthorityId = documentId;
                source.Revision = 1;
                selection.Attributes["id"] = "secret-token";
                RuntimeThrows<InvalidOperationException>(() => HtmlVisualSelectionPolicy.Capture(selection, source.Title));
                selection.Attributes.Remove("id");
                selection.StableUiId = "different";
                RuntimeThrows<InvalidOperationException>(() => HtmlVisualSelectionPolicy.Capture(selection, source.Title));
                selection.StableUiId = "save";
                var message = new ChatMessage { Role = "user", Content = "Change this button",
                    Attachments = ingestion.LoadDrafts(session, new[] { draft.Id }).ToList() };
                session.Messages.Add(message);
                ingestion.CommitAndLink(session, message, 0);
                AssertTrue(message.ResourceRefs.Any(reference => reference.Uri == exact.Uri && reference.Revision == exact.Revision),
                    "accepted user message links the exact HTML source");
                AssertTrue(new AttachmentStore(paths).ReadBytes(message.Attachments.Single()).SequenceEqual(bytes),
                    "selection body is committed unchanged to existing CAS");
                var cloned = ChatCloneService.CloneMessages(new[] { message }).Single().Attachments.Single();
                AssertEqual(exact.Uri, cloned.VisualSelectionSource.Uri, "chat copy retains selection provenance");
                AssertTrue(!object.ReferenceEquals(cloned.VisualSelectionSource, message.Attachments.Single().VisualSelectionSource),
                    "chat copy detaches the source reference");
                var annotatedMessage = new ChatMessage { Role = "user", Content = "Make the button green",
                    Attachments = ingestion.LoadDrafts(session, new[] { annotated.Id }).ToList() };
                session.Messages.Add(annotatedMessage);
                ingestion.CommitAndLink(session, annotatedMessage, 1);
                var projected = ChatCloneService.CloneMessagesForBridge(session,
                    new[] { annotatedMessage }, new AttachmentStore(paths)).Single().Attachments.Single();
                AssertEqual("Make the button green", projected.VisualAnnotation.Comment,
                    "sent annotation is projected from committed CAS into browser history");
                AssertEqual(2, projected.VisualAnnotation.AnnotationNumber,
                    "sent annotation preserves its number");
                AssertEqual(capture.Context.SourceId, projected.VisualSourceArtifactId,
                    "sent annotation keeps its exact HTML source");
                AssertEqual(1, projected.VisualSourceRevision,
                    "sent annotation keeps its source revision");
                var history = ChatCloneService.ClonePreviousMessagesForBridge(session, session.Messages.Count,
                    new AttachmentStore(paths));
                AssertEqual("Make the button green", history.Messages.Last().Attachments.Single().VisualAnnotation.Comment,
                    "paged message history restores the same immutable annotation");
                var unavailableMessage = ChatCloneService.CloneMessages(new[] { annotatedMessage }).Single();
                unavailableMessage.Attachments.Single().ContentByteLength = 0;
                var unavailable = ChatCloneService.CloneMessagesForBridge(session,
                    new[] { unavailableMessage }, new AttachmentStore(paths)).Single().Attachments.Single();
                AssertTrue(unavailable.VisualAnnotationUnavailable && unavailable.VisualAnnotation == null,
                    "invalid committed metadata is visible as an unavailable annotation");

                var raw = ingestion.Stage(ConversationMetadata.From(session), "ordinary.html", "text/html",
                    System.Text.Encoding.UTF8.GetBytes("<button id='save'>Save</button>"));
                var rawMessage = new ChatMessage { Role = "user", Content = "HTML", Attachments = new List<ChatAttachment> { raw } };
                session.Messages.Add(rawMessage); ingestion.CommitAndLink(session, rawMessage, session.Messages.Count - 1);
                var rawArtifact = session.Artifacts.Single(item => item.Id == "attachment_" + raw.Id);
                var rawSource = ChatResourceUri.CreateArtifactRevision(session, rawArtifact);
                capture.Source = rawSource; capture.Page.ContentRevision = rawArtifact.Id + ":1";
                request.AnnotationNumber = 4; request.Comment = "";
                var rawDraft = ingestion.StageBrowserVisualSelection(session, capture, request);
                AssertEqual(rawSource.Uri, ingestion.LoadDrafts(session, new[] { rawDraft.Id }).Single().VisualSelectionSource.Uri,
                    "ordinary HTML needs no HTML-workspace conversion for annotation intake");
                var firstPage = capture.Context.SourceId; capture.Page.Path = "other.html";
                AssertTrue(firstPage != capture.Context.SourceId, "different pages of one bundle cannot share a reveal anchor");
                capture.Page.Path = "index.html";
                capture.Owner.ChatId = "another-chat";
                RuntimeThrows<InvalidOperationException>(() => ingestion.StageBrowserVisualSelection(session, capture, request));
                capture.Owner.ChatId = session.Id;

                var chatOwned = new ChatArtifact { Id = "copied-html", Kind = ChatArtifactKinds.HtmlWorkspace,
                    Revision = 1, Title = "Copied page" };
                var originalChatReference = ChatResourceUri.CreateArtifactRevision(session, chatOwned);
                var fork = NewSession(FakeOfficeAdapter.ForHost("Excel"));
                fork.DocumentAuthorityId = session.DocumentAuthorityId;
                fork.Artifacts.Add(chatOwned);
                var copiedMessage = new ChatMessage { Role = "user", ProtocolMessage = true,
                    Attachments = new List<ChatAttachment> { new ChatAttachment { VisualSelectionSource = originalChatReference } },
                    ResourceRefs = new List<ResourceRef> { originalChatReference } };
                fork.Messages.Add(copiedMessage);
                ChatResourceReferenceService.LinkMessageResources(fork, 0);
                var forkReference = ChatResourceUri.CreateArtifactRevision(fork, chatOwned);
                AssertEqual(forkReference.Uri, copiedMessage.Attachments.Single().VisualSelectionSource.Uri,
                    "chat-owned selection source rebases with copied history");
            });
        }

        private static void AttachmentPromotionLinksResourceBeforeModelDispatch()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var session = NewSession(adapter);
                session.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths), new ChatStore(paths).DocumentArtifacts);
                var staged = ingestion.Stage(
                    ConversationMetadata.From(session),
                    "notes.txt",
                    "text/plain",
                    System.Text.Encoding.UTF8.GetBytes("durable resource body"));
                var user = new ChatMessage
                {
                    Role = "user",
                    Content = "Прочитай файл",
                    Attachments = ingestion.LoadDrafts(session, new[] { staged.Id }).ToList()
                };
                session.Messages.Add(user);
                ingestion.CommitAndLink(session, user, 0);
                new ChatStore(paths).Save(session);

                var durable = new ChatStore(paths).Load(session.Host, session.DocumentKey, session.Id);
                var artifact = durable.Artifacts.Single(item => item.Id == "attachment_" + staged.Id);
                var uri = ArtifactUri(durable, artifact);
                var modelRequest = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).BuildPreview(
                    ChatModes.Agent,
                    user.Content,
                    adapter,
                    new ToolCatalogEntry[0],
                    new SkillDefinition[0],
                    new DocumentContext(),
                    new AppSettings(),
                    durable,
                    durable.Messages.Single().Attachments,
                    true);
                AssertTrue(modelRequest.All(item => item.Attachments.Count == 0),
                    "even small current text attachments are read explicitly through resources");
                AssertTrue(ReferencesArtifact(durable, durable.Messages.Single(), artifact.Id),
                    "uploaded resource is durably linked to the user turn");
                var flattenedRequest = FlattenSimple(modelRequest);
                AssertContains(flattenedRequest, "attachment: notes.txt",
                    "semantic resource target is materialized before model dispatch");
                AssertTrue(flattenedRequest.IndexOf(uri, StringComparison.Ordinal) < 0,
                    "this attachment's canonical resource URI remains durable and never enters model context");
                AssertTrue(string.IsNullOrWhiteSpace(durable.Messages.Single().Attachments.Single().DraftChatId),
                    "persisted attachment no longer carries draft ownership");
            });
        }

        private static void MessageAttachmentTargetsIsolateOriginals()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var paths = FixturePaths.Value;
                var session = NewSession(adapter);
                executor.BindResourceAuthority(session);
                var chats = OpenDocumentJournal(paths, session);
                var resources = new ResourceJournal(paths);
                var artifacts = new DocumentArtifactStore(resources, resources, executor.Payloads);
                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths), artifacts);
                Func<ChatSession, string, string, ChatMessage> upload = (chat, name, text) => {
                    var draft = ingestion.Stage(ConversationMetadata.From(chat), name, "text/javascript", System.Text.Encoding.UTF8.GetBytes(text));
                    var message = new ChatMessage { Role = "user", Content = "Analyze the attached file.",
                        Attachments = ingestion.LoadDrafts(chat, new[] { draft.Id }).ToList() };
                    chat.Messages.Add(message);
                    ingestion.CommitAndLink(chat, message, chat.Messages.Count - 1);
                    chats.Commit(chat, ConversationCommit.UserInput(message));
                    return message;
                };
                var sibling = NewSession(adapter); sibling.DocumentAuthorityId = session.DocumentAuthorityId;
                var damaged = upload(sibling, "unavailable.js", "unrelated bytes");
                var first = upload(session, "main.js", "function first() {}\n" + new string('x', 64000) + "\nlate-marker");
                var firstRef = first.ResourceRefs.Single();
                var firstTarget = ChatResourceReferenceService.MessageAttachmentTarget(first, first.Attachments.Single());
                AssertContains(ChatResourcePromptIndex.Build(session, 600), firstTarget, "prompt advertises the exact message attachment");
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId));
                var badRecord = resources.GetView(scope, damaged.ResourceRefs.Single(), "artifact-original-record");
                File.Delete(executor.Payloads.PathFor(badRecord.Payload.Sha256));

                var gateway = executor.ResourceGateway;
                var discovered = gateway.Find(session, "main.js", "document");
                AssertTrue(discovered.Partial && !discovered.Complete, "discovery still reports the damaged sibling");
                AssertEqual(firstTarget, discovered.Items.Single().Target, "find supplies the same message-bound address");
                AssertEqual(firstRef.Uri, gateway.ResolveIntentTarget(session, firstTarget).Reference.Uri,
                    "known input resolves independently of incomplete discovery");
                AssertTrue(gateway.Find(session, firstTarget, "document").Complete, "exact input lookup does not scan the shared catalog");
                AssertEqual(1, gateway.SearchWithin(session, firstTarget, "late-marker", 5, true, CancellationToken.None).TotalMatches,
                    "bounded search uses the selected original");
                AssertTrue(gateway.Outline(session, firstTarget, 1, 5).PartCount > 1, "outline uses the same original");
                var readTool = executor.GetControllerTools().Single(item => item.Id == "core.read");
                Func<ChatSession, string, RNAssistant.Core.Tools.ToolExecutionRecord> read = (chat, target) => {
                    var runtime = executor.CreateNativeRuntime(chat, new[] { readTool }, new AppSettings(), ChatModes.Agent, false, manualRun: true);
                    var call = new RNAssistant.Core.Agent.ToolCall(Guid.NewGuid().ToString("N"), readTool.Id,
                        JsonConvert.SerializeObject(new { target, representation = "text", partNumber = 1 }));
                    return ExecuteNative(runtime, call, runtime.Describe(call));
                };
                var initialRead = read(session, firstTarget);
                AssertEqual(RNAssistant.Core.Tools.ToolExecutionOutcome.Ok, initialRead.Outcome, "native read succeeds despite the damaged sibling");
                AssertContains(initialRead.Result.DataJson, "function first()", "native read delivers the requested source");
                AssertTrue(!initialRead.Result.DataJson.Contains("rna://"), "binding references remain runtime-only");
                AssertTrue(initialRead.ResourceEvidence.All(item => !item.Complete), "a part never grants whole-file observation");

                var second = upload(session, "main.js", "function second() {}");
                var secondTarget = ChatResourceReferenceService.MessageAttachmentTarget(second, second.Attachments.Single());
                AssertTrue(firstTarget != secondTarget, "a second same-name upload has a different semantic target");
                AssertEqual(firstRef.Uri, gateway.ResolveIntentTarget(session, firstTarget).Reference.Uri, "later uploads cannot retarget an earlier request");
                AssertContains(read(session, secondTarget).Result.DataJson, "function second()", "same-name uploads remain independently readable");
                AssertTrue(ChatResourcePromptIndex.Build(session, 600).IndexOf(secondTarget, StringComparison.Ordinal) >= 0,
                    "the latest attachment receives prompt priority");
                AppendJournalContextHistory(chats, session);
                var before = session.Messages.Count;
                CompactJournalContext(paths, resources, session, new AppSettings { Model = "attachment-test" },
                    "Analyze the original.", executor);
                chats.Commit(session, new ConversationCommit(session.Messages.Skip(before)));
                var reopened = OpenDocumentJournal(paths, session).Load(session.Id);
                AssertTrue(!string.IsNullOrEmpty(reopened.ActiveContextCheckpointId) &&
                    ContextCompactionService.BuildReplayTail(reopened).All(item => item.Id != first.Id),
                    "restart retains compaction with the first input outside the replay tail");
                AssertEqual(firstRef.Uri, gateway.ResolveIntentTarget(reopened, firstTarget).Reference.Uri, "restart recovers the original link after compaction");
                AssertContains(read(reopened, firstTarget).Result.DataJson, "function first()", "cold native read preserves the original bytes");

                var otherDocument = NewSession(adapter); otherDocument.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                otherDocument.Messages.Add(first);
                AssertEqual("resource_attachment_binding_invalid", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ResolveIntentTarget(otherDocument, firstTarget)).ErrorCode, "foreign document links cannot authorize a read");
                var savedRefs = first.ResourceRefs; first.ResourceRefs = new List<ResourceRef>();
                AssertEqual("resource_attachment_binding_invalid", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ResolveIntentTarget(session, firstTarget)).ErrorCode, "missing link does not fall back to a same-name original");
                first.ResourceRefs = savedRefs;
                var sent = second.CreatedUtc; var uploaded = second.Attachments.Single().CreatedUtc;
                second.CreatedUtc = first.CreatedUtc; second.Attachments.Single().CreatedUtc = first.Attachments.Single().CreatedUtc;
                AssertEqual("resource_target_ambiguous", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ResolveIntentTarget(session, firstTarget)).ErrorCode, "colliding labels do not silently choose a resource");
                second.CreatedUtc = sent; second.Attachments.Single().CreatedUtc = uploaded;

                var ownRecord = resources.GetView(scope, firstRef, "artifact-original-record");
                var recordPath = executor.Payloads.PathFor(ownRecord.Payload.Sha256); var recordBytes = File.ReadAllBytes(recordPath);
                File.Delete(recordPath);
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ResolveIntentTarget(session, firstTarget)).ErrorCode, "missing selected metadata is a specific failure, never a message-body fallback");
                File.WriteAllBytes(recordPath, recordBytes);
                var rawPath = executor.Payloads.PathFor(first.Attachments.Single().ContentSha256); var rawBytes = File.ReadAllBytes(rawPath);
                File.WriteAllText(rawPath, "corrupt stored source");
                var corrupt = read(session, firstTarget);
                AssertTrue(corrupt.Outcome != RNAssistant.Core.Tools.ToolExecutionOutcome.Ok &&
                    !corrupt.Result.DataJson.Contains("resource_scope_incomplete"), "corrupt selected bytes fail independently of catalog availability");
                File.WriteAllBytes(rawPath, rawBytes);
                artifacts.Remove(session, firstRef);
                AssertEqual("resource_removed", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ResolveIntentTarget(session, firstTarget)).ErrorCode, "message binding cannot bypass explicit removal");
            });
        }

        private static void AttachmentIdentityCannotBeRebound()
        {
            var session = new ChatSession();
            var firstMessage = new ChatMessage { Id = "attachment-source-a", Role = "user" };
            firstMessage.Attachments.Add(new ChatAttachment
            {
                Id = "shared-attachment-id",
                FileName = "first.txt",
                ContentType = "text/plain",
                Kind = "text",
                ContentSha256 = new string('a', 64),
                ContentByteLength = 5
            });
            var secondMessage = new ChatMessage { Id = "attachment-source-b", Role = "user" };
            secondMessage.Attachments.Add(new ChatAttachment
            {
                Id = "SHARED-ATTACHMENT-ID",
                FileName = "second.txt",
                ContentType = "text/plain",
                Kind = "text",
                ContentSha256 = new string('b', 64),
                ContentByteLength = 6
            });
            session.Messages.Add(firstMessage);
            session.Messages.Add(secondMessage);

            RuntimeThrows<InvalidOperationException>(() =>
                ChatResourceReferenceService.LinkMessageResources(session, 0));
            var artifact = session.Artifacts.Single();
            AssertEqual(firstMessage.Id, artifact.SourceMessageId,
                "attachment artifact keeps its original source message");
            AssertEqual(firstMessage.Attachments[0].ContentSha256, artifact.ContentSha256,
                "attachment artifact keeps its original immutable body");
            AssertEqual(0, secondMessage.ResourceRefs.Count,
                "conflicting attachment source receives no canonical reference");
        }

        private static void DocumentOriginalsSurviveChatDeletionAndRestart()
        {
            WithTempPaths(paths =>
            {
                var chats = new ChatStore(paths);
                var source = NewSession(FakeOfficeAdapter.ForHost("Excel"));
                source.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var attachments = new AttachmentStore(paths);
                var ingestion = new ChatResourceIngestionService(attachments, chats.DocumentArtifacts);
                var draft = ingestion.Stage(ConversationMetadata.From(source), "specification.md", "text/markdown",
                    System.Text.Encoding.UTF8.GetBytes("# Specification\nshared original needle"));
                var message = new ChatMessage { Role = "user", Content = "Read the specification",
                    Attachments = ingestion.LoadDrafts(source, new[] { draft.Id }).ToList() };
                source.Messages.Add(message);
                ingestion.CommitAndLink(source, message, 0);
                var reference = message.ResourceRefs.Single();
                var other = NewSession(FakeOfficeAdapter.ForHost("Excel"));
                other.DocumentAuthorityId = source.DocumentAuthorityId;
                var authorityStore = new ResourceAuthorityStore(paths);
                var blobs = new ChatBlobStore(paths);
                var authority = new ResourceAuthorityService(authorityStore, authorityStore, payloads: blobs);
                var gateway = new ResourceGatewayService(null, null, null,
                    readAttachmentText: attachments.ReadExtractedText, authority: authority,
                    readAttachmentBytes: attachments.ReadBytes);
                var found = gateway.Find(other, "specification", "document");
                AssertTrue(found.Complete && found.Items.Count == 1, "another chat discovers an original even before its origin chat link saves");
                AssertEqual(reference.Uri, found.Items[0].Reference.Uri, "cross-chat discovery preserves one exact document resource");
                AssertEqual(reference.Uri, gateway.ResolveIntentTarget(other, found.Items[0].Target).Reference.Uri,
                    "document original semantic target resolves from another chat");
                var read = gateway.Read(other, new ResourceReadRequest { Reference = reference, Representation = "text", MaxChars = 1000 });
                AssertContains(read.Result.Text, "shared original needle", "text read does not require source message in the reading chat");
                AssertTrue(other.Artifacts.Count == 0 && other.Messages.Count == 0, "discovery does not mutate another chat or copy the original");
                using (var data = new ResourceDataPlaneService(gateway, (chat, owner) => chat == other.Id))
                {
                    var page = new ArtifactViewerService(gateway, attachments.ReadBytes).ReadPage(other, reference.Uri, null, data);
                    AssertEqual(message.Attachments[0].ExtractedTextSha256, page.ContentSha256,
                        "shared text viewer resolves its exact source without local artifact metadata");
                }
                // Simulate a failed chat-link save: a new send uses the retained
                // draft, while the already published original remains unchanged.
                source.Messages.Clear();
                message = new ChatMessage { Role = "user", Content = "Retry link",
                    Attachments = ingestion.LoadDrafts(source, new[] { draft.Id }).ToList() };
                source.Messages.Add(message);
                ingestion.CommitAndLink(source, message, 0);
                AssertEqual(reference.Uri, message.ResourceRefs.Single().Uri, "retry links the retained original instead of publishing a copy");
                AssertEqual(1L, authorityStore.Capture(ResourceAuthorityScopeId.Document(new DocumentAuthorityId(source.DocumentAuthorityId))).Generation,
                    "failed chat link recovery does not advance original authority");
                chats.Save(source);
                var reloaded = new ChatStore(paths).Load(source.Host, source.DocumentKey, source.Id);
                AssertEqual(source.DocumentAuthorityId, reloaded.Artifacts.Single().DocumentAuthorityId, "exact refs rebuild document originals on replay");
                AssertTrue(reloaded.Artifacts.Single().OriginalAttachment != null, "source metadata comes from document authority on replay");
                var events = string.Join("\n", Directory.GetFiles(paths.ChatDirectory, "*.events.jsonl", SearchOption.AllDirectories).Select(File.ReadAllText));
                AssertTrue(!events.Contains("\"Artifacts\":[{\"Id\":\"attachment_"), "chat events do not retain a second artifact record");
                var clone = ChatCloneService.CloneSessionSnapshot(reloaded);
                clone.Id = Guid.NewGuid().ToString("N");
                clone.ParentSessionId = source.Id;
                ChatResourceReferenceService.LinkMessageResources(clone, 0);
                AssertEqual(reference.Uri, clone.Messages.Single().ResourceRefs.Single().Uri, "fork linking never rebases a shared original into the child chat");
                AssertEqual(reference.Uri, HtmlWorkspaceArtifactService.ForkReference(clone, reference).Uri,
                    "HTML bindings to a document original survive a chat fork");
                ingestion.DeleteDrafts(message);
                AssertTrue(chats.Delete(source.Host, source.DocumentKey, source.Id), "originating chat deleted");
                var gc = CasService(paths, new ChatStore(paths), new VbaJournalStore(paths), () => StorageProtector.None).Collect();
                AssertTrue(gc.Completed && gc.Health.MissingBlobCount == 0, "authority-owned original and extraction remain CAS roots after chat deletion");
                var after = new ChatStore(paths).DocumentArtifacts.Read(ConversationMetadata.From(other), reference);
                AssertContains(attachments.ReadExtractedText(after.OriginalAttachment), "shared original needle", "original remains readable after restart and collection");
                var foreign = new ChatSession { DocumentAuthorityId = DocumentAuthorityId.Create().Id };
                RuntimeThrows<InvalidDataException>(() => chats.DocumentArtifacts.Read(ConversationMetadata.From(foreign), reference));
                RuntimeThrows<ResourceRequestException>(() => gateway.Resolve(foreign, reference.Uri));
                File.Delete(blobs.PathFor(after.OriginalAttachment.ExtractedTextSha256));
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.Read(other, new ResourceReadRequest { Reference = reference, Representation = "text", MaxChars = 1000 })).ErrorCode,
                    "missing retained text is explicit, never an empty successful read");
            });
        }

        private static void DocumentOriginalPublicationIsIdempotentAndConcurrent()
        {
            WithTempPaths(paths =>
            {
                var source = NewSession(FakeOfficeAdapter.ForHost("Excel"));
                source.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var attachments = new AttachmentStore(paths);
                var original = attachments.Import("original.txt", "text/plain", System.Text.Encoding.UTF8.GetBytes("original"), source.Id);
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { original } };
                source.Messages.Add(message);
                attachments.CommitToCas(message);
                ChatResourceReferenceService.LinkMessageResources(source, 0);
                var artifact = source.Artifacts.Single();
                var stores = new[] { new ChatStore(paths).DocumentArtifacts, new ChatStore(paths).DocumentArtifacts };
                var competing = ChatCloneService.CloneArtifact(artifact);
                competing.SourceMessageId = "retry-message";
                var results = Task.WhenAll(Task.Run(() => stores[0].PublishOriginal(source, artifact, original)),
                    Task.Run(() => stores[1].PublishOriginal(source, competing, original))).GetAwaiter().GetResult();
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(source.DocumentAuthorityId));
                AssertEqual(1L, new ResourceAuthorityStore(paths).Capture(scope).Generation, "concurrent duplicate publication advances head once");
                AssertEqual(results[0].SourceMessageId, results[1].SourceMessageId, "both publishers retain the winner's immutable provenance");
                var changed = ChatCloneService.CloneArtifact(artifact);
                changed.Title = "Different metadata";
                RuntimeThrows<ResourceAuthorityConflictException>(() => stores[0].PublishOriginal(source, changed, original));
                AssertEqual(1L, new ResourceAuthorityStore(paths).Capture(scope).Generation, "stale/conflicting original metadata cannot overwrite publication");
                var pending = Enumerable.Range(0, 4).Select(index => Task.Run(() =>
                {
                    var owner = new ChatStore(paths).DocumentArtifacts;
                    var session = new ChatSession { DocumentAuthorityId = source.DocumentAuthorityId };
                    var originalStore = new AttachmentStore(paths);
                    var next = originalStore.Import("parallel" + index + ".txt", "text/plain", System.Text.Encoding.UTF8.GetBytes("body" + index), session.Id);
                    var nextMessage = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { next } };
                    session.Messages.Add(nextMessage);
                    originalStore.CommitToCas(nextMessage);
                    ChatResourceReferenceService.LinkMessageResources(session, 0);
                    return owner.PublishOriginal(session, session.Artifacts.Single(), next);
                })).ToArray();
                Task.WhenAll(pending).GetAwaiter().GetResult();
                AssertEqual(5, new ChatStore(paths).DocumentArtifacts.List(ConversationMetadata.From(source)).Count, "independent originals survive competing document-generation advances");
            });
        }

        private static void AttachmentMultimodalApiPayload()
        {
            var bytes = new byte[] { 0xff, 0xd8, 0xff, 0xd9 };
            var attachment = new ChatAttachment
            {
                FileName = "photo.jpg",
                ContentType = "image/jpeg",
                Kind = "image",
                Size = bytes.Length
            };
            var payload = new LlmMessageBuilder(delegate { return bytes; }).Build(
                new[] { new ChatMessage { Role = "user", Content = "Что на фото?", Attachments = new List<ChatAttachment> { attachment } } },
                null).Messages;
            var json = JsonConvert.SerializeObject(payload);
            AssertTrue(json.IndexOf("\"type\":\"image_url\"", StringComparison.Ordinal) >= 0, "image content part");
            AssertTrue(json.IndexOf("data:image/jpeg;base64,", StringComparison.Ordinal) >= 0, "image data uri");
            AssertTrue(json.IndexOf("RelativePath", StringComparison.Ordinal) < 0, "metadata not leaked");
        }

        private static void AttachmentImageImportBypassesPdfExtraction()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var png = new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00 };
                var attachment = new AttachmentStore(paths).Import(
                    "image.png",
                    "image/png",
                    png, "image-test");
                AssertEqual("image", attachment.Kind, "image kind");
                AssertEqual("ready", attachment.Status, "image import status");
                AssertTrue(string.IsNullOrWhiteSpace(attachment.Error), "image import has no pdf extraction error");
            });
        }

        private static void AttachmentRoutingIsRequestScoped()
        {
            var settings = new AppSettings { Model = "global-text" };
            settings.ModelCapabilities["text-only"] = new ModelCapabilitySettings { SupportsImages = false, SupportsAudio = false };
            settings.ModelCapabilities["vision-first"] = new ModelCapabilitySettings { SupportsImages = true, SupportsAudio = false };
            settings.AttachmentModelPriority.Add("vision-first");
            var session = new ChatSession { Model = "text-only" };

            var routed = AttachmentModelRoutingService.Select(
                settings,
                session,
                new[] { new ChatAttachment { Kind = "image", FileName = "clipboard.png" } });
            AssertEqual("vision-first", routed.SelectedModel, "priority vision model");
            AssertEqual("text-only", routed.Settings.Model, "primary request keeps chat model");
            AssertEqual("vision-first", routed.Routes[0].Model, "helper route model");
            AssertEqual(0, routed.PrimaryAttachments.Count, "primary request excludes analyzed image");
            AssertEqual("text-only", session.Model, "session model unchanged");
            AssertEqual("global-text", settings.Model, "stored settings unchanged");
            routed.Settings.ModelCapabilities["text-only"].SupportsImages = true;
            routed.Settings.AttachmentModelPriority.Clear();
            AssertEqual(false, settings.ModelCapabilities["text-only"].SupportsImages.Value, "capability settings cloned deeply");
            AssertEqual(1, settings.AttachmentModelPriority.Count, "model priority cloned deeply");

            var text = AttachmentModelRoutingService.Select(settings, session, null);
            AssertEqual("text-only", text.SelectedModel, "next text request uses chat model");
        }

        private static void AttachmentRoutingCoversPdfAndMixedMedia()
        {
            var settings = new AppSettings { Model = "text-only" };
            settings.ModelCapabilities["text-only"] = new ModelCapabilitySettings { SupportsImages = false, SupportsAudio = false };
            settings.ModelCapabilities["vision"] = new ModelCapabilitySettings { SupportsImages = true, SupportsAudio = false };
            settings.ModelCapabilities["audio"] = new ModelCapabilitySettings { SupportsImages = false, SupportsAudio = true };
            settings.ModelCapabilities["both"] = new ModelCapabilitySettings { SupportsImages = true, SupportsAudio = true };
            settings.AttachmentModelPriority.AddRange(new[] { "vision", "audio", "both" });
            var session = new ChatSession { Model = "text-only" };

            var textPdf = AttachmentModelRoutingService.Select(settings, session, new[]
            {
                new ChatAttachment { Kind = "pdf", PageCount = 1, PageTextLengths = new List<int> { 100 } }
            });
            AssertEqual("text-only", textPdf.SelectedModel, "text pdf stays on base model");
            AssertEqual(1, textPdf.PrimaryAttachments.Count, "text pdf stays in primary request");

            var scanPdf = AttachmentModelRoutingService.Select(settings, session, new[]
            {
                new ChatAttachment { Kind = "pdf", PageCount = 1, PageTextLengths = new List<int> { 0 } }
            });
            AssertEqual("vision", scanPdf.SelectedModel, "scanned pdf uses vision priority");

            var audio = AttachmentModelRoutingService.Select(settings, session, new[]
            {
                new ChatAttachment { Kind = "audio" }
            });
            AssertEqual("audio", audio.SelectedModel, "audio uses audio priority");

            var mixed = AttachmentModelRoutingService.Select(settings, session, new[]
            {
                new ChatAttachment { Kind = "image" },
                new ChatAttachment { Kind = "audio" }
            });
            AssertEqual("vision + audio", mixed.SelectedModel, "mixed media uses independent helpers");
            AssertEqual(2, mixed.Routes.Count, "mixed media creates two helper routes");
            AssertEqual(0, mixed.PrimaryAttachments.Count, "mixed media is excluded from primary request");

            settings.AttachmentModelPriority.Remove("both");
            var specialized = AttachmentModelRoutingService.Select(settings, session, new[]
            {
                new ChatAttachment { Kind = "image" },
                new ChatAttachment { Kind = "audio" }
            });
            AssertEqual(2, specialized.Routes.Count, "separate helpers do not require a combined model");
        }

        private static async Task AttachmentAnalysisIsolatesMedia()
        {
            var settings = new AppSettings
            {
                Model = "primary",
                MaxTokens = 3000,
                AttachmentHelperMaxTokens = 123,
                AttachmentEvidenceMaxTokens = 64
            };
            settings.ModelCapabilities["primary"] = new ModelCapabilitySettings
            {
                SupportsImages = false,
                SupportsAudio = false,
                MaxContextTokens = 32768
            };
            settings.ModelCapabilities["vision"] = new ModelCapabilitySettings
            {
                SupportsImages = true,
                SupportsAudio = false,
                MaxContextTokens = 16384,
                MaxImagesPerPrompt = 2
            };
            settings.AttachmentModelPriority.Add("vision");
            var attachment = new ChatAttachment
            {
                Id = "image_1",
                Kind = "image",
                FileName = "chart.png",
                ContentType = "image/png",
                Size = 10,
                ContentSha256 = new string('a', 64),
                ContentByteLength = 10
            };
            var session = new ChatSession { Model = "primary" };
            session.Messages.Add(new ChatMessage { Role = "assistant", Content = "HISTORY_MUST_NOT_REACH_VISION" });
            var sourceMessage = new ChatMessage
            {
                Role = "user",
                Content = "What trend is visible?",
                Attachments = new List<ChatAttachment> { attachment }
            };
            session.Messages.Add(sourceMessage);
            var routing = AttachmentModelRoutingService.Select(settings, session, sourceMessage.Attachments);
            var calls = 0;
            AppSettings helperSettings = null;
            List<ChatMessage> helperMessages = null;
            var service = new AttachmentAnalysisService((requestSettings, messages, options, stream, cancellationToken) =>
            {
                calls += 1;
                helperSettings = requestSettings;
                helperMessages = messages.ToList();
                return Task.FromResult(new LlmCompletionResult
                {
                    Content = "Summary\nThe chart rises from left to right.\n" + new string('x', 2000)
                });
            });

            var analysis = await service.EnsureAsync(
                sourceMessage.Content,
                session,
                sourceMessage,
                routing,
                null,
                CancellationToken.None);

            AssertEqual("vision", helperSettings.Model, "helper uses vision model");
            AssertEqual(123, helperSettings.MaxTokens, "helper output limit comes from settings");
            AssertEqual(2, helperMessages.Count, "helper receives only instruction and current request");
            AssertEqual("developer", helperMessages[0].Role, "helper uses configured instruction role");
            AssertContains(helperMessages[0].Content, "# Attachment analysis", "helper uses editable attachment prompt");
            AssertTrue(helperMessages.All(message =>
                (message.Content ?? string.Empty).IndexOf("HISTORY_MUST_NOT_REACH_VISION", StringComparison.Ordinal) < 0),
                "helper excludes conversation history");
            AssertEqual(1, helperMessages[1].Attachments.Count, "helper receives current image");
            AssertContains(analysis.Content, "rises from left to right", "analysis stores bounded evidence");
            AssertTrue(
                ModelContextBudget.EstimateTextTokens(analysis.Content, settings) <= 64,
                "primary evidence obeys configured limit");
            AssertContains(
                AttachmentAnalysisService.BuildPrimaryRequest(sourceMessage.Content, analysis),
                "AUXILIARY_ATTACHMENT_EVIDENCE",
                "primary request receives helper evidence");

            var mediaRead = false;
            var primaryPayload = new LlmMessageBuilder(delegate
            {
                mediaRead = true;
                return new byte[] { 1 };
            }).Build(new[] { sourceMessage }, routing.Settings).Messages;
            var primaryJson = JsonConvert.SerializeObject(primaryPayload);
            AssertTrue(!mediaRead, "primary payload does not read analyzed media bytes");
            AssertTrue(primaryJson.IndexOf("image_url", StringComparison.Ordinal) < 0,
                "primary payload excludes raw image");
            AssertContains(primaryJson, "AUXILIARY_ATTACHMENT_EVIDENCE", "primary payload contains evidence");

            await service.EnsureAsync(
                sourceMessage.Content,
                session,
                sourceMessage,
                routing,
                null,
                CancellationToken.None);
            AssertEqual(1, calls, "confirmation continuation reuses persisted analysis");

            routing.Settings.AttachmentAnalysisPrompt = "# Custom attachment worker\n\nReturn CUSTOM_EVIDENCE.";
            await service.EnsureAsync(
                sourceMessage.Content,
                session,
                sourceMessage,
                routing,
                null,
                CancellationToken.None);
            AssertEqual(2, calls, "changing attachment prompt invalidates cached analysis");
            AssertContains(helperMessages[0].Content, "CUSTOM_EVIDENCE", "custom attachment prompt reaches helper model");
        }

        private static void AttachmentAnalysisLimitsAreConfigurable()
        {
            var settings = new AppSettings { Model = "primary", MaxTokens = 3000 };
            settings.ModelCapabilities["primary"] = new ModelCapabilitySettings { MaxContextTokens = 32768 };
            settings.ModelCapabilities["vision"] = new ModelCapabilitySettings { MaxOutputTokens = 128 };

            AssertEqual(0, settings.AttachmentHelperMaxTokens, "helper default uses auto mode");
            AssertEqual(0, settings.AttachmentEvidenceMaxTokens, "evidence default uses auto mode");
            AssertEqual(128, AttachmentAnalysisService.ResolveHelperMaxTokens(settings, "vision"),
                "automatic helper limit respects model output capability");
            var expectedAutoEvidence = Math.Max(
                256,
                Math.Min(2048, ModelContextBudget.InputBudgetTokens(settings) / 5));
            AssertEqual(expectedAutoEvidence, AttachmentAnalysisService.ResolveEvidenceMaxTokens(settings),
                "automatic evidence limit keeps the safe context share");

            settings.AttachmentHelperMaxTokens = 80;
            settings.AttachmentEvidenceMaxTokens = 96;
            AssertEqual(80, AttachmentAnalysisService.ResolveHelperMaxTokens(settings, "vision"),
                "custom helper limit is used");
            AssertEqual(96, AttachmentAnalysisService.ResolveEvidenceMaxTokens(settings),
                "custom evidence limit is used");

            settings.AttachmentEvidenceMaxTokens = int.MaxValue;
            AssertEqual(ModelContextBudget.InputBudgetTokens(settings),
                AttachmentAnalysisService.ResolveEvidenceMaxTokens(settings),
                "custom evidence cannot exceed the primary input budget");
        }

        private static async Task MultimodalPrimaryBypassesHelper()
        {
            var settings = new AppSettings { Model = "omni" };
            settings.ModelCapabilities["omni"] = new ModelCapabilitySettings
            {
                SupportsImages = true,
                SupportsAudio = true,
                MaxContextTokens = 32768,
                MaxImagesPerPrompt = 5
            };
            settings.ModelCapabilities["vision-helper"] = new ModelCapabilitySettings
            {
                SupportsImages = true,
                SupportsAudio = false
            };
            settings.AttachmentModelPriority.AddRange(new[] { "vision-helper", "omni" });
            var image = new ChatAttachment
            {
                Id = "direct_image",
                Kind = "image",
                FileName = "direct.png",
                ContentType = "image/png",
                Size = 4
            };
            var audio = new ChatAttachment
            {
                Id = "direct_audio",
                Kind = "audio",
                FileName = "direct.wav",
                ContentType = "audio/wav",
                Size = 4
            };
            var session = new ChatSession { Model = "omni" };
            session.Messages.Add(new ChatMessage { Role = "assistant", Content = "NORMAL_HISTORY" });
            var sourceMessage = new ChatMessage
            {
                Role = "user",
                Content = "Analyze both files",
                Attachments = new List<ChatAttachment> { image, audio }
            };
            session.Messages.Add(sourceMessage);
            var routing = AttachmentModelRoutingService.Select(settings, session, sourceMessage.Attachments);

            AssertEqual("omni", routing.Settings.Model, "primary stays on multimodal model");
            AssertEqual(0, routing.Routes.Count, "multimodal primary needs no helper route");
            AssertTrue(!routing.NeedsHelperAnalysis, "helper pass is disabled");
            AssertEqual(2, routing.PrimaryAttachments.Count, "raw current media stays in primary request");

            var helperCalls = 0;
            var service = new AttachmentAnalysisService((requestSettings, messages, options, stream, cancellationToken) =>
            {
                helperCalls += 1;
                return Task.FromResult(new LlmCompletionResult { Content = "unexpected" });
            });
            var analysis = await service.EnsureAsync(
                sourceMessage.Content,
                session,
                sourceMessage,
                routing,
                null,
                CancellationToken.None);
            AssertTrue(analysis == null, "no auxiliary evidence is created");
            AssertEqual(0, helperCalls, "no duplicate model call");

            var prompt = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).BuildPreview(
                ChatModes.Agent,
                sourceMessage.Content,
                null,
                new ToolCatalogEntry[0],
                new SkillDefinition[0],
                new DocumentContext(),
                routing.Settings,
                session,
                routing.PrimaryAttachments);
            AssertTrue(prompt.Any(message =>
                (message.Content ?? string.Empty).IndexOf("NORMAL_HISTORY", StringComparison.Ordinal) >= 0),
                "normal conversation history remains in primary context");
            var payload = new LlmMessageBuilder(delegate { return new byte[] { 1, 2, 3, 4 }; })
                .Build(prompt, routing.Settings).Messages;
            var json = JsonConvert.SerializeObject(payload);
            AssertContains(json, "\"type\":\"image_url\"", "multimodal primary receives image");
            AssertContains(json, "\"type\":\"input_audio\"", "multimodal primary receives audio");

            settings.ModelCapabilities["omni"].SupportsAudio = false;
            settings.ModelCapabilities["audio-helper"] = new ModelCapabilitySettings
            {
                SupportsImages = false,
                SupportsAudio = true
            };
            settings.AttachmentModelPriority.Insert(0, "audio-helper");
            var hybrid = AttachmentModelRoutingService.Select(settings, session, sourceMessage.Attachments);
            AssertEqual(1, hybrid.Routes.Count, "only the missing modality uses a helper");
            AssertEqual("audio", hybrid.Routes[0].Modality, "audio is routed to helper");
            AssertEqual(1, hybrid.PrimaryAttachments.Count, "supported image remains in primary request");
            AssertEqual(image.Id, hybrid.PrimaryAttachments[0].Id, "primary keeps the directly supported media");
        }

        private static void AttachmentAudioImportAndApiPayload()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var wav = System.Text.Encoding.ASCII.GetBytes("RIFF0000WAVEdata");
                var attachment = store.Import("recording.wav", "audio/wav", wav, "audio-test");
                AssertEqual("audio", attachment.Kind, "wav detected by signature");
                AssertEqual("audio/wav", attachment.ContentType, "wav content type normalized");

                var payload = new LlmMessageBuilder(delegate { return wav; }).Build(
                    new[] { new ChatMessage { Role = "user", Content = "Что в записи?", Attachments = new List<ChatAttachment> { attachment } } },
                    null).Messages;
                var json = JsonConvert.SerializeObject(payload);
                AssertContains(json, "\"type\":\"input_audio\"", "audio content part");
                AssertContains(json, Convert.ToBase64String(wav), "audio bytes serialize as base64");
                AssertContains(json, "\"format\":\"wav\"", "audio format");

                var mp3Bytes = new byte[427];
                mp3Bytes[0] = 0x49;
                mp3Bytes[1] = 0x44;
                mp3Bytes[2] = 0x33;
                mp3Bytes[3] = 4;
                mp3Bytes[10] = 0xff;
                mp3Bytes[11] = 0xfb;
                mp3Bytes[12] = 0x90;
                var mp3 = store.Import("recording.mp3", "audio/mpeg", mp3Bytes, "audio-test");
                AssertEqual("audio", mp3.Kind, "mp3 detected by signature");
                AssertEqual("audio/mpeg", mp3.ContentType, "mp3 content type normalized");
            });
        }

        private static void AttachmentExtractsPdfText()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var builder = new PdfDocumentBuilder();
                var font = builder.AddStandard14Font(Standard14Font.Helvetica);
                var page = builder.AddPage(300, 300);
                page.AddText("hello pdf attachment", 12, new PdfPoint(20, 250), font);
                var pdf = builder.Build();

                var store = new AttachmentStore(paths);
                var attachment = store.Import("sample.pdf", "application/pdf", pdf, "pdf-test");
                AssertTrue(
                    (attachment.ExtractedText ?? string.Empty).IndexOf("hello pdf attachment", StringComparison.OrdinalIgnoreCase) >= 0,
                    "pdf extracted text");
                AssertContains(store.ReadExtractedText(attachment), "[PDF page 1]", "pdf page marker");
                AssertEqual(1, attachment.PageCount, "pdf page count");
            });
        }

        private static void AttachmentAcceptsTextFormatsAndEncodings()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var source = store.Import("sample.cs", "application/octet-stream",
                    System.Text.Encoding.UTF8.GetBytes("class Sample {}"), "text-test");
                AssertEqual("text", source.Kind, "source kind");
                var unknown = store.Import("sample.customtext", "application/octet-stream",
                    System.Text.Encoding.UTF8.GetBytes("plain utf8 content"), "text-test");
                AssertEqual("text", unknown.Kind, "content-detected text kind");

                var utf16Bytes = System.Text.Encoding.Unicode.GetPreamble()
                    .Concat(System.Text.Encoding.Unicode.GetBytes("ключ: значение"))
                    .ToArray();
                var yaml = store.Import("sample.yaml", "application/octet-stream", utf16Bytes, "text-test");
                AssertContains(store.ReadExtractedText(yaml), "значение", "utf16 text");

                var cp1251 = new byte[] { 0xcf, 0xf0, 0xe8, 0xe2, 0xe5, 0xf2 };
                var log = store.Import("sample.log", "application/octet-stream", cp1251, "text-test");
                AssertEqual("Привет", store.ReadExtractedText(log), "windows-1251 text");
            });
        }

        private static void AttachmentStoresExtractedTextSidecar()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var full = new string('x', 5000);
                var attachment = store.Import("large.txt", "text/plain",
                    System.Text.Encoding.UTF8.GetBytes(full), "sidecar-test");
                AssertEqual(4000, attachment.ExtractedText.Length, "inline preview length");
                AssertEqual(5000, attachment.ExtractedCharCount, "extracted char count");
                AssertEqual(full, store.ReadExtractedText(attachment), "sidecar full text");
                AssertEqual(123, store.ReadExtractedText(attachment, 123).Length, "sidecar bounded read");
            });
        }

        private static void AttachmentBuildsVisualPdfPayload()
        {
            var attachment = new ChatAttachment
            {
                FileName = "scan.pdf",
                ContentType = "application/pdf",
                Kind = "pdf",
                PageCount = 1,
                PageTextLengths = new List<int> { 0 },
                ExtractedText = "[PDF page 1]"
            };
            var providerCalls = 0;
            var providerLimit = 0;
            var builder = new LlmMessageBuilder(
                null,
                delegate { return attachment.ExtractedText; },
                delegate(AppSettings providerSettings, ChatAttachment providerAttachment, int maxImages, System.Threading.CancellationToken cancellationToken)
                {
                    providerCalls += 1;
                    providerLimit = maxImages;
                    return new[]
                    {
                        new ModelImagePart
                        {
                            ContentType = "image/jpeg",
                            Bytes = new byte[] { 0xff, 0xd8, 0xff, 0xd9 },
                            Label = "page 1"
                        }
                    };
                });
            var settings = new AppSettings { Model = "vision" };
            settings.ModelCapabilities["vision"] = new ModelCapabilitySettings
            {
                SupportsImages = true,
                MaxImagesPerPrompt = 1
            };
            var options = new LlmRequestOptions { RunCache = new LlmRunCache() };
            var payload = builder.Build(
                new[] { new ChatMessage { Role = "user", Content = "read", Attachments = new List<ChatAttachment> { attachment } } },
                settings,
                options).Messages;
            builder.Build(
                new[] { new ChatMessage { Role = "user", Content = "read", Attachments = new List<ChatAttachment> { attachment } } },
                settings,
                options);
            AssertContains(JsonConvert.SerializeObject(payload), "\"type\":\"image_url\"", "pdf page image content");
            AssertEqual(1, providerLimit, "pdf provider receives remaining image limit");
            AssertEqual(1, providerCalls, "pdf model image is cached for one run");
        }

        private static void AttachmentSelectedMediaBudget()
        {
            var settings = new AppSettings { Model = "media-budget", MaxTokens = 1024 };
            settings.ModelCapabilities[settings.Model] = new ModelCapabilitySettings {
                SupportsImages = true, MaxContextTokens = 16384, MaxImagesPerPrompt = 1 };
            var image = new ChatAttachment { Id = "image", Kind = "image", FileName = "image.png", ContentType = "image/png" };
            var text = new ChatAttachment { Id = "text", Kind = "text", FileName = "large.txt",
                ExtractedText = new string('x', 100000), ExtractedCharCount = 100000 };
            var source = new ChatMessage { Role = "user", Content = "inspect", Attachments = new List<ChatAttachment> { image, text } };
            var before = JsonConvert.SerializeObject(source);
            var reads = 0;
            var builder = new LlmMessageBuilder(attachment => { reads++; return new byte[] { 1, 2, 3 }; });
            var result = builder.Build(new[] { source }, settings);
            var content = (Newtonsoft.Json.Linq.JArray)Newtonsoft.Json.Linq.JArray.FromObject(result.Messages)[0]["content"];
            var wireText = (string)content[0]["text"];
            var selected = result.MessageParts.Single().Single(part => part.Kind == "attachment_text");
            var actualEstimate = 4 + ModelContextBudget.EstimateTextTokens("user") + ModelContextBudget.EstimateTextTokens(wireText) +
                ModelContextBudget.EstimatedImageTokens;
            AssertEqual(1, reads, "selection reads the emitted image once per build");
            AssertEqual(2, content.Count, "exactly one selected image follows the text part");
            AssertEqual(actualEstimate, result.BaseEstimatedPromptTokens, "final estimate is derived from emitted text and selected media");
            var budget = ModelContextBudget.InputBudgetTokens(settings);
            AssertTrue(actualEstimate <= budget && budget - actualEstimate < ModelContextBudget.EstimatedImageTokens,
                "text consumes the available budget without a second image reserve or unbudgeted framing");
            AssertTrue(selected.SelectedCharacters > 0 && selected.Presentation == ContextPresentationKind.Fragment && wireText.Contains("[Content truncated]"),
                "bounded text selection remains explicit in model payload and manifest");
            AssertEqual(before, JsonConvert.SerializeObject(source), "selection does not mutate retained source messages");
            var audio = new ChatAttachment { Kind = "audio", FileName = "voice.wav", ContentType = "audio/wav", Size = 9999999 };
            var audioBuild = builder.Build(new[] { new ChatMessage { Role = "user", Content = "listen",
                Attachments = new List<ChatAttachment> { audio, text } } }, settings);
            AssertTrue(ModelContextBudget.InputBudgetTokens(settings) - audioBuild.EstimatedPromptTokens < ModelContextBudget.EstimatedImageTokens,
                "audio reservation uses selected bytes, not stale attachment size");
        }

        private static void AttachmentMediaCutoffNotices()
        {
            var settings = new AppSettings { Model = "media-cutoff", MaxTokens = 1024 };
            settings.ModelCapabilities[settings.Model] = new ModelCapabilitySettings { SupportsImages = true, MaxImagesPerPrompt = 1 };
            var image = new ChatAttachment { Id = "image-id", Kind = "image", FileName = "photo.png", ContentType = "image/png" };
            var skipped = new ChatAttachment { Id = "skip-id", Kind = "image", FileName = "other.png", ContentType = "image/png" };
            var pdf = new ChatAttachment { Id = "pdf-id", Kind = "pdf", FileName = "scan.pdf", PageCount = 4, PageTextLengths = new List<int> { 0, 0, 0, 0 } };
            var pdfReads = 0; var pdfLimit = 0; var imageReads = 0;
            var builder = new LlmMessageBuilder(a => { imageReads++; return new byte[] { 1 }; }, null,
                (s, a, limit, token) => {
                    if (a.Kind != "pdf") return null;
                    pdfReads++; pdfLimit = limit;
                    return new[] { new ModelImagePart { Bytes = new byte[] { 2 }, ContentType = "image/jpeg", PageNumber = 3, TotalPages = 4 } };
                });
            var analyzed = new ChatMessage { Role = "user", Content = "analysis", Attachments = new List<ChatAttachment> { image },
                AttachmentAnalysis = new AttachmentAnalysisContext { Content = "auxiliary result", AttachmentIds = new List<string> { image.Id } } };
            var native = new ChatMessage { Role = "tool", ToolCallId = "native", Content = "{}", Attachments = new List<ChatAttachment> { image } };
            var messages = new[] { new ChatMessage { Role = "user", ExcludeFromModelContext = true, Attachments = new List<ChatAttachment> { image } },
                native, analyzed, new ChatMessage { Role = "user", Content = "Compare", Attachments = new List<ChatAttachment> { image, skipped } },
                new ChatMessage { Role = "user", Content = "read scan", Attachments = new List<ChatAttachment> { pdf } } };
            var result = builder.Build(messages, settings);
            var wire = Newtonsoft.Json.Linq.JArray.FromObject(result.Messages);
            AssertEqual(1, imageReads, "native, excluded, analyzed and cutoff images are not read");
            AssertEqual(0, pdfReads, "exhausted PDF quota never invokes the renderer");
            AssertEqual("{}", (string)wire[0]["content"], "native tool-result content stays unchanged");
            AssertContains((string)wire[1]["content"], "auxiliary result", "analysis remains present without consuming image quota");
            AssertContains((string)wire[2]["content"][0]["text"], "other.png", "omitted image identity reaches the model");
            AssertContains((string)wire[3]["content"], "Лимит визуальных страниц", "scanned PDF cutoff remains explicit instead of a false capability error");
            AssertTrue(!result.MessageParts.Last().Single().OmittedCount.HasValue, "unrendered PDF omission count remains unknown");
            AssertTrue(!wire.ToString().Contains("skip-id"), "model notice does not expose diagnostic attachment IDs");
            settings.ModelCapabilities[settings.Model].MaxImagesPerPrompt = 2;
            var mixed = builder.Build(new[] { new ChatMessage { Role = "user", Content = "inspect", Attachments = new List<ChatAttachment> { image, pdf } } }, settings);
            var mixedText = (string)Newtonsoft.Json.Linq.JArray.FromObject(mixed.Messages)[0]["content"][0]["text"];
            AssertEqual(1, pdfReads, "PDF parts are selected only once");
            AssertEqual(1, pdfLimit, "renderer receives the remaining shared quota");
            AssertContains(mixedText, "\"image\":2,\"page\":3", "selected PDF page maps to the second emitted image");
            AssertContains(mixedText, "\"omittedPages\":3", "confirmed omitted pages reach the model");
            AssertEqual(3, mixed.MessageParts.Single().Single(p => p.Kind == "image_url" && p.SourceAttachmentId == pdf.Id).PageNumber.Value,
                "model caption and manifest use the same selected PDF part");
            settings.ModelCapabilities[settings.Model].SupportsImages = false;
            var unsupported = builder.Build(new[] { messages.Last() }, settings);
            AssertContains(JsonConvert.SerializeObject(unsupported.Messages), "не поддерживает изображения", "unsupported vision has its own model-visible reason");
            AssertEqual(1, pdfReads, "unsupported vision does not render PDF pages");
            settings.ModelCapabilities[settings.Model].SupportsImages = true;
            var unavailable = new LlmMessageBuilder().Build(new[] { messages.Last() }, settings);
            AssertContains(JsonConvert.SerializeObject(unavailable.Messages), "не подготовлены", "missing preparation differs from capability and quota");
        }

        private static void AttachmentRejectsUnsupportedFile()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var rejected = false;
                try
                {
                    store.Import("program.exe", "application/octet-stream", new byte[] { 1, 2, 3 }, "reject-test");
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
                AssertTrue(rejected, "unsupported attachment");

                rejected = false;
                try
                {
                    store.Import("archive.txt", "text/plain", new byte[] { 0x50, 0x4b, 0x03, 0x04, 1, 2 }, "reject-test");
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
                AssertTrue(rejected, "binary signature rejected");

                rejected = false;
                try
                {
                    store.Import("fake.mp3", "audio/mpeg", System.Text.Encoding.UTF8.GetBytes("not audio"), "reject-test");
                }
                catch (InvalidOperationException)
                {
                    rejected = true;
                }
                AssertTrue(rejected, "spoofed audio rejected");
            });
        }

        private static void AttachmentCleansStaleDrafts()
        {
            WithTempPaths(delegate(AppDataPaths paths)
            {
                var store = new AttachmentStore(paths);
                var attachment = store.Import(
                    "old.txt",
                    "text/plain",
                    System.Text.Encoding.UTF8.GetBytes("old"),
                    "cleanup-test");
                store.SaveDraftMetadata(attachment);
                var staging = Path.Combine(paths.AttachmentDirectory, "staging");
                foreach (var path in Directory.GetFiles(staging, attachment.Id + ".*"))
                {
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
                }

                new AttachmentStore(paths);
                AssertEqual(0, Directory.GetFiles(staging, attachment.Id + ".*").Length, "stale draft files");
            });
        }
    }
}
