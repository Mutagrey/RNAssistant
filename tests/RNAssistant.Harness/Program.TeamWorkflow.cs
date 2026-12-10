using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Runtime;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static string TeamSalesCsv()
        {
            var workbook = new ExcelReportWorkflowFixture(FakeOfficeAdapter.ForHost("Excel"));
            var cells = workbook.Before["sheets"][0]["cells"];
            return string.Join("\n", Enumerable.Range(1, 7).Select(row =>
                string.Join(",", Enumerable.Range(1, 3).Select(column => cells[row + ":" + column].ToString())))) + "\n";
        }

        private static int PrepareTeamWorkspace(string directory)
        {
            if (Directory.Exists(directory)) throw new IOException("Use a fresh fixture directory.");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "sales.csv"), TeamSalesCsv());
            File.WriteAllText(Path.Combine(directory, "index.html"),
                "<!doctype html><button id=\"show\">Show</button><p id=\"result\"></p>" +
                "<script>document.getElementById('show').onclick=()=>document.getElementById('result').textContent='North=0 South=0 West=0';</script>");
            return 0;
        }

        private static int CheckTeamWorkspace(string directory, int participants)
        {
            var root = Path.GetFullPath(directory);
            var demo = Path.Combine(root, "demo");
            var project = Path.Combine(demo, "workspace");
            var paths = AppDataPaths.CreateForRoot(demo);
            var outcome = JObject.Parse(File.ReadAllText(Path.Combine(demo, "outcome.json")));
            var parentId = (string)outcome["session"];
            using (var reopened = new WorkspaceConversationService(paths))
            {
                var store = reopened.ConversationStore;
                var workspaceId = store.ReadHeader(parentId).WorkspaceId;
                if (string.IsNullOrEmpty(workspaceId)) throw new InvalidDataException("Missing coordinator workspace.");
                var chats = store.ListHeaders(false).Where(header => header.WorkspaceId == workspaceId)
                    .Select(header => store.Load(header.Id)).ToArray();
                var parent = chats.Single(chat => chat.Id == parentId);
                var sameRun = parent.LastRun?.RunId == (string)outcome["run"];
                var replies = parent.Messages.Where(m => m.AgentCommunication?.Resolution != null).ToArray();
                var cited = RunViewStateProjector.Create(parent).ModelResults.SelectMany(claim => claim.Evidence).ToArray();
                var citedReplies = replies.All(reply => cited.Contains(reply.AgentCommunication.MessageId, StringComparer.OrdinalIgnoreCase));
                var firstEdit = parent.Messages.FindIndex(m => ResourceMutationToolCatalog.Owns(m.ToolName) &&
                    m.ResourceEffect?.Outcome == ResourceEffectOutcome.VerifiedChanged);
                var waitedForReplies = firstEdit >= 0 &&
                    parent.Messages.FindLastIndex(m => m.AgentCommunication?.Resolution != null) < firstEdit;
                var correlated = chats.Where(chat => chat.Id != parentId).All(child => {
                    var requests = child.Messages.Where(m => m.AgentCommunication?.Assignment == true &&
                        m.AgentCommunication.Sender?.ChatId == parentId).ToArray();
                    return requests.Length == 1 && replies.Count(m =>
                        m.AgentCommunication.Sender?.ChatId == child.Id &&
                        m.AgentCommunication.ReplyTo == requests[0].AgentCommunication.MessageId &&
                        m.AgentCommunication.Resolution == AgentAssignmentOutcome.Completed) == 1;
                });
                var completed = chats.All(chat => chat.LastRun?.KernelState?.Summary.Lifecycle == RunLifecycle.Completed &&
                    chat.LastRun.KernelState.Summary.ToolCounts.WriteUnknown == 0 &&
                    RunViewStateProjector.Create(chat).ModelOutcome == "completed");
                // The report task asks for verification. A voluntary read is
                // allowed, but declaring it mandatory changes the user's task.
                var noExtraReadRequirement = parent.LastRun?.WorkspaceAcceptance?.AfterChange == ChangedFileCheck.None;
                var readers = chats.Where(chat => participants == 1 || chat.Id != parentId);
                var readSource = readers.All(chat => {
                    var deadline = chat.Id == parentId ? firstEdit : chat.Messages.FindIndex(message =>
                        message.ToolName == AgentCommunicationToolCatalog.Resolve &&
                        message.ExecutionProgress?.Outcome == ToolExecutionOutcome.Ok);
                    return chat.Messages.Take(deadline).Any(message => message.ToolName == "core.read" &&
                        message.ExecutionProgress?.Outcome == ToolExecutionOutcome.Ok &&
                        ToolResultHistoryReader.TryRead(message, out var wire, out _) &&
                        (string)wire.Data?["target"] == "sales.csv" && (bool?)wire.Data?["complete"] == true);
                });
                var onlyCoordinatorEdited = chats.Where(chat => chat.Id != parentId).All(chat =>
                    chat.Messages.All(message => message.ResourceEffect == null));
                var sourcePreserved = File.ReadAllBytes(Path.Combine(project, "sales.csv"))
                    .SequenceEqual(System.Text.Encoding.UTF8.GetBytes(TeamSalesCsv()));
                var passed = sameRun && chats.Length == participants && replies.Length == participants - 1 &&
                    completed && noExtraReadRequirement && correlated && citedReplies && waitedForReplies && sourcePreserved && readSource && onlyCoordinatorEdited;
                File.WriteAllText(Path.Combine(root, "sessions.json"), JsonConvert.SerializeObject(chats, Formatting.Indented));
                File.WriteAllText(Path.Combine(root, "delivery.json"), JsonConvert.SerializeObject(new {
                    passed, sameRun, completed, noExtraReadRequirement, correlated, citedReplies, waitedForReplies, sourcePreserved, readSource, onlyCoordinatorEdited,
                    participants = chats.Length, replies = replies.Length
                }));
                return passed ? 0 : 1;
            }
        }
    }
}
