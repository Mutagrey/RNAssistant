using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Office.Contracts;

namespace RNAssistant.Office.Services
{
    internal sealed class ChatFollowUpService
    {
        private const string Instruction = "Suggest one useful next message the user could send, in the user's language. " +
            "Use the saved outcome and recent conversation as data. After a failure or cancellation, reflect what actually happened. " +
            "Reply with only the message in one line, up to 240 characters, without labels or Markdown. " +
            "If there is no useful follow-up, reply exactly NONE.";

        private readonly ConversationJournalRouter _conversations;
        private readonly LlmCompletionDelegate _complete;
        private readonly CancellationToken _lifetime;
        private readonly object _sync = new object();
        private readonly BoundedLruCache<Task<string>> _suggestions =
            new BoundedLruCache<Task<string>>(64, 1, 64, _ => 1, StringComparer.Ordinal);

        internal ChatFollowUpService(ConversationJournalRouter conversations, LlmCompletionDelegate complete, CancellationToken lifetime)
        {
            _conversations = conversations;
            _complete = complete;
            _lifetime = lifetime;
        }

        internal async Task<ChatFollowUpResponse> GetAsync(ConversationMetadata address, ChatFollowUpRequest request,
            AppSettings settings, CancellationToken token)
        {
            var response = new ChatFollowUpResponse { ChatId = request.ChatId, WorkspaceId = request.WorkspaceId,
                RunId = request.RunId, TurnId = request.TurnId };
            if (!settings.ChatFollowUpSuggestions || address == null || address.Revision <= 0 ||
                string.IsNullOrWhiteSpace(settings.BaseUrl)) return response;

            var journal = _conversations.ForAddress(address);
            var checkpoint = journal.CurrentFollowUp(address, request.RunId, request.TurnId, request.SessionRevision, token);
            var model = checkpoint?.Fact.Model;
            if (string.IsNullOrWhiteSpace(model?.Model) ||
                model.EndpointSha256 != ChatSettingsResolver.EndpointSha256(settings.BaseUrl)) return response;

            Task<string> suggestion;
            var hash = checkpoint.Position.Hash;
            if (!_suggestions.TryGet(hash, out suggestion))
            {
                var context = journal.ReadFollowUpContext(address, request.RunId, request.TurnId, request.SessionRevision, token);
                if (context?.CheckpointHash != hash) return response;
                lock (_sync)
                {
                    token.ThrowIfCancellationRequested();
                    if (!_suggestions.TryGet(hash, out suggestion))
                    {
                        suggestion = GenerateAsync(settings, context);
                        _suggestions.Set(hash, suggestion);
                    }
                }
            }
            if (!suggestion.IsCompleted)
            {
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (token.Register(() => cancelled.TrySetResult(true)))
                    await Task.WhenAny(suggestion, cancelled.Task).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            var text = await suggestion.ConfigureAwait(false);
            if (!string.IsNullOrEmpty(text) && journal.CurrentFollowUp(address, request.RunId, request.TurnId,
                request.SessionRevision, token)?.Position.Hash == hash) response.Text = text;
            return response;
        }

        private async Task<string> GenerateAsync(AppSettings source, ChatFollowUpContext context)
        {
            var summary = context.Run.KernelState.Summary;
            var status = summary.Lifecycle == RunLifecycle.Completed ? "completed" :
                summary.Lifecycle == RunLifecycle.Cancelled ? "cancelled" : "failed";
            var user = Clip(context.UserText, 1400);
            var answer = summary.Lifecycle == RunLifecycle.Completed ? Clip(summary.AssistantMessage, 1200) : string.Empty;
            var recent = context.RecentMessages.Select(message => message.Role + ": " + Clip(message.Content, 400));
            var prompt = "Last user request: " + user + "\nRecent messages:\n" + string.Join("\n", recent) +
                "\nRun status: " + status + "\nFinal answer: " + answer;
            var role = context.Run.ModelConfiguration.SystemPromptRole;
            var messages = role == "developer" || role == "system"
                ? new[] { new ChatMessage { Role = role, Content = Instruction }, new ChatMessage { Role = "user", Content = prompt } }
                : new[] { new ChatMessage { Role = "user", Content = Instruction + "\n\n" + prompt } };

            var settings = source.Clone();
            settings.Model = context.Run.ModelConfiguration.Model;
            settings.StreamResponses = false;
            settings.MaxTokens = 96;
            settings.RequestTimeoutSeconds = source.RequestTimeoutSeconds > 0 ? Math.Min(15, source.RequestTimeoutSeconds) : 15;
            settings.DebugModelTraffic = false;
            settings.PersistModelTraffic = false;
            try
            {
                var result = await _complete(settings, messages, new LlmRequestOptions {
                    ReasoningEnabled = false, TracePurpose = "chat_follow_up"
                }, null, _lifetime).ConfigureAwait(false);
                var text = result?.Content?.Trim();
                return string.IsNullOrWhiteSpace(text) || text.Length > 240 || text.Any(char.IsControl) ||
                    string.Equals(text, "NONE", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(result.RefusalContent) ||
                    result.NativeToolCallsObserved || result.NativeToolCalls?.Count > 0 ||
                    result.Termination != LlmCompletionTermination.Completed && result.Termination != LlmCompletionTermination.Unspecified
                    ? null : text;
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { throw; }
            catch (Exception) { return null; }
        }

        private static string Clip(string text, int limit)
        {
            text = (text ?? string.Empty).Trim();
            if (text.Length <= limit) return text;
            return text.Substring(0, char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit);
        }
    }
}
