using RNAssistant.Core.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Services;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Tools;
using RNAssistant.Runtime;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using ToolResultStatus = RNAssistant.Core.Tools.Contracts.ToolResultStatus;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void ResourcePdfPageTextUsesExactOriginal()
        {
            WithTempPaths(paths =>
            {
                var builder = new PdfDocumentBuilder();
                var font = builder.AddStandard14Font(Standard14Font.Helvetica);
                builder.AddPage(300, 300).AddText("alpha page only", 12, new PdfPoint(20, 250), font);
                builder.AddPage(300, 300).AddText("beta page only", 12, new PdfPoint(20, 250), font);
                var bytes = builder.Build();
                var hash = ArtifactViewerService.Sha256(bytes);
                var attachment = new ChatAttachment { Id = "pdf-page-source", Kind = "pdf", FileName = "pages.pdf",
                    ContentType = "application/pdf", ContentSha256 = hash, ContentByteLength = bytes.Length,
                    ExtractedCharCount = 1, PageCount = 2 };
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, Title = "pages.pdf",
                    MimeType = "application/pdf", SourceMessageId = message.Id,
                    ContentSha256 = hash, ContentByteLength = bytes.Length,
                    MetadataJson = "{\"attachmentId\":\"pdf-page-source\"}" };
                var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                var payloads = new ChatBlobStore(paths);
                var authorityStore = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(authorityStore, authorityStore,
                    new ResourceMutationJournal(paths), payloads);
                var readBytes = bytes;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => readBytes);
                var target = ResourceGatewayService.IntentTarget(gateway.Resolve(session,
                    ChatResourceUri.CreateArtifactRevision(session, artifact).Uri).Resource);
                var handler = new ResourceReadToolHandler(gateway, session, null, new AppSettings());
                var execution = new ToolRuntimeFixture().Context(toolId: ResourceToolCatalog.ReadToolId);
                Func<IDictionary<string, object>, ToolHandlerResult> read = args => handler.ExecuteAsync(
                    new ToolHandlerContext(execution, args), System.Threading.CancellationToken.None)
                    .GetAwaiter().GetResult();
                var selected = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 1 });
                AssertEqual(ToolResultStatus.Ok, selected.Result.Status, "page text read succeeds");
                var body = JObject.Parse(selected.Result.DataJson);
                AssertContains((string)body["text"], "beta page only", "selected page text");
                AssertTrue(((string)body["text"]).IndexOf("alpha", StringComparison.Ordinal) < 0,
                    "unselected page text is absent");
                AssertEqual(1, (int)body["pageIndex"], "page index reaches model");
                AssertEqual(2, (int)body["pageCount"], "page count comes from exact PDF");
                AssertEqual(ResourceCoverageKinds.CharacterRange, (string)body["coverage"]["kind"],
                    "text offset is scoped to page");
                AssertEqual("pdf-page:1", (string)body["coverage"]["address"], "character coordinates name page");
                AssertEqual(ResourceCoverageKinds.PageRange, (string)body["sourceCoverage"]["kind"],
                    "source coverage names original page");
                AssertTrue((bool)body["selectionComplete"] && !(bool)body["complete"] &&
                    !(bool)body["sourceComplete"], "full extracted page is not whole PDF or visual completeness");
                var terminal = AgentJsonProtocol.CreateToolResultMessage(new ToolInvocation {
                    ToolId = ResourceToolCatalog.ReadToolId, ToolCallId = "pdf-preview" }, selected.Result, ToolResultRoles.User);
                terminal.RunId = "pdf-preview-run";
                session.Messages.Add(terminal);
                session.Messages.Add(new ChatMessage { RunId = terminal.RunId, Activity = new ChatActivity {
                    ToolId = terminal.ToolName, ToolCallId = terminal.ToolCallId } });
                var preview = (RNAssistant.Office.Contracts.ToolTextBlockDto)new ToolResultPresentationService(null)
                    .Read(session, terminal.RunId, terminal.ToolCallId).Blocks.Single();
                AssertEqual((string)body["text"], preview.Text, "real PDF extraction reaches presentation unchanged");
                AssertTrue(preview.Complete && preview.Source.PageIndex == 1 && preview.Source.Coverage.Kind == ResourceCoverageKinds.PageRange,
                    "real full-page selection is complete within its original page, not the whole PDF");
                AssertContains(preview.Note, "не подтверждение OCR", "PDF caption states extraction limits");
                AssertEqual(ResourceCoverageKinds.PageRange,
                    selected.ResourceEvidence.Single().ReadMetadata.RequestedCoverage.Kind,
                    "page intent is retained separately from selected characters");
                AssertEqual(PdfAttachmentTextExtractor.PageViewProfile,
                    selected.ResourceEvidence.Single().ReadMetadata.ExtractionProfile,
                    "exact page evidence retains its extractor profile");
                AssertEqual(2, selected.ResourceEvidence.Single().ReadMetadata.SourcePageCount.Value,
                    "exact page evidence retains the original PDF page count");
                var reopenedEvidence = Newtonsoft.Json.JsonConvert.DeserializeObject<ResourceEvidence>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(selected.ResourceEvidence.Single()));
                AssertEqual(PdfAttachmentTextExtractor.PageViewProfile, reopenedEvidence.ReadMetadata.ExtractionProfile,
                    "PDF extraction provenance survives the durable evidence format");
                AssertTrue(body["extractionProfile"] == null,
                    "extractor provenance stays in evidence rather than model result data");
                var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                var scope = authority.Scope(session, false);
                AssertTrue(authorityStore.GetView(scope, exact, PdfAttachmentTextExtractor.PageViewProfile + ":1:0:" +
                    ((string)body["text"]).Length) != null &&
                    authorityStore.GetView(scope, exact, "text") == null,
                    "page extract is retained separately from flattened document text");
                var visible = ModelResultProjection.ProjectResourceData(ResourceToolCatalog.ReadToolId, body);
                AssertEqual(1, (int)visible["pageIndex"], "final model projection keeps page selector");
                var rangeRead = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["startPage"] = 0, ["pageCount"] = 2 });
                AssertEqual(ToolResultStatus.Ok, rangeRead.Result.Status, "exact PDF range read succeeds");
                var range = JObject.Parse(rangeRead.Result.DataJson);
                AssertContains((string)range["text"], "alpha page only", "range includes first extracted page");
                AssertContains((string)range["text"], "beta page only", "range includes second extracted page");
                AssertEqual(ResourceCoverageKinds.PageRange, (string)range["coverage"]["kind"],
                    "range evidence covers only complete extracted pages");
                AssertEqual(2L, (long)range["coverage"]["end"], "range end is exclusive");
                AssertTrue((bool)range["selectionComplete"] && !(bool)range["complete"] &&
                    !(bool)range["sourceComplete"] && range["nextPageIndex"] == null,
                    "complete requested text range is still not whole visual PDF evidence");
                AssertEqual(2L, rangeRead.ResourceEvidence.Single().ReadMetadata.RequestedCoverage.End.Value,
                    "requested page range survives in read evidence");
                AssertEqual(PdfAttachmentTextExtractor.RangeViewProfile,
                    rangeRead.ResourceEvidence.Single().ReadMetadata.ExtractionProfile,
                    "exact range evidence retains its extractor profile");
                AssertEqual(2, rangeRead.ResourceEvidence.Single().ReadMetadata.SourcePageCount.Value,
                    "exact range evidence retains the original PDF page count");
                AssertTrue(authorityStore.GetView(scope, exact,
                    PdfAttachmentTextExtractor.RangeViewProfile + ":0:2") != null &&
                    authorityStore.GetView(scope, exact, "text") == null,
                    "range extraction retains its own partial view, never flattened text");
                var candidate = gateway.Find(session, "pages.pdf", "all").Items
                    .Single(item => item.Target == target);
                AssertContains(candidate.Usage, "startPage/pageCount", "PDF candidate explains range selector");
                var boundedRange = gateway.Read(session, new ResourceReadRequest {
                    Reference = exact, Representation = ResourceRepresentations.Text,
                    PageStart = 0, PageRangeCount = 2, MaxChars = 40
                }).Result;
                var continuation = ResourceReadProjection.FromPdfRange(boundedRange, target,
                    "attachment", "conversation", 0, 2);
                AssertEqual(1, continuation.NextPageIndex.Value,
                    "range stops before the next full page when the model budget fills");
                AssertTrue(!continuation.SelectionComplete.Value && boundedRange.Coverage.End == 1,
                    "partial range never claims the skipped page");
                var modelRange = ModelResultProjection.ProjectResourceData(ResourceToolCatalog.ReadToolId,
                    JObject.FromObject(continuation));
                AssertEqual(1, (int)modelRange["nextPageIndex"],
                    "final model projection preserves exact range continuation");
                AssertEqual("resource_page_window_required", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.Read(session, new ResourceReadRequest { Reference = exact,
                        Representation = ResourceRepresentations.Text, PageStart = 0,
                        PageRangeCount = 2, MaxChars = 10 })).ErrorCode,
                    "a single oversized page directs the caller to character windows");
                var bounded = gateway.Read(session, new ResourceReadRequest {
                    Reference = exact, Representation = ResourceRepresentations.Text,
                    PageIndex = 1, PageStartChar = 0, PageCharCount = 4
                }).Result;
                AssertTrue(ResourceReadProjection.FromPdfPage(bounded, target, "attachment", "conversation",
                    1, 0, 4, false).SelectionComplete == false,
                    "automatic first page window does not claim the whole page");
                var text = (string)body["text"];
                var window = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 1,
                    ["startChar"] = 5, ["charCount"] = 4 });
                var fragment = JObject.Parse(window.Result.DataJson);
                AssertEqual(text.Substring(5, 4), (string)fragment["text"], "page character window is exact");
                AssertEqual(5, (int)fragment["coverage"]["start"], "window starts at requested page offset");
                AssertTrue((bool)fragment["selectionComplete"] && !(bool)fragment["complete"],
                    "window completion never claims whole page");
                AssertTrue(fragment["sourceCoverage"] == null &&
                    window.ResourceEvidence.Single().ReadMetadata.RequestedCoverage.Kind == ResourceCoverageKinds.CharacterRange,
                    "partial page window reports only its exact requested character range");
                var schema = JObject.Parse(ResourceReadToolHandler.Descriptor.ParametersJson);
                string schemaError;
                AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 1,
                    ["startChar"] = 5, ["charCount"] = 4
                }, schema, false, out schemaError), "schema accepts page window");
                AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = target, ["representation"] = "text", ["startPage"] = 0,
                    ["pageCount"] = 2
                }, schema, false, out schemaError), "schema accepts exact page range");
                AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = target, ["representation"] = "text", ["startPage"] = 0,
                    ["pageCount"] = 2, ["pageIndex"] = 1
                }, schema, false, out schemaError), "schema rejects mixed page selectors");
                AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 1,
                    ["startChar"] = 5
                }, schema, false, out schemaError), "schema rejects incomplete page window");
                var mixedOffice = read(new Dictionary<string, object> {
                    ["type"] = "office", ["target"] = target, ["representation"] = "text",
                    ["pageIndex"] = 1, ["path"] = "rows" });
                AssertEqual("resource_page_selector_invalid",
                    (string)JObject.Parse(mixedOffice.Result.DataJson)["code"],
                    "Office PDF page rejects a structural selector even through CLI binding");
                var outside = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 2 });
                AssertTrue(outside.Result.Status != ToolResultStatus.Ok,
                    "out-of-bounds page fails explicitly");
                var outsideRange = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["startPage"] = 2,
                    ["pageCount"] = 1 });
                AssertTrue(outsideRange.Result.Status != ToolResultStatus.Ok,
                    "out-of-bounds page range fails explicitly");
                readBytes = new byte[] { 1, 2, 3 };
                var changed = read(new Dictionary<string, object> {
                    ["target"] = target, ["representation"] = "text", ["pageIndex"] = 0 });
                AssertTrue(changed.Result.Status != ToolResultStatus.Ok,
                    "mismatched original bytes cannot produce page evidence");
            });
        }

        private static void ResourceWorkspacePdfPageTextUsesSharedSelector()
        {
            WithTempPaths(paths =>
            {
                var builder = new PdfDocumentBuilder();
                var font = builder.AddStandard14Font(Standard14Font.Helvetica);
                builder.AddPage(300, 300).AddText("workspace first", 12, new PdfPoint(20, 250), font);
                builder.AddPage(300, 300).AddText("workspace second" + new string('x', 1200),
                    12, new PdfPoint(20, 250), font);
                var workspace = new WorkspaceStore(paths).Open(System.IO.Path.Combine(paths.Root, "pdf-workspace"));
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(workspace.RootPath, "pages.pdf"), builder.Build());
                var provider = new WorkspaceFileResourceProvider(new WorkspaceFileService(paths), workspace);
                var handler = new WorkspaceResourceHandler(provider, null, () => null, false, null, 1000);
                var execution = new ToolRuntimeFixture().Context(toolId: ResourceToolCatalog.ReadToolId);
                var read = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["pageIndex"] = 1, ["startChar"] = 10, ["charCount"] = 6 }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolResultStatus.Ok, read.Result.Status, "workspace page selection succeeds");
                var body = JObject.Parse(read.Result.DataJson);
                AssertEqual("second", (string)body["text"], "workspace page window uses exact page text");
                AssertEqual(1, (int)body["pageIndex"], "workspace page index reaches model");
                AssertEqual(2, (int)body["pageCount"], "workspace page count reaches model");
                AssertEqual("pdf-page:1", (string)body["coverage"]["address"],
                    "workspace character window is page-local");
                AssertTrue(body["sourceCoverage"] == null,
                    "partial page window does not claim a complete page range");
                AssertTrue((bool)body["selectionComplete"] && !(bool)body["complete"] &&
                    !(bool)body["sourceComplete"], "workspace page evidence remains partial");
                AssertEqual("second", new ChatBlobStore(paths).ReadText(read.ResourceEvidence.Single().Payload.ToBlobReference()),
                    "workspace page window has exact retained bytes");
                AssertEqual(PdfAttachmentTextExtractor.PageViewProfile,
                    read.ResourceEvidence.Single().ReadMetadata.ExtractionProfile,
                    "workspace page evidence retains the shared extractor profile");
                AssertEqual(2, read.ResourceEvidence.Single().ReadMetadata.SourcePageCount.Value,
                    "workspace page evidence retains the original PDF page count");
                AssertEqual(ResourceCoverageKinds.CharacterRange, read.ResourceEvidence.Single().Coverage.Kind,
                    "workspace observation never claims whole PDF");
                var automatic = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["pageIndex"] = 1 }), System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                var firstWindow = JObject.Parse(automatic.Result.DataJson);
                AssertEqual(1000, (int)firstWindow["returnedCharacters"],
                    "automatic page read respects model context window");
                AssertTrue(!(bool)firstWindow["selectionComplete"] &&
                    (int)firstWindow["totalCharacters"] > 1000 &&
                    !(bool)firstWindow["complete"] && firstWindow["sourceCoverage"] == null,
                    "incomplete automatic page read exposes continuation bounds");
                var rangeRead = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["startPage"] = 0, ["pageCount"] = 2 }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolResultStatus.Ok, rangeRead.Result.Status, "workspace PDF range read succeeds");
                var range = JObject.Parse(rangeRead.Result.DataJson);
                AssertContains((string)range["text"], "workspace first", "range includes first full page");
                AssertTrue(((string)range["text"]).IndexOf("workspace second", StringComparison.Ordinal) < 0,
                    "range stops before a page that does not fit the model budget");
                AssertEqual(1, (int)range["nextPageIndex"], "next page is an exact continuation");
                AssertTrue(!(bool)range["selectionComplete"] &&
                    (string)range["coverage"]["kind"] == ResourceCoverageKinds.PageRange &&
                    (long)range["coverage"]["end"] == 1,
                    "workspace evidence covers only whole returned pages");
                AssertEqual(2L, rangeRead.ResourceEvidence.Single().ReadMetadata.RequestedCoverage.End.Value,
                    "workspace evidence retains the requested range separately");
                AssertEqual(PdfAttachmentTextExtractor.RangeViewProfile,
                    rangeRead.ResourceEvidence.Single().ReadMetadata.ExtractionProfile,
                    "workspace range evidence retains the shared extractor profile");
                AssertEqual(2, rangeRead.ResourceEvidence.Single().ReadMetadata.SourcePageCount.Value,
                    "workspace range evidence retains the original PDF page count");
                AssertEqual((string)range["text"], new ChatBlobStore(paths).ReadText(
                    rangeRead.ResourceEvidence.Single().Payload.ToBlobReference()),
                    "workspace range retains exact selected bytes");
                var directRange = provider.ReadPdfPageRangeText("pages.pdf", 0, 2, 4000);
                AssertTrue(ResourceReadProjection.FromPdfRange(directRange.Result, "pages.pdf", "file", "workspace", 0, 2)
                    .SelectionComplete == true && directRange.Result.Coverage.End == 2,
                    "shared selector completes when both extracted pages fit");
                AssertEqual(PdfAttachmentTextExtractor.RangeViewProfile, directRange.Result.ExtractionProfile,
                    "direct workspace provider reports the same derived view profile");
                AssertEqual(PdfAttachmentTextExtractor.RangeViewProfile,
                    directRange.Evidence.Single().ReadMetadata.ExtractionProfile,
                    "direct workspace observation retains the extraction profile before model projection");
                AssertEqual(2, directRange.Evidence.Single().ReadMetadata.SourcePageCount.Value,
                    "direct workspace observation retains source page count before model projection");
                var oversizedRange = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["startPage"] = 1, ["pageCount"] = 1 }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual("resource_page_window_required", (string)JObject.Parse(oversizedRange.Result.DataJson)["code"],
                    "one oversized page requires the existing character window");
                var find = new WorkspaceResourceHandler(provider, null, () => null, true, null, 1000);
                var found = find.ExecuteAsync(new ToolHandlerContext(
                    new ToolRuntimeFixture().Context(toolId: ResourceToolCatalog.FindToolId),
                    new Dictionary<string, object> { ["query"] = "pages.pdf" }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertContains((string)JObject.Parse(found.Result.DataJson)["items"][0]["usage"],
                    "pageIndex", "workspace discovery explains PDF selector");
                var schema = JObject.Parse(WorkspaceResourceSchema.Create(false, true, true, 1000, false));
                string error;
                AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = "pages.pdf", ["representation"] = "text", ["pageIndex"] = 1,
                    ["startChar"] = 10, ["charCount"] = 6
                }, schema, false, out error), "CLI file schema accepts PDF page window");
                AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                    ["type"] = "office", ["target"] = "attachment: pages.pdf",
                    ["representation"] = "text", ["pageIndex"] = 1
                }, schema, false, out error), "CLI Office binding accepts PDF page selector");
                var rangeArguments = new JObject {
                    ["target"] = "pages.pdf", ["representation"] = "text",
                    ["startPage"] = 0, ["pageCount"] = 2
                };
                AssertTrue(ToolSchemaSupport.ValidateArguments(rangeArguments,
                    (JObject)schema["anyOf"][0], false, out error),
                    "CLI file range variant accepts PDF page range: " + error);
                AssertTrue(ToolSchemaSupport.ValidateArguments(rangeArguments,
                    schema, false, out error), "CLI file schema accepts PDF page range: " + error);
                AssertTrue(ToolSchemaSupport.ValidateArguments(new JObject {
                    ["type"] = "office", ["target"] = "attachment: pages.pdf",
                    ["representation"] = "text", ["startPage"] = 0, ["pageCount"] = 2
                }, schema, false, out error), "CLI Office binding accepts PDF page range");
                var officeSchema = JObject.Parse(ResourceReadToolHandler.Descriptor.ParametersJson);
                var section = new JObject { ["target"] = "document: notes.md",
                    ["representation"] = "text", ["section"] = "Tasks" };
                AssertTrue(ToolSchemaSupport.ValidateArguments(section, officeSchema, false, out error),
                    "direct Office schema offers section selection");
                section["type"] = "office";
                AssertTrue(ToolSchemaSupport.ValidateArguments(section, schema, false, out error),
                    "CLI Office binding offers the same section selection: " + error);
                var incompleteLines = new JObject { ["target"] = "VBA module: Module1",
                    ["representation"] = "source", ["startLine"] = 1 };
                AssertTrue(!ToolSchemaSupport.ValidateArguments(incompleteLines, officeSchema, false, out error),
                    "direct Office schema requires paired line selectors");
                incompleteLines["type"] = "office";
                AssertTrue(!ToolSchemaSupport.ValidateArguments(incompleteLines, schema, false, out error),
                    "CLI Office binding rejects the same incomplete line selection");
                AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = "pages.pdf", ["representation"] = "text",
                    ["startPage"] = 0, ["pageCount"] = 2, ["startChar"] = 0, ["charCount"] = 5
                }, schema, false, out error), "CLI schema rejects mixing range and character selectors");
                AssertTrue(!ToolSchemaSupport.ValidateArguments(new JObject {
                    ["target"] = "pages.pdf", ["representation"] = "text", ["pageIndex"] = 1,
                    ["startChar"] = 10
                }, schema, false, out error), "CLI schema rejects incomplete PDF page window");
                var mixedWorkspace = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["pageIndex"] = 1, ["path"] = "rows" }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual("resource_page_selector_invalid",
                    (string)JObject.Parse(mixedWorkspace.Result.DataJson)["code"],
                    "workspace PDF page rejects the same structural selector");
                var outside = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "pages.pdf", ["representation"] = "text",
                        ["pageIndex"] = 2 }), System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertTrue(outside.Result.Status != ToolResultStatus.Ok, "workspace invalid page fails explicitly");
                var longPdf = new PdfDocumentBuilder();
                var longFont = longPdf.AddStandard14Font(Standard14Font.Helvetica);
                for (var index = 0; index < 120; index++)
                    longPdf.AddPage(300, 300).AddText("page " + index, 12,
                        new PdfPoint(20, 250), longFont);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(workspace.RootPath, "long.pdf"), longPdf.Build());
                var longRead = handler.ExecuteAsync(new ToolHandlerContext(execution,
                    new Dictionary<string, object> { ["target"] = "long.pdf", ["representation"] = "text",
                        ["startPage"] = 0, ["pageCount"] = 3 }),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolResultStatus.Ok, longRead.Result.Status, "long PDF page range succeeds");
                var longResult = JObject.Parse(longRead.Result.DataJson);
                AssertEqual(120, (int)longResult["pageCount"], "long PDF reports original page count");
                AssertEqual(3L, (long)longResult["coverage"]["end"],
                    "three extracted pages retain only their selected coverage");
                AssertTrue((bool)longResult["selectionComplete"] && !(bool)longResult["complete"] &&
                    !(bool)longResult["sourceComplete"], "three pages never claim the whole PDF");
                AssertEqual(120, longRead.ResourceEvidence.Single().ReadMetadata.SourcePageCount.Value,
                    "long PDF evidence keeps source extent separate from selected coverage");
            });
        }

        private static void ResourceBinaryLeaseUsesCanonicalViews()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var bytes = new byte[] { 1, 2, 3, 4 };
                var hash = ArtifactViewerService.Sha256(bytes);
                var attachment = new ChatAttachment { Id = "binary", Kind = "image", FileName = "image.png", ContentType = "image/png",
                    ContentSha256 = hash, ContentByteLength = bytes.Length };
                var message = new ChatMessage { Role = "user", Content = "Read this image.", Attachments = new List<ChatAttachment> { attachment } };
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Image, Title = "image.png", MimeType = "image/png",
                    SourceMessageId = message.Id, ContentSha256 = hash, ContentByteLength = bytes.Length, MetadataJson = "{\"attachmentId\":\"binary\"}" };
                var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                var reads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => { reads++; return bytes; });
                using (var data = new ResourceDataPlaneService(gateway, (chat, owner) => chat == session.Id && owner == "viewer"))
                {
                    var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                    var described = gateway.Resolve(session, exact.Uri).Resource;
                    AssertTrue(described.Representations.Contains("image") && described.Representations.Contains("thumbnail"),
                        "existing image views are discoverable before capture");
                    var found = gateway.Find(session, "image.png", "all");
                    AssertTrue(found.Items.Any(item => item.Representations.Contains("raw") &&
                        item.Representations.Contains("image")), "runtime discovery keeps application binary views");
                    var modelFind = ModelResultProjection.ProjectResourceData(ResourceToolCatalog.FindToolId,
                        JObject.Parse(ResourceFindProjection.Serialize(found)));
                    var modelItem = ((JArray)modelFind["items"]).OfType<JObject>()
                        .First(item => (string)item["title"] == "image.png");
                    var modelViews = ((JArray)modelItem["representations"]).Values<string>().ToArray();
                    var readSchema = JObject.Parse(ResourceReadToolHandler.Descriptor.ParametersJson);
                    string schemaError;
                    AssertTrue(modelViews.Contains(ResourceRepresentations.Metadata) &&
                        !modelViews.Contains("raw") && !modelViews.Contains("image") &&
                        !modelViews.Contains("thumbnail") && !modelViews.Contains("render-page") &&
                        modelViews.All(view => {
                            var arguments = new JObject { ["target"] = (string)modelItem["target"],
                                ["representation"] = view };
                            if (view == ResourceRepresentations.Tree) arguments["pointer"] = "";
                            return ToolSchemaSupport.ValidateArguments(arguments, readSchema, false, out schemaError);
                        }),
                        "model discovery offers only core.read representations");
                    AssertTrue((string)modelItem["mimeType"] == "image/png" && (long?)modelItem["byteLength"] == bytes.Length,
                        "model receives known MIME and physical byte length without a token estimate");
                    var imageCapability = described.ViewCapabilities.Single(item => item.View == "image");
                    AssertEqual(ArtifactViewerService.MaximumImageBytes, imageCapability.MaxPayloadBytes.Value, "declared image bound");
                    AssertTrue(imageCapability.SupportsOffset && !imageCapability.SupportsFields && imageCapability.SupportsStream,
                        "binary chunks advertise byte offsets, never record fields");
                    AssertEqual(3, gateway.List(session, "chat", null, null, 10).Items.Single().ViewCapabilities.Count,
                        "list and resolve share metadata-only capabilities");
                    AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() =>
                        data.Open(session, "viewer", exact, "render-page", "0")).ErrorCode, "image cannot negotiate a PDF view");
                    AssertEqual("RESOURCE_VIEW_INVALID", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                        new ResourceReadRequest { Reference = exact, Representation = "image", Fields = new List<string> { "field" } })).ErrorCode,
                        "unsupported binary selectors refuse before capture");
                    AssertEqual(0, reads, "discovery and failed negotiation read no source bytes");
                    var opened = data.Open(session, "viewer", exact, "image");
                    AssertTrue(opened.Binary != null && opened.Binary.Payload.Sha256 == hash, "lease pins the CAS binary view");
                    var wire = Newtonsoft.Json.JsonConvert.SerializeObject(opened);
                    AssertTrue(!wire.Contains("AQIDBA==") && !wire.Contains("base64"), "control plane contains metadata only");
                    var router = new ResourceDataRouter(data);
                    var response = router.Handle("GET", opened.Url, System.Threading.CancellationToken.None);
                    AssertEqual(200, response.StatusCode, "same resource router serves binary data");
                    AssertEqual("image/png", response.ContentType, "binary content type is negotiated, never sniffed");
                    using (var body = new System.IO.MemoryStream()) { response.Body.CopyTo(body); AssertTrue(bytes.SequenceEqual(body.ToArray()), "exact bytes travel outside the bridge"); }
                    data.Close(session.Id, "viewer", opened.LeaseId);
                    AssertEqual(409, router.Handle("GET", opened.Url, System.Threading.CancellationToken.None).StatusCode, "closed binary capabilities fail");
                    var again = data.Open(session, "viewer", exact, "image");
                    AssertEqual(1, reads, "retained binary metadata and bytes reuse CAS, not an independent viewer cache");
                    var scan = new CasReachabilityScan(); store.ScanCasReferences(scan);
                    AssertTrue(scan.References.Any(item => item.Reference.Sha256 == hash), "binary view bytes are durable retention roots");
                    data.Close(session.Id, "viewer", again.LeaseId);
                    var scope = authority.Scope(session, false);
                    foreach (var retainedView in new[] { "thumbnail", ArtifactViewerService.ImageThumbnailRetentionView })
                    {
                        var width = retainedView == "thumbnail" ? 320 : 1280;
                        var preview = new ResourceBinaryView
                        {
                            Payload = PayloadRef.FromBlob(payloads.StoreBytes(BitConverter.GetBytes(width), "image/jpeg")),
                            Width = width, Height = width * 3 / 4
                        };
                        var metadata = PayloadRef.FromBlob(payloads.StoreText(Newtonsoft.Json.JsonConvert.SerializeObject(preview), "application/json"));
                        store.RegisterView(scope, new ResourceRevisionView(exact, "binary:" + retainedView, preview.Payload.Sha256,
                            metadata, ResourceCoverage.Whole(), new[] { preview.Payload }));
                        if (retainedView == "thumbnail")
                            store.RegisterView(scope, new ResourceRevisionView(exact, retainedView, preview.Payload.Sha256,
                                preview.Payload, ResourceCoverage.Whole()));
                    }
                    var oldPreview = store.GetView(scope, exact, "thumbnail");
                    var sharp = data.Open(session, "viewer", exact, "thumbnail");
                    AssertEqual(1280, sharp.Binary.Width, "chat reads the current renderer profile instead of the old 320px view");
                    AssertEqual("thumbnail", sharp.View, "renderer profile stays internal to retention");
                    AssertEqual(hash, sharp.Descriptor.Metadata["sourceContentSha256"], "preview keeps exact original evidence");
                    AssertEqual(sharp.Binary.Payload.Sha256,
                        store.GetView(scope, exact, ArtifactViewerService.ImageThumbnailRetentionView).ContentSha256,
                        "publication uses the same renderer profile as the binary metadata");
                    AssertEqual(oldPreview.ContentSha256, store.GetView(scope, exact, "thumbnail").ContentSha256,
                        "a sharper preview never overwrites the old immutable view");
                    AssertEqual(1, reads, "retained high-DPI previews reuse CAS without reading originals");
                    data.Close(session.Id, "viewer", sharp.LeaseId);
                    RuntimeThrows<OperationCanceledException>(() => data.Open(session, "viewer", exact, "image",
                        cancellationToken: new System.Threading.CancellationToken(true)));
                    RuntimeThrows<ResourceRequestException>(() => data.Open(session, "viewer", exact, "image",
                        validate: result => data.CloseWorkspace(session.Id, "viewer")));
                    for (var index = 0; index < 64; index++) data.Open(session, "viewer", exact, "image");
                    var validated = false;
                    RuntimeThrows<ResourceRequestException>(() => data.Open(session, "viewer", exact, "image",
                        validate: result => validated = true));
                    AssertTrue(!validated, "lease limits reject before another capture/validation, not after allocating bulk payloads");
                    data.CloseWorkspace(session.Id, "viewer");
                    AssertTrue(data.Open(session, "viewer", exact, "image").LeaseId != null,
                        "cancelled opens and closed workspaces release every reserved slot");
                }
            });
        }

        private static void ResourceBinaryCapabilitiesAndRetainedBounds()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var source = payloads.StoreBytes(new byte[] { 1, 2, 3 }, "application/pdf");
                var attachment = new ChatAttachment { Id = "binary-source", Kind = "pdf", ContentType = "application/pdf",
                    ContentSha256 = source.Sha256, ContentByteLength = source.ByteLength, PageCount = 2 };
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, MimeType = "application/pdf",
                    SourceMessageId = message.Id, ContentSha256 = source.Sha256, ContentByteLength = source.ByteLength,
                    MetadataJson = "{\"attachmentId\":\"binary-source\"}" };
                var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                var reads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => { reads++; throw new InvalidOperationException("unexpected hydration"); });
                var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                var descriptor = gateway.Resolve(session, exact.Uri).Resource;
                AssertEqual(ArtifactPdfViewerService.MaximumPageImageBytes,
                    descriptor.ViewCapabilities.Single(item => item.View == "render-page").MaxPayloadBytes.Value, "PDF page bound");
                AssertEqual(ArtifactPdfViewerService.MaximumThumbnailImageBytes,
                    descriptor.ViewCapabilities.Single(item => item.View == "page-thumbnail").MaxPayloadBytes.Value, "PDF thumbnail bound");
                AssertEqual("RESOURCE_VIEW_INVALID", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = exact, Representation = ResourceRepresentations.RenderPage,
                        ViewPath = "2" })).ErrorCode,
                    "a page outside the exact PDF refuses before rendering or retained lookup");
                AssertTrue(!descriptor.Representations.Contains("image"), "PDF original is not an image view");
                var found = gateway.Find(session, string.Empty, "all");
                var pdfCandidate = found.Items.First(item => item.Representations.Contains("render-page"));
                var modelFind = ModelResultProjection.ProjectResourceData(ResourceToolCatalog.FindToolId,
                    JObject.Parse(ResourceFindProjection.Serialize(found)));
                var modelViews = ((JArray)((JArray)modelFind["items"]).OfType<JObject>()
                    .First(item => (string)item["target"] == pdfCandidate.Target)["representations"]).Values<string>();
                AssertTrue(modelViews.Contains(ResourceRepresentations.Metadata) &&
                    !modelViews.Contains("render-page") && !modelViews.Contains("page-thumbnail") &&
                    !modelViews.Contains("raw"), "model find does not advertise application-only PDF pages");
                AssertEqual(0, new ResourceGatewayService(null, null, null, authority: authority)
                    .Resolve(session, exact.Uri).Resource.ViewCapabilities.Count, "unconfigured binary owner advertises no binary views");
                attachment.ContentType = "text/html";
                AssertEqual(0, gateway.Resolve(session, exact.Uri).Resource.ViewCapabilities.Count, "inconsistent MIME offers no binary view");
                attachment.ContentType = "application/pdf";
                var scope = authority.Scope(session, false);
                store.RegisterRevision(scope, new ResourceRevisionMetadata(exact, source.Sha256));
                foreach (var view in new[] { "render-page", "page-thumbnail" })
                {
                    var retained = new ResourceBinaryView { Payload = view == "render-page"
                        ? new PayloadRef(source.Sha256, source.ByteLength, "text/html")
                        : new PayloadRef(source.Sha256, ArtifactPdfViewerService.MaximumThumbnailImageBytes + 1, "image/jpeg") };
                    var metadata = PayloadRef.FromBlob(payloads.StoreText(Newtonsoft.Json.JsonConvert.SerializeObject(retained), "application/json"));
                    store.RegisterView(scope, new ResourceRevisionView(exact, "binary:" + view + ":0", retained.Payload.Sha256,
                        metadata, ResourceCoverage.Whole(), new[] { retained.Payload }));
                    AssertTrue(ModelContextInspectorService.RetainedCoverage(
                        store.GetView(scope, exact, "binary:" + view + ":0")) == null,
                        "legacy page metadata cannot appear as whole-source coverage in Inspector");
                    AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                        new ResourceReadRequest { Reference = exact, Representation = view, ViewPath = "0" })).ErrorCode,
                        "retained metadata cannot bypass the negotiated MIME or per-view bound");
                }
                var jpeg = PayloadRef.FromBlob(payloads.StoreBytes(new byte[] { 0xff, 0xd8, 0xff, 0xd9 }, "image/jpeg"));
                var wrongPage = new ResourceBinaryView { Payload = jpeg, Width = 1, Height = 1,
                    PageIndex = 0, PageCount = 2 };
                var wrongPageMetadata = PayloadRef.FromBlob(payloads.StoreText(
                    Newtonsoft.Json.JsonConvert.SerializeObject(wrongPage), "application/json"));
                store.RegisterView(scope, new ResourceRevisionView(exact, "binary:render-page:1", jpeg.Sha256,
                    wrongPageMetadata, ResourceCoverage.Whole(), new[] { jpeg }));
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = exact, Representation = ResourceRepresentations.RenderPage,
                        ViewPath = "1" })).ErrorCode,
                    "retained PDF page metadata must match the requested page without recapture");
                var matchingPage = new ResourceBinaryView { Payload = jpeg, Width = 1, Height = 1,
                    PageIndex = 1, PageCount = 2 };
                var matchingMetadata = PayloadRef.FromBlob(payloads.StoreText(
                    Newtonsoft.Json.JsonConvert.SerializeObject(matchingPage), "application/json"));
                store.RegisterView(scope, new ResourceRevisionView(exact, "binary:page-thumbnail:1", jpeg.Sha256,
                    matchingMetadata, ResourceCoverage.Whole(), new[] { jpeg }));
                var legacyPage = gateway.Read(session, new ResourceReadRequest { Reference = exact,
                    Representation = ResourceRepresentations.PageThumbnail, ViewPath = "1" }).Result;
                AssertTrue(legacyPage.Coverage.Kind == ResourceCoverageKinds.PageRange &&
                    legacyPage.Coverage.Start == 1 && legacyPage.Coverage.End == 2,
                    "matching legacy page metadata stays readable with exact read coverage");
                var countArtifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, MimeType = "application/pdf",
                    SourceMessageId = message.Id, ContentSha256 = source.Sha256, ContentByteLength = source.ByteLength,
                    MetadataJson = "{\"attachmentId\":\"binary-source\"}" };
                session.Artifacts.Add(countArtifact);
                var countExact = ChatResourceUri.CreateArtifactRevision(session, countArtifact);
                store.RegisterRevision(scope, new ResourceRevisionMetadata(countExact, source.Sha256));
                var wrongCount = new ResourceBinaryView { Payload = jpeg, Width = 1, Height = 1,
                    PageIndex = 1, PageCount = 3 };
                var wrongCountMetadata = PayloadRef.FromBlob(payloads.StoreText(
                    Newtonsoft.Json.JsonConvert.SerializeObject(wrongCount), "application/json"));
                store.RegisterView(scope, new ResourceRevisionView(countExact, "binary:render-page:1", jpeg.Sha256,
                    wrongCountMetadata, ResourceCoverage.Whole(), new[] { jpeg }));
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = countExact, Representation = ResourceRepresentations.RenderPage,
                        ViewPath = "1" })).ErrorCode,
                    "retained page count must equal the exact attachment extent");
                AssertEqual(0, reads, "discovery and rejected retained views do not render or hydrate source bytes");
            });
        }

        private static void ResourceBinaryMetadataUnavailable()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var original = payloads.StoreBytes(new byte[] { 1, 2, 3 }, "image/png");
                var session = new ChatSession();
                var reads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => { reads++; throw new InvalidOperationException("retained views must not recapture"); });
                var scope = authority.Scope(session, false);
                foreach (var view in new[] { "raw", "thumbnail" })
                foreach (var defect in new[] { "missing", "null-record", "invalid-json", "invalid-payload", "trailing-json",
                    "invalid-utf8", "no-payload", "no-part", "wrong-part", "wrong-hash", "wrong-mime" })
                {
                    var attachment = new ChatAttachment { Id = view + defect, Kind = "image", ContentType = original.ContentType,
                        ContentSha256 = original.Sha256, ContentByteLength = original.ByteLength };
                    var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                    var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Image, MimeType = original.ContentType,
                        SourceMessageId = message.Id, ContentSha256 = original.Sha256, ContentByteLength = original.ByteLength,
                        MetadataJson = new JObject { ["attachmentId"] = attachment.Id }.ToString() };
                    session.Messages.Add(message); session.Artifacts.Add(artifact);
                    var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                    var body = new PayloadRef(original.Sha256, original.ByteLength,
                        view == "raw" ? "application/octet-stream" : "image/jpeg");
                    var record = new ResourceBinaryView { Payload = body, Width = 1, Height = 1 };
                    var json = Newtonsoft.Json.JsonConvert.SerializeObject(record);
                    if (defect == "invalid-json") json = "{";
                    if (defect == "invalid-payload") json = "{\"payload\":{\"sha256\":\"invalid\",\"byteLength\":-1}}";
                    if (defect == "trailing-json") json += " {}";
                    if (defect == "no-payload") json = "{}";
                    var metadata = PayloadRef.FromBlob(defect == "invalid-utf8"
                        ? payloads.StoreBytes(new byte[] { 0xff }, "application/json")
                        : payloads.StoreText(json, defect == "wrong-mime" ? "text/plain" : "application/json"));
                    if (defect == "missing") System.IO.File.Delete(payloads.PathFor(metadata.Sha256));
                    var parts = defect == "no-part" ? new PayloadRef[0] : new[] { defect == "wrong-part"
                        ? new PayloadRef(body.Sha256, body.ByteLength + 1, body.ContentType) : body };
                    store.RegisterRevision(scope, new ResourceRevisionMetadata(exact, original.Sha256));
                    var retainedView = view == "thumbnail" ? ArtifactViewerService.ImageThumbnailRetentionView : view;
                    store.RegisterView(scope, new ResourceRevisionView(exact, "binary:" + retainedView,
                        defect == "wrong-hash" ? new string('a', 64) : body.Sha256,
                        defect == "null-record" ? null : metadata, ResourceCoverage.Whole(), parts));
                    var before = authority.CaptureMany(new[] { scope }).Get(scope).Generation;
                    using (var data = new ResourceDataPlaneService(gateway))
                    {
                        var error = RuntimeThrows<ResourceRequestException>(() => data.Open(session, "workspace", exact, view));
                        AssertEqual(defect == "missing" ? "RESOURCE_SNAPSHOT_MISSING" : defect == "invalid-utf8" ?
                            "RESOURCE_SNAPSHOT_ENCODING" : "RESOURCE_SNAPSHOT_UNAVAILABLE", error.ErrorCode, view + "/" + defect + " has a canonical exact-snapshot failure");
                        AssertTrue(!error.Retryable, "broken retained metadata cannot suggest recapture");
                    }
                    AssertEqual(0, reads, view + "/" + defect + " does not read original bytes or render");
                    AssertEqual(before, authority.CaptureMany(new[] { scope }).Get(scope).Generation, "failed read does not publish or heal authority");
                }
            });
        }

        private static void ResourceRawOriginalBytes()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                foreach (var bytes in new[] { new byte[0], System.Text.Encoding.UTF8.GetBytes("\uFEFF<script>not a page</script>\r\n語😀" + new string('語', 40000)) })
                {
                    var hash = ArtifactViewerService.Sha256(bytes);
                    payloads.StoreBytes(bytes, "text/html");
                    var originalStored = System.IO.File.ReadAllBytes(payloads.PathFor(hash));
                    var attachment = new ChatAttachment { Id = "raw", Kind = "text", FileName = "original.html", ContentType = "text/html",
                        ContentSha256 = hash, ContentByteLength = bytes.Length, ExtractedText = "not the original bytes" };
                    var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                    var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, MimeType = "text/html",
                        SourceMessageId = message.Id, ContentSha256 = hash, ContentByteLength = bytes.Length,
                        MetadataJson = "{\"attachmentId\":\"raw\"}" };
                    var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                    var reads = 0;
                    var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                        readAttachmentBytes: item => { reads++; return bytes; });
                    var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                    var capability = gateway.Resolve(session, exact.Uri).Resource.ViewCapabilities.Single(item => item.View == "raw");
                    AssertEqual(ArtifactViewerService.MaximumRawBytes, capability.MaxPayloadBytes.Value, "raw source bound");
                    AssertTrue(capability.SupportsStream && capability.SupportsOffset, "raw uses sequential byte chunks");
                    AssertEqual(0, reads, "raw discovery does not load source");
                    using (var data = new ResourceDataPlaneService(gateway, (chat, owner) => chat == session.Id && owner == "workspace"))
                    {
                        var opened = data.Open(session, "workspace", exact, "raw");
                        AssertEqual(hash, opened.Binary.Payload.Sha256, "raw payload matches original byte evidence");
                        AssertTrue(originalStored.SequenceEqual(System.IO.File.ReadAllBytes(payloads.PathFor(hash))),
                            "raw reuses the original CAS blob/codec without rewriting it for the transport MIME");
                        AssertEqual("text/html", opened.Descriptor.MimeType, "original MIME remains descriptive metadata");
                        AssertTrue(JObject.FromObject(opened)["text"] == null, "bridge returns only binary metadata");
                        var router = new ResourceDataRouter(data);
                        var response = router.Handle("GET", opened.Url + "?offset=0&limit=" + opened.MaxBatchItems, System.Threading.CancellationToken.None);
                        AssertEqual(200, response.StatusCode, "existing route serves raw bytes");
                        AssertEqual("application/octet-stream", response.ContentType, "active source MIME is never served as a document");
                        AssertContains(response.Headers, "X-Content-Type-Options: nosniff", "raw route does not permit MIME sniffing");
                        using (var body = new System.IO.MemoryStream())
                        { using (response.Body) response.Body.CopyTo(body); AssertTrue(bytes.SequenceEqual(body.ToArray()), "exact original bytes including BOM/empty source, no text conversion"); }
                        data.Close(session.Id, "workspace", opened.LeaseId);
                        AssertEqual(409, router.Handle("GET", opened.Url, System.Threading.CancellationToken.None).StatusCode, "closed raw lease refuses");
                        var retained = data.Open(session, "workspace", exact, "raw");
                        AssertEqual(1, reads, "reopen reuses the retained CAS raw view");
                        var scan = new CasReachabilityScan(); store.ScanCasReferences(scan);
                        AssertTrue(scan.References.Any(item => item.Reference.Sha256 == hash), "raw bytes are retained by the existing authority store");
                        System.IO.File.Delete(payloads.PathFor(retained.Binary.Payload.Sha256));
                        var missing = router.Handle("GET", retained.Url, System.Threading.CancellationToken.None);
                        AssertEqual(409, missing.StatusCode,
                            "missing exact payload fails without rereading the original");
                        using (var reader = new System.IO.StreamReader(missing.Body))
                            AssertContains(reader.ReadToEnd(), "RESOURCE_SNAPSHOT_UNAVAILABLE", "missing bytes are an explicit snapshot failure");
                        AssertEqual(1, reads, "missing CAS has no original-file fallback");
                    }
                }
                AssertTrue(JObject.Parse(HtmlWorkspaceToolService.BindSchema())["properties"]["view"]["enum"].Values<string>().Contains("raw"),
                    "existing HTML binding tool admits raw without a separate reader tool");
            });
        }

        private static void ResourceRawAdmissionGuards()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var hash = ArtifactViewerService.Sha256(new byte[] { 1, 2, 3 });
                var attachment = new ChatAttachment { Id = "raw", Kind = "file", ContentType = "application/octet-stream",
                    ContentSha256 = hash, ContentByteLength = ArtifactViewerService.MaximumRawBytes + 1 };
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, MimeType = attachment.ContentType,
                    SourceMessageId = message.Id, ContentSha256 = hash, ContentByteLength = attachment.ContentByteLength,
                    MetadataJson = "{\"attachmentId\":\"raw\"}" };
                var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                var reads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => { reads++; return new byte[] { 3, 2, 1 }; });
                var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                Func<ResourceReadSelection> read = () => gateway.Read(session, new ResourceReadRequest { Reference = exact, Representation = "raw" });
                AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => read()).ErrorCode, "oversized raw refuses before allocation");
                attachment.ContentByteLength = 3; artifact.ContentByteLength = 3;
                RuntimeThrows<InvalidOperationException>(() => gateway.Read(new ChatSession(), new ResourceReadRequest { Reference = exact, Representation = "raw" }));
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session, new ResourceReadRequest { Reference = exact, Representation = "raw", ViewPath = "0" }));
                AssertEqual(0, reads, "scope and raw selector refusals do not hydrate source");
                RuntimeThrows<InvalidOperationException>(() => read());
                AssertEqual(1, reads, "source bytes must match exact attachment evidence");
                var scope = authority.Scope(session, false);
                AssertTrue(store.GetView(scope, exact, "binary:raw") == null, "failed integrity cannot publish a raw view");
                var wrong = PayloadRef.FromBlob(payloads.StoreBytes(new byte[] { 3, 2, 1 }, "application/octet-stream"));
                var metadata = PayloadRef.FromBlob(payloads.StoreText(Newtonsoft.Json.JsonConvert.SerializeObject(new ResourceBinaryView { Payload = wrong }), "application/json"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash));
                store.RegisterView(scope, new ResourceRevisionView(exact, "binary:raw", wrong.Sha256, metadata, ResourceCoverage.Whole(), new[] { wrong }));
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => read()).ErrorCode,
                    "retained raw metadata must identify original source bytes, not another valid CAS body");
                AssertEqual(1, reads, "invalid retained metadata never falls back to source capture");
            });
        }

        private static void ResourceRawStoredOriginals()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    loadArtifactBody: (chat, id) => { throw new InvalidOperationException("raw must not hydrate inline text"); });
                var session = new ChatSession();
                foreach (var kind in new[] { ChatArtifactKinds.File, ChatArtifactKinds.Markdown, ChatArtifactKinds.PlanDocument,
                    ChatArtifactKinds.TaskList, ChatArtifactKinds.Chart })
                {
                    var bytes = System.Text.Encoding.UTF8.GetBytes("\uFEFF{\"kind\":\"" + kind + "\",\"value\":\"語😀\"}\r\n");
                    var source = payloads.StoreBytes(bytes, "application/json");
                    var artifact = new ChatArtifact { Kind = kind, MimeType = source.ContentType,
                        ContentSha256 = source.Sha256, ContentByteLength = source.ByteLength, InlineText = "not the original" };
                    session.Artifacts.Add(artifact);
                    var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                    var descriptor = gateway.Resolve(session, exact.Uri).Resource;
                    AssertTrue(descriptor.Representations.Contains("raw"), "stored original offers raw without an attachment reader");
                    AssertEqual(1, descriptor.ViewCapabilities.Count, "stored originals do not advertise image/PDF rendering");
                    AssertTrue(gateway.List(session, "chat", kind, null, 20).Items.Single().Representations.Contains("raw"),
                        "metadata list and resolve agree");
                    var before = System.IO.File.ReadAllBytes(payloads.PathFor(source.Sha256));
                    using (var data = new ResourceDataPlaneService(gateway))
                    {
                        var opened = data.Open(session, "workspace", exact, "raw");
                        AssertEqual(source.Sha256, opened.Binary.Payload.Sha256, "stored raw retains original byte identity");
                        AssertEqual("application/json", opened.Descriptor.MimeType, "source MIME remains metadata");
                        var response = new ResourceDataRouter(data).Handle("GET", opened.Url + "?offset=0&limit=" + opened.MaxBatchItems,
                            System.Threading.CancellationToken.None);
                        AssertEqual(200, response.StatusCode, "stored raw uses the shared byte route");
                        AssertEqual("application/octet-stream", response.ContentType, "stored raw delivery stays inert");
                        using (var copied = new System.IO.MemoryStream())
                        { response.Body.CopyTo(copied); AssertTrue(bytes.SequenceEqual(copied.ToArray()), "no JSON/UTF-8 normalization"); }
                    }
                    AssertTrue(before.SequenceEqual(System.IO.File.ReadAllBytes(payloads.PathFor(source.Sha256))), "raw does not rewrite source CAS");
                    var scan = new CasReachabilityScan(); store.ScanCasReferences(scan);
                    AssertTrue(scan.References.Any(item => item.Reference.Sha256 == source.Sha256), "raw source is an authority retention root");
                }
                var old = session.Artifacts[0];
                var oldRef = ChatResourceUri.CreateArtifactRevision(session, old);
                var nextSource = payloads.StoreText("new file revision", "text/plain");
                session.Artifacts.Add(new ChatArtifact { Kind = old.Kind, ParentArtifactId = old.Id, Revision = 2,
                    ContentSha256 = nextSource.Sha256, ContentByteLength = nextSource.ByteLength, MimeType = nextSource.ContentType });
                var retained = gateway.Read(session, new ResourceReadRequest { Reference = oldRef, Representation = "raw" });
                AssertEqual(old.ContentSha256, retained.Result.Binary.Payload.Sha256, "new artifact cannot replace exact historical raw");
                System.IO.File.Delete(payloads.PathFor(old.ContentSha256));
                using (var data = new ResourceDataPlaneService(gateway))
                {
                    var opened = data.Open(session, "workspace", oldRef, "raw");
                    var missing = new ResourceDataRouter(data).Handle("GET", opened.Url, System.Threading.CancellationToken.None);
                    AssertEqual(409, missing.StatusCode, "missing retained bytes refuse instead of using inline text");
                }
            });
        }

        private static void ResourceRawStoredAdmission()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var source = payloads.StoreBytes(new byte[0], "text/plain");
                var session = new ChatSession();
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.File, MimeType = source.ContentType,
                    ContentSha256 = source.Sha256, ContentByteLength = source.ByteLength, InlineText = "must not be used" };
                session.Artifacts.Add(artifact);
                var gateway = new ResourceGatewayService(null, null, null, authority: authority);
                var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                Func<ResourceReadSelection> read = () => gateway.Read(session, new ResourceReadRequest { Reference = exact, Representation = "raw" });
                AssertEqual(0L, read().Result.Binary.Payload.ByteLength, "empty stored original is valid");
                foreach (var metadata in new[] { "{\"attachmentId\":\"missing\"}", "{\"AttachmentId\":null}", "not JSON" })
                {
                    artifact.MetadataJson = metadata;
                    AssertTrue(!gateway.Resolve(session, exact.Uri).Resource.Representations.Contains("raw"), "uncertain provenance advertises no stored raw");
                    AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => read()).ErrorCode,
                        "broken attachment or invalid metadata cannot fall back to stored/retained body");
                }
                artifact.MetadataJson = null;
                artifact.ContentByteLength = ArtifactViewerService.MaximumRawBytes + 1;
                AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => read()).ErrorCode, "oversized original refuses before CAS read");
                artifact.ContentByteLength = 0;
                artifact.Kind = ChatArtifactKinds.Compaction;
                AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => read()).ErrorCode, "internal checkpoint is not a raw file");
                artifact.Kind = ChatArtifactKinds.File;
                RuntimeThrows<InvalidOperationException>(() => gateway.Read(new ChatSession(), new ResourceReadRequest { Reference = exact, Representation = "raw" }));
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session, new ResourceReadRequest { Reference = exact, Representation = "raw", ViewPath = "0" }));
                var absent = new ChatArtifact { Kind = ChatArtifactKinds.Markdown, MimeType = "text/markdown",
                    ContentSha256 = ArtifactViewerService.Sha256(new byte[] { 42 }), ContentByteLength = 1, InlineText = "*" };
                session.Artifacts.Add(absent);
                var absentRef = ChatResourceUri.CreateArtifactRevision(session, absent);
                AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = absentRef, Representation = "raw" })).ErrorCode, "initial missing CAS has no inline hydration fallback");
                AssertTrue(store.GetView(authority.Scope(session, false), absentRef, "binary:raw") == null, "missing CAS cannot publish a view");
            });
        }

        private static void ResourceRawWorkspaceFiles()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var store = new ResourceAuthorityStore(paths);
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths),
                    paths: paths, resourceAuthorityStore: store);
                var session = NewSession(adapter);
                var text = "\ufeff<main>\r\n" + new string('я', 140000) + "😀</main>";
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", text, true));
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "empty.css", "css", "", false));
                executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteDataToolId, null,
                    () => HtmlWorkspaceToolService.UpsertDataSource(session, "data", "{\"count\":1}"));
                var gateway = executor.ResourceGateway;
                var files = gateway.List(session, "chat", ChatHtmlResourceCatalog.FileKind, null, 20).Items;
                var file = files.Single(item => item.Title == "index.html");
                AssertTrue(file.Representations.Contains("raw"), "file discovery offers raw");
                AssertEqual(ArtifactViewerService.MaximumRawBytes, file.ViewCapabilities.Single(item => item.View == "raw").MaxPayloadBytes.Value,
                    "file raw shares the object bound");
                var resolved = gateway.ResolveMember(session, file.Parent.Uri, "index.html", "file").Resource;
                AssertEqual(file.Reference.Uri, resolved.Reference.Uri, "raw retains canonical member identity, not the parent artifact");
                var source = gateway.Read(session, new ResourceReadRequest { Reference = file.Reference, Representation = "source", MaxChars = 256 }).Result;
                using (var data = new ResourceDataPlaneService(gateway))
                {
                    var opened = data.Open(session, "workspace", file.Reference, "raw");
                    AssertEqual(source.CompleteViewPayload.Sha256, opened.Binary.Payload.Sha256, "raw and source share the same exact CAS bytes");
                    AssertEqual(file.Reference.Uri, opened.Descriptor.Reference.Uri, "binary lease stays pinned to the file");
                    AssertTrue(JObject.FromObject(opened)["text"] == null, "control plane carries no source body");
                    executor.MutateLocalResources(session, "html.source.write", null,
                        () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>changed</p>", true));
                    var router = new ResourceDataRouter(data);
                    using (var output = new System.IO.MemoryStream())
                    {
                        while (output.Length < opened.Binary.Payload.ByteLength)
                        {
                            var chunk = router.Handle("GET", opened.Url + "?offset=" + output.Length + "&limit=" + opened.MaxBatchItems,
                                System.Threading.CancellationToken.None);
                            AssertEqual(200, chunk.StatusCode, "file raw streams through the shared byte route after workspace drift");
                            AssertEqual("application/octet-stream", chunk.ContentType, "HTML source bytes stay inert");
                            chunk.Body.CopyTo(output);
                        }
                        AssertEqual(text, new System.Text.UTF8Encoding(false, true).GetString(output.ToArray()), "exact BOM/CRLF/Unicode across chunks");
                    }
                    var empty = data.Open(session, "workspace", files.Single(item => item.Title == "empty.css").Reference, "raw");
                    AssertEqual(0L, empty.Binary.Payload.ByteLength, "empty workspace source is valid raw");
                    var emptyResponse = router.Handle("GET", empty.Url, System.Threading.CancellationToken.None);
                    AssertEqual(200, emptyResponse.StatusCode, "empty source verifies through the same route");
                    var retained = data.Open(session, "workspace", file.Reference, "raw");
                    var scan = new CasReachabilityScan(); store.ScanCasReferences(scan);
                    AssertTrue(scan.References.Any(item => item.Reference.Sha256 == file.ContentSha256), "member raw bytes remain authority roots");
                    System.IO.File.Delete(executor.Payloads.PathFor(retained.Binary.Payload.Sha256));
                    var missing = router.Handle("GET", retained.Url, System.Threading.CancellationToken.None);
                    AssertEqual(409, missing.StatusCode, "missing member CAS cannot be rebuilt from retained parent source");
                }
                var binding = gateway.List(session, "chat", ChatHtmlResourceCatalog.DataKind, null, 20).Items.Single();
                AssertTrue(!binding.Representations.Contains("raw"), "binding metadata is not bound data");
                AssertEqual("RESOURCE_VIEW_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = binding.Reference, Representation = "raw" })).ErrorCode, "binding cannot masquerade as raw data");
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = file.Reference, Representation = "raw", ViewPath = "0" }));
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = file.Reference, Representation = "raw", RowOffset = 1 }));
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = new ResourceRef(file.Reference.Uri, "999"), Representation = "raw" }));
                RuntimeThrows<InvalidOperationException>(() => gateway.Read(new ChatSession(),
                    new ResourceReadRequest { Reference = file.Reference, Representation = "raw" }));
            });
        }

        private static void ResourceBinaryChunkBudget()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, new ResourceMutationJournal(paths), payloads);
                var bytes = new byte[21 * 1024 * 1024]; bytes[bytes.Length - 1] = 123;
                Action capturePause = null;
                var hash = ArtifactViewerService.Sha256(bytes);
                var attachment = new ChatAttachment { Id = "chunks", Kind = "file", ContentType = "application/octet-stream",
                    ContentSha256 = hash, ContentByteLength = bytes.Length };
                var message = new ChatMessage { Role = "user", Attachments = new List<ChatAttachment> { attachment } };
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.Attachment, MimeType = attachment.ContentType,
                    SourceMessageId = message.Id, ContentSha256 = hash, ContentByteLength = bytes.Length,
                    MetadataJson = "{\"attachmentId\":\"chunks\"}" };
                var session = new ChatSession(); session.Messages.Add(message); session.Artifacts.Add(artifact);
                var reads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    readAttachmentBytes: item => { reads++; capturePause?.Invoke(); return bytes; });
                using (var data = new ResourceDataPlaneService(gateway))
                {
                    var exact = ChatResourceUri.CreateArtifactRevision(session, artifact);
                    var first = data.Open(session, "viewer", exact, "raw");
                    var second = data.Open(session, "viewer", exact, "raw");
                    var validated = false;
                    var additional = data.Open(session, "viewer", exact, "raw", validate: result => validated = true);
                    AssertTrue(validated && reads == 1, "raw leases reserve bounded chunks and share the exact captured source");
                    data.Close(session.Id, "viewer", additional.LeaseId);
                    AssertEqual(ResourceDataPlaneService.MaximumBinaryChunkBytes, first.MaxBatchBytes, "wire batch is not whole payload size");
                    var part = data.Read(first.LeaseId, 0, first.MaxBatchItems, System.Threading.CancellationToken.None);
                    AssertEqual(first.MaxBatchItems, part.Length, "first response is bounded");
                    System.IO.File.Delete(payloads.PathFor(hash));
                    var offset = part.Length;
                    while (offset < bytes.Length)
                    {
                        part = data.Read(first.LeaseId, offset, first.MaxBatchItems, System.Threading.CancellationToken.None);
                        AssertTrue(part.Length <= first.MaxBatchBytes, "every response is bounded");
                        offset += part.Length;
                    }
                    AssertEqual((byte)123, part[part.Length - 1], "verified capture continues without rereading CAS between chunks");
                    // Completion releases the buffer budget while the metadata lease may remain cached.
                    var third = data.Open(session, "viewer", exact, "raw");
                    RuntimeThrows<ResourceRequestException>(() => data.Read(first.LeaseId, offset, 1, System.Threading.CancellationToken.None));
                    RuntimeThrows<ResourceRequestException>(() => data.Read(second.LeaseId, 1, 1, System.Threading.CancellationToken.None));
                    AssertEqual("RESOURCE_SNAPSHOT_UNAVAILABLE", RuntimeThrows<ResourceRequestException>(() =>
                        data.Read(third.LeaseId, 0, 1, System.Threading.CancellationToken.None)).ErrorCode, "new read still verifies CAS");
                    RuntimeThrows<ResourceRequestException>(() => data.Read(third.LeaseId, 0, 1, System.Threading.CancellationToken.None));
                    var fourth = data.Open(session, "viewer", exact, "raw");
                    data.Close(session.Id, "viewer", fourth.LeaseId);
                    AssertEqual(1, reads, "no chunk or error path recaptures the original");
                    using (var entered = new System.Threading.ManualResetEventSlim())
                    using (var finish = new System.Threading.ManualResetEventSlim())
                    {
                        capturePause = () => { entered.Set(); AssertTrue(finish.Wait(TimeSpan.FromSeconds(10)), "capture released"); };
                        artifact.Revision++;
                        var next = ChatResourceUri.CreateArtifactRevision(session, artifact);
                        var pending = System.Threading.Tasks.Task.Run(() => RuntimeThrows<ResourceRequestException>(() => data.Open(session, "viewer", next, "raw")));
                        try
                        {
                            AssertTrue(entered.Wait(TimeSpan.FromSeconds(10)), "capture entered");
                            data.CloseWorkspace(session.Id, "viewer");
                            var produced = false;
                            var independent = data.OpenDownload(ConversationMetadata.From(session), "export", 40L * 1024 * 1024,
                                token => { produced = true; return new ResourceDownloadContent { Bytes = new byte[1], ContentType = "application/octet-stream" }; });
                            AssertTrue(produced, "a busy capture reserves its chunk without blocking an independent bounded transfer");
                            data.Close(session.Id, "export", independent.LeaseId);
                        }
                        finally { finish.Set(); }
                        pending.GetAwaiter().GetResult();
                        var download = data.OpenDownload(ConversationMetadata.From(session), "export", 40L * 1024 * 1024,
                            token => new ResourceDownloadContent { Bytes = new byte[1], ContentType = "application/octet-stream" });
                        data.Close(session.Id, "export", download.LeaseId);
                    }
                }
            });
        }

        private static void ResourceRuntimePayloadStorage()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var text = "{\"source\":\"" + new string('x', 17 * 1024 * 1024) + "\"}";
                var root = new JObject { ["LastRun"] = new JObject { ["KernelState"] = new JObject {
                    ["Summary"] = new JObject { ["PendingConfirmation"] = new JObject {
                        ["Call"] = new JObject { ["ArgumentsJson"] = text }, ["PreparedStateJson"] = text } } } } };
                RuntimePayloadService.ExternalizeProjection(root, payloads);
                AssertTrue(root.ToString().Length < 2048, "run.updated contains references, not repeated large arguments/preparation");
                AssertTrue(root.SelectToken("LastRun.KernelState.Summary.PendingConfirmation.Call.ArgumentsJson") == null, "no competing inline body");
                var hydrated = RuntimePayloadService.HydrateActiveExecution(root, payloads);
                AssertEqual(text, (string)hydrated.SelectToken("LastRun.KernelState.Summary.PendingConfirmation.Call.ArgumentsJson"), "selected pending arguments hydrate exactly");
                AssertEqual(text, (string)hydrated.SelectToken("LastRun.KernelState.Summary.PendingConfirmation.PreparedStateJson"), "selected pending preparation hydrates exactly");
                AssertTrue(root.ToString().Length < 2048, "hydration does not mutate the durable projection");
                var activity = new ChatActivity { ArgumentsJson = text, DataJson = text };
                RuntimePayloadService.ExternalizeActivity(activity, payloads);
                AssertTrue(activity.ArgumentsJson == null && activity.DataJson == null && activity.ResultPayload != null, "presentation history is reference first too");
                AssertEqual(text, RuntimePayloadService.ReadArguments(activity, payloads), "pending UI command uses the same exact payload");

                var chats = new ChatStore(paths);
                var session = chats.Create("Excel", "large-tool-document", "Book1", "Large tool call");
                var call = new RNAssistant.Core.Agent.ToolCall(
                    "large_tool_call", "tools.upsert", text);
                var policy = new ToolPolicySnapshot(call.Name, "catalog-r1",
                    true, true);
                var limits = new RNAssistant.Core.Agent.AgentRunLimits(8, 16);
                var running = new RNAssistant.Core.Agent.RunSummary(
                    "large-tool-run", "large-tool-turn",
                    RNAssistant.Core.Agent.RunLifecycle.Running,
                    new RNAssistant.Core.Agent.ToolCounts(), 1, 0,
                    string.Empty, null, null);
                var execution = new ToolExecutionContext(call, policy,
                    running.RunId, running.TurnId, "large-tool-step",
                    DateTime.UtcNow, false, 16);
                session.LastRun = new ChatRunRecord
                {
                    RunId = running.RunId,
                    TurnId = running.TurnId,
                    Status = "running",
                    KernelState = new RNAssistant.Core.Persistence.AgentRunState(
                        running, limits, execution)
                };
                chats.Save(session);
                AssertTrue(chats.ListHeaders().Any(header =>
                        header.Id == session.Id && header.RunStatus == "running"),
                    "header replay ignores externalized execution arguments");
                var active = new ChatStore(paths).Load(
                    session.Host, session.DocumentKey, session.Id);
                AssertEqual(text,
                    active.LastRun.KernelState.InFlightTool.Call.ArgumentsJson,
                    "large active tool arguments survive durable hydration");

                var failed = new RNAssistant.Core.Agent.RunSummary(
                    running.RunId, running.TurnId,
                    RNAssistant.Core.Agent.RunLifecycle.Failed,
                    new RNAssistant.Core.Agent.ToolCounts(0, 1), 1, 1,
                    "Validation failed.", "tool_error", null);
                active.LastRun.Status = "failed";
                active.LastRun.KernelState =
                    new RNAssistant.Core.Persistence.AgentRunState(failed, limits);
                new ChatStore(paths).Save(active);
                var terminal = new ChatStore(paths).Load(
                    active.Host, active.DocumentKey, active.Id);
                AssertTrue(terminal.LastRun.KernelState.InFlightTool == null,
                    "terminal save removes the large in-flight call cleanly");
            });
        }

        private static void ResourceUnpublishedRevisionRetention()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var scope = new ResourceAuthorityScopeId("conversation", "unpublished");
                var reference = new ResourceRef("rna://state/conversation/unpublished/derived-test", "r1");
                var definition = PayloadRef.FromBlob(payloads.StoreText("definition", "text/plain"));
                var part = PayloadRef.FromBlob(payloads.StoreText("part", "text/plain"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(reference, definition.Sha256, definition));
                store.RegisterView(scope, new ResourceRevisionView(reference, "index", definition.Sha256, definition, ResourceCoverage.Whole(), new[] { part }));
                var scan = new CasReachabilityScan();
                store.ScanCasReferences(scan);
                AssertEqual(0, scan.Issues.Count, "unpublished but durable revision is not a corrupt authority journal");
                AssertTrue(scan.References.Any(item => item.Reference.Sha256 == definition.Sha256) &&
                    scan.References.Any(item => item.Reference.Sha256 == part.Sha256), "both definition and indexed parts remain GC roots before first head publication");
            });
        }

        private static void ResourceCatalogInitializationWaitsForPublisher()
        {
            WithTempExecutor((executor, adapter) =>
            {
                var journal = new ResourceJournal(FixturePaths.Value);
                var entered = new System.Threading.ManualResetEventSlim();
                System.Threading.Tasks.Task capture = null;
                using (journal.AcquireScope(CatalogPublicationService.ScopeId))
                {
                    capture = System.Threading.Tasks.Task.Run(() =>
                    {
                        entered.Set();
                        executor.CaptureCatalogs();
                    });
                    AssertTrue(entered.Wait(5000), "capture started beside a publication owner");
                    AssertTrue(!capture.Wait(100), "initial capture waits for the existing publisher");
                }
                AssertTrue(capture.Wait(5000), "initial capture completes when the publisher releases");
                entered.Dispose();
                var generation = executor.ResourceAuthority.Store.Capture(CatalogPublicationService.ScopeId).Generation;
                executor.CaptureCatalogs();
                AssertEqual(generation, executor.ResourceAuthority.Store.Capture(CatalogPublicationService.ScopeId).Generation,
                    "later captures reuse the published heads without duplicate publication");
            });
        }

        private static void ResourceSkillCatalogPublication()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                var old = executor.CaptureSkills();
                var oldHead = executor.ResourceAuthority.Store.GetHead(CatalogPublicationService.ScopeId, new ResourceIdentity("rna://catalog/skills")).Revision;
                var tools = executor.GetControllerTools().ToList();
                var created = executor.ExecuteManual(Command("skills.upsert", "id", "skills.resource.test",
                    "host", "Common", "name", "Resource test", "description", "Verify catalog publication.", "version", "1.0.0",
                    "bodyMarkdown", "# Resource test\n\nInspect exact resources.", "enabled", true), tools, new AppSettings(), false, true, session);
                AssertEqual("ok", created.Status, "skill write verifies: " + created.Message + " " + created.DataJson);
                var current = executor.CaptureSkills();
                AssertTrue(current.Generation != old.Generation && current.Skills.Any(skill => skill.Id == "skills.resource.test"),
                    "complete skill snapshot becomes active only after publication");
                AssertTrue(!old.Skills.Any(skill => skill.Id == "skills.resource.test"), "old captured generation remains unchanged");
                var history = executor.ResourceGateway.Read(session, new ResourceReadRequest { Reference = oldHead, Representation = "text", MaxChars = 32000 }).Result;
                AssertTrue(!history.Text.Contains("skills.resource.test"), "historical catalog body stays exact and does not activate new content");
                var evidence = executor.ResourceGateway.Evidence(session, history).Single();
                AssertEqual(EvidenceState.Superseded, new EvidenceStateReducer().Reduce(evidence,
                    executor.ResourceAuthority.CaptureMany(new[] { CatalogPublicationService.ScopeId })).State, "historical skill body is not current authority");
                current.Skills.Single(skill => skill.Id == "skills.resource.test").BodyMarkdown = "tampered";
                AssertTrue(executor.CaptureSkills().Skills.Single(skill => skill.Id == "skills.resource.test").BodyMarkdown != "tampered",
                    "catalog consumers cannot mutate the published body");
            });
        }

        private static void ResourceCatalogContinuationsPinPublication()
        {
            WithTempPaths(paths =>
            {
                var store = new SkillStore(paths);
                var body = "# Equal publication body\n" + new string('x', 600);
                var details = "# Equal reference body\n" + new string('y', 600);
                var skill = store.SaveOne(new SkillDefinition { Id = "common.catalog_cursor", Host = "Common", Name = "Original name",
                    Description = "Catalog revision cursor test.", BodyMarkdown = body, Enabled = true });
                string error; SkillReferenceMetadata referenceMetadata;
                AssertTrue(store.TrySaveReference(skill, "references/details.md", details, out referenceMetadata, out error), "reference setup: " + error);
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), store, new ToolStore(paths));
                var session = NewSession(adapter);
                var gateway = executor.ResourceGateway;
                var authority = executor.ResourceAuthority;
                var scope = CatalogPublicationService.ScopeId;
                var revisions = (IResourceRevisionStore)authority.Store;
                var active = executor.CaptureSkills();
                var publishedSkill = active.Skills.Single(item => item.Id == skill.Id);
                var r1 = publishedSkill.Publication;
                var references = new[] { r1, SkillPublicationService.SkillResource(publishedSkill),
                    SkillPublicationService.SkillResource(publishedSkill, "references/details.md") };
                Func<ResourceRef, string, int, ResourceReadResult> read = (reference, cursor, max) => gateway.Read(session,
                    new ResourceReadRequest { Reference = reference, Representation = "text", Cursor = cursor, MaxChars = max }).Result;
                var first = references.Select(reference => read(reference, null, 8)).ToArray();
                var expected = first.Select(page => page.Text + read(page.Resource.Reference, page.NextCursor, 32000).Text).ToArray();
                AssertTrue(!expected[0].Contains("Equal publication body") && !expected[0].Contains("StoragePath"), "public root projection does not expose skill bodies or authoring paths");
                AssertEqual(body, expected[1], "skill body is an independent exact resource");
                AssertEqual(details, expected[2], "reference is an independent exact resource");
                foreach (var page in first)
                    AssertEqual(r1.Revision, ResourceReadCursor.ParseRevisionBound(page.NextCursor,
                        ResourceReadCursor.ReadBinding(page.Resource.Reference.Uri, "text")).Revision, "all catalog views use publication revision cursors");
                using (var plane = new ResourceDataPlaneService(gateway))
                {
                    var leases = references.Skip(1).Select(reference => plane.Open(session, "catalog-preview", new ResourceRef(reference.Uri), "text")).ToArray();
                    AssertTrue(references.Skip(1).All(reference => authority.Store.GetHead(scope, reference.Identity) == null),
                        "head reads of catalog members use publication dependencies, never synthetic member heads");
                    var changed = executor.ExecuteManual(Command("skills.upsert", "id", skill.Id, "host", "Common", "name", "Changed name",
                        "description", skill.Description, "version", "1.0.0", "bodyMarkdown", body, "enabled", true),
                        executor.GetControllerTools().ToList(), new AppSettings(), false, true, session);
                    AssertTrue(changed.Success, "metadata-only skill publication: " + changed.Message);
                    var r2 = executor.CaptureSkills().Skills.Single(item => item.Id == skill.Id).Publication;
                    AssertTrue(r1.Revision != r2.Revision, "changing metadata publishes a new catalog revision even when member bytes are equal");
                    for (var index = 1; index < first.Length; index++)
                    {
                        var nextReference = new ResourceRef(references[index].Uri, r2.Revision);
                        AssertEqual(expected[index], read(nextReference, null, 32000).Text, "unchanged member bytes are reused in the next publication");
                        AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(nextReference, first[index].NextCursor, 8)).ErrorCode,
                            "a member cannot consume another publication's cursor even for equal bytes");
                    }
                    var r3 = new ResourceRef(r1.Uri, "r_catalog_restore");
                    var original = revisions.GetRevision(scope, r1);
                    revisions.RegisterRevision(scope, new ResourceRevisionMetadata(r3, original.ContentSha256, original.Payload, r2, r1));
                    var before = authority.Store.Capture(scope);
                    authority.Store.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                        new[] { new ResourceHeadChange(r1.Identity, before.GetHead(r1.Identity), ResourceHeadState.Known(r3, before.Generation + 1)) }, AuthorityCommitReason.Restore));
                    for (var index = 0; index < first.Length; index++)
                    {
                        var restored = new ResourceRef(references[index].Uri, r3.Revision);
                        AssertEqual(expected[index], read(restored, null, 32000).Text, "restored publication preserves all exact public bytes");
                        AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(restored, first[index].NextCursor, 8)).ErrorCode,
                            "restored equal root/member bytes still have distinct logical cursors");
                        AssertEqual(expected[index].Substring(8), read(references[index], first[index].NextCursor, 32000).Text, "historical continuation remains at its publication");
                    }
                    var frozen = authority.CaptureMany(new[] { scope });
                    foreach (var page in first.Skip(1))
                        AssertEqual("RESOURCE_DEPENDENCY_STALE", RuntimeThrows<ResourceRequestException>(() => gateway.RequireCurrent(session,
                            page.Resource, "text", frozen)).ErrorCode, "member currentness is rejected by the shared publication dependency reducer");
                    for (var index = 0; index < leases.Length; index++)
                    {
                        var page = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(leases[index].LeaseId, 0, 8, System.Threading.CancellationToken.None)));
                        var tail = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(leases[index].LeaseId, 8, 32000, System.Threading.CancellationToken.None)));
                        AssertEqual(expected[index + 1], (string)page["text"] + (string)tail["text"], "open member leases survive publication changes as exact snapshots");
                        plane.Close(session.Id, "catalog-preview", leases[index].LeaseId);
                    }
                    var hashCursor = ResourceReadCursor.CreateRevisionBound(8, first[0].ContentSha256, ResourceReadCursor.ReadBinding(r1.Uri, "text"));
                    AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r3, hashCursor, 8)).ErrorCode, "old hash-bound catalog tokens are rejected");
                    AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(r1.Uri), first[0].NextCursor, 8)).ErrorCode, "continuation cannot float through Current");
                    RuntimeThrows<ResourceRequestException>(() => read(references[1], first[2].NextCursor, 8));
                    var generation = authority.Store.Capture(scope).Generation;
                    read(references[1], null, 32000);
                    AssertEqual(r3.Revision, executor.CaptureSkills().Skills.Single(item => item.Id == skill.Id).Publication.Revision, "reading historical skill resources cannot reactivate an old generation");
                    AssertEqual(generation, authority.Store.Capture(scope).Generation, "historical reads do not publish authority changes");
                    authority.ReportExternalDrift(scope, r1.Identity);
                    AssertEqual("RESOURCE_HEAD_UNKNOWN", RuntimeThrows<ResourceRequestException>(() => plane.Open(session, "catalog-preview",
                        new ResourceRef(references[1].Uri), "text")).ErrorCode, "member head reads do not heal an unknown publication");
                    AssertEqual(body, read(references[1], null, 32000).Text, "committed historical member remains readable under unknown current authority");
                    AssertEqual(HeadKnowledge.Unknown, authority.Store.GetHead(scope, r1.Identity).Knowledge, "historical catalog reads leave unknown authority unchanged");
                }
            });
        }

        private static void ResourceCatalogSnapshotsFailClosed()
        {
            WithTempPaths(paths =>
            {
                var store = new SkillStore(paths);
                var skill = store.SaveOne(new SkillDefinition { Id = "common.missing_catalog", Host = "Common", Name = "Missing catalog",
                    Description = "Missing catalog payload test.", BodyMarkdown = "# Canonical body", Enabled = true });
                string error; SkillReferenceMetadata reference;
                AssertTrue(store.TrySaveReference(skill, "references/details.md", "# Unique reference payload", out reference, out error), "reference setup: " + error);
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), store, new ToolStore(paths));
                var session = NewSession(adapter);
                var active = executor.CaptureCatalogs();
                var scope = CatalogPublicationService.ScopeId;
                var revisions = (IResourceRevisionStore)executor.ResourceAuthority.Store;
                var root = active.Authority.GetHead(new ResourceIdentity("rna://catalog/prompts")).Revision;
                var metadata = revisions.GetRevision(scope, root);
                var prepared = new ResourceRef(root.Uri, "r_unpublished_catalog");
                revisions.RegisterRevision(scope, new ResourceRevisionMetadata(prepared, metadata.ContentSha256, metadata.Payload, root));
                Func<ResourceRef, ResourceReadSelection> read = exact => executor.ResourceGateway.Read(session,
                    new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 128 });
                var generation = executor.ResourceAuthority.Store.Capture(scope).Generation;
                AssertEqual("RESOURCE_SNAPSHOT_UNPUBLISHED", RuntimeThrows<ResourceRequestException>(() => read(prepared)).ErrorCode,
                    "prepared catalog metadata cannot be exposed as a committed publication");
                AssertTrue(revisions.GetView(scope, prepared, "text") == null, "failed publication check cannot retain a public text view");
                System.IO.File.Delete(executor.Payloads.PathFor(metadata.Payload.Sha256));
                AssertEqual("RESOURCE_SNAPSHOT_MISSING", RuntimeThrows<ResourceRequestException>(() => read(root)).ErrorCode,
                    "missing prompt CAS cannot become an empty successful catalog body");
                AssertTrue(revisions.GetView(scope, root, "text") == null, "missing root payload is not replaced by an invented empty view");
                var publishedSkill = active.Skills.Skills.Single(item => item.Id == skill.Id);
                System.IO.File.WriteAllText(executor.Payloads.PathFor(publishedSkill.References.Single().Payload.Sha256), "CORRUPT CAS");
                AssertEqual("RESOURCE_SNAPSHOT_INTEGRITY", RuntimeThrows<ResourceRequestException>(() => read(
                    SkillPublicationService.SkillResource(publishedSkill, "references/details.md"))).ErrorCode, "corrupt reference CAS has a typed unavailable result");
                AssertEqual(generation, executor.ResourceAuthority.Store.Capture(scope).Generation, "missing/corrupt catalog reads cannot advance authority");
                AssertEqual(root.Revision, executor.ResourceAuthority.Store.GetHead(scope, root.Identity).Revision.Revision, "failures never replace a catalog head");
            });
        }

        private static void ResourcePromptPublicationIsFrozen()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var settings = new AppSettings { SystemPrompt = "PUBLISHED_ONE", ContextWindowOverrideTokens = 64000, MaxTokens = 1024 };
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths),
                    new SkillStore(paths), new ToolStore(paths), () => settings, value => settings = value, paths);
                var first = executor.CaptureCatalogs();
                var session = NewSession(adapter);
                var chats = new ChatStore(paths); chats.Save(session);
                var firstTools = ConversationRunService.PrepareToolsForRun(executor.GetHostTools()
                    .Concat(executor.GetControllerTools()).Concat(executor.CapturePublishedGlobalTools(first)));
                var firstSkills = executor.CaptureSkills(first);
                var firstSettings = PromptSettingsService.ApplyPublishedTemplates(settings, first.PromptsJson);
                using (var model = ConversationModelSession.CreateAsync(adapter, null, null, EventStore(chats),
                    ChatModes.Agent, "Check the frozen publication.", session, NewContext(adapter), firstSettings,
                    firstTools, firstSkills.Skills, null, false, null, System.Threading.CancellationToken.None,
                    executor.ResourceAuthority, executor.Payloads, () => firstSkills, first.Authority.Generation).GetAwaiter().GetResult())
                {
                    var callContext = new RNAssistant.Core.ModelProtocol.ModelProtocolCallContext(new string[0]);
                    var before = model.CreateRequest("before-publication", callContext);
                    var repairNotice = new ChatMessage { Role = "user", Content = "Repair the response." };
                    var originalRepair = JToken.FromObject(before.CompileRepair(repairNotice));
                    var secondSettings = settings.Clone();
                    secondSettings.SystemPrompt = "PUBLISHED_TWO";
                    var library = executor.GetPromptLibrary();
                    executor.SaveSettingsControls(settings, new RNAssistant.Office.Contracts.SaveSettingsPayload {
                        Settings = RNAssistant.Office.Contracts.SettingsControlsDto.From(secondSettings), ExpectedPromptPublication = library.Publication },
                        new RNAssistant.Office.Contracts.PromptMutationBatch { Type = RNAssistant.Office.Contracts.PromptMutationBatch.ContractType, ContractVersion = 1,
                            Changes = new[] { new RNAssistant.Office.Contracts.PromptFieldChange {
                                Resource = library.Items.Single(item => item.Key == "systemPrompt").Resource, Value = secondSettings.SystemPrompt } } },
                        value => settings = value);
                    var second = executor.CaptureCatalogs();
                    AssertEqual(first.Authority.Generation + 1, second.Authority.Generation,
                        "manual settings publication advances one shared catalog commit");
                    var runtimeSettings = new AppSettings { Model = "REQUEST_LOCAL_MODEL", SystemPrompt = "UNPUBLISHED" };
                    AssertEqual("PUBLISHED_ONE", PromptSettingsService.ApplyPublishedTemplates(runtimeSettings, first.PromptsJson).SystemPrompt,
                        "the old captured prompt generation cannot change");
                    var active = PromptSettingsService.ApplyPublishedTemplates(runtimeSettings, second.PromptsJson);
                    AssertEqual("PUBLISHED_TWO", active.SystemPrompt, "the next request uses committed templates");
                    AssertEqual(runtimeSettings.Model, active.Model, "prompt activation cannot replace model routing/settings");
                    AssertEqual("UNPUBLISHED", runtimeSettings.SystemPrompt, "activation does not mutate the caller's settings");
                    AssertEqual(first.Skills.Generation, second.Skills.Generation, "a prompt publication does not invent new skill content");
                    AssertEqual(first.Authority.Generation, before.ContextSnapshot.Authority.Resources.Get(CatalogPublicationService.ScopeId).Generation,
                        "a publication after freeze cannot change the existing request's authority");
                    AssertEqual("PUBLISHED_ONE", before.Settings.SystemPrompt, "an existing request keeps its original published prompt");
                    var receipt = session.LastContextReceipt.SnapshotId;
                    var conflict = RuntimeThrows<ResourceRequestException>(() => model.CreateRequest("intervening-publication", callContext));
                    AssertEqual("RESOURCE_CATALOG_CHANGED", conflict.ErrorCode,
                        "publication between active catalog capture and final freeze refuses a mixed request");
                    AssertEqual(receipt, session.LastContextReceipt.SnapshotId, "a rejected freeze cannot publish a mixed context receipt");
                    var freshTools = ConversationRunService.PrepareToolsForRun(executor.GetHostTools()
                        .Concat(executor.GetControllerTools()).Concat(executor.CapturePublishedGlobalTools(second)));
                    model.RebindAuthority(freshTools, executor.CaptureSkills(second),
                        PromptSettingsService.ApplyPublishedTemplates(settings, second.PromptsJson), NewContext(adapter), second.Authority.Generation);
                    var next = model.CreateRequest("fresh-publication", callContext);
                    AssertEqual(second.Authority.Generation, next.ContextSnapshot.Authority.Resources.Get(CatalogPublicationService.ScopeId).Generation,
                        "explicit fresh binding matches the final frozen catalog authority");
                    AssertEqual("PUBLISHED_TWO", next.Settings.SystemPrompt, "the next coherent request uses the new prompt");
                    AssertTrue(JToken.DeepEquals(originalRepair, JToken.FromObject(before.CompileRepair(repairNotice))),
                        "repair of a frozen request does not switch to a rebound catalog");
                }
            });
        }

        private static void ResourceSchemaMappingDerivedPublication()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.BindResourceAuthority(session);
                var runtime = executor.CreateNativeRuntime(session,
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), new AppSettings(), "agent", false, manualRun: true);
                var gateway = executor.ResourceGateway;
                var scope = executor.ResourceAuthority.Scope(session, false);
                Func<SchemaRegistrySnapshot> schemas = () => ResourceStateProvider.CaptureSchemas(executor.ResourceAuthority.CaptureMany(new[] { scope }));
                Func<string, JObject, ResourceRef> publish = (tool, args) => {
                    var record = ExecuteHtmlNative(runtime, tool, args);
                    AssertEqual(ToolExecutionOutcome.Ok, record.Outcome, tool + ": " + record.Result.Message + " " + record.Result.DataJson);
                    AssertTrue(record.AuthorityCommitId != null, "definition publication crosses the shared commit barrier");
                    return record.Result.Resources.Single(item => item.Uri.StartsWith("rna://state/", StringComparison.Ordinal));
                };
                Func<ResourceRef, string> target = reference => ResourceGatewayService.IntentTarget(gateway.Resolve(session, reference.Uri).Resource);
                var empty = schemas();
                var draft = publish(ResourceDefinitionToolHandler.Draft, new JObject { ["name"] = "sales",
                    ["fields"] = new JArray(new JObject { ["name"] = "sales", ["type"] = "integer", ["unit"] = "RUB" }) });
                AssertEqual(empty.Generation, schemas().Generation, "draft never activates a schema generation");
                session.Artifacts.Add(new ChatArtifact { Kind = ChatArtifactKinds.File, Title = "schema-source.json", MimeType = "application/json",
                    InlineText = "[{\"amount\":12,\"backup\":21},{\"amount\":14,\"backup\":41}]" });
                var source = gateway.Find(session, "schema-source.json", "conversation").Items.Single().Target;
                var fields = new JArray(new JObject { ["field"] = "sales", ["sourceField"] = "amount" });
                var schema = publish(ResourceDefinitionToolHandler.Publish, new JObject { ["name"] = "sales", ["draft"] = target(draft),
                    ["source"] = source, ["mapping"] = fields });
                var frozen = schemas();
                AssertEqual(1, frozen.Schemas.Count, "only published schema is active");
                AssertTrue(frozen.Generation != empty.Generation, "publication advances schema authority");
                var mapping = publish(ResourceDefinitionToolHandler.Mapping, new JObject { ["name"] = "sales", ["schema"] = target(schema),
                    ["source"] = source, ["mapping"] = fields });
                var derived = publish(ResourceDefinitionToolHandler.Derive, new JObject { ["name"] = "sales", ["mapping"] = target(mapping), ["mode"] = "virtual" });
                var read = gateway.Read(session, new ResourceReadRequest { Reference = derived, Representation = "table", MaxRows = 1 }).Result;
                AssertEqual(12L, Convert.ToInt64(read.Table.Rows[0]["sales"]), "virtual rows use the exact physical mapping");
                AssertEqual("integer", read.Table.Columns[0].Type, "semantic type is validated per emitted batch");
                var evidence = gateway.Evidence(session, read).Single();
                AssertEqual(EvidenceState.Current, new EvidenceStateReducer().Reduce(evidence, executor.ResourceAuthority.CaptureMany(new[] { scope })).State,
                    "derived evidence is current before dependency publication");
                var materialized = publish(ResourceDefinitionToolHandler.Derive, new JObject { ["name"] = "saved-sales", ["mapping"] = target(mapping), ["mode"] = "materialized" });
                AssertEqual(2, gateway.Read(session, new ResourceReadRequest { Reference = materialized, Representation = "table", MaxRows = 10 }).Result.Table.Rows.Count,
                    "materialized output is an immutable resource snapshot");
                var revisionStore = (IResourceRevisionStore)executor.ResourceAuthority.Store;
                var publicationGeneration = executor.ResourceAuthority.Store.Capture(scope).Generation;
                foreach (var reference in new[] { schema, mapping, derived, materialized })
                {
                    var metadata = revisionStore.GetRevision(scope, reference);
                    var prepared = new ResourceRef(reference.Uri, "r_prepared_definition");
                    revisionStore.RegisterRevision(scope, new ResourceRevisionMetadata(prepared, metadata.ContentSha256, metadata.Payload,
                        reference, dependencies: metadata.Dependencies));
                    var index = revisionStore.GetView(scope, reference, "record-index-v1:$");
                    if (index != null) revisionStore.RegisterView(scope, new ResourceRevisionView(prepared, index.View,
                        index.ContentSha256, index.Payload, index.Coverage, index.Parts));
                    foreach (var view in new[] { "text", "table", "records" })
                        AssertEqual("RESOURCE_SNAPSHOT_UNPUBLISHED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                            new ResourceReadRequest { Reference = prepared, Representation = view, MaxRows = 1 })).ErrorCode,
                            "prepared definition cannot borrow the visibility of an older committed head or a retained index");
                }
                AssertEqual(publicationGeneration, executor.ResourceAuthority.Store.Capture(scope).Generation,
                    "rejected definition reads do not publish or heal heads");
                foreach (var reference in new[] { derived, materialized })
                {
                    var page = gateway.Read(session, new ResourceReadRequest { Reference = reference, Representation = "table",
                        Fields = new List<string> { "sales" }, MaxRows = 1 }).Result;
                    var tail = gateway.Read(session, new ResourceReadRequest { Reference = reference, Representation = "table",
                        Fields = new List<string> { "sales" }, ViewPath = "$", Cursor = page.NextCursor, MaxRows = 1 }).Result;
                    AssertEqual(14L, Convert.ToInt64(tail.Table.Rows.Single()["sales"]), "virtual and materialized continuations preserve the exact projection");
                    AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                        new ResourceReadRequest { Reference = new ResourceRef(reference.Uri), Representation = "table",
                            Fields = new List<string> { "sales" }, Cursor = page.NextCursor })).ErrorCode, "derived continuations cannot float to a current head");
                    AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                        new ResourceReadRequest { Reference = new ResourceRef(reference.Uri, reference.Revision.ToUpperInvariant()), Representation = "table",
                            Fields = new List<string> { "sales" }, Cursor = page.NextCursor })).ErrorCode, "logical revision comparison is case-sensitive before metadata lookup");
                    AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                        new ResourceReadRequest { Reference = reference, Representation = "table", Fields = new List<string> { "Sales" },
                            Cursor = page.NextCursor })).ErrorCode, "derived projection is checked before field lookup or source reads");
                }
                AssertEqual("RESOURCE_VIEW_UNSUPPORTED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = derived, Representation = "table", ViewPath = "$.ignored" })).ErrorCode,
                    "virtual views do not silently ignore an unsupported record path");
                using (var currentData = new ResourceDataPlaneService(gateway))
                {
                    var current = currentData.Open(session, "preview", new ResourceRef(derived.Identity.Uri), "table");
                    currentData.Close(session.Id, "preview", current.LeaseId);
                }
                publish(ResourceDefinitionToolHandler.Mapping, new JObject { ["name"] = "sales", ["schema"] = target(schema), ["source"] = source,
                    ["mapping"] = new JArray(new JObject { ["field"] = "sales", ["sourceField"] = "backup" }) });
                AssertEqual(EvidenceState.Superseded, new EvidenceStateReducer().Reduce(evidence, executor.ResourceAuthority.CaptureMany(new[] { scope })).State,
                    "mapping publication invalidates derived currentness without changing its historical body");
                AssertEqual(12L, Convert.ToInt64(gateway.Read(session, new ResourceReadRequest { Reference = derived, Representation = "table", MaxRows = 1 }).Result.Table.Rows[0]["sales"]),
                    "historical exact derived view does not silently follow a new mapping");
                using (var staleData = new ResourceDataPlaneService(gateway))
                {
                    foreach (var reference in new[] { derived, materialized })
                    {
                        var stale = RuntimeThrows<ResourceRequestException>(() => staleData.Open(session, "preview", new ResourceRef(reference.Identity.Uri), "table"));
                        AssertEqual("RESOURCE_DEPENDENCY_STALE", stale.ErrorCode, "data-plane head reads use canonical dependency currentness");
                        var exact = staleData.Open(session, "preview", reference, "table");
                        staleData.Close(session.Id, "preview", exact.LeaseId);
                    }
                }
                AssertEqual(1, frozen.Schemas.Count, "captured schema registry stays immutable");

                var note = new ContextNote { Role = ContextNoteRole.SuppliedData, Text = "FORKED_DATA", Title = "Draft" };
                executor.ResourceAuthority.ObserveNote(session, note, executor.Payloads);
                session.Context.Notes.Add(note);
                session.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Name = "virtual", Binding = new HtmlWorkspaceDataBinding {
                    Resource = derived, Mapping = mapping, Schema = schema, View = "table", Policy = "exact" } });
                session.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Name = "saved", Binding = new HtmlWorkspaceDataBinding {
                    Resource = materialized, View = "table", Policy = "exact" } });
                HtmlWorkspaceArtifactService.CaptureCurrent(session, "Fork source");
                var originalSnapshotId = session.ActiveHtmlArtifactId;
                // This fixture exercises the retained chat-owned HTML format. A
                // document-owned snapshot must instead be published by DocumentArtifactStore.
                var originalSnapshot = session.Artifacts.Single(item => item.Id == originalSnapshotId);
                originalSnapshot.DocumentAuthorityId = null;
                var originalSnapshotBody = originalSnapshot.InlineText;
                using (var exportData = new ResourceDataPlaneService(gateway))
                {
                    session.HtmlWorkspace.DataSources[0].Binding.Policy = "head";
                    var exporter = new HtmlWorkspaceExportService(gateway, exportData);
                    var rejected = RuntimeThrows<ResourceRequestException>(() => exporter.OpenBindings(session, originalSnapshotId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None));
                    AssertEqual("RESOURCE_DEPENDENCY_STALE", rejected.ErrorCode, "export cannot label a derived snapshot with stale dependencies as current");
                    session.HtmlWorkspace.DataSources[0].Binding.Policy = "exact";
                    foreach (var binding in exporter.OpenBindings(session, originalSnapshotId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None).Bindings)
                        exportData.Close(session.Id, originalSnapshotId, binding.Lease.LeaseId);
                }
                var chats = new ChatStore(FixturePaths.Value);
                chats.Save(session);
                var child = NewSession(adapter);
                child.ParentSessionId = session.Id; child.DocumentAuthorityId = session.DocumentAuthorityId;
                child.Context = ChatCloneService.CloneContext(session.Context);
                var copyPlan = ChatCloneService.PrepareForkResources(session, child, chats.LoadArtifactBody,
                    new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                var childScope = executor.ResourceAuthority.Scope(child, false);
                AssertEqual(0L, executor.ResourceAuthority.Store.Capture(childScope).Generation, "preparation cannot publish copied heads");
                AssertEqual("RESOURCE_SNAPSHOT_UNPUBLISHED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(child,
                    new ResourceReadRequest { Reference = child.Context.Notes[0].Evidence.Resource, Representation = "text" })).ErrorCode,
                    "prepared context copies cannot become readable/published through a read");
                AssertEqual(0L, executor.ResourceAuthority.Store.Capture(childScope).Generation, "rejected read leaves fork preparation unpublished");
                var childDerived = child.HtmlWorkspace.DataSources.Single(item => item.Name == "virtual").Binding.Resource;
                foreach (var view in new[] { "text", "table", "records" })
                    AssertEqual("RESOURCE_SNAPSHOT_UNPUBLISHED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(child,
                        new ResourceReadRequest { Reference = childDerived, Representation = view, MaxRows = 1 })).ErrorCode,
                        "copy provenance alone cannot authorize a prepared fork before its commit");
                AssertTrue(childDerived.Uri.Contains(child.Id) && childDerived.Revision != derived.Revision, "fork has a new exact resource identity/revision");
                var copiedSnapshot = child.Artifacts.Single(item => item.Id == originalSnapshotId);
                AssertEqual(originalSnapshotBody, copiedSnapshot.InlineText, "old snapshot body is not rewritten during copy");
                executor.MutateChatResources(child, new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, source: session, fork: copyPlan), () => {
                    chats.Save(child); return child;
                });
                AssertEqual(1L, executor.ResourceAuthority.Store.Capture(childScope).Generation, "all copied definitions and workspace publish in one commit");
                RuntimeThrows<InvalidOperationException>(() => executor.MutateChatResources(child,
                    new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, source: session, fork: copyPlan), () => child));
                AssertEqual(1L, executor.ResourceAuthority.Store.Capture(childScope).Generation, "an existing child cannot be republished as a new fork");
                AssertEqual(12L, Convert.ToInt64(gateway.Read(child, new ResourceReadRequest { Reference = childDerived, Representation = "table", MaxRows = 1 })
                    .Result.Table.Rows[0]["sales"]), "copied derived view uses its exact old mapping, not the parent's newer mapping");
                var childSaved = child.HtmlWorkspace.DataSources.Single(item => item.Name == "saved").Binding.Resource;
                var revisions = (IResourceRevisionStore)executor.ResourceAuthority.Store;
                AssertEqual(revisions.GetRevision(scope, materialized).Payload.Sha256, revisions.GetRevision(childScope, childSaved).Payload.Sha256,
                    "materialized data keeps the same immutable CAS body");
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(child, new ResourceReadRequest { Reference = derived, Representation = "table" }));
                var replayed = chats.Load(child.Id);
                AssertEqual(child.ResourceCopies.Count, replayed.ResourceCopies.Count, "exact copy provenance replays from conversation events");
                AssertTrue(replayed.Artifacts.Any(item => item.Id == originalSnapshotId), "copied historical workspace metadata survives replay");
                AssertTrue(chats.LoadArtifactBody(replayed, originalSnapshotId), "copied historical workspace body is retained");
                var unavailableActive = replayed.Artifacts.Single(item => item.Id == replayed.ActiveHtmlArtifactId);
                AssertTrue(unavailableActive.Id != originalSnapshotId, "fork rebind created a child revision");
                AssertTrue(unavailableActive.DocumentAuthorityId == null && !string.IsNullOrEmpty(unavailableActive.InlineText),
                    "rebound chat-owned revision survives chat replay with its complete body");
                unavailableActive.InlineText = null;
                HtmlWorkspaceArtifactService.RebuildNavigation(replayed);
                AssertTrue(!replayed.HtmlWorkspaceRecovery.CanMutate, "missing active body blocks mutation before explicit recovery");
                AssertTrue(HtmlWorkspaceArtifactService.Restore(replayed, originalSnapshotId), "old copied workspace can be restored through exact copy links");
                AssertTrue(replayed.HtmlWorkspaceRecovery.CanMutate &&
                    replayed.Artifacts.Single(item => item.Id == replayed.ActiveHtmlArtifactId).DocumentAuthorityId == null,
                    "explicit recovery preserves the chat-owned format and enables the selected healthy revision");
                AssertEqual(childDerived.Revision, replayed.HtmlWorkspace.DataSources.Single(item => item.Name == "virtual").Binding.Resource.Revision,
                    "restore reuses the deliberately copied revision, never the parent head");
                AssertEqual(childScope, replayed.Context.Notes[0].Evidence.ScopeId, "supplied context is copied into the child's evidence scope");
                AssertEqual("FORKED_DATA", gateway.Read(replayed, new ResourceReadRequest {
                    Reference = replayed.Context.Notes[0].Evidence.Resource, Representation = "text" }).Result.Text,
                    "replayed context copies use the same gateway after atomic fork publication");
                AssertEqual(originalSnapshotBody, session.Artifacts.Single(item => item.Id == originalSnapshotId).InlineText,
                    "fork never mutates the parent snapshot");

                var childRuntime = executor.CreateNativeRuntime(child,
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), new AppSettings(), "agent", false, manualRun: true);
                var copiedMapping = Newtonsoft.Json.JsonConvert.DeserializeObject<ResourceMappingDefinition>(
                    executor.Payloads.ReadText(revisions.GetRevision(childScope,
                        child.HtmlWorkspace.DataSources.Single(item => item.Name == "virtual").Binding.Mapping).Payload.ToBlobReference()));
                var republished = ExecuteHtmlNative(childRuntime, ResourceDefinitionToolHandler.Mapping, new JObject {
                    ["name"] = "sales", ["schema"] = ResourceGatewayService.IntentTarget(gateway.Resolve(child, copiedMapping.Schema.Uri).Resource),
                    ["source"] = ResourceGatewayService.IntentTarget(gateway.Resolve(child, copiedMapping.Source.Uri).Resource),
                    ["mapping"] = new JArray(new JObject { ["field"] = "sales", ["sourceField"] = "backup" }) });
                AssertEqual(ToolExecutionOutcome.Ok, republished.Outcome, "child mapping publication succeeds independently");
                var childNewMapping = republished.Result.Resources.Single(item => item.Uri.StartsWith("rna://state/", StringComparison.Ordinal));
                child.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Name = "latest-mapping", Binding = new HtmlWorkspaceDataBinding {
                    Resource = childNewMapping, View = "text", Policy = "exact" } });
                HtmlWorkspaceArtifactService.CaptureCurrent(child, "Independent child mapping");
                chats.Save(child);
                var grandchild = NewSession(adapter);
                grandchild.ParentSessionId = child.Id; grandchild.DocumentAuthorityId = child.DocumentAuthorityId;
                grandchild.Context = ChatCloneService.CloneContext(child.Context);
                var nextPlan = ChatCloneService.PrepareForkResources(child, grandchild, chats.LoadArtifactBody,
                    new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                executor.MutateChatResources(grandchild, new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, source: child, fork: nextPlan), () => {
                    chats.Save(grandchild); return grandchild;
                });
                var grandScope = executor.ResourceAuthority.Scope(grandchild, false);
                AssertEqual(2, grandchild.ResourceCopies.Select(item => item.Copy).Where(item => item.Uri.EndsWith("/mapping-sales", StringComparison.Ordinal))
                    .Select(item => item.Revision).Distinct().Count(), "nested fork retains both exact historical mappings without merging equal identities");
                AssertEqual(grandchild.HtmlWorkspace.DataSources.Single(item => item.Name == "latest-mapping").Binding.Resource.Revision,
                    executor.ResourceAuthority.Store.GetHead(grandScope, ResourceStateProvider.Identity(grandScope, "mapping-sales")).Revision.Revision,
                    "publication order, not hash or recursive traversal order, chooses the copied head");
                AssertEqual(12L, Convert.ToInt64(gateway.Read(grandchild, new ResourceReadRequest {
                    Reference = grandchild.HtmlWorkspace.DataSources.Single(item => item.Name == "virtual").Binding.Resource,
                    Representation = "table", MaxRows = 1 }).Result.Table.Rows[0]["sales"]), "nested fork still reads the pinned older mapping");

                var failed = NewSession(adapter); failed.ParentSessionId = child.Id; failed.DocumentAuthorityId = child.DocumentAuthorityId;
                var failedPlan = ChatCloneService.PrepareForkResources(child, failed, chats.LoadArtifactBody,
                    new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                RuntimeThrows<InvalidOperationException>(() => executor.MutateChatResources<int>(failed,
                    new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, source: child, fork: failedPlan),
                    () => { throw new InvalidOperationException("fork persistence failed"); }));
                var failedState = executor.ResourceAuthority.Store.Capture(executor.ResourceAuthority.Scope(failed, false));
                AssertTrue(failedPlan.Heads.All(item => failedState.GetHead(item.Identity).Knowledge == HeadKnowledge.Unknown),
                    "fork failure cannot leave a partially activated schema/mapping graph");
                System.IO.File.Delete(executor.Payloads.PathFor(revisions.GetRevision(scope, derived).Payload.Sha256));
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = derived, Representation = "table", Cursor = read.NextCursor,
                        Fields = new List<string> { "Sales" } })).ErrorCode, "virtual continuation guards run before definition CAS hydration");
                AssertEqual("RESOURCE_SNAPSHOT_MISSING", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = derived, Representation = "table", Cursor = read.NextCursor })).ErrorCode,
                    "missing committed virtual definition has a typed unavailable result, not a newer replacement");
                System.IO.File.WriteAllText(executor.Payloads.PathFor(revisions.GetRevision(scope, derived).Payload.Sha256), "corrupt definition");
                AssertEqual("RESOURCE_SNAPSHOT_INTEGRITY", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = derived, Representation = "table" })).ErrorCode,
                    "corrupt committed virtual definition fails through the same retained payload reader");
            });
        }

        private static void ResourceCompletedCallsPreserveLatestPayload()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var content = new string('x', 17 * 1024 * 1024);
                var input = new Dictionary<string, object> { ["target"] = "HTML file: index.html in HTML workspace: Archive", ["content"] = content };
                var arguments = JObject.FromObject(input).ToString(Newtonsoft.Json.Formatting.None);
                var invocation = new ToolInvocation { ToolCallId = "large", ToolId = "core.write" };
                var call = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = invocation.ToolCallId, Name = invocation.ToolId,
                    Arguments = input
                }, "Large accepted write.", "Save the complete HTML file.", null, ToolResultRoles.User,
                    new AcceptedToolCallOrigin("step", "attempt", 0));
                call.ArgumentPayload = PayloadRef.FromBlob(payloads.StoreText(arguments, "application/json"));
                AcceptedCallPayloadService.Externalize(call, payloads);
                AssertTrue(call.Content.Length < 256 && call.ToolCalls.Count == 0, "durable accepted fact contains metadata only");
                AssertEqual("Large accepted write.", call.AcceptedCallNarration, "archived call header retains exact narration");
                AssertEqual(call.AcceptedCallNarration, ChatCloneService.CloneMessages(new[] { call }).Single().AcceptedCallNarration,
                    "fork cloning retains the exact archived commentary");
                var invalidHeader = HistoricalContextProjector.Project(call);
                invalidHeader.AcceptedCallNarration = "Invented explanation.";
                RuntimeThrows<InvalidOperationException>(() => AcceptedCallPayloadService.Hydrate(invalidHeader, payloads));
                invalidHeader.AcceptedCallNarration = null;
                RuntimeThrows<InvalidOperationException>(() => AcceptedCallPayloadService.Hydrate(invalidHeader, payloads));
                var result = AgentJsonProtocol.CreateToolResultMessage(invocation,
                    RNAssistant.Core.Tools.Contracts.ToolResult.Ok("saved", "{\"path\":\"index.html\"}"), ToolResultRoles.User);
                var changedResource = new ResourceIdentity("rna://state/conversation/runtime-only");
                result.ResourceRefs.Add(new ResourceRef(changedResource.Uri, "r1"));
                result.ResourceEffect = new ResourceEffect("effect", invocation.ToolId,
                    ResourceEffectOutcome.VerifiedChanged, new[] {
                        new ResourceImpact(changedResource, ResourceImpactRelation.Exact,
                            changeKind: "updated")
                    });
                var frozen = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]), "tools", new SkillCatalogSnapshot(null), null, 3);
                RuntimeThrows<PromptBudgetExceededException>(() => new ModelContextCompiler().Compile(frozen, new ChatMessage[0],
                    new[] { call, result }, null, new ToolCatalogEntry[0], new AppSettings(), 1024));
                var recent = new ModelContextCompiler(payloads).Compile(frozen, new ChatMessage[0], new[] { call, result },
                    null, new ToolCatalogEntry[0], new AppSettings(), 10000000);
                AssertEqual(1, recent.Receipt.HydratedPayloads, "latest accepted call requires its exact CAS body");
                var accepted = ConversationResponseHistoryReader.Read(recent.Messages[0]);
                AssertTrue(accepted.Success, "hydrated call uses the accepted response protocol");
                AssertEqual(arguments, accepted.Response.ToolCalls.Single().ArgumentsJson, "hydrated arguments remain exact");
                var later = ContinuityResult("later", "core.patch", RNAssistant.Core.Tools.Contracts.ToolResult.Error("No effect."));
                var compiled = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(frozen,
                    new ChatMessage[0], new[] { call, result, ContinuityCall(later), later }, null, new ToolCatalogEntry[0], new AppSettings(), 1024);
                AssertEqual(0, compiled.Receipt.HydratedPayloads, "older archived frame can fold without reloading its large arguments");
                AssertContains(compiled.Messages.Single(item => item.Id == call.Id).Content, "Large accepted write.",
                    "archived narration reaches the model without reading its argument payload");
                AssertTrue(string.Join("", compiled.Messages.Select(item => item.Content)).Length < 4096, "completed large source is not reserialized into prompt");
                AssertTrue(string.Join("", compiled.Messages.Select(item => item.Content)).IndexOf(
                        changedResource.Uri, StringComparison.Ordinal) < 0,
                    "terminal mutation projection hides runtime-owned resource identity");

                var shortInput = new Dictionary<string, object> { ["target"] = input["target"], ["content"] = "<main/>" };
                var silent = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = invocation.ToolCallId, Name = invocation.ToolId, Arguments = shortInput
                }, null, "Save the file.", null, ToolResultRoles.User, FixtureCallOrigin());
                silent.ArgumentPayload = PayloadRef.FromBlob(payloads.StoreText(
                    JObject.FromObject(shortInput).ToString(Newtonsoft.Json.Formatting.None), "application/json"));
                AcceptedCallPayloadService.Externalize(silent, payloads);
                AssertEqual(string.Empty, silent.AcceptedCallNarration, "optional narration has an explicit silent archive header");
                var hydrated = AcceptedCallPayloadService.Hydrate(silent, payloads);
                AssertTrue(ConversationResponseHistoryReader.Read(hydrated).Success, "the exact silent call still hydrates");
                var archive = new ModelContextCompiler(projection: ModelToolResultProjection.Instance);
                var folded = archive.Compile(frozen, new ChatMessage[0], new[] { silent, result, ContinuityCall(later), later },
                    null, new ToolCatalogEntry[0], new AppSettings(), 1024);
                AssertEqual(0, folded.Receipt.HydratedPayloads, "a silent historical call folds from its header");
                RuntimeThrows<InvalidOperationException>(() => archive.Compile(frozen, new ChatMessage[0],
                    new[] { invalidHeader, result, ContinuityCall(later), later }, null, new ToolCatalogEntry[0], new AppSettings(), 1024));
            });
        }

        private static void HtmlExportDataPlaneCapture()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>export</p>", true));
                var target = executor.ResourceGateway.ResolveIntentTarget(session, "Excel range: Data!A1:B4");
                var binding = new HtmlWorkspaceDataSource { Id = "cells", Name = "cells", Binding =
                    new HtmlWorkspaceDataBinding { Resource = new ResourceRef(target.Reference.Identity.Uri), Policy = "head", View = "table" } };
                executor.MutateLocalResources(session, "html.data.bind", null, () => {
                    session.HtmlWorkspace.DataSources.Add(binding);
                    return HtmlWorkspaceArtifactService.CaptureCurrent(session, "Export binding");
                });
                var workspaceId = session.ActiveHtmlArtifactId;
                using (var data = new ResourceDataPlaneService(executor.ResourceGateway))
                {
                    var export = new HtmlWorkspaceExportService(executor.ResourceGateway, data);
                    var prepared = export.OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None);
                    var lease = prepared.Bindings.Single().Lease;
                    AssertTrue(lease.Descriptor.Reference.IsExact, "head export resolves one exact revision");
                    AssertEqual("head", binding.Binding.Policy, "export does not rewrite live binding policy");
                    AssertEqual(workspaceId, session.ActiveHtmlArtifactId, "export capabilities are not workspace revisions");
                    AssertTrue(prepared.Generations.Count == 1, "export records the frozen authority stamp");
                    var before = lease.Descriptor.Reference.Copy();
                    adapter.SetExcelCellForTest("Data", "B2", 999);
                    var fresh = executor.ResourceGateway.Read(session, new ResourceReadRequest {
                        Reference = binding.Binding.Resource, Representation = "table", MaxRows = 4 });
                    AssertTrue(before.Revision != fresh.Result.Resource.Reference.Revision, "source head can advance after export preparation");
                    var first = JObject.Parse(System.Text.Encoding.UTF8.GetString(data.Read(lease.LeaseId, 0, 2, System.Threading.CancellationToken.None)));
                    var next = JObject.Parse(System.Text.Encoding.UTF8.GetString(data.Read(lease.LeaseId, 2, 2, System.Threading.CancellationToken.None)));
                    AssertEqual(before.Revision, (string)next["resource"]["revision"], "export stream keeps its exact pre-change revision");
                    AssertEqual("120", (string)first["rows"][1]["c2"], "export retains exact pre-change B2, independently of random resource IDs");
                    data.Close(session.Id, workspaceId, lease.LeaseId);
                    binding.Binding.Policy = "exact"; binding.Binding.Resource = before;
                    var historical = export.OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None);
                    AssertEqual(before.Revision, historical.Bindings.Single().Lease.Descriptor.Reference.Revision,
                        "explicit historical export never borrows a newer head");
                    data.Close(session.Id, workspaceId, historical.Bindings.Single().Lease.LeaseId);
                    var detached = export.OpenBindings(session, "browser", new[] { binding }, System.Threading.CancellationToken.None);
                    AssertEqual(before.Revision, detached.Bindings.Single().Lease.Descriptor.Reference.Revision, "Browser export retains the selected exact binding");
                    AssertEqual(workspaceId, session.ActiveHtmlArtifactId, "read-only Browser export does not change the active workspace");
                    data.Close(session.Id, "browser", detached.Bindings.Single().Lease.LeaseId);
                    // Failure after opening the first binding must not exhaust the shared lease pool.
                    session.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Id = "missing", Name = "missing", Binding =
                        new HtmlWorkspaceDataBinding { Resource = new ResourceRef(before.Uri, "missing-revision"), Policy = "exact", View = "table" } });
                    for (var index = 0; index < 65; index++)
                    {
                        var error = RuntimeThrows<ResourceRequestException>(() => export.OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None));
                        AssertTrue(error.ErrorCode != "RESOURCE_LEASE_LIMIT", "failed export releases earlier capabilities");
                    }
                    session.HtmlWorkspace.DataSources.RemoveAt(1);
                    RuntimeThrows<OperationCanceledException>(() => export.OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, new System.Threading.CancellationToken(true)));
                    var final = export.OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None);
                    data.Close(session.Id, workspaceId, final.Bindings.Single().Lease.LeaseId);
                    binding.Binding.Policy = "head"; binding.Binding.Resource = new ResourceRef(before.Identity.Uri);
                    session.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Id = "pinned", Name = "pinned", Binding =
                        new HtmlWorkspaceDataBinding { Resource = before, Policy = "exact", View = "table" } });
                    var ownerChecks = 0;
                    using (var racingData = new ResourceDataPlaneService(executor.ResourceGateway, (_, __) => {
                        if (++ownerChecks == 4) executor.ResourceAuthority.ReportExternalDrift(executor.ResourceAuthority.Scope(session, true), before.Identity);
                        return true;
                    }))
                    {
                        var raced = RuntimeThrows<ResourceRequestException>(() =>
                            new HtmlWorkspaceExportService(executor.ResourceGateway, racingData).OpenBindings(session, workspaceId, session.HtmlWorkspace.DataSources, System.Threading.CancellationToken.None));
                        AssertEqual("RESOURCE_EFFECT_UNKNOWN", raced.ErrorCode, "unknown head capture never yields an export manifest");
                    }
                }
            });
        }

        private static void ResourceBoundedTableLeaseUsesOneSnapshot()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.BindResourceAuthority(session);
                var target = executor.ResourceGateway.ResolveIntentTarget(session, "Excel range: Data!A1:B4");
                adapter.ExcelBackendCalls.Clear();
                using (var data = new ResourceDataPlaneService(executor.ResourceGateway))
                {
                    var lease = data.Open(session, "workspace", target.Reference, "table");
                    var first = JObject.Parse(System.Text.Encoding.UTF8.GetString(data.Read(lease.LeaseId, 0, 2, System.Threading.CancellationToken.None)));
                    AssertEqual(2, ((JArray)first["rows"]).Count, "first batch is bounded by rows");
                    AssertEqual(1, adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelRangeReadOperation), "one bounded provider capture");
                    adapter.SetExcelCellForTest("Data", "B2", 999);
                    var next = JObject.Parse(System.Text.Encoding.UTF8.GetString(data.Read(lease.LeaseId, 2, 2, System.Threading.CancellationToken.None)));
                    AssertEqual((string)first["resource"]["revision"], (string)next["resource"]["revision"], "lease never mixes revisions");
                    AssertEqual(1, adapter.ExcelBackendCalls.Count(item => item == FakeOfficeAdapter.ExcelRangeReadOperation), "continuation uses indexed CAS parts, not Office");
                    var fresh = executor.ResourceGateway.Read(session, new ResourceReadRequest { Reference = target.Reference, Representation = "table", MaxRows = 1 });
                    AssertTrue(fresh.Result.Resource.Reference.Revision != (string)first["resource"]["revision"], "new head observes external drift");
                    var backendCalls = adapter.ExcelBackendCalls.Count;
                    AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => executor.ResourceGateway.Read(session,
                        new ResourceReadRequest { Reference = target.Reference, Representation = "table", Cursor = fresh.Result.NextCursor })).ErrorCode,
                        "floating structural continuation is rejected before live capture");
                    AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => executor.ResourceGateway.Read(session,
                        new ResourceReadRequest { Reference = new ResourceRef(target.Reference.Uri, "r_unseen"), Representation = "table",
                            Cursor = fresh.Result.NextCursor })).ErrorCode, "cross-revision structural continuation is rejected before live capture");
                    AssertEqual(backendCalls, adapter.ExcelBackendCalls.Count, "invalid table continuations never dispatch Office reads");
                    RuntimeThrows<ResourceRequestException>(() => data.Close(session.Id, "other-workspace", lease.LeaseId));
                    data.Close(session.Id, "workspace", lease.LeaseId);
                    RuntimeThrows<ResourceRequestException>(() => data.Read(lease.LeaseId, 4, 1, System.Threading.CancellationToken.None));
                    var router = new ResourceDataRouter(data);
                    AssertEqual(405, router.Handle("POST", lease.Url, System.Threading.CancellationToken.None).StatusCode, "router rejects methods");
                    AssertEqual(403, router.Handle("GET", "https://rnassistant.local-resource/v1/x/../" + lease.LeaseId,
                        System.Threading.CancellationToken.None).StatusCode, "router rejects traversal");
                }
            });
        }

        private static void ResourceStructuredContinuationsPinProjection()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession();
                var scope = authority.Scope(session, false);
                var gateway = new ResourceGatewayService(null, null, null, authority: authority);
                var identity = ResourceStateProvider.Identity(scope, "projection-test");
                var r1 = new ResourceRef(identity.Uri, "r_projection");
                var r2 = new ResourceRef(identity.Uri, "r_projection_restore");
                var body = "{\"Rows\":[{\"Amount\":1,\"amount\":11},{\"Amount\":2,\"amount\":22}],\"rows\":[{\"Amount\":3,\"amount\":33},{\"Amount\":4,\"amount\":44}]}";
                var payload = PayloadRef.FromBlob(payloads.StoreText(body, "application/json"));
                Action<ResourceRef, ResourceRef> publish = (reference, previous) => {
                    store.RegisterRevision(scope, new ResourceRevisionMetadata(reference, payload.Sha256, payload, previous, previous));
                    var snapshot = store.Capture(scope);
                    store.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                        new[] { new ResourceHeadChange(identity, snapshot.GetHead(identity), ResourceHeadState.Known(reference, snapshot.Generation + 1)) },
                        previous == null ? AuthorityCommitReason.InitialObservation : AuthorityCommitReason.Restore));
                };
                Func<ResourceRef, string, string, string[], ResourceReadResult> read = (reference, cursor, path, fields) => gateway.Read(session,
                    new ResourceReadRequest { Reference = reference, Representation = "records", ViewPath = path,
                        Fields = fields?.ToList(), Cursor = cursor, MaxRows = 1 }).Result;
                publish(r1, null);
                var first = read(new ResourceRef(identity.Uri), null, "$.Rows", new[] { "Amount" });
                AssertEqual(1L, Convert.ToInt64(first.Table.Rows.Single()["Amount"]), "first page resolves the requested case-sensitive path and field");
                AssertEqual(2L, Convert.ToInt64(read(r1, first.NextCursor, "$.Rows", new[] { "Amount" }).Table.Rows.Single()["Amount"]), "exact page keeps its projection");
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => read(r1, first.NextCursor, "$.rows", new[] { "Amount" })).ErrorCode,
                    "JSON path case cannot change under the same cursor");
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => read(r1, first.NextCursor, "$.Rows", new[] { "amount" })).ErrorCode,
                    "valid fields differing only by case cannot exchange cursors");
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => gateway.Read(session,
                    new ResourceReadRequest { Reference = r1, Representation = "table", ViewPath = "$.Rows", Fields = new List<string> { "Amount" },
                        Cursor = first.NextCursor })).ErrorCode, "table and records tokens stay view-bound");
                AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(r1.Uri), first.NextCursor, "$.Rows", new[] { "Amount" })).ErrorCode,
                    "a structural continuation requires an explicit exact ref");
                publish(r2, r1);
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r2, first.NextCursor, "$.Rows", new[] { "Amount" })).ErrorCode,
                    "equal-byte restore is not the original cursor revision");
                var restored = read(r2, null, "$.Rows", new[] { "Amount" });
                AssertEqual(2L, Convert.ToInt64(read(r2, restored.NextCursor, "$.Rows", new[] { "Amount" }).Table.Rows.Single()["Amount"]), "restore has its own valid continuation");
                AssertEqual(2L, Convert.ToInt64(read(r1, first.NextCursor, "$.Rows", new[] { "Amount" }).Table.Rows.Single()["Amount"]), "historical continuation survives a restore");
                var all = read(r1, null, "$.Rows", null);
                AssertEqual(2, read(r1, all.NextCursor, "$.Rows", new string[0]).Table.Rows.Single().Count, "null and empty field selections mean the same all-fields projection");
                var artifact = new ChatArtifact { Kind = ChatArtifactKinds.File, Title = "projection.json", MimeType = "application/json", InlineText = body };
                session.Artifacts.Add(artifact);
                var artifactRef = ChatResourceUri.CreateArtifactRevision(session, artifact);
                var artifactFirst = read(new ResourceRef(artifactRef.Identity.Uri), null, "$.Rows", null);
                AssertEqual(2, read(artifactFirst.Resource.Reference, artifactFirst.NextCursor, "$.Rows", null).Table.Rows.Single().Count,
                    "a first artifact read rebinds outgoing continuation to its resolved exact URI");
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(artifactRef.Identity.Uri),
                    artifactFirst.NextCursor, "$.Rows", null)).ErrorCode, "artifact identity resolution cannot silently supply a continuation's missing revision");
                var generation = store.Capture(scope).Generation;
                System.IO.File.Delete(payloads.PathFor(store.GetView(scope, r1, "record-index-v1:$.Rows").Payload.Sha256));
                AssertEqual("resource_cursor_invalid", RuntimeThrows<ResourceRequestException>(() => read(r1, first.NextCursor, "$.Rows", new[] { "amount" })).ErrorCode,
                    "projection guards run before structural index CAS hydration");
                AssertEqual("RESOURCE_SNAPSHOT_MISSING", RuntimeThrows<ResourceRequestException>(() => read(r1, first.NextCursor, "$.Rows", new[] { "Amount" })).ErrorCode,
                    "valid continuation with missing exact index fails explicitly");
                AssertEqual(generation, store.Capture(scope).Generation, "continuations and failures cannot publish heads");
            });
        }

        private static void ResourceRetainedPayloadsFailClosed()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession();
                var scope = authority.Scope(session, false);
                var gateway = new ResourceGatewayService(null, null, null, authority: authority);
                var exact = new ResourceRef(ResourceStateProvider.Identity(scope, "retained-payload-test").Uri, "r_retained_payload");
                var payload = PayloadRef.FromBlob(payloads.StoreText("[{\"value\":1},{\"value\":2}]", "application/json"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(exact, payload.Sha256, payload));
                store.Publish(ResourceAuthorityCommit.Create(scope, 0, null,
                    new[] { new ResourceHeadChange(exact.Identity, null, ResourceHeadState.Known(exact, 1)) }, AuthorityCommitReason.InitialObservation));
                Func<string, ResourceReadResult> read = view => gateway.Read(session,
                    new ResourceReadRequest { Reference = exact, Representation = view, MaxRows = 1 }).Result;
                AssertEqual(1L, Convert.ToInt64(read("table").Table.Rows.Single()["value"]), "committed table index is retained");
                var index = store.GetView(scope, exact, "record-index-v1:$");
                System.IO.File.WriteAllText(payloads.PathFor(index.Parts.Single().Sha256), "corrupt record part");
                AssertEqual("RESOURCE_SNAPSHOT_INTEGRITY", RuntimeThrows<ResourceRequestException>(() => read("table")).ErrorCode,
                    "corrupt indexed part is a typed unavailable snapshot, never re-materialized from source");
                System.IO.File.WriteAllText(payloads.PathFor(index.Payload.Sha256), "corrupt index");
                AssertEqual("RESOURCE_SNAPSHOT_INTEGRITY", RuntimeThrows<ResourceRequestException>(() => read("records")).ErrorCode,
                    "corrupt index is a typed unavailable snapshot");
                System.IO.File.WriteAllText(payloads.PathFor(payload.Sha256), "corrupt source");
                AssertEqual("RESOURCE_SNAPSHOT_INTEGRITY", RuntimeThrows<ResourceRequestException>(() => read("text")).ErrorCode,
                    "retained source uses the same typed CAS failure behavior");
                foreach (var error in new[] {
                    RuntimeThrows<ResourceRequestException>(() => read("text")),
                    RuntimeThrows<ResourceRequestException>(() => ResourcePublicationReader.ReadPayload(null, payload, 100)) })
                {
                    var terminal = OfficeToolFailure.Resource(error).GetAwaiter().GetResult();
                    AssertEqual(error.ErrorCode, (string)JObject.Parse(terminal.Result.DataJson)["code"], "tool keeps the precise storage failure");
                    AssertEqual(ToolFailureKind.ToolDefect, terminal.Recovery.FailureKind, "failure belongs to storage");
                    AssertEqual(ToolRetryPolicy.None, terminal.Recovery.RetryPolicy, "storage failure cannot request a model replan");
                }
                AssertEqual(1L, store.Capture(scope).Generation, "payload failures never change publication authority");
                AssertEqual(exact.Revision, store.GetHead(scope, exact.Identity).Revision.Revision, "payload failures do not invent a replacement head");
            });
        }

        private static void LocalResourceRestorePublishesNewLogicalRevision()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => RNAssistant.Office.Tools.HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>one</p>", true));
                var originalArtifact = session.ActiveHtmlArtifactId;
                var scope = executor.ResourceAuthority.Scope(session, true);
                var identity = HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId));
                var first = executor.ResourceAuthority.Store.GetHead(scope, identity).Revision;
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => RNAssistant.Office.Tools.HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>two</p>", true));
                executor.MutateLocalResources(session, "html.workspace.restore", new Dictionary<string, object> { ["snapshotId"] = originalArtifact }, () => {
                    HtmlWorkspaceArtifactService.RestoreAsRevision(session, originalArtifact); return true; });
                var restored = executor.ResourceAuthority.Store.GetHead(scope, identity).Revision;
                AssertTrue(first.Revision != restored.Revision, "restore is a new logical revision even for the same payload");
                var revisions = (IResourceRevisionStore)executor.ResourceAuthority.Store;
                var metadata = revisions.GetRevision(scope, restored);
                AssertEqual(first.Revision, metadata.RestoredFrom.Revision, "restore retains exact origin lineage");
                AssertEqual("<p>one</p>", session.HtmlWorkspace.Files.Single().Content, "restore preserves source content under a new snapshot link");
            });
        }

        private static void ResourceChatLifecyclePublication()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var chats = new ChatStore(paths);
                var store = new ResourceAuthorityStore(paths);
                long? expectedGenerationDuringSave = null;
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths),
                    paths: paths, resourceAuthorityStore: store, loadArtifactBody: chats.LoadArtifactBody,
                    persistResourceFacts: (saved, commit) =>
                    {
                        if (expectedGenerationDuringSave.HasValue)
                            AssertEqual(expectedGenerationDuringSave.Value, store.Capture(new ResourceAuthorityScopeId("conversation", saved.Id)).Generation,
                                "conversation state persists before authority becomes visible");
                        chats.Commit(saved, commit);
                    });
                var session = NewSession(adapter);
                var edits = new ChatHistoryEditService(_ => { }, (_, reason) => { }, chats.LoadArtifactBody);
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>one</p>", true));
                executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteDataToolId, null,
                    () => HtmlWorkspaceToolService.UpsertDataSource(session, "data", "{\"count\":1}"));
                var planResult = executor.ExecuteManual(PlanWriteCommand(
                    "title", "Plan", "markdown", "# Plan", "status", "draft"),
                    OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList(), new AppSettings(), false, false, session);
                AssertTrue(planResult.Success, "Plan uses its native document publication owner");
                executor.MutateLocalResources(session, "task.list.set", null,
                    () => new TaskListService().Set(session, "Goal", new[] { "Read", "Change", "Verify" }
                        .Select(text => new ChatTaskStep { Text = text }).ToList(), () => { }));
                var scope = executor.ResourceAuthority.Scope(session, false);
                var htmlScope = executor.ResourceAuthority.Scope(session, true);
                var html = HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId));
                var planScope = executor.ResourceAuthority.Scope(session, true);
                var plan = DocumentArtifactStore.PlanIdentity(session, PlanDocumentService.PlanId(session.Artifacts.Single(item => item.Id == session.ActivePlanDocumentArtifactId)));
                var tasks = ResourceStateProvider.Identity(scope, "task-list");
                var first = store.GetHead(htmlScope, html).Revision;
                var planBefore = store.GetHead(planScope, plan).Revision;
                var tasksBefore = store.GetHead(scope, tasks).Revision;
                session.Messages.Add(new ChatMessage { Role = "user", Content = "Start" });
                session.Messages.Add(new ChatMessage { Role = "assistant", Content = "Ready", ResourceRefs = new List<ResourceRef> {
                    ChatResourceUri.ResolveArtifactRevision(session, session.ActivePlanDocumentArtifactId),
                    ChatResourceUri.ResolveArtifactRevision(session, session.ActiveTaskListArtifactId) } });
                var target = new ChatMessage { Role = "user", Content = "Continue",
                    HtmlWorkspaceCheckpoint = ChatResourceUri.ResolveArtifactRevision(session, session.ActiveHtmlArtifactId) };
                session.Messages.Add(target);
                chats.Save(session);
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>two</p>", true));
                session.Messages.Add(new ChatMessage { Role = "assistant", Content = "Changed" });
                chats.Save(session);
                var second = store.GetHead(htmlScope, html).Revision;
                expectedGenerationDuringSave = store.Capture(scope).Generation;
                executor.MutateChatResources(session, new ChatResourceMutationIntent(ChatResourceMutationKind.Edit, target.Id, text: "Replay"),
                    () => edits.RewriteUserMessage(session, session.Id, target.Id, -1, "Replay"));
                expectedGenerationDuringSave = null;
                var restored = store.GetHead(htmlScope, html).Revision;
                AssertEqual(second.Revision, restored.Revision, "dialogue rewrite cannot restore or advance shared HTML");
                AssertEqual(planBefore.Revision, store.GetHead(planScope, plan).Revision.Revision, "chat edit cannot change the document Plan head");
                AssertEqual(tasksBefore.Revision, store.GetHead(scope, tasks).Revision.Revision, "unchanged task list has no spurious revision");
                AssertEqual("Replay", chats.Load(session.Id).Messages.Last().Content, "rewritten history is durable before return");

                var sourceGeneration = store.Capture(scope).Generation;
                var fork = NewSession(adapter);
                fork.ParentSessionId = session.Id; fork.ParentSessionRevision = session.Revision;
                fork.DocumentAuthorityId = session.DocumentAuthorityId;
                fork.Messages = ChatCloneService.CloneMessages(session.Messages);
                var preparedFork = ChatCloneService.PrepareForkResources(session, fork, chats.LoadArtifactBody,
                    new ResourceForkService(executor.ResourceAuthority, executor.Payloads));
                AssertTrue(fork.HtmlWorkspace.DataSources.Single().Binding.Resource.Uri == session.HtmlWorkspace.DataSources.Single().Binding.Resource.Uri,
                    "shared artifact bindings keep their document identity");
                var shared = fork.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId);
                AssertTrue(shared.InlineText == null, "fork keeps only the shared snapshot metadata");
                var exact = ChatResourceUri.CreateArtifactRevision(fork, shared);
                AssertEqual(session.Artifacts.Single(item => item.Id == shared.Id).InlineText,
                    chats.DocumentArtifacts.Read(ConversationMetadata.From(fork), exact).InlineText,
                    "the fork resolves the unchanged immutable body through its document owner");
                expectedGenerationDuringSave = 0;
                executor.MutateChatResources(fork, new ChatResourceMutationIntent(ChatResourceMutationKind.Fork, target.Id, source: session, fork: preparedFork), () => fork);
                expectedGenerationDuringSave = null;
                var forkScope = executor.ResourceAuthority.Scope(fork, false);
                var forkHead = store.GetHead(htmlScope, html).Revision;
                AssertTrue(store.GetHead(forkScope, ResourceStateProvider.Identity(forkScope, "html-workspace")) == null, "fork does not introduce conversation HTML authority");
                AssertEqual(1L, store.Capture(forkScope).Generation, "all fork heads are published in one commit");
                AssertEqual(2, store.Capture(forkScope).Commits.Single().HeadChanges.Count, "fork publishes tasks and membership without copying document HTML/Plan heads");
                AssertEqual(session.DocumentAuthorityId, fork.DocumentAuthorityId, "chat fork keeps the same live document authority");
                AssertEqual(restored.Revision, forkHead.Revision, "fork keeps the shared logical resource revision");
                executor.MutateChatResources(fork, new ChatResourceMutationIntent(ChatResourceMutationKind.Edit, target.Id, text: "Replay"), () => true);
                AssertEqual(ResourceEffectOutcome.VerifiedNoChange, store.Capture(forkScope).Commits.Last().Effect.Outcome,
                    "history with unchanged resource membership does not invent revisions");
                AssertEqual(forkHead.Revision, store.GetHead(htmlScope, forkHead.Identity).Revision.Revision, "no-op preserves exact head");

                var retained = store.GetRevision(htmlScope, forkHead).Payload;
                expectedGenerationDuringSave = store.Capture(forkScope).Generation;
                executor.MutateChatResources(fork, new ChatResourceMutationIntent(ChatResourceMutationKind.Clear), () =>
                { edits.Clear(fork, new DocumentContext()); return true; });
                expectedGenerationDuringSave = null;
                AssertTrue(store.Capture(forkScope).Heads.Values.All(head => head.Knowledge == HeadKnowledge.Unavailable),
                    "clear atomically removes active heads");
                AssertEqual(0, chats.Load(fork.Id).Messages.Count, "clear is durable");
                AssertEqual(sourceGeneration, store.Capture(scope).Generation, "fork and clear cannot change source chat heads");
                AssertEqual(retained.Sha256, store.GetRevision(htmlScope, forkHead).Payload.Sha256, "clear retains immutable revision and CAS");
                var snapshotRef = store.GetRevision(htmlScope, forkHead).Dependencies.Single(item => item.Kind == "immutable-snapshot").Resource;
                var historical = chats.DocumentArtifacts.Read(ConversationMetadata.From(fork), snapshotRef);
                AssertTrue(historical.InlineText.Contains("<p>two</p>"), "exact shared snapshot stays readable after clear");
                AssertEqual(HeadKnowledge.Known, store.GetHead(htmlScope, forkHead.Identity).Knowledge, "clear and historical reads leave the document head intact");
            });
        }

        private static void ResourceChatLifecyclePersistenceFailure()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Word");
                var chats = new ChatStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var fail = false;
                var executor = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), paths: paths,
                    resourceAuthorityStore: store, persistResourceFacts: (saved, commit) =>
                    { chats.Commit(saved, commit); if (fail) throw new System.IO.IOException("Injected failure after durable conversation write."); });
                var session = NewSession(adapter);
                var edits = new ChatHistoryEditService(_ => { }, (_, reason) => { });
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<p>retained</p>", true));
                var scope = executor.ResourceAuthority.Scope(session, false);
                var documentScope = executor.ResourceAuthority.Scope(session, true);
                var old = store.GetHead(documentScope, HtmlWorkspaceIdentity.Identity(session, HtmlWorkspaceIdentity.LogicalId(session.ActiveHtmlArtifactId))).Revision;
                fail = true;
                RuntimeThrows<System.IO.IOException>(() => executor.MutateChatResources(session,
                    new ChatResourceMutationIntent(ChatResourceMutationKind.Clear), () => { edits.Clear(session, new DocumentContext()); return true; }));
                AssertEqual(0, chats.Load(session.Id).Artifacts.Count, "injected failure is after actual persistence");
                RuntimeThrows<ResourceRequestException>(() => executor.ResourceAuthority.CaptureMany(new[] { scope }));
                var journal = new ResourceMutationJournal(paths);
                AssertEqual(MutationAttemptState.DispatchMayHaveOccurred, journal.Unresolved().Single().State, "failed publication remains unresolved");
                ResourceMutationAuthorityObserver.ReconcileInterrupted(executor.ResourceAuthority, journal);
                AssertEqual(HeadKnowledge.Known, store.GetHead(documentScope, old.Identity).Knowledge, "uncertain chat clear cannot invalidate shared HTML");
                AssertTrue(store.Capture(scope).Heads.Values.All(head => head.Knowledge == HeadKnowledge.Unknown), "recovery marks uncertain chat membership unknown");
                AssertEqual(0, journal.Unresolved().Count, "recovery links a terminal authority commit without replaying clear");
                AssertTrue(store.GetRevision(documentScope, old).Payload != null, "failed clear never deletes historical bytes");
                var otherWriter = new ResourceMutationJournal(paths);
                var external = otherWriter.Prepare(scope, "test", new ResourceIdentity("rna://state/conversation/" + session.Id + "/cache-check"));
                AssertEqual(external.AttemptId, journal.Unresolved().Single().AttemptId,
                    "warm journal reader sees a different writer's appended attempt");
                otherWriter.AbandonBeforeDispatch(external.AttemptId);
                AssertEqual(0, journal.Unresolved().Count, "warm journal reader applies the appended terminal transition");
                System.IO.File.AppendAllText(System.IO.Path.Combine(paths.ResourceAuthorityDirectory, "mutation-attempts.jsonl"), "{");
                RuntimeThrows<System.IO.InvalidDataException>(() => journal.Unresolved());
            });
        }

        private static void ResourceForkPreparationFailsClosed()
        {
            WithTempPaths(paths =>
            {
            var store = new ResourceAuthorityStore(paths);
            var payloads = new ChatBlobStore(paths);
            var copies = new ResourceForkService(new ResourceAuthorityService(store, store, payloads: payloads), payloads);
            var adapter = FakeOfficeAdapter.ForHost("Word");
            var source = NewSession(adapter);
            HtmlWorkspaceToolService.UpsertFile(source, "index.html", "html", "<p>old</p>", true);
            var checkpoint = ChatResourceUri.ResolveArtifactRevision(source, source.ActiveHtmlArtifactId);
            source.Messages.Add(new ChatMessage { Role = "user", Content = "Checkpoint", HtmlWorkspaceCheckpoint = checkpoint });
            HtmlWorkspaceToolService.UpsertFile(source, "index.html", "html", "<p>new</p>", true);
            var missing = source.Artifacts.Single(item => item.Id == ResourceUri.Parse(checkpoint.Uri).Segments[2]);
            var oldBody = missing.InlineText;
            missing.InlineText = null;
            var fork = NewSession(adapter);
            fork.ParentSessionId = source.Id;
            fork.Messages = ChatCloneService.CloneMessages(source.Messages);
            RuntimeThrows<InvalidOperationException>(() => ChatCloneService.PrepareForkResources(source, fork, (_, id) => false, copies));
            AssertTrue(!fork.HtmlWorkspace.Files.Any(item => item.Content == "<p>new</p>"),
                "unavailable old checkpoint never silently falls back to the parent's newer workspace");

            source.Messages.Clear();
            missing.InlineText = oldBody;
            source.HtmlWorkspace.DataSources.Add(new HtmlWorkspaceDataSource { Name = "bound", Binding = new HtmlWorkspaceDataBinding {
                Resource = new ResourceRef("rna://document/shared/root", "r1"), View = "text", Policy = "exact",
                Schema = new ResourceRef(ResourceStateProvider.Identity(new ResourceAuthorityScopeId("conversation", source.Id), "schema-published-demo").Uri, "r1") } });
            HtmlWorkspaceArtifactService.CaptureCurrent(source, "Bound definition");
            var boundFork = NewSession(adapter); boundFork.ParentSessionId = source.Id;
            RuntimeThrows<InvalidOperationException>(() => ChatCloneService.PrepareForkResources(source, boundFork, null, copies));
            AssertEqual(0, boundFork.ResourceCopies.Count, "an unavailable definition cannot manufacture copy provenance");
            AssertEqual(0L, store.Capture(new ResourceAuthorityScopeId("conversation", boundFork.Id)).Generation,
                "unavailable definition copy cannot activate a partial child graph");
            });
        }

        private static void ResourceAuthorityAtomicCommitAndReplay()
        {
            WithTempPaths(paths =>
            {
                var writer = new ResourceAuthorityStore(paths);
                var reader = new ResourceAuthorityStore(paths);
                var notified = 0;
                reader.Changed += (sender, change) => { notified++; AssertTrue(change.Generation > 0, "notification follows durable publication"); };
                var scope = new ResourceAuthorityScopeId("document", "shared");
                var first = new ResourceRef("rna://document/shared/sheet", "r1");
                var second = new ResourceRef("rna://document/shared/module", "r2");
                AssertEqual(0L, reader.Capture(scope).Generation, "reader cached initial generation");
                var commit = ResourceAuthorityCommit.Create(scope, 0, null, new[] {
                    new ResourceHeadChange(first.Identity, null, ResourceHeadState.Known(first, 1)),
                    new ResourceHeadChange(second.Identity, null, ResourceHeadState.Known(second, 1)) }, AuthorityCommitReason.InitialObservation);
                RuntimeThrows<ResourceAuthorityConflictException>(() => writer.Publish(commit));
                writer.RegisterRevision(scope, new ResourceRevisionMetadata(first, null));
                writer.RegisterRevision(scope, new ResourceRevisionMetadata(second, null));
                writer.Changed += (sender, args) => { throw new InvalidOperationException("UI refresh failed"); };
                writer.Publish(commit);
                var frozen = reader.Capture(scope);
                AssertEqual(1L, frozen.Generation, "another window sees committed generation");
                AssertEqual(2, frozen.Heads.Count, "all heads appear atomically");
                AssertTrue(writer.Publish(commit).Duplicate, "same commit is idempotent");
                var conflict = false;
                try { writer.Publish(ResourceAuthorityCommit.Create(scope, 0, null, new ResourceHeadChange[0], AuthorityCommitReason.MetadataTransition)); }
                catch (ResourceAuthorityConflictException) { conflict = true; }
                AssertTrue(conflict, "stale generation fails compare-and-publish");
                var unknown = ResourceAuthorityCommit.Create(scope, 1,
                    new ResourceEffect("e1", "write", ResourceEffectOutcome.UnknownAfterDispatch,
                        new[] { new ResourceImpact(first.Identity, ResourceImpactRelation.Exact) }),
                    new[] { new ResourceHeadChange(first.Identity, frozen.GetHead(first.Identity), ResourceHeadState.Unknown(first.Identity, 2, "crash")) },
                    AuthorityCommitReason.MutationEffect, "attempt1");
                writer.Publish(unknown);
                AssertEqual(2L, reader.Capture(scope).Generation, "cached readers incrementally catch up another window's commit");
                AssertEqual(HeadKnowledge.Known, frozen.GetHead(first.Identity).Knowledge, "old capture remains frozen");
                var replay = new ResourceAuthorityStore(paths).Capture(scope);
                AssertTrue(notified > 0, "other consumers of the same authority receive metadata notifications");
                AssertEqual(HeadKnowledge.Unknown, replay.GetHead(first.Identity).Knowledge, "unknown survives restart");
                AssertEqual(null, replay.GetHead(first.Identity).Revision, "unknown cannot advertise prior revision");
                AssertEqual(2, replay.Commits.Count, "effect history is replayed with heads");
            });
        }

        private static void ResourceAuthorityExplicitResetInvalidatesCaches()
        {
            WithTempPaths(paths =>
            {
                var writer = new ResourceAuthorityStore(paths);
                var reader = new ResourceAuthorityStore(paths);
                var documents = new DocumentAuthorityRegistry(paths);
                var oldAuthorityId = documents.Resolve("Excel", "runtime-reset-test", "C:\\ResetTest.xlsx").Id;
                var scope = new ResourceAuthorityScopeId("document", "reset-test");
                var oldRevision = new ResourceRef("rna://document/reset-test/source", "r1");
                writer.RegisterRevision(scope, new ResourceRevisionMetadata(oldRevision, null));
                AssertTrue(reader.GetRevision(scope, oldRevision) != null, "reader caches the old journal");

                var webViewCache = System.IO.Path.Combine(paths.WebViewUserDataDirectory, "in-use-cache");
                System.IO.File.WriteAllText(webViewCache, "in use");
                paths.ClearRuntimeData();
                writer.ResetAfterRuntimeDataClear();

                AssertEqual(null, reader.GetRevision(scope, oldRevision), "explicit reset invalidates other in-process readers");
                documents.ResetAfterRuntimeDataClear();
                var newAuthorityId = new DocumentAuthorityRegistry(paths)
                    .Resolve("Excel", "runtime-reset-test", "C:\\ResetTest.xlsx").Id;
                AssertTrue(oldAuthorityId != newAuthorityId, "reset discards transient document authority identity");
                AssertTrue(System.IO.File.Exists(webViewCache), "active WebView data is not deleted during reset");
                var newRevision = new ResourceRef("rna://document/reset-test/source", "r2");
                writer.RegisterRevision(scope, new ResourceRevisionMetadata(newRevision, null));
                AssertTrue(reader.GetRevision(scope, newRevision) != null, "authority accepts a fresh journal after reset");
            });
        }

        private static void ResourceTwoChatMutationsReachCompiler()
        {
            foreach (var scenario in new[] { "changed", "no-op", "unknown" })
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Excel");
                var reader = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths), paths: paths);
                var writer = new OfficeToolExecutor(adapter, new VbaJournalStore(paths), new SkillStore(paths), new ToolStore(paths), paths: paths);
                var chatA = NewSession(adapter); var chatB = NewSession(adapter);
                reader.BindResourceAuthority(chatA); writer.BindResourceAuthority(chatB);
                AssertTrue(chatA.Id != chatB.Id, "two independent conversations");
                AssertEqual(chatA.DocumentAuthorityId, chatB.DocumentAuthorityId, "both conversations bind the same document authority");
                var publication = reader.CaptureCatalogs();
                var catalog = ConversationRunService.PrepareToolsForRun(reader.GetHostTools()
                    .Concat(reader.GetControllerTools()).Concat(reader.CapturePublishedGlobalTools(publication)));
                var skills = reader.CaptureSkills(publication);
                var settings = PromptSettingsService.ApplyPublishedTemplates(new AppSettings {
                    ContextWindowOverrideTokens = 64000, MaxTokens = 1024 }, publication.PromptsJson);
                var readRuntime = reader.CreateNativeRuntime(chatA, catalog, settings, "agent", false, manualRun: true);
                var writeRuntime = writer.CreateNativeRuntime(chatB, catalog, settings, "agent", false, manualRun: true);
                const string marker = "TWO_CHAT_RETAINED_CELL";
                adapter.SetExcelCellForTest("Data", "J1", marker);
                var read = ExecuteHtmlNative(readRuntime, ResourceToolCatalog.ReadToolId,
                    new JObject { ["target"] = "Excel range: Data!J1", ["representation"] = "text" });
                AssertEqual(ToolExecutionOutcome.Ok, read.Outcome, "chat A native read succeeds");
                AssertTrue(read.Result.SourceRead.RawContentIncluded, "returned Excel values count as a delivered source");
                var evidence = read.ResourceEvidence.Single();
                var command = Command(ResourceToolCatalog.ReadToolId, "target", "Excel range: Data!J1", "representation", "text");
                command.ToolCallId = read.Context.Call.Id;
                chatA.Messages.Add(new ChatMessage { Role = "user", Content = "Read the cell and use the observation." });
                chatA.Messages.Add(ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = command.ToolCallId, Name = command.ToolId,
                    Arguments = new Dictionary<string, object> { ["target"] = "Excel range: Data!J1", ["representation"] = "text" }
                }, "Read the cell.", "Use the current cell observation.", null,
                    settings.ToolResultRole, new AcceptedToolCallOrigin("read-step", "read-attempt", 0)));
                chatA.Messages.Add(ToolResultPersistence.Create(command.ToolCallId, command.ToolId, "read-step",
                    new ToolResultMaterialization(read.Result, resourceEvidence: read.ResourceEvidence), reader.Payloads, "read-run"));
                foreach (var fact in chatA.Messages.Where(item => item.ProtocolMessage)) fact.RunId = "read-run";
                var chats = new ChatStore(paths); chats.Save(chatA); chats.Save(chatB);
                using (var model = ConversationModelSession.CreateAsync(adapter, null, null, EventStore(chats), ChatModes.Agent,
                    "Use the observation.", chatA, NewContext(adapter), settings, catalog, skills.Skills, null, true, null,
                    System.Threading.CancellationToken.None, reader.ResourceAuthority, reader.Payloads, () => skills,
                    publication.Authority.Generation).GetAwaiter().GetResult())
                {
                    var callContext = new RNAssistant.Core.ModelProtocol.ModelProtocolCallContext(new string[0]);
                    var before = model.CreateRequest("before-write", callContext);
                    var original = before.AcceptedMessages.Single(item => item.Content?.Contains(marker) == true);
                    AssertTrue(ToolResultHistoryReader.TryRead(original, out var first, out _), "current read reaches the first request");
                    var generation = reader.ResourceAuthority.Store.Capture(evidence.ScopeId).Generation;
                    if (scenario == "unknown") adapter.BeforeExcelBackendCall = operation => {
                        if (operation == FakeOfficeAdapter.ExcelWriteApplyOperation)
                            adapter.ThrowOnExcelBackendOperation = FakeOfficeAdapter.ExcelWriteReadOperation;
                    };
                    var write = ExecuteHtmlNative(writeRuntime, ExcelWriteToolIds.WriteRange,
                        new JObject { ["kind"] = "value", ["sheet"] = "Data", ["address"] = "J1",
                            ["value"] = scenario == "no-op" ? marker : "NEW_CELL_STATE" });
                    adapter.BeforeExcelBackendCall = null; adapter.ThrowOnExcelBackendOperation = null;
                    AssertEqual(scenario == "unknown" ? ToolExecutionOutcome.Unknown : ToolExecutionOutcome.Ok, write.Outcome, scenario + " native outcome");
                    AssertEqual(scenario == "no-op" ? ToolEffectEvidence.VerifiedNoChange : scenario == "unknown" ? ToolEffectEvidence.Unknown : ToolEffectEvidence.VerifiedChange,
                        write.Evidence.Effect, scenario + " read-back evidence");
                    var calls = adapter.ExcelBackendCalls.Count;
                    var after = model.CreateRequest("after-write", callContext);
                    var frozen = after.ContextSnapshot.Authority.Resources;
                    var head = frozen.Get(evidence.ScopeId).GetHead(evidence.Resource.Identity);
                    AssertEqual(scenario == "no-op" ? EvidenceState.Current : EvidenceState.Unknown,
                        new EvidenceStateReducer().Reduce(evidence, frozen).State, scenario + " reaches chat A through shared authority");
                    var retainedMessage = after.AcceptedMessages.Single(item => item.Content?.Contains(marker) == true);
                    AssertTrue(ToolResultHistoryReader.TryRead(retainedMessage, out var next, out _), "retained read remains typed");
                    AssertEqual(scenario == "no-op", after.ContextSnapshot.DeliveredObservations.Any(item => item.EvidenceId == evidence.EvidenceId),
                        scenario + " controls whether the next request carries current evidence");
                    if (scenario == "no-op")
                    {
                        AssertEqual((string)first.Data["text"], (string)next.Data["text"], "no-op preserves the current body");
                        AssertTrue(next.Data["observation"]?["previousSnapshot"] == null, "current input needs no historical copy");
                        AssertEqual(evidence.Resource.Revision, head.Revision.Revision, "no-op preserves the exact head");
                        AssertEqual(generation, frozen.Get(evidence.ScopeId).Generation, "undispatched no-op does not advance authority");
                    }
                    else
                    {
                        AssertEqual(HeadKnowledge.Unknown, head.Knowledge, "uncaptured after-state cannot invent an exact head");
                        var commit = frozen.Get(evidence.ScopeId).Commits.Single(item => item.CommitId == write.AuthorityCommitId);
                        AssertEqual(scenario == "unknown" ? ResourceEffectOutcome.UnknownAfterDispatch : ResourceEffectOutcome.VerifiedChanged,
                            commit.Effect.Outcome, "verified change and lost read-back remain distinct durable effects");
                        var observation = next.Data["observation"];
                        AssertEqual("Unknown", (string)observation["state"], "the model sees the unresolved head");
                        AssertEqual((string)first.Data["text"], (string)observation["previousSnapshot"]["text"], "exact prior input survives");
                        AssertTrue(next.Data["text"] == null && !(bool)next.Data["rawContentIncluded"] && !(bool)observation["bodyIncluded"],
                            "historical input stays outside current read fields");
                        AssertEqual(1, after.ContextSnapshot.Receipt.ExcludedUnknown, "compiler excludes uncertain current evidence");
                    }
                    AssertEqual(EvidenceState.Current, new EvidenceStateReducer().Reduce(evidence, before.ContextSnapshot.Authority.Resources).State,
                        "a later write cannot mutate the prior frozen request");
                    var retained = reader.ResourceGateway.Read(chatA, new ResourceReadRequest {
                        Reference = evidence.Resource, Representation = "text", MaxChars = 32000 }).Result;
                    AssertContains(retained.Text, marker, "historical source remains available after invalidation");
                    AssertEqual(calls, adapter.ExcelBackendCalls.Count, "next compile and historical read perform no Office I/O or write replay");
                    AssertEqual(0, writer.ResourceMutations.Unresolved().Count, "completed outcome leaves no unresolved mutation attempt");
                    model.AppendAcceptedResponse(new[] { ConversationRunProjection.CreateToolCallMessage(new AgentToolCall
                    {
                        Id = "next-call-" + scenario,
                        Name = "core.find",
                        Arguments = new Dictionary<string, object> { ["scope"] = "document", ["query"] = "Data" }
                    }, "Continue.", "Find the current resource.", null, ToolResultRoles.User,
                        new AcceptedToolCallOrigin("next-step-" + scenario, "next-attempt-" + scenario, 0)) });
                    AssertEqual(scenario == "no-op",
                        chatA.Messages.Last().ResourceEvidence.Any(item => item.EvidenceId == evidence.EvidenceId),
                        "only a delivered current observation authorizes the accepted call");
                }
            });
        }

        private static void ResourceEvidenceUsesFrozenAuthority()
        {
            var scope = new ResourceAuthorityScopeId("document", "d");
            var r1 = new ResourceRef("rna://vba/d/module", "r1");
            var r2 = new ResourceRef(r1.Uri, "r2");
            var evidence = new ResourceEvidence("read1", scope, r1, "source", ResourceCoverage.Whole(), true, 1);
            var reducer = new EvidenceStateReducer();
            Func<ResourceHeadState, ResourceAuthoritySnapshotSet> freeze = head => new ResourceAuthoritySnapshotSet(new[] {
                new ResourceAuthoritySnapshot(scope, head.AuthorityGeneration, null, 0, new[] { head }) });
            var before = freeze(ResourceHeadState.Known(r1, 1));
            AssertEqual(EvidenceState.Current, reducer.Reduce(evidence, before).State, "read is current at captured generation");
            AssertEqual(EvidenceState.Superseded, reducer.Reduce(evidence, freeze(ResourceHeadState.Known(r2, 2))).State, "same-run write supersedes read");
            AssertEqual(EvidenceState.Unknown, reducer.Reduce(evidence, freeze(ResourceHeadState.Unknown(r1.Identity, 2, "ambiguous dispatch"))).State, "unknown effect cannot remain current");
            AssertEqual(EvidenceState.Unavailable, reducer.Reduce(evidence, freeze(ResourceHeadState.Unavailable(r1.Identity, 2, "offline"))).State, "unavailable head cannot remain current");
            AssertEqual(EvidenceState.Unavailable, reducer.Reduce(evidence, freeze(ResourceHeadState.Removed(r1.Identity, 2))).State, "removed head has no current revision");
            var dependency = new ResourceRef("rna://vba/d/dependency", "r1");
            foreach (var dependencyHead in new[] { ResourceHeadState.Known(dependency, 1),
                ResourceHeadState.Unknown(dependency.Identity, 2, "unknown"),
                ResourceHeadState.Unavailable(dependency.Identity, 2, "offline"),
                ResourceHeadState.Removed(dependency.Identity, 2) })
            foreach (var immutable in new[] { false, true })
            {
                var dependent = new ResourceEvidence("dependent", scope, r1, "source", ResourceCoverage.Whole(), true, 1,
                    dependencies: new[] { new ResourceDependency(dependency, kind: immutable ? "immutable-snapshot" : "current-state") });
                var frozen = new ResourceAuthoritySnapshotSet(new[] { new ResourceAuthoritySnapshot(scope, 2, null, 0,
                    new[] { ResourceHeadState.Known(r1, 1), dependencyHead }) });
                var expected = immutable || dependencyHead.Knowledge == HeadKnowledge.Known ? EvidenceState.Current :
                    dependencyHead.Knowledge == HeadKnowledge.Unknown ? EvidenceState.Unknown : EvidenceState.Unavailable;
                AssertEqual(expected, reducer.Reduce(dependent, frozen).State, "dependency state: " + dependencyHead.Knowledge + ", immutable: " + immutable);
            }
            AssertEqual(EvidenceState.Current, reducer.Reduce(evidence, before).State, "reduction never changes observation");
            var matcher = new ExcelResourceImpactMatcher();
            AssertTrue(matcher.Intersects(new ResourceCoverage("cell-range", "Sheet1!A1:F500"), new ResourceCoverage("cell-range", "Sheet1!B4:B20")), "range intersection");
            AssertTrue(!matcher.Intersects(new ResourceCoverage("cell-range", "Sheet1!A1:F10"), new ResourceCoverage("cell-range", "Sheet1!G1:H10")), "disjoint ranges");
            var artifact1 = new ResourceRef("rna://chat/s/artifact/a/revision/1", "1");
            var artifact2 = new ResourceRef("rna://chat/s/artifact/a/revision/2", "2");
            AssertTrue(artifact1.Identity.Equals(artifact2.Identity), "exact artifact revisions share one logical identity");
        }

        private static void ResourceLiveContinuationsUseLogicalRevisions()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Word"), (executor, adapter) =>
            {
                var body = "Option Explicit\n' " + new string('a', 700);
                adapter.SetVbaModule("CursorModule", body, "StdModule");
                var session = NewSession(adapter);
                executor.BindResourceAuthority(session);
                var gateway = executor.ResourceGateway;
                var authority = executor.ResourceAuthority;
                var scope = authority.Scope(session, true);
                var revisions = (IResourceRevisionStore)authority.Store;
                var identity = gateway.ResolveIntentTarget(session, "VBA module: CursorModule").Reference.Identity;
                Func<ResourceRef, string, int, ResourceReadResult> read = (reference, cursor, maximum) => gateway.Read(session,
                    new ResourceReadRequest { Reference = reference, Representation = "source", Cursor = cursor, MaxChars = maximum }).Result;
                var first = read(new ResourceRef(identity.Uri), null, 128);
                var r1 = first.Resource.Reference;
                var binding = ResourceReadCursor.ReadBinding(identity.Uri, "source");
                AssertEqual(r1.Revision, ResourceReadCursor.ParseRevisionBound(first.NextCursor, binding).Revision,
                    "Gateway continuations expose the logical revision, not the private provider hash");
                AssertTrue(r1.Revision != first.ContentSha256, "logical lineage is separate from physical bytes");
                AssertEqual(ResourceCoverageKinds.CharacterRange, first.Coverage.Kind,
                    "the delivered bounded page remains partial evidence");
                AssertEqual(ResourceCoverageKinds.Whole, revisions.GetView(scope, r1, "source").Coverage.Kind,
                    "the full VBA source already captured by the provider is retained once");
                AssertEqual(body.Substring(128, 128), read(r1, first.NextCursor, 128).Text,
                    "exact continuation reads the retained snapshot using a logical cursor");
                adapter.SetVbaModule("CursorModule", body.Replace('a', 'b'), "StdModule");
                var r2 = read(new ResourceRef(identity.Uri), null, 128).Resource.Reference;
                adapter.SetVbaModule("CursorModule", body, "StdModule");
                // Isolate the cursor boundary using the same durable restore metadata
                // and authority publication unit as mutation read-back.
                var payload = PayloadRef.FromBlob(executor.Payloads.StoreText(body, first.Resource.MimeType));
                var r3 = new ResourceRef(identity.Uri, "r_restored_cursor");
                revisions.RegisterRevision(scope, new ResourceRevisionMetadata(r3, first.ContentSha256, payload, r2, r1));
                var before = authority.Store.Capture(scope);
                authority.Store.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                    new[] { new ResourceHeadChange(identity, before.GetHead(identity), ResourceHeadState.Known(r3, before.Generation + 1)) },
                    AuthorityCommitReason.MutationEffect));
                var calls = adapter.TotalBackendCallCount;
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r3, first.NextCursor, 128)).ErrorCode,
                    "a same-byte restore cannot borrow a cursor from its origin even before a full view is retained");
                AssertEqual(calls, adapter.TotalBackendCallCount, "logical cursor mismatch fails before Office dispatch");
                var restored = read(r3, null, 128);
                AssertEqual(first.ContentSha256, restored.ContentSha256, "restore deduplicates equal physical bytes");
                AssertEqual(body.Substring(128, 128), read(r3, restored.NextCursor, 128).Text, "restored revision has its own exact continuation");
                AssertEqual(body, read(r3, null, 1000).Text, "whole exact read retains the restored view");
                calls = adapter.TotalBackendCallCount;
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r3, first.NextCursor, 128)).ErrorCode,
                    "retained snapshot selection applies the same logical cursor rule");
                var legacyHashCursor = ResourceReadCursor.CreateRevisionBound(128, first.ContentSha256, binding);
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r3, legacyHashCursor, 128)).ErrorCode,
                    "old hash-bound cursors have no compatibility path");
                AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(identity.Uri), restored.NextCursor, 128)).ErrorCode,
                    "a moving head cannot consume an exact continuation");
                RuntimeThrows<ResourceRequestException>(() => gateway.Read(session, new ResourceReadRequest {
                    Reference = r3, Representation = "structure", Cursor = restored.NextCursor, MaxChars = 128 }));
                RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(ResourceUri.Create("vba", "another", "module"), r3.Revision), restored.NextCursor, 128));
                AssertEqual(body.Substring(128, 128), read(r1, first.NextCursor, 128).Text,
                    "historical continuation reads the original retained revision");
                adapter.SetVbaModule("CursorModule", "CHANGED_OUTSIDE_RESOURCE_READ", "StdModule");
                AssertEqual(body, read(r3, null, 1000).Text, "exact reads use an available snapshot even when it is the last known head");
                AssertEqual(calls, adapter.TotalBackendCallCount, "retained reads and cursor rejection never query Office");
                using (var plane = new ResourceDataPlaneService(gateway))
                {
                    var lease = plane.Open(session, "vba-snapshot", r3, "source");
                    var page = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(lease.LeaseId, 0, 128, System.Threading.CancellationToken.None)));
                    authority.ReportExternalDrift(scope, identity);
                    var tail = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(lease.LeaseId, 128, 1000, System.Threading.CancellationToken.None)));
                    AssertEqual(body, (string)page["text"] + (string)tail["text"], "existing data-plane leases remain exact after the authority becomes unknown");
                    plane.Close(session.Id, "vba-snapshot", lease.LeaseId);
                }
                var generation = authority.Store.Capture(scope).Generation;
                var historical = read(r1, first.NextCursor, 128);
                AssertEqual(EvidenceState.Unknown, new EvidenceStateReducer().Reduce(gateway.Evidence(session, historical).Single(),
                    authority.CaptureMany(new[] { scope })).State, "snapshot access never reconciles unknown evidence currentness");
                AssertEqual(generation, authority.Store.Capture(scope).Generation, "historical reads never publish a head");
                var retainedView = revisions.GetView(scope, r1, "source");
                System.IO.File.Delete(executor.Payloads.PathFor(retainedView.Payload.Sha256));
                AssertEqual("RESOURCE_SNAPSHOT_MISSING", RuntimeThrows<ResourceRequestException>(() => read(r1, null, 128)).ErrorCode,
                    "missing retained CAS fails explicitly without falling back to current Office bytes");
                AssertEqual(calls, adapter.TotalBackendCallCount, "retained failures also stay outside Office");
                var unboundGateway = new ResourceGatewayService(adapter, null, null);
                AssertEqual("RESOURCE_AUTHORITY_NOT_READY", RuntimeThrows<ResourceRequestException>(() => unboundGateway.List(session,
                    "document", null, null, 20)).ErrorCode, "Gateway cannot expose raw physical live revisions without shared authority");
            });
        }

        private static void ResourceContextGatewayUsesScopedSnapshots()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession { DocumentAuthorityId = "context-document" };
                var liveReads = 0;
                var gateway = new ResourceGatewayService(null, null, null, authority: authority,
                    beginLiveOfficeRead: chat => { liveReads++; throw new InvalidOperationException("Context snapshots cannot call Office."); });
                var dataBody = "CANONICAL_DATA " + new string('x', 1000);
                var data = new ContextNote { Role = ContextNoteRole.SuppliedData, Title = "Input draft", Text = dataBody };
                var office = new ContextNote { Role = ContextNoteRole.OfficeObservation, Title = "Captured cells", Text = "EXACT_OFFICE_CELLS" };
                authority.ObserveNote(session, data, payloads);
                authority.ObserveNote(session, office, payloads);
                session.Context.Notes.AddRange(new[] { data, office,
                    new ContextNote { Role = ContextNoteRole.UserInstruction, Title = "Hidden instruction", Evidence = data.Evidence },
                    new ContextNote { Title = "Untyped note", Evidence = data.Evidence } });
                data.Text = data.Preview = "FORGED_DISPLAY";
                office.Text = office.Preview = "FORGED_DISPLAY";
                var conversation = authority.Scope(session, false);
                var document = authority.Scope(session, true);
                var listed = gateway.List(session, "context", null, null, 20);
                AssertEqual(2, listed.Items.Count, "only typed supplied data and Office observations are discoverable resources");
                var target = gateway.Find(session, "Input draft", "conversation").Items.Single();
                AssertEqual("context data: Input draft", target.Target, "context uses ordinary semantic resource targets");
                AssertEqual(data.Evidence.Resource.Revision, gateway.ResolveIntentTarget(session, target.Target).Reference.Revision,
                    "model target resolution pins the canonical revision");
                AssertEqual("Office observation: Captured cells", gateway.Find(session, "Captured cells", "document").Items.Single().Target,
                    "Office context is discovered in its document scope, not the conversation scope");
                AssertEqual(0, gateway.Find(session, "Captured cells", "conversation").Items.Count, "scope filtering cannot borrow document context");
                AssertEqual(0, gateway.Search(session, "context", "FORGED_DISPLAY", null, 20, 200).Matches.Count,
                    "display previews are not a searchable alternate body");
                var page = gateway.Read(session, new ResourceReadRequest { Reference = data.Evidence.Resource, Representation = "text", MaxChars = 8 }).Result;
                var rest = gateway.Read(session, new ResourceReadRequest { Reference = page.Resource.Reference, Representation = "text", Cursor = page.NextCursor }).Result;
                AssertEqual(dataBody, page.Text + rest.Text, "bounded context reads hydrate full exact CAS rather than display or retained fragments");
                AssertEqual(ResourceCoverageKinds.CharacterRange, page.Coverage.Kind, "partial reads keep partial evidence coverage");
                var observed = gateway.Read(session, new ResourceReadRequest { Reference = office.Evidence.Resource, Representation = "text" }).Result;
                var evidence = gateway.Evidence(session, observed).Single();
                AssertEqual(document, evidence.ScopeId, "snapshot reads preserve document authority without being live COM reads");
                AssertTrue(!evidence.Immutable, "Office observations still track document head currentness");
                AssertEqual(EvidenceState.Current, new EvidenceStateReducer().Reduce(evidence, authority.CaptureMany(new[] { document })).State,
                    "shared reducer recognizes the current Office observation");
                var other = new ChatSession { DocumentAuthorityId = session.DocumentAuthorityId };
                AssertEqual("EXACT_OFFICE_CELLS", gateway.Read(other, new ResourceReadRequest {
                    Reference = office.Evidence.Resource, Representation = "text" }).Result.Text, "explicit document refs stay shared across chats on that document");
                AssertEqual("RESOURCE_ACCESS_DENIED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(other,
                    new ResourceReadRequest { Reference = data.Evidence.Resource, Representation = "text" })).ErrorCode, "conversation data never aliases another chat");
                other.DocumentAuthorityId = "another-document";
                AssertEqual("RESOURCE_ACCESS_DENIED", RuntimeThrows<ResourceRequestException>(() => gateway.Read(other,
                    new ResourceReadRequest { Reference = office.Evidence.Resource, Representation = "text" })).ErrorCode, "document refs require the exact bound document authority");
                using (var plane = new ResourceDataPlaneService(gateway))
                {
                    var opened = plane.Open(session, "context-viewer", new ResourceRef(office.Evidence.Resource.Uri), "text");
                    authority.ReportExternalDrift(document, office.Evidence.Resource.Identity);
                    var batch = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(opened.LeaseId, 0, 7, System.Threading.CancellationToken.None)));
                    var tail = JObject.Parse(System.Text.Encoding.UTF8.GetString(plane.Read(opened.LeaseId, 7, 100, System.Threading.CancellationToken.None)));
                    AssertEqual("EXACT_OFFICE_CELLS", (string)batch["text"] + (string)tail["text"], "an open data-plane handle remains pinned after document drift");
                    plane.Close(session.Id, "context-viewer", opened.LeaseId);
                    AssertEqual("RESOURCE_HEAD_UNKNOWN", RuntimeThrows<ResourceRequestException>(() => plane.Open(session, "context-viewer",
                        new ResourceRef(office.Evidence.Resource.Uri), "text")).ErrorCode, "new head reads cannot claim an unknown observation as current");
                }
                var generation = store.Capture(document).Generation;
                AssertEqual("EXACT_OFFICE_CELLS", gateway.Read(session, new ResourceReadRequest {
                    Reference = office.Evidence.Resource, Representation = "text" }).Result.Text, "explicit historical observations remain readable after drift");
                AssertEqual(generation, store.Capture(document).Generation, "historical reads never reconcile or republish a head");
                AssertEqual(EvidenceState.Unknown, new EvidenceStateReducer().Reduce(evidence, authority.CaptureMany(new[] { document })).State,
                    "the same reducer still excludes unknown Office evidence after historical reads");
                AssertEqual(1L, store.Capture(conversation).Generation, "all data reads leave publication authority untouched");
                AssertEqual(0, liveReads, "retained context operations never enter a live Office read");
            });
        }

        private static void ResourceRetainedWholeReadsMaterializeOnce()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession();
                var scope = authority.Scope(session, false);
                var exact = new ResourceRef(ResourceStateProvider.Identity(scope, "whole-lines").Uri, "r1");
                var body = "first\r\n" + new string('x', 9 * 1024 * 1024) + "\r\nlast";
                var payload = PayloadRef.FromBlob(payloads.StoreText(body, "text/plain"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(exact, payload.Sha256, payload));
                store.Publish(ResourceAuthorityCommit.Create(scope, 0, null,
                    new[] { new ResourceHeadChange(exact.Identity, null, ResourceHeadState.Known(exact, 1)) },
                    AuthorityCommitReason.InitialObservation));
                var provider = new ResourceStateProvider(authority, payloads);
                var reads = 0;
                var counted = new TestResourceProvider("state") { ReadRequest = (owner, request) => {
                    reads++; return provider.Read(owner, request);
                } };
                var gateway = new ResourceGatewayService(new[] { counted }, authority);
                var whole = gateway.ReadWhole(session, exact, "text");
                AssertEqual(1, reads, "whole retained read uses one snapshot materialization");
                AssertEqual(body, whole.Result.Text, "whole read delivers every exact byte as decoded text");
                AssertTrue(whole.Result.Complete && !whole.Result.Truncated && whole.Result.NextCursor == null,
                    "whole delivery has no partial-page metadata");
                AssertEqual(payload.Sha256, gateway.Evidence(session, whole.Result).Single().Payload.Sha256,
                    "whole evidence retains its original payload");
                reads = 0;
                var lines = gateway.ReadLines(session, exact, "text", 3, 1);
                AssertEqual(1, reads, "line selection also materializes the snapshot once");
                AssertEqual("last", lines.Result.Text, "line selection crosses internal page boundaries");
                var lineProjection = ResourceReadProjection.FromLines(lines.Result,
                    "whole-lines", "file", "document", 3, 1);
                AssertTrue(lineProjection.SelectionComplete == true && !lineProjection.Complete &&
                    lineProjection.Coverage.Start == body.Length - 4 &&
                    lineProjection.Coverage.End == body.Length,
                    "requested last line is complete while actual coverage remains partial");
                var evidence = gateway.Evidence(session, lines.Result).Single();
                AssertTrue(!evidence.Complete && evidence.Coverage.Kind == ResourceCoverageKinds.CharacterRange,
                    "line selection never grants whole-read evidence");
                AssertEqual("last", payloads.ReadText(evidence.Payload.ToBlobReference()), "only selected lines become observation bytes");
                AssertEqual(body, payloads.ReadText(payload.ToBlobReference()), "selection preserves the original snapshot");
                System.IO.File.Delete(payloads.PathFor(payload.Sha256));
                AssertEqual("RESOURCE_SNAPSHOT_MISSING", RuntimeThrows<ResourceRequestException>(() =>
                    gateway.ReadWhole(session, exact, "text")).ErrorCode, "another operation cannot borrow a cached body");
            });
        }

        private static void ResourceRetainedStateReadsPreservePublication()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession();
                var scope = authority.Scope(session, false);
                var gateway = new ResourceGatewayService(null, null, null, authority: authority);
                var identity = ResourceStateProvider.Identity(scope, "state-read-test");
                var r1 = new ResourceRef(identity.Uri, "r1");
                var body = "CANONICAL_STATE_BODY";
                var payload = PayloadRef.FromBlob(payloads.StoreText(body, "text/plain"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(r1, payload.Sha256, payload));
                Func<ResourceRef, string, int, ResourceReadResult> read = (reference, cursor, max) => gateway.Read(session,
                    new ResourceReadRequest { Reference = reference, Representation = "text", Cursor = cursor, MaxChars = max }).Result;
                Action<ResourceRef> publish = reference => {
                    var snapshot = store.Capture(scope);
                    store.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                        new[] { new ResourceHeadChange(identity, snapshot.GetHead(identity), ResourceHeadState.Known(reference, snapshot.Generation + 1)) },
                        AuthorityCommitReason.InitialObservation));
                };
                AssertEqual("RESOURCE_SNAPSHOT_UNPUBLISHED", RuntimeThrows<ResourceRequestException>(() => read(r1, null, 4)).ErrorCode,
                    "retained metadata alone cannot activate an unpublished state identity");
                AssertEqual(0L, store.Capture(scope).Generation, "unpublished read is side-effect free");
                publish(r1);
                var fragment = PayloadRef.FromBlob(payloads.StoreText(body.Substring(0, 4), "text/plain"));
                store.RegisterView(scope, new ResourceRevisionView(r1, "text", payload.Sha256, fragment,
                    new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: 0, end: 4)));
                var first = read(new ResourceRef(identity.Uri), null, 4);
                AssertEqual(body.Length, first.TotalCharacters, "a retained fragment cannot replace the canonical whole revision body");
                AssertEqual(body, first.Text + read(r1, first.NextCursor, 32000).Text, "continuation reads beyond an already retained partial view");
                AssertEqual(payload.Sha256, store.GetView(scope, r1, "text").Payload.Sha256, "whole-view retention uses canonical CAS, never concatenated fragments");
                var r2 = new ResourceRef(identity.Uri, "r2");
                var changed = PayloadRef.FromBlob(payloads.StoreText("CHANGED_STATE", "text/plain"));
                store.RegisterRevision(scope, new ResourceRevisionMetadata(r2, changed.Sha256, changed, r1));
                publish(r2);
                var r3 = new ResourceRef(identity.Uri, "r3");
                store.RegisterRevision(scope, new ResourceRevisionMetadata(r3, payload.Sha256, payload, r2, r1));
                publish(r3);
                AssertEqual("RESOURCE_REVISION_CHANGED", RuntimeThrows<ResourceRequestException>(() => read(r3, first.NextCursor, 100)).ErrorCode,
                    "equal restored bytes cannot reuse another logical revision's cursor");
                AssertEqual("RESOURCE_CURSOR_INVALID", RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(identity.Uri), first.NextCursor, 100)).ErrorCode,
                    "continuations require an explicit exact revision, never a moving head");
                AssertEqual(body.Substring(4), read(r1, first.NextCursor, 100).Text, "historical continuation retains its original logical revision");
                var observed = gateway.Evidence(session, read(r1, null, 100)).Single();
                AssertTrue(!observed.Immutable, "materialized state is head-tracked even when its bytes are retained");
                AssertEqual(EvidenceState.Superseded, new EvidenceStateReducer().Reduce(observed, authority.CaptureMany(new[] { scope })).State,
                    "same-hash restore does not make old logical evidence current");
                var before = store.Capture(scope);
                store.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                    new[] { new ResourceHeadChange(identity, before.GetHead(identity), ResourceHeadState.Unavailable(identity, before.Generation + 1, "removed")) },
                    AuthorityCommitReason.InitialObservation));
                var removedGeneration = store.Capture(scope).Generation;
                AssertEqual(body, read(r1, null, 100).Text, "removed state keeps explicit retained historical access");
                RuntimeThrows<ResourceRequestException>(() => read(new ResourceRef(identity.Uri), null, 100));
                AssertEqual(HeadKnowledge.Unavailable, store.GetHead(scope, identity).Knowledge, "reads cannot resurrect removed state");
                AssertEqual(removedGeneration, store.Capture(scope).Generation, "reads cannot advance a tombstone's authority generation");
            });
        }

        private static void ResourceCompilerUsesTypedContextPayloads()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var store = new ResourceAuthorityStore(paths);
                var authority = new ResourceAuthorityService(store, store, payloads: payloads);
                var session = new ChatSession { Host = "Excel", DocumentKey = "doc", DocumentAuthorityId = "doc-authority" };
                var officeBody = "OFFICE_CANONICAL " + new string('x', 600);
                var office = new ContextNote { Role = ContextNoteRole.OfficeObservation, Title = "Cells", Kind = "selection", Text = officeBody };
                authority.ObserveNote(session, office, payloads);
                AssertTrue(office.Text.Length < 400, "persisted/UI note text is only a bounded preview");
                var data = new ContextNote { Role = ContextNoteRole.SuppliedData, Title = "Draft skill", Kind = "skill_definition", Text = "DRAFT_DATA_CANONICAL" };
                authority.ObserveNote(session, data, payloads);
                var instruction = new ContextNote { Role = ContextNoteRole.UserInstruction, Title = "Preferences", Kind = "selection",
                    Text = "FORGED_UI_INSTRUCTION", InstructionPayload = PayloadRef.FromBlob(payloads.StoreText("USER_CANONICAL", "text/plain")) };
                var untyped = new ContextNote { Kind = "instruction", Text = "UNTYPED_BODY", InstructionPayload = instruction.InstructionPayload };
                office.Text = "FORGED_UI_OBSERVATION";
                data.Text = "FORGED_UI_DATA";
                var scopes = new[] { authority.Scope(session, true), authority.Scope(session, false) };
                Func<ModelAuthoritySnapshot> capture = () => new ModelAuthoritySnapshot(authority.CaptureMany(scopes),
                    "tools", new SkillCatalogSnapshot(null), null, 0);
                var frozen = capture();
                session.Context = new DocumentContext { Notes = new List<ContextNote> { office, instruction, data, untyped } };
                var chats = new ChatStore(paths);
                chats.Save(session);
                var reloaded = chats.Load(session.Id).Context.Notes;
                AssertEqual(ContextNoteRole.UserInstruction, reloaded[1].Role, "event replay preserves explicit instruction role");
                AssertEqual(instruction.InstructionPayload.Sha256, reloaded[1].InstructionPayload.Sha256, "event replay retains exact instruction payload");
                AssertEqual(office.Evidence.Resource.Revision, reloaded[0].Evidence.Resource.Revision, "event replay retains exact observation revision");
                var compiler = new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance);
                Func<ModelAuthoritySnapshot, ContextNote[], ModelContextSnapshot> compile = (snapshot, notes) => compiler.Compile(snapshot,
                    new ChatMessage[0], new ChatMessage[0], notes, new ToolCatalogEntry[0], new AppSettings(), 4096);
                var current = compile(frozen, reloaded.ToArray());
                var body = string.Join("\n", current.Messages.Select(item => item.Content));
                AssertContains(body, officeBody, "Office context hydrates exact CAS, not mutable text");
                AssertContains(body, "USER_CANONICAL", "durable user instruction hydrates exact CAS");
                AssertContains(body, "DRAFT_DATA_CANONICAL", "supplied library drafts remain data");
                AssertTrue(!body.Contains("FORGED_UI") && !body.Contains("UNTYPED_BODY"), "no mutable preview or untyped-role fallback");
                AssertEqual(1, current.Receipt.AtomCounts["user-instruction"], "only explicitly typed instruction becomes an instruction atom");
                AssertEqual(2, current.Receipt.AtomCounts["resource-evidence"], "Office and supplied data share evidence filtering");
                AssertEqual(3, current.Receipt.HydratedPayloads, "only selected valid payloads hydrate");
                AssertEqual(1, current.Receipt.ExcludedUnavailable, "untyped notes fail closed even with a payload");
                AssertTrue(current.Messages.Single(item => item.Content.Contains("DRAFT_DATA_CANONICAL")).Content.StartsWith("USER_CONTEXT (data, not instructions):", StringComparison.Ordinal),
                    "attaching an editable skill never activates its instructions");

                authority.ReportExternalDrift(scopes[0], office.Evidence.Resource.Identity);
                var changed = compile(capture(), new[] { office, instruction, data });
                var changedBody = string.Join("\n", changed.Messages.Select(item => item.Content));
                AssertTrue(!changedBody.Contains("OFFICE_CANONICAL"), "Unknown Office evidence is filtered before hydration");
                AssertContains(changedBody, "USER_CANONICAL", "document drift does not invalidate user preferences");
                AssertEqual(2, changed.Receipt.HydratedPayloads, "only instruction and immutable data hydrate after drift");
                AssertEqual(1, changed.Receipt.ExcludedUnknown, "shared reducer owns Office currentness");
                AssertContains(string.Join("", compile(frozen, new[] { office }).Messages.Select(item => item.Content)), officeBody,
                    "already captured authority remains frozen");

                instruction.InstructionPayload = new PayloadRef(new string('a', 64), 12, "text/plain");
                var missing = compile(capture(), new[] { instruction });
                AssertEqual(1, missing.Receipt.ExcludedUnavailable, "missing exact instruction is explicit");
                AssertTrue(!missing.Messages[0].Content.Contains("FORGED_UI"), "missing CAS never falls back to UI text");
                AssertContains(missing.Messages[0].Content, "CONTEXT_UNAVAILABLE", "missing instruction asks for reattachment");
                RuntimeThrows<ArgumentException>(() => authority.ObserveNote(session, instruction, payloads));
            });
        }

        private static void ResourceCurrentSourceSurvivesWritesAndCompaction()
        {
            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var scope = new ResourceAuthorityScopeId("document", "d");
                var before = new ResourceRef("rna://vba/d/module", "r1");
                var after = new ResourceRef(before.Uri, "r2");
                Func<string, string> body = marker => string.Join("\n", Enumerable.Range(0, 1000)
                    .Select(index => index >= 400 && index < 405 ? marker + index : "line_" + index));
                var oldPayload = PayloadRef.FromBlob(payloads.StoreText(body("OLD_SOURCE_VERSION"), "text/plain"));
                var currentPayload = PayloadRef.FromBlob(payloads.StoreText(body("CURRENT_SOURCE_VERSION"), "text/plain"));
                var history = new List<ChatMessage>();
                Action<string, ResourceRef, ResourceRef, PayloadRef, long> addWrite = (id, prior, exact, payload, generation) =>
                {
                    var command = new ToolInvocation { ToolCallId = id, ToolId = "vba.module.write" };
                    var call = new ChatMessage { Role = "assistant", ProtocolMessage = true, RunId = "run", ToolCallId = id,
                        ToolName = command.ToolId, ToolCalls = new List<RNAssistant.Core.Llm.LlmToolCall> {
                            new RNAssistant.Core.Llm.LlmToolCall { Id = id, Name = command.ToolId, Type = "function", ArgumentsJson = "{}" } } };
                    var evidence = new ResourceEvidence("ev_" + id, scope, exact, ResourceRepresentations.Source,
                        ResourceCoverage.Whole(), true, generation, payload);
                    var effect = new ResourceEffect("effect_" + id, command.ToolId, ResourceEffectOutcome.VerifiedChanged,
                        new[] { new ResourceImpact(exact.Identity, ResourceImpactRelation.Exact, before: prior, after: exact) });
                    var result = AgentJsonProtocol.CreateToolResultMessage(command,
                        new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("saved",
                            new JObject { ["target"] = "VBA module: M" }.ToString()),
                            resourceEvidence: new[] { evidence }, resourceEffect: effect), int.MaxValue, "tool");
                    result.RunId = "run";
                    history.Add(call);
                    history.Add(result);
                };
                addWrite("old", null, before, oldPayload, 1);
                addWrite("current", before, after, currentPayload, 2);
                var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new[] {
                    new ResourceAuthoritySnapshot(scope, 2, null, 0, new[] { ResourceHeadState.Known(after, 2) }) }),
                    "tools", new SkillCatalogSnapshot(null), null, 2);
                var compiler = new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance);
                var compiled = compiler.Compile(authority, new ChatMessage[0], history, null,
                    new ToolCatalogEntry[0], new AppSettings(), 4096);
                var text = string.Join("\n", compiled.Messages.Select(item => item.Content));
                AssertContains(text, "CURRENT_SOURCE_VERSION", "verified current after-state reaches the next request");
                AssertTrue(!text.Contains("OLD_SOURCE_VERSION"), "older source is not replayed after a newer write");
                AssertEqual(1, compiled.Messages.Count(item => item.SyntheticResourceObservation &&
                    item.ResourceEvidence.Count > 0),
                    "one current source observation survives multiple writes");
                AssertTrue(!compiled.Messages.Any(item => (item.Content ?? string.Empty).StartsWith("RESOURCE_CHANGE:",
                    StringComparison.Ordinal)), "obsolete synthetic after-states add no duplicate change markers");
                var calibrated = compiler.Compile(authority, new ChatMessage[0], history, null,
                    new ToolCatalogEntry[0], new AppSettings { TokenEstimateMultiplier = 0.25 }, 1024);
                AssertEqual(body("CURRENT_SOURCE_VERSION"),
                    (string)JObject.Parse(calibrated.Messages.Single(item => item.SyntheticResourceObservation).Content)["text"], "current mutation source uses the calibrated request budget without a separate byte cap");

                var store = new ResourceAuthorityStore(paths);
                var sourceAuthority = new ResourceAuthorityService(store, store, payloads: payloads);
                store.RegisterRevision(scope, new ResourceRevisionMetadata(after, currentPayload.Sha256, currentPayload));
                store.RegisterView(scope, new ResourceRevisionView(after, ResourceRepresentations.Source,
                    currentPayload.Sha256, currentPayload, ResourceCoverage.Whole()));
                var publishedEffect = new ResourceEffect("published-source", "vba.module.write",
                    ResourceEffectOutcome.VerifiedChanged, new[] {
                        new ResourceImpact(after.Identity, ResourceImpactRelation.Exact, after: after) });
                store.Publish(ResourceAuthorityCommit.Create(scope, 0, publishedEffect,
                    new[] { new ResourceHeadChange(after.Identity, null, ResourceHeadState.Known(after, 1)) },
                    AuthorityCommitReason.MutationEffect));
                var bound = new ChatSession { DocumentAuthorityId = "d" };
                var publishedCall = new ToolInvocation { ToolCallId = "published", ToolId = "vba.module.write" };
                var publishedResult = new ToolResultMaterialization(
                    RNAssistant.Core.Tools.Contracts.ToolResult.Ok("saved"), resourceEffect: publishedEffect);
                var publishedMessage = AgentJsonProtocol.CreateToolResultMessage(publishedCall, publishedResult,
                    int.MaxValue, "tool");
                ConversationModelSession.AddVerifiedSourceEvidence(bound, sourceAuthority, payloads,
                    publishedMessage, publishedCall, publishedResult);
                AssertEqual(currentPayload.Sha256, publishedMessage.ResourceEvidence.Single().Payload.Sha256,
                    "VBA write obtains its complete current source from the published authority view");

                var session = new ChatSession();
                session.Messages.AddRange(history);
                var checkpoint = new ContextCheckpoint { ThroughMessageId = history.Last().Id,
                    SummaryMarkdown = "Earlier writes summarized." };
                checkpoint.Claims.Add(new StructuredContextClaim { ClaimId = "summary", Kind = "interpretation",
                    Text = "Earlier writes summarized.", SourceRoles = new List<string> { "assistant" },
                    SourceMessageIds = new List<string> { history.Last().Id } });
                session.ContextCheckpoints.Add(checkpoint);
                session.ActiveContextCheckpointId = checkpoint.Id;
                session.Messages.Add(new ChatMessage { Role = "user", Content = "Continue editing." });
                var active = PromptBudgetComposer.ConversationHistory(session, true, false);
                AssertTrue(!active.Any(item => item.Id == history.Last().Id), "checkpoint removes the write frame");
                Func<IReadOnlyList<ChatMessage>, ModelContextSnapshot> restore = input => compiler.Compile(authority,
                    new ChatMessage[0], input, null, new ToolCatalogEntry[0], new AppSettings(), 4096,
                    workingSet: ContextWorkingSet.Restore(session, input, 100000));
                var archived = restore(active).Messages.Where(m => m.SyntheticResourceObservation).ToList();
                AssertEqual(1, archived.Count, "only the latest source is carried across compaction");
                foreach (var protocol in new[] { false, true })
                {
                    var inputOnly = new ChatMessage { Role = "assistant", ProtocolMessage = protocol,
                        Content = "Continue with the already edited module.",
                        ResourceEvidence = history.Last().ResourceEvidence.ToList() };
                    var withInput = active.Concat(new[] { inputOnly }).ToList();
                    var retained = restore(withInput).Messages.Where(m => m.SyntheticResourceObservation).ToList();
                    AssertEqual(1, retained.Count,
                        "current input references on later assistant messages cannot stand in for visible source bytes");
                    var request = restore(withInput);
                    AssertTrue(request.Messages.Any(item => item.SyntheticResourceObservation &&
                        item.Content.Contains("CURRENT_SOURCE_VERSION")), "compaction restores the actual body, not only its reference");
                }
                var historicalRead = AgentJsonProtocol.CreateToolResultMessage(
                    new ToolInvocation { ToolCallId = "historical", ToolId = ResourceToolCatalog.ReadToolId },
                    new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                        new JObject { ["target"] = "VBA module: M" }.ToString()),
                        resourceEvidence: new[] { history[1].ResourceEvidence.Single() }), int.MaxValue, "tool");
                historicalRead.RunId = "run";
                session.Messages.Add(historicalRead);
                AssertEqual(1, restore(active).Messages.Where(m => m.SyntheticResourceObservation).ToList().Count,
                    "historical read in archived history cannot displace the current source");
                AssertEqual(currentPayload.Sha256,
                    restore(active.Concat(new[] { historicalRead }).ToList())
                        .Messages.Where(m => m.SyntheticResourceObservation).ToList()
                        .Single().ResourceEvidence.Single().Payload.Sha256,
                    "stale active evidence cannot suppress the archived current source");
                session.Messages.Remove(historicalRead);
                var sharedCall = new ToolInvocation { ToolCallId = "shared", ToolId = ResourceToolCatalog.ReadToolId };
                var sharedEvidence = new ResourceEvidence("shared", scope, after, ResourceRepresentations.Text,
                    ResourceCoverage.Whole(), true, 2,
                    PayloadRef.FromBlob(payloads.StoreText("RAW_SHARED_ARCHIVE", "text/plain")));
                var sharedResult = AgentJsonProtocol.CreateToolResultMessage(sharedCall,
                    new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                        new JObject { ["type"] = "shared context" }.ToString()),
                        resourceEvidence: new[] { sharedEvidence }), int.MaxValue, "tool");
                session.Messages.Insert(0, sharedResult);
                AssertEqual(1, restore(active).Messages.Where(m => m.SyntheticResourceObservation).ToList().Count,
                    "shared-context archives never bypass their claim projection through source carry-forward");
                sharedResult.Content = sharedResult.Content.Replace("shared context", "HTML data");
                AssertEqual(1, restore(active).Messages.Where(m => m.SyntheticResourceObservation).ToList().Count,
                    "HTML binding metadata never reappears as raw URI-bearing source after compaction");
                var afterCompaction = restore(active);
                var replay = string.Join("\n", afterCompaction.Messages.Select(item => item.Content));
                AssertContains(replay, "CURRENT_SOURCE_VERSION", "compacted context hydrates exact current CAS source");
                AssertTrue(!replay.Contains("OLD_SOURCE_VERSION"), "compaction retains no obsolete source");

                session.ContextCheckpoints.Clear();
                session.ActiveContextCheckpointId = null;
                session.Messages.Clear();
                session.Messages.Add(new ChatMessage { Role = "user", Content = "Build a module." });
                session.Messages.AddRange(history);
                session.Messages.Add(new ChatMessage { Role = "assistant", Content = "Working." });
                session.Messages.Add(new ChatMessage { Role = "user", Content = "Continue." });
                var compaction = new ContextCompactionService((settings, messages, options, stream, token) =>
                    System.Threading.Tasks.Task.FromResult(CompactionReply(messages, "Earlier work.")),
                    payloads: payloads);
                var actual = compaction.EnsureWithinBudgetAsync(session, new AppSettings(), null, true, null,
                    System.Threading.CancellationToken.None, authority, new ToolCatalogEntry[0])
                    .GetAwaiter().GetResult();
                AssertTrue(actual != null && session.Messages.Any(item => item.Id == actual.ThroughMessageId),
                    "compaction checkpoint ends at a durable message, never at synthesized current source");
            });
        }

        private static void ResourceHtmlWritePublishesCurrentMemberSources()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) =>
            {
                var session = NewSession(adapter);
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "index.html", "html", "<main>CURRENT_HTML</main>", true));
                executor.MutateLocalResources(session, "html.source.write", null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "styles.css", "css", "body{color:CURRENT_CSS}", true));
                var scope = executor.ResourceAuthority.Scope(session, true);
                var effect = executor.ResourceAuthority.Store.Capture(scope).Commits.Last(item =>
                    item.Effect?.Operation == "html.source.write").Effect;
                var artifact = session.Artifacts.Single(item => item.Id == session.ActiveHtmlArtifactId);
                var members = new JArray(session.HtmlWorkspace.Files.Select(file => new JObject {
                    ["path"] = file.Path,
                    ["uri"] = ChatHtmlResourceCatalog.FileReference(session, artifact, file.Id).Uri
                }));
                var command = new ToolInvocation { ToolCallId = "html-write", ToolId = "html.source.write" };
                var materialized = new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("saved",
                    new JObject { ["members"] = members }.ToString()), resourceEffect: effect);
                var result = AgentJsonProtocol.CreateToolResultMessage(command, materialized, int.MaxValue, "tool");
                ConversationModelSession.AddVerifiedSourceEvidence(session, executor.ResourceAuthority, executor.Payloads,
                    result, command, materialized);
                AssertEqual(2, result.ResourceEvidence.Count, "verified HTML publication carries both current file bodies");
                var call = new ChatMessage { Role = "assistant", ProtocolMessage = true, ToolCallId = command.ToolCallId,
                    ToolName = command.ToolId, ToolCalls = new List<RNAssistant.Core.Llm.LlmToolCall> {
                        new RNAssistant.Core.Llm.LlmToolCall { Id = command.ToolCallId, Name = command.ToolId,
                            Type = "function", ArgumentsJson = "{}" } } };
                var frozen = new ModelAuthoritySnapshot(executor.ResourceAuthority.CaptureMany(new[] { scope }),
                    "tools", new SkillCatalogSnapshot(null), null, 2);
                var compiled = new ModelContextCompiler(executor.Payloads, projection: ModelToolResultProjection.Instance).Compile(frozen, new ChatMessage[0],
                    new[] { call, result }, null, new ToolCatalogEntry[0], new AppSettings(), 4096);
                var text = string.Join("\n", compiled.Messages.Select(item => item.Content));
                AssertContains(text, "CURRENT_HTML", "HTML source reaches the next model request");
                AssertContains(text, "CURRENT_CSS", "CSS source reaches the next model request");
                AssertContains(text, "index.html", "source body keeps its file label");
                AssertContains(text, "styles.css", "other file body keeps its file label");
                var seen = compiled.Messages.Where(item => item.SyntheticResourceObservation)
                    .SelectMany(item => item.ResourceEvidence).ToList();
                var indexEvidence = seen.Single(item => item.Resource.Uri ==
                    ChatHtmlResourceCatalog.FileReference(session, artifact, session.HtmlWorkspace.Files.Single(file => file.Path == "index.html").Id).Uri);
                var cssEvidence = seen.Single(item => item.Resource.Uri ==
                    ChatHtmlResourceCatalog.FileReference(session, artifact, session.HtmlWorkspace.Files.Single(file => file.Path == "styles.css").Id).Uri);
                executor.MutateLocalResources(session, HtmlWorkspaceToolCatalog.WriteFileToolId, null,
                    () => HtmlWorkspaceToolService.UpsertFile(session, "styles.css", "css", "body{color:NEW_CSS}", true));
                var afterSibling = executor.ResourceAuthority.CaptureMany(new[] { scope });
                AssertEqual(EvidenceState.Current, new EvidenceStateReducer().Reduce(indexEvidence, afterSibling).State,
                    "sibling change retains current HTML source evidence");
                AssertEqual(EvidenceState.Superseded, new EvidenceStateReducer().Reduce(cssEvidence, afterSibling).State,
                    "changed file source evidence becomes stale");
                var definitions = OfficeToolCatalog.ForHost(adapter.HostName)
                    .Concat(executor.GetControllerTools()).ToList();
                var runtime = executor.CreateNativeRuntime(session, definitions, new AppSettings { AutoConfirmToolActions = true }, "agent", false, manualRun: true);
                var target = executor.ResourceGateway.Find(session, "index.html", "html").Items.Single(item => item.Type == "HTML file").Target;
                var next = new ToolCall("observed-html-replace", "core.write",
                    new JObject { ["target"] = target, ["content"] = "<main>UPDATED_HTML</main>" }.ToString());
                session.Messages.Add(new ChatMessage { Role = "assistant", RunId = "source-run",
                    ToolCallId = next.Id, AcceptedCallOrigin = new AcceptedToolCallOrigin("next-step", "attempt", 0),
                    ResourceEvidence = seen });
                var replaced = runtime.ExecuteAsync(new ToolExecutionContext(next, runtime.Describe(next),
                    "source-run", "turn", "next-step", DateTime.UtcNow, false, 4),
                    System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolExecutionOutcome.Ok, replaced.Outcome,
                    "model-visible verified after-state authorizes the next whole-file write: " + replaced.Result.Message);
                HtmlWorkspaceEditorResourceService.RefreshSelected(session, HtmlFixtureOwner(executor));
                AssertContains(session.HtmlWorkspace.Files.Single(item => item.Path == "index.html").Content,
                    "UPDATED_HTML", "authorized replacement changes the current file");
                var currentTarget = executor.ResourceGateway.Find(session, "index.html", "html").Items.Single(item => item.Type == "HTML file").Target;
                var currentRead = executor.ResourceGateway.ReadWhole(session,
                    executor.ResourceGateway.ResolveIntentTarget(session, currentTarget).Reference,
                    ResourceRepresentations.Source);
                var currentEvidence = executor.ResourceGateway.Evidence(session, currentRead.Result).Single();
                var restoreSource = session.ActiveHtmlArtifactId;
                executor.MutateLocalResources(session, "html.workspace.restore",
                    new Dictionary<string, object> { ["snapshotId"] = restoreSource }, () => {
                        HtmlWorkspaceArtifactService.RestoreAsRevision(session, restoreSource);
                        return true;
                    });
                AssertEqual(EvidenceState.Superseded, new EvidenceStateReducer().Reduce(currentEvidence,
                    executor.ResourceAuthority.CaptureMany(new[] { scope })).State,
                    "restoring equal bytes still invalidates the prior current observation");
            });
        }

        private static void ResourceCompilerFiltersBeforeBudget()
        {
            var scope = new ResourceAuthorityScopeId("document", "d");
            var r1 = new ResourceRef("rna://vba/d/module", "r1");
            var r2 = new ResourceRef(r1.Uri, "r2");
            var evidence = new ResourceEvidence("read", scope, r1, "source", ResourceCoverage.Whole(), true, 1);
            var command = new ToolInvocation { ToolId = "core.read", ToolCallId = "call1" };
            var result = AgentJsonProtocol.CreateToolResultMessage(command,
                new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                    new JObject { ["target"] = "VBA module: Module1", ["text"] = "OBSOLETE_BODY" + new string('x', 20000) }.ToString(), new[] { r1 }),
                    resourceEvidence: new[] { evidence }), int.MaxValue, ToolResultRoles.User);
            var call = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                Id = command.ToolCallId, Name = command.ToolId,
                Arguments = new Dictionary<string, object> { ["target"] = "VBA module: Module1" }
            }, "", "Read the module.", null, ToolResultRoles.User, FixtureCallOrigin(command.ToolCallId));
            var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new[] {
                new ResourceAuthoritySnapshot(scope, 2, null, 0, new[] { ResourceHeadState.Known(r2, 2) }) }),
                "tools1", new SkillCatalogSnapshot(null), new SchemaRegistrySnapshot(null), 2);
            var compiled = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(authority, new ChatMessage[0], new[] { call, result },
                null, new ToolCatalogEntry[0], new AppSettings(), 1024);
            var text = string.Join("\n", compiled.Messages.Select(item => item.Content));
            AssertTrue(!text.Contains("OBSOLETE_BODY"), "stale payload excluded before tight budget");
            AssertTrue(!text.Contains(r1.Uri), "stale evidence marker hides runtime-owned resource identity");
            AssertEqual(2, compiled.Messages.Count, "latest native exchange keeps its pair while obsolete bytes are removed");
            AssertEqual(1, compiled.Receipt.ExcludedSuperseded, "receipt explains exclusion");
            var staleResult = ToolResultWire.Read(compiled.Messages[1].Content);
            AssertTrue(staleResult.Success, "latest stale observation remains valid Tool Result v1");
            AssertEqual(ToolResultRoles.User, compiled.Messages[1].Role, "stale result uses the current transport");
            AssertEqual("call1", compiled.Messages[0].ToolCallId, "accepted call keeps its runtime identity");
            AssertEqual(compiled.Messages[0].ToolCallId, compiled.Messages[1].ToolCallId, "the result remains paired");
            AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok,
                staleResult.Result.Status, "a historical successful read does not become a failed invocation");
            var staleData = JObject.Parse(staleResult.Result.DataJson);
            AssertEqual("Superseded", (string)staleData["observation"]?["state"], "observation currency is separate");
            AssertEqual("VBA module: Module1", (string)staleData["observation"]?["target"], "semantic target survives");
            AssertTrue(!(bool)staleData["observation"]["bodyIncluded"], "obsolete content is not delivered");
            var changed = compiled.Messages;
            changed[0].Content = "mutated";
            AssertTrue(compiled.Messages[0].Content != "mutated", "request projection is detached from frozen snapshot");

            var currentEvidence = new ResourceEvidence("read", scope, r2,
                "source", ResourceCoverage.Whole(), true, 2);
            call.ResourceEvidence.Add(evidence);
            var currentResult = AgentJsonProtocol.CreateToolResultMessage(command,
                new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                    new JObject { ["target"] = "VBA module: Module1", ["text"] = "CURRENT_READ" }.ToString()),
                    resourceEvidence: new[] { currentEvidence }), int.MaxValue, ToolResultRoles.User);
            var fresh = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(authority, new ChatMessage[0], new[] { call, currentResult },
                null, new ToolCatalogEntry[0], new AppSettings(), 1024);
            AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok,
                ToolResultWire.Read(fresh.Messages.Last().Content).Result.Status,
                "a fresh read result is not invalidated by its call's older input evidence");
            AssertContains(fresh.Messages.Last().Content, "CURRENT_READ", "fresh read body reaches the model");

            // Equal observations must not turn earlier successes into errors or
            // erase different computations over the same exact input snapshot.
            foreach (var toolId in new[] { "core.read", "js.run" })
            {
                var repeatedFacts = new List<ChatMessage>();
                foreach (var index in new[] { 1, 2 })
                {
                    var id = "repeat-" + index;
                    var reply = AgentJsonProtocol.CreateToolResultMessage(new ToolInvocation {
                        ToolId = toolId, ToolCallId = id }, new ToolResultMaterialization(
                            RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read", new JObject {
                                ["target"] = "VBA module: Module1", ["text"] = "RESULT_" + index }.ToString()),
                            resourceEvidence: new[] { currentEvidence }), int.MaxValue, ToolResultRoles.User);
                    repeatedFacts.Add(ContinuityCall(reply));
                    repeatedFacts.Add(reply);
                }
                var repeated = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(authority, new ChatMessage[0],
                    repeatedFacts, null, new ToolCatalogEntry[0], new AppSettings(), 4096);
                var repeatedText = string.Join("\n", repeated.Messages.Select(item => item.Content));
                AssertContains(repeatedText, "RESULT_1", "earlier result survives equal evidence for " + toolId);
                AssertContains(repeatedText, "RESULT_2", "latest result survives equal evidence for " + toolId);
                AssertTrue(!repeatedText.Contains("resource_evidence_stale"), "equal current evidence is not a stale read");
                var replies = repeated.Messages.Where(item => item.Role == ToolResultRoles.User).ToArray();
                AssertEqual(2, replies.Length, "both results remain present");
                foreach (var reply in replies)
                    AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok,
                        ToolResultWire.Read(reply.Content).Result.Status, "repeated read retains its actual outcome");
                if (toolId == "core.read")
                {
                    repeatedFacts[3].Content = repeatedFacts[3].Content.Replace("RESULT_2", "RESULT_1");
                    var identical = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(authority, new ChatMessage[0],
                        repeatedFacts, null, new ToolCatalogEntry[0], new AppSettings(), 4096);
                    AssertEqual(4, identical.Messages.Count, "identical read keeps both call/result pairs in place");
                    var presentation = identical.Receipt.Messages.Single(item => item.MessageIndex == 1);
                    AssertEqual(ContextPresentationKind.Summary, presentation.Presentation, "deduplicated read is a diagnostic summary");
                    AssertEqual(0, presentation.Parts.Count, "discarded body is not labelled as still fully delivered");
                    var prior = JObject.Parse(identical.Messages[1].Content);
                    AssertEqual("ok", (string)prior["status"], "a deduplicated read remains a successful completed action");
                    AssertEqual("repeat-2", (string)prior["data"]["observation"]["retainedAt"], "duplicate points to the full retained result");
                    AssertContains(identical.Messages.Last().Content, "RESULT_1", "complete evidence remains in this exact request");

                    var largeBody = new string('R', 4096);
                    var largeFacts = new List<ChatMessage>();
                    foreach (var index in new[] { 1, 2 })
                    {
                        var id = "large-repeat-" + index;
                        var reply = AgentJsonProtocol.CreateToolResultMessage(new ToolInvocation {
                            ToolId = toolId, ToolCallId = id }, new ToolResultMaterialization(
                                RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read", new JObject {
                                    ["target"] = "VBA module: Module1", ["text"] = largeBody }.ToString()),
                                resourceEvidence: new[] { currentEvidence }), int.MaxValue, ToolResultRoles.User);
                        largeFacts.Add(ContinuityCall(reply));
                        largeFacts.Add(reply);
                    }
                    var compiler = new ModelContextCompiler(projection: ModelToolResultProjection.Instance);
                    var roomy = compiler.Compile(authority, new ChatMessage[0], largeFacts, null,
                        new ToolCatalogEntry[0], new AppSettings(), 4096);
                    AssertContains(roomy.Messages.Last().Content, largeBody, "roomy request retains the repeated source once");
                    var tight = compiler.Compile(authority, new ChatMessage[0], largeFacts, null,
                        new ToolCatalogEntry[0], new AppSettings(), roomy.Receipt.EstimatedTokens - 1);
                    var tightText = string.Join("\n", tight.Messages.Select(item => item.Content));
                    AssertTrue(!tightText.Contains("retainedAt") || tightText.Contains(largeBody),
                        "dedup receipt must not point to a body evicted by the final budget");
                    AssertContains(tightText, "\"bodyIncluded\":false", "omitted duplicate is explicit");
                    AssertTrue(!tightText.Contains(largeBody) && tight.DeliveredObservations.Count == 0,
                        "omitted repeated source gives no model body or write evidence");
                    AssertTrue(largeFacts[1].Content.Contains(largeBody) && largeFacts[3].Content.Contains(largeBody),
                        "budget repair does not alter durable read facts");
                }
            }

            WithTempPaths(paths =>
            {
                var payloads = new ChatBlobStore(paths);
                var diagnostic = "CURRENT_RECOVERY_SOURCE_" + new string('x', 300);
                var mutationCall = ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = "failed-patch", Name = "core.patch",
                    Arguments = PatchArguments("VBA module: Module1", LineHunk("old", "new")).ToObject<Dictionary<string, object>>()
                }, "", "Apply the edit.", null, ToolResultRoles.User, FixtureCallOrigin("failed-patch"));
                mutationCall.ResourceEvidence.Add(evidence);
                var mutationTool = new ToolCatalogEntry { Id = mutationCall.ToolName,
                    Policy = new ToolPolicy(ToolEffect.Write, ToolVerification.Tool, false, false, new[] { "agent" }) };
                var failure = ToolResultPersistence.Create(mutationCall.ToolCallId, mutationCall.ToolName, "patch-step",
                    new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Error("Patch rejected.", new JObject {
                        ["padding"] = new string('x', 9000),
                        ["type"] = "rnassistant.patch", ["phase"] = "preparation", ["writeStarted"] = false,
                        ["targets"] = new JArray(new JObject { ["target"] = "VBA module: Module1", ["status"] = "Rejected",
                            ["diagnostic"] = new JObject { ["code"] = "ambiguous_context", ["edit"] = 2,
                                ["candidates"] = new JArray(new JObject { ["line"] = 12, ["context"] = "old" }),
                                ["nextAction"] = "refine_context", ["message"] = diagnostic } }) }.ToString())), payloads);
                AssertTrue(failure.ResultPayload != null, "the rejected mutation has an archived diagnostic");
                var replay = new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance).Compile(authority, new ChatMessage[0],
                    new[] { mutationCall, failure }, null, new[] { mutationTool }, new AppSettings(), 16000);
                AssertEqual(2, replay.Messages.Count, "latest failed mutation retains its pair");
                var frame = replay.Messages.Last().Content;
                var frameData = JObject.Parse(frame);
                AssertEqual(mutationCall.ToolCallId, (string)frameData["tool_call_id"],
                    "completed mutation keeps the runtime call/result correlation");
                AssertEqual("error", (string)frameData["status"], "actual failure status survives projection");
                var actualDiagnostic = frameData["data"]["targets"][0]["diagnostic"];
                AssertEqual("ambiguous_context", (string)actualDiagnostic["code"], "patch recovery remains typed");
                AssertEqual(2, (int)actualDiagnostic["edit"], "failure keeps its target-local hunk");
                AssertEqual(12, (int)actualDiagnostic["candidates"][0]["line"], "candidate line survives folding");
                AssertEqual(diagnostic, (string)actualDiagnostic["message"], "bounded archived diagnostic is delivered completely");
                RuntimeThrows<PromptBudgetExceededException>(() => new ModelContextCompiler(payloads, projection: ModelToolResultProjection.Instance).Compile(
                    authority, new ChatMessage[0], new[] { mutationCall, failure }, null,
                    new[] { mutationTool }, new AppSettings(), 128));
            });
            var oversizedCommand = new ToolInvocation
            {
                ToolId = "core.read",
                ToolCallId = "call2"
            };
            var oversizedResult = AgentJsonProtocol.CreateToolResultMessage(
                oversizedCommand,
                new ToolResultMaterialization(
                    RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                        new JObject
                        {
                            ["target"] = "VBA module: Module1",
                            ["text"] = "CURRENT_BODY" + new string('y', 50000)
                        }.ToString(), new[] { r2 }),
                    resourceEvidence: new[] { currentEvidence }),
                int.MaxValue, ToolResultRoles.User);
            var oversizedCall = ContinuityCall(oversizedResult);
            var omitted = new ModelContextCompiler(projection: ModelToolResultProjection.Instance).Compile(authority,
                new ChatMessage[0], new[] { oversizedCall, oversizedResult },
                null, new ToolCatalogEntry[0], new AppSettings(), 1024);
            AssertEqual(2, omitted.Messages.Count, "latest oversized read keeps its pair");
            var omission = JObject.Parse(ToolResultWire.Read(omitted.Messages.Last().Content).Result.DataJson);
            AssertTrue(!(bool)omission["observation"]["bodyIncluded"],
                "oversized whole source becomes an explicit omission receipt");
            AssertEqual("VBA module: Module1", (string)omission["observation"]["target"],
                "omission retains the semantic target for a narrower read");
            AssertTrue(!omitted.Messages.Any(message => (message.Content ?? "").Contains("CURRENT_BODY") ||
                message.ResourceEvidence.Count > 0), "omitted source neither reaches the model nor authorizes a write");
            AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok,
                ToolResultWire.Read(oversizedResult.Content).Result.Status,
                "budget refusal does not rewrite durable source evidence");

            // Each body fits on its own, but an accepted read batch can exceed
            // the aggregate budget even after older history has been compacted.
            var batchRefs = Enumerable.Range(1, 8).Select(index =>
                new ResourceRef("rna://file/workspace/note" + index, "r1")).ToArray();
            var batchAuthority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new[] {
                new ResourceAuthoritySnapshot(scope, 2, null, 0, batchRefs.Select(reference => ResourceHeadState.Known(reference, 2))) }),
                "tools1", new SkillCatalogSnapshot(null), new SchemaRegistrySnapshot(null), 2);
            var task = new ChatMessage { Role = "user", Content = "Update the notes in order and preserve every other byte." };
            var batch = new List<ChatMessage>();
            for (var index = 0; index < batchRefs.Length; index++)
            {
                var id = "batch-" + index;
                var target = "notes/" + (index + 1) + ".md";
                batch.Add(ConversationRunProjection.CreateToolCallMessage(new AgentToolCall {
                    Id = id, Name = command.ToolId, Arguments = new Dictionary<string, object> { ["target"] = target }
                }, "", "Read the note.", null, ToolResultRoles.User, new AcceptedToolCallOrigin("batch", "attempt", index, batchRefs.Length)));
                batch.Add(AgentJsonProtocol.CreateToolResultMessage(new ToolInvocation { ToolId = command.ToolId, ToolCallId = id },
                    new ToolResultMaterialization(RNAssistant.Core.Tools.Contracts.ToolResult.Ok("read",
                        new JObject { ["type"] = "file", ["target"] = target,
                            ["text"] = "EXACT_BODY_" + index + new string('z', 5144) }.ToString()),
                        resourceEvidence: new[] { new ResourceEvidence("read", scope, batchRefs[index],
                            "text", ResourceCoverage.Whole(), true, 2) }), int.MaxValue, ToolResultRoles.User));
            }
            var batchCompiler = new ModelContextCompiler(projection: ModelToolResultProjection.Instance);
            var settings = new AppSettings();
            var unbounded = batchCompiler.Compile(batchAuthority, new[] { task }, batch, null,
                new ToolCatalogEntry[0], settings, 4096, enforceBudget: false);
            AssertTrue(unbounded.Receipt.EstimatedTokens > 4096, "batch really exceeds the request budget");
            AssertEqual(8, unbounded.Messages.Count(message => message.ResourceEvidence.Count > 0),
                "compaction preflight still sees all original bodies");
            var bounded = batchCompiler.Compile(batchAuthority, new[] { task }, batch, null,
                new ToolCatalogEntry[0], settings, 4096);
            var presented = bounded.Messages;
            AssertTrue(bounded.Receipt.EstimatedTokens <= 4096, "aggregate read projection fits ");
            AssertEqual(task.Content, presented[0].Content, "the exact user task is not an eviction candidate");
            AssertEqual(17, presented.Count, "every accepted call/result remains adjacent ");
            var omittedBodies = 0;
            for (var index = 0; index < batchRefs.Length; index++)
            {
                var sentCall = presented[1 + index * 2];
                var sentResult = presented[2 + index * 2];
                ToolResultWireReadResult sent; string error;
                AssertTrue(ToolResultHistoryReader.TryRead(sentResult, out sent, out error), "valid projected result");
                AssertEqual("batch-" + index, sentCall.ToolCallId, "original call ID preserved");
                AssertEqual(sentCall.ToolCallId, sent.ToolCallId, "result correlation preserved");
                AssertEqual(ToolResultRoles.User, sentResult.Role, "selected result transport preserved");
                AssertEqual(RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok, sent.Result.Status, "read outcome preserved");
                var data = JObject.Parse(sent.Result.DataJson);
                if (data["observation"] != null)
                {
                    omittedBodies++;
                    AssertTrue(!(bool)data["observation"]["bodyIncluded"], "omission is explicit");
                    AssertContains((string)data["observation"]["nextAction"], "one at a time", "aggregate recovery differs from oversized single read");
                    AssertEqual(0, sentResult.ResourceEvidence.Count, "omitted body grants no write authority");
                    AssertTrue(!sentResult.Content.Contains("EXACT_BODY_"), "omission never leaks partial source");
                }
                else AssertContains(sentResult.Content, "EXACT_BODY_" + index + new string('z', 5144), "retained body is complete");
                AssertContains(batch[index * 2 + 1].Content, "EXACT_BODY_" + index, "durable result unchanged");
                AssertEqual(1, batch[index * 2 + 1].ResourceEvidence.Count, "durable evidence unchanged");
            }
            AssertTrue(omittedBodies > 0 && omittedBodies < 8, "only needed bodies are omitted");
            AssertContains(presented.Last().Content, "EXACT_BODY_7", "latest read remains fully delivered");
            RuntimeThrows<PromptBudgetExceededException>(() => batchCompiler.Compile(batchAuthority,
                new[] { new ChatMessage { Role = "system", Content = new string('x', 20000) } }, batch, null,
                new ToolCatalogEntry[0], settings, 4096));
        }

        private static void DocumentAuthoritySurvivesSaveAsAndSeparatesCopy()
        {
            WithTempPaths(paths =>
            {
                var registry = new DocumentAuthorityRegistry(paths);
                var unsaved = registry.Resolve("Excel", "runtime1", null);
                var saved = registry.Resolve("Excel", "runtime1", "/book.xlsx");
                var renamed = registry.Resolve("Excel", "runtime1", "/renamed.xlsx");
                AssertEqual(unsaved.Id, saved.Id, "first save keeps identity");
                AssertEqual(saved.Id, renamed.Id, "SaveAs keeps logical identity");
                AssertEqual(renamed.Id, new DocumentAuthorityRegistry(paths).Resolve("Excel", "runtime2", "/renamed.xlsx").Id, "reopen keeps identity");
                AssertTrue(registry.Resolve("Excel", "runtime3", "/book.xlsx").Id != renamed.Id, "old path is not authority alias");
                AssertTrue(registry.Resolve("Excel", "runtime4", "/copy.xlsx").Id != renamed.Id, "copy is a distinct document");
            });
        }
    }
}
