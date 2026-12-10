using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RNAssistant.MockDemo
{
    // Only a reconnect window. A new document boot reads the normal application snapshots.
    internal sealed class BridgeEventStream
    {
        private readonly Queue<(long Number, string Json)> _recent = new Queue<(long, string)>();
        private TaskCompletionSource<bool> _changed = Signal();
        private long _sequence;
        private int _characters;

        private static TaskCompletionSource<bool> Signal()
        {
            return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public long Cursor { get { lock (_recent) return _sequence; } }

        public void Publish(string json)
        {
            lock (_recent)
            {
                _recent.Enqueue((++_sequence, json));
                _characters += json.Length;
                while (_recent.Count > 1 && (_recent.Count > 512 || _characters > 4 * 1024 * 1024))
                    _characters -= _recent.Dequeue().Json.Length;
                _changed.TrySetResult(true);
                _changed = Signal();
            }
        }

        public async Task ServeAsync(HttpListenerContext context, CancellationToken token)
        {
            var response = context.Response;
            var requested = context.Request.Headers["Last-Event-ID"] ?? context.Request.QueryString["after"];
            if (!long.TryParse(requested, NumberStyles.None, CultureInfo.InvariantCulture, out var cursor))
            {
                response.StatusCode = 400;
                response.Close();
                return;
            }
            response.ContentType = "text/event-stream; charset=utf-8";
            response.Headers["Cache-Control"] = "no-store";
            response.SendChunked = true;
            await WriteAsync(response, ": connected\n\n", token);
            while (!token.IsCancellationRequested)
            {
                (long Number, string Json)[] batch;
                Task next;
                lock (_recent)
                {
                    bool gap = cursor > _sequence || (_recent.Count != 0 && cursor < _recent.Peek().Number - 1);
                    batch = gap ? null : _recent.Where(item => item.Number > cursor).Take(32).ToArray();
                    next = _changed.Task;
                }
                if (batch == null)
                {
                    await WriteAsync(response, "event: resync\ndata: {}\n\n", token);
                    break;
                }
                if (batch.Length == 0)
                {
                    try { await next.WaitAsync(TimeSpan.FromSeconds(5), token); }
                    catch (TimeoutException) { await WriteAsync(response, ": heartbeat\n\n", token); }
                    continue;
                }
                foreach (var item in batch)
                {
                    string lines = item.Json.Replace("\r", "").Replace("\n", "\ndata: ");
                    await WriteAsync(response, "id: " + item.Number + "\ndata: " + lines + "\n\n", token);
                    cursor = item.Number;
                }
            }
            response.Close();
        }

        private static async Task WriteAsync(HttpListenerResponse response, string value, CancellationToken token)
        {
            await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(value), token);
            await response.OutputStream.FlushAsync(token);
        }
    }
}
