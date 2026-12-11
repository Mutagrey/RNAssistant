using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using System;
using RNAssistant.Office.Contracts;

namespace RNAssistant.Office.Services
{
    public static class ExternalBrowserPolicy
    {
        public const string ProbeUrl = "https://rna-browser-probe.invalid/index.html";
        internal const string HiddenPage = "The Browser tab is hidden or covered. Use browser.activate on this exact page and check input availability.";
        internal const string UserControl = "The user controls this page. Wait for the user to return control, then inspect the page.";
        internal const string UnknownEffect = "The previous Browser effect is unknown. The user must inspect the page and close its tab manually before further input.";

        internal static ResourceRequestException StaleObservation() =>
            new ResourceRequestException("The Browser observation expired. Inspect the current page or viewport with core.read.",
                "browser_observation_stale", false);

        internal static ResourceRequestException StalePreparation() =>
            new ResourceRequestException("The Browser preparation expired. Inspect the current page or viewport with core.read.",
                "browser_preparation_stale", false);

        internal static string SafeActionCode(string code)
        {
            switch (code)
            {
                case "browser_user_control": case "browser_site_denied": case "browser_navigation_changed":
                case "browser_effect_unknown": case "browser_observation_stale":
                case "browser_action_invalid": case "browser_observation_incomplete": case "browser_element_ambiguous":
                case "browser_element_stale": case "browser_element_not_interactable": case "browser_verification_already_present":
                case "browser_preparation_stale": case "browser_verification_failed": case "browser_verified": return code;
                case "browser_input_observed": case "postcondition_not_met": case "browser_readback_unavailable":
                case "browser_navigation_verified": case "browser_page_closed": return code;
                case "browser_dialog_answered": case "waiting_for_dialog": return code;
                case "browser_download_completed": case "browser_download_in_progress": return code;
                default: return "browser_action_failed";
            }
        }

        public static void RequireAccess(string url)
        {
            var uri = new Uri(NavigationUrl(url));
            if (uri.AbsoluteUri == ProbeUrl) return; // Exact packaged fixture, answered in-process.
            throw ExternalBrowserResourceProvider.Error("Browser поддерживает только локальные страницы. Внешняя сеть недоступна.", "browser_site_denied");
        }

        public static string NavigationUrl(string value)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(value) || value.Length > 8192 ||
                !Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidOperationException("Введите HTTP(S)-адрес без имени пользователя и пароля.");
            return uri.AbsoluteUri;
        }

        public static bool ValidBounds(BrowserBoundsDto bounds)
        {
            if (bounds == null) return false;
            if (!bounds.Visible) return true;
            var values = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, bounds.ViewportWidth, bounds.ViewportHeight };
            foreach (var value in values)
                if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 32768) return false;
            return bounds.Width >= 1 && bounds.Height >= 1 && bounds.ViewportWidth >= 1 && bounds.ViewportHeight >= 1 &&
                bounds.X + bounds.Width <= bounds.ViewportWidth + 1 && bounds.Y + bounds.Height <= bounds.ViewportHeight + 1;
        }
    }
}
