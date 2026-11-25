using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserRenderer
    {
        private readonly SemaphoreSlim _actions = new SemaphoreSlim(1, 1);
        internal Func<BrowserCommandPayload, CancellationToken, Task<BrowserPageStateDto>> Navigate { get; set; }
        private async Task<T> Action<T>(BrowserPageHandle target, Func<LocalBrowserPage, Task<T>> action, CancellationToken token)
        {
            if (!await _actions.WaitAsync(3000, token).ConfigureAwait(false)) throw new InvalidOperationException("Browser input is busy.");
            try { return await OnUi(async () => { token.ThrowIfCancellationRequested();
                try { return await action(Exact(target)); }
                finally { RefreshCaptures(); }
            }).ConfigureAwait(false); }
            finally { _actions.Release(); }
        }
        public Task<BrowserObservation> ReadAsync(BrowserPageHandle target, CancellationToken token)
        { return Action(target, page => page.ReadAsync(token), token); }
        public Task<BrowserInspection> InspectAsync(BrowserPageHandle target, string region, bool includeImage, CancellationToken token)
        { return Action(target, page => page.InspectAsync(region, includeImage, token), token); }
        public Task<bool> MatchConditionAsync(BrowserPageHandle target, string region, BrowserCondition condition, CancellationToken token)
        { return Action(target, page => page.MatchConditionAsync(region, condition, token), token); }
        public Task<ToolOperationReference> CurrentDialogAsync(BrowserPageHandle target, CancellationToken token) =>
            Action(target, page => Task.FromResult(page.CurrentDialog), token);
        public Task<BrowserActionResult> ReplyDialogAsync(BrowserPageHandle target, BrowserDialogResponse reply, System.Action dispatch, CancellationToken token) =>
            Action(target, page => page.ReplyDialogAsync(reply, dispatch, token), token);
        public Task PrepareAsync(BrowserPageHandle target, string revision, string preparation, BrowserActionRequest request, CancellationToken token)
        { return Action(target, async page => {
            if (request.Action == "navigate" && request.Locator != null || request.Action == "back" || request.Action == "forward" ||
                request.Action == "reload" || request.Action == "close") page.PrepareNavigation(revision, preparation, request);
            else await page.PrepareAsync(revision, preparation, request, token);
            Exact(target); return true;
        }, token); }
        public Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string preparation, System.Action dispatch, CancellationToken token, bool navigation = false)
        { return Action(target, async page => {
            if (navigation) {
                var includeImage = page.IncludePreparedImage;
                var command = page.PreparedCommand;
                string locator = null;
                if (command == BrowserCommandKind.Navigate) locator = await page.AdmitNavigationAsync(preparation, token);
                else page.AdmitPageCommand(preparation, token);
                token.ThrowIfCancellationRequested();
                Exact(target);
                var dispatched = false;
                try {
                    var result = await Navigate(new BrowserCommandPayload { Action = command, BrowserTabId = target.BrowserTabId,
                        SessionId = target.SessionId, OwnerScope = target.OwnerScope, Locator = locator,
                        Generation = target.DocumentGeneration, ControlRevision = page.State.ControlRevision,
                        BeforeAgentDispatch = () => { dispatch(); dispatched = true; } }, token);
                    if (command == BrowserCommandKind.Close && result.Status == BrowserPageStatus.Closed && result.SessionId == target.SessionId)
                        return new BrowserActionResult { Effect = BrowserActionEffect.VerifiedChange, Code = "browser_page_closed", Closed = true };
                    if (result.Status != BrowserPageStatus.Ready || result.SessionId != target.SessionId || !result.Attached)
                        throw new InvalidOperationException("Local navigation did not become ready.");
                    var current = _pages[target.BrowserTabId];
                    if (!current.Handle.OwnerScope.Matches(target.OwnerScope))
                        throw new InvalidOperationException("Navigation left the exact Browser scope.");
                    return new BrowserActionResult { Effect = current.Handle.DocumentGeneration > target.DocumentGeneration
                            ? BrowserActionEffect.VerifiedChange : BrowserActionEffect.VerifiedNoChange,
                        Code = "browser_navigation_verified", NavigationTarget = current.Handle,
                        Inspection = await current.InspectAsync(null, includeImage, token) };
                } catch { LocalBrowserPage current; if (dispatched && _pages.TryGetValue(target.BrowserTabId, out current)) current.BlockActions(); throw; }
            }
            var value = await page.ActAsync(preparation, dispatch, token);
            if (!page.Handle.Matches(target)) { page.BlockActions(); throw new InvalidOperationException("The Browser changed during input."); }
            return value;
        }, token); }
        public void BlockActions(BrowserPageHandle target)
        { _ui.Post(ignored => { LocalBrowserPage page; if (target != null && _pages.TryGetValue(target.BrowserTabId, out page) && page.State.SessionId == target.SessionId) page.BlockActions(); }, null); }
        public void PresentResult(BrowserPageHandle target, string preparation, BrowserActionEffect effect)
        { _ui.Post(async ignored => { try { await Exact(target).PresentResult(preparation, effect); } catch { } }, null); }
        public Task<BrowserMediaCapture> ReadMediaAsync(BrowserPageHandle target, CancellationToken token)
        { return Action(target, page => page.ReadMediaAsync(token), token); }
        public async Task<BrowserMediaCapture> CaptureScreenshotAsync(BrowserScreenshotRequest request, CancellationToken token)
        {
            await _dispatch.WaitAsync(token).ConfigureAwait(false);
            try { return await OnUi(async () => {
                token.ThrowIfCancellationRequested(); LocalBrowserPage page;
                if (_closed || request?.BrowserTabId == null || !_pages.TryGetValue(request.BrowserTabId, out page) || !page.Ready ||
                    page.State.SessionId != request.SessionId || page.State.DocumentGeneration != request.Generation)
                    throw new InvalidOperationException("Страница снимка изменилась. Повторите действие.");
                var capture = await page.ReadMediaAsync(token);
                RefreshCaptures();
                return capture;
            }).ConfigureAwait(false); } finally { _dispatch.Release(); }
        }
        public bool IsCaptureCurrent(BrowserMediaCapture capture)
        { return capture?.Page != null && _captures.Any(value => value.Page.Matches(capture.Page) && value.CaptureRevision == capture.CaptureRevision &&
            value.ViewportRevision == capture.ViewportRevision && value.ControlRevision == capture.ControlRevision && value.Zoom == capture.Zoom); }
        private volatile BrowserMediaCapture[] _captures = new BrowserMediaCapture[0];
        private volatile BrowserPageHandle[] _handles = new BrowserPageHandle[0];
        private void RefreshHandles()
        {
            _handles = _pages.Values.Where(page => page.Ready && page.State.ChatBound).Select(page => page.Handle).ToArray();
            RefreshCaptures();
        }
        private void RefreshCaptures()
        {
            _captures = _pages.Values.Where(page => page.Ready && page.HasUnobstructedViewport).Select(page => page.ActiveMediaCapture)
                .Where(capture => capture != null).Select(capture => new BrowserMediaCapture { Page = capture.Page, CaptureRevision = capture.CaptureRevision,
                    ViewportRevision = capture.ViewportRevision, ControlRevision = capture.ControlRevision, Zoom = capture.Zoom }).ToArray();
        }
    }
}
