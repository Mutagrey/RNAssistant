using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Harness;

namespace RNAssistant.MockDemo
{
    internal sealed class MockDemoServer
    {
        private readonly DemoOptions _options;
        private readonly MockBridgeHost _bridgeHost;
        private readonly string _webRoot;
        private HttpListener _listener;
        private readonly string _instance = Guid.NewGuid().ToString("N");

        public MockDemoServer(DemoOptions options, MockBridgeHost bridgeHost, string webRoot)
        {
            _options = options;
            _bridgeHost = bridgeHost;
            _webRoot = webRoot;
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add(_options.BaseUrl + "/");
            _listener.Start();

            Console.WriteLine("RNAssistant mock demo");
            Console.WriteLine("Host: " + (_options.LiveWorkspace ? "Workspace / Chromium" : _options.Host));
            Console.WriteLine("Data: " + _options.DataRoot);
            Console.WriteLine("URL:  " + _options.BaseUrl + "/");
            Console.WriteLine("Models: " + (_options.LiveModel ?? string.Join(", ", ScriptedDemoLlm.ModelIds)));
            Console.WriteLine("Press Ctrl+C to stop.");

            using (cancellationToken.Register(delegate { Stop(); }))
            {
                while (_listener != null && _listener.IsListening && !cancellationToken.IsCancellationRequested)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await _listener.GetContextAsync().ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (HttpListenerException)
                    {
                        break;
                    }

                    _ = Task.Run(() => HandleContextAsync(context, cancellationToken));
                }
            }
        }

        public void Stop()
        {
            if (_listener == null)
            {
                return;
            }

            try
            {
                _listener.Stop();
                _listener.Close();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                _listener = null;
            }
        }

        private async Task HandleContextAsync(HttpListenerContext context, CancellationToken token)
        {
            try
            {
                var method = context.Request.HttpMethod ?? "GET";
                var path = context.Request.Url == null ? "/" : context.Request.Url.AbsolutePath;
                var origin = context.Request.Headers["Origin"];
                if (context.Request.Url?.GetLeftPart(UriPartial.Authority) != _options.BaseUrl ||
                    (origin != null && origin != _options.BaseUrl) ||
                    (method == "POST" && context.Request.Headers["X-Mock-Instance"] != _instance))
                {
                    WriteText(context, 403, "Forbidden", "text/plain");
                    return;
                }
                context.Response.Headers["X-Frame-Options"] = "DENY";
                context.Response.Headers["Cache-Control"] = "no-store";
                if (method == "GET" && path == "/events/" + _instance)
                {
                    try { await _bridgeHost.Events.ServeAsync(context, token); }
                    catch (IOException) { context.Response.Abort(); }
                    return;
                }
                if (method == "POST" && path == "/preview" && _bridgeHost.Renderer != null)
                {
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                    {
                        var request = JsonConvert.DeserializeObject<ChromiumPreviewRequest>(await reader.ReadToEndAsync());
                        var image = await _bridgeHost.Renderer.PreviewAsync(request, token);
                        context.Response.ContentType = "image/png";
                        context.Response.ContentLength64 = image.Length;
                        await context.Response.OutputStream.WriteAsync(image, token);
                        context.Response.Close();
                    }
                    return;
                }
                if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(path, "/bridge", StringComparison.OrdinalIgnoreCase))
                {
                    await HandleBridgeAsync(context).ConfigureAwait(false);
                    return;
                }

                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    WriteText(context, 405, "Method not allowed", "text/plain");
                    return;
                }

                if (path == "/" || string.Equals(path, "/index.html", StringComparison.OrdinalIgnoreCase))
                {
                    WriteIndex(context);
                    return;
                }

                if (string.Equals(path, "/mock-bridge.js", StringComparison.OrdinalIgnoreCase))
                {
                    WriteText(context, 200, MockBridgeScript.Script, "application/javascript");
                    return;
                }

                if (path == "/mock-browser.js" && _options.LiveWorkspace)
                {
                    using (var reader = new StreamReader(typeof(MockDemoServer).Assembly
                        .GetManifestResourceStream("RNAssistant.MockDemo.mock-browser.js")))
                        WriteText(context, 200, reader.ReadToEnd(), "application/javascript");
                    return;
                }

