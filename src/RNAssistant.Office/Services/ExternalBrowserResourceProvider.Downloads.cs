using System;
using System.Globalization;
using Newtonsoft.Json;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;

namespace RNAssistant.Office.Services
{
    internal sealed partial class ExternalBrowserResourceProvider
    {
        internal Func<BrowserCompletedDownload, ResourceDescriptor> BindDownload(ChatSession session, BrowserPageHandle page)
        {
            if (_authority?.Payloads == null || page == null || Owner(session)?.Matches(page.OwnerScope) != true || page.ChatId != session.Id)
                throw Error("Browser download requires the exact conversation resource owner.", "browser_download_unavailable");
            var scope = _authority.Scope(session, false);
            return download => RetainDownload(scope, download);
        }

        private ResourceDescriptor RetainDownload(ResourceAuthorityScopeId scope, BrowserCompletedDownload download)
        {
            if (download == null || !Guid.TryParseExact(download.Id, "N", out _) || download.Bytes == null ||
                download.Bytes.Length > BrowserCompletedDownload.MaximumBytes || download.CompletedUtc.Kind != DateTimeKind.Utc || download.CompletedUtc == default(DateTime) ||
                string.IsNullOrWhiteSpace(download.FileName) || download.FileName.Length > MaximumName)
                throw Error("The renderer did not return a complete bounded download.", "browser_download_invalid");
            using (_authority.Payloads.AcquirePublicationActivity())
            {
                var payload = PayloadRef.FromBlob(_authority.Payloads.StoreBytes(download.Bytes, "application/octet-stream"));
                var exact = new ResourceRef(ResourceUri.Create("browser", scope.Id, "observations",
                    download.CompletedUtc.Ticks.ToString("D19", CultureInfo.InvariantCulture), download.Id), payload.Sha256);
                var text = "Completed Browser download: " + download.FileName + " (" + payload.ByteLength + " bytes).";
                var body = PayloadRef.FromBlob(_authority.Payloads.StoreText(text, "text/plain; charset=utf-8"));
                var metadata = PayloadRef.FromBlob(_authority.Payloads.StoreText(JsonConvert.SerializeObject(
                    new ObservationSource { Title = download.FileName, Url = "/", Download = true }), "application/json"));
                _authority.Revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, payload.Sha256, body, createdUtc: download.CompletedUtc));
                _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "text", body.Sha256, body, ResourceCoverage.Whole()));
                _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "download", payload.Sha256, payload, ResourceCoverage.Whole()));
                _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "browser-source", metadata.Sha256, metadata, ResourceCoverage.Whole()));

                for (var retry = 0; ; retry++)
                {
                    var snapshot = _authority.Store.CaptureAddressed(scope, new[] { exact.Identity });
                    var head = snapshot.GetHead(exact.Identity);
                    if (head?.Knowledge == HeadKnowledge.Known && head.Revision.Revision == exact.Revision) break;
                    if (head != null) throw new ResourceAuthorityConflictException("The Browser download identity already belongs to another result.");
                    try
                    {
                        _authority.Store.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                            new[] { new ResourceHeadChange(exact.Identity, null, ResourceHeadState.Known(exact, snapshot.Generation + 1)) },
                            AuthorityCommitReason.InitialObservation), includeAllHeads: false);
                        break;
                    }
                    catch (ResourceAuthorityConflictException) when (retry < 7)
                    { /* An unrelated publication can advance the conversation's generation. */ }
                }
                var descriptor = ObservationDescriptor(exact, download.CompletedUtc, download.FileName, "/");
                AddDownloadCapability(descriptor, payload);
                return descriptor;
            }
        }

        private static void AddDownloadCapability(ResourceDescriptor descriptor, PayloadRef payload)
        {
            descriptor.ContentSha256 = payload.Sha256;
            descriptor.ByteLength = payload.ByteLength;
            descriptor.MimeType = "application/octet-stream";
            descriptor.ViewCapabilities.Add(new ResourceViewCapability(ResourceRepresentations.Raw, maxPayloadBytes: BrowserCompletedDownload.MaximumBytes));
        }

        public byte[] ReadRawSource(ChatSession session, ResourceRef reference)
        {
            if (!IsObservation(session, reference?.Uri) || reference?.IsExact != true)
                throw Error("A retained Browser download target is required.", "RESOURCE_VIEW_UNAVAILABLE");
            var view = _authority.Revisions.GetView(_authority.Scope(session, false), reference, "download");
            if (view?.Payload == null || view.Payload.ByteLength > BrowserCompletedDownload.MaximumBytes)
                throw Error("The retained Browser download is unavailable.", "RESOURCE_VIEW_UNAVAILABLE");
            return _authority.Payloads.ReadBytes(view.Payload.ToBlobReference());
        }
    }
}
