using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using RNAssistant.Application.Contracts;
using RNAssistant.Office.Services;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        private sealed class CaptureStream : MemoryStream
        {
            public override void Write(byte[] buffer, int offset, int count)
            { if (Position + count > 4 * 1024 * 1024) throw new IOException("Browser capture exceeds 4 MiB."); base.Write(buffer, offset, count); }
            public override void SetLength(long value)
            { if (value > 4 * 1024 * 1024) throw new IOException("Browser capture exceeds 4 MiB."); base.SetLength(value); }
        }
        private sealed class Snapshot { public SnapshotDocument[] documents { get; set; } }
        private sealed class SnapshotDocument { public SnapshotNodes nodes { get; set; } }
        private sealed class SnapshotNodes { public SparseValues shadowRootType { get; set; } }
        private sealed class SparseValues { public int[] index { get; set; } }
        private async Task RequireInspectableTree()
        {
            var json = await Core.CallDevToolsProtocolMethodAsync("DOMSnapshot.captureSnapshot", "{\"computedStyles\":[]}");
            if (json.Length > 4 * 1024 * 1024) throw new InvalidOperationException("The native DOM snapshot exceeds privacy inspection bounds.");
            var snapshot = Newtonsoft.Json.JsonConvert.DeserializeObject<Snapshot>(json);
            if (snapshot?.documents == null || snapshot.documents.Length != 1 || snapshot.documents[0].nodes?.shadowRootType?.index?.Length > 0)
                throw new InvalidOperationException("The page contains a shadow or embedded tree; media capture is refused.");
        }
        private sealed class CssBox
        {
            public double x { get; set; }
            public double y { get; set; }
            public double width { get; set; }
            public double height { get; set; }

            internal bool Matches(CssBox other) => other != null && x == other.x && y == other.y && width == other.width && height == other.height;
            internal Rectangle Pixels(double scaleX, double scaleY, Rectangle bounds, int padding = 0) => Rectangle.Intersect(bounds,
                Rectangle.FromLTRB((int)Math.Floor(x * scaleX) - padding, (int)Math.Floor(y * scaleY) - padding,
                    (int)Math.Ceiling((x + width) * scaleX) + padding, (int)Math.Ceiling((y + height) * scaleY) + padding));
        }

        private sealed class PrivacyView
        {
            public bool safe { get; set; }
            public double width { get; set; }
            public double height { get; set; }
            public double scale { get; set; }
            public long epoch { get; set; }
            public CssBox crop { get; set; }
            public CssBox[] masks { get; set; }
        }

        internal BrowserMediaCapture ActiveMediaCapture => _mediaCapture != null && State.ViewportRevision == _mediaCapture.ViewportRevision &&
            State.ControlRevision == _mediaCapture.ControlRevision && Controller?.ZoomFactor == _mediaCapture.Zoom && Handle.Matches(_mediaCapture.Page)
            ? _mediaCapture : null;

        private async Task VerifyVisualTargetsAsync(BrowserMediaCapture evidence, BrowserInputPoint[] points, CancellationToken token)
        {
            var current = await ReadMediaAsync(token, evidence.Region, register: false);
            if (!evidence.Page.Matches(current.Page) || evidence.ViewportRevision != current.ViewportRevision ||
                evidence.ControlRevision != current.ControlRevision || evidence.CssX != current.CssX || evidence.CssY != current.CssY ||
                evidence.Width != current.Width || evidence.Height != current.Height || evidence.CssCaptureWidth != current.CssCaptureWidth ||
                evidence.CssCaptureHeight != current.CssCaptureHeight)
                throw new InvalidOperationException("The Browser image coordinate space changed.");
            using (var originalBytes = new MemoryStream(evidence.Png, false))
            using (var currentBytes = new MemoryStream(current.Png, false))
            using (var original = new Bitmap(originalBytes))
            using (var fresh = new Bitmap(currentBytes))
            {
                foreach (var point in points)
                {
                    var x = (int)point.X;
                    var y = (int)point.Y;
                    for (var row = Math.Max(0, y - 4); row <= Math.Min(fresh.Height - 1, y + 4); row++)
                        for (var column = Math.Max(0, x - 4); column <= Math.Min(fresh.Width - 1, x + 4); column++)
                            if (original.GetPixel(column, row).ToArgb() != fresh.GetPixel(column, row).ToArgb())
                                throw new InvalidOperationException("The visual target changed. Inspect the page before choosing its coordinates.");
                }
            }
        }

        internal async Task<BrowserMediaCapture> ReadMediaAsync(CancellationToken token, string region = null, bool register = true)
        {
            if (!Ready || !HasUnobstructedViewport) throw new InvalidOperationException("Only the unobstructed native page viewport can be captured.");
            Content.Validate(); token.ThrowIfCancellationRequested();
            var handle = Handle; var viewport = State.ViewportRevision; var control = State.ControlRevision; var zoom = Controller.ZoomFactor;
            await Evaluate<bool>("__rnaActionView.hide();if(globalThis.__rnaVisualHide)__rnaVisualHide();true");
            var privacy = await InvokeAutomation<PrivacyView>("privacy", region);
            if (privacy?.safe != true || privacy.crop == null || privacy.masks == null)
                throw new InvalidOperationException("Browser media is unavailable for this viewport or privacy boundary.");
            if (privacy.width * privacy.scale > 4096 || privacy.height * privacy.scale > 4096 || privacy.width * privacy.height * privacy.scale * privacy.scale > 4 * 1024 * 1024)
                throw new InvalidOperationException("The viewport exceeds capture bounds and bounded native clipping is unavailable.");
            await RequireInspectableTree();
            byte[] png;
            using (var stream = new CaptureStream()) { await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream); png = stream.ToArray(); }
            token.ThrowIfCancellationRequested();
            await RequireInspectableTree();
            var after = await InvokeAutomation<PrivacyView>("privacy", region);
            if (after?.safe != true || !Handle.Matches(handle) || viewport != State.ViewportRevision || control != State.ControlRevision || zoom != Controller.ZoomFactor ||
                after.epoch != privacy.epoch || after.width != privacy.width || after.height != privacy.height || after.scale != privacy.scale ||
                !privacy.crop.Matches(after.crop) || after.masks?.Length != privacy.masks.Length ||
                !privacy.masks.Select((box, index) => box.Matches(after.masks[index])).All(match => match) || !HasUnobstructedViewport)
                throw new InvalidOperationException("The exact native viewport changed during capture.");
            if (png.Length > 4 * 1024 * 1024) throw new InvalidOperationException("Browser capture exceeds 4 MiB.");
            Rectangle crop;
            double scaleX, scaleY;
            using (var stream = new MemoryStream(png, false))
            using (var image = new Bitmap(stream))
            {
                var bounds = new Rectangle(0, 0, image.Width, image.Height);
                if (bounds.Width < 1 || bounds.Height < 1 || bounds.Width > 4096 || bounds.Height > 4096 ||
                    (long)bounds.Width * bounds.Height > 4 * 1024 * 1024 || Math.Abs(bounds.Width - privacy.width * privacy.scale) > 2 ||
                    Math.Abs(bounds.Height - privacy.height * privacy.scale) > 2)
                    throw new InvalidOperationException("Browser pixels do not match the observed viewport.");
                scaleX = bounds.Width / privacy.width;
                scaleY = bounds.Height / privacy.height;
                crop = privacy.crop.Pixels(scaleX, scaleY, bounds);
                if (crop.Width < 1 || crop.Height < 1) throw new InvalidOperationException("The Browser region is outside the visible viewport.");
                if (crop != bounds || privacy.masks.Length > 0)
                {
                    using (var output = new Bitmap(crop.Width, crop.Height))
                    using (var graphics = Graphics.FromImage(output))
                    using (var encoded = new CaptureStream())
                    {
                        graphics.DrawImage(image, new Rectangle(0, 0, crop.Width, crop.Height), crop, GraphicsUnit.Pixel);
                        foreach (var mask in privacy.masks)
                        {
                            var rectangle = mask.Pixels(scaleX, scaleY, crop, padding: 8);
                            rectangle.Offset(-crop.X, -crop.Y);
                            if (rectangle.Width > 0 && rectangle.Height > 0) graphics.FillRectangle(Brushes.DimGray, rectangle);
                        }
                        output.Save(encoded, System.Drawing.Imaging.ImageFormat.Png);
                        png = encoded.ToArray();
                    }
                }
            }
            var revision = Guid.NewGuid().ToString("N");
            if (register && !await InvokeAutomation<bool>("captureMedia", revision, after.epoch, region))
                throw new InvalidOperationException("The viewport changed before media admission.");
            var capture = new BrowserMediaCapture { CaptureRevision = revision, Page = handle, Png = png, CapturedUtc = DateTime.UtcNow, Title = State.Title,
                SourceAddress = ExternalBrowserResourceProvider.SourceAddress(State.Url), Width = crop.Width, Height = crop.Height,
                CssWidth = (int)privacy.width, CssHeight = (int)privacy.height,
                Region = region, CssX = crop.X / scaleX, CssY = crop.Y / scaleY,
                CssCaptureWidth = crop.Width / scaleX, CssCaptureHeight = crop.Height / scaleY,
                ViewportRevision = viewport, ControlRevision = control, DeviceScale = privacy.scale, Zoom = zoom, PrivacyVerified = true };
            if (register) _mediaCapture = capture;
            return capture;
        }
    }
}
