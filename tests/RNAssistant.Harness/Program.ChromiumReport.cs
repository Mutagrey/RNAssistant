using System;
using System.IO;
using System.Linq;
using System.Threading;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Services;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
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
                    null, renderer: new ChromiumReportRenderer(projects.OpenBrowserContent)))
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
