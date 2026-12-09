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
    await context.route("**/*", route => {
      const url = new URL(route.request().url());
      const file = url.pathname.slice(1);
      if (url.origin === origin && file === "") {
        return route.fulfill({ contentType: "text/html", body: '<!doctype html><div id="math"></div><div id="chart"></div>' });
      }
      if (url.origin === origin && files.has(file)) {
        return route.fulfill({ path: path.join(__dirname, "../../web", file) });
      }
      unexpected.push(url.origin + url.pathname);
      return route.abort();
    });
    await context.routeWebSocket("**/*", socket => {
      unexpected.push("WebSocket");
      socket.close();
    });
    const page = await context.newPage();
    page.on("pageerror", error => errors.push(error.message));
    await page.goto(origin);
    await page.addStyleTag({ url: "/css/vendor/katex.min.css" });
    for (const name of ["purify", "katex", "auto-render", "mermaid", "echarts"]) {
      await page.addScriptTag({ url: "/js/vendor/" + name + ".min.js" });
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
    await page.close();
    assert.deepEqual(errors, []);
    assert.deepEqual(unexpected, [], "only local manifest assets may be requested");
    console.log("PASS offline sanitizer, math, diagram and chart with a fresh browser context");
  } finally {
    await browser.close();
  }
}

check().catch(error => { console.error(error); process.exitCode = 1; });
