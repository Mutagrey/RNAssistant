using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;

namespace RNAssistant.Core.Services
{
    // Shared admission/projection from the accepted question fact. The application
    // owner holds its session lease, then appends an ordinary accepted user fact.
    public static class UserQuestionAnswers
    {
        public static PendingUserQuestions Pending(ChatSession session, ChatBlobStore payloads)
        {
            var run = session?.LastRun;
            var summary = run?.KernelState?.Summary;
            if (summary?.Lifecycle != RunLifecycle.Completed || summary.Reason != "awaiting_user") return null;
            var fact = session.Messages?.FindLast(item => item != null && item.RunId == run.RunId &&
                item.ToolResultProtocolVersion == ToolResultWire.CurrentVersion && !string.IsNullOrWhiteSpace(item.ToolCallId));
            if (fact?.ToolName != UserQuestionToolCatalog.AskToolId)
                throw new InvalidOperationException("The waiting run has no accepted question result.");
            if (fact.ResultPayload != null)
            {
                if (payloads == null || fact.ResultPayload.ByteLength > 1024 * 1024)
                    throw new InvalidOperationException("The accepted question payload is unavailable or too large.");
                fact = JsonConvert.DeserializeObject<ChatMessage>(JsonConvert.SerializeObject(fact));
                fact.Content = ToolResultPersistence.ReadContent(fact, payloads);
            }
            ToolResultWireReadResult wire; string error;
            if (!ToolResultHistoryReader.TryRead(fact, out wire, out error) || wire.Result.Status != ToolResultStatus.Ok)
                throw new InvalidOperationException("The accepted question result is invalid: " + error);
            var questions = ParseSet(wire.Result.DataJson);
            if (questions == null)
                throw new InvalidOperationException("The accepted questions are missing.");
            return new PendingUserQuestions { RunId = run.RunId, QuestionSet = questions };
        }

        public static UserQuestionSet ParseSet(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var data = JsonConvert.DeserializeObject<UserQuestionSet>(json, new JsonSerializerSettings {
                MaxDepth = 16, CheckAdditionalContent = true, TypeNameHandling = TypeNameHandling.None });
            if (data?.Type != "rnassistant.questions" || string.IsNullOrWhiteSpace(data.QuestionSetId) ||
                data.Questions == null || data.Questions.Count < 1 || data.Questions.Count > 3 ||
                data.Questions.Any(q => q == null || string.IsNullOrWhiteSpace(q.Id) ||
                    string.IsNullOrWhiteSpace(q.Prompt) || (q.Selection != "single" && q.Selection != "multiple") ||
                    q.Options == null || q.Options.Count < 2 || q.Options.Count > 4 ||
                    q.Options.Any(o => o == null || string.IsNullOrWhiteSpace(o.Id) || string.IsNullOrWhiteSpace(o.Label)))) return null;
            return data;
        }

        public static string Accept(ChatSession session, UserQuestionAnswerCommand command, ChatBlobStore payloads)
        {
            var pending = Pending(session, payloads);
            if (pending == null || command == null || pending.RunId != command.RunId)
                throw new ArgumentException("The question run is stale, missing or already answered.");
            return Accept(pending.QuestionSet, command);
        }

        public static string Accept(UserQuestionSet questions, UserQuestionAnswerCommand command)
        {
            if (questions == null || questions.Type != "rnassistant.questions" ||
                string.IsNullOrWhiteSpace(questions.QuestionSetId) ||
                command == null || command.QuestionSetId != questions.QuestionSetId)
                throw new ArgumentException("The question set is missing, stale or already answered.");
            if (questions.Questions == null || questions.Questions.Count < 1 || questions.Questions.Count > 3 ||
                command.Answers == null || command.Answers.Count != questions.Questions.Count ||
                command.Answers.Any(answer => answer == null || string.IsNullOrWhiteSpace(answer.QuestionId)) ||
                command.Answers.Select(answer => answer.QuestionId).Distinct(StringComparer.Ordinal).Count() != command.Answers.Count)
                throw new ArgumentException("Provide exactly one answer to each question.");
            var replies = new List<string>();
            foreach (var question in questions.Questions)
            {
                var answer = command.Answers.SingleOrDefault(item => item.QuestionId == question.Id);
                if (answer == null) throw new ArgumentException("Unknown or missing question ID.");
                var selected = answer.OptionIds ?? new List<string>();
                var text = (answer.FreeText ?? string.Empty).Trim();
                if (selected.Count > 4 || selected.Distinct(StringComparer.Ordinal).Count() != selected.Count ||
                    selected.Any(id => !question.Options.Any(option => option.Id == id)) ||
                    question.Selection == "single" && selected.Count > 1 ||
                    !question.AllowFreeText && text.Length > 0 || text.Length > 4000 ||
                    (!answer.Skipped && selected.Count == 0 && text.Length == 0) ||
                    (answer.Skipped && (selected.Count > 0 || text.Length > 0)))
                    throw new ArgumentException("Invalid choices or free text for question: " + question.Header);
                var selections = question.Options.Where(option => selected.Contains(option.Id)).Select(option => option.Label);
                var reply = answer.Skipped ? "Пропущен пользователем — ответ не предоставлен." :
                    string.Join("; ", selections.Concat(text.Length == 0 ? new string[0] : new[] { text }));
                replies.Add("Вопрос: " + question.Prompt + "\nОтвет: " + reply);
            }
            return "Ответы на вопросы:\n\n" + string.Join("\n\n", replies);
        }
    }
}
