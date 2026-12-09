using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace RNAssistant.Office.WebView
{
    internal static class BrowserKeySequence
    {
        internal static async Task PressAsync(string chord, int count, Func<Task<bool>> focus,
            Func<string, string, int, Task> send, IList<string> held, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!await focus()) throw new InvalidOperationException("The prepared Browser element did not receive focus.");
            var keys = chord.Split('+');
            var modifiers = 0;
            for (var index = 0; index < keys.Length - 1; index++)
            {
                token.ThrowIfCancellationRequested();
                var modifier = keys[index];
                modifiers |= modifier == "Control" ? 2 : 8;
                held.Add(modifier);
                await send("keyDown", modifier, modifiers);
            }
            var key = keys[keys.Length - 1];
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                held.Add(key);
                await send("keyDown", key, modifiers);
                await send("keyUp", key, modifiers);
                held.RemoveAt(held.Count - 1);
            }
        }
    }
}
