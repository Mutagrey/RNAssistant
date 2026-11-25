using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Application.Contracts;
using RNAssistant.Office.Services;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        private sealed class UploadLease
        {
            internal string Root, ObjectId;
            internal long Bytes;
            internal string[] Paths;

            internal void Remove()
            {
                try
                {
                    foreach (var path in Paths ?? new string[0])
                        if (File.Exists(path)) File.Delete(path);
                    if (Root != null && Directory.Exists(Root)) Directory.Delete(Root);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private readonly List<UploadLease> _uploadLeases = new List<UploadLease>();

        private async Task<UploadLease> PrepareUploadAsync(string id, BrowserUploadFile[] files, CancellationToken token)
        {
            if (files == null || files.Length < 1 || files.Length > 8 ||
                _uploadLeases.Sum(lease => lease.Paths.Length) + files.Length > 16 ||
                _uploadLeases.Sum(lease => lease.Bytes) + files.Sum(file => (long)file.Bytes.Length) > BrowserCompletedDownload.MaximumBytes)
                throw new InvalidOperationException("This Browser document has used its upload file or byte limit.");
            var names = files.Select(file => ValidateUploadName(file.Name)).ToArray();
            if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
                throw new InvalidOperationException("The selected files have ambiguous names.");
            var manifest = files.Select((file, index) => new { name = names[index], mediaType = file.MediaType, size = file.Bytes.LongLength }).ToArray();
            var upload = new UploadLease {
                Root = Path.Combine(Path.GetTempPath(), "rna-browser-upload-" + Guid.NewGuid().ToString("N")),
                Bytes = files.Sum(file => (long)file.Bytes.Length) };
            try
            {
                await Task.Run(() => {
                    Directory.CreateDirectory(upload.Root);
                    upload.Paths = names.Select(name => Path.Combine(upload.Root, name)).ToArray();
                    for (var index = 0; index < files.Length; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        using (var stream = new FileStream(upload.Paths[index], FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            stream.Write(files[index].Bytes, 0, files[index].Bytes.Length);
                    }
                }, token);
                token.ThrowIfCancellationRequested();
                var element = await Protocol<Remote<object>>("Runtime.evaluate", new {
                    expression = "__rnaLocalBrowser.fileInput(" + JsonConvert.SerializeObject(id) + "," +
                        JsonConvert.SerializeObject(manifest) + ")", contextId = _world, returnByValue = false });
                if (element?.exceptionDetails != null || string.IsNullOrEmpty(element?.result?.objectId))
                    throw ExternalBrowserResourceProvider.Error("The observed file input no longer accepts the selected resources.",
                        "browser_upload_target_stale");
                upload.ObjectId = element.result.objectId;
                return upload;
            }
            catch
            {
                upload.Remove();
                await ReleaseUploadObjectAsync(upload);
                throw;
            }
        }

        private static string ValidateUploadName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 160 || name != name.Trim() ||
                name.EndsWith(".", StringComparison.Ordinal) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidOperationException("The exact upload resource does not have a usable file name.");
            var device = name.Split('.')[0].ToUpperInvariant();
            if (device == "CON" || device == "NUL" || device == "AUX" || device == "PRN" ||
                device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)) &&
                    char.IsDigit(device[3]))
                throw new InvalidOperationException("The upload resource has a reserved file name.");
            return name;
        }

        private async Task ReleaseUploadObjectAsync(UploadLease lease)
        {
            if (_closed || lease?.ObjectId == null) return;
            try { await Core.CallDevToolsProtocolMethodAsync("Runtime.releaseObject", JsonConvert.SerializeObject(new { objectId = lease.ObjectId })); }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException || error is InvalidOperationException) { }
        }
    }
}
