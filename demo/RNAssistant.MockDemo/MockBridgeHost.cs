using System;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Harness;
using RNAssistant.Office;
using RNAssistant.Office.Services;
using RNAssistant.Office.WebView;
using RNAssistant.Runtime;

namespace RNAssistant.MockDemo
{
    internal sealed class BridgePacket
    {
        [JsonProperty("cursor")] public long Cursor { get; set; }
        [JsonProperty("response")] public string Response { get; set; }
    }

    internal sealed class MockBridgeHost : IDisposable
    {
        private readonly AssistantWebBridge _bridge;
        private readonly AssistantController _controller;
        private readonly Action<string> _eventObserver;
        private readonly LocalBrowserPageRuntime _browser;
        private readonly PluginApplicationService _projects;
        private readonly PlainComparisonChat _plain;
        public BridgeEventStream Events { get; } = new BridgeEventStream();
        public ChromiumReportRenderer Renderer { get; }
        public string WorkspaceId { get; }
        public string ChatId { get; }

        public MockBridgeHost(AssistantController controller, Action<string> eventObserver = null,
            string workspaceWebRoot = null, string plainEndpoint = null)
        {
            _controller = controller;
            _eventObserver = eventObserver;
            _bridge = new AssistantWebBridge(controller, PostMessage);
            if (workspaceWebRoot != null)
            {
                var verifier = new WorkspaceWebVerifierFactory();
                if (!verifier.IsAvailable)
                    throw new InvalidOperationException("Set RNA_BROWSER_EXECUTABLE to an available Chromium executable.");
                _projects = new PluginApplicationService(controller.StoragePaths, workspaceWebRoot, verifier,
                    browserCapabilities: new BrowserCapabilityService(() => _browser));
                _bridge.Plugins = _projects;
                WorkspaceId = _projects.CreateProjectWorkspace(new ProjectConnectionRequest {
                    RootPath = Path.Combine(controller.StoragePaths.Root, "workspace")
                }).SelectedWorkspaceId;
                ChatId = _projects.CreateProjectChat(new ProjectChatRequest {
                    WorkspaceId = WorkspaceId, Title = plainEndpoint == null ? "Проверка HTML" : "Обычный чат · без инструментов"
                }).SessionId;
                if (plainEndpoint != null)
                    _plain = new PlainComparisonChat(controller.StoragePaths, plainEndpoint, WorkspaceId, ChatId, PostMessage);
                Renderer = new ChromiumReportRenderer(_bridge.OpenBrowserContent,
                    error => Console.Error.WriteLine("Chromium page error " + JsonConvert.SerializeObject(error)));
            }
            _browser = new LocalBrowserPageRuntime(request => _bridge.ResolveBrowserLocator(request),
                value => PostMessage(JsonConvert.SerializeObject(new BrowserPageStateMessage { Payload = value })),
                owner => _bridge.BrowserTargets(owner, ""), request => PostMessage(JsonConvert.SerializeObject(request)), Renderer);
            if (Renderer != null) Renderer.Navigate = _browser.ExecuteAsync;
            _bridge.Browser = _browser;
        }

        public Task DrainAsync() { return _controller.InboxWorkersDrained; }

        public async Task<BridgePacket> HandleAsync(string requestJson)
        {
            var response = _plain == null
                ? await _bridge.HandleMessageAsync(requestJson).ConfigureAwait(false)
                : await _plain.HandleAsync(_bridge, requestJson).ConfigureAwait(false);
            return new BridgePacket { Cursor = Events.Cursor, Response = response };
        }

        private void PostMessage(string json)
        {
            Events.Publish(json);
            _eventObserver?.Invoke(json);
        }

        public void Dispose()
        {
            _plain?.Dispose();
            _bridge.Dispose();
            _browser.Dispose();
            _projects?.Dispose();
        }
    }
}
