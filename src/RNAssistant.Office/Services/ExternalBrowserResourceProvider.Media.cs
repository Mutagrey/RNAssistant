using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;

namespace RNAssistant.Office.Services
{
    internal sealed partial class ExternalBrowserResourceProvider
    {
        private ResourceReadSelection CaptureMedia(ChatSession session, ResourceReadRequest request,
            IBrowserReadSource source, BrowserPageHandle target, CancellationToken token)
        {
            ResourceReadCursor.RejectCursor(request);
            var native = source as IBrowserMediaSource;
            if (native == null || _authority?.Payloads == null)
                throw Error("This page has no qualified native screenshot provider.", "browser_media_unavailable");
            CheckDocument(session);
            var capture = native.ReadMediaAsync(target, token).GetAwaiter().GetResult();
            token.ThrowIfCancellationRequested();
            if (capture == null || !target.Matches(capture.Page) || source != _source() ||
                !source.TargetsFor(session.Id).Any(target.Matches) || !native.IsCaptureCurrent(capture))
                throw Error("The page or viewport changed during capture.", "browser_document_stale");
            CheckDocument(session);
            var selection = RetainMedia(session, target, capture);
            selection.Result.BrowserOrigin = BrowserObservationOrigin.ExplicitRead;
            selection.Result.Browser = new BrowserReadInfo { Region = capture.Region ?? "Viewport", ImageWidth = capture.Width, ImageHeight = capture.Height };
            return selection;
        }

