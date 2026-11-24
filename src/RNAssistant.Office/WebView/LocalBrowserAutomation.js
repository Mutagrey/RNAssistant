(function () {
  "use strict";
  if (globalThis.__rnaLocalBrowser) return true;
  var observation, mediaObservation, preparation, search, epoch = 0, geometryEpoch = 0;
  function capture() {
  // Never deliver input values, link destinations, HTML or page script state.
  var nodes = [], elements = [], locations = [], destinations = [], visited = 0, characters = 0, truncated = false, deadline = performance.now() + 100;
  var privateSelector = 'script,style,template,noscript,iframe,object,embed,canvas,svg,[hidden],[aria-hidden="true"],[inert],[data-private],[data-sensitive],[contenteditable]:not([contenteditable="false"]),input[type="hidden"],input[type="password"]';
  var stop = {};
  function budget() { if (visited >= 3000 || performance.now() > deadline) { truncated = true; throw stop; } visited++; }
  function hidden(element) {
    if (element.matches(privateSelector)) return true;
    var style = getComputedStyle(element);
    return style.display === "none" || style.visibility === "hidden";
  }
  function smallText(element) {
    var value = "", walker = document.createTreeWalker(element, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
      acceptNode: function (node) {
        budget();
        return node.nodeType === 1 && (hidden(node) || /^(INPUT|TEXTAREA|SELECT)$/.test(node.tagName)) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT;
      }
    });
    while (value.length < 160 && walker.nextNode()) if (walker.currentNode.nodeType === 3) value += walker.currentNode.nodeValue.slice(0, 160 - value.length);
    return value.replace(/\s+/g, " ").trim();
  }
  function name(element, role) {
    var label = element.getAttribute("aria-label");
    if (label) return label.slice(0, 160);
    if (element.labels && element.labels.length) {
      var source = element.labels[0];
      if (!source.closest(privateSelector)) return smallText(source);
    }
    var hint = element.getAttribute("placeholder") || element.getAttribute("title");
    if (hint) return hint.slice(0, 160);
    return /^(textbox|checkbox|radio|combobox)$/.test(role) ? "" : smallText(element);
  }
  function add(role, value, element, location) {
    var maximum = role === 'text' ? 2000 : 160;
    if (value.length > maximum) truncated = true;
    value = value.slice(0, maximum).replace(/\s+/g, " ").trim();
    if (!value && role === "text") return;
    if (nodes.length >= 160 || characters + value.length > 16000) { truncated = true; throw stop; }
    var entry = { role: role, name: value, disabled: !!element && (element.matches(":disabled") || element.disabled === true || element.getAttribute("aria-disabled") === "true") };
    if (role === "checkbox" || role === "radio") {
      var checked = element.getAttribute("aria-checked");
      if (element.indeterminate || checked === "mixed") entry.checked = null;
      else if (checked === "true" || checked === "false") entry.checked = checked === "true";
      else if (typeof element.checked === "boolean") entry.checked = element.checked;
    }
    nodes.push(entry); elements.push(element); locations.push(location || element);
    var rawHref = role === 'link' && element.tagName === 'A' ? element.getAttribute('href') : null;
    var href = rawHref != null && rawHref.length <= 8192 ? element.href : null;
    destinations.push(href && href.length <= 8192 ? href : null);
    characters += value.length;
  }
  function role(element) {
    var explicit = element.getAttribute("role");
    if (/^(button|link|heading|textbox|checkbox|radio|combobox|region)$/.test(explicit)) return explicit;
    var tag = element.tagName;
    if (tag === "BUTTON" || tag === "INPUT" && /^(button|submit|reset)$/.test(element.type)) return "button";
    if (tag === "A" && element.hasAttribute("href")) return "link";
    if (/^H[1-6]$/.test(tag)) return "heading";
    if (tag === "SELECT") return "combobox";
    if (tag === "TEXTAREA") return "textbox";
    if (tag === "INPUT") return /^(checkbox|radio)$/.test(element.type) ? element.type : "textbox";
    return null;
  }
  try {
    var root = document.body;
    if (!root || hidden(root)) return { nodes: nodes, elements: elements, locations: locations, destinations: destinations, visited: visited, truncated: false };
    add('region', 'Viewport', document.scrollingElement);
    var represented = new WeakSet(), walker = document.createTreeWalker(root, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
      acceptNode: function (node) {
        budget();
        if (node.nodeType === 1 && hidden(node)) return NodeFilter.FILTER_REJECT;
        if (node.parentElement && represented.has(node.parentElement)) return NodeFilter.FILTER_REJECT;
        return NodeFilter.FILTER_ACCEPT;
      }
    });
    while (walker.nextNode()) {
      var node = walker.currentNode;
      if (node.nodeType === 3) add("text", node.nodeValue, null, node.parentElement);
      else {
        var kind = role(node);
        if (kind) { add(kind, name(node, kind), node); if (kind !== 'region') represented.add(node); }
      }
    }
  } catch (error) { if (error !== stop) throw error; }
  return { nodes: nodes, elements: elements, locations: locations, destinations: destinations, visited: visited, truncated: truncated };
  }

  class BrowserRefusal extends Error {
    constructor(code) { super(code); this.code = code; }
  }
  function fail(code) { throw new BrowserRefusal(code); }
  function fingerprint(view) { return JSON.stringify(view.nodes); }
  function point(element) {
    if (!element || !element.isConnected || element.disabled || element.closest('[data-private],[data-sensitive],iframe,[contenteditable]:not([contenteditable="false"])') || element.matches('input[type="password"],input[type="file"],input[type="hidden"]')) fail('browser_private_or_stale');
    var box = element.getBoundingClientRect(), x = box.x + box.width / 2, y = box.y + box.height / 2;
    if (!box.width || !box.height || x < 0 || y < 0 || x >= innerWidth || y >= innerHeight) fail('browser_target_outside_viewport');
    var top = document.elementFromPoint(x, y);
    if (top !== element && !element.contains(top)) fail('browser_target_occluded');
    return { x: x, y: y };
  }
  function find(view, name, roles) {
    var matches = view.nodes.map(function (node, i) { return { node: node, element: view.elements[i] }; })
      .filter(function (item) { return item.node.name === name && item.element && (!roles || roles.indexOf(item.node.role) >= 0); });
    if (matches.length === 0) fail('browser_target_not_observed');
    if (matches.length > 1) fail('browser_target_ambiguous');
    return matches[0].element;
  }
  function layout() {
    var nodes = document.querySelectorAll('*'); if (nodes.length > 3000) fail('browser_layout_bounds');
    return Array.from(nodes).filter(authored).map(function (node) {
      var box = node.getBoundingClientRect(); return [box.x, box.y, box.width, box.height, node.scrollLeft, node.scrollTop].join(',');
    }).join(';') + ':' + innerWidth + ':' + innerHeight + ':' + devicePixelRatio;
  }
  function hit(position) {
    if (!position || !Number.isFinite(position.x) || !Number.isFinite(position.y) || position.x < 0 || position.y < 0 || position.x >= innerWidth || position.y >= innerHeight) fail('browser_target_outside_viewport');
    var element = document.elementFromPoint(position.x, position.y);
    if (!element || !authored(element) || element.closest('[data-private],[data-sensitive],iframe,object,embed,canvas,svg,input,textarea,select,[contenteditable]:not([contenteditable="false"]),[inert],[aria-disabled="true"]') || element.matches(':disabled')) fail('browser_private_or_stale');
    return element;
  }
  function observe(id, view) {
    observation = { id: id, fingerprint: fingerprint(view), epoch: epoch };
    preparation = null;
    return { observationId: id, title: document.title.slice(0, 160), nodes: view.nodes, visited: view.visited, truncated: view.truncated };
  }
  var api = {
    invoke: function (method, args) {
      try { return { value: api[method](...args) }; }
      catch (error) {
        if (!(error instanceof BrowserRefusal)) throw error;
        return { refusal: error.code };
      }
    },
    find: function (request) {
      var query = String(request.query || '').trim().slice(0, 160), view = capture(), signature = fingerprint(view);
      var matches = query ? view.nodes.map(function (node, i) { return { node: node, element: view.locations[i] }; }).filter(function (item) {
        return item.element && item.node.role !== 'region' && item.node.name.toLowerCase().indexOf(query.toLowerCase()) >= 0;
      }) : [];
      var index = search && search.query === query && search.signature === signature ? search.index : -1;
      if (matches.length) index = request.direction === 0 || index < 0 ? (request.direction < 0 ? matches.length - 1 : 0) : (index + request.direction + matches.length) % matches.length;
      else index = -1;
      search = { query: query, signature: signature, index: index };
      if (globalThis.__rnaVisualHighlight) __rnaVisualHighlight(index < 0 ? null : matches[index].element);
      return { query: query, requestId: request.requestId, index: index + 1, count: matches.length, truncated: view.truncated };
    },
    invalidate: function () { epoch++; observation = mediaObservation = preparation = null; },
    captureMedia: function (id, geometry) {
      if (geometry !== geometryEpoch || !api.privacy().safe) return false;
      var view = capture(); mediaObservation = { id: id, geometry: geometry, layout: layout(), fingerprint: fingerprint(view), epoch: epoch }; return true;
    },
    prepareMedia: function (mediaId, id, request) {
      var media = mediaObservation;
      if (!media || media.id !== mediaId || media.geometry !== geometryEpoch || media.layout !== layout() || !api.privacy().safe) fail('browser_viewport_stale');
      if (!request.point || ['click', 'hover', 'drag', 'scroll'].indexOf(request.action) < 0) fail('browser_coordinate_action_invalid');
      observation = media; var result = api.prepare(mediaId, id, request); preparation.media = media; return result;
    },
    read: function (id) { return observe(id, capture()); },
    prepare: function (observationId, id, request) {
      if (!observation || observation.id !== observationId || observation.epoch !== epoch) fail('browser_observation_stale');
      var view = capture();
      if (view.truncated) fail('browser_observation_incomplete');
      if (fingerprint(view) !== observation.fingerprint) fail('browser_document_changed');
      var roles = request.action === 'fill' ? ['textbox'] : request.action === 'select' ? ['combobox'] : request.action === 'check' ? ['checkbox', 'radio'] : request.action === 'navigate' ? ['link'] : null;
      var viewport = request.action === 'scroll' && request.name === 'Viewport';
      var element = request.point ? hit(request.point) : find(view, request.name, roles), position = request.point || (viewport ? { x: innerWidth / 2, y: innerHeight / 2 } : point(element)),
        destination = request.toPoint ? (hit(request.toPoint), request.toPoint) : request.toName ? point(find(view, request.toName)) : null;
      if (request.action === 'fill' && element.readOnly) fail('browser_read_only');
      if (request.expectedText && view.nodes.some(function (node) { return node.name === request.expectedText; })) fail('browser_expected_text_present');
      var option = -1;
      if (request.action === 'select') {
        if (element.tagName !== 'SELECT' || element.multiple) fail('browser_select_unsupported');
        var choices = Array.from(element.options).map(function (value, index) { return { value: value, index: index }; }).filter(function (value) { return value.value.text.trim() === request.value && !value.value.disabled; });
        if (choices.length !== 1 || choices[0].index > 100) fail('browser_option_ambiguous'); option = choices[0].index;
      }
      preparation = { id: id, request: request, element: element, position: position, destination: destination, viewport: viewport, epoch: epoch,
        fingerprint: observation.fingerprint, beforeValue: element.value, checked: element.checked, scrollX: scrollX, scrollY: scrollY,
        elementScrollX: element.scrollLeft, elementScrollY: element.scrollTop, option: option };
      if (globalThis.__rnaActionView) __rnaActionView.show(id, element, request.action, true);
      return { x: position.x, y: position.y, toX: destination && destination.x, toY: destination && destination.y,
        option: option, href: request.action === 'navigate' ? element.href : null,
        satisfied: request.action === 'check' && element.checked === request.checked || request.action === 'hover' && element.matches(':hover') };
    },
    admit: function (id) {
      var value = preparation; if (!value || value.id !== id || value.epoch !== epoch) fail('browser_preparation_stale');
      if (value.media && (value.media.geometry !== geometryEpoch || value.media.layout !== layout() || hit(value.position) !== value.element)) fail('browser_viewport_stale');
      var position = value.media || value.viewport ? value.position : point(value.element);
      if (Math.abs(position.x - value.position.x) > 1 || Math.abs(position.y - value.position.y) > 1 || fingerprint(capture()) !== value.fingerprint) fail('browser_layout_changed');
      if (value.destination) { var next = value.request.toPoint ? (hit(value.request.toPoint), value.request.toPoint) : point(find(capture(), value.request.toName)); if (Math.abs(next.x - value.destination.x) > 1 || Math.abs(next.y - value.destination.y) > 1) fail('browser_layout_changed'); }
      observation = mediaObservation = null; return true;
    },
    dispatch: function (id) {
      api.admit(id); if (globalThis.__rnaActionView) __rnaActionView.dispatch(id, preparation.element, preparation.request.action); return true;
    },
    beforeKey: function (id) {
      var value = preparation; if (!value || value.id !== id || value.epoch !== epoch) fail('browser_preparation_stale');
      value.keyFocus = document.activeElement; value.beforeValue = value.element.value;
      value.selectionStart = value.element.selectionStart; value.selectionEnd = value.element.selectionEnd; return true;
    },
    verify: function (id, finalRead, observationId) {
      var value = preparation;
      if (!value || value.id !== id || value.epoch !== epoch) return { effect: 'Unknown', code: 'browser_readback_unavailable' };
      var request = value.request, element = value.element, view = capture(), verified = false;
      if (request.action === 'click') {
        const matched = request.expectedText && !view.truncated && view.nodes.some(node => node.name === request.expectedText);
        if (matched) { preparation = null; return { effect: 'VerifiedChange', code: 'browser_verified' }; }
        if (finalRead === false) return { effect: 'Unknown', code: 'browser_condition_pending' };
        preparation = null;
        if (view.truncated || !observationId) return { effect: 'Unknown', code: 'browser_readback_unavailable' };
        return { effect: 'ObservedAfterInput', code: request.expectedText ? 'postcondition_not_met' : 'browser_input_observed',
          observation: observe(observationId, view) };
      }
      if (!element.isConnected && !request.expectedText) { if (finalRead !== false) preparation = null; return { effect: 'Unknown', code: 'browser_readback_unavailable' }; }
      if (request.action === 'fill') verified = element.value === request.value;
      else if (request.action === 'check') verified = element.checked === request.checked;
      else if (request.action === 'select') verified = element.selectedIndex === value.option;
      else if (request.expectedText) verified = !view.truncated && view.nodes.some(function (node) { return node.name === request.expectedText; });
      else if (request.action === 'hover') verified = element.matches(':hover');
      else if (request.action === 'scroll') verified = scrollX !== value.scrollX || scrollY !== value.scrollY || element.scrollLeft !== value.elementScrollX || element.scrollTop !== value.elementScrollY;
      else if (request.action === 'press_key') verified = document.activeElement !== value.keyFocus || element.value !== value.beforeValue ||
        element.selectionStart !== value.selectionStart || element.selectionEnd !== value.selectionEnd || !view.truncated && fingerprint(view) !== value.fingerprint;
      else verified = !view.truncated && fingerprint(view) !== value.fingerprint || element.value !== value.beforeValue || element.checked !== value.checked;
      if (verified || finalRead !== false) preparation = null;
      return { effect: verified ? 'VerifiedChange' : 'Unknown', code: verified ? 'browser_verified' : 'browser_effect_unknown' };
    },
    privacy: function () {
      var nodes = document.querySelectorAll('*'); if (nodes.length > 3000 || Array.from(nodes).some(function (node) { return !!node.shadowRoot; })) return { safe: false };
      if (document.querySelector('iframe,object,embed,canvas,[data-private],[data-sensitive],input,textarea,select,[contenteditable]:not([contenteditable="false"])')) return { safe: false };
      return { safe: true, width: innerWidth, height: innerHeight, scale: devicePixelRatio, epoch: geometryEpoch };
    }
  };
  var queued = false;
  function changed() {
    geometryEpoch++;
    if (queued || typeof globalThis.__rnaViewportChanged !== 'function') return;
    queued = true; requestAnimationFrame(function () { queued = false; __rnaViewportChanged('viewport'); });
  }
  function authored(node) { return !(node.nodeType === 1 ? node : node.parentElement)?.closest('[data-rna-browser-action-view],[data-rna-visual-highlight],[data-rna-visual-tooltip]'); }
  new MutationObserver(function (changes) {
    if (changes.some(function (value) {
      return authored(value.target) && (value.type !== 'childList' || [...value.addedNodes, ...value.removedNodes].some(authored));
    })) changed();
  }).observe(document.documentElement, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'style', 'hidden', 'src', 'width', 'height'] });
  addEventListener('scroll', changed, true); addEventListener('resize', changed);
  Object.defineProperty(globalThis, '__rnaLocalBrowser', { value: api });
  return true;
}());
