using System;
using System.Diagnostics;
using System.IO;

namespace RNAssistant.Office.Services
{
    public static class DocumentOpenService
    {
        internal static bool RequiresShell(string path, string documentHost, string currentHost)
        {
            if (IsWebAddress(path)) return true;
            var host = LocalDocumentHost(path);
            if (host == null || !string.Equals(host, documentHost, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Путь или формат документа не соответствует чату. Откройте файл вручную.");
            return !string.Equals(host, currentHost, StringComparison.OrdinalIgnoreCase);
        }

        internal static void OpenConfirmed(string path, string confirmedPath)
        {
            if (!IsAvailable(path) || !string.Equals(path, confirmedPath, StringComparison.Ordinal))
                throw new InvalidOperationException("Адрес изменился или недоступен. Повторите открытие документа.");
            OpenWithShell(path, "Не удалось открыть документ. Откройте файл вручную.");
        }

        public static void OpenFolder(string path)
        {
            if (!Directory.Exists(path))
            {
                throw new InvalidOperationException("Папка недоступна.");
            }

            OpenWithShell(path, "Не удалось открыть папку.");
        }

        public static void OpenContainingFolder(string documentPath)
        {
            Uri location;
            if (!Uri.TryCreate(documentPath, UriKind.Absolute, out location) ||
                !location.IsFile || !Path.IsPathRooted(documentPath))
            {
                throw new InvalidOperationException("У документа нет локальной папки.");
            }

            OpenFolder(Path.GetDirectoryName(documentPath));
        }

        private static void OpenWithShell(string path, string errorMessage)
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(errorMessage, ex);
            }
        }

        public static bool IsAvailable(string path)
        {
            return IsWebAddress(path) || LocalDocumentHost(path) != null;
        }

        private static bool IsWebAddress(string path)
        {
            Uri uri;
            return SafeDisplayPath(path) && Uri.TryCreate(path, UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                uri.UserInfo.Length == 0 && path.IndexOf('"') < 0 && path.IndexOf('\\') < 0;
        }

        private static bool SafeDisplayPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path != path.Trim()) return false;
            foreach (var ch in path)
                if (char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format)
                    return false;
            return true;
        }

        private static string LocalDocumentHost(string path)
        {
            if (!SafeDisplayPath(path) || path.Length < 3 || !Uri.TryCreate(path, UriKind.Absolute, out var uri) ||
                !uri.IsFile || uri.IsUnc || !Path.IsPathRooted(path) || path.IndexOf(':', 2) >= 0 ||
                Path.DirectorySeparatorChar == '\\' && path[1] != ':' || !File.Exists(path)) return null;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".xls": case ".xlsx": case ".xlsm": case ".xlsb": return "Excel";
                case ".doc": case ".docx": case ".docm": return "Word";
                case ".ppt": case ".pptx": case ".pptm": return "PowerPoint";
                default: return null;
            }
        }

        public static bool SamePath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            Uri leftUri;
            Uri rightUri;
            if (Uri.TryCreate(left.Trim(), UriKind.Absolute, out leftUri) &&
                Uri.TryCreate(right.Trim(), UriKind.Absolute, out rightUri) &&
                (string.Equals(leftUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(leftUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) &&
                (string.Equals(rightUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(rightUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return Uri.Compare(
                    leftUri,
                    rightUri,
                    UriComponents.HttpRequestUrl,
                    UriFormat.SafeUnescaped,
                    StringComparison.OrdinalIgnoreCase) == 0;
            }

            return string.Equals(NormalizeFilePath(left), NormalizeFilePath(right), StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeFilePath(string path)
        {
            return (path ?? string.Empty).Trim().TrimEnd('\\', '/').Replace('/', '\\');
        }
    }
}
