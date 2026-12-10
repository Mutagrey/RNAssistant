using System;
using System.IO;
using System.Linq;

namespace RNAssistant.Core.Storage
{
    internal static class WorkspacePath
    {
        internal static bool TrySplit(string relativePath, bool forWrite, out string[] parts, out string error)
        {
            parts = null;
            if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
                relativePath.IndexOf(':') >= 0 || relativePath.Any(char.IsControl))
            {
                error = "A safe relative path is required.";
                return false;
            }
            var segments = relativePath.Replace('\\', '/').Split('/');
            if (segments.Any(part => part.Length == 0 || part == "." || part == ".." ||
                part.Equals(".rnassistant", StringComparison.OrdinalIgnoreCase) ||
                part.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                part.Equals(".codex", StringComparison.OrdinalIgnoreCase) ||
                part.StartsWith(".env", StringComparison.OrdinalIgnoreCase) ||
                part.EndsWith(".pem", StringComparison.OrdinalIgnoreCase) ||
                part.EndsWith(".key", StringComparison.OrdinalIgnoreCase) ||
                forWrite && (part.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase) ||
                    part.Equals("SKILL.md", StringComparison.OrdinalIgnoreCase))))
            {
                error = "Path escapes or modifies workspace control metadata.";
                return false;
            }
            parts = segments;
            error = null;
            return true;
        }
    }
}
