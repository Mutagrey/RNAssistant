using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        private sealed class PageDownload
        {
            internal BrowserPageHandle Owner;
            internal string Id, Directory, Path, Name;
            internal DateTime StartByUtc;
            internal BrowserDownloadState State;
            internal CoreWebView2DownloadOperation Operation;
            internal Func<BrowserCompletedDownload, ResourceDescriptor> Publish;
            internal Task Publication;
            internal ResourceDescriptor Completed;
        }

        private PageDownload _download;

        private PageDownload PrepareDownload(Func<BrowserCompletedDownload, ResourceDescriptor> publish)
        {
            if (_download?.State == BrowserDownloadState.InProgress)
                throw new InvalidOperationException("A Browser download is already in progress.");
            return new PageDownload { Owner = Handle, Id = Guid.NewGuid().ToString("N"),
                State = BrowserDownloadState.Waiting, Publish = publish ?? throw new InvalidOperationException("Browser download has no resource owner.") };
        }

        private void OnDownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs args)
        {
            if (_closed) { args.Cancel = true; return; }
            var operation = args.DownloadOperation;
            var uri = operation.Uri ?? string.Empty;
            var allowed = Content.TryMember(uri, out _) || uri.StartsWith("blob:" + Content.Origin + "/", StringComparison.Ordinal) ||
                Content.Plugin != null && uri.StartsWith(Content.Origin + "/.result/download/", StringComparison.Ordinal);
            if (!AgentOwnsInput) { args.Cancel = !allowed; return; }
            args.Cancel = true;
            var pending = _download;
            if (!allowed || pending == null || pending.State != BrowserDownloadState.Waiting ||
                !pending.Owner.Matches(Handle) || DateTime.UtcNow > pending.StartByUtc ||
                operation.TotalBytesToReceive > BrowserCompletedDownload.MaximumBytes) return;
            try
            {
                pending.Name = System.IO.Path.GetFileName(args.ResultFilePath ?? string.Empty);
                if (string.IsNullOrWhiteSpace(pending.Name) || pending.Name.Length > 160) pending.Name = "browser-download";
                pending.Directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rna-browser-" + pending.Id);
                Directory.CreateDirectory(pending.Directory);
                pending.Path = System.IO.Path.Combine(pending.Directory, "content");
                args.ResultFilePath = pending.Path;
                args.Handled = true;
                pending.Operation = operation;
                pending.State = BrowserDownloadState.InProgress;
                operation.BytesReceivedChanged += (ignored, change) => {
                    if (pending.State == BrowserDownloadState.InProgress && pending.Publication == null && operation.BytesReceived > BrowserCompletedDownload.MaximumBytes)
                        operation.Cancel();
                };
                operation.StateChanged += (ignored, change) => UpdateDownloadCompletion(pending);
                args.Cancel = false;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                pending.State = BrowserDownloadState.Failed;
                RemoveDownloadFile(pending);
            }
        }

        private void UpdateDownloadCompletion(PageDownload pending)
        {
            if (pending.State != BrowserDownloadState.InProgress || pending.Publication != null) return;
            var state = pending.Operation.State;
            if (state == CoreWebView2DownloadState.InProgress) return;
            if (state == CoreWebView2DownloadState.Completed && pending.Owner.Matches(Handle))
                pending.Publication = PublishDownloadAsync(pending, DateTime.UtcNow);
            else
            {
                pending.State = BrowserDownloadState.Failed;
                RemoveDownloadFile(pending);
            }
        }

        private static async Task PublishDownloadAsync(PageDownload pending, DateTime completedUtc)
        {
            try
            {
                // The file is complete and bound to its original page. The resource owner
                // publishes independently of further reads and of the native page lifetime.
                pending.Completed = await Task.Run(() => pending.Publish(new BrowserCompletedDownload {
                    Id = pending.Id, CompletedUtc = completedUtc, FileName = pending.Name, Bytes = ReadCompletedDownload(pending.Path) }));
                pending.State = BrowserDownloadState.Completed;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is InvalidOperationException || error is ArgumentException || error is CryptographicException)
            { pending.State = BrowserDownloadState.Failed; }
            finally { RemoveDownloadFile(pending); }
        }

        private static byte[] ReadCompletedDownload(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The Browser download path changed.");
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length > BrowserCompletedDownload.MaximumBytes) throw new IOException("The Browser download exceeds its byte limit.");
                using (var reader = new BinaryReader(input))
                {
                    var length = (int)input.Length;
                    var bytes = reader.ReadBytes(length);
                    if (bytes.Length != length) throw new IOException("The completed Browser download was truncated.");
                    return bytes;
                }
            }
        }

        private static void RemoveDownloadFile(PageDownload pending)
        {
            try
            {
                if (pending.Path != null && File.Exists(pending.Path)) File.Delete(pending.Path);
                if (pending.Directory != null && Directory.Exists(pending.Directory)) Directory.Delete(pending.Directory);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private Task StopDownload()
        {
            var pending = _download;
            if (pending == null) return Task.CompletedTask;
            try
            {
                UpdateDownloadCompletion(pending);
                if (pending.State == BrowserDownloadState.InProgress && pending.Publication == null)
                {
                    pending.State = BrowserDownloadState.Failed;
                    pending.Operation.Cancel();
                }
            }
            catch (Exception error) when (error is COMException || error is InvalidOperationException)
            { pending.State = BrowserDownloadState.Failed; }
            finally
            {
                _download = null;
                if (pending.Publication == null) RemoveDownloadFile(pending);
            }
            return pending.Publication ?? Task.CompletedTask;
        }

        private void ObserveDownload(BrowserInspection inspection)
        {
            var pending = _download;
            if (pending == null || !pending.Owner.Matches(Handle)) return;
            if (pending.State == BrowserDownloadState.Waiting && DateTime.UtcNow > pending.StartByUtc)
                pending.State = BrowserDownloadState.Failed;
            inspection.Info.Download = new BrowserDownloadInfo { State = pending.State, FileName = pending.Name };
            inspection.Download = pending.Completed;
        }

        private static async Task<BrowserActionResult> VerifyDownloadAsync(PageDownload pending, CancellationToken token)
        {
            while (pending.State == BrowserDownloadState.Waiting && DateTime.UtcNow < pending.StartByUtc)
                await Task.Delay(25, token);
            if (pending.State == BrowserDownloadState.Completed)
                return new BrowserActionResult { Effect = BrowserActionEffect.VerifiedChange, Code = "browser_download_completed" };
            if (pending.State == BrowserDownloadState.InProgress)
                return new BrowserActionResult { Effect = BrowserActionEffect.ObservedAfterInput, Code = "browser_download_in_progress" };
            return new BrowserActionResult { Effect = BrowserActionEffect.ObservedAfterInput, Code = "postcondition_not_met" };
        }
    }
}
