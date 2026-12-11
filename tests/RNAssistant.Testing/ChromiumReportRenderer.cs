using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Services;

namespace RNAssistant.Harness
{
    internal sealed class ChromiumPreviewRequest
    {
        [JsonProperty(Required = Required.Always)] public string BrowserTabId { get; set; }
        [JsonProperty(Required = Required.Always)] public string SessionId { get; set; }
        [JsonProperty(Required = Required.Always)] public long DocumentGeneration { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public int? Wheel { get; set; }
    }

    // The visible surface and agent interact with the same isolated Chromium page.
    // Only LocalBrowserPageRuntime resolves owners, revisions and navigation.
    internal sealed class ChromiumReportRenderer : IBrowserRenderer, IBrowserInspectionSource
    {
        private readonly Func<BrowserTargetDescriptor, CancellationToken, BrowserContentSession> _open;
        private readonly ConcurrentDictionary<string, Page> _pages = new ConcurrentDictionary<string, Page>();
        private readonly SemaphoreSlim _updates = new SemaphoreSlim(1);
        private readonly Action<string> _reportPageError;
        private bool _disposed;
        internal Func<BrowserCommandPayload, CancellationToken, Task<BrowserPageStateDto>> Navigate { get; set; }
        public event Action<BrowserPageStateDto> Changed { add { } remove { } }

        internal ChromiumReportRenderer(Func<BrowserTargetDescriptor, CancellationToken, BrowserContentSession> open,
            Action<string> reportPageError)
        {
            _open = open;
            _reportPageError = reportPageError;
        }

        private static Process StartWorker()
        {
            var start = new ProcessStartInfo("node") {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
            };
            start.ArgumentList.Add(Path.GetFullPath("tests/web/chromium-renderer.js"));
            return Process.Start(start);
        }

        internal static async Task CheckAvailableAsync()
        {
            // Opening and closing an empty worker exercises the same launch, CDP and Playwright
            // configuration as the first project, before the model can spend a request.
            using (var worker = StartWorker())
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
            {
                worker.StandardInput.Close();
                try { await worker.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException)
                {
                    if (!worker.HasExited) worker.Kill(true);
                    throw new TimeoutException("Chromium preview startup timed out.");
                }
                if (worker.ExitCode != 0)
                    throw new InvalidOperationException("Cannot start the Chromium preview. Check the repository root, Node, Playwright and browser path.");
            }
        }

        private sealed class Page : IDisposable
        {
            internal readonly BrowserPageHandle Handle;
            internal readonly BrowserContentSession Content;
            internal readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
            internal BrowserObservation Read;
            internal string Prepared;
            internal BrowserCommandKind? PreparedCommand;
            internal DateTime PreparedAt;
            internal long ControlRevision;
            internal bool Blocked;
            private readonly Action<string> _reportPageError;
            internal bool Visible;
            internal bool Manual;
            internal int Width, Height;
            private Process _worker;

            internal Page(BrowserPageStateDto state, BrowserContentSession content, Action<string> reportPageError)
            {
                Content = content;
                _reportPageError = reportPageError;
                Manual = state.ManualControl;
                ControlRevision = state.ControlRevision;
                state.Target.ContentRevision = content.Target.ContentRevision;
                Handle = new BrowserPageHandle(state.OwnerScope.ChatId, state.SessionId, state.DocumentGeneration,
                    state.Title, false, state.BrowserTabId, state.OwnerScope, state.Target.ContentRevision, state.Target.SavedVersionId);
            }

