# Vendored Dependencies

Apply the [offline dependency policy](development-rules.md#локальность-зависимостей)
to each shipped version and its transitive code. Local operation with zero
telemetry and zero external requests is mandatory. A matching hash establishes
file identity. Runtime network behaviour needs separate observation.

### WebView2 requires a separate decision

Microsoft documents required and optional diagnostic data in the Windows
runtime. Compliance with the zero-telemetry rule remains open for this dependency.
The Shell, local pages, plugins and JavaScript executor share environment creation.
RNAssistant requests local crash handling, disables background networking and
DNS resolution through the existing local Browser arguments, and supplies no
crash uploader. These controls cover part of the runtime's behaviour. The host,
its worker processes and the installed updater still require independent evidence
or a different deployment decision. Restart all Office processes when changing
environment options for a shared profile.
[WebView2 data and privacy](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/data-privacy)
· [Crash reporting option](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2environmentoptions.iscustomcrashreportingenabled)

### Managed packages

NuGet packages are committed in `packages/`:

The [managed notices](../vendor/managed-licenses/) ship in Native Portable,
Desktop and Office add-in output. Sources follow the repository revisions in the
local NuSpec files. Line endings and trailing spaces are normalized.

- YamlDotNet and libyaml. [Upstream](https://github.com/aaubry/YamlDotNet/tree/748334a8fa)
- PdfPig license and notices. [Upstream](https://github.com/UglyToad/PdfPig/tree/f131f64297)
- SQLitePCLRaw core and providers, using the package release tag. [Upstream](https://github.com/ericsink/SQLitePCL.raw/tree/v2.1.11)
- Microsoft.Data.Sqlite. [EF Core](https://github.com/dotnet/dotnet/tree/f7d90799ce/src/efcore)
- Microsoft.Bcl.HashCode and System support packages share identical MIT terms in the three pinned revisions. [Maintenance packages](https://github.com/dotnet/maintenance-packages/tree/f62ca0009b)

`NuGet.Config` contains only that local source. Production, harness and demo
projects reference the checked-in DLLs by relative path. SDK projects may run
`dotnet restore` to create local build assets, but no NuGet download or network
feed is needed. The .NET Framework 4.8 Core build uses `System.Data` and the
`netstandard` facade from the locally installed targeting pack.

- `Microsoft.Web.WebView2 1.0.2903.40`
- `Newtonsoft.Json 13.0.3`
- `YamlDotNet 18.1.0` from Core, required by both Native Portable architectures
- `PdfPig 0.1.15` and its managed dependencies
- `Microsoft.Data.Sqlite.Core 10.0.10`, `SQLitePCLRaw.core/provider.winsqlite3 2.1.11`
  and their managed dependencies; the host-neutral harness also uses
  `SQLitePCLRaw.provider.sqlite3 2.1.11`

Chat indexing uses the Windows system `winsqlite3.dll`; no SQLite native binary is
committed. Optional local SQLite files under `vendor/sqlite/` are ignored by Git.
Desktop and VSTO outputs explicitly copy the pinned managed SQLite, WebView2,
PdfPig and PDF-rendering closure from local `packages/` and `vendor/`. The
matching x64/x86 WebView2Loader, PDFium and SkiaSharp native files are copied
into architecture subdirectories. The NativeHost portable manifest requires
the listed managed DLLs from Core, Office and OfficeHosts and places the selected architecture's
native files alongside managed libraries under `lib/`. The Windows portable
output retains the cross-platform SQLite provider because Core references it in
the shared initializer; removing it requires a separate loader check.
The JavaScript worker uses the same `System.Memory`, `System.Buffers` and `Unsafe`
versions as Core; its generated binding redirects match the delivered DLLs. A
missing file fails the build/publish instead of producing an incomplete offline
package. Exact Windows execution still requires separate qualification.

Media/PDF rendering dependencies are committed as selected binaries in
`vendor/pdf-rendering/` and referenced directly by `RNAssistant.Office`:

- `PDFtoImage 5.2.1`
- `SkiaSharp 3.119.2`
- `bblanchon.PDFium.Win32 147.0.7690`

Matching Windows x64 and x86 native binaries are included. Building and running
bounded image thumbnails or PDF page rendering does not require restoring these
NuGet packages. SkiaSharp is the shared raster codec; PDFtoImage/PDFium remains a
PDF-only provider path.

#### Offline review of Windows binaries, 2026-12-10

The four x86/x64 PDFium and SkiaSharp DLLs match the
[pinned SHA-256 values](../vendor/pdf-rendering/README.md). Their PE imports
contain no direct Winsock, WinHTTP, WinINet, URLMon or DNS client dependency.
All four delay-import tables are empty. Searches of ASCII and UTF-16 strings
in these files and both managed PDFtoImage/SkiaSharp pairs found no named HTTP
client, telemetry SDK or crash uploader. RNAssistant passes local bytes or
streams to the page and thumbnail decoders.

All four native DLLs resolve functions dynamically. Embedded URLs include
metadata namespaces and certificate services. On Windows, observe DNS and
connection attempts during first load, rendering, malformed input and shutdown,
including certificate checks, fonts, system libraries and child processes.
Count blocked attempts as failures. Record the process, destination and action
on screen for both architectures. Runtime verification remains open.

The x86/x64 WebView2 loaders import KERNEL32 and delay-load ADVAPI32 and OLE32.
Both contain an `EventWrite` symbol. A symbol alone establishes neither event
emission nor transmission. The installed browser runtime, its updater and
Windows SQLite require separate checks on the target system.

## Native rendering bitness boundary

Image thumbnails, PDF text reading and PDF page rendering are separate dependency
paths:

| Operation | Runtime dependencies | x86 status |
|---|---|---|
| Exact image-to-JPEG thumbnail | `RNAssistant.Office` + managed `SkiaSharp.dll` + matching native `libSkiaSharp.dll` | Structurally packaged with reviewed PE32 x86 native binary; exact Windows x86 Office/WebView thumbnail execution is still an open qualification gate. |
| Signature validation, storage, text/page-count extraction | `RNAssistant.Core` + PdfPig `net471` closure | Structurally compatible: all six shipped PdfPig assemblies and their five managed runtime dependencies are IL-only `32/64` with no unmanaged imports. Exact Windows x86 execution is still an open gate. |
| Page-to-JPEG conversion for preview or a vision model | `RNAssistant.Office` + managed `PDFtoImage.dll`/`SkiaSharp.dll` + matching native `pdfium.dll`/`libSkiaSharp.dll` | Structurally packaged with reviewed PE32 x86 binaries; exact Windows x86 Office load/render/send remains an open qualification gate. |

The `PE32` container reported for a managed DLL does not by itself mean that the
assembly is x86-only. The relevant CLR flags on the complete production reader
closure are `ILONLY` without `32BITREQUIRED` (`32/64` in `pedump`), so the same
reader can be loaded by x86 or x64 CLR. Native libraries are different: their
machine type must match the Office process. The managed PDFtoImage and SkiaSharp
facades are also AnyCPU, but rendering still requires same-bitness native PDFium
and Skia.

The x86 publisher now carries the matching reviewed/licensed native pair, so image
thumbnail, PDF text and PDF visual code paths are structurally present. This is not
execution evidence: real Windows x86 Office must still cover image thumbnails,
text-readable extraction, page preview, scanned/image-only rendering and image-
capable model sending. Copying the x64 pair into x86 remains invalid. This
qualification gap is tracked in the
[risk register](stabilization/RISK_REGISTER.md).

Task pane JS/CSS is committed in `web/`:

- `marked 12.0.2`
- `DOMPurify 3.5.1`
- `Mermaid 12.4.1-local.1` with private DOMPurify 3.5.1
- `highlight.js 11.9.0`
- `CodeMirror 5.65.16`
- `KaTeX 0.19.1`
- `Apache ECharts 6.1.0`
- `Viewer.js 1.12.0`

For the December update the npm archives matched their SHA-512 integrity values.
`node tests/web/vendor-offline.test.js` loads every JavaScript file from the web
manifest in a clean Chromium context. It executes HTML package sources in a
separate document and exercises editors, tables, XLSX, PDF, ZIP, graphs, math,
local fonts and rendering. It permits local GETs for the fixture and manifest
assets. Other requests, beacons, WebSockets and service worker registrations fail
the check. Repeat the check for each update and inspect transitive code and
feature-specific workers separately. The Mermaid language protocol declares a `telemetry/event`
message type.
Windows runtime background traffic and other vendor paths remain open.

Upstream Mermaid requested an image while measuring a flowchart node. Its HTML
labels could also load images and CSS backgrounds. The local edition restricts
image loads to embedded raster data, filters resource attributes and replaces
the embedded DOMPurify 3.4.17 affected by
[GHSA-hrxw-jjj6-2g2j](https://github.com/advisories/GHSA-hrxw-jjj6-2g2j).
Chat shows the source when rendering refuses an image. Existing plugin releases
pin exact packages. Select the new local version when updating those releases.

To reproduce, extract `dist/mermaid.min.js` from the recorded npm archive and run
`node tools/prepare-local-mermaid.js /path/to/dist/mermaid.min.js`. The script
checks the upstream and local sanitizer hashes. Verify the output against
`web/vendor-manifest.json`, regenerate `web/vendor-packages.json` and run
`vendor-gate`, `vendor-offline` and `chat-visuals`. Review the patched module
boundaries, image loaders, licenses and network attempts on every upgrade.

Exact runtime files, SHA-256 hashes, package commits/integrities, transitive browser
asset decisions and local license texts are recorded in
[`web/vendor-manifest.json`](../web/vendor-manifest.json) and
[`web/vendor-notices.md`](../web/vendor-notices.md). Feather Icons 4.29.2 is
source-only attribution for adapted inline SVG paths; its runtime package is not
loaded. The current main UI has no worker or WASM asset and admits only the 20
manifested KaTeX WOFF2 fonts. Local workers remain allowed after an explicit
manifest/factory/CSP/lifecycle change.

All section trees now use the local ARIA navigation renderer in
`web/js/app-navigation-tree.js`. The materials adapter still validates bounded
local arrays before it passes nodes to this renderer.

The main WebView does not parse the 1 MiB ECharts bundle during startup. Its local
loader captures the pinned factory on first chart/HTML-preview use, then reuses that
factory for sandbox and standalone-export assembly. CodeMirror scripts remain local,
but editor instances are created only when their Artifact, VBA or Library surface is
opened; hidden panels never receive eager editor instances.

The fixed WebView2 runtime is intentionally not expanded here because it is over 250 MB. The code supports it from `vendor/webview2-runtime/<version>/` and falls back to Evergreen runtime when absent.

The in-process VBA host additionally requires these Visual Studio 2022
components at build time:

- Desktop development with C++;
- C++/CLI support for the v143 build tools;
- .NET Framework 4.8 targeting pack;
- Windows 10/11 SDK.

These components are build-time dependencies only. The portable deployment uses
the matching x64/x86 VC runtime, .NET Framework 4.8, Office PIAs and WebView2
Runtime already present or deployed by corporate policy.
