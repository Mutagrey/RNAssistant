using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using RNAssistant.Application.Contracts;
using RNAssistant.Core.Models;
using RNAssistant.Office.Services;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        private sealed class PendingDialog
        {
            internal CoreWebView2ScriptDialogOpeningEventArgs Event;
            internal CoreWebView2Deferral Deferral;
            internal BrowserDialogInfo Info;
        }

        private PendingDialog _dialog;
        private ToolOperationReference _dialogOperation;
        private TaskCompletionSource<PendingDialog> _dialogOpened;
        private Task<BrowserActionResult> _actionSequence;
        private bool _nativeCleanupSucceeded = true;

        internal ToolOperationReference CurrentDialog => _dialog == null ? null : _dialogOperation;

        internal async Task<BrowserActionResult> ActAsync(string id, Action dispatch, CancellationToken token)
        {
            if (_actionSequence != null)
                throw new InvalidOperationException("Browser input or its dialog is still active.");
            var operation = _dialogOperation = _request?.Operation;
            var opened = _dialogOpened = operation == null ? null :
                new TaskCompletionSource<PendingDialog>(TaskCreationOptions.RunContinuationsAsynchronously);
            var sequence = _actionSequence = ActCoreAsync(id, dispatch, token);
            if (opened != null && await Task.WhenAny(sequence, opened.Task) == opened.Task && !sequence.IsCompleted)
                return new BrowserActionResult { Effect = BrowserActionEffect.Unknown, Code = "waiting_for_dialog",
                    Dialog = (await opened.Task).Info, Operation = new ToolOperationObservation(operation, ToolOperationState.Running,
                        DateTime.UtcNow, executionStopped: false, safeToInvokeAgain: false) };
            try { return await sequence; }
            finally { ClearDialogOperation(); }
        }

        private void OnScriptDialog(object sender, CoreWebView2ScriptDialogOpeningEventArgs args)
        {
            if (!AgentOwnsInput || _dialogOperation == null || _dialogOpened == null || _dialogOpened.Task.IsCompleted ||
                !Content.TryMember(args.Uri, out _)) return;
            var pending = new PendingDialog { Event = args, Deferral = args.GetDeferral(), Info = new BrowserDialogInfo {
                Kind = args.Kind.ToString().ToLowerInvariant(), Message = BoundDialogText(args.Message, 512),
                DefaultText = args.Kind == CoreWebView2ScriptDialogKind.Prompt ? BoundDialogText(args.DefaultText, 256) : null } };
            _dialog = pending;
            _dialogOpened.TrySetResult(pending);
            _ = ExpireDialogAsync(pending);
        }

        private async Task ExpireDialogAsync(PendingDialog pending)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(30), _cancel.Token); }
            catch (OperationCanceledException) { return; }
            if (_dialog != pending) return;
            ReleaseDialog(false, null);
            var sequence = _actionSequence;
            try { if (sequence != null) await sequence; }
            catch { }
            finally { ClearDialogOperation(); BlockActions(); }
        }

        private void ReleaseDialog(bool accept, string text)
        {
            var dialog = _dialog;
            if (dialog == null) return;
            _dialog = null;
            try
            {
                if (accept)
                {
                    if (dialog.Event.Kind == CoreWebView2ScriptDialogKind.Prompt && text != null) dialog.Event.ResultText = text;
                    dialog.Event.Accept();
                }
            }
            finally { dialog.Deferral.Complete(); }
        }

        private void ClearDialogOperation()
        { _dialogOperation = null; _dialogOpened = null; _actionSequence = null; }

        internal async Task<BrowserActionResult> ReplyDialogAsync(BrowserDialogResponse reply, Action dispatch, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var operation = CurrentDialog;
            var sequence = _actionSequence;
            if (operation?.Matches(reply.Operation) != true || sequence == null || State.ManualControl ||
                operation.Generation != State.DocumentGeneration.ToString(CultureInfo.InvariantCulture))
                throw new InvalidOperationException("The original Browser dialog is no longer pending.");
            if (reply.Text != null && (!reply.Accept || _dialog.Event.Kind != CoreWebView2ScriptDialogKind.Prompt))
                throw new InvalidOperationException("Text is supported only when accepting a prompt.");
            dispatch();
            ReleaseDialog(reply.Accept, reply.Text);
            BrowserActionResult original = null;
            try
            {
                if (await Task.WhenAny(sequence, Task.Delay(TimeSpan.FromSeconds(3), token)) != sequence)
                {
                    BlockActions();
                    _ = DrainDialogSequenceAsync(sequence);
                    return new BrowserActionResult { Effect = BrowserActionEffect.Unknown, Code = "browser_effect_unknown" };
                }
                original = await sequence;
            }
            catch (Exception error) when (error is OperationCanceledException || error is InvalidOperationException ||
                error is System.Runtime.InteropServices.COMException) { }
            if (!_nativeCleanupSucceeded)
            {
                ClearDialogOperation();
                BlockActions();
                return new BrowserActionResult { Effect = BrowserActionEffect.Unknown, Code = "browser_effect_unknown" };
            }
            ClearDialogOperation();
            return new BrowserActionResult { Effect = BrowserActionEffect.VerifiedChange, Code = "browser_dialog_answered",
                Operation = new ToolOperationObservation(operation, ToolOperationState.StoppedUnverified, DateTime.UtcNow,
                    executionStopped: true, safeToInvokeAgain: false, browserInspectionComplete: true),
                Inspection = original?.Inspection };
        }

        private async Task DrainDialogSequenceAsync(Task<BrowserActionResult> sequence)
        {
            try { await sequence; }
            catch { }
            finally { if (_actionSequence == sequence) ClearDialogOperation(); }
        }

        private BrowserInspection ObserveDialog()
        {
            var info = _dialog.Info;
            var observation = new BrowserObservation { ObservationId = Guid.NewGuid().ToString("N"), Title = State.Title,
                SourceUrl = ExternalBrowserResourceProvider.SourceAddress(State.Url), CapturedUtc = DateTime.UtcNow,
                Nodes = new[] { new BrowserSemanticNode { Role = "text", Name = info.Message } }, Visited = 1 };
            return new BrowserInspection { Info = new BrowserReadInfo { Region = "Viewport", PageState = "dialog",
                Dialog = info, ImageUnavailable = "The Browser dialog is awaiting a response." }, Observation = observation };
        }

        private static string BoundDialogText(string text, int maximum) =>
            string.IsNullOrEmpty(text) || text.Length <= maximum ? text ?? string.Empty : text.Substring(0, maximum);
    }
}