            internal async Task OpenAsync(CancellationToken token)
            {
                var members = new Dictionary<string, object>();
                long total = 0;
                foreach (var member in Content.Members)
                {
                    using (var stream = Content.Open(member, token))
                    using (var bytes = new MemoryStream())
                    {
                        var buffer = new byte[65536];
                        int count;
                        while ((count = await stream.ReadAsync(buffer, token)) > 0)
                        {
                            total += count;
                            if (total > 32 * 1024 * 1024) throw new InvalidOperationException("Preview exceeds 32 MiB.");
                            bytes.Write(buffer, 0, count);
                        }
                        var headers = BrowserNetworkPolicy.Headers(PluginStore.Mime(member))
                            .Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(line => line.Split(new[] { ':' }, 2))
                            .ToDictionary(pair => pair[0], pair => pair[1].Trim());
                        members.Add(Content.Url(member), new {
                            headers, body = Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length)
                        });
                    }
                }
                _worker = StartWorker();
                await Send(new { method = "open", entry = Content.Url(Content.EntryPath), members }, token);
            }

            internal async Task<JToken> Send(object command, CancellationToken token)
            {
                if (_worker == null) throw new InvalidOperationException("Chromium session closed. Reload the page.");
                string line;
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(20));
                    try
                    {
                        await _worker.StandardInput.WriteLineAsync(JsonConvert.SerializeObject(command).AsMemory(), deadline.Token);
                        line = await _worker.StandardOutput.ReadLineAsync(deadline.Token);
                        if (line == null) throw new EndOfStreamException("Chromium renderer exited.");
                    }
                    catch
                    {
                        // A late reply on this pipe must never satisfy the next command.
                        StopWorker();
                        throw;
                    }
                }
                var reply = JObject.Parse(line);
                if (reply["pageError"] != null) _reportPageError((string)reply["pageError"]);
                if (reply["refusal"] != null) throw ExternalBrowserResourceProvider.Error((string)reply["error"], (string)reply["refusal"]);
                if (reply["error"] != null) throw new InvalidOperationException((string)reply["error"]);
                return reply["value"];
            }

            internal void Invalidate() { Read = null; Prepared = null; PreparedCommand = null; }

            internal void RequireControl()
            {
                if (Blocked) throw ExternalBrowserResourceProvider.Error("The previous Browser effect is unknown.", "browser_effect_unknown");
                if (Manual) throw ExternalBrowserResourceProvider.Error("The user controls this page.", "browser_user_control");
                if (!Visible) throw ExternalBrowserResourceProvider.Error("The Browser page is hidden or covered.", "browser_page_unavailable");
            }

            internal void RequirePreparation(string id, bool navigation)
            {
                RequireControl();
                if (string.IsNullOrEmpty(id) || id != Prepared || navigation != PreparedCommand.HasValue ||
                    DateTime.UtcNow - PreparedAt > TimeSpan.FromSeconds(10))
                    throw new InvalidOperationException("Stale preparation.");
            }

            internal async Task Resize(int width, int height, CancellationToken token)
            {
                Invalidate();
                await Send(new { method = "resize", width, height }, token);
                Width = width;
                Height = height;
            }

            private void StopWorker()
            {
                var worker = _worker;
                _worker = null;
                if (worker == null) return;
                using (worker)
                {
                    worker.StandardInput.Close();
                    if (!worker.WaitForExit(3000)) worker.Kill(true);
                }
            }