        private ResourceReadSelection RetainMedia(ChatSession session, BrowserPageHandle target, BrowserMediaCapture capture,
            ResourceDescriptor composite = null)
        {
            if (!target.Matches(capture?.Page) || _authority?.Payloads == null)
                throw Error("The image does not belong to this Browser page.", "browser_capture_invalid");
            var png = capture.Png;
            if (!capture.PrivacyVerified || capture.Title == null || capture.Title.Length > MaximumName ||
                capture.CapturedUtc.Kind != DateTimeKind.Utc || capture.CapturedUtc == default(DateTime) ||
                capture.SourceAddress != SourceAddress(capture.SourceAddress) ||
                string.IsNullOrEmpty(capture.CaptureRevision) || capture.CaptureRevision.Length > 64 ||
                capture.CssWidth < 1 || capture.CssHeight < 1 || capture.CssWidth > 4096 || capture.CssHeight > 4096 ||
                capture.ViewportRevision < 1 || capture.ControlRevision < 1 ||
                !(capture.DeviceScale > 0 && capture.DeviceScale <= 8) || !(capture.Zoom > 0 && capture.Zoom <= 8) ||
                png == null || png.Length < 33 || png.Length > 4 * 1024 * 1024 ||
                !png.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
                !png.Skip(12).Take(4).SequenceEqual(new byte[] { 73, 72, 68, 82 }) ||
                capture.Width < 1 || capture.Height < 1 || capture.Width > 4096 || capture.Height > 4096 ||
                (long)capture.Width * capture.Height > 4 * 1024 * 1024 ||
                PngSize(png, 16) != capture.Width || PngSize(png, 20) != capture.Height)
                throw Error("Native screenshot bounds or privacy could not be verified.", "browser_capture_invalid");

            var media = PayloadRef.FromBlob(_authority.Payloads.StoreBytes(png, "image/png"));
            var exact = composite?.Reference ?? new ResourceRef(ResourceUri.Create("browser", session.Id, "observations",
                capture.CapturedUtc.Ticks.ToString("D19", CultureInfo.InvariantCulture), Guid.NewGuid().ToString("N")), media.Sha256);
            var scope = _authority.Scope(session, false);
            var text = "Untrusted captured page viewport. Historical pixels do not authorize current input.\nSource: " +
                capture.SourceAddress + "\nSize: " + capture.Width + " × " + capture.Height + " pixels; CSS viewport: " + capture.CssWidth + " × " + capture.CssHeight + ".";
            var dependency = new ResourceDependency(new ResourceRef(ResourceUri.Create("browser", target.ChatId, target.SessionId), capture.CaptureRevision),
                "media", ResourceCoverage.Whole(), "immutable-snapshot");
            var descriptor = composite;
            if (descriptor == null)
            {
                var body = PayloadRef.FromBlob(_authority.Payloads.StoreText(text, "text/plain; charset=utf-8"));
                _authority.Revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, media.Sha256, body,
                    dependencies: new[] { dependency }, createdUtc: capture.CapturedUtc));
                var metadata = PayloadRef.FromBlob(_authority.Payloads.StoreText(JsonConvert.SerializeObject(
                    new ObservationSource { Title = capture.Title, Url = capture.SourceAddress }), "application/json"));
                _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "browser-source", metadata.Sha256,
                    metadata, ResourceCoverage.Whole()));
                descriptor = ObservationDescriptor(exact, capture.CapturedUtc, capture.Title, capture.SourceAddress);
                descriptor.Kind = Kind;
                descriptor.ContentSha256 = media.Sha256;
                descriptor.Payload = body;
            }
            _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "media", media.Sha256, media, ResourceCoverage.Whole()));
            var binding = new BrowserMediaCapture { Page = capture.Page, CaptureRevision = capture.CaptureRevision,
                ViewportRevision = capture.ViewportRevision, ControlRevision = capture.ControlRevision, Zoom = capture.Zoom };
            var owner = PayloadRef.FromBlob(_authority.Payloads.StoreText(JsonConvert.SerializeObject(binding), "application/json"));
            _authority.Revisions.RegisterView(scope, new ResourceRevisionView(exact, "browser-media-source", owner.Sha256, owner, ResourceCoverage.Whole()));
            descriptor.Representations.Add("media");
            descriptor.Dependencies.Add(dependency);
            return MediaSelection(descriptor, media, "Image " + capture.Width + " × " + capture.Height +
                " pixels. Use point coordinates in this delivered image only.");
        }

        private ResourceReadSelection ReadRetainedMedia(ChatSession session, ResourceReadRequest request)
        {
            ResourceReadCursor.RejectCursor(request);
            var descriptor = DescribeObservation(session, request.Reference.Uri);
            descriptor.Dependencies.RemoveAll(item => item.Kind == "immutable-snapshot");
            if (request.Reference.IsExact && request.Reference.Revision != descriptor.Reference.Revision)
                throw Error("The exact media observation is unavailable.", "RESOURCE_SNAPSHOT_UNAVAILABLE");
            var payload = _authority.Revisions.GetView(_authority.Scope(session, false), descriptor.Reference, "media")?.Payload;
            if (payload == null) throw Error("This observation has no captured pixels.", "RESOURCE_VIEW_UNSUPPORTED");
            return MediaSelection(descriptor, payload);
        }

        private static ResourceReadSelection MediaSelection(ResourceDescriptor descriptor, PayloadRef media, string caption = null)
        {
            return new ResourceReadSelection { Result = new ResourceReadResult { Resource = descriptor,
                Representation = "media", MediaDescription = caption, Payload = media, ContentSha256 = media.Sha256, Complete = true, SourceComplete = false, Coverage = ResourceCoverage.Whole(),
                HydratedForNextModelStep = true, RawContentIncluded = false },
                ModelAttachments = new[] { new ChatAttachment { Kind = "image", ContentType = "image/png", ExactBrowserImage = true,
                    FileName = "browser-viewport.png", ContentSha256 = media.Sha256, ContentByteLength = media.ByteLength,
                    Size = media.ByteLength } }, ResourceRefs = new[] { descriptor.Reference.Copy() } };
        }

        internal bool IsMediaCurrent(ResourceEvidence evidence)
        {
            if (!evidence.BrowserOrigin.HasValue || evidence.View != "media" || _authority?.Payloads == null ||
                !(_source() is IBrowserMediaSource source)) return false;
            var binding = _authority.Revisions.GetView(evidence.ScopeId, evidence.Resource, "browser-media-source")?.Payload;
            if (binding == null || binding.ByteLength > 8192) return false;
            try
            {
                var capture = JsonConvert.DeserializeObject<BrowserMediaCapture>(_authority.Payloads.ReadText(binding.ToBlobReference()));
                return capture?.Page?.ChatId == evidence.ScopeId.Id && source.IsCaptureCurrent(capture);
            }
            catch (Exception error) when (error is JsonException || error is System.IO.IOException ||
                error is System.Security.Cryptography.CryptographicException || error is UnauthorizedAccessException) { return false; }
        }

        private static long PngSize(byte[] png, int offset)
        { return ((long)png[offset] << 24) | ((long)png[offset + 1] << 16) | ((long)png[offset + 2] << 8) | png[offset + 3]; }
    }
}
