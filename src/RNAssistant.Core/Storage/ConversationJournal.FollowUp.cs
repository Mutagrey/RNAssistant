using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    internal sealed partial class ConversationJournal
    {
        internal ChatFollowUpContext ReadFollowUpContext(ConversationMetadata address, string runId,
            string turnId, long observedRevision, CancellationToken token)
        {
            using (RuntimeStorageActivity.Acquire(_paths, token))
            {
                var selected = Access<(ConversationChatCommit Chat, string Hash, ConversationTextEntry User,
                    ConversationTextEntry[] Recent)?>((db, cursor) => {
                    var chat = TextChat(db, address.Id);
                    var checkpoint = FollowUpCheckpoint(db, chat, address, runId, turnId, observedRevision);
                    if (checkpoint == null) return null;
                    var tail = ReadWindowEntries(db, address.Id, chat.Fact.MessageCount, 48);
                    var user = tail.LastOrDefault(entry => IsFollowUpUser(entry, runId)) ??
                        ReadFollowUpUser(db, address.Id, runId);
                    if (user == null) return null;
                    var recent = tail.Reverse().Where(entry => entry.Header.Id != user.Header.Id &&
                        IsFollowUpContext(entry.Header)).Take(4).Reverse().ToArray();
                    return (Chat: chat.Fact, Hash: checkpoint.Position.Hash, User: user, Recent: recent);
                }, token);
                if (!selected.HasValue) return null;

                var snapshot = selected.Value;
                var run = LoadChatRun(snapshot.Chat);
                if (run.KernelState.Summary.Reason == "awaiting_user") return null;
                return new ChatFollowUpContext(snapshot.Hash, run, ReadChatBody(snapshot.User.Body),
                    snapshot.Recent.Select(entry => new ChatMessage {
                        Role = entry.Header.Role, Content = ReadChatBody(entry.Body)
                    }).ToArray());
            }
        }

        internal bool IsCurrentFollowUp(ConversationMetadata address, string runId, string turnId,
            long observedRevision, string checkpointHash, CancellationToken token)
        {
            return Access((db, cursor) => FollowUpCheckpoint(db, TextChat(db, address.Id), address,
                runId, turnId, observedRevision)?.Position.Hash == checkpointHash, token);
        }

        private RunCheckpointReceipt FollowUpCheckpoint(SqliteConnection db, ConversationChatReceipt chat,
            ConversationMetadata address, string runId, string turnId, long observedRevision)
        {
            if (!MatchesAddress(chat, address.Host, address.DocumentKey) || chat.Fact.RunState == null ||
                chat.Fact.Card.Address.WorkspaceId != address.WorkspaceId ||
                chat.Fact.Card.Address.DocumentAuthorityId != address.DocumentAuthorityId ||
                chat.Fact.Run?.RunId != runId || chat.Fact.Run.TurnId != turnId ||
                observedRevision > chat.Position.Sequence) return null;
            var run = CurrentRun(db, address.Id);
            if (run == null || run.Position.Sequence > observedRevision || run.Fact.RunId != runId ||
                run.Fact.TurnId != turnId || !TerminalRun(run.Fact.Lifecycle)) return null;
            return run;
        }

        private ConversationTextEntry ReadFollowUpUser(SqliteConnection db, string chatId, string runId)
        {
            var ids = new List<string>();
            using (var command = Command(db, "SELECT i.message FROM input_state i JOIN chat_message m ON m.stream=i.stream AND m.chat=i.recipient AND m.id=i.message WHERE i.stream=$stream AND i.recipient=$chat AND i.status='Applied' AND i.run=$run AND m.ordinal>=0 ORDER BY m.ordinal DESC LIMIT 8"))
            {
                command.Parameters.AddWithValue("$chat", chatId);
                command.Parameters.AddWithValue("$run", runId);
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) ids.Add(reader.GetString(0));
            }
            return ids.Select(id => ChatEntry(db, chatId, id)).FirstOrDefault(entry => IsFollowUpUser(entry, runId));
        }

        private static bool IsFollowUpUser(ConversationTextEntry entry, string runId)
        {
            var message = entry?.Header;
            return message?.RunId == runId && ConversationInputMessage.IsUserInput(message) &&
                message.AgentCommunication?.Sender == null && !message.ExcludeFromModelContext;
        }

        private static bool IsFollowUpContext(ChatMessage message)
        {
            return message.Activity == null && !message.ProtocolMessage && !message.RuntimeProjection && !message.ExcludeFromModelContext &&
                message.AgentCommunication?.Sender == null && (message.Role == "user" || message.Role == "assistant");
        }
    }

    internal sealed class ChatFollowUpContext
    {
        internal string CheckpointHash { get; }
        internal ChatRunRecord Run { get; }
        internal string UserText { get; }
        internal IReadOnlyList<ChatMessage> RecentMessages { get; }

        internal ChatFollowUpContext(string checkpointHash, ChatRunRecord run, string userText,
            IReadOnlyList<ChatMessage> recentMessages)
        {
            CheckpointHash = checkpointHash;
            Run = run;
            UserText = userText;
            RecentMessages = recentMessages;
        }
    }
}
