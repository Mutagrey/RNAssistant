using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Application.Contracts;

namespace RNAssistant.Application
{
    // The sole local tab/session/history owner; the native adapter owns rendering/input only.
    public sealed partial class LocalBrowserPageRuntime : IBrowserPageRuntime, IBrowserOpenSource, IBrowserMediaSource, IBrowserInspectionSource, IBrowserDialogSource, IBrowserAnnotationSource, IBrowserScreenshotSource, IDisposable
    {
        private sealed class Visit { public BrowserOwnerScope Owner; public string Locator, NativeController; public int? NativeEntry; }
        private sealed class Page
        {
            public BrowserPageStateDto State;
            public string OpenKey;
            public List<Visit> History = new List<Visit>();
            public int Position = -1;
            public BrowserBoundsDto Bounds;
            public BrowserContentSession TransientContent;
            public CancellationTokenSource Lifetime;
        }
        private readonly SemaphoreSlim _commands = new SemaphoreSlim(1, 1);
        private readonly object _sync = new object();
        private readonly Dictionary<string, Page> _pages = new Dictionary<string, Page>(StringComparer.Ordinal);
        private readonly Dictionary<string, Page> _operations = new Dictionary<string, Page>(StringComparer.Ordinal);
        private readonly Queue<string> _receipts = new Queue<string>();
        private readonly Func<BrowserResolveRequest, BrowserResolveResult> _resolve;
        private readonly Action<BrowserPageStateDto> _publish;
        private bool _disposed;
        private readonly IBrowserRenderer _renderer;
        private readonly TimeSpan _inlineLifetime;
        private const string NativeUnavailable = "Native Browser недоступен в этом host. Исходники и версии доступны.";
        public LocalBrowserPageRuntime(Func<BrowserResolveRequest, BrowserResolveResult> resolve, Action<BrowserPageStateDto> publish,
            Func<BrowserOwnerScope, IReadOnlyList<BrowserTargetDescriptor>> sourceCatalog = null, Action<BrowserDockOpenRequest> requestDockOpen = null,
            IBrowserRenderer renderer = null, TimeSpan? inlineLifetime = null)
        { _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve)); _publish = publish; _sourceCatalog = sourceCatalog; _requestDockOpen = requestDockOpen; _renderer = renderer;
            _inlineLifetime = inlineLifetime ?? TimeSpan.FromSeconds(30); if (_renderer != null) _renderer.Changed += NativeChanged; }

        public async Task<BrowserPageStateDto> ExecuteAsync(BrowserCommandPayload request, CancellationToken token)
        {
            await _commands.WaitAsync(token).ConfigureAwait(false);
            try { return await DeliverAsync(request, token).ConfigureAwait(false); }
            finally { _commands.Release(); }
        }
        private async Task<BrowserPageStateDto> DeliverAsync(BrowserCommandPayload request, CancellationToken token, BrowserResolveResult opening = null)
        {
            if (request != null) { request.NativeHistoryEntryId = null; request.NativeLocator = null; request.NativeAttachmentVisible = false; }
            // Source resolution can wait for a package or journal read. Queue it after
            // command admission so the caller's UI is free and command order is preserved.
            var result = opening != null ? ExecuteCore(request, token, opening) :
                await Task.Run(() => ExecuteCore(request, token, null), token).ConfigureAwait(false);
            if (_renderer != null) {
                lock (_sync) {
                    Page page;
                    if (_pages.TryGetValue(request.BrowserTabId, out page) && page.TransientContent != null)
                        request.TransientContent = page.TransientContent;
                }
                try { result = await _renderer.UpdateAsync(request, result, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) when (request.Action != BrowserCommandKind.ResumeAgent && request.Action != BrowserCommandKind.TakeControl &&
                    request.Action != BrowserCommandKind.Focus && request.Action != BrowserCommandKind.Layout && request.Action != BrowserCommandKind.VisualControl) {
                    result.Status = BrowserPageStatus.Unavailable; result.Reason = BrowserRefusalCode.NativeUnavailable; result.Message = error.Message;
                    if (result.Target?.Capabilities != null) { result.Target.Capabilities.Preview = result.Target.Capabilities.Interact = result.Target.Capabilities.Media = false;
                    result.Target.Capabilities.PreviewReason = result.Reason; }
                }
                lock (_sync) {
                    Page page;
                    if (result.Status != BrowserPageStatus.Closed && (!_pages.TryGetValue(result.BrowserTabId, out page) || page.State.SessionId != result.SessionId || page.State.DocumentGeneration > result.DocumentGeneration))
                        throw new InvalidOperationException("Browser changed during native delivery.");
                    if (_pages.TryGetValue(result.BrowserTabId, out page)) result = AcceptNativeState(page, result);
                }
            }
            ObserveAgentOpens(request, result);
            _publish?.Invoke(Copy(result));
            if (request.Action == BrowserCommandKind.Attach)
                result.VisibleAttachment = result.Attached && request.Bounds?.Unobstructed == true && (_renderer == null || request.NativeAttachmentVisible);
            return Copy(result);
        }
        private void NativeChanged(BrowserPageStateDto state)
        {
            BrowserPageStateDto value;
            lock (_sync) {
                Page page;
                if (_disposed || !_pages.TryGetValue(state.BrowserTabId, out page) || page.State.SessionId != state.SessionId || page.State.DocumentGeneration > state.DocumentGeneration) return;
                value = AcceptNativeState(page, state);
            }
            ObserveAgentOpens(null, value); _publish?.Invoke(Copy(value));
        }
        private BrowserPageStateDto ExecuteCore(BrowserCommandPayload request, CancellationToken token, BrowserResolveResult opening)
        {
            token.ThrowIfCancellationRequested();
            BrowserPageStateDto result;
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(LocalBrowserPageRuntime));
                if (request == null || !Enum.IsDefined(typeof(BrowserCommandKind), request.Action) || !Key(request.BrowserTabId))
                    throw new InvalidOperationException("Требуется точная вкладка Browser.");
                Page page;
                if (request.Action == BrowserCommandKind.Open || request.Action == BrowserCommandKind.OpenInline)
                {
                    if (!Key(request.OperationId) || request.OwnerScope == null) throw new InvalidOperationException("Требуется владелец и операция открытия Browser.");
                    var inline = request.Action == BrowserCommandKind.OpenInline;
                    if (inline && (_renderer == null || request.OwnerScope.Kind != BrowserOwnerKind.User ||
                        request.OwnerScope.ScopeId != "local" || !string.IsNullOrEmpty(request.OwnerScope.ChatId)))
                        throw new InvalidOperationException("Для интерактивного HTML требуется isolated native Browser.");
                    var openKey = request.BrowserTabId + "\n" + request.OwnerScope.Kind + "\n" + request.OwnerScope.ScopeId + "\n" + request.OwnerScope.ChatId + "\n" +
                        (inline ? "inline\n" + RNAssistant.Core.Tools.TextPatternEngine.Sha256(request.Html ?? "") : request.Locator) + "\n" + (request.BindChat != false);
                    if (_operations.TryGetValue(request.OperationId, out page))
                    {
                        if (page.OpenKey != openKey) throw new InvalidOperationException("Операция открытия уже принадлежит другой цели.");
                        return Copy(page.State);
                    }
                    if (_pages.ContainsKey(request.BrowserTabId)) throw new InvalidOperationException("Вкладка уже открыта; используйте её текущую session.");
                    if (_pages.Count >= 16) throw new InvalidOperationException("Открыто 16 страниц. Закройте одну перед открытием новой.");
                    page = new Page { OpenKey = openKey, State = new BrowserPageStateDto { BrowserTabId = request.BrowserTabId,
                        OperationId = request.OperationId, SessionId = Guid.NewGuid().ToString("N"),
                        ChatBound = request.BindChat != false && !string.IsNullOrEmpty(request.OwnerScope.ChatId) } };
                    if (inline)
                    {
                        page.TransientContent = InlineHtmlContent.Create(request.Html, request.Title);
                        page.TransientContent.Target.Title += " · " + Math.Max(1, (int)Math.Ceiling(_inlineLifetime.TotalSeconds)) + " с";
                        page.State.OwnerScope = page.TransientContent.Target.OwnerScope;
                        page.State.Target = page.TransientContent.Target;
                        page.State.Url = page.TransientContent.Target.DisplayLocator;
                        page.State.Title = page.TransientContent.Target.Title;
                        page.State.Status = BrowserPageStatus.Starting; page.State.Reason = BrowserRefusalCode.None;
                        page.State.Message = "Открытие изолированного HTML…"; page.State.DocumentGeneration = 1;
                        page.State.ControlRevision = 1; page.State.VisitRevision = 1;
                        page.History.Add(new Visit { Owner = page.State.OwnerScope, Locator = page.State.Url }); page.Position = 0;
                        page.State.CanGoBack = false; page.State.CanGoForward = false;
                        page.Lifetime = new CancellationTokenSource();
                    }
                    else Navigate(page, request.OwnerScope, request.Locator ?? "/", true, opening);
                    _pages.Add(request.BrowserTabId, page); _operations.Add(request.OperationId, page); _receipts.Enqueue(request.OperationId);
                    TrimReceipts();
                    if (inline) ExpireInlinePage(request.BrowserTabId, page.State.SessionId, page.Lifetime.Token);
                }
                else
                {
                    if (!_pages.TryGetValue(request.BrowserTabId, out page) || request.SessionId != page.State.SessionId)
                        throw new InvalidOperationException("Browser session закрыта или устарела.");
                    if (request.OwnerScope != null && !request.OwnerScope.Matches(page.State.OwnerScope))
                        throw new InvalidOperationException("Контекст Browser изменился.");
                    if (page.State.Target?.Kind == BrowserTargetKind.InlineHtml &&
                        request.Action != BrowserCommandKind.Attach && request.Action != BrowserCommandKind.Layout &&
                        request.Action != BrowserCommandKind.Focus && request.Action != BrowserCommandKind.Stop &&
                        request.Action != BrowserCommandKind.Close && request.Action != BrowserCommandKind.ResumeAgent &&
                        request.Action != BrowserCommandKind.TakeControl && request.Action != BrowserCommandKind.VisualControl)
                        throw new InvalidOperationException("Интерактивный HTML не поддерживает навигацию. Закройте вкладку и запустите его снова из сообщения.");
                    if (request.BeforeAgentDispatch != null)
                    {
                        if (!page.State.ChatBound || page.State.DocumentGeneration != request.Generation ||
                            page.State.ControlRevision != request.ControlRevision || page.State.ManualControl ||
                            page.State.Status != BrowserPageStatus.Ready)
                            throw new InvalidOperationException("The exact Browser page or control owner changed before navigation.");
                        if (request.Action == BrowserCommandKind.Back || request.Action == BrowserCommandKind.Forward)
                        {
                            var next = page.Position + (request.Action == BrowserCommandKind.Back ? -1 : 1);
                            if (next < 0 || next >= page.History.Count) return Copy(page.State);
                            if (!page.State.OwnerScope.Matches(page.History[next].Owner))
                                throw new InvalidOperationException("That history entry belongs to a different Browser scope.");
                        }
                        request.BeforeAgentDispatch();
                    }
                    switch (request.Action)
                    {
                        case BrowserCommandKind.Attach:
                            if (request.Bounds != null && !ValidBounds(request.Bounds)) throw new InvalidOperationException("Некорректная геометрия Browser.");
                            ValidateAttachment(request, page.State);
                            page.State.Attached = true; break;
                        case BrowserCommandKind.NavigateUser:
                            var manualOwner = ManualNavigationOwner(page, request.Locator);
                            if (manualOwner.Matches(page.State.OwnerScope)) goto case BrowserCommandKind.Navigate;
                            Navigate(page, manualOwner, request.Locator, true); page.State.ChatBound = false; break;
                        case BrowserCommandKind.Bind:
                            var binding = request.Binding; var sourceOwner = page.State.Target?.OwnerScope;
                            if (request.Generation != page.State.DocumentGeneration || binding == null || string.IsNullOrEmpty(binding.ChatId) ||
                                sourceOwner == null || sourceOwner.Kind == BrowserOwnerKind.User || sourceOwner.Kind != binding.Kind || sourceOwner.ScopeId != binding.ScopeId ||
                                page.State.Target.State != BrowserTargetState.Ready || page.State.Target.Kind == BrowserTargetKind.Home)
                                throw new InvalidOperationException("Источник привязки изменился. Выберите чат заново.");
                            Navigate(page, binding, page.State.Url, false); page.State.ChatBound = true; page.State.ManualControl = false;
                            page.History[page.Position].Owner = binding; break;
                        case BrowserCommandKind.Navigate:
                            BrowserLocalLocator next, current;
                            if (page.State.Status == BrowserPageStatus.Ready && page.State.NativeHistory != null &&
                                BrowserLocalLocator.TryParse(request.Locator, out next) && BrowserLocalLocator.TryParse(page.State.Url, out current) &&
                                next.ContentLocator == current.ContentLocator && next.Query == current.Query)
                                request.NativeLocator = next.Canonical;
                            else Navigate(page, page.State.OwnerScope, request.Locator, true);
                            break;
                        case BrowserCommandKind.Home: Navigate(page, page.State.OwnerScope, "/", true); break;
                        case BrowserCommandKind.Back: Move(page, -1, request); break;
                        case BrowserCommandKind.Forward: Move(page, 1, request); break;
                        case BrowserCommandKind.Reload: Navigate(page, page.History[page.Position].Owner, page.History[page.Position].Locator, false); break;
                        case BrowserCommandKind.Close:
                            page.State.Status = BrowserPageStatus.Closed; page.State.Attached = false;
                            page.State.CloseTab = request.BeforeAgentDispatch != null;
                            if (page.State.Target?.Kind == BrowserTargetKind.InlineHtml)
                                page.State.Message = "Интерактивный HTML закрыт. Скрипты остановлены.";
                            _pages.Remove(request.BrowserTabId); ReleasePage(page); break;
                        case BrowserCommandKind.Layout:
                            if (!ValidBounds(request.Bounds)) throw new InvalidOperationException("Некорректная геометрия Browser.");
                            if (page.Bounds?.Matches(request.Bounds) != true) { page.State.ViewportRevision++; page.Bounds = request.Bounds; }
                            break;
                        case BrowserCommandKind.Focus: case BrowserCommandKind.Stop: break;
                        case BrowserCommandKind.VisualControl: case BrowserCommandKind.ResumeAgent: case BrowserCommandKind.TakeControl:
                            if (_renderer == null) throw Unavailable();
                            break;
                        default: throw new InvalidOperationException("Unsupported Browser command.");
                    }
                    page.State.Revision++;
                }
                result = Copy(page.State);
            }
            return result;
        }
        private void Navigate(Page page, BrowserOwnerScope owner, string locator, bool append, BrowserResolveResult resolved = null)
        {
            resolved = resolved ?? _resolve(new BrowserResolveRequest { OwnerScope = owner, Locator = locator });
            if (resolved?.Target == null) throw new InvalidOperationException(resolved?.Message ?? "Локальная цель недоступна.");
            var state = page.State;
            if (state.OwnerScope != null && !state.OwnerScope.Matches(owner)) { state.ChatBound = false; state.ManualControl = false; }
            state.OwnerScope = owner; state.Target = resolved.Target;
            state.Url = resolved.Locator; state.Title = resolved.Target.Title;
            state.NativeHistory = null;
            if (append) state.VisitRevision++;
            state.DocumentGeneration++; state.ControlRevision++; state.Revision++;
            state.Status = resolved.Target.Kind == BrowserTargetKind.Home ? BrowserPageStatus.Home :
                resolved.Target.State == BrowserTargetState.Removed ? BrowserPageStatus.Removed : BrowserPageStatus.Unavailable;
            state.Reason = state.Status == BrowserPageStatus.Home ? BrowserRefusalCode.None : state.Status == BrowserPageStatus.Removed ? BrowserRefusalCode.Removed :
                resolved.Reason != BrowserRefusalCode.None ? resolved.Reason : BrowserRefusalCode.NativeUnavailable;
            state.Message = state.Status == BrowserPageStatus.Home ? "" : state.Status == BrowserPageStatus.Removed ? "Эта версия удалена из каталога." :
                resolved.Message ?? (_renderer == null ? NativeUnavailable : "Загрузка локальной страницы…");
            if (_renderer == null && state.Target.Capabilities != null) { state.Target.Capabilities.Preview = state.Target.Capabilities.Interact = state.Target.Capabilities.Media = false; state.Target.Capabilities.PreviewReason = BrowserRefusalCode.NativeUnavailable; }
            if (_renderer != null && state.Target.State == BrowserTargetState.Ready && state.Target.Kind != BrowserTargetKind.Home) { state.Status = BrowserPageStatus.Starting; state.Reason = BrowserRefusalCode.None; }
            if (append)
            {
                page.History.RemoveRange(page.Position + 1, page.History.Count - page.Position - 1);
                page.History.Add(new Visit { Owner = owner, Locator = resolved.Locator });
                if (page.History.Count > 64) page.History.RemoveAt(0);
                page.Position = page.History.Count - 1;
            }
            state.CanGoBack = page.Position > 0; state.CanGoForward = page.Position + 1 < page.History.Count;
        }
        private void Move(Page page, int delta, BrowserCommandPayload request)
        {
            var index = page.Position + delta;
            if (index < 0 || index >= page.History.Count) return;
            var visit = page.History[index];
            if (visit.NativeEntry.HasValue && visit.NativeController == page.State.NativeHistory?.ControllerId && page.State.Status == BrowserPageStatus.Ready) {
                request.NativeHistoryEntryId = visit.NativeEntry; return;
            }
            var old = page.Position; page.Position = index;
            try { Navigate(page, visit.Owner, visit.Locator, false); }
            catch { page.Position = old; throw; }
            page.State.VisitRevision++;
        }
        private BrowserOwnerScope ManualNavigationOwner(Page page, string locator)
        {
            var current = _resolve(new BrowserResolveRequest { OwnerScope = page.State.OwnerScope, Locator = locator });
            if (current?.Target != null) return page.State.OwnerScope;
            BrowserLocalLocator parsed;
            if (!BrowserLocalLocator.TryParse(locator, out parsed) || parsed.Kind != BrowserLocatorKind.ProjectSource &&
                parsed.Kind != BrowserLocatorKind.ProjectVersion && parsed.Kind != BrowserLocatorKind.PluginSource && parsed.Kind != BrowserLocatorKind.PluginVersion)
                throw new InvalidOperationException(current?.Message ?? "Локальная цель недоступна.");
            // Explicit user navigation may change source scope, never an agent grant.
            var manual = _resolve(new BrowserResolveRequest { OwnerScope = new BrowserOwnerScope { Kind = BrowserOwnerKind.User, ScopeId = "local" }, Locator = locator });
            var owner = manual?.Target?.OwnerScope;
            if (owner == null || owner.Kind != BrowserOwnerKind.Workspace || !string.IsNullOrEmpty(owner.ChatId))
                throw new InvalidOperationException(manual?.Message ?? "Локальная цель недоступна.");
            return owner;
        }
        private void TrimReceipts()
        {
            var remaining = _receipts.Count;
            while (_receipts.Count > 128 && remaining-- > 0)
            {
                var key = _receipts.Dequeue(); var item = _operations[key];
                if (item.State.Status == BrowserPageStatus.Closed) _operations.Remove(key); else _receipts.Enqueue(key);
            }
        }
        private void ExpireInlinePage(string browserTabId, string sessionId, CancellationToken token)
        {
            _ = Task.Run(async () => {
                try {
                    await Task.Delay(_inlineLifetime, token).ConfigureAwait(false);
                    await ExecuteAsync(new BrowserCommandPayload { Action = BrowserCommandKind.Close,
                        BrowserTabId = browserTabId, SessionId = sessionId }, CancellationToken.None).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (Exception) { }
            });
        }
        private static void ReleasePage(Page page)
        {
            if (page == null) return;
            try { page.Lifetime?.Cancel(); page.Lifetime?.Dispose(); page.Lifetime = null; }
            catch (ObjectDisposedException) { }
            try { page.TransientContent?.Dispose(); }
            catch (ObjectDisposedException) { }
            page.TransientContent = null;
        }
        private static bool Key(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && !value.Any(char.IsControl);
        public static bool ValidBounds(BrowserBoundsDto bounds)
        {
            if (bounds == null) return false;
            if (!bounds.Visible) return bounds.Cutouts == null || bounds.Cutouts.Length == 0;
            var values = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, bounds.ViewportWidth, bounds.ViewportHeight };
            return values.All(value => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 32768) &&
                bounds.Width >= 1 && bounds.Height >= 1 && bounds.ViewportWidth >= 1 && bounds.ViewportHeight >= 1 &&
                bounds.X + bounds.Width <= bounds.ViewportWidth + 1 && bounds.Y + bounds.Height <= bounds.ViewportHeight + 1 &&
                (bounds.Cutouts == null || bounds.Cutouts.Length <= 3 && bounds.Cutouts.All(cutout => cutout != null &&
                    cutout.X >= bounds.X && cutout.Y >= bounds.Y && cutout.Width > 0 && cutout.Height > 0 &&
                    cutout.X + cutout.Width <= bounds.X + bounds.Width + 1 && cutout.Y + cutout.Height <= bounds.Y + bounds.Height + 1));
        }
        private static BrowserPageStateDto Copy(BrowserPageStateDto value)
        {
            var copy = Newtonsoft.Json.JsonConvert.DeserializeObject<BrowserPageStateDto>(Newtonsoft.Json.JsonConvert.SerializeObject(value));
            copy.NativeHistory = value.NativeHistory?.Copy(); return copy;
        }
        public IReadOnlyList<BrowserPageHandle> TargetsFor(string chatId) => _renderer?.TargetsFor(chatId) ?? new BrowserPageHandle[0];
        public Task<BrowserObservation> ReadAsync(BrowserPageHandle target, CancellationToken token) => _renderer?.ReadAsync(target, token) ?? throw Unavailable();
        public Task<BrowserInspection> InspectAsync(BrowserPageHandle target, string region, bool includeImage, CancellationToken token) =>
            (_renderer as IBrowserInspectionSource)?.InspectAsync(target, region, includeImage, token) ?? throw Unavailable();
        public Task<bool> MatchConditionAsync(BrowserPageHandle target, string region, RNAssistant.Core.Models.BrowserCondition condition, CancellationToken token) =>
            (_renderer as IBrowserInspectionSource)?.MatchConditionAsync(target, region, condition, token) ?? throw Unavailable();
        public Task<RNAssistant.Core.Models.ToolOperationReference> CurrentDialogAsync(BrowserPageHandle target, CancellationToken token) =>
            (_renderer as IBrowserDialogSource)?.CurrentDialogAsync(target, token) ?? throw Unavailable();
        public Task<BrowserActionResult> ReplyDialogAsync(BrowserPageHandle target, BrowserDialogResponse reply, Action dispatch, CancellationToken token) =>
            (_renderer as IBrowserDialogSource)?.ReplyDialogAsync(target, reply, dispatch, token) ?? throw Unavailable();
        public Task PrepareAsync(BrowserPageHandle target, string revision, string preparation, BrowserActionRequest request, CancellationToken token) => _renderer?.PrepareAsync(target, revision, preparation, request, token) ?? throw Unavailable();
        public Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string preparation, Action dispatch, CancellationToken token, bool navigation = false) => _renderer?.ActAsync(target, preparation, dispatch, token, navigation) ?? throw Unavailable();
        public void BlockActions(BrowserPageHandle target) { _renderer?.BlockActions(target); }
        public void PresentResult(BrowserPageHandle target, string preparation, BrowserActionEffect effect) { _renderer?.PresentResult(target, preparation, effect); }
        public Task<BrowserMediaCapture> ReadMediaAsync(BrowserPageHandle target, CancellationToken token) => _renderer?.ReadMediaAsync(target, token) ?? throw Unavailable();
        public async Task<BrowserAnnotationCapture> CaptureAnnotationAsync(BrowserAnnotationRequest request, CancellationToken token)
        {
            await _commands.WaitAsync(token).ConfigureAwait(false);
            try {
                lock (_sync) {
                    Page page;
                    if (_disposed || request?.BrowserTabId == null || !_pages.TryGetValue(request.BrowserTabId, out page) ||
                        page.State.SessionId != request.SessionId || page.State.DocumentGeneration != request.Generation ||
                        page.State.Status != BrowserPageStatus.Ready || !page.State.Attached || !page.State.ChatBound)
                        throw new InvalidOperationException("Страница аннотации изменилась. Выберите элемент заново.");
                }
                var source = _renderer as IBrowserAnnotationSource;
                if (source == null) throw Unavailable();
                return await source.CaptureAnnotationAsync(request, token).ConfigureAwait(false);
            } finally { _commands.Release(); }
        }
        public bool IsCaptureCurrent(BrowserMediaCapture capture)
        {
            lock (_sync) {
                Page page; var handle = capture?.Page;
                return !_disposed && handle?.BrowserTabId != null && _pages.TryGetValue(handle.BrowserTabId, out page) &&
                    page.State.SessionId == handle.SessionId && page.State.DocumentGeneration == handle.DocumentGeneration &&
                    page.State.Status == BrowserPageStatus.Ready && page.State.Attached && _renderer?.IsCaptureCurrent(capture) == true;
            }
        }
        public async Task<BrowserMediaCapture> CaptureScreenshotAsync(BrowserScreenshotRequest request, CancellationToken token)
        {
            await _commands.WaitAsync(token).ConfigureAwait(false);
            try {
                lock (_sync) {
                    Page page;
                    if (_disposed || request?.BrowserTabId == null || !_pages.TryGetValue(request.BrowserTabId, out page) ||
                        page.State.SessionId != request.SessionId || page.State.DocumentGeneration != request.Generation ||
                        page.State.Status != BrowserPageStatus.Ready || !page.State.Attached)
                        throw new InvalidOperationException("Страница снимка изменилась. Повторите действие.");
                }
                var source = _renderer as IBrowserScreenshotSource;
                if (source == null) throw Unavailable();
                var capture = await source.CaptureScreenshotAsync(request, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!IsCaptureCurrent(capture)) throw new InvalidOperationException("Страница изменилась во время снимка.");
                return capture;
            } finally { _commands.Release(); }
        }
        private static InvalidOperationException Unavailable() => new InvalidOperationException(NativeUnavailable);
        private Task _nativeReset = Task.CompletedTask;
        public void Reset()
        {
            BrowserPageStateDto[] closed;
            lock (_sync) { _openEpoch++;
                foreach (var operation in _agentOpens.Values.Where(o => !o.Completion.Task.IsCompleted)) operation.Completion.TrySetException(new InvalidOperationException("The Browser owner reset."));
                closed = _pages.Values.Select(page => { page.State.Status = BrowserPageStatus.Closed;
                    page.State.Attached = false; page.State.Revision++; ReleasePage(page); return Copy(page.State); }).ToArray();
                _pages.Clear(); }
            if (_renderer != null) _nativeReset = _renderer.ResetAsync();
            foreach (var state in closed) {
                _publish?.Invoke(state);
            }
        }
        public async Task ResetAsync() { Reset(); await _nativeReset.ConfigureAwait(false); }
        public void Dispose() { lock (_sync) { if (_disposed) return; _disposed = true; } Reset(); if (_renderer != null) { _renderer.Changed -= NativeChanged; _renderer.Dispose(); } }
    }
}
