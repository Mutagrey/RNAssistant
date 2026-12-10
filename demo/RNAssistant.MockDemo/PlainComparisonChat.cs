using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.WebView;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.MockDemo
{
    // An external, two-turn text baseline. The Workspace supplies the addressed
    // panel and its normal bridge authorization. No agent run or tool is created.
    internal sealed class PlainComparisonChat : IDisposable
    {
        private readonly object _sync = new object();
        private readonly string _workspace, _chat, _root;
        private readonly AppSettings _settings;
        private readonly Action<string> _notify;
        private readonly List<ChatMessage> _history = new List<ChatMessage>();
        private readonly Dictionary<string, WorkspaceInputReceipt> _receipts = new Dictionary<string, WorkspaceInputReceipt>();
        private readonly StringBuilder _stream = new StringBuilder();
        private CancellationTokenSource _active;
        private long _revision;
        private string _id, _error, _status = "idle";
        private DateTime _nextUpdate;

        internal PlainComparisonChat(AppDataPaths paths, string endpoint, string workspace, string chat, Action<string> notify)
        {
            _workspace = workspace;
            _chat = chat;
            _notify = notify;
            _root = Directory.CreateDirectory(Path.Combine(paths.Root, "plain")).FullName;
            _settings = new SettingsService(paths).Load();
            _settings.BaseUrl = endpoint;
        }

        internal async Task<string> HandleAsync(AssistantWebBridge bridge, string json)
        {
            var request = JsonConvert.DeserializeObject<BridgeRequest>(json);
            var operation = request.Type;
            if (operation != "getProjectChat" && operation != "submitProjectChat" && operation != "cancelProjectChat")
                return await bridge.HandleMessageAsync(json).ConfigureAwait(false);

            var address = request.Payload.ToObject<ProjectChatRequest>();
            if (address.WorkspaceId != _workspace || address.SessionId != _chat)
                return Failure(request.Id, "Для сравнения доступен только исходный чат.");
            // Validate the exact bridge token, contract and session before accepting text.
            request.Type = "getProjectChat";
            request.Payload = JObject.FromObject(new ProjectChatRequest { WorkspaceId = _workspace, SessionId = _chat });
            var raw = await bridge.HandleMessageAsync(request).ConfigureAwait(false);
            var response = JsonConvert.DeserializeObject<BridgeResponse>(raw);
            if (!response.Ok) return raw;
            var snapshot = ((JToken)response.Payload).ToObject<ProjectChatStateDto>();
            lock (_sync)
            {
                try
                {
                    if (operation == "submitProjectChat") snapshot.InputReceipt = Submit(address.Input);
                    if (operation == "cancelProjectChat" && _active != null && address.RunId == _id) _active.Cancel();
                    if (operation == "getProjectChat" && address.ReceiptRequestId != null &&
                        _receipts.TryGetValue(address.ReceiptRequestId, out var receipt))
                        snapshot.InputReceipt = receipt;
                    var messages = _history.Select(ChatMessageViewDto.From).ToList();
                    if (_active != null && _stream.Length > 0)
                        messages.Add(new ChatMessageViewDto { Id = _id + "-stream-" + _revision, Role = "assistant",
                            Content = "````text\n" + _stream + "\n````" });
                    if (_error != null)
                        messages.Add(new ChatMessageViewDto { Id = _id + "-error", Role = "system", Content = _error });
                    snapshot.Messages = messages;
                    snapshot.MessageTotalCount = messages.Count;
                    snapshot.State.Revision += _revision;
                    snapshot.State.Status = _status;
                    snapshot.State.RunId = _id;
                    snapshot.State.Model = _settings.Model;
                    response.Payload = snapshot;
                    return JsonConvert.SerializeObject(response);
                }
                catch (Exception error) { return Failure(request.Id, error.Message); }
            }
        }

        private static string Failure(string id, string message)
        {
            return JsonConvert.SerializeObject(new BridgeResponse { Id = id, Ok = false, Error = message });
        }

        private WorkspaceInputReceipt Submit(WorkspaceSubmitInputRequest input)
        {
            if (input == null || input.SessionId != _chat || string.IsNullOrWhiteSpace(input.RequestId) ||
                string.IsNullOrWhiteSpace(input.Message) || input.EditMessageId != null || input.Answers != null ||
                input.Enqueue || input.SteerRunId != null || input.ResourceDraftIds?.Count > 0)
                throw new InvalidOperationException("Обычный чат принимает только новое текстовое сообщение.");
            if (_receipts.TryGetValue(input.RequestId, out var prior))
            {
                if (_history.Single(m => m.Id == prior.InputId).Content != input.Message)
                    throw new InvalidOperationException("Этот идентификатор уже использован для другого сообщения.");
                return prior;
            }
            if (_active != null || _history.Count != _receipts.Count * 2 || _status == "cancelled" || _receipts.Count >= 2)
                throw new InvalidOperationException("Дождитесь завершения ответа. В одной пробе доступны две подачи.");
            var directory = Directory.CreateDirectory(Path.Combine(_root, (_receipts.Count + 1).ToString())).FullName;
            File.WriteAllText(Path.Combine(directory, "user.txt"), input.Message);
            _error = null;
            _id = Guid.NewGuid().ToString("N");
            _history.Add(new ChatMessage { Id = _id + "-user", Role = "user", Content = input.Message, CreatedUtc = DateTime.UtcNow });
            _active = new CancellationTokenSource();
            _stream.Clear();
            _status = "running";
            var receipt = new WorkspaceInputReceipt { SessionId = _chat, RequestId = input.RequestId, InputId = _id + "-user",
                RunId = _id, AcceptedSequence = ++_revision, AcceptedCursor = _id, DeliveryRecorded = true };
            _receipts.Add(input.RequestId, receipt);
            var messages = _history.ToArray();
            var token = _active.Token;
            _ = Task.Run(() => CompleteAsync(messages, directory, token));
            return receipt;
        }

        private async Task CompleteAsync(ChatMessage[] messages, string directory, CancellationToken token)
        {
            string error = null;
            LlmCompletionResult answer = null;
            try
            {
                answer = await new LlmClient(null).CompleteAsync(_settings, messages,
                    new LlmRequestOptions { ResponseFormat = LlmResponseFormats.Text, ReasoningEnabled = false },
                    Stream, token).ConfigureAwait(false);
                File.WriteAllText(Path.Combine(directory, "assistant.txt"), answer.Content ?? "");
                File.WriteAllText(Path.Combine(directory, "termination.txt"), answer.Termination.ToString());
                if (answer.Termination != LlmCompletionTermination.Completed || answer.NativeToolCallsObserved ||
                    !string.IsNullOrEmpty(answer.RefusalContent) || string.IsNullOrWhiteSpace(answer.Content))
                    error = "Ответ модели не принят. Причина завершения — " + answer.Termination;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try
                {
                    if (_stream.Length > 0)
                        File.WriteAllText(Path.Combine(directory, "partial.txt"), _stream.ToString());
                }
                catch (Exception saveError) { error += " " + saveError.Message; }
            }
            lock (_sync)
            {
                _error = token.IsCancellationRequested ? "Запрос отменён." : error;
                _status = token.IsCancellationRequested ? "cancelled" : error == null ? "completed" : "failed";
                if (!string.IsNullOrEmpty(answer?.Content))
                    _history.Add(new ChatMessage { Id = _id + "-answer", Role = "assistant", Content = answer.Content,
                        CreatedUtc = DateTime.UtcNow, PromptTokens = answer.PromptTokens, CompletionTokens = answer.CompletionTokens,
                        TotalTokens = answer.TotalTokens });
                _active.Dispose();
                _active = null;
                Changed();
            }
        }

        private void Stream(LlmStreamUpdate update)
        {
            if (string.IsNullOrEmpty(update.ContentDelta)) return;
            lock (_sync)
            {
                _stream.Append(update.ContentDelta);
                if (DateTime.UtcNow < _nextUpdate) return;
                _nextUpdate = DateTime.UtcNow.AddMilliseconds(350);
                Changed();
            }
        }

        private void Changed()
        {
            _revision++;
            _notify("{\"type\":\"plainComparisonChanged\"}");
        }

        public void Dispose() { lock (_sync) _active?.Cancel(); }
    }
}
