using System;
using System.Collections.Generic;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    public sealed partial class ChatStore : IConversationStore, IConversationContextStore
    {
        ChatSession IConversationStore.LoadOrCreateActive(string host, string key, string title)
            => LoadOrCreateActive(host, key, title);
        ChatSession IConversationStore.Load(string host, string key, string id) => Load(host, key, id);
        ChatSession IConversationStore.Load(string id) => Load(id);
        bool IConversationStore.IsPersisted(ChatSession session) => IsPersisted(session);
        IReadOnlyList<ChatSessionHeader> IConversationStore.ListHeaders(string host, string key, string title)
            => ListHeaders(host, key, title);
        ChatSession IConversationStore.Move(ChatSession session, string host, string key, string title)
            => Move(session, host, key, title);
        void IConversationStore.MoveDocument(string oldHost, string oldKey, string host, string key, string title, string path)
            => MoveDocument(oldHost, oldKey, host, key, title, path);
        bool IConversationStore.Delete(string host, string key, string id) => Delete(host, key, id);
        bool IConversationStore.DeleteDocument(string host, string key) => DeleteDocument(host, key);
        string IConversationStore.LoadActiveSessionId(string host, string key) => LoadActiveSessionId(host, key);
        void IConversationStore.SaveActiveSessionId(string host, string key, string id)
            => SaveActiveSessionId(host, key, id);

        ChatSession IConversationStore.CreateTransient(string host, string documentKey, string documentTitle,
            string title, string documentAuthorityId)
        {
            var session = CreateTransient(host, documentKey, documentTitle, title);
            session.DocumentAuthorityId = documentAuthorityId;
            return session;
        }

        public ChatSessionHeader ReadHeader(string sessionId, bool includeStorageUsage = false)
        { return ReadSessionHeader(sessionId, includeStorageUsage); }

        public ChatOverview ReadOverview(ChatSession scope, string id, bool metadataOnly = false)
        { return ReadChatOverview(scope, id, metadataOnly); }

        IReadOnlyList<ChatSessionHeader> IConversationStore.ListHeaders(bool includeStorageUsage, bool documentsOnly)
        {
            var headers = ListHeaders(includeStorageUsage);
            return documentsOnly ? headers.Where(header => string.IsNullOrEmpty(header.WorkspaceId)).ToArray() : headers;
        }

        public bool PrepareInterruptedRunRecovery(ChatSession session, string runId)
        {
            var openToolExecution = HasOpenToolExecution(session, runId);
            CloseOpenSteps(
                session,
                runId,
                "interrupted",
                "Runtime stopped before the model step reached a terminal event.");
            return openToolExecution;
        }

        public ContextWorkingSet RestoreWorkingSet(ChatSession session, int recentResults,
            int workingBudget, System.Threading.CancellationToken token = default(System.Threading.CancellationToken))
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            token.ThrowIfCancellationRequested();
            var active = ContextCompactionRuntime.BuildActiveWindow(session);
            return ContextWorkingSet.Restore(session, active, workingBudget);
        }
    }
}
