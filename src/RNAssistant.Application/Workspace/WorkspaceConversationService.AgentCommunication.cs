using System;
using System.Linq;
using RNAssistant.Application.Conversations;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Persistence;

using RNAssistant.Core.Storage;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Runtime
{
    public sealed partial class WorkspaceConversationService
    {
        internal IConversationStore ConversationStore { get { return _conversationStore; } }
        internal AgentCommunicationService AgentCommunication { get; set; }
        internal Action<string, string, WorkspaceRunEvent> AgentProgress { get; set; }

        private ConversationGroupService NativeGroups(ChatSession scope)
        {
            return new ConversationGroupService(_conversationStore, DocumentArtifactStore.PlanScope(scope),
                _storage.Journal, _storage.Journal, _storage.Journal, _storage.Payloads,
                (session, context) => _conversationRouter.MutationOrigin(session, context));
        }

        public System.Collections.Generic.IReadOnlyList<RNAssistant.Application.Contracts.ConversationGroupScopeView> ChatGroupCatalog(
            System.Collections.Generic.IEnumerable<ChatSessionHeader> headers)
        {
            return (headers ?? new ChatSessionHeader[0])
                .GroupBy(header => header.WorkspaceId)
                .SelectMany(group => {
                    var header = group.First();
                    var scope = new ChatSession { Host = "Workspace", DocumentKey = header.WorkspaceId,
                        WorkspaceId = header.WorkspaceId };
                    return NativeGroups(scope).Catalog(group);
                }).ToArray();
        }

        public RNAssistant.Application.Contracts.ChangeChatGroupResponse ChangeChatGroup(RNAssistant.Application.Contracts.ChangeChatGroupRequest request)
        {
            var workspace = _workspaces.OpenConnected(request.WorkspaceId);
            var scope = string.IsNullOrEmpty(request.SessionId) ? new ChatSession { Id = null, Host = "Workspace",
                DocumentKey = workspace.WorkspaceId, WorkspaceId = workspace.WorkspaceId } : GetSession(workspace, request.SessionId);
            return NativeGroups(scope).Change(scope, request);
        }

        internal void RegisterAgentScope(WorkspaceDescriptor workspace, AppSettings settings, Func<string> key)
        {
            var captured = settings.Clone();
            AgentCommunication.Register(new AgentConversationScope {
                Key = "workspace:" + workspace.WorkspaceId,
                Groups = NativeGroups(new ChatSession { Host = "Workspace", DocumentKey = workspace.WorkspaceId,
                    WorkspaceId = workspace.WorkspaceId }),
                Catalog = new ConversationCatalogService(_conversationStore, _storage.Payloads),
                Contains = session => session?.WorkspaceId == workspace.WorkspaceId,
                ReadCatalog = () => _conversationStore.ListHeaders(includeStorageUsage: false)
                    .Where(header => header.WorkspaceId == workspace.WorkspaceId)
                    .Select(header => AgentEndpoint(workspace, new AgentChatAddress { Source = "workspace", ChatId = header.Id,
                        WorkspaceId = workspace.WorkspaceId, Title = header.Title, ScopeTitle = header.DocumentTitle }, captured, key)).ToArray(),
                Prepare = (source, title) => {
                    _workspaces.OpenConnected(workspace.WorkspaceId);
                    var child = _conversationStore.CreateTransient("Workspace", workspace.WorkspaceId, workspace.Name, title);
                    child.WorkspaceId = workspace.WorkspaceId;
                    return child;
                },
                Commit = child => _conversationStore.Commit(child, new ConversationCommit()),
                Endpoint = address => AgentEndpoint(workspace, address, captured, key)
            });
        }

        private AgentConversationEndpoint AgentEndpoint(WorkspaceDescriptor workspace, AgentChatAddress address,
            AppSettings settings, Func<string> key)
        {
            var workspaceId = workspace.WorkspaceId;
            Action<WorkspaceRunEvent> progress = value => AgentProgress?.Invoke(workspaceId, address.ChatId, value);
            Action<ChatSession> changed = current => progress(new WorkspaceRunEvent("QueueChanged", current.LastRun?.KernelState?.Summary,
                null, ConversationEventFeed.Cursor(current)));
            return new AgentConversationEndpoint { Address = address,
                Runs = _activeRuns, Store = _conversationStore, Payloads = _storage.Payloads,
                Changed = changed,
                Inbox = _conversationInbox, Load = () => GetSession(_workspaces.OpenConnected(workspaceId), address.ChatId),
                Reserve = () => ReserveRun(address.ChatId, false),
                IsClosing = () => _conversationApplication.IsClosing || _titleLifetime.IsCancellationRequested,
                Validate = current => {
                    if (current == null || current.WorkspaceId != workspaceId) throw new InvalidOperationException("Исходный проект недоступен.");
                    ConversationRunPolicy.RequireCurrentSession(current);
                    return workspaceId;
                },
                Start = current => {
                    StartQueuedInputs(workspace, current.Id, settings, key, progress, null);
                    changed(current);
                } };
        }
    }
}
