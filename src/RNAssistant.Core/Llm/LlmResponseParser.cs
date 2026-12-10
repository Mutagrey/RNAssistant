using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RNAssistant.Core.Llm
{
    internal static class LlmResponseParser
    {
        private const int MaxStoredReasoningChars = 24000;
        private const int MaxStoredRefusalChars = 12000;
        private const int MaxStoredContentChars = 16 * 1024 * 1024;
        private const int MaxUsageJsonChars = 64 * 1024;
        private const int TerminalUsageDrainTimeoutMilliseconds = 1000;
        private static readonly JsonLoadSettings ProviderJson = new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        };

        internal static LlmCompletionResult ParseStreamingResponse(string sse)
        {
            return ParseStreamingResponse(sse, null);
        }

        internal static LlmCompletionResult ParseStreamingResponse(string sse, Action<LlmStreamUpdate> streamProgress)
        {
            var state = new StreamingCompletionState(streamProgress);
            using (var reader = new StringReader(sse ?? string.Empty))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (ProcessStreamingLine(line, state)) break;
                }
            }
            var result = state.ToResult();
            ReportCompleted(streamProgress);
            return result;
        }

        internal static LlmCompletionResult ParseCompletionResponse(string responseJson, bool inspectNativeToolCalls = false)
        {
            if (string.IsNullOrWhiteSpace(responseJson))
            {
                throw new InvalidOperationException("LLM response body is empty.");
            }

            JObject parsed;
            try
            {
                parsed = ReadProviderObject(responseJson);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("LLM response is not valid JSON: " + ex.Message, ex);
            }

            ThrowIfProviderError(parsed);
            if (inspectNativeToolCalls) RequireSingleChoice(parsed);
            var message = parsed.SelectToken("choices[0].message") as JObject;
            if (message == null)
            {
                throw new InvalidOperationException("LLM response has no choices[0].message.");
            }
            if (inspectNativeToolCalls) CheckAssistantFields(message);

            return BuildCompletionResult(message, parsed["usage"] as JObject,
                ReadStringToken(parsed.SelectToken("choices[0].finish_reason"), "choices[0].finish_reason"), inspectNativeToolCalls);
        }

        // A function argument fragment may itself look like an ISO date. Keep
        // every fragment verbatim and reject ambiguous duplicate transport keys.
        private static JObject ReadProviderObject(string json)
        {
            using (var reader = new JsonTextReader(new StringReader(json.TrimStart('\uFEFF')))
                { DateParseHandling = DateParseHandling.None })
            {
                var value = JObject.Load(reader, ProviderJson);
                if (reader.Read()) throw new JsonReaderException("Unexpected data after the provider object.");
                return value;
            }
        }

        private static void RequireSingleChoice(JObject payload)
        {
            var choices = payload["choices"] as JArray;
            if (choices == null || choices.Count == 0) return; // Usage-only frame.
            var choice = choices[0] as JObject;
            var index = choice?["index"];
            if (choice == null || choices.Count != 1 || index != null && (index.Type != JTokenType.Integer || index.ToString() != "0"))
                throw new InvalidOperationException("Expected only completion choice zero.");
        }

        private static void CheckAssistantFields(JObject message)
        {
            var role = ReadStringToken(message["role"], "completion role");
            if (role.Length != 0 && role != "assistant")
                throw new InvalidOperationException("Expected an assistant completion.");
            if (message["function_call"] != null && message["function_call"].Type != JTokenType.Null)
                throw new InvalidOperationException("Legacy function_call is not a supported proposal.");
        }

        private static void ThrowIfProviderError(JObject payload)
        {
            var error = payload["error"];
            if (error == null || error.Type == JTokenType.Null) return;
            var message = error.Type == JTokenType.String ? error.Value<string>() :
                (error as JObject)?["message"]?.Type == JTokenType.String
                    ? error["message"].Value<string>() : error.ToString(Formatting.None);
            if (message.Length > MaxStoredRefusalChars) message = message.Substring(0, MaxStoredRefusalChars);
            // A structured endpoint error is terminal even after content deltas.
            // Do not accept the accumulated answer or spend format-repair retries.
            throw new LlmRequestException(LlmFailureKind.InvalidResponse, "LLM endpoint error: " + message);
        }

        internal static async Task<LlmCompletionResult> ReadStreamingOrJsonResponseAsync(
            Stream stream,
            Action<LlmStreamUpdate> streamProgress,
            CancellationToken cancellationToken)
        {
            return await ReadStreamingOrJsonResponseAsync(stream, streamProgress, cancellationToken, null).ConfigureAwait(false);
        }

        internal static async Task<LlmCompletionResult> ReadStreamingOrJsonResponseAsync(
            Stream stream,
            Action<LlmStreamUpdate> streamProgress,
            CancellationToken cancellationToken,
            Action<string> rawJsonProgress,
            Action firstChunkRead = null,
            bool inspectNativeToolCalls = false, Action subsequentData = null)
        {
            if (stream == null)
            {
                throw new ArgumentNullException("stream");
            }

            var state = new StreamingCompletionState(streamProgress, inspectNativeToolCalls);
            var bufferedJson = new StringBuilder();
            bool? isEventStream = null;
            var firstChunkReported = false;
            Task terminalUsageDrain = null;
            using (var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, true))
            using (cancellationToken.Register(streamState => ((Stream)streamState).Dispose(), stream))
            {
                try
                {
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var lineRead = reader.ReadLineAsync();
                        if (terminalUsageDrain != null)
                        {
                            var completed = await Task.WhenAny(lineRead, terminalUsageDrain).ConfigureAwait(false);
                            if (!object.ReferenceEquals(completed, lineRead))
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                ObservePendingRead(lineRead);
                                break;
                            }
                        }
                        var line = await lineRead.ConfigureAwait(false);
                        if (line == null) break;
                        if (!firstChunkReported && line.Length != 0)
                        {
                            firstChunkReported = true;
                            try { if (firstChunkRead != null) firstChunkRead(); }
                            catch { }
                        }
                        else if (line.Length != 0 && subsequentData != null)
                        {
                            try { subsequentData(); } catch { /* Optional transport diagnostics. */ }
                        }
                        if (line.Length > MaxStoredContentChars)
                        {
                            throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response line exceeds the safety limit.");
                        }

                        if (!isEventStream.HasValue && !string.IsNullOrWhiteSpace(line))
                        {
                            var probe = line.TrimStart('\uFEFF').TrimStart();
                            if (!string.IsNullOrWhiteSpace(probe))
                            {
                                isEventStream = IsEventStreamLine(probe);
                            }
                        }

                        if (isEventStream == true)
                        {
                            if (ProcessStreamingLine(line, state, rawJsonProgress)) break;
                            if (state.TerminalFinishReasonObserved && terminalUsageDrain == null)
                            {
                                terminalUsageDrain = Task.Delay(
                                    TerminalUsageDrainTimeoutMilliseconds,
                                    cancellationToken);
                            }
                        }
                        else if (isEventStream == false)
                        {
                            if (bufferedJson.Length + line.Length + 2 > MaxStoredContentChars)
                            {
                                throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response exceeds the safety limit.");
                            }
                            if (bufferedJson.Length > 0) bufferedJson.AppendLine();
                            bufferedJson.Append(line);
                        }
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
            }

            if (isEventStream != true)
            {
                var bufferedResponse = bufferedJson.ToString();
                if (rawJsonProgress != null) rawJsonProgress(bufferedResponse);
                var jsonResult = ParseCompletionResponse(bufferedResponse, inspectNativeToolCalls);
                ReportCompleted(streamProgress);
                return jsonResult;
            }

            var result = state.ToResult();
            ReportCompleted(streamProgress);
            return result;
        }

        private static void ObservePendingRead(Task<string> readTask)
        {
            if (readTask == null || readTask.IsCompleted)
            {
                return;
            }
            readTask.ContinueWith(
                task => { var ignored = task.Exception; },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private static void ReportCompleted(Action<LlmStreamUpdate> streamProgress)
        {
            if (streamProgress != null)
            {
                streamProgress(new LlmStreamUpdate { Completed = true });
            }
        }

        private static bool IsEventStreamLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            return line.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("event:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("id:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("retry:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith(":", StringComparison.Ordinal);
        }

        private static bool ProcessStreamingLine(string line, StreamingCompletionState state)
        {
            return ProcessStreamingLine(line, state, null);
        }

        private static bool ProcessStreamingLine(string line, StreamingCompletionState state, Action<string> rawJsonProgress)
        {
            if (state == null || string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            var trimmed = line.Trim();
            if (!trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var data = trimmed.Substring(5).Trim();
            if (string.Equals(data, "[DONE]", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (data.Length == 0)
            {
                return false;
            }

            try
            {
                if (rawJsonProgress != null) rawJsonProgress(data);
                var chunk = ReadProviderObject(data);
                state.Add(chunk);
                return state.TerminalFinishReasonObserved && state.UsageObserved;
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("LLM stream chunk is not valid JSON: " + ex.Message, ex);
            }
        }

        private sealed class StreamingCompletionState
        {
            private readonly StringBuilder _content = new StringBuilder();
            private readonly StringBuilder _reasoning = new StringBuilder();
            private readonly StringBuilder _embeddedReasoning = new StringBuilder();
            private readonly StringBuilder _refusal = new StringBuilder();
            private bool _refusalTruncated;
            private readonly Action<LlmStreamUpdate> _progress;
            private readonly ThinkStreamSplitter _thinkSplitter;
            private JObject _usage;
            private string _finishReason;
            private bool _reasoningTruncated;
            private bool _embeddedReasoningTruncated;
            private bool _embeddedProgressReported;
            private readonly bool _inspectNativeToolCalls;
            private bool _nativeCallsObserved;
            private readonly Dictionary<int, NativeFragments> _nativeCalls = new Dictionary<int, NativeFragments>();

            private sealed class NativeFragments
            {
                internal readonly JObject Envelope = new JObject();
                internal readonly StringBuilder Name = new StringBuilder();
                internal readonly StringBuilder Arguments = new StringBuilder();
            }
            private int _nativeChars;

            public bool TerminalFinishReasonObserved { get; private set; }
            public bool UsageObserved { get { return _usage != null; } }

            public StreamingCompletionState(Action<LlmStreamUpdate> progress = null, bool inspectNativeToolCalls = false)
            {
                _progress = progress;
                _inspectNativeToolCalls = inspectNativeToolCalls;
                _thinkSplitter = new ThinkStreamSplitter(AddContent, AddEmbeddedReasoning);
            }

            public void Add(JObject chunk)
            {
                if (chunk == null)
                {
                    return;
                }

                ThrowIfProviderError(chunk);
                if (_inspectNativeToolCalls) RequireSingleChoice(chunk);

                var usage = chunk["usage"] as JObject;
                if (usage != null)
                {
                    _usage = usage;
                }

                var alreadyFinished = TerminalFinishReasonObserved;
                var finishReason = ReadStringToken(
                    chunk.SelectToken("choices[0].finish_reason"),
                    "choices[0].finish_reason");
                if (!string.IsNullOrWhiteSpace(finishReason))
                {
                    if (alreadyFinished && finishReason != _finishReason)
                        throw new InvalidOperationException("Conflicting completion finish reasons.");
                    TerminalFinishReasonObserved = true;
                    _finishReason = finishReason;
                }

                var delta = chunk.SelectToken("choices[0].delta") as JObject;
                if (delta == null)
                {
                    return;
                }

                if (_inspectNativeToolCalls) CheckAssistantFields(delta);
                _nativeCallsObserved |= HasNativeCallPayload(delta["tool_calls"]);
                if (_inspectNativeToolCalls && alreadyFinished && _nativeCallsObserved)
                    throw new InvalidOperationException("Native completion continued after its terminal frame.");
                if (_inspectNativeToolCalls && delta["tool_calls"] != null)
                {
                    var calls = delta["tool_calls"] as JArray;
                    if (calls == null) throw new InvalidOperationException("Native tool deltas must be an array.");
                    var seen = new HashSet<int>();
                    foreach (var token in calls)
                    {
                        var call = token as JObject;
                        int index;
                        if (call?["index"]?.Type != JTokenType.Integer ||
                            !int.TryParse(call["index"].ToString(Formatting.None), NumberStyles.None, CultureInfo.InvariantCulture, out index) ||
                            index >= 64 || !seen.Add(index))
                            throw new InvalidOperationException("Invalid or repeated native call delta index.");
                        if (!_nativeCalls.TryGetValue(index, out var target))
                        {
                            target = new NativeFragments();
                            _nativeCalls.Add(index, target);
                        }
                        foreach (var field in new[] { "id", "type" })
                        {
                            var value = ReadStringToken(call[field], "native call " + field);
                            if (value.Length == 0) continue;
                            if (target.Envelope[field] != null && (string)target.Envelope[field] != value)
                                throw new InvalidOperationException("Conflicting native call " + field + ".");
                            CountNativeChars(value);
                            target.Envelope[field] = value;
                        }
                        if (call["function"] != null && call["function"].Type != JTokenType.Null)
                        {
                            var function = call["function"] as JObject;
                            if (function == null) throw new InvalidOperationException("Native function delta must be an object.");
                            AppendNative(target.Name, function["name"]);
                            AppendNative(target.Arguments, function["arguments"]);
                        }
                    }
                }

                var content = ReadStringToken(delta["content"], "choices[0].delta.content");
                if (!string.IsNullOrEmpty(content))
                {
                    _thinkSplitter.Add(content);
                }

                var reasoning = ReadStringToken(
                    delta["reasoning_content"] ?? delta["reasoning"],
                    "choices[0].delta.reasoning");
                if (!string.IsNullOrEmpty(reasoning))
                {
                    AddReasoning(reasoning);
                }

                var refusal = ReadStringToken(delta["refusal"], "choices[0].delta.refusal");
                if (!string.IsNullOrEmpty(refusal))
                {
                    AddRefusal(refusal);
                }

            }

            public LlmCompletionResult ToResult()
            {
                _thinkSplitter.Complete();
                var reasoning = _reasoning.Length > 0 ? _reasoning.ToString() : _embeddedReasoning.ToString();
                var message = new JObject
                {
                    ["content"] = _content.ToString(),
                    ["reasoning_content"] = reasoning,
                    ["refusal"] = _refusal.ToString()
                };
                if (_nativeCalls.Count > 0)
                {
                    var calls = new JArray();
                    for (var index = 0; index < _nativeCalls.Count; index++)
                    {
                        if (!_nativeCalls.TryGetValue(index, out var call))
                            throw new InvalidOperationException("Missing native call delta index.");
                        call.Envelope["function"] = new JObject
                        {
                            ["name"] = call.Name.ToString(), ["arguments"] = call.Arguments.ToString()
                        };
                        calls.Add(call.Envelope);
                    }
                    message["tool_calls"] = calls;
                }
                var result = BuildCompletionResult(message, _usage, _finishReason, _inspectNativeToolCalls);
                result.NativeToolCallsObserved |= _nativeCallsObserved;
                result.RefusalTruncated |= _refusalTruncated;
                result.IsEventStream = true;
                result.ReasoningTruncated = _reasoning.Length > 0
                    ? _reasoningTruncated
                    : _embeddedReasoningTruncated;
                return result;
            }

            private void AppendNative(StringBuilder target, JToken value)
            {
                var text = ReadStringToken(value, "native function fragment");
                CountNativeChars(text);
                target.Append(text);
            }

            private void CountNativeChars(string text)
            {
                _nativeChars += text.Length;
                if (_nativeChars > MaxStoredContentChars) throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "Native calls exceed the safety limit.");
            }

            private void AddContent(string value)
            {
                if (string.IsNullOrEmpty(value))
                {
                    return;
                }
                if (_content.Length + value.Length > MaxStoredContentChars)
                {
                    throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response content exceeds the safety limit.");
                }
                _content.Append(value);
                if (_progress != null)
                {
                    _progress(new LlmStreamUpdate { ContentDelta = value });
                }
            }

            private void AddReasoning(string value)
            {
                var stored = AppendLimited(_reasoning, value, ref _reasoningTruncated);
                if (!_embeddedProgressReported && _progress != null && stored.Length > 0)
                {
                    _progress(new LlmStreamUpdate { ReasoningDelta = stored });
                }
            }

            private void AddEmbeddedReasoning(string value)
            {
                var stored = AppendLimited(_embeddedReasoning, value, ref _embeddedReasoningTruncated);
                if (_reasoning.Length == 0 && _progress != null && stored.Length > 0)
                {
                    _embeddedProgressReported = true;
                    _progress(new LlmStreamUpdate { ReasoningDelta = stored });
                }
            }

            private void AddRefusal(string value)
            {
                if (string.IsNullOrEmpty(value))
                {
                    return;
                }
                var remaining = MaxStoredRefusalChars - _refusal.Length;
                _refusalTruncated |= value.Length > remaining;
                _progress?.Invoke(new LlmStreamUpdate { RefusalDelta = value });
                if (remaining <= 0)
                {
                    return;
                }
                _refusal.Append(value.Length <= remaining ? value : value.Substring(0, remaining));
            }

            private static string AppendLimited(StringBuilder target, string value, ref bool truncated)
            {
                if (string.IsNullOrEmpty(value))
                {
                    return string.Empty;
                }
                var remaining = MaxStoredReasoningChars - target.Length;
                if (remaining <= 0)
                {
                    truncated = true;
                    return string.Empty;
                }
                var stored = value.Length <= remaining ? value : value.Substring(0, remaining);
                target.Append(stored);
                if (stored.Length < value.Length)
                {
                    truncated = true;
                }
                return stored;
            }
        }

        private sealed class ThinkStreamSplitter
        {
            private const string OpenTag = "<think>";
            private const string CloseTag = "</think>";
            private readonly Action<string> _content;
            private readonly Action<string> _reasoning;
            private readonly StringBuilder _pending = new StringBuilder();
            private int _state;

            public ThinkStreamSplitter(Action<string> content, Action<string> reasoning)
            {
                _content = content;
                _reasoning = reasoning;
            }

            public void Add(string value)
            {
                if (string.IsNullOrEmpty(value))
                {
                    return;
                }
                if (_state == 2)
                {
                    _content(value);
                    return;
                }
                if (_pending.Length + value.Length > MaxStoredContentChars)
                {
                    throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response content exceeds the safety limit.");
                }
                _pending.Append(value);
                Process(false);
            }

            public void Complete()
            {
                Process(true);
            }

            private void Process(bool completed)
            {
                if (_state == 0)
                {
                    var value = _pending.ToString();
                    var leading = 0;
                    while (leading < value.Length && char.IsWhiteSpace(value[leading]))
                    {
                        leading++;
                    }
                    var candidate = value.Substring(leading);
                    if (candidate.Length < OpenTag.Length &&
                        OpenTag.StartsWith(candidate, StringComparison.OrdinalIgnoreCase) && !completed)
                    {
                        return;
                    }
                    if (candidate.StartsWith(OpenTag, StringComparison.OrdinalIgnoreCase))
                    {
                        _pending.Remove(0, leading + OpenTag.Length);
                        _state = 1;
                    }
                    else
                    {
                        _pending.Clear();
                        _state = 2;
                        _content(value);
                        return;
                    }
                }

                if (_state != 1)
                {
                    return;
                }
                var reasoning = _pending.ToString();
                var closeIndex = reasoning.IndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);
                if (closeIndex >= 0)
                {
                    if (closeIndex > 0)
                    {
                        _reasoning(reasoning.Substring(0, closeIndex));
                    }
                    var remainder = reasoning.Substring(closeIndex + CloseTag.Length);
                    _pending.Clear();
                    _state = 2;
                    if (remainder.Length > 0)
                    {
                        _content(remainder);
                    }
                    return;
                }

                var emitLength = completed ? reasoning.Length : Math.Max(0, reasoning.Length - (CloseTag.Length - 1));
                if (emitLength > 0)
                {
                    _reasoning(reasoning.Substring(0, emitLength));
                    _pending.Remove(0, emitLength);
                }
            }
        }

        private static int? ReadInt(JObject obj, params string[] names)
        {
            if (obj == null || names == null)
            {
                return null;
            }

            foreach (var name in names)
            {
                var token = obj[name];
                if (token != null && token.Type != JTokenType.Null)
                {
                    return token.Value<int>();
                }
            }

            return null;
        }

        private static string ReadAssistantContent(JObject message)
        {
            if (message == null)
            {
                return string.Empty;
            }

            var content = ReadStringToken(message["content"], "choices[0].message.content");
            if (content.Length > MaxStoredContentChars)
            {
                throw new LlmRequestException(LlmFailureKind.ResponseTooLarge, "LLM response content exceeds the safety limit.");
            }
            return content;
        }

        private static string ReadReasoningContent(JObject message)
        {
            if (message == null)
            {
                return string.Empty;
            }
            var token = message["reasoning_content"] ?? message["reasoning"];
            var value = ReadStringToken(token, "choices[0].message.reasoning");
            return value.Length > MaxStoredReasoningChars ? value.Substring(0, MaxStoredReasoningChars) : value;
        }

        private static string ReadRefusalContent(JObject message)
        {
            if (message == null)
            {
                return string.Empty;
            }
            var value = ReadStringToken(message["refusal"], "choices[0].message.refusal");
            return value.Length > MaxStoredRefusalChars ? value.Substring(0, MaxStoredRefusalChars) : value;
        }

        private static bool IsReasoningTruncated(JObject message)
        {
            if (message == null)
            {
                return false;
            }
            var token = message["reasoning_content"] ?? message["reasoning"];
            return token != null && token.Type == JTokenType.String &&
                (token.Value<string>() ?? string.Empty).Length > MaxStoredReasoningChars;
        }

        private static int? ReadReasoningTokens(JObject usage)
        {
            var details = usage == null ? null : usage["completion_tokens_details"] as JObject;
            var value = ReadInt(details, "reasoning_tokens");
            if (value.HasValue)
            {
                return value;
            }
            details = usage == null ? null : usage["output_tokens_details"] as JObject;
            return ReadInt(details, "reasoning_tokens") ?? ReadInt(usage, "reasoning_tokens");
        }

        private static LlmCompletionResult BuildCompletionResult(JObject message, JObject usage, string finishReason,
            bool inspectNativeToolCalls = false)
        {
            var content = ReadAssistantContent(message);
            string embeddedReasoning;
            bool embeddedTruncated;
            content = ExtractLeadingThink(content, out embeddedReasoning, out embeddedTruncated);
            var providerReasoning = ReadReasoningContent(message);
            var promptTokens = ReadInt(usage, "prompt_tokens", "input_tokens");
            var completionTokens = ReadInt(usage, "completion_tokens", "output_tokens");
            var totalTokens = ReadInt(usage, "total_tokens");
            if (totalTokens == null && promptTokens != null && completionTokens != null)
            {
                totalTokens = promptTokens.Value + completionTokens.Value;
            }
            return new LlmCompletionResult
            {
                NativeToolCalls = inspectNativeToolCalls ? ReadNativeCalls(message["tool_calls"]) : null,
                NativeToolCallsObserved = HasNativeCallPayload(message["tool_calls"]),
                Termination = string.IsNullOrWhiteSpace(finishReason) ? LlmCompletionTermination.Unspecified :
                    finishReason == "length" ? LlmCompletionTermination.OutputLimit :
                    finishReason == "stop" ? LlmCompletionTermination.Completed :
                    finishReason == "tool_calls" ? LlmCompletionTermination.ToolCalls :
                    finishReason == "content_filter" ? LlmCompletionTermination.Filtered : LlmCompletionTermination.Other,
                Content = content,
                RefusalContent = ReadRefusalContent(message),
                RefusalTruncated = ReadStringToken(message["refusal"], "choices[0].message.refusal").Length > MaxStoredRefusalChars,
                ReasoningContent = providerReasoning.Length > 0 ? providerReasoning : embeddedReasoning,
                ReasoningTokens = ReadReasoningTokens(usage),
                ReasoningTruncated = providerReasoning.Length > 0
                    ? IsReasoningTruncated(message)
                    : embeddedTruncated,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens,
                UsageJson = BoundedUsageJson(usage)
            };
        }

        private static bool HasNativeCallPayload(JToken value)
        { return value != null && value.Type != JTokenType.Null && (!(value is JArray) || value.HasValues); }

        private static List<LlmToolCall> ReadNativeCalls(JToken value)
        {
            if (value == null || value.Type == JTokenType.Null) return null;
            var calls = value as JArray;
            if (calls == null || calls.Count > 64) throw new InvalidOperationException("Invalid native tool call array.");
            var result = new List<LlmToolCall>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in calls)
            {
                var call = token as JObject;
                var index = call?["index"];
                if (index != null && (index.Type != JTokenType.Integer || index.ToString() != result.Count.ToString(CultureInfo.InvariantCulture)))
                    throw new InvalidOperationException("Native call index disagrees with array order.");
                var function = call?["function"] as JObject;
                var id = ReadStringToken(call?["id"], "native call id");
                var type = ReadStringToken(call?["type"], "native call type");
                var name = ReadStringToken(function?["name"], "native function name");
                var arguments = ReadStringToken(function?["arguments"], "native function arguments");
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id) || type != "function" || string.IsNullOrWhiteSpace(name))
                    throw new InvalidOperationException("Native call requires a unique ID and function name.");
                result.Add(new LlmToolCall { Id = id, Type = type, Name = name, ArgumentsJson = arguments });
            }
            return result;
        }

        private static string ExtractLeadingThink(string content, out string reasoning, out bool truncated)
        {
            reasoning = string.Empty;
            truncated = false;
            if (string.IsNullOrEmpty(content))
            {
                return content ?? string.Empty;
            }
            var leading = 0;
            while (leading < content.Length && char.IsWhiteSpace(content[leading]))
            {
                leading++;
            }
            const string openTag = "<think>";
            const string closeTag = "</think>";
            if (content.IndexOf(openTag, leading, StringComparison.OrdinalIgnoreCase) != leading)
            {
                return content;
            }
            var reasoningStart = leading + openTag.Length;
            var closeIndex = content.IndexOf(closeTag, reasoningStart, StringComparison.OrdinalIgnoreCase);
            var reasoningLength = closeIndex < 0
                ? content.Length - reasoningStart
                : closeIndex - reasoningStart;
            truncated = reasoningLength > MaxStoredReasoningChars;
            reasoning = content.Substring(reasoningStart, Math.Min(reasoningLength, MaxStoredReasoningChars));
            return closeIndex < 0 ? string.Empty : content.Substring(closeIndex + closeTag.Length);
        }

        private static string BoundedUsageJson(JObject usage)
        {
            if (usage == null) return null;
            var json = usage.ToString(Formatting.None);
            if (json.Length <= MaxUsageJsonChars) return json;
            return new JObject
            {
                ["truncated"] = true,
                ["originalChars"] = json.Length
            }.ToString(Formatting.None);
        }

        private static string ReadStringToken(JToken token, string field)
        {
            if (token == null || token.Type == JTokenType.Null)
            {
                return string.Empty;
            }
            if (token.Type == JTokenType.String)
            {
                return token.Value<string>() ?? string.Empty;
            }
            throw new InvalidOperationException(field + " must be a string or null.");
        }

    }
}
