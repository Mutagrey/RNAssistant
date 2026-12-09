# Web Vendor Notices

Every shipped dependency, including embedded copies and workers, must run locally
without telemetry or external requests. All runtime assets must ship locally.
Check the actual bundle and observe attempted requests offline on a cold cache
when adding or upgrading a component. Record any gaps in verification.

Files under `web/js/vendor` and `web/css/vendor` are fixed, local browser assets
for the main RNAssistant WebView UI and selected HTML-workspace vendors. The machine-readable authority is
[`vendor-manifest.json`](vendor-manifest.json): it records every runtime file,
exact byte length/SHA-256, package version, npm tarball integrity and available source commit,
license files and transitive browser-asset policy. Its HTTPS URLs are provenance
only. The runtime loads the small generated `app-html-vendor-catalog.js`, never the
manifest or those URLs.

| Package | Version | License | Local license text |
|---|---:|---|---|
| Dockview Core | 8.8.3 | MIT | [Local license](licenses/dockview-8.8.3/LICENSE) |
| DOMPurify | 3.5.1 | MPL-2.0 OR Apache-2.0 | [`licenses/dompurify-3.5.1`](licenses/dompurify-3.5.1/) |
| Mermaid | 12.4.1-local.1 | MIT, local image restrictions, embedded DOMPurify 3.5.1 | [Mermaid](licenses/mermaid-12.4.1/LICENSE), [DOMPurify](licenses/dompurify-3.5.1/Apache-2.0.txt) |
| marked | 12.0.2 | MIT (plus bundled Markdown notice) | [`licenses/marked-12.0.2/LICENSE.md`](licenses/marked-12.0.2/LICENSE.md) |
| highlight.js | 11.9.0 | BSD-3-Clause | [`licenses/highlight.js-11.9.0/LICENSE`](licenses/highlight.js-11.9.0/LICENSE) |
| CodeMirror | 5.65.16 | MIT | [`licenses/codemirror-5.65.16/LICENSE`](licenses/codemirror-5.65.16/LICENSE) |
| Feather Icons | 4.29.2 | MIT | [`licenses/feather-icons-4.29.2/LICENSE`](licenses/feather-icons-4.29.2/LICENSE) |
| KaTeX | 0.19.1 | MIT | [`licenses/katex-0.19.1/LICENSE`](licenses/katex-0.19.1/LICENSE) |
| Apache ECharts | 6.1.0 | Apache-2.0; bundled d3 notice BSD-3-Clause | [`licenses/echarts-6.1.0`](licenses/echarts-6.1.0/) |
| Fuse.js | 7.1.0 | Apache-2.0 | [`licenses/fuse.js-7.1.0/LICENSE`](licenses/fuse.js-7.1.0/LICENSE) |
| Tabulator | 6.5.0 | MIT | [`licenses/tabulator-tables-6.5.0/LICENSE`](licenses/tabulator-tables-6.5.0/LICENSE) |
| SheetJS Community Edition | 0.20.3 | Apache-2.0 | [`licenses/sheetjs-0.20.3/LICENSE`](licenses/sheetjs-0.20.3/LICENSE) |
| vis-network | 10.1.2 | Apache-2.0 OR MIT | [`licenses/vis-network-10.1.2`](licenses/vis-network-10.1.2/) |
| pdf-lib | 1.17.1 | MIT | [`licenses/pdf-lib-1.17.1/LICENSE.md`](licenses/pdf-lib-1.17.1/LICENSE.md) |
| @pdf-lib/fontkit + Noto Sans Regular | 1.1.1 + 2.015 | MIT + OFL-1.1 | [`licenses/pdf-fontkit-1.1.1`](licenses/pdf-fontkit-1.1.1/) |
| JSZip | 3.10.2 | MIT OR GPL-3.0-or-later | [`licenses/jszip-3.10.2/LICENSE.markdown`](licenses/jszip-3.10.2/LICENSE.markdown) |
| Viewer.js | 1.12.0 | MIT | [`licenses/viewerjs-1.12.0/LICENSE`](licenses/viewerjs-1.12.0/LICENSE) |
| sax | 1.6.1 | BlueOak-1.0.0 | [`data-templates/vendor/sax-LICENSE.md`](data-templates/vendor/sax-LICENSE.md) |
| Microsoft Power Query parser + grapheme-splitter / performance-now | 5.0.0 + 1.0.4 / 2.1.0 | MIT | [`licenses/powerquery-parser-5.0.0`](licenses/powerquery-parser-5.0.0/) |

The Power Query parser is an `internalOnly` fixed worker asset. It is excluded from
the authored HTML/plugin vendor catalog and Shell startup. Its browser bundle,
exact build-input hashes, npm archive integrity and dependency notices are pinned;
the npm release has no `gitHead`, so no source-build commit identity is invented.
See its [rebuild and scope notes](licenses/powerquery-parser-5.0.0/README.md).

