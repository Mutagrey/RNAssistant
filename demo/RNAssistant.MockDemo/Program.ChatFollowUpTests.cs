using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Harness;
using RNAssistant.Office;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;
using RNAssistant.Office.WebView;

namespace RNAssistant.MockDemo
{
    internal static partial class Program
    {
        private static async Task<int> RunChatFollowUpTestAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "rna-chat-follow-up-" + Guid.NewGuid().ToString("N"));
            try
            {
                const string followUp = "Покажи, как проверить результат.";
                const string result = "Контрольный результат выполненного запроса.";
                const string completedInput = "Заверши первый запрос.";
                const string failingInput = "Запусти пример с ошибкой.";
                const string cancelledInput = "Дождись ручной отмены.";
                var paths = AppDataPaths.CreateForRoot(root);
                var settings = new SettingsService(paths);
                var defaults = new AppSettings { BaseUrl = "http://127.0.0.1:1", Model = "test-model", AutoCompressContext = false,
                    SmartChatTitles = false, StreamResponses = false, ContextWindowOverrideTokens = 65536 };
                settings.Save(defaults);
                var prompts = new ConcurrentQueue<string>();
                var modelEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var followUpEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var releaseFollowUp = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var workbookCalls = new Queue<ConversationToolCall>(new[] {
                    new ConversationToolCall { Name = "core.tools.read", Arguments = new JObject { ["id"] = ExcelReadToolIds.Inspect } },
                    new ConversationToolCall { Name = ExcelReadToolIds.Inspect, Arguments = new JObject { ["kind"] = "workbook" } }
                });
                using (var controller = new AssistantController(FakeOfficeAdapter.ForHost("Excel"), paths,
                    async (profile, messages, token) => {
                        var prompt = messages.Last().Content;
                        if (profile.MaxTokens == 96)
                        {
                            prompts.Enqueue(prompt);
                            if (prompt.Contains(completedInput))
                            {
                                followUpEntered.TrySetResult(true);
                                await releaseFollowUp.Task.WaitAsync(token).ConfigureAwait(false);
                            }
                            return new LlmCompletionResult { Content = profile.Model == defaults.Model && !profile.StreamResponses ? followUp : "NONE" };
                        }
                        if (prompt.Contains(failingInput)) throw new InvalidOperationException("Scripted provider error");
                        if (prompt.Contains(cancelledInput))
                        {
                            modelEntered.TrySetResult(true);
                            await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
                        }
                        if (workbookCalls.Count > 0)
                            return new LlmCompletionResult { Content = ModelProtocolWire.WriteAcceptedCall("Inspect the workbook.", null, workbookCalls.Dequeue()) };
                        var evidence = ModelReferenceProjection.Delivered(messages.ToArray());
                        var claims = evidence.Count == 0 ? new ConversationResultClaim[0] : new[] {
                            new ConversationResultClaim("Workbook inspected.", evidence, ConversationAssessment.Satisfied) };
                        return new LlmCompletionResult { Content = ModelProtocolWire.WriteAcceptedDecision("finish", "Report the result.", result,
                            outcome: ConversationOutcome.Completed, results: claims) };
                    }))
                using (var bridge = new AssistantWebBridge(controller, ignored => { }))
                {
                    var initialized = JObject.Parse(await bridge.HandleMessageAsync(new BridgeRequest {
                        ContractVersion = BridgeOperationCatalog.Version, Id = "init", Type = "init", Payload = new JObject()
                    }).ConfigureAwait(false));
                    var token = (string)initialized["payload"]?["bridgeToken"];
                    var chatId = controller.Initialize().ActiveChatId;
                    async Task<JObject> RequestFollowUp(ChatStateResponse state, string requestId)
                    {
                        return JObject.Parse(await bridge.HandleMessageAsync(new BridgeRequest {
                            ContractVersion = BridgeOperationCatalog.Version, Id = requestId,
                            Type = "getChatFollowUp", BridgeToken = token,
                            Payload = JObject.FromObject(new ChatFollowUpRequest { ChatId = chatId, RunId = state.RunViewState.RunId,
                                TurnId = state.RunViewState.TurnId, SessionRevision = state.SessionRevision })
                        }).ConfigureAwait(false));
                    }
                    async Task<string> Read(ChatStateResponse state)
                    {
                        var response = await RequestFollowUp(state, Guid.NewGuid().ToString("N")).ConfigureAwait(false);
                        if ((bool?)response["ok"] != true) throw new InvalidOperationException(response.ToString());
                        return (string)response["payload"]?["text"];
                    }

                    var completed = await SubmitAndWaitAsync(controller, completedInput, chatId).ConfigureAwait(false);
                    const string firstRequestId = "first-follow-up";
                    var first = RequestFollowUp(completed, firstRequestId);
                    Task<string> concurrent;
                    try
                    {
                        if (await Task.WhenAny(followUpEntered.Task, Task.Delay(5000)).ConfigureAwait(false) != followUpEntered.Task)
                            throw new InvalidOperationException("The first request did not reach the suggestion model.");
                        concurrent = Read(completed);
                        var cancellation = JObject.Parse(await bridge.HandleMessageAsync(new BridgeRequest {
                            ContractVersion = BridgeOperationCatalog.Version, Id = "cancel-first-follow-up", Type = "cancelRequest",
                            BridgeToken = token, Payload = JObject.FromObject(new CancelRequestPayload { RequestId = firstRequestId })
                        }).ConfigureAwait(false));
                        if ((bool?)cancellation["payload"]?["cancelled"] != true ||
                            await Task.WhenAny(first, Task.Delay(5000)).ConfigureAwait(false) != first ||
                            (string)(await first.ConfigureAwait(false))["errorCode"] != "bridge_request_cancelled")
                            throw new InvalidOperationException("Cancelling the first request must release its wait independently of the model.");
                    }
                    finally { releaseFollowUp.TrySetResult(true); }
                    var replies = await Task.WhenAll(concurrent, Read(completed)).ConfigureAwait(false);
                    if (completed.RunViewState?.Lifecycle != RunViewLifecycles.Completed || replies.Any(reply => reply != followUp) ||
                        prompts.Count != 1 || !prompts.Last().Contains(completedInput) || !prompts.Last().Contains(result))
                        throw new InvalidOperationException("The completed checkpoint requires one addressed suggestion using the saved result.");
                    if (!completed.Messages.Any(message => message.Activity?.ToolCallId != null && !string.IsNullOrEmpty(message.Activity.ResultMessage)) ||
                        prompts.Last().Contains("\ntool: "))
                        throw new InvalidOperationException("The suggestion prompt must exclude the saved tool activity cards.");
                    await CheckFollowUpCacheAsync(paths, settings.Load(), chatId, completed).ConfigureAwait(false);

                    var failed = await SubmitAndWaitAsync(controller, failingInput, chatId).ConfigureAwait(false);
                    if (failed.RunViewState?.Lifecycle != RunViewLifecycles.Failed || await Read(failed).ConfigureAwait(false) != followUp ||
                        await Read(completed).ConfigureAwait(false) != null || prompts.Count != 2 || !prompts.Last().Contains(failingInput) ||
                        !prompts.Last().Contains("Run status: failed"))
                        throw new InvalidOperationException("The failed run requires its own suggestion and invalidates the previous run.");

                    controller.SubmitChatInput(new SubmitChatInputPayload { ChatId = chatId, OperationId = "cancel-follow-up",
                        Text = cancelledInput, Delivery = InputDelivery.Queue }, null, null);
                    if (await Task.WhenAny(modelEntered.Task, Task.Delay(5000)).ConfigureAwait(false) != modelEntered.Task)
                        throw new InvalidOperationException("The scripted run did not reach the model.");
                    var running = controller.GetChatState(chatId);
                    if (await Read(running).ConfigureAwait(false) != null || !controller.CancelChatRun(chatId, running.RunViewState.RunId))
                        throw new InvalidOperationException("A running checkpoint must be ineligible before cancellation.");
                    await controller.InboxWorkersDrained.ConfigureAwait(false);
                    var cancelled = controller.GetChatState(chatId);
                    if (cancelled.RunViewState?.Lifecycle != RunViewLifecycles.Cancelled || await Read(cancelled).ConfigureAwait(false) != followUp ||
                        prompts.Count != 3 || !prompts.Last().Contains(cancelledInput) || !prompts.Last().Contains("Run status: cancelled"))
                        throw new InvalidOperationException("Cancellation with no final answer must use the accepted user input.");

                    defaults.ChatFollowUpSuggestions = false;
                    settings.Save(defaults);
                    if (await Read(cancelled).ConfigureAwait(false) != null || prompts.Count != 3)
                        throw new InvalidOperationException("The saved setting must suppress even a previously cached suggestion.");
                }
                Console.WriteLine("PASS chat follow-up outcomes, tool activity exclusion and independent request cancellation");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static ConversationJournalRouter AddressedChats(AppDataPaths paths)
        {
            return new ConversationJournalRouter(paths, (host, key) =>
                throw new InvalidOperationException("Expected the exact chat address."));
        }

        private static async Task CheckFollowUpCacheAsync(AppDataPaths paths, AppSettings settings, string chatId, ChatStateResponse state)
        {
            var router = AddressedChats(paths);
            var address = router.ReadMetadata(chatId);
            var journal = router.ForAddress(address);
            var calls = 0;
            var service = new ChatFollowUpService(router, (profile, messages, options, progress, token) => {
                calls++;
                return Task.FromResult(new LlmCompletionResult { Content = "Incomplete provider narration", NativeToolCallsObserved = true });
            }, CancellationToken.None);
            var request = new ChatFollowUpRequest { ChatId = chatId, RunId = state.RunViewState.RunId,
                TurnId = state.RunViewState.TurnId, SessionRevision = state.SessionRevision };
            var changedEndpoint = settings.Clone();
            changedEndpoint.BaseUrl += "/different";
            var initialReads = journal.ChatBodyReads;
            if ((await service.GetAsync(address, request, changedEndpoint, CancellationToken.None).ConfigureAwait(false)).Text != null ||
                journal.ChatBodyReads != initialReads || calls != 0)
                throw new InvalidOperationException("A changed endpoint must be rejected before loading chat bodies.");
            var first = await service.GetAsync(address, request, settings, CancellationToken.None).ConfigureAwait(false);
            var reads = journal.ChatBodyReads;
            var second = await service.GetAsync(address, request, settings, CancellationToken.None).ConfigureAwait(false);
            if (reads <= initialReads || journal.ChatBodyReads != reads)
                throw new InvalidOperationException("Repeated follow-up request reread " + (journal.ChatBodyReads - reads) + " chat bodies.");
            if (calls != 1 || first.Text != null || second.Text != null)
                throw new InvalidOperationException("A provider tool call must never become a suggested user message.");
        }
    }
}
