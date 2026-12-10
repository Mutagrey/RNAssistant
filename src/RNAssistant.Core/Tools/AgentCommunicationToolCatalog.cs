using System.Collections.Generic;

namespace RNAssistant.Core.Tools
{
    public static class AgentCommunicationToolCatalog
    {
        public const string List = "agents.list";
        public const string Send = "agents.send";
        public const string Wait = "agents.wait";
        public const string Spawn = "agents.spawn";
        public const string Cancel = "agents.cancel";
        public const string Pause = "agents.pause";
        public const string Resume = "agents.resume";
        public const string Group = "agents.group";
        public const string Resolve = "agents.resolve";
        public static bool Owns(string id) { return id == List || id == Send || id == Wait || id == Spawn || id == Cancel || id == Pause || id == Resume || id == Group || id == Resolve; }
        public static ToolBinding Binding(string id) { return new ToolBinding("conversation." + id + ".v" + Version(id)); }
        public static string Version(string id) { return id == List ? "5" : id == Group || id == Resolve ? "1" : id == Cancel || id == Pause || id == Resume ? "1" : id == Spawn ? "4" : id == Send ? "6" : id == Wait ? "5" : "3"; }
        public static IEnumerable<ToolCatalogEntry> GetTools()
        {
            yield return Entry(Resolve, "Report an incoming assignment once to its sender. Never retry unknown delivery. Send corrections as messages.",
                "{\"type\":\"object\",\"properties\":{\"request_id\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Received assignment message_id.\"},\"outcome\":{\"type\":\"string\",\"enum\":[\"completed\",\"failed\",\"declined\"],\"description\":\"Your final assessment.\"},\"text\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":131072,\"description\":\"Result, checks and gaps.\"}},\"required\":[\"request_id\",\"outcome\",\"text\"],\"additionalProperties\":false}");
            yield return Entry(Group, "Manage groups on request. List samples members. Use agents.list(group) for all. Membership grants no rights. Reread uncertain changes.",
                "{\"type\":\"object\",\"properties\":{\"action\":{\"type\":\"string\",\"enum\":[\"list\",\"create\",\"rename\",\"add\",\"remove\",\"delete\"],\"description\":\"Group operation.\"},\"group\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":120,\"description\":\"Exact group except list/create.\"},\"name\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":120,\"description\":\"Unique name for create/rename.\"},\"agent_ids\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":50,\"items\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64},\"description\":\"Members for add/remove.\"},\"after\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":120,\"description\":\"List from NextGroup.\"}},\"required\":[\"action\"],\"additionalProperties\":false}");
            yield return Entry(Pause, "Pause a live peer. Requested means intake. Paused follows read-back, closes unstarted calls and preserves run/budget. Never retry Unconfirmed.",
                "{\"type\":\"object\",\"properties\":{\"agent_id\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Exact agent_id from roster or message.\"}},\"required\":[\"agent_id\"],\"additionalProperties\":false}");
            yield return Entry(Resume, "Release a live peer's agent-origin pause only. Released confirms gate release. User Stop, approval and restart need human action. Never retry Unconfirmed.",
                "{\"type\":\"object\",\"properties\":{\"agent_id\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Exact agent_id from roster or message.\"}},\"required\":[\"agent_id\"],\"additionalProperties\":false}");
            yield return Entry(Cancel, "Cancel a peer run or saved wait. Requested means intent. Only Cancelled confirms. Check uncertain effects. Queues and descendants survive. Inspect Unconfirmed, never retry.",
                "{\"type\":\"object\",\"properties\":{\"agent_id\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Exact agent_id from roster or message.\"}},\"required\":[\"agent_id\"],\"additionalProperties\":false}");
            yield return Entry(List, "List up to 50 saved peers (is_self marks this chat) or assignments. Verify claims.",
                "{\"type\":\"object\",\"properties\":{\"query\":{\"type\":\"string\",\"maxLength\":200,\"description\":\"Title substring.\"},\"agent_id\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Exact peer address.\"},\"group\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":120,\"description\":\"Exact group.\"},\"after_agent\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Previous NextAgent.\"},\"assignments\":{\"type\":\"string\",\"enum\":[\"incoming\",\"outgoing\"],\"description\":\"Assignments instead of peers. Only after_request may accompany this.\"},\"after_request\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Previous NextRequest.\"}},\"required\":[],\"additionalProperties\":false}");
            yield return Entry(Send, "Message a saved peer. Never combine reply_to and assignment. Batch independent sends only. queued confirms intake. Recruitment counts toward participant limit. Never retry unknown delivery.",
                "{\"type\":\"object\",\"properties\":{\"agent_id\":{\"type\":\"string\",\"minLength\":1,\"description\":\"Recipient agent_id.\"},\"text\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":131072,\"description\":\"Message with context.\"},\"expect_reply\":{\"type\":\"boolean\",\"description\":\"Request reply. Wait by returned message_id.\"},\"reply_to\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64,\"description\":\"Incoming message_id. Reply to its sender.\"},\"assignment\":{\"type\":\"boolean\",\"description\":\"Require agents.resolve. Excludes reply_to.\"}},\"required\":[\"agent_id\",\"text\"],\"additionalProperties\":false}");
            yield return Entry(Spawn, "Create a saved peer with inherited model and restrictions, fresh history. Reuse agent_id on intake failure. Never repeat uncertain creation. Limit includes self, descendants and recruits.",
                "{\"type\":\"object\",\"properties\":{\"title\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":200,\"description\":\"Single-line title.\"},\"initial_message\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":131072,\"description\":\"Omit for idle peer.\"},\"expect_reply\":{\"type\":\"boolean\",\"description\":\"Request initial_message reply.\"},\"assignment\":{\"type\":\"boolean\",\"description\":\"Require initial_message resolution.\"}},\"required\":[\"title\"],\"additionalProperties\":false}");
            yield return Entry(Wait, "Wait alone after independent work. Earlier replies count. RepliesReady confirms correlation only. Check partial matches on timeout and handle InputPending. Human input and Stop take priority. Restart needs user continuation.",
                "{\"type\":\"object\",\"properties\":{\"timeout_seconds\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":10,\"description\":\"Seconds, default 5.\"},\"requests\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":32,\"items\":{\"type\":\"string\",\"minLength\":1,\"maxLength\":64},\"description\":\"Sent expect_reply or assignment message IDs. Omit for next input.\"},\"mode\":{\"type\":\"string\",\"enum\":[\"any\",\"all\"],\"description\":\"Default any. all requires requests.\"},\"until\":{\"type\":\"string\",\"enum\":[\"reply\",\"completion\"],\"description\":\"Default reply. completion requires assignment IDs and counts completed, failed and declined reports.\"}},\"required\":[],\"additionalProperties\":false}");
        }
        private static ToolCatalogEntry Entry(string id, string description, string schema)
        {
            var mutation = id == Send || id == Spawn || id == Cancel || id == Pause || id == Resume || id == Group || id == Resolve;
            return new ToolCatalogEntry { Id = id, Host = "Common", Name = id.Replace('.', '_'), Description = description,
                ArgumentSchemaJson = schema, ContractVersion = Version(id), BuiltIn = true, Enabled = true, Scope = "session", AgentCanRun = true,
                MutatesLocalState = mutation, Binding = Binding(id),
                Policy = new ToolPolicy(mutation ? ToolEffect.Write : ToolEffect.Read,
                    mutation ? ToolVerification.Tool : ToolVerification.None, false, id == List, new[] { "agent", "plan" },
                    evidenceEligibility: mutation ? EvidenceEligibility.Eligible : EvidenceEligibility.None,
                    independentAgentMessage: id == Send) };
        }
    }
}