            public void Dispose()
            {
                Invalidate();
                try { StopWorker(); }
                // The Browser runtime owns the transient chat document for the tab lifetime.
                finally { if (Content.Target.Kind != BrowserTargetKind.InlineHtml) Content.Dispose(); }
            }
        }

        private async Task CloseAsync(string tab)
        {
            Page page;
            if (!_pages.TryRemove(tab, out page)) return;
            await page.Gate.WaitAsync();
            try { page.Dispose(); }
            finally { page.Gate.Release(); }
        }

        public async Task<BrowserPageStateDto> UpdateAsync(BrowserCommandPayload command, BrowserPageStateDto state, CancellationToken token)
        {
            await _updates.WaitAsync(token);
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(ChromiumReportRenderer));
                string tab = state.BrowserTabId;
                Page previous = null;
                Page page;
                if (_pages.TryGetValue(tab, out page) && (state.Status == BrowserPageStatus.Closed ||
                    page.Handle.SessionId != state.SessionId || page.Handle.DocumentGeneration != state.DocumentGeneration ||
                    !page.Handle.OwnerScope.Matches(state.OwnerScope)))
                {
                    if (page.Handle.SessionId == state.SessionId) previous = page;
                    await CloseAsync(tab);
                    page = null;
                }
                if (!state.Attached || state.Status == BrowserPageStatus.Closed) return state;
                if (page == null)
                {
                    if (state.Status != BrowserPageStatus.Starting && state.Status != BrowserPageStatus.Ready) return state;
                    BrowserContentSession content;
                    if (state.Target.Kind == BrowserTargetKind.InlineHtml && command.TransientContent != null)
                        content = command.TransientContent;
                    else if (state.Target.Kind == BrowserTargetKind.WorkspaceHtmlProject)
                        content = _open(state.Target, token);
                    else
                        throw new NotSupportedException("Этот стенд открывает HTML из чата и проекты Workspace.");
                    page = new Page(state, content, _reportPageError);
                    try
                    {
                        await page.OpenAsync(token);
                        // Reload keeps the Dock attachment but replaces the document and worker.
                        if (previous != null)
                        {
                            page.Visible = previous.Visible;
                            if (previous.Width > 0) await page.Resize(previous.Width, previous.Height, token);
                        }
                    }
                    catch { page.Dispose(); throw; }
                    _pages[tab] = page;
                }
                await page.Gate.WaitAsync(token);
                try
                {
                    if (command.Action == BrowserCommandKind.TakeControl || command.Action == BrowserCommandKind.ResumeAgent)
                    {
                        page.Invalidate();
                        page.Manual = command.Action == BrowserCommandKind.TakeControl;
                        state.ControlRevision++;
                    }
                    if (command.Bounds != null)
                    {
                        if (page.Visible != command.Bounds.Unobstructed) page.Invalidate();
                        page.Visible = command.Bounds.Unobstructed;
                        // All observing windows share one document. Pin its layout at first
                        // attachment so resizing a second window cannot stale an agent read.
                        if (page.Visible && page.Width == 0)
                        {
                            var width = Math.Clamp((int)command.Bounds.Width, 1, 4096);
                            var height = Math.Clamp((int)command.Bounds.Height, 1, 2160);
                            await page.Resize(width, height, token);
                        }
                    }
                    page.ControlRevision = state.ControlRevision;
                    state.Target.ContentRevision = page.Handle.ContentRevision;
                    state.ManualControl = page.Manual;
                    command.NativeAttachmentVisible = page.Visible;
                    state.Status = BrowserPageStatus.Ready;
                    state.Message = "";
                    return state;
                }
                finally { page.Gate.Release(); }
            }
            finally { _updates.Release(); }
        }

        public IReadOnlyList<BrowserPageHandle> TargetsFor(string chatId)
        {
            return _pages.Values.Select(page => page.Handle).Where(handle => handle.ChatId == chatId).ToArray();
        }

        private Page Find(string tab)
        {
            Page page;
            if (!_pages.TryGetValue(tab, out page)) throw new InvalidOperationException("Browser tab is closed.");
            return page;
        }

        private async Task<T> WithPage<T>(BrowserPageHandle target, CancellationToken token, Func<Page, Task<T>> action)
        {
            var page = Find(target.BrowserTabId);
            await page.Gate.WaitAsync(token);
            try
            {
                if (Find(target.BrowserTabId) != page || !page.Handle.Matches(target))
                    throw new InvalidOperationException("Stale Browser page.");
                page.Content.Validate();
                return await action(page);
            }
            finally { page.Gate.Release(); }
        }

        internal Task<byte[]> PreviewAsync(ChromiumPreviewRequest request, CancellationToken token)
        {
            var handle = Find(request.BrowserTabId).Handle;
            if (handle.SessionId != request.SessionId || handle.DocumentGeneration != request.DocumentGeneration)
                throw new InvalidOperationException("Stale preview.");
            return WithPage(handle, token, async page =>
            {
                if (request.X.HasValue || request.Y.HasValue || request.Wheel.HasValue)
                {
                    if (!page.Visible ||
                        !(request.X >= 0 && request.X < page.Width && request.Y >= 0 && request.Y < page.Height))
                        throw new InvalidOperationException("Preview is hidden or the point is outside its bounds.");
                    page.Invalidate();
                    await page.Send(new { method = "pointer", x = request.X, y = request.Y, wheel = request.Wheel }, token);
                }
                return Convert.FromBase64String((string)await page.Send(new { method = "frame" }, token));
            });
        }

        public Task<BrowserObservation> ReadAsync(BrowserPageHandle target, CancellationToken token)
        {
            return WithPage(target, token, async page => (await InspectPage(page, null, token)).Observation);
        }

        public Task<BrowserInspection> InspectAsync(BrowserPageHandle target, string region, bool includeImage, CancellationToken token)
        {
            return WithPage(target, token, page => InspectPage(page, region, token));
        }

        private static async Task<BrowserInspection> InspectPage(Page page, string region, CancellationToken token)
        {
            page.Invalidate();
            var read = await page.Send(new { method = "read", id = Guid.NewGuid().ToString("N"), region }, token);
            page.Read = read.ToObject<BrowserObservation>();
            page.Read.Region = region;
            page.Read.CapturedUtc = DateTime.UtcNow;
            page.Read.SourceUrl = ExternalBrowserResourceProvider.SourceAddress(page.Content.Target.DisplayLocator);
            return new BrowserInspection {
                Observation = page.Read,
                Info = new BrowserReadInfo {
                    Region = region ?? "Viewport", PageState = page.Manual ? "manual" : "ready", SemanticInputAvailable = page.Visible && !page.Manual && !page.Blocked,
                    ImageUnavailable = "The test host supports semantic inspection, named clicks, key presses, reload and close."
                }
            };
        }

        public Task<bool> MatchConditionAsync(BrowserPageHandle target, string region, BrowserCondition condition, CancellationToken token)
        {
            return WithPage(target, token, async page =>
                (bool)await page.Send(new { method = "condition", condition, region }, token));
        }

        public Task PrepareAsync(BrowserPageHandle target, string revision, string id, BrowserActionRequest request, CancellationToken token)
        {
            return WithPage(target, token, async page =>
            {
                page.Prepared = null;
                page.PreparedCommand = null;
                page.RequireControl();
                if (page.Read == null || revision != ExternalBrowserResourceProvider.Revision(target, page.Read))
                    throw new InvalidOperationException("Read the current Browser page before acting.");
                switch (request.Action)
                {
                    case "reload": page.PreparedCommand = BrowserCommandKind.Reload; break;
                    case "close": page.PreparedCommand = BrowserCommandKind.Close; break;
                    case "click" when request.Button != "left" || request.Count != 1 || request.Modifiers?.Length > 0 || request.Point != null:
                        throw new NotSupportedException("The test renderer supports one unmodified left click on a named element.");
                    case "click":
                    case "press_key":
                        await page.Send(new { method = "prepare", observation = page.Read.ObservationId, id, request }, token);
                        break;
                    default:
                        throw new NotSupportedException("The test renderer supports click, press_key, reload and close.");
                }
                page.Prepared = id;
                page.PreparedAt = DateTime.UtcNow;
                return true;
            });
        }

        public Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string id, Action beforeDispatch,
            CancellationToken token, bool navigation = false)
        {
            if (navigation) return NavigateAsync(target, id, beforeDispatch, token);
            return WithPage(target, token, async page =>
            {
                page.RequirePreparation(id, false);
                page.Invalidate();
                await page.Send(new { method = "admit", id }, token);
                token.ThrowIfCancellationRequested();
                beforeDispatch();
                var result = (await page.Send(new { method = "act", id }, token)).ToObject<BrowserActionResult>();
                result.Inspection = await InspectPage(page, null, token);
                return result;
            });
        }

        private void AdmitNavigation(Page page, string id, Action dispatch, CancellationToken token)
        {
            if (!page.Gate.Wait(3000, token)) throw new InvalidOperationException("Browser input is busy.");
            try
            {
                if (Find(page.Handle.BrowserTabId) != page) throw new InvalidOperationException("Stale Browser page.");
                page.RequirePreparation(id, true);
                page.Content.Validate();
                token.ThrowIfCancellationRequested();
                dispatch();
                page.Blocked = true;
                page.Invalidate();
            }
            finally { page.Gate.Release(); }
        }

        private async Task<BrowserActionResult> NavigateAsync(BrowserPageHandle target, string id, Action dispatch, CancellationToken token)
        {
            // Runtime serializes the command and calls UpdateAsync to retire the old
            // worker. Release its gate before entering runtime, then admit exactly once
            // at the runtime's dispatch boundary after any queued UI commands.
            var command = await WithPage(target, token, page =>
            {
                page.RequirePreparation(id, true);
                return Task.FromResult(new BrowserCommandPayload {
                    Action = page.PreparedCommand.Value, BrowserTabId = target.BrowserTabId,
                    SessionId = target.SessionId, OwnerScope = target.OwnerScope,
                    Generation = target.DocumentGeneration, ControlRevision = page.ControlRevision,
                    BeforeAgentDispatch = () => AdmitNavigation(page, id, dispatch, token)
                });
            });
            var result = await Navigate(command, token);
            if (result.SessionId != target.SessionId || result.BrowserTabId != target.BrowserTabId)
                throw new InvalidOperationException("Browser session changed during navigation.");
            if (command.Action == BrowserCommandKind.Close)
            {
                if (result.Status != BrowserPageStatus.Closed || TargetsFor(target.ChatId).Any(target.Matches))
                    throw new InvalidOperationException("Browser close could not be verified.");
                return new BrowserActionResult { Effect = BrowserActionEffect.VerifiedChange, Code = "browser_page_closed", Closed = true };
            }
            var current = Find(target.BrowserTabId).Handle;
            if (!result.Attached || result.Status != BrowserPageStatus.Ready || current.SessionId != target.SessionId ||
                !current.OwnerScope.Matches(target.OwnerScope) || current.DocumentGeneration != result.DocumentGeneration ||
                current.DocumentGeneration <= target.DocumentGeneration)
                throw new InvalidOperationException("Reload did not produce a fresh page in the same Browser session.");
            try
            {
                return new BrowserActionResult {
                    Effect = BrowserActionEffect.VerifiedChange, Code = "browser_navigation_verified",
                    NavigationTarget = current, Inspection = await InspectAsync(current, null, false, token)
                };
            }
            catch
            {
                BlockActions(current);
                throw;
            }
        }

        public void BlockActions(BrowserPageHandle target)
        {
            if (target == null || !_pages.TryGetValue(target.BrowserTabId, out var page)) return;
            page.Gate.Wait();
            try
            {
                if (!page.Handle.Matches(target)) return;
                page.Blocked = true;
                page.Invalidate();
            }
            finally { page.Gate.Release(); }
        }

        public void PresentResult(BrowserPageHandle target, string id, BrowserActionEffect effect) { }
        public Task<BrowserMediaCapture> ReadMediaAsync(BrowserPageHandle target, CancellationToken token)
        { throw new NotSupportedException("This renderer supports semantic text and clicks."); }
        public bool IsCaptureCurrent(BrowserMediaCapture capture) => false;

        public async Task ResetAsync()
        {
            await _updates.WaitAsync();
            try { foreach (var tab in _pages.Keys) await CloseAsync(tab); }
            finally { _updates.Release(); }
        }

        public void Dispose()
        {
            _disposed = true;
            ResetAsync().GetAwaiter().GetResult();
        }
    }
}