                if (string.Equals(path, "/v1/models", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(path, "/config/models.json", StringComparison.OrdinalIgnoreCase))
                {
                    var model = _options.LiveModel;
                    var catalog = model == null ? ScriptedDemoLlm.CatalogJson() : JsonConvert.SerializeObject(new {
                        default_model = model, models = new[] { new {
                            value = model, title = model, max_context_tokens = _options.LiveContextTokens,
                            max_tokens = _options.LiveOutputTokens, temperature = 0
                        } }
                    });
                    WriteText(context, 200, catalog, "application/json");
                    return;
                }

                WriteStatic(context, path);
            }
            catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException || token.IsCancellationRequested)
            {
                Abort(context);
            }
            catch (Exception ex)
            {
                try { WriteText(context, 500, ex.Message, "text/plain"); }
                catch (Exception sendError) when (sendError is HttpListenerException || sendError is IOException ||
                    sendError is InvalidOperationException) { Abort(context); }
            }
        }

        private static void Abort(HttpListenerContext context)
        {
            try { context.Response.Abort(); }
            catch (ObjectDisposedException) { }
        }

        private async Task HandleBridgeAsync(HttpListenerContext context)
        {
            string body;
            using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
            {
                body = await reader.ReadToEndAsync().ConfigureAwait(false);
            }

            var packet = await _bridgeHost.HandleAsync(body).ConfigureAwait(false);
            WriteText(context, 200, JsonConvert.SerializeObject(packet), "application/json");
        }

        private void WriteIndex(HttpListenerContext context)
        {
            var indexPath = Path.Combine(_webRoot, "index.html");
            var html = File.ReadAllText(indexPath);
            html = html.Replace("connect-src https://rnassistant.local-resource/v1/;", "connect-src 'self' https://rnassistant.local-resource/v1/;");
            var scripts = "<script src=\"/mock-bridge.js\" data-instance=\"" + _instance +
                "\" data-cursor=\"" + _bridgeHost.Events.Cursor + "\" data-plain-chat=\"" +
                (_options.PlainChat ? _bridgeHost.ChatId : "") + "\"></script>\n";
            if (_options.LiveWorkspace)
                scripts += "<script src=\"/mock-browser.js\" data-workspace=\"" + WebUtility.HtmlEncode(_bridgeHost.WorkspaceId) +
                    "\" data-chat=\"" + WebUtility.HtmlEncode(_bridgeHost.ChatId) + "\"></script>\n";
            html = html.Replace(
                "<script src=\"js/app-core.js",
                scripts + "  <script src=\"js/app-core.js");
            WriteText(context, 200, html, "text/html; charset=utf-8");
        }

        private void WriteStatic(HttpListenerContext context, string path)
        {
            var relative = Uri.UnescapeDataString((path ?? string.Empty).TrimStart('/')).Replace('/', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(relative) ||
                relative.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                Path.IsPathRooted(relative))
            {
                WriteText(context, 404, "Not found", "text/plain");
                return;
            }

            var file = Path.Combine(_webRoot, relative);
            if (!File.Exists(file))
            {
                WriteText(context, 404, "Not found", "text/plain");
                return;
            }

            var bytes = File.ReadAllBytes(file);
            context.Response.StatusCode = 200;
            context.Response.ContentType = ContentType(file);
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }

        private static void WriteText(HttpListenerContext context, int statusCode, string text, string contentType)
        {
            var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = contentType;
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }

        private static string ContentType(string path)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            switch (extension)
            {
                case ".html":
                    return "text/html; charset=utf-8";
                case ".js":
                    return "application/javascript";
                case ".css":
                    return "text/css";
                case ".json":
                    return "application/json";
                case ".svg":
                    return "image/svg+xml";
                case ".png":
                    return "image/png";
                case ".woff":
                    return "font/woff";
                case ".woff2":
                    return "font/woff2";
                default:
                    return "application/octet-stream";
            }
        }
    }
}
