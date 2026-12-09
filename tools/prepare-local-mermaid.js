"use strict";

// Rebuild the classic bundle from the reviewed npm file, without network access.
// A new upstream digest requires reviewing the module boundaries and image sinks.
const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const web = path.resolve(__dirname, "../web");
const inventory = require("../web/vendor-manifest.json");

function readVerified(file, expected) {
  const bytes = fs.readFileSync(file);
  if (crypto.createHash("sha256").update(bytes).digest("hex") !== expected)
    throw new Error("Unexpected input digest for " + file);
  return bytes.toString("utf8");
}

function position(marker) {
  const index = bundle.indexOf(marker);
  if (index < 0 || index !== bundle.lastIndexOf(marker)) throw new Error("Review upstream marker " + marker);
  return index;
}

function replaceOnce(marker, replacement) {
  const index = position(marker);
  bundle = bundle.slice(0, index) + replacement + bundle.slice(index + marker.length);
}

const original = inventory.files.find(file => file.path === "js/vendor/mermaid.min.js");
const sanitizer = inventory.files.find(file => file.path === "js/vendor/purify.min.js");
let bundle = readVerified(process.argv[2], original.upstreamSha256);
const purify = readVerified(path.join(web, sanitizer.path), sanitizer.sha256);

// Retain Mermaid's private sanitizer instance, including its own hooks. Exported
// diagrams and plugin packages also load the classic script by itself.
const start = position("function IIn(t,r){this.v=t,this.k=r}");
const end = position("var bdr={};Yo(bdr,{ParseError:");
bundle = bundle.slice(0, start) + `
/* RNAssistant local edition. Private DOMPurify and embedded raster images only. */
var Ry, iP = ae(() => {
  const module = { exports: {} }, exports = module.exports;
  ${purify}
  Ry = module.exports;
  function loadsCssResource(value) {
    const withoutFragments = value.replace(/url[(]\\s*['"]?#[\\w.:-]+['"]?\\s*[)]/gi, "");
    return withoutFragments.includes("\\\\") || withoutFragments.includes("/*") ||
      /@import|(?:url|image|image-set|src)\\s*[(]/i.test(withoutFragments);
  }
  Ry.addHook("uponSanitizeElement", node => {
    if (node.localName === "style" && loadsCssResource(node.textContent)) node.textContent = "";
  });
  Ry.addHook("uponSanitizeAttribute", (node, attribute) => {
    const name = attribute.attrName, value = attribute.attrValue;
    const tag = node.localName.toLowerCase();
    if (/^(style|fill|stroke|filter|clip-path|mask|cursor|marker.*)$/.test(name) && loadsCssResource(value))
      attribute.keepAttr = false;
    if (name === "srcset" || name === "background") attribute.keepAttr = false;
    if (name === "src" || name === "poster") localDiagramImage(value);
    if ((name === "href" || name === "xlink:href") && tag !== "a" && !value.startsWith("#"))
      localDiagramImage(value);
  });
});
function localDiagramImage(source) {
  if (typeof source !== "string" || !/^data:image[/](png|jpeg|gif|webp);base64,/i.test(source))
    throw new Error("Загрузка изображения по этому адресу отключена для локальной схемы.");
  return source;
}
` + bundle.slice(end);

// Validate before the browser sees a URL, including measurement before SVG output.
replaceOnce('a.src=r?.img??"",await a.decode()', 'a.src=localDiagramImage(r?.img),await a.decode()');
replaceOnce('U.attr("href",r.img)', 'U.attr("href",localDiagramImage(r.img))');
replaceOnce('Uxe=i((t,r,o,a)=>{let l=t.append("image")',
  'Uxe=i((t,r,o,a)=>{a=localDiagramImage(a);let l=t.append("image")');
replaceOnce('z9r.getCachedImage=function(t,r,o){', 'z9r.getCachedImage=function(t,r,o){t=localDiagramImage(t);');

const notice = position("dompurify/dist/purify.es.mjs:");
const nextNotice = position("lodash-es/lodash.js:");
bundle = bundle.slice(0, notice) + "DOMPurify license notice accompanies its embedded source.\n\n" + bundle.slice(nextNotice);
fs.writeFileSync(path.join(web, original.path), bundle);
