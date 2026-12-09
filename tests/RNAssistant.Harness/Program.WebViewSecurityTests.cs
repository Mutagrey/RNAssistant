using RNAssistant.Office.Contracts;
using RNAssistant.Office.WebView;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void WebViewResourceDetach()
        {
            var pending = new WebResourceDeferrals();
            var completed = 0;
            var rejected = 0;
            System.Action first = () => { completed++; throw new System.InvalidOperationException("closed native handle"); };
            System.Action second = () => completed++;
            System.Action normal = () => completed++;
            pending.Add(first, () => { rejected++; throw new System.ObjectDisposedException("view"); });
            pending.Add(second, () => rejected++);
            pending.Add(normal, () => rejected++);
            pending.Complete(normal);
            pending.RejectAll();
            pending.RejectAll();
            pending.Complete(first);
            pending.Complete(second);
            AssertEqual(2, rejected, "detach refuses only outstanding requests");
            AssertEqual(3, completed, "native errors and late results cannot skip or repeat completion");
        }

        private static void WebViewSecurityRestrictsMessagesAndNavigation()
        {
            const string trusted = "file:///C:/RNAssistant/web/index.html";

            AssertTrue(WebViewSecurityPolicy.IsTrustedDocument(trusted + "#chat", trusted), "trusted source with fragment");
            AssertTrue(!WebViewSecurityPolicy.IsTrustedDocument("https://example.com/index.html", trusted), "external message source rejected");
            AssertTrue(WebViewSecurityPolicy.CanNavigateTopLevel(trusted, trusted), "app navigation");
            AssertTrue(!WebViewSecurityPolicy.CanNavigateTopLevel("https://example.com", trusted), "external top navigation rejected");
            AssertTrue(WebViewSecurityPolicy.CanNavigateFrame("about:srcdoc#preview"), "srcdoc frame navigation");
            AssertTrue(!WebViewSecurityPolicy.CanNavigateFrame("https://example.com/frame"), "external frame navigation rejected");

            var cancellations = new BridgeRequestCancellationRegistry();
            var source = cancellations.Create("request-1", BridgeOperationCatalog.Resolve("editMessage"));
            AssertTrue(source != null, "long bridge request tracked");
            AssertTrue(cancellations.Cancel("request-1"), "tracked bridge request cancelled");
            AssertTrue(source.IsCancellationRequested, "bridge cancellation token signalled");
            cancellations.Release("request-1", source);
            AssertTrue(!cancellations.Cancel("request-1"), "released bridge request removed");

            foreach (var type in new[] { "beginChatResourceUpload", "completeChatResourceUpload", "exportChatTrajectory", "getChatEventPayload", "getVbaModule", "beginVbaModuleUpload", "saveVbaModule", "createVbaModule", "readSkillSource", "beginSkillMutationUpload", "beginToolMutationUpload", "saveTools", "saveSkills", "saveSkillReference" })
            {
                var uploadSource = cancellations.Create(type, BridgeOperationCatalog.Resolve(type));
                AssertTrue(uploadSource != null && cancellations.Cancel(type) && uploadSource.IsCancellationRequested,
                    "upload control lifecycle participates in bridge cancellation");
                cancellations.Release(type, uploadSource);
            }

            var shutdownSource = cancellations.Create("request-2", BridgeOperationCatalog.Resolve("confirmAgentTool"));
            cancellations.Dispose();
            AssertTrue(shutdownSource.IsCancellationRequested, "bridge disposal cancels active requests");
            cancellations.Release("request-2", shutdownSource);
        }
    }
}
