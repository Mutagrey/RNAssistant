using System;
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
    internal static partial class Program
    {
        // Single-page test adapter. The application still owns navigation, the
        // captured content session, observation revisions and dispatch boundary.
        private sealed class ChromiumReportRenderer : IBrowserRenderer
        {
            private readonly PluginApplicationService _projects;
            private Process _worker;
            private BrowserContentSession _content;
            private BrowserPageHandle _page;
            private BrowserObservation _read;
            private string _prepared;
            public event Action<BrowserPageStateDto> Changed { add { } remove { } }

            internal ChromiumReportRenderer(PluginApplicationService projects) { _projects = projects; }

            private async Task<JToken> Send(object command, CancellationToken token)
            {
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(20));
                    await _worker.StandardInput.WriteLineAsync(JsonConvert.SerializeObject(command).AsMemory(), deadline.Token);
                    var line = await _worker.StandardOutput.ReadLineAsync(deadline.Token);
                    if (line == null) throw new EndOfStreamException("Chromium renderer exited.");
                    var reply = JObject.Parse(line);
                    if (reply["error"] != null) throw new InvalidOperationException((string)reply["error"]);
                    return reply["value"];
                }
            }

            public async Task<BrowserPageStateDto> UpdateAsync(BrowserCommandPayload command, BrowserPageStateDto state, CancellationToken token)
            {
                if (command.Action == BrowserCommandKind.Close) Dispose();
                if (command.Action != BrowserCommandKind.Attach) return state;
                if (_page != null) throw new InvalidOperationException("Close the current test page first.");
                _content = _projects.OpenBrowserContent(state.Target, token);
                var members = new Dictionary<string, string>();
                foreach (var member in _content.Members)
                {
                    using (var stream = _content.Open(member, token))
                    using (var bytes = new MemoryStream())
                    {
                        await stream.CopyToAsync(bytes, token);
                        members.Add(_content.Url(member), Convert.ToBase64String(bytes.ToArray()));
                    }
                }
                var start = new ProcessStartInfo("node") {
                    UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
                };
                start.ArgumentList.Add(Path.GetFullPath("tests/web/chromium-renderer.js"));
                _worker = Process.Start(start);
                await Send(new { method = "open", entry = _content.Url(_content.EntryPath), members }, token);
                _page = new BrowserPageHandle(state.OwnerScope.ChatId, state.SessionId, state.DocumentGeneration,
                    state.Title, false, state.BrowserTabId, state.OwnerScope, state.Target.ContentRevision, state.Target.SavedVersionId);
                state.Status = BrowserPageStatus.Ready;
                return state;
            }

            private void Exact(BrowserPageHandle target)
            {
                if (_page == null || !_page.Matches(target)) throw new InvalidOperationException("Stale test page.");
                _content.Validate();
            }

            public IReadOnlyList<BrowserPageHandle> TargetsFor(string chatId)
            { return _page != null && _page.ChatId == chatId ? new[] { _page } : Array.Empty<BrowserPageHandle>(); }

            public async Task<BrowserObservation> ReadAsync(BrowserPageHandle target, CancellationToken token)
            {
                Exact(target);
                _prepared = null;
                var result = (await Send(new { method = "read", id = Guid.NewGuid().ToString("N") }, token)).ToObject<BrowserObservation>();
                result.CapturedUtc = DateTime.UtcNow;
                result.SourceUrl = _content.Target.DisplayLocator;
                return _read = result;
            }

            public async Task PrepareAsync(BrowserPageHandle target, string revision, string id, BrowserActionRequest request, CancellationToken token)
            {
                Exact(target);
                _prepared = null;
                if (request.Action != "click" || _read == null || revision != ExternalBrowserResourceProvider.Revision(target, _read))
                    throw new InvalidOperationException("A click requires the current observation.");
                await Send(new { method = "prepare", observation = _read.ObservationId, id, request }, token);
                _prepared = id;
            }

            public async Task<BrowserActionResult> ActAsync(BrowserPageHandle target, string id, Action beforeDispatch,
                CancellationToken token, bool navigation = false)
            {
                Exact(target);
                if (navigation || string.IsNullOrEmpty(id) || id != _prepared) throw new InvalidOperationException("Stale preparation.");
                _prepared = null;
                _read = null;
                await Send(new { method = "admit", id }, token);
                token.ThrowIfCancellationRequested();
                beforeDispatch();
                return (await Send(new { method = "click", id }, token)).ToObject<BrowserActionResult>();
            }

            public void BlockActions(BrowserPageHandle target) { Exact(target); _prepared = null; _read = null; }
            public void PresentResult(BrowserPageHandle target, string id, BrowserActionEffect effect) { }
            public Task<BrowserMediaCapture> ReadMediaAsync(BrowserPageHandle target, CancellationToken token)
            { throw new NotSupportedException("This report check uses semantic text."); }
            public bool IsCaptureCurrent(BrowserMediaCapture capture) => false;
            public Task ResetAsync() { Dispose(); return Task.CompletedTask; }
            public void Dispose()
            {
                _page = null;
                _prepared = null;
                _read = null;
                _content?.Dispose();
                _content = null;
                if (_worker == null) return;
                _worker.StandardInput.Close();
                if (!_worker.WaitForExit(3000)) _worker.Kill(true);
                _worker.Dispose();
                _worker = null;
            }
        }

        private static int ChromiumReport(string file)
        {
            WithPluginPaths(paths => {
                var workspaces = new WorkspaceStore(paths);
                var workspace = workspaces.ConnectProject(Path.Combine(paths.Root, "report"), true);
                File.Copy(file, Path.Combine(workspace.RootPath, "index.html"));
                workspaces.SetHtmlProjectDefinition(workspace, null, new HtmlProjectDefinition {
                    EntryPath = "index.html", Members = new[] { "index.html" } });
                using (var projects = new PluginApplicationService(paths))
                using (var runtime = new LocalBrowserPageRuntime(request => projects.ResolveBrowserLocator(request),
                    null, renderer: new ChromiumReportRenderer(projects)))
                {
                    var owner = new BrowserOwnerScope { Kind = BrowserOwnerKind.User, ScopeId = "local" };
                    var token = CancellationToken.None;
                    var page = runtime.ExecuteAsync(new BrowserCommandPayload { Action = BrowserCommandKind.Open,
                        BrowserTabId = "report", OperationId = "report-open", OwnerScope = owner,
                        Locator = BrowserLocalLocator.ForProject(workspace.WorkspaceId, "index.html") }, token).GetAwaiter().GetResult();
                    var attached = runtime.ExecuteAsync(new BrowserCommandPayload { Action = BrowserCommandKind.Attach,
                        BrowserTabId = page.BrowserTabId, OperationId = page.OperationId, SessionId = page.SessionId,
                        Bounds = VisibleBrowserBounds() }, token).GetAwaiter().GetResult();
                    AssertEqual(BrowserPageStatus.Ready, attached.Status, attached.Message);
                    var handle = runtime.TargetsFor(owner.ChatId).Single();
                    var read = runtime.ReadAsync(handle, token).GetAwaiter().GetResult();
                    var click = new BrowserActionRequest { Action = "click", Name = read.Nodes.Single(n => n.Role == "button").Name,
                        Expect = new BrowserCondition { Kind = BrowserConditionKind.Text, Value = "North=150 South=100 West=110" } };
                    RuntimeThrows<InvalidOperationException>(() =>
                        runtime.PrepareAsync(handle, "stale", "old", click, token).GetAwaiter().GetResult());
                    runtime.PrepareAsync(handle, ExternalBrowserResourceProvider.Revision(handle, read), "show", click, token).GetAwaiter().GetResult();
                    var dispatches = 0;
                    var result = runtime.ActAsync(handle, "show", () => dispatches++, token).GetAwaiter().GetResult();
                    AssertEqual(BrowserActionEffect.VerifiedChange, result.Effect, result.Code);
                    RuntimeThrows<InvalidOperationException>(() => runtime.ActAsync(handle, "show", () => dispatches++, token).GetAwaiter().GetResult());
                    AssertEqual(1, dispatches, "a prepared click is single-use");
                    runtime.ExecuteAsync(new BrowserCommandPayload { Action = BrowserCommandKind.Close,
                        BrowserTabId = page.BrowserTabId, SessionId = page.SessionId }, token).GetAwaiter().GetResult();
                    RuntimeThrows<InvalidOperationException>(() => runtime.ReadAsync(handle, token).GetAwaiter().GetResult());
                }
            });
            Console.WriteLine("PASS Chromium report, verified click and closed session");
            return 0;
        }
    }
}
