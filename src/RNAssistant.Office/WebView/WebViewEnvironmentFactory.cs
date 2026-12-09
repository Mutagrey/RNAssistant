using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using RNAssistant.Application;

namespace RNAssistant.Office.WebView
{
    internal static class WebViewEnvironmentFactory
    {
        internal static Task<CoreWebView2Environment> CreateAsync(string browserFolder, string profile)
        {
            var options = new CoreWebView2EnvironmentOptions
            {
                AdditionalBrowserArguments = BrowserNetworkPolicy.BrowserArguments,
                // Keep crash handling local. WebView2 diagnostic data has separate OS policy.
                IsCustomCrashReportingEnabled = true
            };
            return CoreWebView2Environment.CreateAsync(browserFolder, profile, options);
        }
    }
}