KaTeX ships only the 20 WOFF2 files used by current WebView2. Its local CSS is a
documented derivative of the exact 0.19.1 distribution: unused `.woff`/`.ttf`
fallback URLs were removed so every URL resolves to a manifested local file.
ECharts uses its prebuilt browser bundle; `zrender`/`tslib` are embedded and no
separate dependency is loaded. The HTML-workspace pool is explicitly limited to
`echarts`, `Tabulator`, `Fuse`, `XLSX` (SheetJS CE full browser build),
`vis.Network`, `PDFLib`, `RNAPdfFont` and `JSZip`. A workspace
receives only the pinned libraries whose globals occur in its classic JavaScript or
inline script source and their declared prerequisites; existing `echarts` HTML
references also activate it. They load on demand,
appear as read-only Dependencies, and are embedded before workspace code in the
sandbox and standalone HTML export. The main WebView does not parse the new vendor
implementations at startup. `fuse.source.js` and `tabulator.source.js` carry their
upstream browser JS/CSS as inert strings; only the authored sandbox/export executes
them. The Tabulator carrier strips upstream source-map trailers, so browser developer
tools cannot request unbundled map files. The vis-network and pdf-lib carriers also
remove their source-map trailers. `vis.Network` is the activation marker so an
unrelated `vis` variable does not load the graph bundle. SheetJS parses local raw spreadsheet bytes,
including XLSB and legacy XLS; the full build embeds its ZIP and codepage logic, so
there is no separate JSZip dependency. The manifest records original and embedded
hashes. No CDN or separate runtime package is loaded. Tabulator is used with local
row arrays; its optional AJAX and extra export-library paths are outside this pool.
JSZip is for general archives and does not add anything to SheetJS spreadsheet
parsing. pdf-lib can create or modify PDF bytes. `RNAPdfFont` adds the pinned
fontkit UMD and Noto Sans TTF bytes only when Unicode PDF text needs them;
the catalog includes `PDFLib` as its prerequisite. The font's full OFL notice is
embedded in the standalone source. The fontkit 1.1.1 npm tarball has no published
gitHead or matching source tag, so its npm integrity and exact embedded hashes
are the source authority. HTML preview is sandboxed
without downloads; PDF/ZIP files generated by page code can be downloaded from the
standalone HTML export.

Adding a workspace vendor requires one pinned manifest package and license, a
manifested browser source carrier, `htmlWorkspace` metadata with its exact global
and any ordered prerequisites,
`node tools/generate-html-vendor-catalog.js`, HTML skill selection guidance, and a
preview/export test. `node tests/web/vendor-gate.test.js` checks that the generated
catalog matches the manifest and every carrier has exact bytes/hashes. A package used only by the
main UI is not automatically exposed to authored HTML. The curated pool is kept in
the HTML skill body so normal model requests do not carry the manifest or minified
sources; no extra model-facing tool is needed for this small stable pool.

CodeMirror ships only the pinned core, selected modes/addons and its `show-hint`
popup. RNAssistant owns the bounded VBA keyword/module/procedure provider; it reads
only current drafts and already loaded local source and performs no bridge, COM or
network lookup per keystroke.

Viewer.js ships its pinned UMD and CSS only. It receives one already admitted local
Blob image at a time and owns inline fit, focal wheel/pinch zoom, pan, rotation and
its toolbar. RNAssistant retains download, gallery/PDF sequence navigation and Blob
URL teardown; the vendor cannot call the bridge, fetch a page or retain a document-
level cache. The shared virtualized thumbnail rail remains RNAssistant-owned and
gives Viewer.js no additional images, identifiers or execution authority.

Selected existing inline SVG paths are adapted from Feather Icons. Feather is
source-only: its JavaScript package and npm dependencies are not loaded at runtime.
Lucide is not currently bundled; a future shared icon adapter requires its own
pinned manifest entry and consumer switch.

sax is the unmodified 50,818-byte incremental XML parser used only by the separate
Data Templates probe Worker. Its npm integrity, source revision and file/license
hashes are manifested. The adapter uses strict namespaces/predefined entities,
rejects DTDs and bounds XML/capture resources. The Node stream entry points are not
used. No main UI startup or HTML-workspace activation was added. The existing
SheetJS carrier is used as an independent writer in the bounded reader tests, not as
another Data Templates runtime parser. The standalone application also carries
separately locked local ECharts, Tabulator and SheetJS assets for its future screens
and format adapter; its [vendor lock](data-templates/vendor-lock.json) and licenses
travel with the folder export. Those assets are not admitted into the main WebView
or the current native tabular executor.

The main UI admits only its local resource route in `connect-src`, keeps
`font-src 'self'` and, while the worker
allowlist is empty, `worker-src 'none'`. It has no admitted WASM/Worker runtime.
The separate `web/data-templates/core` proof has its own fixed Worker and CSP, documented in
[Data Templates](../docs/data-templates.md#bounded-xlsx-reader); it grants no native
execution permission and does not close the main UI's Worker gate.
A future local worker is permitted only after one atomic change adds its exact
manifest entry, local host factory/allowlist, cancellation/`terminate` ownership,
CSP update and zero-network test. User-approved HTML-workspace HTTP access is a
separate host bridge and does not relax the main UI vendor policy.
