(function () {
  "use strict";
  if (globalThis.__rnaLocalBrowser) return true;
  var observation, mediaObservation, preparation, search, epoch = 0, geometryEpoch = 0;
  const privateSelector = 'script,style,template,noscript,iframe,object,embed,[hidden],[aria-hidden="true"],[inert],[data-private],[data-sensitive],input[type="hidden"],input[type="password"]';
  const regionRoles = ['region', 'canvas', 'svg', 'textbox'];
  function capture(scope, regionsOnly) {
  // Field values, link destinations, HTML and page script state stay in the renderer.
  var nodes = [], elements = [], locations = [], visited = 0, characters = 0, truncated = false, deadline = performance.now() + 100;
  const options = new Map();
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
    return role === 'canvas' ? 'Canvas' : role === 'svg' ? 'SVG' :
      /^(textbox|checkbox|radio|combobox|file)$/.test(role) ? "" : smallText(element);
  }
  function add(role, value, element, location) {
    var maximum = role === 'text' ? 2000 : 160;
    if (value.length > maximum) truncated = true;
    value = value.slice(0, maximum).replace(/\s+/g, " ").trim();
    if (!value && role === "text") return;
    if (nodes.length >= 160 || characters + value.length > 16000) { truncated = true; throw stop; }
    var entry = { role: role, name: value, disabled: !!element && (element.matches(":disabled") || element.disabled === true || element.getAttribute("aria-disabled") === "true"),
      focused: focusedElement() === element };
    if (role === 'textbox' && element) {
      entry.editable = !entry.disabled && !element.readOnly && (element.isContentEditable || typeof element.value === 'string');
      if (entry.focused) {
        const range = editorSelection(element);
        if (range) { entry.selectionStart = range.start; entry.selectionEnd = range.end; }
      }
    }
    if (role === 'combobox' && element?.tagName === 'SELECT') {
      entry.options = [];
      const exact = [];
      for (let index = 0; index < Math.min(101, element.options.length); index++) {
        const option = element.options[index];
        budget();
        if (optionPrivate(option) || optionHidden(option)) continue;
        const label = optionLabel(option);
        if (characters + label.length + 24 > 16000) break;
        entry.options.push({ label: label, selected: option.selected, disabled: option.matches(':disabled') });
        exact.push(option);
        characters += label.length + 24;
      }
      options.set(element, exact);
    }
    if (role === "checkbox" || role === "radio") {
      var checked = element.getAttribute("aria-checked");
      if (element.indeterminate || checked === "mixed") entry.checked = null;
      else if (checked === "true" || checked === "false") entry.checked = checked === "true";
      else if (typeof element.checked === "boolean") entry.checked = element.checked;
    }
    nodes.push(entry); elements.push(element); locations.push(location || element);
    characters += value.length;
  }
  function role(element) {
    if (element.tagName === 'CANVAS') return 'canvas';
    if (element.tagName.toLowerCase() === 'svg' && !element.ownerSVGElement) return 'svg';
    if (element.matches('[contenteditable]:not([contenteditable="false"])')) return 'textbox';
    if (element.hasAttribute('aria-label') && (element.scrollHeight > element.clientHeight + 1 || element.scrollWidth > element.clientWidth + 1) &&
        /auto|scroll/.test(getComputedStyle(element).overflow)) return 'region';
    var explicit = element.getAttribute("role");
    if (/^(button|link|heading|textbox|checkbox|radio|combobox|region)$/.test(explicit)) return explicit;
    var tag = element.tagName;
    if (tag === 'SECTION' && element.getAttribute('aria-label')?.trim()) return 'region';
    if (tag === "BUTTON" || tag === "INPUT" && /^(button|submit|reset)$/.test(element.type)) return "button";
    if (tag === "A" && element.hasAttribute("href")) return "link";
    if (/^H[1-6]$/.test(tag)) return "heading";
    if (tag === "SELECT") return "combobox";
    if (tag === "TEXTAREA") return "textbox";
    if (tag === "INPUT" && element.type === 'file') return 'file';
    if (tag === "INPUT") return /^(checkbox|radio)$/.test(element.type) ? element.type : "textbox";
    return null;
  }
  try {
    var root = scope || document.body;
    if (!root || !root.isConnected || hidden(root) || privateAncestor(root, privateSelector)) return { nodes, elements, locations, options, visited, truncated: false };
    if (!scope) add('region', 'Viewport', document.scrollingElement);
    var represented = new WeakSet();
    const filter = {
      acceptNode: function (node) {
        budget();
        if (node.nodeType === 1 && hidden(node)) return NodeFilter.FILTER_REJECT;
        if (node.parentElement && represented.has(node.parentElement)) return NodeFilter.FILTER_REJECT;
        return NodeFilter.FILTER_ACCEPT;
      }
    };
    const scopeRole = scope && role(scope);
    if (scopeRole) { add(scopeRole, name(scope, scopeRole), scope); if (scopeRole !== 'region') represented.add(scope); }
    function walk(tree, depth) {
      const walker = document.createTreeWalker(tree, NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, filter);
      while (walker.nextNode()) {
        const node = walker.currentNode;
        if (node.nodeType === 3) { if (!regionsOnly) add("text", node.nodeValue, null, node.parentElement); continue; }
        const kind = role(node);
        if (kind) {
          if (!regionsOnly || regionRoles.includes(kind)) add(kind, name(node, kind), node);
          if (kind !== 'region') represented.add(node);
        }
        if (!represented.has(node) && node.shadowRoot && depth < 4) walk(node.shadowRoot, depth + 1);
      }
    }
    walk(root, 0);
    if (scope?.shadowRoot && !represented.has(scope)) walk(scope.shadowRoot, 1);
  } catch (error) { if (error !== stop) throw error; }
  return { nodes, elements, locations, options, visited, truncated };
  }

  class BrowserRefusal extends Error {
    constructor(code) { super(code); this.code = code; }
  }
  function fail(code) { throw new BrowserRefusal(code); }
  function focusedElement() {
    let element = document.activeElement;
    while (element?.shadowRoot?.activeElement) element = element.shadowRoot.activeElement;
    return element;
  }
  function hitElement(x, y) {
    let element = document.elementFromPoint(x, y);
    while (element?.shadowRoot?.elementFromPoint) {
      const inner = element.shadowRoot.elementFromPoint(x, y);
      if (!inner || inner === element || inner.getRootNode() !== element.shadowRoot) break;
      element = inner;
    }
    return element;
  }
  function inside(root, element) {
    for (let node = element; node; node = node.getRootNode().host) if (root.contains(node)) return true;
    return false;
  }
  function privateAncestor(element, selector) {
    for (let node = element; node; node = node.getRootNode().host) if (node.closest(selector)) return true;
    return false;
  }
  function optionLabel(option) { return option.label.replace(/\s+/g, ' ').trim().slice(0, 160); }
  function optionPrivate(option) { return privateAncestor(option, privateSelector) || !!option.querySelector(privateSelector); }
  function optionHidden(option) {
    for (let element = option; element && /^(OPTION|OPTGROUP)$/.test(element.tagName); element = element.parentElement) {
      const style = getComputedStyle(element);
      if (element.hidden || style.display === 'none' || style.visibility === 'hidden' || style.visibility === 'collapse') return true;
    }
    return false;
  }
  function selectOption(element, options, label) {
    if (element.tagName !== 'SELECT' || element.multiple) fail('browser_select_unsupported');
    if (element.options.length > 3000) fail('browser_observation_incomplete');
    const matches = (options.get(element) || []).filter(option => optionLabel(option) === label);
    if (matches.length !== 1 || matches[0].matches(':disabled')) fail('browser_option_ambiguous');
    const option = matches[0];
    if (Array.from(element.options).some(other => other !== option && optionLabel(other) === label && !optionPrivate(other) && !optionHidden(other)))
      fail('browser_option_ambiguous');
    let steps = 0;
    for (let index = 0; index < option.index; index++) {
      const prior = element.options[index];
      if (prior.matches(':disabled') || optionHidden(prior)) continue;
      if (optionPrivate(prior)) fail('browser_select_unsupported');
      steps++;
    }
    return { option, steps };
  }
  function fingerprint(view) { return JSON.stringify(view.nodes); }
  function editorText(element) { return element.isContentEditable ? element.textContent : element.value; }
  function editorSelection(element) {
    if (!element.isContentEditable) return typeof element.selectionStart === 'number' ? { start: element.selectionStart, end: element.selectionEnd } : null;
    const selection = document.getSelection();
    if (!selection?.rangeCount) return null;
    const range = selection.getRangeAt(0);
    if (!element.contains(range.startContainer) || !element.contains(range.endContainer)) return null;
    const prefix = document.createRange();
    prefix.selectNodeContents(element);
    prefix.setEnd(range.startContainer, range.startOffset);
    const start = prefix.toString().length;
    return { start, end: start + range.toString().length };
  }
  function selectEditor(element, start, end) {
    if (!element.isContentEditable) {
      if (typeof element.selectionStart !== 'number') return false;
      element.setSelectionRange(start, end);
      return true;
    }
    const range = document.createRange(), walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
    range.selectNodeContents(element);
    if (start || end !== element.textContent.length) {
      let consumed = 0, startSet = false, endSet = false;
      while (walker.nextNode()) {
        const node = walker.currentNode, length = node.length;
        if (!startSet && start <= consumed + length) { range.setStart(node, start - consumed); startSet = true; }
        if (end <= consumed + length) { range.setEnd(node, end - consumed); endSet = true; break; }
        consumed += length;
      }
      if (!startSet || !endSet) return false;
    }
    const selection = document.getSelection();
    selection.removeAllRanges(); selection.addRange(range);
    return true;
  }
  function point(element, fileInput) {
    if (!element || !element.isConnected || element.matches(':disabled') || privateAncestor(element, privateSelector + ',[aria-disabled="true"]') ||
        !fileInput && element.matches('input[type="file"]')) fail('browser_private_or_stale');
    var box = element.getBoundingClientRect(), x = box.x + box.width / 2, y = box.y + box.height / 2;
    if (!box.width || !box.height || x < 0 || y < 0 || x >= innerWidth || y >= innerHeight) fail('browser_target_outside_viewport');
    var top = hitElement(x, y);
    if (top !== element && !inside(element, top)) fail('browser_target_occluded');
    return { x: x, y: y };
  }
  function findIndex(view, name, roles, missing) {
    let match = -1;
    for (let i = 0; i < view.nodes.length; i++) {
      const node = view.nodes[i];
      if (node.name !== name || !view.elements[i] || roles && !roles.includes(node.role)) continue;
      if (match >= 0) fail('browser_target_ambiguous');
      match = i;
    }
    if (match < 0) fail(missing || 'browser_target_not_observed');
    return match;
  }
  function find(view, name, roles) {
    return view.elements[findIndex(view, name, roles)];
  }
  function regionRoot(region) {
    if (!region || region === 'Viewport') return null;
    const regions = capture(null, true);
    if (regions.truncated) fail('browser_observation_incomplete');
    return find(regions, region, regionRoles);
  }
  // Keep native activation semantics in the isolated world. An identical label
  // can submit another form, follow a different link or toggle a different state.
  function clickMeaning(element, node) {
    const link = element.closest('a[href]');
    if (link && link.getAttribute('href').length > 8192) return null;
    const submits = element.type === 'submit' || element.type === 'image';
    const form = submits || element.type === 'reset' ? element.form : null;
    const fields = [node.role, node.disabled, node.checked, node.editable, element.type, privateAncestor(element, '[aria-disabled="true"]'),
      element.getAttribute('aria-pressed'), element.getAttribute('aria-expanded'), element.getAttribute('aria-controls'),
      link, link?.href, link?.target, link?.getAttribute('download'), element.closest('label')?.control,
      form, submits && element.name, submits && element.value,
      submits && (element.hasAttribute('formaction') ? element.formAction : form?.action),
      submits && (element.hasAttribute('formmethod') ? element.formMethod : form?.method),
      submits && (element.hasAttribute('formtarget') ? element.formTarget : form?.target),
      element.popoverTargetElement, element.popoverTargetAction];
    if (fields.some(field => typeof field === 'string' && field.length > 8192)) return null;
    if (node.options) fields.push(JSON.stringify(node.options));
    return fields;
  }
  function checkClick(view, binding) {
    if (view.truncated || !binding.meaning) fail('browser_observation_incomplete');
    if (binding.root && regionRoot(binding.region) !== binding.root) fail('browser_region_stale');
    const index = findIndex(view, binding.name, null, 'browser_element_stale'), element = view.elements[index];
    if (element !== binding.element) fail('browser_element_stale');
    const meaning = clickMeaning(element, view.nodes[index]);
    if (!meaning || meaning.some((field, i) => field !== binding.meaning[i])) fail('browser_element_stale');
  }
  function boxOf(element) {
    const box = element.getBoundingClientRect();
    const left = Math.max(0, box.left), top = Math.max(0, box.top);
    return { x: left, y: top, width: Math.min(innerWidth, box.right) - left, height: Math.min(innerHeight, box.bottom) - top };
  }
  function clipPoint(element, position) {
    if (!element.isConnected || element.closest('[data-private],[data-sensitive],iframe,[inert]')) fail('browser_surface_stale');
    const box = boxOf(element);
    if (position.x < box.x || position.y < box.y || position.x >= box.x + box.width || position.y >= box.y + box.height ||
        document.elementFromPoint(position.x, position.y) !== element) fail('browser_point_outside_surface');
    return box;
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
    if (!element || !authored(element) || element.closest('[data-private],[data-sensitive],iframe,object,embed,input,textarea,select,[contenteditable]:not([contenteditable="false"]),[inert],[aria-disabled="true"]') || element.matches(':disabled')) fail('browser_private_or_stale');
    return element;
  }
  function conditionMatches(view, condition, target) {
    if (!condition) return false;
    const kind = condition.kind.toLowerCase();
    if (kind === 'text' && !condition.name) return view.nodes.some(node => node.name === condition.value);
    const matches = view.nodes.map((node, index) => ({ node, element: view.elements[index] }))
      .filter(item => condition.name ? item.node.name === condition.name : item.element && item.element === target);
    if (kind === 'hidden') return !view.truncated && matches.length === 0;
    if (matches.length !== 1) return false;
    const { node, element } = matches[0];
    switch (kind) {
      case 'visible': return true;
      case 'text': return node.name === condition.value || !!element && (element.textContent || '').trim() === condition.value;
      case 'focus': return node.focused;
      case 'checked': return node.checked === condition.state;
      case 'selected': return node.options?.some(option => option.selected && option.label === condition.value) === true;
      case 'value': return node.role === 'textbox' && !!element && editorText(element) === condition.value;
      case 'pressed': case 'expanded': return element?.getAttribute('aria-' + kind) === String(condition.state);
      default: return false;
    }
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
    captureMedia: function (id, geometry, region) {
      if (geometry !== geometryEpoch || !api.privacy(region).safe) return false;
      const root = regionRoot(region), view = capture(root);
      mediaObservation = { id: id, geometry: geometry, layout: layout(), fingerprint: fingerprint(view), elements: view.elements, root: root, epoch: epoch };
      return true;
    },
    prepareMedia: function (mediaId, id, request) {
      var media = mediaObservation;
      if (!media || media.id !== mediaId || media.geometry !== geometryEpoch || media.layout !== layout()) fail('browser_viewport_stale');
      if ((!request.point && !request.strokes) || ['click', 'hover', 'drag', 'scroll'].indexOf(request.action) < 0) fail('browser_coordinate_action_invalid');
      observation = media; var result = api.prepare(mediaId, id, request); preparation.media = media; return result;
    },
    read: function (id, region) {
      var root = regionRoot(region);
      var view = capture(root);
      observation = { id, nodes: view.nodes, elements: view.elements, options: view.options, truncated: view.truncated,
        meanings: view.elements.map((element, i) => element && clickMeaning(element, view.nodes[i])),
        fingerprint: fingerprint(view), root, region, epoch };
      preparation = null;
      return { observationId: id, title: document.title.slice(0, 160), nodes: view.nodes, visited: view.visited, truncated: view.truncated };
    },
    observationCurrent: function (id) { return observation?.id === id && observation.epoch === epoch && fingerprint(capture(observation.root)) === observation.fingerprint; },
    condition: function (condition, region) {
      return conditionMatches(capture(regionRoot(region)), condition, null);
    },
    prepare: function (observationId, id, request) {
      if (!observation || observation.id !== observationId || observation.epoch !== epoch) fail('browser_observation_stale');
      var view = capture(observation.root);
      if (!observation.root && !request.strokes && view.truncated) fail('browser_observation_incomplete');
      let click;
      if (request.action === 'click' && !request.point) {
        if (observation.truncated) fail('browser_observation_incomplete');
        const index = findIndex(observation, request.name);
        click = { name: request.name, element: observation.elements[index], meaning: observation.meanings[index],
          root: observation.root, region: observation.region };
        checkClick(view, click);
      } else if (fingerprint(view) !== observation.fingerprint) fail('browser_document_changed');
      const editor = ['fill', 'type', 'select_text'].includes(request.action);
      var roles = editor ? ['textbox'] : request.action === 'select' ? ['combobox'] : request.action === 'check' ? ['checkbox', 'radio'] :
        request.action === 'navigate' ? ['link'] : request.action === 'upload' ? ['file'] : null;
      var viewport = request.action === 'scroll' && request.name === 'Viewport';
      const surface = request.strokes ? find(view, request.surface, ['canvas']) : null;
      const currentFocus = request.action === 'press_key' && !request.name;
      var element = click?.element || surface || (request.point ? hit(request.point) : currentFocus ? focusedElement() : find(view, request.name, roles));
      if (currentFocus && !view.nodes.some((node, index) => node.focused && view.elements[index] === element)) fail('browser_focus_stale');
      var position = surface ? { x: request.strokes[0][0][0], y: request.strokes[0][0][1] } : request.point || (viewport ? { x: innerWidth / 2, y: innerHeight / 2 } : point(element, request.action === 'upload')),
        destination = request.toPoint ? (hit(request.toPoint), request.toPoint) : request.toName ? point(find(view, request.toName)) : null;
      if (observation.root && (!inside(observation.root, element) ||
          destination && !inside(observation.root, hitElement(destination.x, destination.y)))) fail('browser_region_stale');
      if (surface) for (const stroke of request.strokes) for (const [x, y] of stroke) clipPoint(surface, { x, y });
      if (editor && (typeof editorText(element) !== 'string' || element.readOnly && request.action !== 'select_text')) fail('browser_read_only');
      if (!click && !request.point && observation.elements && observation.elements[view.elements.indexOf(element)] !== element) fail('browser_element_stale');
      const choice = request.action === 'select' ? selectOption(element, view.options, request.value) : null;
      if (choice && !observation.options.get(element)?.includes(choice.option)) fail('browser_element_stale');
      preparation = { id: id, request: request, element: element, click: click, position: position, destination: destination, viewport: viewport, epoch: epoch,
        root: observation.root, surface: surface, surfaceBox: surface ? JSON.stringify(boxOf(surface)) : null,
        fingerprint: observation.fingerprint, beforeValue: element.value, checked: element.checked, scrollX: scrollX, scrollY: scrollY,
        elementScrollX: element.scrollLeft, elementScrollY: element.scrollTop, choice: choice, selectedOption: element.options?.[element.selectedIndex],
        conditionBefore: conditionMatches(view, request.expect, element), beforeFocus: focusedElement() === element };
      if (globalThis.__rnaActionView) __rnaActionView.show(id, element, request.action, true);
      return { x: position.x, y: position.y, toX: destination && destination.x, toY: destination && destination.y,
        option: choice?.steps ?? 0, href: request.action === 'navigate' ? element.href : null,
        satisfied: request.action === 'check' && element.checked === request.checked || request.action === 'hover' && element.matches(':hover') ||
          !!choice?.option.selected || request.action === 'fill' && editorText(element) === request.value ||
          request.action === 'focus' && focusedElement() === element };
    },
    admit: function (id) {
      var value = preparation; if (!value || value.id !== id || value.epoch !== epoch) fail('browser_preparation_stale');
      if (value.media && (value.media.geometry !== geometryEpoch || value.media.layout !== layout() || hit(value.position) !== value.element)) fail('browser_viewport_stale');
      const view = capture(value.root);
      if (value.click) {
        checkClick(view, value.click);
        if (!inside(value.element, hitElement(value.position.x, value.position.y))) fail('browser_target_occluded');
      } else if (fingerprint(view) !== value.fingerprint) fail('browser_layout_changed');
      var position = value.media || value.viewport ? value.position : point(value.element, value.request.action === 'upload');
      if (!value.click && (Math.abs(position.x - value.position.x) > 1 || Math.abs(position.y - value.position.y) > 1)) fail('browser_layout_changed');
      if (value.choice) {
        const choice = selectOption(value.element, view.options, value.request.value);
        if (choice.option !== value.choice.option || choice.steps !== value.choice.steps) fail('browser_element_stale');
      }
      if (value.destination) { var next = value.request.toPoint ? (hit(value.request.toPoint), value.request.toPoint) : point(find(view, value.request.toName)); if (Math.abs(next.x - value.destination.x) > 1 || Math.abs(next.y - value.destination.y) > 1) fail('browser_layout_changed'); }
      observation = mediaObservation = null; return true;
    },
    dispatch: function (id) {
      api.admit(id); if (globalThis.__rnaActionView) __rnaActionView.dispatch(id, preparation.element, preparation.request.action); return true;
    },
    gesture: function (id, x, y) {
      const value = preparation;
      if (!value || value.id !== id || !value.surface || JSON.stringify(clipPoint(value.surface, { x, y })) !== value.surfaceBox) fail('browser_surface_stale');
      return true;
    },
    fileInput: function (id, files) {
      const prepared = preparation;
      if (!prepared || prepared.id !== id || prepared.request.action !== 'upload') return null;
      const input = prepared.element;
      if (!input.matches('input[type="file"]') || files.length > 1 && !input.multiple) return null;
      api.admit(id);
      const accept = input.accept.split(',').map(token => token.trim().toLowerCase()).filter(Boolean);
      if (accept.length && files.some(file => !accept.some(token => {
        if (token.startsWith('.')) return file.name.toLowerCase().endsWith(token);
        const type = (file.mediaType || '').toLowerCase();
        return token.endsWith('/*') ? type.startsWith(token.slice(0, -1)) : type === token;
      }))) return null;
      prepared.files = files;
      return input;
    },
    focus: function (id) {
      var value = preparation; if (!value || value.id !== id || value.epoch !== epoch) fail('browser_preparation_stale');
      if (!value.element.isConnected) return false;
      if (value.request.name) value.element.focus({ preventScroll: true });
      return focusedElement() === value.element && value.element.isConnected;
    },
    prepareEditor: function (id) {
      const prepared = preparation;
      if (!prepared || prepared.id !== id || !api.focus(id)) return false;
      const { request, element } = prepared;
      const text = editorText(element), before = editorSelection(element);
      if (typeof text !== 'string' || text.length > 32000) return false;
      if (request.action === 'select_text') {
        let start = request.start ?? 0, end = request.length == null ? text.length : start + request.length;
        if (request.selectionText != null) {
          start = text.indexOf(request.selectionText);
          if (start < 0 || start !== text.lastIndexOf(request.selectionText)) return false;
          end = start + request.selectionText.length;
        }
        if (end > text.length || !selectEditor(element, start, end)) return false;
        prepared.expectedSelection = { start, end };
        prepared.conditionBefore = before?.start === start && before.end === end;
      } else if (request.action === 'fill') {
        if (!selectEditor(element, 0, text.length)) return false;
        prepared.expectedValue = request.value;
        prepared.conditionBefore = text === request.value;
      } else {
        if (!before) return false;
        prepared.expectedValue = text.slice(0, before.start) + request.value + text.slice(before.end);
        prepared.conditionBefore = text === prepared.expectedValue;
      }
      return element.isConnected && focusedElement() === element;
    },
    verify: function (id, finalRead) {
      var value = preparation;
      if (!value || value.id !== id || value.epoch !== epoch) return { effect: 'Unknown', code: 'browser_readback_unavailable' };
      const { request, element } = value;
      let condition, before;
      if (request.expect) {
        condition = conditionMatches(capture(value.root), request.expect, element);
        before = value.conditionBefore;
      } else if (request.action === 'fill' || request.action === 'type') {
        condition = value.expectedValue !== undefined && element.isConnected && editorText(element) === value.expectedValue;
        before = value.conditionBefore;
      } else if (request.action === 'select_text') {
        const selection = editorSelection(element);
        condition = !!selection && !!value.expectedSelection && element.isConnected &&
          selection.start === value.expectedSelection.start && selection.end === value.expectedSelection.end;
        before = value.conditionBefore;
      } else if (request.action === 'focus') {
        condition = element.isConnected && focusedElement() === element;
        before = value.beforeFocus;
      } else if (request.action === 'upload') {
        condition = !!value.files && element.isConnected && element.files.length === value.files.length &&
          value.files.every((file, index) => element.files[index].name === file.name && element.files[index].size === file.size);
      } else if (request.action === 'check') {
        condition = element.isConnected && element.checked === request.checked;
        before = value.checked === request.checked;
      } else if (request.action === 'select') {
        condition = element.isConnected && value.choice.option.closest('select') === element && value.choice.option.selected;
        before = value.selectedOption === value.choice.option;
      } else if (request.action === 'hover') {
        condition = element.isConnected && element.matches(':hover');
      } else if (request.action === 'scroll') {
        condition = scrollX !== value.scrollX || scrollY !== value.scrollY ||
          element.scrollLeft !== value.elementScrollX || element.scrollTop !== value.elementScrollY;
      }
      if (condition || finalRead !== false || condition === undefined) preparation = null;
      if (condition) return { effect: before ? 'VerifiedNoChange' : 'VerifiedChange', code: 'browser_verified' };
      if (condition === false && finalRead === false) return { effect: 'Unknown', code: 'browser_condition_pending' };
      return { effect: 'ObservedAfterInput', code: condition === false && (request.expect || ['fill', 'type', 'focus', 'select_text', 'check', 'select', 'upload'].includes(request.action))
        ? 'postcondition_not_met' : 'browser_input_observed' };
    },
    privacy: function (region) {
      var nodes = document.querySelectorAll('*'); if (nodes.length > 3000 || Array.from(nodes).some(function (node) { return !!node.shadowRoot; })) return { safe: false };
      if (document.querySelector('iframe,object,embed,[data-private],[data-sensitive]')) return { safe: false };
      const root = regionRoot(region);
      const crop = root ? boxOf(root) : { x: 0, y: 0, width: innerWidth, height: innerHeight };
      if (crop.width <= 0 || crop.height <= 0 || !innerWidth || !innerHeight) return { safe: false };
      const controls = Array.from(document.querySelectorAll('input,textarea,select,[contenteditable]:not([contenteditable="false"]),[role="textbox"]'));
      if (controls.length > 100 || controls.length && document.getAnimations().some(animation => animation.playState === 'running')) return { safe: false };
      const masks = [];
      for (const element of controls) {
        const box = boxOf(element), style = getComputedStyle(element);
        if (box.width <= 0 || box.height <= 0 || style.display === 'none' || style.visibility === 'hidden') continue;
        if (style.filter !== 'none' || style.textShadow !== 'none' || element.isContentEditable && style.overflow !== 'hidden' && style.overflow !== 'clip')
          return { safe: false };
        masks.push(box);
      }
      return { safe: true, width: innerWidth, height: innerHeight, scale: devicePixelRatio, epoch: geometryEpoch, crop, masks };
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
  }).observe(document.documentElement, { subtree: true, childList: true, characterData: true, attributes: true,
    attributeFilter: ['class', 'style', 'hidden', 'src', 'width', 'height', 'data-private', 'data-sensitive', 'type', 'contenteditable'] });
  addEventListener('scroll', changed, true); addEventListener('resize', changed);
  Object.defineProperty(globalThis, '__rnaLocalBrowser', { value: api });
  return true;
}());
