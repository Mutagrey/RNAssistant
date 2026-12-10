using System;
using System.IO;

namespace RNAssistant.MockDemo
{
    internal sealed class DemoOptions
    {
        public string Host { get; set; }
        public int Port { get; set; }
        public string DataRoot { get; set; }
        public bool Reset { get; set; }
        public string LiveModel { get; private set; }
        public string LiveEndpoint { get; private set; }
        public bool LiveWorkspace { get; private set; }
        public bool PlainChat { get; private set; }
        private bool HtmlComparison { get; set; }
        public int LiveContextTokens => HtmlComparison ? 262144 : 32768;
        public int LiveOutputTokens => HtmlComparison ? 12288 : 4096;
        public bool AutoConfirm { get; private set; } = true;
        public bool SelfTest { get; set; }
        public bool UnifiedAgentTest { get; set; }
        public bool ArtifactCommitTest { get; set; }

        public DemoOptions()
        {
            Host = "Excel";
            Port = 5179;
            DataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rnassistant-mock-demo");
        }

        public static DemoOptions Parse(string[] args)
        {
            var options = new DemoOptions();
            var live = false;
            var explicitRoot = false;
            for (var i = 0; i < (args == null ? 0 : args.Length); i++)
            {
                var arg = args[i] ?? string.Empty;
                if (string.Equals(arg, "--host", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    options.Host = NormalizeHost(args[++i]);
                }
                else if (string.Equals(arg, "--port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int port;
                    if (int.TryParse(args[++i], out port) && port > 0)
                    {
                        options.Port = port;
                    }
                }
                else if (string.Equals(arg, "--data-root", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    options.DataRoot = ExpandHome(args[++i]);
                    explicitRoot = true;
                }
                else if (arg == "--live") live = true;
                else if (arg == "--html-comparison") options.HtmlComparison = true;
                else if (arg == "--manual-confirm") options.AutoConfirm = false;
                else if (arg == "--live-workspace" || arg == "--plain-chat")
                {
                    options.PlainChat = arg == "--plain-chat";
                    live = true;
                    options.LiveWorkspace = true;
                }
                else if (string.Equals(arg, "--reset", StringComparison.OrdinalIgnoreCase))
                {
                    options.Reset = true;
                }
                else if (string.Equals(arg, "--self-test", StringComparison.OrdinalIgnoreCase))
                {
                    options.SelfTest = true;
                }
                else if (string.Equals(arg, "--unified-agent-test", StringComparison.OrdinalIgnoreCase))
                {
                    options.UnifiedAgentTest = true;
                }
                else if (string.Equals(arg, "--artifact-commit-test", StringComparison.OrdinalIgnoreCase))
                {
                    options.ArtifactCommitTest = true;
                }
            }

            if (options.HtmlComparison && !options.LiveWorkspace)
                throw new ArgumentException("--html-comparison requires --live-workspace or --plain-chat.");
            if (live)
            {
                if (!explicitRoot || options.Reset || Directory.Exists(options.DataRoot))
                    throw new ArgumentException("--live requires a new --data-root directory.");
                options.LiveModel = Environment.GetEnvironmentVariable("RNA_MODEL");
                options.LiveEndpoint = Environment.GetEnvironmentVariable("RNA_BASE_URL");
                if (string.IsNullOrWhiteSpace(options.LiveModel) ||
                    !Uri.TryCreate(options.LiveEndpoint, UriKind.Absolute, out var endpoint) ||
                    endpoint.Scheme != Uri.UriSchemeHttp || endpoint.Host != "127.0.0.1" || endpoint.UserInfo.Length != 0)
                    throw new ArgumentException("Set RNA_MODEL and a loopback HTTP RNA_BASE_URL.");
            }
            return options;
        }

        public string BaseUrl
        {
            get { return "http://127.0.0.1:" + Port; }
        }

        private static string NormalizeHost(string value)
        {
            if (string.Equals(value, "Word", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "PowerPoint", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "Outlook", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(value, "PowerPoint", StringComparison.OrdinalIgnoreCase))
                {
                    return "PowerPoint";
                }

                return string.Equals(value, "Outlook", StringComparison.OrdinalIgnoreCase) ? "Outlook" : "Word";
            }

            return "Excel";
        }

        private static string ExpandHome(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !value.StartsWith("~", StringComparison.Ordinal))
            {
                return value;
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                value.TrimStart('~').TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }
    }
}
