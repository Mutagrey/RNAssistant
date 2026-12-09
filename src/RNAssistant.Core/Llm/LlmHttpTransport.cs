using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Llm
{
    internal static class LlmHttpTransport
    {
        public const int MaxResponseBodyBytes = 32 * 1024 * 1024;
        public const int MaxErrorBodyBytes = 128 * 1024;
        public const int MaxModelsConfigBytes = 8 * 1024 * 1024;
        private const int MaxRequestBodyBytes = 96 * 1024 * 1024;
        private static readonly HttpClient Client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        private static readonly HttpClient CatalogClient = new HttpClient(new HttpClientHandler { UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        static LlmHttpTransport()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public static async Task<HttpResponseMessage> SendCompletionAsync(
            Uri uri,
            HttpContent content,
            AppSettings settings,
            string apiKey,
            string accept,
            CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, uri))
            {
                request.Content = content;
                ApplyHeaders(request, settings, apiKey, accept);
                return await SendAsync(Client, request, cancellationToken).ConfigureAwait(false);
            }
        }

        public static async Task<HttpResponseMessage> GetCatalogAsync(Uri uri, CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                return await SendAsync(CatalogClient, request, cancellationToken).ConfigureAwait(false);
            }
        }

        private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
        {
#pragma warning disable SYSLIB0014
            ServicePointManager.FindServicePoint(request.RequestUri).ConnectionLeaseTimeout = 5 * 60 * 1000;
#pragma warning restore SYSLIB0014
            return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }

        public static byte[] SerializeJson(JObject body)
        {
            using (var output = new MemoryStream())
            {
                using (var textWriter = new StreamWriter(output, new UTF8Encoding(false), 8192, true))
                using (var jsonWriter = new JsonTextWriter(textWriter) { Formatting = Formatting.None })
                {
                    (body ?? new JObject()).WriteTo(jsonWriter);
                    jsonWriter.Flush();
                }

                if (output.Length > MaxRequestBodyBytes)
                {
                    throw new LlmRequestException(
                        LlmFailureKind.RequestTooLarge,
                        "LLM request body exceeds the 96 MB safety limit.");
                }
                return output.ToArray();
            }
        }

        public static HttpContent CreateJsonContent(byte[] utf8Bytes)
        {
            utf8Bytes = utf8Bytes ?? new byte[0];
            if (utf8Bytes.LongLength > MaxRequestBodyBytes)
            {
                throw new LlmRequestException(
                    LlmFailureKind.RequestTooLarge,
                    "LLM request body exceeds the 96 MB safety limit.");
            }
            var result = new ByteArrayContent(utf8Bytes);
            result.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            return result;
        }

        public static async Task<string> ReadContentAsStringAsync(
            HttpContent content,
            int maxBytes,
            CancellationToken cancellationToken,
            Action firstBytesRead = null)
        {
            if (content == null) return string.Empty;
            if (content.Headers.ContentLength.HasValue && content.Headers.ContentLength.Value > maxBytes)
            {
                throw TooLarge();
            }

            using (var stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (cancellationToken.Register(state => ((Stream)state).Dispose(), stream))
            using (var output = new MemoryStream())
            {
                var buffer = new byte[8192];
                var firstBytesReported = false;
                try
                {
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
                        if (read <= 0) break;
                        if (!firstBytesReported)
                        {
                            firstBytesReported = true;
                            try { if (firstBytesRead != null) firstBytesRead(); }
                            catch { }
                        }
                        if (output.Length + read > maxBytes) throw TooLarge();
                        output.Write(buffer, 0, read);
                    }
                }
                catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                catch (IOException) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                var encoding = ResponseEncoding(content);
                return encoding.GetString(output.GetBuffer(), 0, (int)output.Length);
            }
        }

        public static LlmFailureKind FailureKind(HttpStatusCode statusCode, string body, LlmRequestOptions options)
        {
            var status = (int)statusCode;
            if (status == 429) return LlmFailureKind.RateLimited;
            if (status >= 500) return LlmFailureKind.TransientServer;
            if (IsResponseFormatUnsupported(status, body, options)) return LlmFailureKind.ResponseFormatUnsupported;
            return LlmFailureKind.Http;
        }

        private static void ApplyHeaders(HttpRequestMessage request, AppSettings settings, string apiKey, string accept)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }

            foreach (var header in settings.CustomHeaders ?? new Dictionary<string, string>())
            {
                if (string.IsNullOrWhiteSpace(header.Key) || string.IsNullOrWhiteSpace(header.Value)) continue;
                if (string.Equals(header.Key, "User-Agent", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    if (request.Content != null) request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(header.Value);
                    continue;
                }
                if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Custom header cannot be set manually: " + header.Key);
                }
                request.Headers.Remove(header.Key);
                if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value))
                {
                    throw new InvalidOperationException("Custom header is not valid for request headers: " + header.Key);
                }
            }
        }

        private static Encoding ResponseEncoding(HttpContent content)
        {
            var charset = content.Headers.ContentType == null ? null : content.Headers.ContentType.CharSet;
            if (!string.IsNullOrWhiteSpace(charset))
            {
                try { return Encoding.GetEncoding(charset.Trim('"')); }
                catch (ArgumentException) { }
            }
            return Encoding.UTF8;
        }

        private static LlmRequestException TooLarge()
        {
            return new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response exceeds the configured safety limit.");
        }

        private static bool IsResponseFormatUnsupported(int statusCode, string body, LlmRequestOptions options)
        {
            if (options == null ||
                !string.Equals(options.ResponseFormat, LlmResponseFormats.JsonSchema, StringComparison.OrdinalIgnoreCase) ||
                statusCode != 400 && statusCode != 404 && statusCode != 422)
            {
                return false;
            }
            var value = body ?? string.Empty;
            // A malformed supplied schema is a request error, not evidence that the
            // endpoint lacks structured-output support. Keep its HTTP diagnostic.
            if (value.IndexOf("invalid schema", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("schema is invalid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("schema validation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("unsupported schema keyword", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("unsupported keyword", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            var mentionsFormat = value.IndexOf("response_format", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("json_schema", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("structured output", StringComparison.OrdinalIgnoreCase) >= 0;
            var rejected = value.IndexOf("unsupported", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("not support", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("unknown response_format", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("unknown parameter: response_format", StringComparison.OrdinalIgnoreCase) >= 0;
            return mentionsFormat && rejected;
        }

    }
}
