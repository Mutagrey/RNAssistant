using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace RNAssistant.Office.WebView
{
    internal sealed partial class LocalBrowserPage
    {
        private readonly Func<string, string, Task<Action>> _pauseRun;
        internal sealed class ManualOwner { internal Action Resume; internal bool Pending; internal bool Failed; }
        internal ManualOwner Manual { get; set; } = new ManualOwner();
        internal bool AgentOwnsInput { get; private set; }
        internal bool NativeInputBlocked => _disabledWindow != IntPtr.Zero;
        internal Action FocusShell { get; set; }
        internal bool NativeFocused { get; private set; }
        private IntPtr _disabledWindow;
        private bool _yieldingInput;

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr window, bool enable);
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr window);

        private async Task AcquireAgentInputAsync()
        {
            var window = Control.Handle;
            if (_disabledWindow == IntPtr.Zero)
            {
                if (!IsWindowEnabled(window)) throw new InvalidOperationException("The Browser page window is already disabled.");
                if (NativeFocused) FocusShell?.Invoke();
                EnableWindow(window, false);
                if (IsWindowEnabled(window)) throw new InvalidOperationException("Win32 did not block manual input to the Browser page.");
                _disabledWindow = window;
                Publish();
            }
            else if (_disabledWindow != window || IsWindowEnabled(window))
                throw new InvalidOperationException("The Browser page input barrier changed.");

            Core.Settings.AreDefaultScriptDialogsEnabled = false;
            await SetFileChooserInterceptionAsync(true);
            if (!Control.IsHandleCreated || Control.Handle != window || IsWindowEnabled(window))
                throw new InvalidOperationException("The Browser page input barrier changed.");
            AgentOwnsInput = true;
        }

        private Task SetFileChooserInterceptionAsync(bool enabled) =>
            Core.CallDevToolsProtocolMethodAsync("Page.setInterceptFileChooserDialog", enabled ? "{\"enabled\":true}" : "{\"enabled\":false}");

        internal async Task TakeControlAsync(long? revision)
        {
            if (!Ready || _yieldingInput || !State.ChatBound || revision != State.ControlRevision)
                throw new InvalidOperationException("Страница Browser изменилась. Откройте меню заново.");
            if (State.ManualControl) return;
            if (_dialog != null) throw new InvalidOperationException("Answer the current Browser dialog before taking control.");
            var handle = Handle;
            _yieldingInput = true;
            try
            {
                InvalidateAutomation();
                var sequence = _actionSequence;
                if (sequence != null && await Task.WhenAny(sequence, Task.Delay(TimeSpan.FromSeconds(3))) != sequence)
                    throw new InvalidOperationException("Browser input cleanup timed out. Close the page if the action remains active.");
                if (!_nativeCleanupSucceeded)
                    throw new InvalidOperationException("Browser input cleanup could not be confirmed.");
                if (NativeInputBlocked && !_closed) await SetFileChooserInterceptionAsync(false);
                if (!Ready || !Handle.Matches(handle) || revision != State.ControlRevision)
                    throw new InvalidOperationException("The Browser page changed during takeover.");
                if (NativeInputBlocked)
                {
                    if (!Control.IsHandleCreated || Control.Handle != _disabledWindow)
                        throw new InvalidOperationException("The Browser page window changed during takeover.");
                    Core.Settings.AreDefaultScriptDialogsEnabled = true;
                    EnableWindow(_disabledWindow, true);
                    if (!IsWindowEnabled(_disabledWindow)) throw new InvalidOperationException("Win32 did not restore manual input to the Browser page.");
                    _disabledWindow = IntPtr.Zero;
                }
                AgentOwnsInput = false;
                State.ControlRevision++;
                State.ViewportRevision++;
                State.ManualControl = true;
                HideAction();
                _ = PauseBoundRunAsync();
                Publish();
            }
            finally { _yieldingInput = false; }
        }

        private async Task PauseBoundRunAsync()
        {
            var manual = Manual;
            if (manual.Pending || manual.Resume != null) return;
            manual.Pending = true;
            try { manual.Resume = await _pauseRun(State.OwnerScope.ChatId, Guid.NewGuid().ToString("N")); }
            catch
            {
                manual.Failed = true;
                if (!_closed) { State.Message = "Не удалось подтвердить паузу агента. Проверьте ход запуска в чате."; Publish(); }
            }
            finally { manual.Pending = false; }
        }
    }
}
