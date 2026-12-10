using RNAssistant.Core.Persistence;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Core;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void JournalMaterialCatalogPages()
        {
            WithTempPaths(paths => {
                var registry = new DocumentAuthorityRegistry(paths);
                var doc = registry.Resolve("Word", "catalog-fixture", Path.Combine(paths.Root, "Catalog.docx")).Id;
                var chatJournal = new ConversationJournal(paths, "document:" + doc);
                IConversationStore chats = chatJournal;
                var chat = chats.CreateTransient("Word", "catalog-fixture", "Catalog.docx", "Catalog");
                chats.Commit(chat, new ConversationCommit());
                var resources = new ResourceJournal(paths); var blobs = new ChatBlobStore(paths);
                var artifacts = new DocumentArtifactStore(resources, resources, blobs);
                var catalog = new ArtifactCatalogService(registry, artifacts, new ArtifactWorkingSetService(artifacts, resources), resources, blobs);
                var probes = new[] { 0, 10, 50, 100 };
                foreach (var count in probes)
                {
                    while (chat.Artifacts.Count < count)
                    {
                        var id = chat.Artifacts.Count.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
                        chat.Artifacts.Add(artifacts.ImportOriginal(chat, "material-" + id + ".txt", "text/plain", Encoding.UTF8.GetBytes(id), Guid.NewGuid().ToString("N")));
                    }
                    chats.Commit(chat, new ConversationCommit());
                    var batches = chatJournal.OriginalBindingBatches;
                    var casReads = ChatBlobStore.CachedBodyDecodes + ChatBlobStore.CachedBodyHits;
                    var casBytes = ChatBlobStore.CachedStoredBytes;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    for (var title = 0; title < 3; title++) { chat.Title = "Title " + title; chats.Commit(chat, new ConversationCommit()); }
                    AssertEqual(batches, chatJournal.OriginalBindingBatches, "unchanged original bindings reused at count=" + count);
                    Console.WriteLine("journal material commit originals={0} commits=3 warmBindingBatches=0 smallCasReads={1} smallCasBytes={2} meanMs={3}",
                        count, ChatBlobStore.CachedBodyDecodes + ChatBlobStore.CachedBodyHits - casReads,
                        ChatBlobStore.CachedStoredBytes - casBytes, timer.ElapsedMilliseconds / 3);
                }
                var query = new ArtifactCatalogRequest { ChatId = chat.Id, Scope = "chat", SortBy = "title" };
                var selected = ChatResourceUri.CreateArtifactRevision(chat, chat.Artifacts.Last());
                var records = resources.Journal.ReadRecords;
                var lookup = catalog.List(chat, new ArtifactCatalogRequest { ChatId = chat.Id, Scope = "chat", Query = "material-099" });
                AssertEqual(selected.Uri, lookup.Items.Single().ResourceUri, "indexed lookup resolves its exact material");
                AssertTrue(resources.Journal.ReadRecords - records < 40, "one match does not read 100 canonical materials");
                var actor = chatJournal.ReadArtifactActor(chat.Id, selected.Uri);
                AssertTrue(actor.Messages.Count == 0 && actor.Artifacts.Single().Id == chat.Artifacts.Last().Id,
                    "viewer loads only the selected material");
                var first = catalog.List(chat, query);
                AssertEqual(50, first.Items.Count, "native material page has 50 items");
                AssertEqual("material-000.txt", first.Items.First().Title, "native material sort matches presentation order");
                AssertTrue(first.NextCursor != null && first.Items.All(row => row.Linked), "catalog can continue with exact links");
                chats.Commit(chat, new ConversationCommit());
                query.Cursor = first.NextCursor;
                var second = catalog.List(chat, query);
                AssertEqual("material-050.txt", second.Items.First().Title, "unrelated commit preserves page two");
                chat.Title = "New display owner"; chats.Commit(chat, new ConversationCommit());
                RuntimeThrows<InvalidOperationException>(() => catalog.List(chat, query));
                var original = chat.Artifacts[0]; var name = original.Title;
                original.Title = "tampered projection";
                RuntimeThrows<InvalidDataException>(() => chats.Commit(chat, new ConversationCommit()));
                original.Title = name;
                var snapshot = ChatResourceUri.CreateArtifactRevision(chat, original);
                var metadata = resources.GetView(ResourceAuthorityScopeId.Document(new DocumentAuthorityId(doc)), snapshot, "artifact-original-record");
                File.WriteAllBytes(blobs.PathFor(metadata.Payload.Sha256), new byte[] { 1, 2 });
                RuntimeThrows<InvalidDataException>(() => chats.Commit(chat, new ConversationCommit()));
                IConversationStore restarted = new ConversationJournal(paths, "document:" + doc);
                RuntimeThrows<InvalidDataException>(() => restarted.Commit(chat, new ConversationCommit()));
            });
        }

        private static ArtifactTransferPackage TransferFixture()
        {
            return new ArtifactTransferPackage { Title = "Dashboard", EntryPath = "index.html", Files = new List<ArtifactTransferFile> {
                new ArtifactTransferFile { Path = "index.html", Kind = "html", Content = "<!doctype html><h1>Тест</h1>" },
                new ArtifactTransferFile { Path = "assets/app.js", Kind = "js", Content = "console.log('ok');" } },
                Data = new List<ArtifactTransferData> { new ArtifactTransferData { Name = "sales", Json = "[{\"amount\":12}]", View = "records", ViewPath = "$", SchemaJson = "{\"type\":\"array\"}" } } };
        }
        private static void ArtifactTransferRoundtrip()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var paths = FixturePaths.Value;
                var artifacts = HtmlFixtureOwner(executor);
                var links = new ArtifactWorkingSetService(artifacts, executor.ResourceMutations);
                var registry = new DocumentAuthorityRegistry(paths);
                var source = NewSession(adapter);
                source.DocumentAuthorityId = registry.Resolve("excel", "source", Path.Combine(paths.Root, "source.xlsx")).Id;
                var target = NewSession(adapter);
                target.DocumentAuthorityId = registry.Resolve("excel", "target", Path.Combine(paths.Root, "target.xlsx")).Id;
                var catalog = new ArtifactCatalogService(registry, artifacts, links, executor.ResourceAuthority.Store, executor.Payloads);
                var fixture = TransferFixture();
                fixture.Title = new string('Ж', 200);
                fixture.Files[1].Content += "\n/*" + new string('x', 2100001) + "*/";
                var first = catalog.Import(source, fixture.Export(), fixture.Title + ".rna-html.zip", "application/zip", Guid.NewGuid().ToString("N"));
                links.Change(source, LinkRequest(source, ChatResourceUri.CreateArtifactRevisionUri(source, first), false),
                    chat => OpenDocumentJournal(paths, chat).Commit(chat, new ConversationCommit()));
                AssertEqual(2, source.HtmlWorkspace.Files.Count, "imported HTML restores files");
                AssertEqual("index.html", source.HtmlWorkspace.ActiveFileId, "entry retained");
                var listing = catalog.List(target, new ArtifactCatalogRequest { ChatId = target.Id, Scope = "all", Kind = "html_workspace" });
                AssertEqual(1, listing.Items.Count, "closed source document is visible");
                AssertTrue(!listing.Items[0].Linked && target.ActiveHtmlArtifactId == null, "listing does not select or attach");
                var export = catalog.Export(target, new ArtifactTransferRequest { ChatId = target.Id, DocumentId = source.DocumentAuthorityId,
                    ResourceUri = listing.Items[0].ResourceUri });
                var decoded = ArtifactTransferPackage.Import(export.Bytes);
                AssertTrue(export.FileName.Length <= 180 && export.FileName.EndsWith(".rna-html.zip"), "bounded export preserves the package extension");
                AssertEqual(fixture.Title, decoded.Title, "filename bound does not truncate the project title");
                AssertEqual(fixture.Files[1].Content, decoded.Files[1].Content, "sources survive export");
                AssertEqual(fixture.Data[0].Json, decoded.Data[0].Json, "data preserved byte for byte");
                AssertEqual(fixture.Data[0].SchemaJson, decoded.Data[0].SchemaJson, "schema dependency preserved");
                var operation = Guid.NewGuid().ToString("N");
                var copied = catalog.Import(target, export.Bytes, export.FileName, export.ContentType, operation);
                AssertEqual(ChatArtifactKinds.HtmlWorkspace, copied.Kind, "a long project name still copies as an editable workspace");
                links.Change(target, LinkRequest(target, ChatResourceUri.CreateArtifactRevisionUri(target, copied), false),
                    chat => OpenDocumentJournal(paths, chat).Commit(chat, new ConversationCommit()));
                var loaded = OpenDocumentJournal(paths, target).Load(target.Id);
                AssertEqual(copied.Id, loaded.ActiveHtmlArtifactId, "copy survives restart");
                AssertTrue(copied.Id != first.Id, "independent logical identity");
                AssertTrue(loaded.HtmlWorkspace.DataSources.All(d => d.Binding.Policy == "exact" && DocumentArtifactStore.Owns(target, d.Binding.Resource)), "no original authority binding survives");
                var savedBinding = loaded.HtmlWorkspace.DataSources.Single().Binding;
                AssertEqual("records", savedBinding.View, "old transfer retains its saved view after restart");
                using (var plane = new ResourceDataPlaneService(executor.ResourceGateway))
                {
                    var opened = plane.Open(loaded, "workspace", savedBinding.Resource, savedBinding.View, savedBinding.ViewPath);
                    var batch = Newtonsoft.Json.Linq.JObject.Parse(Encoding.UTF8.GetString(
                        plane.Read(opened.LeaseId, 0, 500, System.Threading.CancellationToken.None)));
                    AssertEqual(12, (int)batch["rows"][0]["amount"], "saved records binding still reads transferred data");
                    plane.Close(loaded.Id, "workspace", opened.LeaseId);
                }
                var before = artifacts.List(ConversationMetadata.From(target)).Count;
                var rejected = false;
                try { catalog.Import(target, export.Bytes, export.FileName, export.ContentType, operation); } catch (InvalidOperationException) { rejected = true; }
                AssertTrue(rejected && artifacts.List(ConversationMetadata.From(target)).Count == before, "repeated transfer does not create a duplicate");
                var tools = OfficeToolCatalog.ForHost(adapter.HostName).Concat(executor.GetControllerTools()).ToList();
                var workspace = HtmlWorkspaceTargets.Workspace(artifacts, loaded, copied);
                var file = "HTML file: continued.css in " + workspace;
                const string css = "h1 { color: green; }";
                var continued = executor.ExecuteManual(Command("core.write", "target", file, "content", css),
                    tools, new AppSettings(), false, true, loaded);
                AssertTrue(continued.Success, "imported project can be continued through normal tools: " + continued.Message);
                var written = executor.ResourceGateway.ResolveIntentTarget(loaded, file, true).Reference;
                AssertEqual(css, executor.ResourceGateway.ReadWhole(loaded, written, "source").Result.Text,
                    "the copied project publishes the exact edit");
            });
        }
        private static void ArtifactTransferSavedOfficeData()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var paths = FixturePaths.Value;
                var artifacts = HtmlFixtureOwner(executor);
                var source = NewSession(adapter); executor.BindResourceAuthority(source);
                var links = new ArtifactWorkingSetService(artifacts, executor.ResourceMutations);
                var authority = executor.ResourceAuthority.Store; var blobs = executor.Payloads;
                var catalog = new ArtifactCatalogService(new DocumentAuthorityRegistry(paths), artifacts, links, authority, blobs);
                var first = catalog.Import(source, TransferFixture().Export(), "source.rna-html.zip", "application/zip", Guid.NewGuid().ToString("N"));
                links.Change(source, LinkRequest(source, ChatResourceUri.CreateArtifactRevisionUri(source, first), false),
                    chat => OpenDocumentJournal(paths, chat).Commit(chat, new ConversationCommit()));
                var scope = ResourceAuthorityScopeId.Document(new DocumentAuthorityId(source.DocumentAuthorityId));
                var exact = new ResourceRef(ResourceUri.Create("excel", source.DocumentAuthorityId, "range", "Sheet1", "A1:B2"), "saved-data-1");
                var data = "[{\"month\":\"May\",\"amount\":321}]";
                var payload = PayloadRef.FromBlob(blobs.StoreText(data, "application/json"));
                executor.ResourceAuthority.Revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, payload.Sha256, payload));
                executor.ResourceAuthority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "text", payload.Sha256, payload, ResourceCoverage.Whole()));
                var before = authority.Capture(scope);
                authority.Publish(ResourceAuthorityCommit.Create(scope, before.Generation, null,
                    new[] { new ResourceHeadChange(exact.Identity, null, ResourceHeadState.Known(exact, before.Generation + 1, "test")) }, AuthorityCommitReason.InitialObservation));
                executor.MutateLocalResources(source, "html.data.bind", new Dictionary<string, object>(), () => {
                    source.HtmlWorkspace.DataSources.Single().Binding = new HtmlWorkspaceDataBinding { Resource = new ResourceRef(exact.Identity.Uri), Policy = "head", View = "records", ViewPath = "$" };
                    return HtmlWorkspaceArtifactService.CaptureCurrent(source, "Saved Office data");
                });
                var current = source.Artifacts.Single(a => a.Id == source.ActiveHtmlArtifactId);
                var request = new ArtifactTransferRequest { ChatId = source.Id, DocumentId = source.DocumentAuthorityId,
                    ResourceUri = ChatResourceUri.CreateArtifactRevisionUri(source, current) };
                var exported = catalog.Export(source, request);
                AssertEqual(data, ArtifactTransferPackage.Import(exported.Bytes).Data.Single().Json, "head binding uses complete retained data without live Office reads");
                File.Delete(blobs.PathFor(payload.Sha256));
                RuntimeThrows<InvalidDataException>(() => catalog.Export(source, request));
            });
        }

        private static void ArtifactTransferRejectsInvalidPackage()
        {
            var fixture = TransferFixture();
            fixture.Files[0].Path = "../index.html";
            var rejected = false;
            try { fixture.Export(); } catch (InvalidDataException) { rejected = true; }
            AssertTrue(rejected, "unsafe path rejected");
            fixture = TransferFixture();
            var bytes = fixture.Export();
            using (var stream = new MemoryStream()) {
                stream.Write(bytes, 0, bytes.Length);
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, true)) zip.GetEntry("data/0.json").Delete();
                rejected = false;
                try { ArtifactTransferPackage.Import(stream.ToArray()); } catch (InvalidDataException) { rejected = true; }
                AssertTrue(rejected, "missing data cannot become a partial project");
            }
            fixture = TransferFixture(); fixture.Version = 2;
            rejected = false;
            try { fixture.Export(); } catch (InvalidDataException) { rejected = true; }
            AssertTrue(rejected, "unsupported version rejected");
        }
        private static void ArtifactTransferFiles()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var paths = FixturePaths.Value; var session = NewSession(adapter);
                session.DocumentAuthorityId = new DocumentAuthorityRegistry(paths).Resolve("excel", "files", Path.Combine(paths.Root, "files.xlsx")).Id;
                var artifacts = HtmlFixtureOwner(executor);
                var catalog = new ArtifactCatalogService(new DocumentAuthorityRegistry(paths), artifacts,
                    new ArtifactWorkingSetService(artifacts, executor.ResourceMutations), executor.ResourceAuthority.Store, executor.Payloads);
                foreach (var name in new[] { new string('m', 200) + ".md", new string('j', 200) + ".json", "raw.bin", "empty.bin" }) {
                    var binary = name.EndsWith(".bin");
                    var bytes = name == "empty.bin" ? new byte[0] : binary ? new byte[] { 0, 255, 3, 17 } : Encoding.UTF8.GetBytes(name.EndsWith(".md") ? "# Пример\n" : "{\"a\":1}");
                    var item = catalog.Import(session, bytes, name, "application/octet-stream", Guid.NewGuid().ToString("N"));
                    var exported = catalog.Export(session, new ArtifactTransferRequest { ChatId = session.Id, DocumentId = session.DocumentAuthorityId,
                        ResourceUri = ChatResourceUri.CreateArtifactRevisionUri(session, item) });
                    AssertTrue(bytes.SequenceEqual(exported.Bytes), "exact file bytes survive " + name);
                    AssertEqual(session.DocumentAuthorityId, ChatArtifactDto.From(new[] { item }).Single().DocumentId, "chat card keeps source document metadata");
                    AssertTrue(exported.FileName.Length <= 180 && exported.FileName.EndsWith(Path.GetExtension(name)), "bounded names preserve file extensions");
                    var found = executor.ResourceGateway.Find(session, item.Title, "document").Items.Single();
                    AssertEqual(!binary, found.Representations.Contains("text"), "discovery advertises retained text only for authored files");
                    if (!binary)
                    {
                        var actor = NewSession(adapter);
                        actor.DocumentAuthorityId = new DocumentAuthorityRegistry(paths).Resolve("excel", "reader", Path.Combine(paths.Root, "reader.xlsx")).Id;
                        var captured = catalog.Source(actor, session.DocumentAuthorityId);
                        AssertEqual(actor.Id, captured.Id, "viewer leases retain the addressed actor chat");
                        AssertEqual(session.DocumentAuthorityId, captured.DocumentAuthorityId, "reader pins the source document independently of the actor");
                        using (var plane = new ResourceDataPlaneService(executor.ResourceGateway))
                        {
                            var viewer = new ArtifactViewerService(executor.ResourceGateway);
                            var page = viewer.ReadPage(captured, ChatResourceUri.CreateArtifactRevisionUri(session, item), null, plane);
                            AssertEqual(Encoding.UTF8.GetString(bytes), ReadViewerBatch(plane, page), "closed document exact body uses the existing reader");
                        }
                        AssertEqual(Encoding.UTF8.GetString(bytes), executor.ResourceGateway.Read(session, new ResourceReadRequest {
                            Reference = ChatResourceUri.CreateArtifactRevision(session, item), Representation = "text", MaxChars = 1000 }).Result.Text,
                            "advertised text reads exact authored bytes");
                    }
                }
            });
        }

        private static void ArtifactTransferOriginalRepresentations()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                var paths = FixturePaths.Value;
                var artifacts = HtmlFixtureOwner(executor);
                var registry = new DocumentAuthorityRegistry(paths);
                var source = NewSession(adapter); executor.BindResourceAuthority(source);
                var target = NewSession(adapter);
                target.DocumentAuthorityId = registry.Resolve("excel", "copies", Path.Combine(paths.Root, "copies.xlsx")).Id;
                var links = new ArtifactWorkingSetService(artifacts, executor.ResourceMutations);
                var catalog = new ArtifactCatalogService(registry, artifacts, links, executor.ResourceAuthority.Store, executor.Payloads);
                var ingestion = new ChatResourceIngestionService(new AttachmentStore(paths), artifacts);
                var pdf = new PdfDocumentBuilder();
                pdf.AddPage(300, 300).AddText("Retained PDF attachment text", 12, new PdfPoint(20, 250), pdf.AddStandard14Font(Standard14Font.Helvetica));
                pdf.AddPage(300, 300);
                var mp3 = new byte[427]; mp3[0] = 0x49; mp3[1] = 0x44; mp3[2] = 0x33; mp3[3] = 4;
                mp3[10] = 0xff; mp3[11] = 0xfb; mp3[12] = 0x90;
                var cases = new Dictionary<string, byte[]> {
                    ["report.pdf"] = pdf.Build(),
                    ["recording.mp3"] = mp3,
                    ["unicode.txt"] = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Сохранённый текст")).ToArray(),
                    ["bounded.txt"] = Encoding.UTF8.GetBytes(new string('x', 1000050)),
                    ["report.docx"] = OfficeZip(new Dictionary<string, string> { ["word/document.xml"] =
                        "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>Retained Word text</w:t></w:r></w:p></w:body></w:document>" })
                };
                foreach (var fixture in cases)
                {
                    var draft = ingestion.Stage(ConversationMetadata.From(source), fixture.Key, fixture.Key.EndsWith(".txt") ? "text/plain" : "application/octet-stream", fixture.Value);
                    var message = new ChatMessage { Role = "user", Content = "Original", Attachments = ingestion.LoadDrafts(source, new[] { draft.Id }).ToList() };
                    source.Messages.Add(message); ingestion.CommitAndLink(source, message, source.Messages.Count - 1);
                    var original = artifacts.Read(ConversationMetadata.From(source), message.ResourceRefs.Single());
                    var exported = catalog.Export(source, new ArtifactTransferRequest { ChatId = source.Id, DocumentId = source.DocumentAuthorityId, ResourceUri = message.ResourceRefs.Single().Uri });
                    var copied = catalog.Import(target, exported.Bytes, exported.FileName, exported.ContentType, Guid.NewGuid().ToString("N"), exported.Origin);
                    links.Change(target, LinkRequest(target, ChatResourceUri.CreateArtifactRevisionUri(target, copied), false),
                        chat => OpenDocumentJournal(paths, chat).Commit(chat, new ConversationCommit()));
                    target = OpenDocumentJournal(paths, target).Load(target.Id);
                    AssertTrue(target.Artifacts.All(item => item.InlineText == null), "opening the chat does not hydrate original bytes as UTF-8");
                    var exact = ChatResourceUri.CreateArtifactRevision(target, copied);
                    var reopened = new ResourceJournal(paths);
                    var retainedArtifacts = new DocumentArtifactStore(reopened, reopened, new ChatBlobStore(paths));
                    var retained = retainedArtifacts.Read(ConversationMetadata.From(target), exact);
                    AssertTrue(copied.Id != original.Id, "copy has independent identity: " + fixture.Key);
                    AssertTrue(fixture.Value.SequenceEqual(retainedArtifacts.ExportBytes(target, exact)), "copy preserves original bytes: " + fixture.Key);
                    var expected = original.OriginalAttachment; var actual = retained.OriginalAttachment;
                    AssertEqual(expected.Kind, actual.Kind, "attachment kind survives copy and restart: " + fixture.Key);
                    AssertEqual(expected.ExtractedTextSha256, actual.ExtractedTextSha256, "extracted text survives copy: " + fixture.Key);
                    AssertEqual(expected.PageCount, actual.PageCount, "PDF page count survives copy");
                    AssertEqual(expected.TextTruncated, actual.TextTruncated, "bounded extraction retains truncation evidence");
                    var found = executor.ResourceGateway.Find(target, fixture.Key, "document").Items.Single();
                    if (actual.ExtractedTextSha256 != null)
                    {
                        AssertTrue(found.Representations.Contains("text"), "copy advertises extracted text");
                        var read = executor.ResourceGateway.Read(target, new ResourceReadRequest { Reference = exact, Representation = "text", MaxChars = 1000 });
                        AssertTrue(read.Result.Text.Length > 0, "extracted copy is readable after restart");
                    }
                    if (actual.Kind == "pdf" || actual.Kind == "audio")
                        AssertTrue(found.Representations.Contains("media"), "copy advertises supported media");
                    if (actual.Kind == "pdf")
                        AssertTrue(expected.PageTextLengths.SequenceEqual(actual.PageTextLengths) && !string.IsNullOrEmpty(actual.ExtractionWarning), "PDF page and scan evidence survives copy");
                    if (actual.TextTruncated) AssertTrue(!string.IsNullOrEmpty(actual.ExtractionWarning), "partial text has an explicit warning");
                }
            });
        }
    }
}
