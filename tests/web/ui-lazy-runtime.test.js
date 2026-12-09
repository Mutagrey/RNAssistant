"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const root = path.join(__dirname, "../..");
const index = fs.readFileSync(path.join(root, "web/index.html"), "utf8");
const app = fs.readFileSync(path.join(root, "web/js/app.js"), "utf8");
const session = fs.readFileSync(path.join(root, "web/js/app-chat-session.js"), "utf8");

assert.doesNotMatch(index, /<script[^>]+src="js\/vendor\/echarts\.min\.js[?"]/,
  "the chart vendor must not block WebView startup");
for (const asset of ["app-echarts-sandbox-runtime.js", "app-messages.js", "app-context.js", "app-model-render.js",
  "app-html-workspace-editor.js", "app-html-workspace.js", "app-chat-session.js", "app.js"]) {
  const src = 'src="js/' + asset + '?v=';
  assert.ok(index.includes(src) && !index.includes(src + '"'), asset + " has a cache key");
}
assert.doesNotMatch(app, /initializeCodeEditors\(\);/,
  "hidden CodeMirror editors must not be created during DOMContentLoaded");
assert.doesNotMatch(session, /loadModelCatalog\(false\)/,
  "opening the add-in must not start an unsolicited model-catalog request");
assert.match(session, /function renderVisibleSecondarySurfaces\(\)/,
  "init routes hidden secondary panels through the lazy render helper");
assert.doesNotMatch(session, /renderSettings\(\);\s*renderTools\(\);\s*renderSkills\(\);/,
  "init must not eagerly rebuild hidden library surfaces");
const materials = fs.readFileSync(path.join(root, "web/js/app-material-view.js"), "utf8");
assert.match(materials, /if \(visible\) renderHtmlWorkspace\(\)/,
  "artifacts panel renders on first tab activation");
console.log("PASS lazy UI: startup omits chart parsing, hidden editors and model discovery");

const editorIds = [
  "toolSchemaInput", "toolRunArgsInput", "toolCodeInput", "toolReadmeInput",
  "skillBodyInput", "promptEditInput", "vbaCodeInput"
];
const nodes = Object.fromEntries(editorIds.map(id => [id, { id, value: "" }]));
const created = [];
const editorContext = vm.createContext({
  console,
  document: { getElementById: id => nodes[id] || null },
  setTimeout: callback => { callback(); return 1; }
});
editorContext.window = editorContext;
editorContext.CodeMirror = {
  fromTextArea(node) {
    created.push(node.id);
    return {
      getWrapperElement: () => ({ className: "", style: {}, classList: { toggle() {} } }),
      getInputField: () => ({ setAttribute() {} }),
      on() {},
      refresh() {},
      save() {},
      getValue: () => node.value,
      setValue: value => { node.value = value; },
      setOption() {}
    };
  }
};
vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-editors.js"), "utf8"), editorContext,
  { filename: "app-editors.js" });

editorContext.activateCodeEditorsForTab("chat");
assert.deepEqual(created, []);
editorContext.activateCodeEditorsForTab("artifacts");
assert.deepEqual(created, [], "the material owns its editor when mounted");
editorContext.activateCodeEditorsForTab("vba");
assert.deepEqual(created, ["vbaCodeInput"]);
editorContext.activateCodeEditorsForTab("instructions");
editorContext.activateCodeEditorsForTab("instructions");
assert.deepEqual(created.slice().sort(), editorIds.slice().sort(), "each shared editor is initialized once");
console.log("PASS lazy UI: CodeMirror editors initialize only for the opened section");

const messagesContext = vm.createContext({ console });
messagesContext.window = messagesContext;
messagesContext.isPanelActive = () => false;
messagesContext.$ = () => { throw new Error("hidden chat touched the DOM"); };
vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-messages.js"), "utf8"), messagesContext,
  { filename: "app-messages.js" });
assert.doesNotThrow(() => messagesContext.renderMessages());
console.log("PASS lazy UI: hidden chat state updates do not rebuild transcript DOM");

(async function () {
  const chartContext = vm.createContext({ Deno: {}, console, Promise });
  chartContext.window = chartContext;
  let appended = 0;
  chartContext.document = {
    createElement: () => ({}),
    head: {
      appendChild(script) {
        appended++;
        setImmediate(() => {
          vm.runInContext(fs.readFileSync(path.join(root, "web/js/vendor/echarts.min.js"), "utf8"), chartContext,
            { filename: "echarts.min.js", timeout: 5000 });
          script.onload();
        });
      }
    }
  };
  vm.runInContext(fs.readFileSync(path.join(root, "web/js/app-echarts-sandbox-runtime.js"), "utf8"), chartContext,
    { filename: "app-echarts-sandbox-runtime.js" });
  assert.equal(chartContext.echarts, undefined);
  const first = chartContext.RNAssistantEChartsSandboxRuntime.load();
  const second = chartContext.RNAssistantEChartsSandboxRuntime.load();
  assert.equal(first, second, "parallel chart requests share one vendor load");
  const loaded = await first;
  assert.equal(appended, 1);
  assert.equal(loaded.version, "6.1.0");
  assert.equal(typeof chartContext.RNAssistantEChartsFactory, "function");
  console.log("PASS lazy UI: first chart use loads and captures ECharts exactly once");
  console.log("OK 4/4");
}()).catch(error => {
  console.error(error.stack || error);
  process.exitCode = 1;
});
