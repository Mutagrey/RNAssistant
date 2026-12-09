using System;
using System.Collections.Generic;
using System.Linq;
using RNAssistant.Office.Diagnostics;

namespace RNAssistant.Office.WebView
{
    // Owned by the WebView STA. Detaching releases native requests immediately.
    // The caller still counts background work until its result or stream is retired.
    internal sealed class WebResourceDeferrals
    {
        private readonly Dictionary<Action, Action> _pending = new Dictionary<Action, Action>();

        internal void Add(Action complete, Action reject)
        {
            _pending.Add(complete, reject);
        }

        internal void Complete(Action complete)
        {
            if (_pending.Remove(complete)) Invoke(complete);
        }

        internal void RejectAll()
        {
            foreach (var request in _pending.ToArray())
            {
                if (!_pending.Remove(request.Key)) continue;
                try { Invoke(request.Value); }
                finally { Invoke(request.Key); }
            }
        }

        private static void Invoke(Action action)
        {
            try { action(); }
            catch (Exception error) { RuntimeLog.Error("WebView2 resource completion failed.", error); }
        }
    }
}
