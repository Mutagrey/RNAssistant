using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RNAssistant.Application.Conversations;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static ChatSession AddGroupChat(IConversationStore store, ChatSession source, string title)
        {
            var chat = store.CreateTransient(source.Host, source.DocumentKey, source.DocumentTitle, title, source.DocumentAuthorityId);
            chat.Messages.Add(new ChatMessage { Role = "user", Content = "Preserve history " + title });
            store.Save(chat);
            return chat;
        }

        private static ChatGroup GroupChange(ConversationGroupService groups, ChatSession scope, ChatGroupAction action, ChatGroup group,
            string name = null, params string[] members)
        {
            return groups.Change(scope, new ChatGroupChange { Action = action, GroupId = group?.Id,
                ExpectedRevision = group?.Revision, Name = name, Members = members }, Guid.NewGuid().ToString("N")).Group;
        }
        private static void AgentGroupsLifecycle()
        {
            WithJournalInput(true, (paths, journal, parent, scope) => {
                IConversationStore store = journal;
                var groups = NativeGroups(paths, journal, parent, new ResourceJournal(paths));
                var child = AddGroupChat(store, parent, "Child");
                var before = child.StorageHeadHash;
                var first = GroupChange(groups, parent, ChatGroupAction.Create, null, "Chess");
                var second = GroupChange(groups, parent, ChatGroupAction.Create, null, "Review");
                first = GroupChange(groups, parent, ChatGroupAction.Add, first, null, parent.Id, child.Id, child.Id);
                second = GroupChange(groups, parent, ChatGroupAction.Add, second, null, child.Id);
                AssertEqual(2, first.Members.Count, "duplicate membership is a set");
                var repeated = groups.Change(parent, new ChatGroupChange { Action = ChatGroupAction.Add,
                    GroupId = first.Id, ExpectedRevision = first.Revision, Members = new[] { child.Id } }, "duplicate");
                AssertTrue(!repeated.Changed && repeated.Group.Revision == first.Revision, "repeated add has verified no change");
                AssertEqual(before, store.Load(child.Id).StorageHeadHash, "groups do not write the target chat/context/run");
                first = GroupChange(groups, parent, ChatGroupAction.Remove, first, null, child.Id);
                AssertTrue(groups.Read(parent).Single(g => g.Id == second.Id).Members.Contains(child.Id), "remove affects one group");
                var reopened = new ConversationJournal(paths, scope);
                store = reopened;
                groups = NativeGroups(paths, reopened, child, new ResourceJournal(paths));
                var header = store.ReadHeader(child.Id);
                AssertEqual(child.Title, header.Title, "member survives reopen");
                AssertEqual(child.DocumentAuthorityId, header.DocumentAuthorityId, "header carries exact document identity");
                AssertTrue(store.Delete(parent.Host, parent.DocumentKey, parent.Id), "creator deleted by existing owner");
                AssertEqual(2, groups.Read(child).Count, "group lifetime is independent of its creator");
                AssertEqual(0, groups.Read(child).Single(g => g.Id == first.Id).Members.Count, "deleted chat is hidden from every membership");
                GroupChange(groups, child, ChatGroupAction.Delete, second);
                AssertEqual(before, store.Load(child.Id).StorageHeadHash, "deleting group preserves child history");
                var gc = CasService(paths, new ChatStore(paths), new VbaJournalStore(paths), () => StorageProtector.None).Collect();
                AssertTrue(gc.Completed, "existing resource journal is a CAS reachability source");
                AssertEqual("Chess", NativeGroups(paths, new ConversationJournal(paths, scope), child, new ResourceJournal(paths)).Read(child).Single().Name, "empty group survives restart and CAS GC");
                var forgotten = new ChatGroupChange { Action = ChatGroupAction.Add, GroupId = second.Id,
                    ExpectedRevision = second.Revision, Members = new[] { child.Id } };
                RuntimeThrows<ChatConcurrencyException>(() => groups.Change(child, forgotten, "late-add"));
            });
        }

        private static void AgentGroupsConcurrentChanges()
        {
            WithJournalInput(true, (paths, journal, source, scope) => {
                IConversationStore store = journal;
                ConversationGroupService OpenGroups() => NativeGroups(paths, new ConversationJournal(paths, scope), source, new ResourceJournal(paths));
                var groups = OpenGroups();
                var a = AddGroupChat(store, source, "A");
                var b = AddGroupChat(store, source, "B");
                var group = GroupChange(groups, source, ChatGroupAction.Create, null, "Work");
                var add = new ChatGroupChange { Action = ChatGroupAction.Add, GroupId = group.Id,
                    ExpectedRevision = group.Revision, Members = new[] { a.Id, b.Id } };
                // Compete while the first writer owns the scope, then exercise the stale revision after release.
                var winner = groups.Change(source, add, "add-members", () => Task.Run(() => {
                    RuntimeThrows<IOException>(() => OpenGroups().Change(source, add, "competing-add"));
                    RuntimeThrows<IOException>(() => store.Delete(b.Host, b.DocumentKey, b.Id));
                }).GetAwaiter().GetResult());
                AssertTrue(winner.Changed && winner.Group.Members.Count == 2, "one exact revision wins");
                RuntimeThrows<ChatConcurrencyException>(() => OpenGroups().Change(source, add, "stale-add"));
                group = winner.Group;
                RuntimeThrows<ChatConcurrencyException>(() => GroupChange(groups, source, ChatGroupAction.Create, null, "work"));
                RuntimeThrows<ChatConcurrencyException>(() => GroupChange(groups, source, ChatGroupAction.Add, group, null, "foreign-chat"));
                AssertTrue(store.Delete(b.Host, b.DocumentKey, b.Id), "delete after membership lease release");
                RuntimeThrows<ChatConcurrencyException>(() => GroupChange(groups, source, ChatGroupAction.Add, group, null, b.Id));
                AssertTrue(!groups.Read(source).Single().Members.Contains(b.Id), "add/delete race never resurrects a chat");
                var create = new ChatGroupChange { Action = ChatGroupAction.Create, Name = "Once" };
                var once = groups.Change(source, create, "same-operation");
                AssertTrue(!groups.Change(source, create, "same-operation").Changed, "verified creation identity is reused");
                GroupChange(groups, source, ChatGroupAction.Delete, once.Group);
                RuntimeThrows<ChatConcurrencyException>(() => groups.Change(source, create, "same-operation"));
            });
        }

        private static void AgentGroupsToolAndDiscovery()
        {
            WithJournalInput(true, (paths, journal, source, key) => {
                var peer = AddGroupChat(journal, source, "Peer");
                var inbox = new ConversationInboxService(journal);
                var service = new AgentCommunicationService();
                var started = 0;
                var scope = StoredAgentScope(journal, inbox, source, _ => started++);
                scope.Groups = NativeGroups(paths, journal, source, new ResourceJournal(paths));
                service.Register(scope);
                // JournalGroupConsumers exercises the full tool mutation with an accepted call.
                service.Group(source, 2, new AgentGroupRequest { Action = "create", Name = "Chess" }, "create", null, inbox);
                service.Group(source, 2, new AgentGroupRequest { Action = "add", Group = "Chess",
                    AgentIds = new[] { AgentChatAddress.IdFor(peer.Id) } }, "add", null, inbox);
                var entry = AgentCommunicationToolCatalog.GetTools().Single(e => e.Id == AgentCommunicationToolCatalog.Group);
                var registry = new ToolHandlerRegistry(); registry.Register(new ToolRegistration(new ToolDescriptor(entry.Id, entry.Description,
                    entry.ArgumentSchemaJson), entry.Policy, entry.Binding, entry.ContractVersion), new AgentCommunicationToolHandler(service, inbox, source, 2));
                var runtime = new ToolRuntime(registry, "plan", false, true, null);
                var call = new ToolCall("group_list", entry.Id, "{\"action\":\"list\"}");
                var listing = runtime.ExecuteAsync(new ToolExecutionContext(call, runtime.Describe(call), "run", "turn", "step",
                    DateTime.UtcNow, false, 10), CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(ToolExecutionOutcome.Ok, listing.Outcome, "list verifies no mutation under the unified tool policy");
                AssertEqual(0, started, "group operations never start/wake participants");
                var page = service.Discover(source, 2, group: "Chess");
                AssertEqual(AgentChatAddress.IdFor(peer.Id), page.Peers.Single().AgentId, "group filter resolves the same participant");
                for (var i = 0; i < 53; i++) AddGroupChat(journal, source, "Archived " + i);
                var first = service.Discover(source, 2); var next = service.Discover(source, 2, afterAgent: first.NextAgent);
                AssertTrue(first.Truncated && !next.Truncated && first.Peers.Count + next.Peers.Count == 55, "catalog pages all chats independently of participant budget");
                AssertEqual(55, first.Peers.Concat(next.Peers).Select(p => p.AgentId).Distinct().Count(), "no duplicate tree memberships in discovery");
                RuntimeThrows<AgentCommunicationException>(() => service.Group(source, 0, new AgentGroupRequest { Action = "list" }, "off", null));
                var projection = JsonConvert.SerializeObject(service.Group(source, 2, new AgentGroupRequest { Action = "list" }, "read", null));
                AssertTrue(!projection.Contains("cg_") && !projection.Contains("rna://") && !projection.Contains(peer.Id), "model sees names and public addresses only");
            });
        }
    }
}
