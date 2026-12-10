(function () {
  'use strict';
  const startup = document.currentScript.dataset;
  const instance = document.querySelector('script[data-instance]').dataset.instance;
  const pages = new Map();

  // Mount inside the production Browser viewport. The generated document runs
  // only in the isolated worker, with no access to this origin or its bridge.
  function observe(state) {
    const key = state.browserTabId;
    const previous = pages.get(key);
    if (previous && previous.sessionId === state.sessionId && previous.revision > state.revision) return;
    if (previous && (previous.sessionId !== state.sessionId ||
        previous.documentGeneration !== state.documentGeneration || state.status !== 'Ready')) {
      previous.canvas.remove();
      previous.error.remove();
      previous.abort.abort();
      pages.delete(key);
    }
    if (state.status !== 'Ready') return;
    let page = pages.get(key);
    if (!page) {
      const canvas = document.createElement('canvas');
      canvas.setAttribute('aria-label', 'Страница Chromium');
      canvas.style.cssText = 'display:block;max-width:100%;max-height:100%;margin:auto;cursor:default;visibility:hidden';
      page = { browserTabId: key, sessionId: state.sessionId, documentGeneration: state.documentGeneration,
        canvas, error: document.createElement('div'), abort: new AbortController(), busy: false, input: [] };
      pages.set(key, page);
      function point(event) {
        const rect = canvas.getBoundingClientRect();
        return { x: Math.floor((event.clientX - rect.left) * canvas.width / rect.width),
          y: Math.floor((event.clientY - rect.top) * canvas.height / rect.height) };
      }
      canvas.addEventListener('click', event => { page.input.push(point(event)); refresh(page); });
      canvas.addEventListener('wheel', event => {
        event.preventDefault();
        page.input.push({ ...point(event), wheel: Math.round(event.deltaY) });
        refresh(page);
      }, { passive: false });
      refresh(page);
    }
    page.revision = state.revision;
  }

  async function refresh(page) {
    if (page.busy || page.abort.signal.aborted || document.hidden || page.retryAt > Date.now()) return;
    const selector = '[data-browser-tab-id="' + CSS.escape(page.browserTabId) + '"] .browser-native-viewport';
    const viewport = document.querySelector(selector);
    if (!viewport || !viewport.getClientRects().length) return;
    if (page.canvas.parentNode !== viewport) viewport.append(page.error, page.canvas);
    page.busy = true;
    try {
      const input = page.input.shift();
      const response = await fetch('/preview', {
        method: 'POST', signal: page.abort.signal,
        headers: { 'Content-Type': 'application/json', 'X-Mock-Instance': instance },
        body: JSON.stringify({ browserTabId: page.browserTabId, sessionId: page.sessionId,
          documentGeneration: page.documentGeneration, ...input })
      });
      if (!response.ok) throw new Error(await response.text() || 'Страница Chromium недоступна');
      const image = await createImageBitmap(await response.blob());
      if (page.canvas.width !== image.width) page.canvas.width = image.width;
      if (page.canvas.height !== image.height) page.canvas.height = image.height;
      page.canvas.getContext('2d').drawImage(image, 0, 0);
      image.close();
      page.error.textContent = '';
      page.canvas.style.visibility = '';
    } catch (error) {
      page.input.length = 0;
      page.retryAt = Date.now() + 2000;
      page.error.textContent = error.message;
      page.canvas.style.visibility = 'hidden';
    } finally {
      page.busy = false;
      if (page.input.length) refresh(page);
    }
  }

  chrome.webview.addEventListener('message', event => {
    if (event.data.type === 'browserPageState') observe(event.data.payload);
    if (event.data.type === 'plainComparisonChanged') {
      const target = { source: 'workspace', workspaceId: startup.workspace, sessionId: startup.chat };
      window.RNAssistantConversationPanel?.find(target)?.refresh({ latestMessages: true });
    }
  });
  setInterval(() => pages.forEach(refresh), 180);

  window.addEventListener('load', async () => {
    await initialize();
    if (!window.RNAssistantProjectChats.snapshot())
      await window.RNAssistantProjectChats.open(startup.workspace, startup.chat);
  });
}());
