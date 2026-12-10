namespace RNAssistant.MockDemo
{
    internal static class MockBridgeScript
    {
        public const string Script =
@"(function () {
  var listeners = [];
  var config = document.currentScript.dataset;
  var cursor = Number(config.cursor);
  var waiting = [];
  var events = new EventSource(""/events/"" + config.instance + ""?after="" + cursor);
  function resync() {
    events.close();
    location.reload();
  }
  events.addEventListener(""resync"", resync);
  events.onmessage = function (event) {
    var position = Number(event.lastEventId);
    if (position <= cursor) return;
    if (position !== cursor + 1) return resync();
    cursor = position;
    dispatch(parseJson(event.data));
    var ready = waiting.filter(function (packet) { return packet.cursor <= cursor; });
    waiting = waiting.filter(function (packet) { return packet.cursor > cursor; });
    ready.forEach(deliver);
  };
  window.addEventListener(""pagehide"", function () { events.close(); });
  window.addEventListener(""pageshow"", function (event) { if (event.persisted) resync(); });
  function deliver(packet) {
    if (!packet.response) return;
    var response = parseJson(packet.response);
    var chat = response.payload;
    if (config.plainChat && chat && chat.sessionId === config.plainChat && Array.isArray(chat.messages)) {
      // External text has no kernel outcome. Render it as a local message.
      chat.messages.forEach(function (message) {
        if (message.Role !== ""assistant"") return;
        message.Local = true;
        if (/^\s*<!doctype html>/i.test(message.Content))
          message.Content = ""```html\n"" + message.Content + ""\n```"";
      });
    }
    dispatch(response);
  }
  function dispatch(data) {
    listeners.slice().forEach(function (listener) {
      listener({ data: data });
    });
  }
  function parseJson(text) {
    return typeof text === ""string"" ? JSON.parse(text) : text;
  }
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener: function (type, listener) {
      if (type === ""message"" && typeof listener === ""function"") {
        listeners.push(listener);
      }
    },
    postMessage: function (message) {
      if (message && message.type === ""focusState"") {
        return;
      }
      fetch(""/bridge"", {
        method: ""POST"",
        headers: { ""Content-Type"": ""application/json"", ""X-Mock-Instance"": config.instance },
        body: JSON.stringify(message || {})
      }).then(function (response) {
        if (!response.ok) {
          throw new Error(""Mock bridge HTTP "" + response.status);
        }
        return response.json();
      }).then(function (packet) {
        if (packet.cursor > cursor) waiting.push(packet);
        else deliver(packet);
      }).catch(function (error) {
        dispatch({ id: message && message.id, ok: false, error: error.message || String(error) });
      });
    }
  };
}());";
    }
}
