using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Application;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Storage;
using RNAssistant.Runtime;
using RNAssistant.Runtime.Contracts;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static int TeamWorkflow(string directory, int participants)
        {
            if (participants != 1 && participants != 2 && participants != 4)
                throw new ArgumentException("Use 1, 2 or 4 participants.");
            var root = Path.GetFullPath(directory);
            if (Directory.Exists(root)) throw new IOException("Use a fresh evidence directory.");
            var project = Path.Combine(root, "project");
            var paths = AppDataPaths.CreateForRoot(Path.Combine(root, "store"));
            var settings = new AppSettings {
                BaseUrl = Environment.GetEnvironmentVariable("RNA_BASE_URL") ?? throw new ArgumentException("RNA_BASE_URL"),
                Model = Environment.GetEnvironmentVariable("RNA_MODEL") ?? throw new ArgumentException("RNA_MODEL"),
                AgentResponseMode = AgentResponseModes.JsonObject, SystemPromptRole = "developer",
                ReasoningRequestMode = ReasoningRequestModes.ReasoningEffort, ContextWindowOverrideTokens = 32768,
                MaxTokens = 4096, Temperature = 0, SmartChatTitles = false, AutoConfirmToolActions = true,
                MaxAgentIterations = 18, MaxAgentToolSteps = 32, RequestTimeoutSeconds = 120
            };
            // Explicit transfer from the synthetic workbook. Peers share one Workspace scope.
            var workbook = new ExcelReportWorkflowFixture(FakeOfficeAdapter.ForHost("Excel"));
            var cells = workbook.Before["sheets"][0]["cells"];
            var csv = string.Join("\n", Enumerable.Range(1, 7).Select(row =>
                string.Join(",", Enumerable.Range(1, 3).Select(column => cells[row + ":" + column].ToString())))) + "\n";
            var delegation = participants == 1 ? "Выполни сам." :
                "Создай " + (participants - 1) + " помощников через agents.spawn с assignment=true. " +
                (participants == 2 ? "Поручи помощнику расчёт всех трёх регионов." :
                    "Поручи каждому расчёт одного региона (North, South, West).") +
                " Каждый читает sales.csv, передаёт сумму через agents.resolve и завершает работу. " +
                "Дождись результатов поручений через agents.wait, используй их в отчёте. Файлы меняет только координатор.";
            var task = delegation + " Исправь отчёт index.html по sales.csv. По нажатию кнопки #show " +
                "в #result должны появиться суммы Revenue по Region в формате North=N South=N West=N. " +
                "Сохрани исходный CSV. Отчёт автономный. Проверь результат.";
            File.WriteAllText(Path.Combine(root, "task.txt"), task);
            string parentId;
            using (var projects = new PluginApplicationService(paths))
            using (var runtime = new WorkspaceConversationService(paths))
            {
                var id = projects.CreateProjectWorkspace(new ProjectConnectionRequest { RootPath = project }).SelectedWorkspaceId;
                var workspace = new WorkspaceStore(paths).OpenConnected(id);
                File.WriteAllText(Path.Combine(project, "sales.csv"), csv);
                File.WriteAllText(Path.Combine(project, "index.html"),
                    "<!doctype html><button id=\"show\">Show</button><p id=\"result\"></p>" +
                    "<script>document.getElementById('show').onclick=()=>document.getElementById('result').textContent='North=0 South=0 West=0';</script>");
                parentId = runtime.CreateSession(workspace, "Report").Id;
                var run = runtime.SubmitInputAsync(workspace, new WorkspaceSubmitInputRequest {
                    SessionId = parentId, RequestId = "team-report", Message = task, AutoConfirmToolActions = true
                }, settings, () => "");
                if (!run.Wait(TimeSpan.FromMinutes(5)) || !runtime.RunsDrained.Wait(TimeSpan.FromMinutes(1)))
                    throw new TimeoutException("Team did not drain.");
                runtime.CloseAsync().GetAwaiter().GetResult();
            }

            using (var reopened = new WorkspaceConversationService(paths))
            {
                var store = reopened.ConversationStore;
                var chats = store.ListHeaders(false).Select(header => store.Load(header.Id)).ToArray();
                var parent = chats.Single(chat => chat.Id == parentId);
                var replies = parent.Messages.Where(m => m.AgentCommunication?.Resolution != null).ToArray();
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
                var readers = chats.Where(chat => participants == 1 || chat.Id != parentId);
                var readSource = readers.All(chat => chat.Messages.Any(message => message.ToolName == "core.read" &&
                    message.ExecutionProgress?.Outcome == ToolExecutionOutcome.Ok &&
                    ToolResultHistoryReader.TryRead(message, out var wire, out _) && (string)wire.Data?["target"] == "sales.csv"));
                var onlyCoordinatorEdited = chats.Where(chat => chat.Id != parentId).All(chat =>
                    chat.Messages.All(message => message.ResourceEffect == null));
                var sourcePreserved = File.ReadAllBytes(Path.Combine(project, "sales.csv"))
                    .SequenceEqual(System.Text.Encoding.UTF8.GetBytes(csv));
                var passed = chats.Length == participants && replies.Length == participants - 1 &&
                    completed && correlated && sourcePreserved && readSource && onlyCoordinatorEdited;
                File.WriteAllText(Path.Combine(root, "sessions.json"), JsonConvert.SerializeObject(chats, Formatting.Indented));
                File.WriteAllText(Path.Combine(root, "delivery.json"), JsonConvert.SerializeObject(new {
                    passed, completed, correlated, sourcePreserved, readSource, onlyCoordinatorEdited,
                    participants = chats.Length, replies = replies.Length
                }));
                return passed ? 0 : 1;
            }
        }
    }
}
