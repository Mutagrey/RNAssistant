using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Models;
using RNAssistant.Office.Domains.Outlook;
using RNAssistant.Office.Services;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void OutlookArchiveIndexResumesExactPages()
        {
            WithTempPaths(paths =>
            {
                var index = new OutlookArchiveIndexService(paths, new ChatBlobStore(paths));
                var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var to = from.AddMonths(6);
                var pages = index.Open("outlook-mailbox:paging", from, to, false);
                var reads = 0;
                Func<OutlookArchiveScanBatch> next = () => new OutlookArchiveScanBatch {
                    SourceSignature = "paging", NextCursor = "0:" + (++reads), Complete = reads == 23,
                    Messages = new OutlookArchiveMail[0], Errors = new string[0] };
                index.Advance(pages, 1, default, next);
                AssertEqual(1, reads, "explicit caller bound wins");
                index.Advance(pages, null, default, next);
                AssertTrue(reads >= 21 && reads <= 23, "automatic paging honors the bounded extension");
                pages = index.Open("outlook-mailbox:paging", from, to, false);
                AssertEqual("0:" + reads, pages.Cursor, "last automatic page is durable");
                index.Advance(pages, null, default, next);
                AssertTrue(pages.Complete && reads == 23, "resume stops at completion without duplicate reads");

                const string mailbox = "outlook-mailbox:test";
                var manifest = index.Open(mailbox, from, to, true);
                index.Append(manifest, new OutlookArchiveScanBatch {
                    SourceSignature = "sources-a", NextCursor = "0:2", ExaminedItems = 1,
                    Messages = new[] { new OutlookArchiveMail { StoreId = "store-a", EntryId = "mail-1",
                    FolderPath = "\\Inbox", Subject = "Pump failure", Sender = "Ops",
                        ReceivedUtc = from.AddDays(1), Body = "Pump failed; repair approved.", AttachmentCount = 1,
                        InternetMessageId = "<pump@example.test>" } },
                    Errors = new string[0]
                });
                var resumed = new OutlookArchiveIndexService(paths, new ChatBlobStore(paths))
                    .Open(mailbox, from, to, true);
                AssertEqual("0:2", resumed.Cursor, "scan cursor survives restart");
                AssertEqual(1, resumed.Pages.Count, "exact page stored");
                var page = index.ReadPage(resumed, 0);
                AssertEqual("Pump failed; repair approved.", index.ReadBody(page[0]), "full body survives restart");
                AssertEqual(1, resumed.AttachmentCandidates, "unexamined attachment count retained");
                var mismatch = false;
                try { index.Append(resumed, new OutlookArchiveScanBatch { SourceSignature = "changed",
                    NextCursor = "0:3", Messages = new OutlookArchiveMail[0], Errors = new string[0] }); }
                catch (InvalidOperationException) { mismatch = true; }
                AssertTrue(mismatch, "changed source set cannot continue the checkpoint");
                var stale = index.Open(mailbox, from, to, true);
                index.Append(resumed, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    Complete = true, ExaminedItems = 2, Messages = new[] { new OutlookArchiveMail {
                        StoreId = "pst-a", EntryId = "copy-1", FolderPath = "\\Archive",
                        Subject = "Pump failure", Sender = "Ops", ReceivedUtc = from.AddDays(1),
                        Body = "Pump failed; repair approved.", InternetMessageId = "<pump@example.test>" } },
                    Errors = new[] { "Unreadable folder" } });
                var complete = index.Open(mailbox, from, to, true);
                AssertTrue(complete.Complete, "terminal checkpoint saved");
                AssertEqual(1, complete.Errors, "coverage error retained");
                AssertEqual(2, complete.IndexedMessages, "copies remain available as sources");
                AssertEqual(1, complete.UniqueMessages, "matching message id and body are deduplicated");
                var raced = false;
                try { index.Append(stale, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    NextCursor = "0:4", Messages = new OutlookArchiveMail[0], Errors = new string[0] }); }
                catch (InvalidOperationException) { raced = true; }
                AssertTrue(raced, "stale writer cannot replace a newer checkpoint");
                var maintenance = CasService(paths, new ChatStore(paths), new VbaJournalStore(paths),
                    () => StorageProtector.None);
                var audit = maintenance.Audit();
                AssertTrue(audit.CanGarbageCollect, "archive pointer can be scanned for CAS reachability: " +
                    string.Join("; ", audit.Issues.Select(issue => issue.Kind + ": " + issue.Message)));
                AssertTrue(maintenance.Collect().Completed, "CAS collection completes with archive index");
                AssertEqual("Pump failed; repair approved.", index.ReadBody(index.ReadPage(complete, 0)[0]),
                    "archive body survives CAS collection");
                var unexpected = Path.Combine(paths.ResourceAuthorityDirectory, "outlook-archive-cache",
                    AppDataPaths.SafeFileName(mailbox), "unexpected.ref.json.lock");
                File.WriteAllText(unexpected, string.Empty);
                AssertTrue(!maintenance.Audit().CanGarbageCollect,
                    "noncanonical archive-cache siblings still block CAS collection");
                File.Delete(unexpected);
                AssertTrue(!index.Open(mailbox, from, to, true, true).Complete,
                    "explicit refresh starts a new scan");
            });
        }

        private static void OutlookArchivePagesSearchAndRead()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Outlook");
                adapter.DocumentKeyValue = "outlook-mailbox:test";
                var session = NewSession(adapter);
                session.DocumentAuthorityId = RNAssistant.Core.Models.DocumentAuthorityId.Create().Id;
                var blobs = new ChatBlobStore(paths);
                var index = new OutlookArchiveIndexService(paths, blobs);
                var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var manifest = index.Open(adapter.DocumentKey, from, from.AddMonths(1), true);
                index.Append(manifest, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    Complete = true, ExaminedItems = 2,
                    Messages = new[] { new OutlookArchiveMail { StoreId = "store-a", EntryId = "mail-1",
                        FolderPath = "\\Inbox", Subject = "Pump failure", Sender = "Ops",
                        ReceivedUtc = from.AddDays(1), Body = "Repair was approved on Monday." } },
                    Errors = new string[0] });
                var provider = new LiveDocumentResourceProvider(adapter, blobs, index);
                var listed = provider.List(session, LiveDocumentResourceProvider.OutlookArchivePageKind, null, 20);
                AssertEqual(1, listed.Items.Count, "archive page discoverable");
                var read = provider.Read(session, new RNAssistant.Core.Models.ResourceReadRequest {
                    Reference = listed.Items[0].Reference, Representation = "text" });
                AssertContains(read.Result.Text, "Repair was approved", "full indexed body in resource");
                AssertContains(read.Result.Text, "attachmentContentsExamined", "coverage in resource");
                var search = provider.Search(session, "approved", LiveDocumentResourceProvider.OutlookArchivePageKind, 10, 200);
                AssertEqual(1, search.Matches.Count, "indexed body searched");
                AssertEqual(1, search.Scans.Count, "exact source accompanies match");
                var longManifest = index.Open(adapter.DocumentKey, from.AddMonths(1), from.AddMonths(2), true);
                index.Append(longManifest, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    Complete = true, ExaminedItems = 1,
                    Messages = new[] { new OutlookArchiveMail { StoreId = "store-a", EntryId = "mail-2",
                        FolderPath = "\\Sent", Subject = "Large report", Sender = "Ops",
                        ReceivedUtc = from.AddMonths(1).AddDays(1),
                        Body = new string('x', 710000) + " oil decision needle" } }, Errors = new string[0] });
                var longPage = provider.List(session, LiveDocumentResourceProvider.OutlookArchivePageKind, null, 20)
                    .Items.Single(item => item.Title.Contains("2026-02-01"));
                var longText = provider.Read(session, new RNAssistant.Core.Models.ResourceReadRequest {
                    Reference = longPage.Reference, Representation = "text" }).Result.Text;
                AssertContains(longText, "bodyTarget", "large body uses a separate exact target");
                var longTarget = "Outlook archive mail: 2026-02-01..2026-02-28 / mailbox+PST / page 1 / row 1";
                var longDescriptor = provider.ResolveOutlookArchiveMail(session, longTarget);
                string bodyCursor = null;
                string bodyTail = null;
                do
                {
                    var chunk = provider.Read(session, new RNAssistant.Core.Models.ResourceReadRequest {
                        Reference = longDescriptor.Reference, Representation = "text",
                        Cursor = bodyCursor, MaxChars = RNAssistant.Core.Models.ResourceReadRequest.MaximumCharacters }).Result;
                    bodyTail = chunk.Text;
                    bodyCursor = chunk.NextCursor;
                } while (bodyCursor != null);
                AssertContains(bodyTail, "oil decision needle", "complete large body read through continuation");
                var largeSearch = provider.Search(session, "oil decision needle",
                    LiveDocumentResourceProvider.OutlookArchivePageKind, 10, 200);
                AssertTrue(largeSearch.Matches.Any(item => item.Kind == LiveDocumentResourceProvider.OutlookArchiveMailKind),
                    "large body remains searchable");
            });
        }

        private static void OutlookArchiveAttachmentReadsExactContent()
        {
            var adapter = FakeOfficeAdapter.ForHost("Outlook");
            adapter.DocumentKeyValue = "outlook-mailbox:test";
            adapter.OutlookAttachmentBytes = OfficeZip(new Dictionary<string, string> {
                { "word/document.xml", "<w:document xmlns:w='w'><w:body><w:p><w:r><w:t>Oil pump decision</w:t></w:r></w:p></w:body></w:document>" }
            });
            WithTempExecutor(adapter, (executor, fake) =>
            {
                var session = NewSession(fake);
                executor.BindResourceAuthority(session);
                var index = new OutlookArchiveIndexService(FixturePaths.Value, executor.Payloads);
                var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var modified = from.AddDays(2);
                var manifest = index.Open(fake.DocumentKey, from, from.AddMonths(1), true);
                index.Append(manifest, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    Complete = true, Messages = new[] { new OutlookArchiveMail {
                        StoreId = "pst-a", EntryId = "mail-1", FolderPath = "\\Archive",
                        Subject = "Pump repair", Sender = "Ops", ReceivedUtc = from.AddDays(1),
                        LastModificationUtc = modified, AttachmentCount = 1, Body = "See report." } },
                    Errors = new string[0] });
                var gateway = executor.ResourceGateway;
                var digestTarget = "Outlook archive digest: 2026-01-01..2026-01-31 / mailbox+PST / page 1";
                var digest = gateway.Find(session, digestTarget, "document").Items.Single();
                AssertEqual(digestTarget, digest.Target, "digest can be discovered by exact semantic target");
                var page = gateway.List(session, "document", LiveDocumentResourceProvider.OutlookArchivePageKind,
                    null, 20).Items.Single();
                var pageJson = gateway.Read(session, new ResourceReadRequest {
                    Reference = page.Reference, Representation = "text", MaxChars = 32000 }).Result.Text;
                var target = (string)Newtonsoft.Json.Linq.JObject.Parse(pageJson)["messages"][0]["attachmentTargets"][0];
                var found = gateway.Find(session, target, "document");
                AssertEqual(1, found.Items.Count, "archive attachment target resolves exactly");
                AssertEqual(0, fake.ArchiveAttachmentReadCount, "discovery reads no attachment bytes");
                var text = gateway.Read(session, new ResourceReadRequest {
                    Reference = found.Items[0].Reference, Representation = "text" }).Result;
                AssertContains(text.Text, "Oil pump decision", "archived DOCX text extracted on demand");
                AssertEqual(target, ResourceGatewayService.IntentTarget(text.Resource),
                    "attachment target remains stable after filename capture");
                AssertEqual(1, fake.ArchiveAttachmentReadCount, "one exact archive attachment capture");
                AssertEqual("pst-a", fake.LastArchiveAttachmentRequest.StoreId, "PST source identity retained");
                AssertEqual(modified, fake.LastArchiveAttachmentRequest.ExpectedModificationUtc,
                    "indexed modification timestamp guards the live read");
                fake.OutlookAttachmentBytes = System.Text.Encoding.UTF8.GetBytes("changed");
                var historical = gateway.Read(session, new ResourceReadRequest {
                    Reference = text.Resource.Reference, Representation = "text" }).Result;
                AssertContains(historical.Text, "Oil pump decision", "exact historical attachment remains retained");
                AssertEqual(1, fake.ArchiveAttachmentReadCount, "exact historical read performs no Outlook IO");
            });
        }

        private static void OutlookArchiveDigestGroupsAndInvalidates()
        {
            WithTempPaths(paths =>
            {
                var adapter = FakeOfficeAdapter.ForHost("Outlook");
                adapter.DocumentKeyValue = "outlook-mailbox:test";
                var session = NewSession(adapter);
                session.DocumentAuthorityId = DocumentAuthorityId.Create().Id;
                var index = new OutlookArchiveIndexService(paths, new ChatBlobStore(paths));
                var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var manifest = index.Open(adapter.DocumentKey, from, from.AddMonths(1), true);
                index.Append(manifest, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    NextCursor = "0:3", Messages = new[] {
                        new OutlookArchiveMail { StoreId = "store-a", EntryId = "m1", Subject = "Pump issue",
                            Sender = "Ops", ConversationId = "thread-a", ReceivedUtc = from.AddDays(1),
                            Body = "Pump stopped." },
                        new OutlookArchiveMail { StoreId = "store-a", EntryId = "m2", Subject = "Re: Pump issue",
                            Sender = "Engineering", ConversationId = "thread-a", ReceivedUtc = from.AddDays(2),
                            Body = "Repair approved." } }, Errors = new string[0] });
                var provider = new LiveDocumentResourceProvider(adapter, new ChatBlobStore(paths), index);
                var before = provider.List(session, LiveDocumentResourceProvider.OutlookArchiveDigestKind,
                    null, 20).Items.Single();
                var beforeText = provider.Read(session, new ResourceReadRequest {
                    Reference = before.Reference, Representation = "text", MaxChars = 32000 }).Result.Text;
                var beforeJson = Newtonsoft.Json.Linq.JObject.Parse(beforeText);
                AssertEqual(1, (int)beforeJson["groupCount"], "one conversation grouped before resume");
                AssertEqual(2, (int)beforeJson["groups"][0]["messageCount"],
                    "conversation groups both indexed messages");
                AssertContains(beforeText, "Repair approved", "digest samples include a decision clue");
                AssertEqual(2, (int)beforeJson["groups"][0]["sampleMessages"].Count(),
                    "sample rows preserve distinct page/row citations");
                index.Append(manifest, new OutlookArchiveScanBatch { SourceSignature = "sources-a",
                    Complete = true, Messages = Enumerable.Range(0, 50).Select(number =>
                        new OutlookArchiveMail { StoreId = "store-a", EntryId = "m" + (number + 3),
                            Subject = "Production review " + number, Sender = "Ops",
                            ReceivedUtc = from.AddDays(3).AddMinutes(number), Body = "New issue." }).ToArray(),
                    Errors = new string[0] });
                var afterText = provider.Read(session, new ResourceReadRequest {
                    Reference = before.Reference, Representation = "text", MaxChars = 32000 }).Result.Text;
                var afterJson = Newtonsoft.Json.Linq.JObject.Parse(afterText);
                AssertEqual(51, (int)afterJson["groupCount"], "digest cache invalidates after checkpoint advance");
                AssertEqual(2, (int)afterJson["digestPageCount"], "digest spans bounded pages");
                AssertEqual("Outlook archive digest: 2026-01-01..2026-01-31 / mailbox+PST / page 2",
                    (string)afterJson["nextPageTarget"], "digest exposes exact continuation target");
                AssertEqual(2, provider.List(session, LiveDocumentResourceProvider.OutlookArchiveDigestKind,
                    null, 20).Items.Count, "all digest pages discoverable");
                AssertEqual("subject+sender (approximate)",
                    (string)afterJson["groups"][1]["groupBasis"], "fallback grouping is labeled approximate");
                var target = "Outlook archive digest: " + before.Title;
                AssertEqual(before.Reference.Uri, provider.ResolveOutlookArchiveDigest(session, target).Reference.Uri,
                    "digest has an exact semantic target");
            });
        }
    }
}
