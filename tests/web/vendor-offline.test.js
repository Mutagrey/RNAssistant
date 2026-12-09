"use strict";

const assert = require("node:assert/strict");
const path = require("node:path");
const { chromium } = require("playwright");
const manifest = require("../../web/vendor-manifest.json");

async function check() {
  const browser = await chromium.launch({ executablePath: process.env.BROWSER_EXECUTABLE });
  try {
    const context = await browser.newContext({ serviceWorkers: "block" });
    const origin = "https://vendor.invalid";
    const files = new Set(manifest.files.map(file => file.path));
    const unexpected = [];
    const errors = [];
    await context.exposeBinding("reportVendorRequest", (_, kind) => unexpected.push(kind));
    await context.addInitScript(() => {
      document.addEventListener("securitypolicyviolation", event => {
        if (/^https?:/i.test(event.blockedURI)) void reportVendorRequest("CSP: " + event.blockedURI);
      });
      navigator.sendBeacon = () => { void reportVendorRequest("beacon"); return false; };
      if (navigator.serviceWorker) {
        navigator.serviceWorker.register = () => {
          void reportVendorRequest("service worker");
          return Promise.reject(new Error("Unexpected service worker registration"));
        };
      }
    });
    await context.route("**/*", route => {
      const url = new URL(route.request().url());
      const file = url.pathname.slice(1);
      const local = url.origin === origin && !url.search && route.request().method() === "GET";
      if (local && file === "") {
        return route.fulfill({ contentType: "text/html; charset=utf-8", body: '<!doctype html><div id="math"></div><div id="chart"></div>' });
      }
      if (local && files.has(file)) {
        return route.fulfill({ path: path.join(__dirname, "../../web", file) });
      }
      unexpected.push(url.origin + url.pathname);
      return route.abort();
    });
    await context.routeWebSocket("**/*", socket => {
      unexpected.push("WebSocket");
      socket.close();
    });
    context.on("page", view => view.on("pageerror", error => errors.push(error.message)));
    const page = await context.newPage();
    await page.goto(origin);
    const workspace = await context.newPage();
    await workspace.goto(origin);
    // Execute the source carried for HTML documents in a separate document.
    await workspace.evaluate(() => {
      window.RNAssistantHtmlVendorRuntime = {
        register(id, source) {
          const style = document.createElement("style");
          style.textContent = source.css;
          document.head.appendChild(style);
          const script = document.createElement("script");
          script.textContent = source.js;
          document.head.appendChild(script);
        }
      };
    });
    // Editor add-ons and the math renderer capture their libraries at load time.
    const prerequisites = ["js/vendor/codemirror/codemirror.min.js", "js/vendor/katex.min.js"];
    for (const file of new Set([...prerequisites, ...files])) {
      if (file.endsWith(".css")) await page.addStyleTag({ url: "/" + file });
      if (file.endsWith(".js")) {
        const target = file.endsWith(".source.js") ? workspace : page;
        await target.addScriptTag({ url: "/" + file });
      }
    }
    const result = await page.evaluate(async () => {
      const clean = DOMPurify.sanitize('<b onclick="alert(1)">text</b>');
      const math = document.getElementById("math");
      math.textContent = "$$x^2$$";
      renderMathInElement(math);
      await document.fonts.load("16px KaTeX_Main");
      mermaid.initialize({ startOnLoad: false, securityLevel: "strict" });
      const diagram = await mermaid.render("offlineDiagram", "flowchart LR\n A --> B");
      const chart = echarts.init(document.getElementById("chart"), null, { renderer: "svg", width: 360, height: 180 });
      chart.setOption({ animation: false, series: [{ type: "pie", data: [{ value: 1 }] }] });
      const chartRendered = !!document.querySelector("#chart svg path");
      chart.dispose();
      return { clean, math: !!math.querySelector(".katex"), diagram: diagram.svg.includes("<svg"), chartRendered };
    });
    assert.deepEqual(result, { clean: "<b>text</b>", math: true, diagram: true, chartRendered: true });
    // Mermaid can request dimensions while constructing the diagram, before
    // the caller receives its SVG. Exercise the shipped standalone renderer.
    const render = source => page.evaluate(async text => {
      mermaid.initialize({ startOnLoad: false, securityLevel: "strict", suppressErrorRendering: true });
      return (await mermaid.render("imageProbe", text)).svg;
    }, source);
    for (const source of [
      'flowchart LR\n A@{ img: "https://external.invalid/image" }',
      'flowchart LR\n A@{ img: "/relative-image" }',
      'flowchart LR\n A["<img src=//external.invalid/label>"]',
      'sequenceDiagram\n participant Alice\n properties Alice: {"icon":"https://external.invalid/icon"}\n Alice->>Bob: hi'
    ]) await assert.rejects(render(source), /отключена для локальной схемы/);
    const styled = await render('flowchart LR\n A["<span style=\'background-image:url(https://external.invalid/style)\'>Text</span>"] --> B');
    assert.doesNotMatch(styled, /external\.invalid/);
    assert.match(styled, /marker-end=/);
    const pixel = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==";
    assert.ok((await render('flowchart LR\n A@{ img: "' + pixel + '", label: "local" }')).includes(pixel));
    await page.evaluate(async () => {
      const editor = CodeMirror(document.body, { value: "const n = 1", mode: "javascript" });
      hljs.highlight(editor.getValue(), { language: "javascript" });
      marked.parse("# Local");
      sax.parser(true).write("<local/>").close();
      new Viewer(document.body, { inline: false }).destroy();
      const container = document.createElement("div");
      document.body.appendChild(container);
      window["dockview-core"].createDockview(container, { createComponent() { throw Error("unexpected panel"); } }).dispose();
      if (!RNPowerQueryParser.Lexer) throw Error("missing Power Query lexer");
      await document.fonts.ready;
    });
    await workspace.evaluate(async () => {
      const book = XLSX.utils.book_new();
      XLSX.utils.book_append_sheet(book, XLSX.utils.aoa_to_sheet([["local"]]), "Data");
      XLSX.read(XLSX.write(book, { type: "array", bookType: "xlsx" }));
      await new JSZip().file("local.txt", "local").generateAsync({ type: "uint8array" });
      const pdf = await PDFLib.PDFDocument.create();
      pdf.registerFontkit(fontkit);
      pdf.addPage();
      await pdf.save();
      new Fuse(["local"]).search("local");
      const container = document.getElementById("chart");
      new vis.Network(container, { nodes: [{ id: 1 }], edges: [] }, { physics: false }).destroy();
      const table = new Tabulator("#math", { columns: [{ field: "text" }], data: [{ text: "local" }] });
      await new Promise((resolve, reject) => {
        const timer = setTimeout(() => reject(Error("Tabulator did not render")), 5000);
        table.on("tableBuilt", () => { clearTimeout(timer); resolve(); });
      });
      table.destroy();
    });
    await workspace.close();
    await page.close();
    await context.close();
    assert.deepEqual(errors, []);
    assert.deepEqual(unexpected, [], "only local manifest assets may be requested");
    console.log("PASS local vendor manifest scripts and offline rendering in a fresh browser context");
  } finally {
    await browser.close();
  }
}

check().catch(error => { console.error(error); process.exitCode = 1; });
