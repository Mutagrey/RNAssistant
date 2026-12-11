using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Office.Services;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        internal event Action ViewportChanged;
        private bool _geometryObserver;
        private sealed class BindingCall { public string name { get; set; } public string payload { get; set; } public int executionContextId { get; set; } }
        private int _world;
        private string _observationRevision, _observationId, _preparationId;
        private BrowserActionRequest _request;
        private NativePoint _point;
        private DateTime _preparedAt;
        private long _preparedViewport, _preparedControl, _placementRevision;
        private string _observationRegion;
        private BrowserMediaCapture _preparedImage;
        private BrowserInputPoint[] _visualTargets;
        private bool _actionsBlocked;
        private CancellationTokenSource _input;
        private static readonly string AutomationScript = ReadAsset("LocalBrowserAutomation.js");
        private static string ReadAsset(string name)
        { using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("RNAssistant.Office.WebView." + name)) using (var read = new StreamReader(stream ?? throw new InvalidOperationException("Browser asset missing: " + name))) return read.ReadToEnd(); }
        private sealed class FrameTreeResponse { public FrameTree frameTree { get; set; } }
        private sealed class FrameTree { public Frame frame { get; set; } }
        private sealed class Frame { public string id { get; set; } }
        private sealed class World { public int executionContextId { get; set; } }
        private sealed class Remote<T> { public RemoteValue<T> result { get; set; } public object exceptionDetails { get; set; } }
        private sealed class RemoteValue<T> { public T value { get; set; } public string objectId { get; set; } }
        private sealed class AutomationReply<T>
        {
            [JsonProperty("value")] public T Value { get; set; }
            [JsonProperty("refusal")] public string Refusal { get; set; }
        }
        private sealed class NativePoint { public double x { get; set; } public double y { get; set; } public double? toX { get; set; } public double? toY { get; set; } public int option { get; set; } public string href { get; set; } public bool satisfied { get; set; } }
        private async Task<T> Protocol<T>(string method, object args)
        { return JsonConvert.DeserializeObject<T>(await Core.CallDevToolsProtocolMethodAsync(method, JsonConvert.SerializeObject(args))); }
        private async Task<T> Evaluate<T>(string expression)
        {
            if (_world <= 0 || _closed) throw new InvalidOperationException("The isolated Browser observation is unavailable.");
            var result = await Protocol<Remote<T>>("Runtime.evaluate", new { expression, contextId = _world, returnByValue = true, awaitPromise = true });
            if (result?.exceptionDetails != null || result?.result == null) throw new InvalidOperationException("The Browser renderer could not evaluate the operation.");
            return result.result.value;
        }
        private async Task<T> InvokeAutomation<T>(string method, params object[] args)
        {
            var reply = await Evaluate<AutomationReply<T>>("__rnaLocalBrowser.invoke(" +
                JsonConvert.SerializeObject(method) + "," + JsonConvert.SerializeObject(args) + ")");
            if (reply == null) throw new InvalidOperationException("The Browser renderer did not return a result.");
            if (reply.Refusal != null)
                throw ExternalBrowserResourceProvider.Error(RefusalMessage(reply.Refusal), reply.Refusal);
            return reply.Value;
        }
        private static string RefusalMessage(string code)
        {
            switch (code)
            {
                case "browser_target_not_observed":
                    return "The page observation contains no element with that name. Use an exact name from the observation.";
                case "browser_target_ambiguous":
                    return "The observed name matches multiple elements. Inspect a narrower region or choose a unique name.";
                case "browser_observation_incomplete":
                    return "The page observation reached its capture limit. Inspect a named region before acting.";
                case "browser_target_outside_viewport":
                    return "The target is outside the visible viewport. Scroll it into view before acting.";
                case "browser_target_occluded":
                    return "Another element covers the target at its input point.";
                case "browser_private_or_stale":
                    return "The target is no longer available for input.";
                case "browser_observation_stale":
                case "browser_document_changed":
                case "browser_layout_changed":
                case "browser_viewport_stale":
                case "browser_element_stale":
                case "browser_region_stale":
                case "browser_preparation_stale":
                    return "The page, viewport or preparation changed before input. Inspect the current page before acting.";
                default:
                    return "Browser automation refused the operation (" + code + ").";
            }
        }
        private async Task InitializeAutomationAsync()
        {
            var frame = await Protocol<FrameTreeResponse>("Page.getFrameTree", new { });
            var world = await Protocol<World>("Page.createIsolatedWorld", new { frameId = frame.frameTree.frame.id, worldName = "RNAssistantLocal", grantUniveralAccess = false });
            _world = world.executionContextId;
            if (!_geometryObserver) {
                _geometryObserver = true;
                Core.GetDevToolsProtocolEventReceiver("Runtime.bindingCalled").DevToolsProtocolEventReceived += (sender, args) => {
                    if (_closed) return;
                    try {
                        var call = JsonConvert.DeserializeObject<BindingCall>(args.ParameterObjectAsJson);
                        if (call == null || call.executionContextId != _world) return;
                        if (call.name == "__rnaVisualEvent") { AcceptVisual(call.payload); return; }
                        if (call.name != "__rnaViewportChanged") return;
                        // Semantic preparation checks the current DOM. Geometry events expire pixel captures.
                        State.ViewportRevision++; _mediaCapture = null; ViewportChanged?.Invoke();
                    } catch { }
                };
                await Core.CallDevToolsProtocolMethodAsync("Runtime.addBinding", "{\"name\":\"__rnaViewportChanged\",\"executionContextName\":\"RNAssistantLocal\"}");
                await Core.CallDevToolsProtocolMethodAsync("Runtime.addBinding", "{\"name\":\"__rnaVisualEvent\",\"executionContextName\":\"RNAssistantLocal\"}");
            }
            var visual = File.ReadAllText(Path.Combine(_assets, "js", "app-browser-action-view.js"));
            var styles = File.ReadAllText(Path.Combine(_assets, "css", "app-browser-action-view.css"));
            await Evaluate<bool>(visual + "\n;globalThis.__rnaActionView=RNAssistantBrowserActionView.create(" + JsonConvert.SerializeObject(styles) + ",{nativeOwned:true});true");
            await Evaluate<bool>(AutomationScript);
            await InitializeVisualAsync();
        }
        private BrowserMediaCapture _mediaCapture;
        internal void PlacementChanged()
        {
            _placementRevision++;
            State.ViewportRevision++;
        }
        // DOM geometry notifications invalidate pixels. A named click pins the
        // native placement and checks the actual DOM target at its input point.
        private long InputViewportRevision(BrowserActionRequest request) =>
            request.Action == "click" && request.Point == null ? _placementRevision : State.ViewportRevision;
        private void InvalidateAutomation()
        { _observationRevision = _observationId = _preparationId = null; _mediaCapture = null; _input?.Cancel(); }
        internal void BlockActions() { _actionsBlocked = true; InvalidateAutomation(); }
        internal void ResumeAgent(long? revision)
        {
            if (!State.ChatBound || !State.ManualControl || _yieldingInput || Manual.Pending || revision != State.ControlRevision)
                throw new ResourceRequestException("Состояние управления Browser изменилось. Проверьте страницу перед передачей управления.",
                    "browser_control_stale", false);
            if (Manual.Failed) throw new InvalidOperationException("Resume the paused run explicitly in its chat, then reopen the page.");
            if (_actionsBlocked) throw new ResourceRequestException("The previous Browser effect is unknown. Close and reopen this Browser tab before another action.",
                "browser_effect_unknown", false);
            State.ManualControl = false; State.ControlRevision++; InvalidateAutomation(); Manual.Resume?.Invoke(); Manual.Resume = null; Publish();
        }
        private void RequireAction()
        {
            if (_yieldingInput) throw new InvalidOperationException("The Browser is transferring control to the user.");
            if (_actionsBlocked) throw new ResourceRequestException("The previous Browser effect is unknown. Close and reopen this Browser tab before another action.",
                "browser_effect_unknown", false);
            if (!Ready) throw new ResourceRequestException("Browser input is unavailable for the current page. Reopen the exact page before acting.",
                "browser_execution_unavailable", false);
            if (!HasUnobstructedViewport) throw new ResourceRequestException("The Browser page is hidden or covered. Show the exact page before acting.",
                "browser_page_unavailable", false);
            if (State.ManualControl) throw new ResourceRequestException("The user controls this page. Wait for explicit Resume agent; do not retry browser actions.",
                "browser_user_control", false);
            Content.Validate();
        }
        internal async Task<BrowserObservation> ReadAsync(CancellationToken token, string region = null)
        {
            token.ThrowIfCancellationRequested(); if (!Ready) throw new InvalidOperationException("The Browser page is not ready.");
            if (_dialog != null) return ObserveDialog().Observation;
            var id = Guid.NewGuid().ToString("N"); var handle = Handle;
            var result = await InvokeAutomation<BrowserObservation>("read", id, region);
            token.ThrowIfCancellationRequested(); if (!Handle.Matches(handle)) throw new InvalidOperationException("The Browser page changed during observation.");
            result.SourceUrl = ExternalBrowserResourceProvider.SourceAddress(State.Url); result.CapturedUtc = DateTime.UtcNow; result.Region = region;
            _observationId = id; _observationRegion = region; _observationRevision = ExternalBrowserResourceProvider.Revision(handle, result); return result;
        }
        internal Task<bool> MatchConditionAsync(string region, BrowserCondition condition, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (condition.Kind == BrowserConditionKind.Dialog) return Task.FromResult(_dialog != null);
            if (condition.Kind == BrowserConditionKind.Download) return Task.FromResult(_download?.State == BrowserDownloadState.Completed &&
                _download.Owner.Matches(Handle));
            if (_dialog != null) return Task.FromResult(false);
            return InvokeAutomation<bool>("condition", condition, region);
        }

        internal async Task<BrowserInspection> InspectAsync(string region, bool includeImage, CancellationToken token)
        {
            if (_dialog != null) return ObserveDialog();
            var handle = Handle;
            var control = State.ControlRevision;
            var viewport = State.ViewportRevision;
            var observation = await ReadAsync(token, region);
            var info = new BrowserReadInfo { Region = region ?? "Viewport", PageState = State.ManualControl ? "manual" : "ready",
                SemanticInputAvailable = HasUnobstructedViewport && !State.ManualControl && !_actionsBlocked && !_yieldingInput };
            var inspection = new BrowserInspection { Observation = observation, Info = info };
            ObserveDownload(inspection);
            if (!includeImage)
            {
                info.ImageUnavailable = "No image was requested for this observation.";
                return inspection;
            }
            try
            {
                var media = await ReadMediaAsync(token, region);
                if (viewport != State.ViewportRevision || !await InvokeAutomation<bool>("observationCurrent", observation.ObservationId))
                {
                    _mediaCapture = null;
                    info.ImageUnavailable = "The page changed between semantic and visual capture.";
                }
                else inspection.Media = media;
            }
            catch (Exception error) when (error is InvalidOperationException || error is ResourceRequestException ||
                error is IOException || error is System.Runtime.InteropServices.COMException || error is ArgumentException)
            { info.ImageUnavailable = error.Message; }
            if (!Handle.Matches(handle) || control != State.ControlRevision)
                throw new InvalidOperationException("The Browser binding changed during inspection.");
            return inspection;
        }
        internal async Task PrepareAsync(string revision, string id, BrowserActionRequest request, CancellationToken token)
        {
            if (_actionSequence != null) throw new InvalidOperationException("Browser input or its dialog is still active.");
            RequireAction(); token.ThrowIfCancellationRequested();
            var coordinate = request.Point != null || request.Strokes != null;
            if (coordinate ? _mediaCapture == null || revision != _mediaCapture.CaptureRevision || !_mediaCapture.Page.Matches(Handle) ||
                _mediaCapture.ViewportRevision != State.ViewportRevision || _mediaCapture.ControlRevision != State.ControlRevision || _mediaCapture.Zoom != Controller.ZoomFactor :
                revision != _observationRevision || string.IsNullOrEmpty(_observationId)) throw new InvalidOperationException("Read the current page or viewport before native input.");
            if (request.Locator != null) throw new InvalidOperationException("Local navigation must be dispatched by the Browser session owner.");
            _preparedImage = coordinate ? _mediaCapture : null;
            _visualTargets = null;
            if (coordinate)
            {
                if (request.Strokes != null)
                {
                    foreach (var stroke in request.Strokes)
                        for (var index = 0; index < stroke.Length; index++)
                        {
                            var pixel = stroke[index];
                            var mapped = MapImagePoint(_preparedImage, new BrowserInputPoint { X = pixel[0], Y = pixel[1] });
                            stroke[index] = new[] { mapped.X, mapped.Y };
                        }
                }
                else
                {
                    _visualTargets = request.ToPoint == null ? new[] { request.Point } : new[] { request.Point, request.ToPoint };
                    request.Point = MapImagePoint(_preparedImage, request.Point);
                    if (request.ToPoint != null) request.ToPoint = MapImagePoint(_preparedImage, request.ToPoint);
                }
            }
            var handle = Handle;
            var control = State.ControlRevision;
            var viewport = InputViewportRevision(request);
            var point = await InvokeAutomation<NativePoint>(coordinate ? "prepareMedia" : "prepare",
                coordinate ? revision : _observationId, id, request);
            token.ThrowIfCancellationRequested(); RequireAction();
            if (!Handle.Matches(handle) || control != State.ControlRevision || viewport != InputViewportRevision(request))
                throw ExternalBrowserResourceProvider.Error("The Browser binding changed during preparation.", "browser_preparation_stale");
            _point = point; _request = request; _preparationId = id; _preparedAt = DateTime.UtcNow;
            _preparedViewport = viewport; _preparedControl = control;
        }

        private static BrowserInputPoint MapImagePoint(BrowserMediaCapture image, BrowserInputPoint point)
        {
            if (!(point.X >= 0 && point.Y >= 0 && point.X < image.Width && point.Y < image.Height) ||
                image.CssCaptureWidth <= 0 || image.CssCaptureHeight <= 0)
                throw ExternalBrowserResourceProvider.Error("The Browser point is outside the delivered image.", "browser_target_outside_viewport");
            return new BrowserInputPoint { X = image.CssX + point.X * image.CssCaptureWidth / image.Width,
                Y = image.CssY + point.Y * image.CssCaptureHeight / image.Height };
        }
        internal void PrepareNavigation(string revision, string id, BrowserActionRequest request)
        {
            RequireAction();
            if (revision != _observationRevision || string.IsNullOrEmpty(_observationId)) throw new InvalidOperationException("Read the current page before navigation.");
            _request = request; _preparationId = id; _point = null; _preparedAt = DateTime.UtcNow;
            _preparedViewport = State.ViewportRevision; _preparedControl = State.ControlRevision;
        }
        internal async Task<string> AdmitNavigationAsync(string id, CancellationToken token)
        {
            RequireAction(); token.ThrowIfCancellationRequested();
            if (id != _preparationId || DateTime.UtcNow - _preparedAt > TimeSpan.FromSeconds(10) || _preparedViewport != State.ViewportRevision ||
                _preparedControl != State.ControlRevision) throw new InvalidOperationException("The navigation preparation expired.");
            string locator = _request.Locator;
            if (locator == null) {
                await InvokeAutomation<bool>("admit", id);
                string path; if (!Content.TryMember(_point.href, out path)) throw new InvalidOperationException("The observed link leaves the local member set.");
                var target = State.Target; var address = new Uri(_point.href);
                locator = LocalLocator(path);
                locator += address.Query + address.Fragment;
            }
            _preparationId = _observationId = _observationRevision = null; return locator;
        }
        internal bool IncludePreparedImage => _request?.IncludeImage == true;
        internal BrowserCommandKind PreparedCommand => _request?.Action == "back" ? BrowserCommandKind.Back :
            _request?.Action == "forward" ? BrowserCommandKind.Forward : _request?.Action == "reload" ? BrowserCommandKind.Reload :
            _request?.Action == "close" ? BrowserCommandKind.Close : BrowserCommandKind.Navigate;

        internal void AdmitPageCommand(string id, CancellationToken token)
        {
            RequireAction();
            token.ThrowIfCancellationRequested();
            if (id != _preparationId || DateTime.UtcNow - _preparedAt > TimeSpan.FromSeconds(10) ||
                _preparedViewport != State.ViewportRevision || _preparedControl != State.ControlRevision)
                throw new InvalidOperationException("The Browser page command is stale.");
            InvalidateAutomation();
        }
        internal async Task PresentResult(string id, BrowserActionEffect effect)
        { if (!_closed && Ready) await Evaluate<bool>("__rnaActionView.finish(" + JsonConvert.SerializeObject(id) + "," + JsonConvert.SerializeObject(effect.ToString()) + ");true"); }
        internal async void HideAction()
        { try { if (!_closed && _world > 0) await Evaluate<bool>("__rnaActionView.hide();true"); } catch { } }
        private Task Mouse(string type, double x, double y, string button = "none", int buttons = 0, int count = 0, int modifiers = 0, int deltaX = 0, int deltaY = 0)
        { return Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonConvert.SerializeObject(new { type, x, y, button, buttons, clickCount = count, modifiers, deltaX, deltaY })); }
        private Task Key(string type, string key, int modifiers = 0)
        {
            var codes = new Dictionary<string, int> { { "Control", 17 }, { "Shift", 16 }, { "Alt", 18 }, { "Enter", 13 }, { "Escape", 27 }, { "Tab", 9 },
                { "ArrowLeft", 37 }, { "ArrowRight", 39 }, { "ArrowUp", 38 }, { "ArrowDown", 40 }, { "Home", 36 }, { "End", 35 }, { "PageUp", 33 }, { "PageDown", 34 }, { "Backspace", 8 }, { "Delete", 46 }, { "Space", 32 }, { "A", 65 }, { "Y", 89 }, { "Z", 90 } };
            int code; if (!codes.TryGetValue(key, out code)) throw new InvalidOperationException("Key is outside the in-page allowlist.");
            return Core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", JsonConvert.SerializeObject(new { type, key = key == "Space" ? " " : key,
                windowsVirtualKeyCode = code, nativeVirtualKeyCode = code, modifiers, text = type == "keyDown" && modifiers == 0 ? key == "Space" ? " " : key == "Enter" ? "\r" : "" : "" }));
        }
        private async Task<BrowserActionResult> ActCoreAsync(string id, Action dispatch, CancellationToken token)
        {
            RequireAction(); token.ThrowIfCancellationRequested();
            if (id != _preparationId || DateTime.UtcNow - _preparedAt > TimeSpan.FromSeconds(10) ||
                _preparedViewport != InputViewportRevision(_request) || _preparedControl != State.ControlRevision) throw new InvalidOperationException("The native preparation or viewport expired.");
            await AcquireAgentInputAsync();
            if (_visualTargets != null) await VerifyVisualTargetsAsync(_preparedImage, _visualTargets, token);
            await InvokeAutomation<bool>("admit", id);
            token.ThrowIfCancellationRequested(); RequireAction();
            if (id != _preparationId || _preparedViewport != InputViewportRevision(_request) || _preparedControl != State.ControlRevision)
                throw new InvalidOperationException("The native preparation or viewport changed before input.");
            var request = _request; var point = _point; _preparationId = null;
            var region = request.Surface ?? _preparedImage?.Region ?? _observationRegion;
            _preparedImage = null; _visualTargets = null;
            if (point.satisfied) return new BrowserActionResult { Effect = BrowserActionEffect.VerifiedNoChange,
                Code = "browser_verified", Inspection = await InspectAsync(region, request.IncludeImage, token) };
            var handle = Handle;
            var control = State.ControlRevision;
            _observationId = _observationRevision = null;
            _mediaCapture = null;
            var heldKeys = new List<string>(); var down = false; var dispatched = false; var modifiers = 0;
            UploadLease upload = null;
            BrowserActionResult interrupted = null;
            var lastX = point.x; var lastY = point.y; var completedPoints = 0; var completedStrokes = 0;
            using (_input = CancellationTokenSource.CreateLinkedTokenSource(token, _cancel.Token)) {
                _nativeCleanupSucceeded = false;
                _input.CancelAfter(TimeSpan.FromSeconds(15));
                var input = _input.Token;
                try {
                    await InvokeAutomation<bool>("dispatch", id);
                    if (request.Action == "upload")
                    {
                        try { upload = await PrepareUploadAsync(id, request.UploadFiles, input); }
                        finally { request.UploadFiles = null; }
                    }
                    input.ThrowIfCancellationRequested(); RequireAction();
                    if (!Handle.Matches(handle) || State.ControlRevision != control)
                        throw ExternalBrowserResourceProvider.Error("The Browser page or input owner changed before dispatch.", "browser_document_stale");
                    var download = request.Expect?.Kind == BrowserConditionKind.Download ? PrepareDownload(request.PublishDownload) : null;
                    dispatch(); dispatched = true;
                    foreach (var key in request.Modifiers) { input.ThrowIfCancellationRequested(); modifiers |= key == "Alt" ? 1 : key == "Control" ? 2 : 8; heldKeys.Add(key); await Key("keyDown", key, modifiers); }
                    input.ThrowIfCancellationRequested();
                    var keyboard = request.Action == "press_key";
                    var editor = request.Action == "fill" || request.Action == "type" || request.Action == "select_text";
                    var click = request.Action == "click" || request.Action == "select" || request.Action == "check";
                    if (click || request.Action == "hover" || request.Action == "scroll")
                        await Mouse("mouseMoved", point.x, point.y, modifiers: modifiers);
                    if (click) {
                        var button = request.Button ?? "left"; var mask = button == "right" ? 2 : button == "middle" ? 4 : 1;
                        for (var repeat = 0; repeat < (request.Action == "click" ? request.Count : 1); repeat++) {
                            if (request.Action == "click")
                            {
                                // Hover handlers can change the target after mouseMoved.
                                await InvokeAutomation<bool>("admit", id);
                                RequireAction();
                                if (!Handle.Matches(handle) || control != State.ControlRevision || _preparedViewport != InputViewportRevision(request))
                                    throw ExternalBrowserResourceProvider.Error("The Browser binding changed before pressing.", "browser_preparation_stale");
                            }
                            input.ThrowIfCancellationRequested();
                            if (download != null && repeat == 0)
                            {
                                download.StartByUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(100, request.Expect.TimeoutMs ?? 1000) +
                                    request.Count * request.DurationMs);
                                _download = download;
                            }
                            down = true; await Mouse("mousePressed", point.x, point.y, button, mask, repeat + 1, modifiers);
                            if (request.DurationMs > 0) await Task.Delay(request.DurationMs, input);
                            input.ThrowIfCancellationRequested(); await Mouse("mouseReleased", point.x, point.y, button, 0, repeat + 1, modifiers); down = false;
                        }
                    }
                    if (upload != null)
                    {
                        _uploadLeases.Add(upload);
                        try { await Core.CallDevToolsProtocolMethodAsync("DOM.setFileInputFiles",
                            JsonConvert.SerializeObject(new { files = upload.Paths, objectId = upload.ObjectId })); }
                        finally { await ReleaseUploadObjectAsync(upload); }
                    }
                    else if (request.Action == "drag")
                    {
                        var strokes = request.Strokes ?? new[] { new[] { new[] { point.x, point.y }, new[] { point.toX.Value, point.toY.Value } } };
                        var button = request.Button ?? "left";
                        var mask = button == "right" ? 2 : button == "middle" ? 4 : 1;
                        var duration = request.DurationMs;
                        var points = strokes.Sum(stroke => stroke.Length - 1);
                        var elapsedGesture = System.Diagnostics.Stopwatch.StartNew();
                        var segmentIndex = 0;
                        foreach (var stroke in strokes)
                        {
                            await CheckDragPoint(id, request, handle, control, stroke[0], input);
                            lastX = stroke[0][0]; lastY = stroke[0][1];
                            await Mouse("mouseMoved", lastX, lastY, modifiers: modifiers);
                            down = true;
                            await Mouse("mousePressed", lastX, lastY, button, mask, 1, modifiers);
                            completedPoints++;
                            for (var index = 1; index < stroke.Length; index++)
                            {
                                var previous = stroke[index - 1]; var next = stroke[index];
                                var start = (double)duration * segmentIndex / points;
                                var end = (double)duration * ++segmentIndex / points;
                                var samples = Math.Max(1, Math.Min(16, (int)Math.Ceiling((end - start) / 16)));
                                for (var sample = 1; sample <= samples; sample++)
                                {
                                    var share = (double)sample / samples;
                                    var delay = (int)(start + (end - start) * share - elapsedGesture.ElapsedMilliseconds);
                                    if (delay > 0) await Task.Delay(delay, input);
                                    var position = new[] { previous[0] + (next[0] - previous[0]) * share,
                                        previous[1] + (next[1] - previous[1]) * share };
                                    await CheckDragPoint(id, request, handle, control, position, input);
                                    lastX = position[0]; lastY = position[1];
                                    await Mouse("mouseMoved", lastX, lastY, button, mask, 1, modifiers);
                                }
                                completedPoints++;
                            }
                            input.ThrowIfCancellationRequested();
                            await Mouse("mouseReleased", lastX, lastY, button, 0, 1, modifiers);
                            down = false;
                            completedStrokes++;
                        }
                    }
                    else if (editor) {
                        var editable = await InvokeAutomation<bool>("prepareEditor", id);
                        input.ThrowIfCancellationRequested();
                        if (editable && request.Action != "select_text")
                        {
                            if (request.Value.Length == 0)
                                await BrowserKeySequence.PressAsync("Backspace", 1, () => Task.FromResult(true), Key, heldKeys, input);
                            else await Core.CallDevToolsProtocolMethodAsync("Input.insertText", JsonConvert.SerializeObject(new { text = request.Value }));
                        }
                    } else if (request.Action == "focus") {
                        await InvokeAutomation<bool>("focus", id);
                    } else if (keyboard) {
                        await BrowserKeySequence.PressAsync(request.Key, request.Count,
                            () => InvokeAutomation<bool>("focus", id), Key, heldKeys, input);
                    } else if (request.Action == "select") {
                        heldKeys.Add("Home"); await Key("keyDown", "Home"); await Key("keyUp", "Home"); heldKeys.Remove("Home");
                        for (var i = 0; i < point.option; i++) { input.ThrowIfCancellationRequested(); heldKeys.Add("ArrowDown"); await Key("keyDown", "ArrowDown"); await Key("keyUp", "ArrowDown"); heldKeys.Remove("ArrowDown"); }
                        heldKeys.Add("Enter"); await Key("keyDown", "Enter"); await Key("keyUp", "Enter"); heldKeys.Remove("Enter");
                    } else if (request.Action == "scroll") await Mouse("mouseWheel", point.x, point.y, modifiers: modifiers, deltaX: request.DeltaX, deltaY: request.DeltaY);
                    else if (request.Action == "hover" && request.DurationMs > 0) await Task.Delay(request.DurationMs, input);
                    while (heldKeys.Count != 0)
                    {
                        var index = heldKeys.Count - 1;
                        await Key("keyUp", heldKeys[index]);
                        heldKeys.RemoveAt(index);
                    }
                    input.ThrowIfCancellationRequested(); RequireAction();
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    var deadline = request.Expect?.TimeoutMs ?? 1000;
                    BrowserActionResult result;
                    if (download != null) result = await VerifyDownloadAsync(download, input);
                    else do
                    {
                        RequireAction();
                        result = await InvokeAutomation<BrowserActionResult>("verify", id, elapsed.ElapsedMilliseconds >= deadline);
                        if (result.Code != "browser_condition_pending") break;
                        await Task.Delay(50, input);
                    } while (true);
                    try
                    {
                        result.Inspection = await InspectAsync(region, request.IncludeImage, input);
                        if (!Handle.Matches(handle) || State.ControlRevision != control) result.Inspection = null;
                    }
                    catch (Exception error) when (error is InvalidOperationException || error is ResourceRequestException || error is OperationCanceledException)
                    { result.Inspection = null; }
                    if (result.Effect == BrowserActionEffect.Unknown || result.Inspection?.Observation == null)
                    {
                        result.Effect = BrowserActionEffect.Unknown;
                        result.Code = "browser_readback_unavailable";
                        _actionsBlocked = true;
                        if (result.Inspection?.Info != null) result.Inspection.Info.SemanticInputAvailable = false;
                    }
                    if (request.Action == "drag") { result.CompletedPoints = completedPoints; result.CompletedStrokes = completedStrokes; }
                    return result;
                } catch (Exception error) when (dispatched && (error is OperationCanceledException ||
                    error is InvalidOperationException || error is ResourceRequestException || error is System.Runtime.InteropServices.COMException)) {
                    BlockActions();
                    interrupted = new BrowserActionResult { Effect = BrowserActionEffect.Unknown, Code = "browser_effect_unknown",
                        CompletedPoints = request.Action == "drag" ? (int?)completedPoints : null,
                        CompletedStrokes = request.Action == "drag" ? (int?)completedStrokes : null };
                } catch { if (dispatched) BlockActions(); throw; }
                finally {
                    // Release held input before a manual takeover can reopen the page window.
                    var cleaned = !down && heldKeys.Count == 0 || Controller != null && !_closed;
                    if (Controller != null && !_closed) {
                        try { if (down) await Mouse("mouseReleased", lastX, lastY, request.Button ?? "left"); } catch { cleaned = false; }
                        for (var i = heldKeys.Count - 1; i >= 0; i--) try { await Key("keyUp", heldKeys[i]); } catch { cleaned = false; }
                    }
                    if (!cleaned) _actionsBlocked = true;
                    if (upload != null && !dispatched) { upload.Remove(); await ReleaseUploadObjectAsync(upload); }
                    _nativeCleanupSucceeded = cleaned;
                    _input = null;
                }
            }
            if (_nativeCleanupSucceeded && !_yieldingInput && !_closed && !token.IsCancellationRequested &&
                Handle.Matches(handle) && State.ControlRevision == control && HasUnobstructedViewport)
            {
                try { interrupted.Inspection = await InspectAsync(region, request.IncludeImage, token); }
                catch (Exception error) when (error is OperationCanceledException || error is ResourceRequestException ||
                    error is InvalidOperationException || error is System.Runtime.InteropServices.COMException) { }
            }
            return interrupted;
        }

        private async Task CheckDragPoint(string id, BrowserActionRequest request, BrowserPageHandle handle, long control, double[] point, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            RequireAction();
            if (!Handle.Matches(handle) || State.ControlRevision != control)
                throw new InvalidOperationException("The Browser binding changed during the drag.");
            if (request.Strokes != null && !await InvokeAutomation<bool>("gesture", id, point[0], point[1]))
                throw new InvalidOperationException("The canvas geometry changed during the drag.");
        }
    }
}
