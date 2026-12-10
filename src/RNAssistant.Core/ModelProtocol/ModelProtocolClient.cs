using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.ModelProtocol
{
    public sealed class ModelProtocolClient : IMaterializedModelProtocol
    {
        private readonly LlmCompletionDelegate _completeAsync;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

        public ModelProtocolClient(LlmCompletionDelegate completeAsync)
            : this(completeAsync, (delay, token) => Task.Delay(delay, token))
        {
        }

        internal ModelProtocolClient(LlmCompletionDelegate completeAsync, Func<TimeSpan, CancellationToken, Task> delayAsync)
        {
            _completeAsync = completeAsync ?? throw new ArgumentNullException(nameof(completeAsync));
            _delayAsync = delayAsync ?? throw new ArgumentNullException(nameof(delayAsync));
        }

        public async Task<ModelProtocolResult> GetResponseAsync(
            ModelProtocolRequest request,
            ModelProtocolProgress progress,
            CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var settings = request.Settings ?? new AppSettings();
            var accepted = (request.AcceptedMessages ?? new ChatMessage[0]).ToArray();
            var options = request.Options ?? new LlmRequestOptions { ResponseFormat = LlmResponseFormats.JsonObject };
            options.InspectNativeToolCalls = options.ResponseFormat == LlmResponseFormats.JsonObject;
            object contextUsage = null;
            ConversationAttemptSnapshot unadmitted = null;
            async Task RetainCurrent(ModelProtocolDisposition protocol, ModelRuntimeDisposition runtime, string reason)
            {
                var body = unadmitted; unadmitted = null;
                if (body != null) await RetainAsync(request, progress, body, protocol, runtime, reason).ConfigureAwait(false);
            }
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (request.CallContext == null || !request.CallContext.IsComplete)
                    throw new InvalidOperationException("Model protocol requires a complete local sequential-batch context: " +
                        (request.CallContext == null ? "missing context" : request.CallContext.Error));
                var budget = new ModelProtocolRetryBudget(settings);
                var stepAttempt = 0;
                var truncatedResponses = 0;
                var lastTruncated = false;
                string lastError = null;
                string lastRejectedContent = null;
                string lastRejectedFormat = null;
                var lastNativeToolCallsObserved = false;
                string previousRejectedContent = null;
                IReadOnlyList<LlmToolCall> previousNativeCalls = null;
                var hasPreviousRejectedContent = false;
                var lastErrorKind = ConversationResponseError.None;
                for (var attempt = 1; attempt <= budget.ProtocolAttemptLimit; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IReadOnlyList<ChatMessage> attemptMessages = accepted;
                    if (lastError != null)
                    {
                        if (request.CompileRepair == null)
                            throw new InvalidOperationException("Protocol repair requires the owning frozen context compiler.");
                        attemptMessages = request.CompileRepair(CreateFormatRepairMessage(lastErrorKind, lastError, attempt, budget.ProtocolAttemptLimit,
                            lastRejectedContent, lastRejectedFormat, lastNativeToolCallsObserved));
                    }
                    LlmCompletionResult completion;
                    IReadOnlyList<ChatMessage> wireMessages;
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var strict = string.Equals(options.ResponseFormat, LlmResponseFormats.JsonSchema, StringComparison.Ordinal);
                        wireMessages = strict && request.ProjectJsonSchemaMessages != null
                            ? request.ProjectJsonSchemaMessages(attemptMessages) : attemptMessages;
                        wireMessages = ModelProtocolWire.ProjectGuidance(wireMessages, strict, request.CallContext.ReflectionEnabled, ToolResultRoles.User);
                        if (request.ProjectReferences != null) wireMessages = request.ProjectReferences(wireMessages);
                        options.TraceMessageContentChanged = ChangedWireMessages(attemptMessages, wireMessages);
                        string budgetError;
                        var repairReserve = lastError == null
                            ? EstimateFormatRepairOverheadTokens(settings)
                            : 0;
                        if (!TryValidatePromptBudget(
                            wireMessages,
                            settings,
                            options,
                            repairReserve,
                            ModelContextBudget.ContinuationReserveTokens(settings),
                            out budgetError))
                            return BudgetFailure(budgetError, contextUsage);
                        try
                        {
                            options.StepAttempt = ++stepAttempt;
                            completion = await CompleteAsync(request, settings, wireMessages, options, progress, cancellationToken).ConfigureAwait(false);
                            unadmitted = completion.AttemptSnapshot;
                            break;
                        }
                        catch (LlmRequestException ex)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            TimeSpan delay;
                            if (!budget.TryTakeProviderRetry(ex, out delay)) throw;
                            options.TraceRequestCause = new ModelRequestCause(ModelRequestCauseKind.ProviderRetry,
                                options.TraceModelAttemptId, ex.Message, ex.Kind.ToString(), ex.StatusCode, (int)delay.TotalMilliseconds);
                            await _delayAsync(delay, cancellationToken).ConfigureAwait(false);
                        }
                    }

                    var sourceModelAttemptId = options.TraceModelAttemptId;
                    contextUsage = ContextUsageEstimator.FromPrompt(wireMessages, settings, completion.PromptTokens,
                        options, completion.CompletionTokens, completion.TotalTokens);
                    if (!string.IsNullOrWhiteSpace(completion.RefusalContent))
                    {
                        await RetainCurrent(ModelProtocolDisposition.Rejected,
                            ModelRuntimeDisposition.Rejected, "Provider refusal.").ConfigureAwait(false);
                        TraceAccepted(options, true, progress);
                        return ModelProtocolResult.Refused(completion, contextUsage);
                    }
                    // Only the latest content is diagnostic input for a possible retry.
                    // Keep raw provider content separate from the canonical decision.
                    lastRejectedContent = completion.Content;
                    lastRejectedFormat = options.ResponseFormat;
                    lastNativeToolCallsObserved = completion.NativeToolCallsObserved;
                    lastTruncated = completion.Termination == LlmCompletionTermination.OutputLimit;
                    if (lastTruncated)
                    {
                        previousRejectedContent = null;
                        previousNativeCalls = null;
                        hasPreviousRejectedContent = false;
                        truncatedResponses++;
                        lastErrorKind = ConversationResponseError.InvalidJson;
                        lastError = "OUTPUT_LIMIT: the provider cut off the response at its output-token limit. " +
                            "Return a shorter complete response: keep reasoning and message concise, choose one next action, " +
                            "and split large changes into smaller tool calls. Do not omit required fields. " +
                            "Nothing from the truncated response was accepted or executed.";
                        await RetainCurrent(ModelProtocolDisposition.Rejected,
                            ModelRuntimeDisposition.Rejected, lastError).ConfigureAwait(false);
                        TraceRejected(options, completion, lastError, attempt - 1, progress);
                        // One bounded correction within the protocol budget. Repeating
                        // the same token-limited generation ten times cannot make progress.
                        cancellationToken.ThrowIfCancellationRequested();
                        if (truncatedResponses >= 2) break;
                        options.TraceRequestCause = new ModelRequestCause(ModelRequestCauseKind.FormatRepair,
                            sourceModelAttemptId, lastError);
                        continue;
                    }
                    if (completion.Termination == LlmCompletionTermination.Filtered)
                    {
                        await RetainCurrent(ModelProtocolDisposition.Rejected,
                            ModelRuntimeDisposition.Rejected, "Provider content filter.").ConfigureAwait(false);
                        return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.Provider,
                            "Провайдер остановил ответ фильтром содержимого."), contextUsage);
                    }
                    var parsed = ModelProtocolWire.ParseCompletion(completion, request, options.ResponseFormat, out var normalizedReadPreamble);
                    if (parsed.Success)
                    {
                        var delivered = request.ProjectReferences == null ? new string[0] : ModelReferenceProjection.Delivered(wireMessages);
                        var response = ModelReferenceProjection.RemoveRedundantCitations(parsed.Response, wireMessages, delivered, out var removed);
                        TraceAccepted(options, false, progress, completion.NativeToolCalls?.Count > 0, normalizedReadPreamble, removed);
                        var result = ModelProtocolResult.Accepted(response, completion, contextUsage, sourceModelAttemptId, delivered);
                        unadmitted = null;
                        return result;
                    }
                    lastError = parsed.Error;
                    var identicalRejection = hasPreviousRejectedContent && lastErrorKind == parsed.ErrorKind &&
                        previousRejectedContent == completion.Content && SameNativeCalls(previousNativeCalls, completion.NativeToolCalls);
                    previousRejectedContent = completion.Content;
                    previousNativeCalls = completion.NativeToolCalls;
                    hasPreviousRejectedContent = true;
                    lastErrorKind = parsed.ErrorKind;
                    if (completion.NativeToolCallsObserved)
                        lastError += " Provider-native tool_calls were observed separately. Return the corrected calls inside the decision JSON.";
                    // Preserve the existing zero-based diagnostic index; the limit and
                    // repair instruction count total protocol responses, starting at one.
                    await RetainCurrent(ModelProtocolDisposition.Rejected, ModelRuntimeDisposition.Rejected, parsed.ErrorCode + ": " + lastError).ConfigureAwait(false);
                    TraceRejected(options, completion, parsed.ErrorCode + ": " + lastError, attempt - 1, progress);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (identicalRejection)
                        return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.ProtocolExhausted,
                            "Модель повторила тот же некорректный ответ. Действия из этого ответа не выполнялись: " + lastError), contextUsage);
                    if (parsed.ErrorKind == ConversationResponseError.ReflectionDisabled)
                        return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.ReflectionDisabled,
                            "Рефлексия отключена для этого запуска, но модель вернула reflection. Ответ отклонён без запроса на корректировку."), contextUsage);
                    options.TraceRequestCause = new ModelRequestCause(ModelRequestCauseKind.FormatRepair,
                        sourceModelAttemptId, parsed.ErrorCode + ": " + lastError);
                }
                if (lastTruncated)
                    return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.OutputTruncated,
                        "Провайдер обрезал ответ по лимиту выходных токенов. Полный ответ получить не удалось; " +
                        "обрезанные действия не выполнялись. Увеличьте лимит ответа или уменьшите объём следующего изменения."), contextUsage);
                return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.ProtocolExhausted,
                    "Ответ модели не выполнен после " + budget.ProtocolAttemptLimit + " попыток получить корректный ответ: " + lastError), contextUsage);
            }
            catch (ModelAttemptPersistenceException ex)
            {
                return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.Persistence, ex.Message, ex), contextUsage);
            }
            catch (OperationCanceledException ex)
            {
                return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.Cancelled, ex.Message, ex), contextUsage);
            }
            catch (LlmRequestException ex)
            {
                // Transport failures never consume the format-repair budget or become tool errors.
                return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.Provider, ex.Message, ex), contextUsage);
            }
            catch (Exception ex)
            {
                return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.Infrastructure, ex.Message, ex), contextUsage);
            }
            finally
            {
                await RetainCurrent(ModelProtocolDisposition.Unvalidated,
                    cancellationToken.IsCancellationRequested ? ModelRuntimeDisposition.Cancelled : ModelRuntimeDisposition.Rejected,
                    "Response did not reach protocol admission.").ConfigureAwait(false);
                options.TraceMessageContentChanged = null;
                options.TraceRequestCause = null;
            }
        }

        private static bool SameNativeCalls(IReadOnlyList<LlmToolCall> previous, IReadOnlyList<LlmToolCall> current)
        {
            // Identical empty content can accompany different proposals. Provider
            // IDs can change on every retry and are irrelevant to the decision.
            if (previous == null || current == null) return previous == current;
            return previous.Select(call => (call.Type, call.Name, call.ArgumentsJson))
                .SequenceEqual(current.Select(call => (call.Type, call.Name, call.ArgumentsJson)));
        }

        private static bool[] ChangedWireMessages(IReadOnlyList<ChatMessage> accepted,
            IReadOnlyList<ChatMessage> wire)
        {
            if (ReferenceEquals(accepted, wire)) return new bool[0];
            var sources = (accepted ?? new ChatMessage[0]).Where(VisibleMessage).ToArray();
            var targets = (wire ?? new ChatMessage[0]).Where(VisibleMessage).ToArray();
            var changed = new bool[targets.Length];
            for (var index = 0; index < targets.Length; index++)
                changed[index] = index >= sources.Length || sources.Length != targets.Length ||
                    !string.Equals(sources[index].Id, targets[index].Id, StringComparison.Ordinal) ||
                    !string.Equals(sources[index].Role, targets[index].Role, StringComparison.Ordinal) ||
                    !string.Equals(sources[index].Content, targets[index].Content, StringComparison.Ordinal);
            return changed;
        }

        private static bool VisibleMessage(ChatMessage message)
        { return message != null && !message.ExcludeFromModelContext && !string.IsNullOrWhiteSpace(message.Role); }

        private async Task<LlmCompletionResult> CompleteAsync(ModelProtocolRequest request, AppSettings settings, IReadOnlyList<ChatMessage> messages,
            LlmRequestOptions options, ModelProtocolProgress progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            options.TraceModelAttemptId = Guid.NewGuid().ToString("N");
            options.TraceRequestId = null;
            using (var stream = new ConversationStreamProgressProjector(options.TraceModelAttemptId,
                string.Equals(options.ResponseFormat, LlmResponseFormats.JsonSchema, StringComparison.Ordinal),
                progress == null ? null : progress.AttemptProgress))
            {
                try
                {
                    var completion = await _completeAsync(settings, messages, options,
                        stream.OnUpdate, cancellationToken).ConfigureAwait(false);
                    if (completion == null) throw new InvalidOperationException("Model returned no completion.");
                    completion.AttemptSnapshot = stream.End(ModelTransportOutcome.Completed, completion);
                    cancellationToken.ThrowIfCancellationRequested();
                    return completion;
                }
                catch (ModelAttemptPersistenceException) { throw; }
                catch (OperationCanceledException error)
                {
                    await RetainAsync(request, progress, stream.End(ModelTransportOutcome.Cancelled),
                        ModelProtocolDisposition.Unvalidated, ModelRuntimeDisposition.Cancelled, error.Message).ConfigureAwait(false);
                    throw;
                }
                catch (Exception error)
                {
                    await RetainAsync(request, progress, stream.End(ModelTransportOutcome.Failed),
                        ModelProtocolDisposition.Unvalidated, ModelRuntimeDisposition.Rejected, error.Message).ConfigureAwait(false);
                    throw;
                }
            }
        }

        private static async Task RetainAsync(ModelProtocolRequest request, ModelProtocolProgress progress,
            ConversationAttemptSnapshot body, ModelProtocolDisposition protocol, ModelRuntimeDisposition runtime, string reason)
        {
            // Non-conversation diagnostic probes have no history owner. Every
            // production kernel adapter supplies the kernel's mandatory commit port.
            if (request.RetainAttemptAsync == null) return;
            var retained = new RetainedModelAttempt(body, protocol, runtime, reason);
            try { await request.RetainAttemptAsync(retained).ConfigureAwait(false); }
            catch (Exception error)
            {
                try { progress?.RetentionFailed?.Invoke(retained); } catch { }
                throw new ModelAttemptPersistenceException(error);
            }
        }

        private static ModelProtocolResult BudgetFailure(string message, object contextUsage)
        {
            return ModelProtocolResult.Failed(new ModelProtocolFailure(ModelProtocolFailureKind.PromptBudgetExceeded, message), contextUsage);
        }

        private static bool TryValidatePromptBudget(
            IReadOnlyList<ChatMessage> messages,
            AppSettings settings,
            LlmRequestOptions options,
            int repairReserveTokens,
            int continuationReserveTokens,
            out string error)
        {
            var inputBudget = ModelContextBudget.InputBudgetTokens(settings);
            var requestTokens = ModelContextBudget.EstimateRequestTokens(messages, options, settings);
            var estimated = ModelContextBudget.EstimateAdmittedRequestTokens(
                messages,
                options,
                settings,
                repairReserveTokens,
                continuationReserveTokens);
            if (estimated <= inputBudget) { error = null; return true; }
            error = "Выполнение остановлено до следующего запроса модели: материализованный запрос занимает ≈" +
                requestTokens + " токенов, обязательные резервы repair/continuation — ≈" +
                (Math.Max(0, repairReserveTokens) + Math.Max(0, continuationReserveTokens)) +
                ", доступный входной лимит — " + inputBudget +
                ". Сузьте диапазон/объём результата, сожмите контекст или начните новый чат.";
            return false;
        }

        private static ChatMessage CreateFormatRepairMessage(ConversationResponseError kind, string error, int attempt, int maxAttempts,
            string rejectedContent, string rejectedResponseFormat, bool nativeToolCallsObserved)
        {
            return new ChatMessage
            {
                Role = "user", ProtocolMessage = true,
                Content = ModelProtocolWire.FormatRepairContent(kind, error, attempt, maxAttempts,
                    rejectedContent, rejectedResponseFormat, nativeToolCallsObserved)
            };
        }

        public static int EstimateFormatRepairOverheadTokens(AppSettings settings)
        {
            var attempts = ModelProtocolRetryBudget.GetProtocolAttemptLimit(settings);
            if (attempts <= 1) return 0;
            // Both strings are bounded by their quoted UTF-8 size, including escapes.
            var maximumError = new string('x', ModelProtocolWire.MaximumFormatRepairErrorBytes - 2);
            var maximumResponse = new string('x', ModelProtocolWire.MaximumFormatRepairResponseBytes - 2);
            var repair = CreateFormatRepairMessage(ConversationResponseError.MissingFinishResults, maximumError, attempts, attempts,
                maximumResponse, LlmResponseFormats.JsonObject, false);
            var strict = ModelProtocolWire.ProjectGuidance(new[] { repair }, schemaTransport: true).Single();
            return Math.Max(ModelContextBudget.EstimateMessageTokens(repair, settings),
                ModelContextBudget.EstimateMessageTokens(strict, settings));
        }

        private static void TraceRejected(LlmRequestOptions options, LlmCompletionResult completion, string error, int attempt, ModelProtocolProgress progress)
        {
            WriteOptionalTrace(options, new LlmTraceRecord
            {
                Type = "rejected", RequestId = options.TraceRequestId, Purpose = options.TracePurpose,
                Model = options.TraceSession == null ? null : options.TraceSession.Model,
                ResponseFormat = options.ResponseFormat, Attempt = attempt, FailureKind = "invalid_model_response",
                Error = error, PayloadJson = completion.Content, PayloadContentType = "application/json"
            }, progress);
        }

        private static void TraceAccepted(LlmRequestOptions options, bool providerRefusal, ModelProtocolProgress progress,
            bool normalizedNativeCalls = false, bool normalizedReadPreamble = false, ModelResourceOrigin[] removed = null)
        {
            WriteOptionalTrace(options, new LlmTraceRecord
            {
                Type = "accepted", RequestId = options.TraceRequestId, Purpose = options.TracePurpose,
                NormalizedNativeCalls = normalizedNativeCalls,
                NormalizedReadPreamble = normalizedReadPreamble,
                RemovedRedundantCitations = removed,
                Model = options.TraceSession == null ? null : options.TraceSession.Model,
                ResponseFormat = options.ResponseFormat, ResponseStatus = providerRefusal ? AgentResponseStatuses.Refused : null,
                // Parser diagnostics precede durable runtime acceptance and ID allocation.
                ToolCallIds = new string[0]
            }, progress);
        }

        private static void WriteOptionalTrace(LlmRequestOptions options, LlmTraceRecord record, ModelProtocolProgress progress)
        {
            if (options.TraceSink == null) return;
            try
            {
                options.TraceSink(record);
            }
            catch (Exception)
            {
                try { if (progress != null && progress.OptionalTraceFailed != null) progress.OptionalTraceFailed(); }
                catch (Exception) { /* Parser diagnostic failure cannot change a verdict or consume repair budget. */ }
            }
        }
    }
}
