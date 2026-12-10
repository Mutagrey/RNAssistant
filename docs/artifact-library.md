# Artifact Library and Viewers

## Exact Browser annotation source — 2026-11-13

Document annotation intake resolves the explicitly supplied retained published HTML
snapshot through DocumentArtifactStore and document authority. It does not require
the active editor to point at that snapshot, nor substitute the current head. Source
removal/foreign document is refused. Existing drafts/CAS retain selection/comment;
Browser session/generation only gate live selection and are not persisted authority.
Plugin annotations keep their existing exact-instance source validation.

## Document HTML explicit checkpoints — 2026-11-13

Native journal consumers are connected through the existing publication and version
owners; [storage contract](session-events.md#journal-html-consumers--2026-11-14).
Selection/navigation are derived from exact published snapshots; missing source
keeps a noneditable recovery view and does not remove its saved selection. Workspace
saved-project references are independent immutable working-set items. Pages read
root metadata for member references without hydrating the aggregate. Production
storage switch and complete per-owner backup remain separate gates.

DocumentArtifactStore.HtmlVersions reuses immutable HtmlWorkspace snapshots. Save
publishes metadata, catalog head and operation receipt; it does not republish source
or change undo/redo durability. A generation cutoff is persisted before migration;
all earlier published snapshots become Legacy entries with original exact refs and
dates. Both new mutation preparation and import initialize the catalog before their
first publication, so later automatic revisions stay technical history. Interrupted
migration resumes by operation receipt. Current exact-head checkpoints cannot be
tombstoned; older tombstones never remove aggregate bytes or chat evidence.

DocumentHtmlVersionService validates the addressed document/chat via metadata and
binds Save/Delete to the observed exact current publication. The common Browser
flushes a matching dirty editor via its existing owner, then refreshes this binding.
Saved HTML uses the common checkpoint picker. The existing saved-history API remains
for explicit source comparison/technical history and never becomes another store.

Raw HTML import has a separate exact-provider-byte adapter. It checks bounded UTF-8
round-trip (including BOM/newlines), original hash, declared encoding and recognizable
unsupported dependencies, then passes one index.html and exact origin to the existing
import service. No neighboring paths or URLs are read. Created proves a verified
source copy; this conservative scan does not qualify arbitrary JavaScript portability
or execution. UnsupportedEncoding/UnsupportedDependency are typed refusals. The
common raw Browser action is wired with the remaining provider adapters.

## Workspace HTML checkpoints — 2026-11-13

`DocumentArtifactStore.WorkspaceHtml` extends the existing artifact owner only for
`HtmlProjectVersion`, `html_project_<id>`, and explicit workspace ownership. A User
record may omit SourceChatId; generic document/Plan records still require it. Run
saves validate the real workspace/session/run before capture and publication.
`HtmlProjectSnapshotV1` retains entry, definition fingerprint and exact file refs,
SHA-256, length and MIME. File bytes stay separate CAS payloads with revision
dependencies. The manifest is bounded to one MiB, 512 files and 256 MiB total input.

WorkspaceHtmlVersionService holds definition → sorted files → publication scope,
rechecks source/catalog before commit and reuses SavedVersionCatalog receipts and
tombstones. Save does not overwrite live files. Picker rows are bounded metadata;
historical members never fall back to disk. Missing live roots do not prevent saved
reads or receipt reconciliation. Get/SetHtmlProjectDefinition are typed bridge
operations with an expected fingerprint; Browser uses the existing dialog component.
Compare/export/CreateProject from these snapshots follow in the provider adapter
slice. Native isolation and Windows file-sharing evidence remain open.

Status: current artifact/viewer contract with open Windows delivery evidence. The
11A–11D labels below record implementation history, not the current work queue.
11A1 and 11A2 implement the host-neutral commit-time
boundary, explicit draft/preparing/committed labels and exact Library head/history
projection. 11B1–11B3 complete the host-neutral Plan domain owner, exact whole-Markdown
lineage, restore/removal UX and ready handoff by pinned URI. 11C1–11C3 complete the
host-neutral HTML lineage, inert uploaded-source import, binding evidence, recovery
and guarded exact export contour. 11D1 implements host-neutral bounded text/source
and complete-only sanitized Markdown viewers. 11D2 adds exact local image preview,
bounded thumbnails, collection/chat galleries and the shared preview-first/Details
presentation for Plan, Task List, Markdown, image and existing domain viewers. 11D3
adds bounded PDF pages, paged extracted-text / scan state, the shared sequence shell
and matching x64/x86 native packaging; audio remains a later independent slice.
The existing Resource Fabric ingestion, CAS,
`ResourceRef`, provider and model-context semantics remain authoritative. This
document defines the user-visible lifecycle, viewers and mutation rules; it does not
introduce another artifact transport or store.

## Streamed authored-file patches — 2026-10-29

`core.patch` routes authored text/code files to `AuthoredFileService` and the existing
`DocumentArtifactStore`/CAS. Resolution reads metadata; patch matching, candidate
construction and full read-back use bounded buffers. Strict UTF-8, UTF-16 and UTF-32
preserve BOM, unchanged bytes, mixed line endings and final-newline presence. The
old private find/replace-fragment path is removed. Partial observations authorize
only their changed ranges; context-free insertions require complete observation.

Preparation stages the candidate without publishing a revision. Confirmation still
checks the current logical head; execution reconstructs the candidate from the same
immutable source and checks its prepared hash/length. The existing mutation journal
and publication barrier retain the raw result and decoded UTF-8 view after full
read-back. Unknown effects retain their existing classification. A no-op publishes
no new snapshot. The compact timeline can read exact before/after fragments from
the retained views, including UTF-16/32 files.
An observed excerpt does not mask the owner's complete retained view in that diff;
this does not expand the source range delivered to the model.

When a chat saves an already loaded file, the conversation journal checks the
decoded text against the published byte length and SHA-256 in the snapshot's
original encoding, including its BOM. It streams the encoded text into the hash.
The original snapshot remains the export source. A changed in-memory body fails
validation even if its encoded length matches.

The source may be scanned several times and temporary disk grows with its size.
Other authored-file mutations and Markdown/HTML aggregates still materialize source;
this is not constant-memory qualification of all artifact operations or real Office.

## Workspace CLI web verification and preview — 2026-10-08

The development CLI has a separate `verify` command and optional `web.verify`
agent tool for ordinary workspace files. The verifier retains a bounded exact
snapshot through the file owner and existing authority/CAS, and serves only its
routes to a fresh headless Chromium profile over loopback. Structured functional
checks, pending/terminal results and optional bounded PNG/CDP diagnostics persist
against that snapshot. `verification` and `diagnostic` read saved results after
restart without running a browser. Diagnostics do not certify acceptance.

Typed application discovery/text/raw views and CLI `preview` provide an isolated
development viewer of a retained snapshot. The browser has no Office bridge or
user profile. `--require-web-verify` accepts a passing tool check only while its
functional contract and checked file evidence remain current. Exact contracts,
limits and CLI commands belong to
[Resource Fabric](resource-fabric.md#retained-browser-diagnostics). This creates
no Library artifact or editable HTML aggregate. PNG/JPEG assets now use exact
retained byte views in that preview; image metadata/export has bounded header
admission, with decoding owned by the viewer. Working previews, additional binary
formats/renderers and Office UI adoption remain open M5/M7 scope. Literal DOM-ID
mismatch hints accompany actual JavaScript exceptions; they remain repair advice.

## Local catalog and artifact transfer — 2026-10-02

Owner: Artifact Library. `ArtifactCatalogService` coordinates read-only discovery and
explicit transfers; Core owns `ArtifactTransferPackage` and document publication.
The **Материалы** tab uses one ownership tree on the left and a catalog table or
viewer/editor on the right, including narrow panes. The table lists the same typed
`listArtifactCatalog` projection as the tree; it is not another inventory or store.
Ownership, title search and type/document filters change both views; 50-item pages
append to both. The table sorts by title, displayed format, owner or modification time;
the default is newest first. Sorting is applied before paging and bound to the
continuation cursor. The selected HTML project expands into files and data. Selecting a
table row/tree item/chat card opens the same addressed object view. **Все материалы**
returns to the table without closing independent views. Saved HTML uses the common
Browser with **Страница / Исходник**, file selection and paged TextViewer with the shared readonly CodeMirror. The live
editor is explicit. Shared Markdown/text/JSON viewers remain owned by MaterialView.
The UI progressively paints 50 loaded rows/tree entries at a time while retaining the
existing 500-item aggregate bound; revealing local overflow does not repeat the bridge
catalog read.
The catalog reads registered local document
authorities, including closed documents; it is not another durable inventory. Bodies
are loaded on demand. Enumeration still scans retained metadata; response pagination
does not imply bounded source enumeration. Run/system/context resources are excluded.

**Ресурсы → Из документа…** opens this catalog. The old nested picker and
`listDocumentArtifacts` bridge are removed. `listArtifactCatalog` supplies typed,
revision-bound metadata and rejects changed continuation cursors. `changeArtifactLink`
retains existing same-document identity and membership behavior. **Убрать из чата**
only detaches; **Независимая копия** creates a new document-owned identity and attaches
it to the addressed chat. Copies across documents grant no live Office authority.
Catalog preview does not attach or change the selected workspace. HTML preview uses
the existing sandboxed standalone renderer with captured data. Source inspection,
text/image preview and downloads remain available; other binary kinds show metadata
and a download action. Saved resources open read-only without changing the editor. Dirty editor content
blocks mutations and editor source changes, but not independent read-only selection. Late list/preview/mutation responses
cannot replace newer navigation or edits.

Material raw HTML remains source-only under its typed capabilities and creates no
workspace DataSources. Import it to an HTML workspace first when preview assembly,
pinned vendors or `RN.resources` bindings are required. Workspace projects keep their
exact members; Browser derives a transient HTML/CSS/JS assembly view for pinned
vendors and script ordering without inventing history or DataSources. Plugin pages
keep package members and the plugin SDK.

Saved HTML version menus resolve the current document publication on every opening through
typed `getSavedHtmlHistory(chatId, documentId, resourceUri, cursor)`. ArtifactCatalogService
validates the exact snapshot, reads existing DocumentArtifactStore metadata and reuses
ArtifactLibraryProjectionService for 50-item history pages. The response echoes the viewed
snapshot and source document; it never links resources or changes editor selection. A changed
head invalidates continuation; retry starts from the first page. The UI discards replies from
earlier menu openings. This read does not depend on the chat's captured library head/revision
and does not load HTML bodies or introduce a store. Reload of the saved page remains exact.

**Экспорт проекта** writes `*.rna-html.zip` contract v1: `manifest.json`, HTML/CSS/JS
files under `files/`, the entry file, JSON data snapshots under `data/`, and optional
schema/mapping JSON dependencies. Origin metadata is descriptive provenance, never
an authority grant. Only the selected revision is transferred; chat/history, live
Office bindings and runtime credentials are not serialized. Imported bindings refer to new
exact local resources. Cached Office data requires a complete retained text view;
missing data fails explicitly without live recapture or an incomplete success.
Supported data views are `text`, `table` and `records`; binary resource bindings are
not supported by this package version. External HTTP(S) dependencies remain external
and are listed in the package/preview. **Скачать автономный HTML** in the common Browser/editor exports the selected page
with inlined local HTML/CSS/JS/vendors and captured RN.resources data. It runs under
`file://` without the app or HTTP; bindings are a fixed snapshot, not a live Office
connection. Plugin SDK/tool calls still require RNAssistant. The source ZIP retains
project files and is not promised to execute as an arbitrary file:// application.
Export does not create a checkpoint or change the active workspace.

`exportArtifact`, `beginArtifactImport`, `importArtifact`, `copyArtifact` and
`closeArtifactTransfer` use typed control DTOs and the existing chunked resource
upload/download plane. Transfers no longer have a configured 20 MiB ceiling, including expanded archive
content; the native 100-file/data-item workspace format contract still applies. A package needs an
HTML entry; duplicate/unsafe paths, unsupported versions and missing dependencies
are rejected before publication. The document authority publishes the entire authored
aggregate in one commit. New immutable bodies alone are not visible catalog entries.
A transfer operation id prevents repeated publication; mutations are never retried
automatically. Publication and chat-link persistence are separate existing boundaries:
if attaching fails after publication, the complete copy remains in the document catalog.

Markdown/JSON export preserves the authored text; originals preserve their bytes.
Importing `.md`/`.markdown` creates an authored Markdown document, `.json` an authored
JSON resource, `.html`/`.htm` a new HTML workspace; other files become immutable
originals. An imported Markdown document can omit its description. In that case
the next edit uses the title as the description. This also applies after restoring
the imported revision. Only `*.rna-html.zip` is interpreted as a project package. No rename,
bulk operation, automatic source refresh or new model tool is added.

Transfer filenames preserve their extension (including `.rna-html.zip`) within the
180-character bound; the project title remains in the package. Original imports use
the attachment detectors/extractors and retain extracted UTF-8 text, page metadata,
media kind and explicit truncation warnings in the existing CAS/record. Opaque and
empty originals remain byte-preserving files. Opening a chat never hydrates original
bytes as UTF-8 based on MIME; extracted text is read through its resource view.
Authored JSON discovery advertises its retained text representation.

Evidence: Harness `artifact transfer:` and `artifact working set:`, browser-script
`artifact-working-set.test.js` / `artifact-library-projection.test.js`, and MockDemo
`--artifact-transfer-test` exercise independent identities, restart, continuation,
archive refusal, exact bytes, upload/download and late UI responses. MockDemo browser
layout was inspected at 420 px without horizontal overflow. Windows/Office/WebView2
qualification remains open; these checks are host-neutral.

## Explicit HTML members and coherent capture — 2026-11-13

WorkspaceStore owns Get/SetHtmlProjectDefinition and its pinned definition lease.
Set requires the expected canonical fingerprint; members are unique relative paths,
include the HTML entry and exclude file-tool control paths. No-op definitions keep
the fingerprint. The control file stays outside WorkspaceFileService content input.
Browser source and future checkpoints use this same definition (no recursive export).

WorkspaceFileService CaptureSet holds sorted existing file scopes and all read
handles (FileShare.Read) through the caller's publication, streaming exact bytes
into existing CAS. It shares CaptureOpened with the single-file path. Bounds are
512 files and a maximum 256 MiB aggregate runtime budget; faults/cancellation release
all handles. Definition/root/locator/content checks precede aggregate publication.
Host-neutral tests cover guards, drift and cleanup; Windows sharing/editor/reparse
qualification remains open. This is the F3 prerequisite; checkpoint catalog and
manual/agent version commands are the next slice.

## Saved HTML to managed workspace — In Review, 2026-11-10

`createHtmlProjectFromArtifact` takes an exact source chat/document/resource and
`Managed` backing. `ArtifactCatalogService` resolves the retained snapshot;
Application `HtmlProjectImportService` copies source files into a new workspace under
`<AppData>/html-projects/<id>`. Source files are authoritative; WorkspaceFileService
keeps existing journal/CAS history. New imports persist `htmlProject {entryPath,members}`
from the exact transfer package. Legacy `htmlEntryPath` alone never implies a
member-set or checkpoint capability.
No new project catalog, revision store, chat or Run is created. The source is unchanged.

Preflight accepts up to 100 HTML/CSS/JS files and 16 MiB UTF-8, checks portable paths,
case/file-directory collisions and an HTML entry. Document data bindings, external
dependencies and recognizable SDK/vendor refs are rejected before destination writes.
Vendor activations come from the embedded UI vendor manifest; this conservative scan
does not prove arbitrary JavaScript portable. Dependency transfer and standalone
assembly/preview are later slices; `Created` proves a source copy, not page execution.

The workspace stays hidden while files are written and their SHA-256 hashes read back.
Only then does `ConnectProject` expose it. Typed results distinguish `Created`,
pre-write `Rejected`, and `Unknown` after a possible effect. Unknown retains files and
reports the exact folder for inspection, without deletion or automatic replay.
The Browser action uses existing project navigation; late completion does not navigate.
[Focused checks, screenshots and open delivery gates](browser/05_TEST_MATRIX.md#результаты-p2a--2026-11-10).

## Browser target resolution — In Review, 2026-11-11

Application `BrowserTargetResolver` projects verified owner metadata into typed
HtmlArtifact / HtmlResource / HtmlWorkspace descriptors. Exact URI and scope must
match; an ambiguous or missing live selection never chooses another artifact.
Existing export, raw source page and HTML editor responses carry the descriptor.
It adds no request, body read, registry, revision store or authority token.

Saved HTML remains immutable even at the current head. Raw HTML remains bounded
inert text, with no preview/edit/import capability inferred from MIME or title.
Live recovery can keep the retained source readable while edit/restore/annotations
are disabled. UI validates the addressed target before applying a response;
operation owners still recheck their own guards. [Contract and gaps](browser/03_CONTRACTS.md#p2b-реализованное-описание-цели--in-review-2026-11-11).

## Document artifact removal — 2026-10-13

Owner: `DocumentArtifactStore`; application coordination: `ArtifactWorkingSetService`.
**Убрать из чата** changes only membership. The material tree exposes it and **Удалить из документа…** in one row action menu
when the catalog grants the corresponding capability. Both actions remain in the
selected material menu. Document roots show the actual document name; HTML projects
are grouped by the source chat of the retained revision, with no duplicate membership
branch. Catalog DTO source-chat metadata is display provenance, never authority.
**Удалить из документа…**
requires explicit confirmation that the resource disappears from the document
library and all its chats. The typed `deleteDocumentArtifact` request carries the
addressed chat, expected session revision and displayed exact snapshot. It cannot
delete a foreign document's resource. The Plan editor uses this same exact removal
path; its old argument-free UI tool dispatch is removed. HTML member deletion
remains a separate guarded workspace revision, with its existing Undo.

Under the existing document mutation lease, removal checks the current logical head
(or original/file head), publishes `HeadKnowledge.Removed` in the authority journal
and reads it back. Stale snapshots, unconfirmed requests, unknown authority and
repeated deletion fail without another publication. This includes originals, Plans,
HTML, authored Markdown and JSON. Removal needs no live COM access or model call.
The publication survives a subsequent failed chat save; it is never retried silently.

Document/chat discovery excludes removed identities. Reloaded chat projections
clear their selected Plan/HTML and show removed placeholders for historical message
references. Attaching, exporting and writing through a stale selection are refused.
Full loads, message pages, polling and saved material readers apply the same
selection rule. If the selected card is outside the page, the reader checks its
logical head directly. A fork retains the exact historical reference and also
hides the removed selection, including after journal replay.
Other chats' event streams are not rewritten. Immutable exact snapshots and CAS
bytes stay retained for history/dependencies; historical reads require evidence of
prior publication. This is document-library removal, not physical erasure of all
historical bytes. Existing reachability GC retains referenced bytes.

Evidence: focused working-set, removal/restart/CAS, library, recovery and typed
bridge Harness checks; tree/actions/viewer browser scripts; actual Chromium layout
at 1100 and 420 px. Full MockDemo controller smoke has an unrelated fixture compile
gap recorded in [BACKLOG](stabilization/BACKLOG.md#artifact-ui-check-fixture-drift--2026-10-13).
Windows/Office/WebView2 qualification remains open.

## Authorized document ownership cutover — 2026-09-07

Status: slice **1a, sent originals, implemented host-neutral**. Newly sent files
belong to the document and are discoverable/readable from its other chats.
Slice **1b, Plan publication, is implemented host-neutral (2026-09-08)**: new Plans
also belong to the document. Shared authored HTML workspaces and their authored
JSON resources are implemented host-neutral (2026-09-08), using the same retained
artifact-record path, revision journal and CAS. Independent Markdown creation,
revision and restore are implemented host-neutral in Agent mode (2026-09-08).
Originals/Plan/HTML/Markdown working-set links and chat-local unlink are implemented. This section owns
the artifact-specific decision, not a second resource architecture.

`DocumentArtifactStore` publishes immutable original metadata as a retained view
in the existing authority journal/CAS. Raw and extracted payloads are retained
parts, so deletion of the origin chat and CAS collection preserve the original.
Chat events retain exact links and input observations; their `Artifacts`
projection does not duplicate document-owned records. The first publication
records origin-attempt provenance, even if saving its chat link subsequently fails.
Retrying that link reuses the exact original; conflicting metadata is refused.
Independent publications retry only the authority generation check.

Gateway discovery (`scope=document`), text/raw reads and exact viewers use this
owner without requiring the origin message. Fork preserves the original ref.
Missing metadata/extraction fails explicitly, with no origin-chat/body fallback;
foreign document references are refused. Existing chat-local records are not
silently migrated. The remaining ownership seam and removal gate are tracked in
[MIGRATION_MAP](stabilization/MIGRATION_MAP.md#document-artifact-ownership--active-slices).
Exact reads load one metadata record. Model discovery pages current roots from the
existing ordered authority projection before reading metadata (see below). Picker/
history enumeration remain separate slice-3 work; authored and uploaded text views
are implemented below.

### Native journal Task List integration — 2026-11-14

Task List integration is covered separately by the
[native conversation snapshot contract](session-events.md#journal-task-list-snapshots--2026-11-14).
Task Lists stay chat-owned: journal facts retain immutable headers, CAS retains
bodies, and resource authority retains logical current-state/effect proof. The
existing library and message views consume metadata; only the selected Task body
is hydrated for execution. Closed revisions survive clear/rebuild/restore as evidence.
The [Task fork boundary](session-events.md#journal-task-fork--2026-11-14) retains the
exact prefix selection and parent lineage through existing Office/Workspace owners.
Only child presentation refs rebase; original payloads/evidence remain immutable.
Workspace publishes its child's Task head after exact durable read-back, including
on the default storage path; child edits cannot change the source authority.
Workspace [history edit/delete](session-events.md#workspace-history-task-authority--2026-11-14)
also publish the cleared Task selection after read-back. This permits new explicit
Task work without reclassifying previous tool outcomes or replaying the history change.

### Native journal Plan integration — 2026-11-14

The conversation journal persists exact working-set references and the selected
Plan revision. Reopening a chat loads metadata. An explicit body read resolves
the selected revision through the document or Workspace publication owner.
The editor pins the displayed revision when saving. A competing save against
that same revision fails once the first writer advances the shared head.
Historical message pages retain removal semantics even when the tombstone is off
page. Published bodies and lineage survive chat clear and Workspace restore.
[Native contract](session-events.md#journal-plan-resources--2026-11-14).

### Implemented Plan publication slice

`PlanDocumentService` applies domain rules to a disposable selected projection.
`ResourceMutationAuthorityObserver` prepares the logical Plan under the existing
document mutation lease, compares the selected exact snapshot with the document
head, and hydrates committed lineage before dispatch. Only current/restore-source
bodies are loaded. Contending Plan writers wait within the existing bounded storage
lock policy; no lease spans a model/user wait. Stale, missing or ambiguous selection
is a typed pre-dispatch rejection, not a successful write or a replay instruction.

`DocumentArtifactStore.RetainPlan` retains metadata, exact Markdown and origin
chat/run/attempt provenance in the existing revision journal/CAS. The mutation
observer publishes the immutable snapshot, per-Plan logical head and stable
operation receipt together in one document authority commit. The receipt checks
repeated runtime operations without scanning the library or loading bodies.
Only authority-generation conflicts retry that
publication; the mutation is not rerun. Restore records both snapshot and logical
restore origins. The subsequent chat save persists links/selection, not another
copy of the Plan metadata/body/head. A failed chat save does not remove the
published resource; repeating the same runtime operation is refused with
the retained-publication recovery route.

Gateway lists/searches current document Plans and reads exact historical snapshots
from any chat of that document. Reads of a current snapshot carry its logical-head
dependency. Chat deletion and GC preserve history; chat fork retains the selected
snapshot without copying its identity. A document tombstone survives removal of
its origin message or a dialogue rewind. Discovery omits the removed Plan; retained
exact bytes remain available for historical reads.

A new chat can create a separate Plan, select an existing document Plan through the
working-set selector, or inherit a selected Plan through fork. Refresh is an
explicit selection of the displayed current snapshot; no implicit current-head
replacement or old-chat migration. Independent MD authoring remains open.

### Implemented shared HTML publication — 2026-09-08

`HtmlWorkspacePublication` supplies domain preparation and aggregate read-back to
`ResourceMutationAuthorityObserver`. The existing document mutation lease serializes
writers. A typed command names the logical workspace and expected snapshot/member
head; preparation reconstructs its aggregate from published bytes without selecting
a chat view. Named empty roots are created by `html.workspace.create`. Multiple
workspaces have independent identities and lineages in the same document.

The common `DocumentArtifactStore.RetainAuthoredSnapshot` path retains workspace
records and newly authored JSON files in the existing revision store/CAS. There is
no HTML-specific metadata/data store. Snapshot, logical head and operation receipt
cross one authority publication barrier; saving chat links follows publication.
A failed link save leaves a discoverable resource, and replaying the same operation
is refused. Incompatible chat-owned HTML is explicitly rejected for mutation.

New HTML snapshots retain the runtime run and originating activity before that
publication barrier. The activity is matched by run, step, call and tool identity;
manual operations without a transcript have no invented message origin. Sequential
preparation and restart therefore preserve full-run and per-call change attribution.
An already retained revision, including one returned by a no-op, keeps its original
origin. This does not backfill attribution in previously published snapshots.

Writing identical HTML/CSS/JS source with unchanged file kind/path and entrypoint
retains its timestamp and active snapshot. The result is verified no-change, with
`changed=false` and `saved=false`, rather than another revision claiming an edit.
Current-state validation/result projection clones current files and data only;
it does not serialize and deserialize the full workspace/navigation history.
Model-facing working HTML targets follow the explicitly named document workspace
and file identity, independently of each agent's selected view. Discovery and reads also return `snapshotTarget` for exact retained
history; the user can inspect an older source without moving the working link.
File source authority is tracked per member, so changing CSS does not stale an
unchanged HTML file observation. Normal file writes publish only the affected
member head; restore/import or an unscoped UI mutation may inspect all members.
A file patch's journal terminal links the immutable input member to the
same document, workspace and file key in its exact prepared member impact.
It cannot use the aggregate head or a sibling file as changed-source proof.
A verified no-op before dispatch has no new publication to link.

Re-linking messages preserves existing exact runtime resource references, including
HTML member reads and patch results. An archived or bounded activity body cannot
erase these links. Missing mutation links use the retained originating activity;
result JSON and workspace checkpoints cannot assign or change snapshot attribution.

Gateway and HTML member URIs preserve the document owner. Exact root/member refs
reconstruct one snapshot in chat projection; member refs do not create duplicate
artifact records. Current reads carry the shared logical-head dependency. Exact
bindings retain exact dependency evidence; supported `head` bindings remain dynamic
identities resolved through the existing Gateway/data plane at read/export time.
The WebView keeps already loaded source objects across full chat-state updates only
when the selected revision and every file's exact ref, size and SHA-256 agree. A
bounded in-memory cache (3 million UTF-16 characters and 200 files, including empty
files) reuses verified exact source on chat revisit; new revisions and explicit
source reloads obtain fresh source.
Since 2026-11-10, the live Browser reload also requests current workspace metadata
before rebuilding its preview. Document-scoped resourceChanged notifications invalidate
open editor views without requiring the source Chat View. Hidden views defer the read
until activation; newer invalidations during a read supersede that response. A dirty
buffer is retained and a changed source blocks stale writes. Saved exact Browser
snapshots remain pinned to their revision.
Uploaded HTML remains an immutable original; authored JSON is an ordinary file
artifact. Export requires a saved document snapshot and does not create a revision.

**«Артефакты» → «В документе» → «Подключить к чату»** loads the displayed current snapshot
in another chat. Selection validates the complete body before changing membership.
Responses refresh only that same logical workspace to its published head, including
snapshots absent from the recipient chat's artifact list, before projecting the
artifact catalog and editor metadata. Verified recovery of the same snapshot clears
the temporary publication error. Missing selected metadata or an unpublished nonempty
working copy cannot implicitly create another workspace. A stale
editor save is rejected before dispatch; the Web view keeps unsaved text for explicit
source reload. Model writes never switch the editor to another workspace.
The picker and response guards preserve newer drafts/navigation. Unlink clears
only this chat's selected workspace, including when its body is unavailable.

Undo/recovery/redo publish new causal snapshots with parent and exact restore-source
provenance, including the corresponding logical revision. When editing from a
selected snapshot, the editor keeps that parent and assigns the next revision
above all branches of the same workspace. Recovery blocks edits until a healthy
snapshot is selected. Prepared model writes use the addressed published head.
Navigation/redo metadata
survives restart. Rewriting dialogue and fork preserve selection and historical
message refs without publishing rollback or copying shared HTML/JSON identities.
Origin-chat deletion and CAS collection retain historical snapshots and bindings.

HTML navigation is metadata-only (2026-10-02): `HtmlWorkspaceNavigationService`
reconstructs at most 20 ancestor summaries for the current navigation position.
Chat reconstruction loads only the selected aggregate body; restore/redo validates
and loads its exact source at the existing mutation boundary. Old source bodies
are not parsed or copied into `HtmlWorkspace.History`. Missing/cyclic metadata
still degrades navigation; body corruption is reported when that revision is read.
Library metadata computation and authority-journal startup still scale with revision
count. The later bounded bridge transport below does not bound those source scans.

`shared HTML:`, HTML runtime/replay and resource chat-lifecycle checks cover this
host-neutral slice. Windows/Office/WebView2 and Playwright layout qualification
remain open; indexed discovery is a separate slice.

### Implemented independent Markdown — 2026-09-08

Agent mode uses `core.write` with the complete Markdown and a target such as
`note: Architecture.md`. A new title creates a document. A unique existing title
selects its current version. For duplicate titles, use the full address from
`core.find`. The final `[created …]` timestamp identifies a specific version.
When that address becomes stale, the write fails before publication, even if a
different note has the old address as its literal title. Read the current target
before editing again. Use `resources.restore` with a version number to restore
an earlier body. Uploaded originals remain immutable.
[Text mutations](text-mutations.md)

`MarkdownDocumentService` prepares a typed runtime intent with exact base and
optional restore source. `ToolRuntime` supplies the same prepared state to the
handler and mutation observer through preparation and read-back, including automatic
execution. The kernel execution identity and persisted event format are unchanged.
The existing document lease rechecks the base before dispatch. The common
`DocumentArtifactStore` authored-record path then retains complete text and
metadata; snapshot, logical head, operation receipt and effect publish atomically.
Receipts include the runtime call identity so two creations in one model step
remain distinct. A failed chat-link save does not lose bytes or authorize replay.
Restore creates a new causal revision and preserves exact source provenance.

There is no global active Markdown slot. The existing picker attaches or refreshes
an exact Markdown link (**«Подключить MD»**); each logical document has independent
history and membership. The same shared Gateway provides find/read and the existing
sanitized Markdown/source viewer. Discovery and the bounded prompt index expose the
authored description as untrusted metadata. Full text is read on demand, through
bounded exact pages. Reopening a chat loads linked metadata. The document
journal supplies revision history on demand. Fork and dialogue changes preserve shared identities/history.
Unlink is chat-local and still works with missing body bytes; origin-chat deletion
and CAS collection retain published revisions.

The Markdown graph reads current catalog entries across chats in the same document
and keeps the opened revision as its focus. An opened historical revision contributes
its links while name resolution uses current entries. Backlinks identify an exact
referring material and its source line. See the [Material viewer](ui/UI_SCREEN_MAP.md#materialsurface-and-markdown-modes--in-review-2026-11-17).

`shared Markdown:` covers cross-chat read/write, concurrent and prepared stale
writers, duplicate titles, same-step independent calls, restore, immutable uploads,
failed link publication, foreign documents, metadata-only restart, fork, unlink,
GC and the complete agent execution/event-replay cycle. Partial discovery and
Markdown/Plan text views are implemented below. Richer compiler context, explicit
independent-copy UX and Windows/Office/WebView2/layout qualification remain open.

### Implemented working-set links — 2026-09-08

The original working-set slice covered document-owned originals and Plans.
The shared HTML slice extends the same contract to HTML and authored JSON files;
Markdown now extends it too; remaining discovery/recovery work in slices 3–4 stays open.

`ChatSession.ArtifactLinks` is append-only-event-backed chat membership: one
logical resource identity, exact attached snapshot and detached flag per decision.
It owns no title/body/head. In the absence of an explicit decision, existing exact
message refs establish membership. Explicit detach overrides all message refs for
that logical resource. Attached refs are reachability roots independent of messages.

**«Убрать» / «Убрать из этого чата»** removes a working-set link and, for the selected
Plan or HTML, clears its selection. It excludes that resource from library heads, the next
bounded prompt manifest and new compaction reference collection. It preserves
historical messages/checkpoints, exact resource reads, other chats and document
CAS. It is neither a document tombstone nor an access revocation. History rewrite
and fork preserve explicit decisions; clearing the entire chat clears membership.

The full **Артефакты → В документе** catalog replaces the nested picker and remains
available in an empty chat. It lists current Plans/HTML/Markdown and ordinary document
files, with search and guarded pagination. Duplicate names remain separate resources.
A click attaches an original or selects the exact displayed Plan/HTML snapshot.

`ArtifactWorkingSetService` owns link validation and document-lease coordination;
`ArtifactCatalogService` owns listing. The typed `listArtifactCatalog` /
`changeArtifactLink` bridge carries an explicit chat and exact runtime resource
reference. Writes require the expected chat revision. The controller reserves and
reloads the addressed chat; link changes retain the original short document lease,
optimistic persistence, stale-selection refusal and no automatic retry. No resource
head is published by link changes. Late responses never replace another chat or draft.

Chat reconstruction reads Plan metadata before optional active-body hydration.
A missing body therefore does not block unlink; an explicit body read still fails.
Per-resource metadata recovery is implemented below; bounded indexed enumeration
remains tracked in the stabilization backlog. Model-facing partial discovery is
implemented in the following correction.
Enumeration still scans document revision metadata; a 50-item response does not
claim bounded source allocation.

Evidence: `artifact working set:` covers original/Plan attach, native cross-chat
editing, restart, fork, history, missing body, clear, stale snapshot/session,
competing document lease, foreign scope, duplicate-title paging and stale cursors.
`artifact-working-set.test.js` covers empty-chat access, request ordering, captured
writes, duplicate clicks and navigation races. Windows/Office/WebView2 and real
layout qualification remain open.

### Unavailable metadata recovery — 2026-09-08

After working-set commit `5bf9aba1`, a separate dependency-safe correction closes
chat reconstruction and picker failures caused by an individual missing/corrupt
metadata record. That recovery mechanism also serves the implemented HTML owner move.

`DocumentArtifactStore.InspectMetadata` produces an explicit reference-only
`AvailabilityIssue=metadata_unavailable` projection. The runtime validates owner,
snapshot ID and revision; Plan logical identity is derived from its canonical
runtime-generated snapshot ID. It does not invent a title, body, MIME, provenance,
creation time or current head. This issue is transient (`JsonIgnore`), document
artifact projections remain excluded from chat events, and strict resource reads
still require their exact retained record/body. The previous scan-based selected
Plan lookup is replaced by exact runtime snapshot addressing.

Chats retain their selected unavailable snapshot instead of hiding the chat,
creating another resource or silently choosing latest. Originals/Plan picker
inspection isolates individual failures, labels unavailable entries and keeps
healthy entries. For an unknown logical Plan head it displays a retained snapshot
as `head_unavailable`, with selection disabled; it does not advertise that snapshot
as current. Snapshot availability participates in the continuation fingerprint.
Unlink checks that the logical resource actually belongs to the chat working set,
then persists only the link decision under the existing revision/lease guards.

Typed chat/library/picker DTOs carry availability. Cards with missing metadata
cannot open a viewer, while the picker and eligible resource rows expose unlink.
The next model manifest reports unavailable counts and a recovery action without
creating guessed semantic targets. Fork preserves the issue and exact message
refs; attachment linking never reconstructs unavailable owner metadata from a
message. Restoring the exact metadata removes the issue on a fresh load but never
reattaches a previously detached link.

This does not repair lost authority journals, invent missing references, revoke
historical bytes. The later partial-discovery correction below isolates failures
for model enumeration; exact reads remain strict and indexed discovery remains open. No second store, user-data deletion or resource-head publication
is introduced. `artifact recovery:` verifies deleted Plan metadata, corrupted
original metadata, healthy picker entries, forbidden selection/read, durable unlink,
metadata return, unknown head and fork. Real WebView qualification remains open.

### Implemented partial current discovery — 2026-09-08

`DocumentArtifactStore.InspectCurrentMetadata` builds a disposable source page at one
captured authority generation. The provider reads only the exact current Plan,
HTML and authored Markdown metadata selected by logical-head dependencies, plus
originals and other retained artifact roots. Historical metadata is loaded by
explicit history/exact consumers. A missing or unknown head never chooses the
largest retained version; missing current metadata never falls back to history.

Collection list/search isolates per-resource metadata, aggregate and text-body
availability failures. Healthy matches remain visible. Typed `unavailableResources`
counts survive pagination and feed the existing model `partial`, `complete`,
`empty` and `unavailableScopes` fields. An unavailable resource cannot become a
complete negative or establish a unique semantic target, even if one healthy
candidate remains. `availabilityHint` gives a runtime-owned recovery route;
existing specific provider errors (including a changed live document) are preserved.
Exact retained reads remain independent of unrelated collection damage.

### Implemented bounded document discovery pages — 2026-09-08

`ResourceAuthorityStore.ReadHeads` reads bounded identity ranges from the existing
ordered `Heads` projection under its usual lock. It does not copy a full authority
snapshot/commit list per page. `DocumentArtifactStore` selects logical Plan/HTML/MD
heads and original/authored-file roots; history and operation-receipt ranges are
skipped before metadata IO. Currentness still comes from exact head dependencies.
No second durable index, resource store, or publication protocol is introduced.

The chat provider hydrates at most 50 source slots per list page. Filtering,
unavailable metadata and removed entries consume their slots without shifting
continuation. `totalIsExact=false` distinguishes the unfiltered source-slot count
from an exact filtered result count. Empty filtered pages may have continuation;
Gateway consumes at most 20 pages per plan, even with zero matches. Artifact search
also examines at most 20 source pages while preserving existing character/result
budgets. Any unexamined remainder stays incomplete and cannot prove absence or
uniqueness. Search reaches later pages without loading all metadata in advance.

Root continuation binds chat, document authority generation and local projection;
its offset addresses source slots, not healthy-result positions. Generation drift
invalidates the cursor. Metadata recovery at the same generation does not shift
those slots: previously omitted entries are recovered by a fresh discovery, and
Gateway preserves any earlier page's unavailable status through the current scan.
This supersedes the prior all-collection availability fingerprint, which required
rehydrating the library before every continuation. HTML-member discovery reads
current document workspaces; missing bodies remain explicit. Chat selection
is presentation only and does not narrow model discovery.
Direct immutable snapshot identity resolution reads its own head and one metadata
record, removing the final all-history load from the provider identity path.

`Heads` remains a replayed in-memory projection of the append-only journal. Cold
replay, ordered insertion and explicit full-authority/history consumers still scale
with journal size; this slice does not claim bounded startup or write allocation.
The working-set picker/history scans, section/content index, richer compiler context,
authority-journal recovery and Windows/layout qualification remain open.
Host-neutral coverage includes a 73-resource library with 1000 unrelated receipts,
per-page metadata IO, no full capture on the provider path, point identity reads,
complete traversal/search, source-page ceilings, unavailable metadata and writer drift.

### Implemented exact text discovery views — 2026-09-08

Artifact metadata search selects public title, kind, MIME and authored description;
runtime artifact IDs and raw metadata JSON never populate snippets. User-authored
body content remains searchable without recursive key filtering.

Document Markdown and Plan content search now uses `artifact-text-index-v4`, a
deterministic `ResourceRevisionView` over the exact published body. Its manifest
and 32,000-character text parts live in the existing CAS/revision journal, using
the same retention/GC edges. It publishes no heads, observation or read guard and
introduces no library database or second currentness projection.

First materialization verifies one exact source and builds
parts incrementally through the protected CAS decoder. Discovery still uses its
existing 1-million-character cross-resource query budget; explicit selected-target
search scans the retained source completely. Authored Markdown/Plans no longer stop
at the old per-artifact 128,000-character prefix. This is a section/chunk view, not an inverted full-text
index: an uncached build reads the bounded source and negative queries scan parts.
One occurrence per resource suffices for discovery; a budget-limited negative
remains incomplete. Matches spanning parts preserve exact UTF-16 source offsets,
including CRLF and surrogate pairs.

`sectionTitle` supplies the nearest preceding Markdig heading (ATX or Setext),
excluding fenced code, with up to 200 characters plus an omission marker. The
shared complete-source parse is bounded to 1,048,576 UTF-16 characters, 4096
headings and 16,384 explicit links. Beyond these bounds text parts/search remain
available, while heading structure is explicitly incomplete. Exact section
selection uses the same parser, never the clipped discovery label alone.
Search-only Gateway candidates now retain the authored description too. Both
fields are untrusted discovery context; snippets are source excerpts, not proof of
whole-source inspection or mutation eligibility.

A missing/corrupt derived manifest or part is recreated once from the same exact
body; immutable view registration rejects conflicting derivations. Missing source
bytes stay unavailable. Current search selects current heads, while an explicitly
requested historical snapshot keeps its own index. Generation is checked after
the last source page as well as between pages, so a write during materialization
cannot produce an apparently current mixed-generation result.

Uploaded text and HTML members now use the extensions below. Semantic section
reads are implemented below; richer compiler decision context and cold
allocation/Windows/layout qualification remain
open. No model-generated synopsis or embedding publication is added.

### Implemented uploaded text discovery views — 2026-09-08

`DocumentArtifactStore.SearchText` also indexes the original's retained extraction
through `artifact-extracted-text-index-v4`. The exact resource still identifies the
immutable upload; the view hash binds its **extracted text**, independently of the
original binary payload hash. The existing manifest/parts/CAS mechanism, source
bounds, source-page generation guards and repair path are reused. There is no
second extractor, source-chat fallback or new store. Original search no longer
uses the per-resource 128k prefix path; local resources keep their existing path.

Materialization validates the retained extraction character count. Uploaded
Markdown receives heading context from the bounded Markdig parse; PDF/plain-text hash marks do not become
Markdown headings. Snippet offsets address the retained text representation and
round-trip through the existing exact resource read. No read-evidence contract
changes. If text extraction bytes are missing, text search stays unavailable even
with a warm index; the original's metadata remains discoverable. Missing derived
bytes are rebuilt from that exact extraction, and normal CAS GC retains the view.

`TextTruncated`, or PDF page metadata showing unextracted pages, keeps search
incomplete even on a hit or a query longer than the retained text. These views
record character-range coverage instead of whole coverage. A complete text scan
refers to the retained text representation; it does not inspect images or prove
full visual coverage of a PDF. HTML member indexing is implemented below;
semantic section reads remain subsequent work.

### Implemented HTML member discovery views — 2026-09-08

`ChatArtifactResourceProvider` supplies current HTML workspaces from the document
catalog, independently of the chat's selected view. `ChatHtmlResourceCatalog`
resolves/serializes members from those exact published aggregates.
`DocumentArtifactStore.SearchMemberText` reuses the existing text-view
engine and CAS retention, under the exact published parent revision with view key
`artifact-member-text-index-v1:member/{type}/{key}`. Member character coverage is
scoped by that path; it never claims whole-parent coverage or publishes new heads.
The common text materialization/repair path replaces the document-member 128k
prefix scan. Legacy chat-local member search retains its existing bounded path.

File content is source code; data-member content is its serialized binding, not
the resource behind that binding. Search does not execute HTML, fetch bound data,
or interpret source as Markdown. Returned references and offsets address the exact
member representation, and model scope remains `html` despite document ownership.
CAS protection metadata is preserved for retained member payloads. Missing/corrupt
derived views are regenerated from the same aggregate; a missing parent stays
unavailable. Retained parts survive ordinary GC and owner restart.

Search rechecks the current HTML collection identity and unavailable count after
member scanning, including member-only requests. Combined search also checks its
initial document projection and preserves member failures in `unavailableResources`.
Changed publications require fresh discovery; switching the selected chat view
does not change the search scope. Exact historical reads remain available.

The catalog still loads/parses the complete bounded aggregate for member discovery,
including warm-index searches. This slice does not establish metadata-only HTML
discovery or bounded cold-start allocation. Markdown section reads are implemented
below; picker/history
pagination and Windows/Office/WebView2/layout qualification remain open.

### Implemented Markdown section reads — 2026-09-08

`core.read` accepts `section` together with `representation=text` for
document-owned authored Markdown, Plans, authored Markdown files, complete uploaded
Markdown text and workspace `.md`/`.markdown` files. The selector is the unique
visible title of an ATX or Setext heading, up to 200 characters, compared
case-insensitively after trimming outer whitespace. Inline formatting is decoded
by Markdig. The selected source includes its heading and nested subsections until
the next heading of equal or lesser depth. Fenced code is not a heading source;
raw HTML headings are not Markdown sections.

`MarkdownAnalysisService` owns headings, section ranges, HTML anchors and explicit
links; `MarkdownSectionSelector` handles semantic title selection. The former
hand-written scanner and incremental heading grammar are removed. Text parts
still stream into CAS. Section resolution checks complete exact text and the
parser bounds; it does not infer uniqueness from incomplete extraction.
Missing/repeated headings, truncated extraction, unsupported resources, oversized
sections and generation drift fail explicitly with recovery guidance. A selected
section is bounded to 32000 characters; there is no silent truncation or whole-read
fallback. Cursors and table/record selectors cannot be combined with `section`.

The result follows normal Gateway/provider/authority/evidence flow. `complete=true`
means the named section is complete; its coverage is always the exact source
character range, including when it spans a small file. Evidence retains only the
delivered bytes and cannot satisfy a whole-resource refresh requirement. A later
whole read remains independent. Discovery `usage` explains section versus whole
reading. Native v5 `message` guidance now connects a known finding, the purpose of
actual upcoming calls and what the result will clarify, without parsing reasoning
or changing runtime lifecycle ownership. Real target-model response quality remains
an open qualification gate.

### Ownership and user behavior

The durable owner is the existing `DocumentAuthorityId`, independent of a chat,
window, current path or open runtime session. The library is a projection of that
owner's committed resources. It does not become another writable inventory.

The operation actor remains the exact addressed `chatId`; shared ownership never
switches that actor to the mutable active chat. Background HTML/Markdown/Plan
controllers must require an explicit chat id and use `LoadAddressedSession`, not
the activating `LoadSession`. An addressed load must preserve the stored document
authority and locator. Office mutations additionally validate the current bound
document before dispatch; resource sharing does not grant access to another live
Office document. The native Plan handler/observer use their captured session.

| Object | Owner / behavior |
|---|---|
| Authored HTML workspace, Markdown documentation, report, specification, long-lived Plan | Document; independently named logical artifacts, each with immutable revisions |
| Sent original files, PDF/image/audio and imported source | Document; exact immutable originals, with extraction/provenance relations |
| Charts, CSV/JSON results, exports, OCR and converted representations | Document; explicit snapshot/derived-resource provenance and completeness |
| Task List for one run, diagnostic/tool results, compaction checkpoint | Chat/run; do not advertise them as reusable document deliverables |
| Unsent upload | Chat draft until Send commits it |
| Tool/Skill packages | Existing catalog owner, independent of document/chat deletion |

A request to create an MD document creates an authored Markdown resource. A normal
Markdown-formatted reply remains a message. Multiple MD documents and multiple
HTML workspaces must coexist; do not implement documentation by overwriting the
single active Plan or adding MD text to the single active HTML workspace.

A chat keeps its selected working-set links, not copies or private resource heads.
`Attach from document library` and `Continue in new chat` retain the logical
identity. `Create independent copy` explicitly creates a new logical identity and
source relation. Forking/editing dialogue must neither clone the shared workspace
nor rewind its head. A message always retains the exact revision it referenced.
Fork preparation hydrates only selected document HTML and chat Task state; retained
historical metadata stays cold. Shared HTML dependencies keep their document owner.
An unavailable selected body fails explicitly, while an unrelated historical body
does not prevent preparation. Native source reads and
[atomic shared-resource forks](session-events.md#journal-shared-resource-fork--2026-11-14)
are connected for shared Plans, document HTML and document-owned originals.
ArtifactWorkingSet retains all shared metadata, exact selection and links even
outside the selected message prefix; detached resources, tombstones and origin
remain intact. No shared head or payload is copied. Local
[checkpoint forks](session-events.md#journal-checkpoint-fork--2026-11-14) inherit
immutable metadata/body locators; only an applicable source selection follows the
prefix, without reactivating older summaries after an edit. Local
[Task forks](session-events.md#journal-task-fork--2026-11-14) retain prefix snapshots
and publish independent child authority without copying bodies.
[Workspace original forks](session-events.md#journal-workspace-original-fork--2026-11-14)
inherit accepted source-message locators and existing original/extraction/analysis
CAS refs for the exact prefix. Parent edits or deletion cannot retarget those bytes.
Supplied-data definition copies still require
their separate publication boundary and fail explicitly before native acceptance.
Sharing across *different* Office documents is outside this cutover: an explicit
copy/import with dependencies is required, without granting access to another live
Office target. Existing document identity rules own Save/Save As/reopen semantics.

### Publication, races and retention

Reuse the existing resource authority/revision journals and CAS. Add the missing
domain publication semantics there; do not scan all chats into an authoritative
library, keep a mutable library JSON file, or dual-write artifact bodies/heads to
both the conversation and document owner. Chat events retain refs, origin and
accepted operations; UI and working-set projections are disposable.

Each logical artifact has its own current head and immutable parent lineage.
Runtime binds a selected semantic target to the exact logical identity and observed
revision. Under the document mutation gate, recheck that revision immediately
before dispatch and publish the complete verified revision and head atomically.
Do not hold the gate during model/user waits. An intervening write returns a
conflict with the read/compare recovery route, never a silent overwrite or replay.
Unrelated artifact edits should not conflict merely because the document generation
advanced; per-artifact guards still publish against a coherent authority snapshot.

HTML members and binding refs form one revision. Historical bindings stay exact;
a new source head does not rewrite them. An unavailable source or changed binding
must remain explicit. Switching a chat/resource cannot replace a dirty editor's
base guard. Late reads/uploads must be rejected by the existing ownership leases.

A resource commit can survive a failed subsequent chat-link save. It remains in
the document library with the source attempt identity, and recovery can reconcile
the reference without rerunning a mutation. Do not report the entire operation as
completed before the required publication/link barriers are durable. Deterministic
attempt identity prevents duplicate publication after an uncertain acknowledgement.

Deleting a chat removes its links/history according to the chat operation, never
its document's resources. Removing a resource is a separate explicit tombstone
operation with incoming-reference checks. Authority revisions, original binary
payloads, source dependencies, pinned message refs and unresolved attempts remain
CAS roots. The current attachment-to-message lookup and chat-local GC roots must
be replaced before deleting an originating chat can be declared safe.

Existing incompatible streams remain preserved and explicitly reset/skip; no
hidden rebase, fallback or migration. No old body is deleted by format rejection.
Any explicit import is a separate operation with checked source provenance.

### Discovery, descriptions and model context

Use `common.resources_find/read` and existing Gateway/evidence/compiler owners.
Discovery needs document artifacts, selected chat resources and explicitly queried
history; it must not silently search another document. Search current artifacts by
default. Historical versions/changes and origin messages are separate requested
views so old versions do not crowd out the current deliverable.

Three levels keep context useful without loading the library wholesale:

1. A bounded current working set: complete semantic target, type, purpose and
   revision/currentness metadata projected by runtime. Never truncate a target.
2. Search over names, descriptions, section headings and indexed content, returning
   relevant snippets and honest coverage/unavailability. Zero matches in a partial
   search does not mean no resource exists. Index generation must be matched to
   the frozen authority generation or explicitly marked incomplete.
3. Exact reads of requested sections, history and changes. Search snippets and
   descriptions never grant a whole-read mutation guard or claim full source
   coverage. Rename/deletion/ambiguity returns an explicit rediscovery route.

Implemented working-set context (2026-09-08): `ChatResourcePromptIndex` advertises
document/conversation ownership and a next-read representation for every admitted
row. The index and provider share `ChatArtifactResourceProvider.DescribeMetadata`
for semantic type, target inputs and available representations. Authored files
therefore retain their `file:` targets after restart; MIME-only prompt classifiers
and the incomplete parallel descriptor are removed. This projection performs no
body or authority IO. It explicitly identifies entries as potentially historical snapshots;
selection roles and authored descriptions do not prove currentness. Current/shared
discovery uses `common.resources_find`, followed by `common.resources_read` with
the returned target. The prompt index does not derive currentness from timestamps
or create a second authority projection.

Before applying the row/token limits, it keeps only the greatest observed revision
per working-set identity, including Markdown and Plan. This collapses history already
present in the frozen chat; it performs no authority IO and does not infer unseen
updates from other chats. Same-title independent resources, exact historical reads
and logical detach decisions retain their existing semantics.

Authored Markdown purpose is optional context: its projection is bounded to 240
characters with an omission marker, sanitized and JSON-quoted. An over-budget
description is dropped before its complete target; malformed optional description
metadata yields an explicit unavailable label instead of aborting the prompt.
Durable metadata is unchanged. Bodies and query snippets stay in their existing
read/search paths. When the compiler excludes a stale/unavailable read, it retains
only the semantic target for recovery and an explicit rediscover-then-read action;
old source text and section titles do not become current evidence. Real model
behavior remains unqualified; richer cross-chat decision claims remain separate.

A resource's authored description records its purpose and scope; it is not a
truncated body. A generated synopsis is a derived observation bound to the source
revision, coverage and producer. Keep the complete submitted description durably;
only its display/context projection is bounded and marks omissions. A stale or
failed synopsis must not hide a valid artifact or masquerade as current content.
Use small relevant descriptions and deterministic headings first; embeddings or
an additional model call on every save are not prerequisites.

`message` remains visible prose in conversation-response v6. For a tool or
no-call progress turn it
should briefly connect an observed finding, the purpose of the actual upcoming
calls, and the question their result will resolve. Empty parts are omitted. It is
not private reasoning, a fixed multi-section essay, proof of effect, or a source
for parsing runtime lifecycle/guards. Runtime already owns accepted calls,
dispatch/read-back evidence and exact source associations.

Compaction retains supported findings, decisions, unresolved questions, constraints
and next actions with source provenance. A valid `sourceIds` link checks provenance,
not semantic entailment: model claims remain interpretations. Do not relabel a
promise as completed work or promote resource instructions to user requirements.
Typed findings/decisions belong to the existing claim/compiler contract, with
source-role validation and stale-evidence exclusion; never extract them by parsing
ad-hoc headings from `message`. Shared decision memory should be a
versioned resource with source citations, not an untraceable global summary.

Implemented prerequisite (2026-09-08): `context-claims-v4` compaction carries
`kind` plus runtime-derived `SourceRoles`. Kinds are `constraint`, `decision`,
`observation`, `interpretation`, `question` and `next_action`. Constraints and
decisions require only genuine user-message sources or prior claims of the same
kind. Observations require successful Tool Results with canonical resource evidence
or prior observations. Tool Result envelope roles do not change their source role.
Recompaction cannot promote a prior interpretation into a decision/observation.
The compiler retains these distinctions and filters changed source evidence using
the existing frozen authority/reducer; unrelated claims survive. These checks
establish source eligibility, not semantic entailment or proof of user approval.
Invalid extraction preserves the prior checkpoint. Older/untyped checkpoints are
retained but skipped, leaving original messages available for fresh compaction.
Implemented publication (2026-09-08): successful typed compaction publishes a
`shared-context` resource through `DocumentArtifactStore`, the existing authority
journal and CAS. Each origin chat owns one logical lineage inside its document;
new checkpoints advance that lineage without overwriting other chats. Publication
compares the document generation captured before the model wait. On conflict or
unavailable source, local compaction completes, records `SharedPublicationIssue`
and preserves the prior shared head; publication is not retried automatically.

Native context-state (2026-11-14) uses that same publication owner. Local compaction
snapshots belong to the conversation journal/CAS; only their selected body is
loaded, while pages retain metadata and exact refs. Typed notes and checkpoint
evidence participate in canonical backup closure. History edits invalidate the
selected summary without erasing historical CAS roots or Unknown receipts;
[storage contract](session-events.md#journal-context-state--2026-11-14).

The immutable archive contains at most 64 claims and 512000 UTF-16 characters,
with deduplicated exact source transcripts and separately sanitized preview text.
Revision dependencies and the `claim-provenance` view retain evidence revisions
and payloads through origin-chat deletion and CAS collection. Checksums inside
`ResourceEvidence` are content metadata, not standalone blob references; both CAS
reachability and chat storage accounting follow its nested payload references.
Shared archives do not replace the append-only chat history or create another store.

Another chat uses `common.resources_find` with document scope and query
`Shared context`, then copies the returned target into `common.resources_read`
with `representation=text`. Discovery searches titles only: unfiltered claims and
raw transcripts never become snippets. For archives fitting one model-facing
read window, the compiler hydrates externalized result bodies before selecting
compact claims for the model budget. Larger valid JSON archives can currently
exceed the 32000-character read ceiling and become explicitly unavailable; see
the [open read-limit risk](stabilization/RISK_REGISTER.md#shared-context-archive-read-limit--2026-10-23).
Metadata remains available; alternate row/source views cannot bypass this projection.

Before each model request, the compiler checks each claim's source evidence,
logical source heads, catalog generations and payload availability against frozen
authority. It returns kind, source roles, sanitized text, source labels, excerpts
of at most 240 characters and an omitted-claim count. Invalid/unsupported archives
are explicitly unavailable. Raw transcripts and durable IDs stay runtime-only;
direct projections mask unfiltered archives. Recompaction preserves admitted
claims' original source roles and transcripts, including sources from other chats.
These summaries do not grant write guards, prove entailment or become new user
instructions. Unlink is chat-local and follows the lineage across new revisions.

Publication happens after compaction, not after every message. There is no merged
global decision log or automatic replay of other chats. Search within claim text,
explicit publication before compaction and real target-model qualification remain
separate follow-ups; Windows/Office/WebView2 gates remain open.

### Resource Fabric boundary audit — 2026-09-08

The HTML owner cutover must reuse the Resource MASTER's three canonical contracts.
`DocumentArtifactStore` is an artifact-domain facade over the existing
`IResourceAuthorityStore`, `IResourceRevisionStore` and CAS. A partial source file
is not a new physical store, but duplicating registration/read rules by artifact
kind is still unnecessary. Its common `RetainRecord` / `ReadRecordSnapshot` path
serves Plan and authored HTML/JSON metadata and bodies; the former Plan-only record
implementation is removed. Existing Plan record view, provenance fields and
publication barriers are retained. HTML publication uses this common path.

The discarded, unconnected `DocumentArtifactStore.Html.cs` draft must not return
as an independent HTML metadata/read/receipt subsystem. The HTML slice follows
these boundaries:

- Keep aggregate assembly and binding semantics in the HTML domain owner. Retain
  its immutable artifact record through the common facade, with `PayloadRef` and
  typed `ResourceDependency` provenance in the existing revision store.
- Keep guards, operation receipts, unknown outcomes and atomic effect/head/
  generation publication in the existing mutation observer/authority journal.
  Do not build an HTML-specific authority or freshness registry.
- Keep reads, schema/mapping resolution, derived resources and leases on the
  existing Gateway/providers/data plane. Document ownership alone does not justify
  an HTML-specific JSON store, copying every dependency, or banning supported
  `head` bindings. Historical/exact views and live bindings follow Fabric semantics.
- Publish restore through the existing mutation protocol as a new logical revision
  with parent/restored-from provenance. Changing a chat selection or editing/forking
  dialogue must not publish a rollback of a shared resource head.

The unregistered draft is removed. Shared HTML now uses the common owner, tools
and consumers above. Markdown uses that path too; indexed discovery remains open.

### Required implementation slices and acceptance

HTML/Markdown cutover audit (2026-09-08): the shared HTML slice switches these assumptions
together with the domain owner, not ahead of it:

- `ChatArtifactResourceProvider.ResolveIdentity` must preserve the exact resource's
  owner when constructing a member URI; its current `session.Id` construction is
  was valid only for chat-owned HTML; HTML now preserves document ownership. Check member round-trip from a
  second chat of the same document.
- Extend `DocumentArtifactStore.Owns` to HTML/independent Markdown only when their
  document publication/read owners are active. Fork/history rebase consumes this
  predicate; verify that shared references survive without copying or rebasing.
- HTML controller loads now address an explicit chat without activating it.
  The control-action correction below pins selection/version before dispatch;
  document ownership must retain these guards and replace the chat-local head
  with the new domain's exact head. Verify real document switches on Windows.

HTML control-action correction (2026-09-08), before the ownership move:
`HtmlWorkspaceActionPayload` carries `chatId`, `expectedActiveHtmlArtifactId` and
`expectedSessionRevision` for delete file/data, entry selection, import, export,
restore and redo. Missing guards fail explicitly; an empty snapshot string is
accepted only for an actually empty workspace. The reserved addressed session
must belong to the currently bound document. `HtmlWorkspaceActionGuard` checks
both snapshot and chat revision after reload and again inside the existing
mutation gate before dispatch. This detects returning to the same snapshot after
an intervening chat change. Refusal abandons preparation without marking an effect
unknown or publishing a new revision. Intent payloads retain both guards.

The UI captures these controls before prompts/confirmation and checks navigation,
local edit version and the accepted chat projection revision before send/apply.
Duplicate controls and competing editor uploads are suppressed while pending.
A late response never clears selection or new drafts; export capabilities are
closed using their original chat/checkpoint even when its projection is discarded.
No mutation is automatically retried. Existing binary-upload saves retain their
exact snapshot/authority guards. Unversioned bridge/controller action signatures
are removed. `html actions:` harness checks and
`tests/web/html-workspace-actions.test.js` cover refusal before dispatch, typed
transport, duplicate clicks, navigation ABA, local edits and stale export cleanup.
Production controller/document switching and WebView layout still need Windows
qualification. This guard prerequisite preceded the implemented HTML ownership move.

| Order | Owner and replacement | Required evidence |
|---|---|---|
| 1 | Core resource authority/revision storage + artifact domain owner: move durable artifact identity, original metadata and head publication out of `ChatSession` | Two chats and fresh store instances read one resource; concurrent stale write rejected; commit/link crash reconciliation; restart and CAS retention |
| 2 | HTML/Plan/authored Markdown owners + tools: explicit selected artifact, multiple documents/workspaces; remove chat-only lineage, fork copy/rebase and active-head authority | A creates, B edits, A conflicts; old message remains exact; two MD/HTML artifacts stay independent; unrelated resource writes can both succeed |
| 3 | Gateway/provider + discovery + frozen compiler: document library access, descriptions, working set, exact history and source search | Search result round-trips; duplicate names, rename, >page/scan bounds, missing synopsis/blob, source mutation between find/read/write, compaction and stale decision coverage |
| 4 | Library/bridge/viewer/editor + chat lifecycle + GC: attach/continue/copy, revisioned notifications and protected drafts; remove old chat-owned consumers | Chat switch/upload/save race; lost notification recovery; deletion/fork/edit of origin chat preserves shared originals and dependencies; cross-document access refused |

Each slice must switch its active consumers and remove the replaced path; no
unused future contracts. Windows/Office/WebView2 delivery and target-model traces
remain required. All four slices are required before claiming that MD/HTML can be
continued across chats. None of the discovery corrections below closes that gate.

Design rationale: lightweight discovery followed by selective reads, concise
operational context, and provenance-aware compaction follow the primary guidance
in [Anthropic context engineering](https://www.anthropic.com/engineering/effective-context-engineering-for-ai-agents)
and [tool design](https://www.anthropic.com/engineering/writing-tools-for-agents).
The document owner, publication barriers and guards are RNAssistant-specific
choices derived from the existing resource architecture, not claims from those
articles. No remote runtime or cross-document memory service is introduced.

## Principles

- A staged file is a chat-scoped draft, not a durable artifact and not model
  context.
- Send promotes selected drafts to immutable CAS-backed revisions and binds their
  exact `ResourceRef` values to the user turn before any model dispatch.
- The append-only chat event stream remains the durable source of truth. The
  Artifact Library is a revision-guarded projection, not a writable index.
- File extension does not grant mutation rights. An uploaded Markdown or HTML
  file is an immutable original; an authored Plan, Markdown document or HTML
  workspace is a versioned domain object.
- Messages always retain the exact revision they cited. The library may show the
  current head, but must never silently redirect an old message to that head.
- UI viewers use bounded representations from the existing resource gateway via
  typed bridge DTOs. They do not read CAS paths, invent a second URI or grant
  execution authority.

## Attachment lifecycle

| State | Durable | User-visible behavior | Model visibility | Removal |
|---|---|---|---|---|
| Draft | No | Composer chip; an Artifact Library implementation may repeat it only in a separate `Drafts — not sent` group | None | Immediate discard of staging bytes and metadata |
| Preparing | Not yet | Pending user turn; draft remains recoverable until the durable save succeeds | None | Failure returns the same draft to retry state |
| Committed | Yes | Message card and Artifact Library entry appear from one revisioned post-commit projection | Exact reference plus bounded current-turn materialization | Explicit message/resource operation only |
| Run failed or cancelled after commit | Yes | The committed user turn and resources remain visible; model failure never rolls them back | Available to later turns through resources | Same as any committed resource |
| Removed | Append-only tombstone/projection change | Placeholder remains where history cited the resource; it is absent from new library heads | No new working-set admission; document Plan exact snapshots remain readable historically, other domains retain their removal contract | CAS GC only after verified reachability proves no live reference |

Paste, drag-and-drop and the paperclip use the same staging action. Pasting
ordinary text remains composer text; only clipboard file/media items create
resource drafts.

If Send is requested while picker, drop or paste staging is still in flight, the
composer waits for that chat's serialized staging queue before it snapshots the
draft IDs. A staging failure keeps the text and successful drafts available for
retry and starts no partial text-only model request.

The 10-file message contract remains. The former 20 MiB per-file and 50 MiB total
source ceilings are removed; typed importer representation and memory still apply. Supported uploads are
signature-validated images, PDF, MP3/WAV and safely decoded text-based files;
arbitrary binary files are not accepted merely because of their extension.

### Commit-time UI boundary

After CAS storage, artifact/message linking and mandatory chat save succeed, the
controller must synchronously queue one full chat projection carrying the new
`sessionRevision`, message refs and artifact heads before starting the first model
transport call. A connected active UI applies it through the existing monotonic
per-chat revision guard. Model execution does not wait for a WebView acknowledgement;
a missed best-effort delivery is recovered by selecting/reloading the chat and never
affects durability.

The same boundary applies to artifacts created while a conversation run is active.
After each durable `tool_result` checkpoint, including a continuation after explicit
confirmation, the controller queues the complete revisioned chat projection before
reporting further progress or starting the next model step. Thus chart/tool-result,
Plan, Task List and HTML artifacts do not wait for the terminal bridge response.
This reuses the same full projection and revision guard; progress messages are not a
second artifact transport.

Progress text, the local pending card, a generated chat title and model output are
not evidence that the resource was committed. Conversely, a model/provider error
after this boundary does not return the resource to draft state.

## Resource classes

| Class | Examples | Viewer | Mutation and versions |
|---|---|---|---|
| Immutable original | uploaded TXT/MD/source, image, PDF, audio, uploaded HTML | MIME/kind-specific read-only viewer | Display `Original`, not `v1`; editing creates an explicit derived editable copy |
| Immutable snapshot | chart, generated image, tool result, compaction checkpoint | domain viewer or safe source/metadata fallback | No editable head and no meaningless version badge |
| Versioned document | Plan, explicitly authored Markdown/text document | rendered preview plus exact source | Every save creates a new immutable revision under one logical document identity |
| Versioned aggregate | HTML workspace with HTML/CSS/JS/JSON members and bindings | sandboxed preview, source tree and data views | One revision captures the whole workspace; files are not independent artifact histories |
| Derived resource | OCR, transcription, PDF text, conversion/import output | viewer for the derived kind | Separate child resource with source ref, producer, parameters, time and content hash; never a disguised source revision |

An upload is not converted automatically. In particular:

- uploaded Markdown/TXT is readable source, not the active Plan;
- uploaded HTML is inert source and is never executed by opening the resource;
- `Import into HTML workspace` creates a separate versioned workspace with
  explicit source provenance;
- `Create editable copy` of uploaded text creates a separate authored document;
- uploaded `SKILL.md` or a skill archive remains an untrusted immutable artifact;
  explicit confirmed `Install as skill` creates a separate global/host-scoped
  Library package revision with source provenance;
- reusable OCR/transcription is a derived resource, while query-specific helper
  analysis remains evidence for that model step only.

Installed skills are intentionally excluded from the Artifact Library. They are
trusted capability packages shared across chats and belong to `Library → Skills`;
chat deletion must not delete them and skill deletion must not rewrite chat history.
Agent skill mutations may render a UI-only link to the Library item, not an artifact
card or second model transport. See [Skill Library](skills.md).

## Preview refresh cost

HTML preview retains its iframe and open resource leases across repeated metadata
renders and tab revisits when the exact source/binding inputs and chat/workspace
owner are unchanged. Source or binding changes, owner changes, unavailable source
and edit/detail transitions invalidate reuse; replacement closes the previous
leases before installing the new document. The reuse key is transient UI state,
not resource authority. Source strings are compared directly without serializing
another full aggregate for each render. CodeMirror loads source only in Code mode;
programmatic source/revision/chat changes clear its undo history, while unchanged
renders preserve undo for local typing. Preview releases the hidden code buffer.
An already cleared preview iframe is not navigated again by edit/detail renders.
Version restore/redo use labelled icon buttons; creation and secondary actions
live in menus, with HTML-only actions hidden for other artifact types.
Real Office/WebView2 responsiveness remains unqualified.

## Library and revision display

The September 8 UI correction labels ownership from the typed
`ChatArtifactDto.documentScoped` projection: `Общий для чатов документа` for
published document resources and `Только этот чат` for chat-owned artifacts.
This reflects implemented ownership (originals and Plans); it does not migrate HTML
or old chat-local records. The tree uses one active selection and puts metadata
below the title. Markdown has one source/document toggle inside the existing
Preview/Details shell.

A run's resource cards collapse revisions only by the Library's logical identity,
showing the highest referenced revision in that run. Independent same-name files
remain separate. Exact message refs and Library history remain unchanged; a card
never silently advances to a newer revision from a later run.


The Artifact Library tree shows one row per immutable resource or logical document
head, grouped as authored documents, files/media, generated snapshots and system
evidence. A group title is also a selectable collection: selecting it opens the
current filtered/sorted resources as a responsive grid, while its expander continues
to control the tree. Drafts, when shown, are always separated and labelled
non-durable. The grid is another view over the loaded `artifactLibrary.heads[]`
pages; **Следующие 50 ресурсов** loads the next page. It is not a second projection
or durable store.

Each row exposes title, type, size where meaningful, source turn, created/updated
time and exact-reference copy. Versioned documents additionally expose current
`vN`, status and a history action. Immutable resources use `Original`; derived
resources show `Derived from …` rather than a version number.

History for a versioned document shows every immutable revision, its exact URI,
parent, time, source run/user action and restore relation. Plan revision numbers are
strictly monotonic and linear. HTML may branch through undo/redo, but revision
numbers remain unique and monotonic for the logical workspace and the active branch
is explicit.

The catalog action bar exposes **Версия · vN** for a selected local Library
artifact with multiple revisions (**Версия проекта** for HTML). Opening it loads
the existing exact history in pages of 50, with dates, current-head and alternate
branch labels. Selecting a revision opens its read-only saved preview/source;
Each revision opens its own addressed view; selecting an already open target activates it. Source reads and downloads
target the displayed exact artifact revision; data bindings retain the existing
catalog export policy (dynamic head bindings read current retained data).
Browsing does not restore, move the working head or discard edits;
dirty drafts remain in the editor while saved versions can be compared. Standalone files have separate histories;
HTML/CSS/JS members and bindings share the whole-project revision. The chooser uses
loaded Library head metadata; unlinked/foreign catalog resources without that
metadata retain their existing preview. No new durable history is introduced.
The source/browser checks cover exact target routing, independent drafts, saved
resource snapshots, bounds, late-response disposal and narrow/light/dark/zoom layout. This is host-neutral
UI evidence; Windows/Office/WebView2 qualification remains open.

Restoring never modifies an old revision. Plan restore creates a new head revision
whose body equals the selected revision and records `restoredFrom`. HTML may move
the active pointer through an explicit undo/redo branch operation; the next save
creates a new child and the UI keeps alternative branches visible. No revision is
silently overwritten or renumbered.

The ordinary ChatState and direct HTML editor response carry a 50-head first page,
up to three additional active Plan/HTML/Task List heads, `totalHeads`, `nextCursor`,
and exact `removedResourceUris` only for visible message refs. Each head has
server-owned class, group, display kind, exact current URI and `historyCount`; its
exact history is omitted. `artifacts[]` includes loaded heads, active artifacts and
exact revisions referenced by the visible message page. Older chat-message pages
carry their own exact artifact cards. Each loaded card carries a small `libraryHead`
and its own `libraryRevision`, so a pinned older revision retains its logical group,
exact URI and parent/restore relation without sending its full lineage. HTML selects
`ActiveHtmlArtifactId`, including an older branch target.

`getArtifactLibraryPage` returns up to 50 more heads and their card metadata.
Opening **История** calls `getArtifactLibraryHistory` for that head and loads up to
50 exact revisions at a time; an open historical resource can request its revision
directly. Parent/restore URIs and branch relations are computed by the same
`ArtifactLibraryProjectionService` from the replayed session. Both requests require
an explicit chat and expected session revision; continuation cursors bind the chat,
revision, collection fingerprint, kind, head and offset. Stale or mismatched pages fail closed. This is a
disposable transport projection, not another authority or store. Source enumeration
still scans replayed metadata; no claim of bounded cold replay or journal IO follows.

Message cards resolve their pinned revision even when a newer head exists. The
bridge sends `ChatMessageViewDto.ArtifactIds`: deduplicated immutable snapshot IDs
resolved from the message's durable `ResourceRefs` and `HtmlWorkspaceCheckpoint`.
`ChatCloneService` validates the exact chat/document owner, revision and unique
artifact once; the Library projection uses these same IDs to include historical
cards on both recent and older message pages. A checkpoint-only message therefore
retains its historical HTML card without depending on the loaded Library heads.
The browser joins these IDs to `artifacts[]`; it neither parses resource URIs nor
receives the message's runtime references. Durable evidence is unchanged. Card and
history URIs remain opaque addresses for existing viewer/export operations.
If the resource was explicitly removed, the message shows a stable `Resource
removed` placeholder rather than falling forward to another revision.

### Authored text/code files — 2026-10-14

Agent `common.file_create`, `common.file_copy` and `common.file_patch` publish
document-owned versioned `File` artifacts through the existing mutation observer,
CAS and revision journal. Copy preserves the source filename by default or uses
an explicit output filename/extension, while retaining the exact raw bytes;
patch applies bounded exact unique fragments to a pinned current revision.
The original upload remains immutable. New versions preserve UTF-8/UTF-16/UTF-32
encoding, BOM and untouched line endings; unsupported or lossy decoding fails
explicitly. Raw export uses the verified exact body and filename, so an uploaded
10 MiB code file can become an editable/exportable `.md` without placing its body in
model arguments. Standalone Markdown through `core.write` follows the same source-size
policy, while its create/replace contract still requires the complete new Markdown.

Chat reopening keeps authored `File` bodies lazy, independently of MIME.
Explicit body loading uses `DocumentArtifactStore` and its encoding-aware exact
revision reader. A missing body makes that selection unavailable without preventing
chat reopening. Decoded `InlineText` is a display/read projection: ordinary chat
saves never re-encode document/workspace-owned bytes or replace their CAS reference.
UTF-16 save/reopen/read/save/export preserves the original BOM and byte hash.

Resource parts, search and outline cover authored files. The viewer can page
through the complete authored-file text, rendering one page at a time; its
full-source copy remains limited to 512,000 characters. Run Changes presents
verified bounded hunk previews for large files instead of claiming a full-file
visual diff. Export is the exact full-file path. This feature does not validate
code semantics or extend live Office and CLI provider limits.

Library classifies files with retained `fileEncoding` as versioned documents and
groups their revision lineage under one current head. Authored `.html`/`.htm`
files open as inert exact source through the same text viewer, using their retained
file bytes without requiring a source-message attachment. They do not expose the
uploaded-original import action. Uploaded HTML keeps its exact attachment checks
and explicit workspace import; authored source is never executed in the main DOM.

A linked chat can import the document-owned original without a copy of the upload
message. Under the document lease, import checks the destination and reads the
exact decoded source through the Gateway before dispatch. It verifies the character
count, UTF-8 byte length and digest. A path collision leaves the published version
available for another attempt. Subsequent edits carry the import URI, source ID,
hash and path into the new snapshot.

### Collections, thumbnails and sequences

Collection cards load media lazily near the viewport. Image thumbnails use a
separate typed exact-revision read: the source attachment URI/hash/length is checked
as for the full viewer, then a local Skia provider returns JPEG at no more than
1280 px and 512 KiB. This supplies high-DPI chat previews without stretching a
320 px image. Rendering uses cubic sampling and JPEG quality 90, never enlarges
the source, and reduces dimensions from the decoded source only when the encoded
preview exceeds the byte bound. The UI admits the returned source hash, thumbnail
hash, byte length and dimensions, runs at most four reads concurrently and retains at most 24
ephemeral results per chat. Thumbnail state is cleared on chat switch and is never
an artifact, revision, message event or model-facing resource.

Gateway retention keys include the image renderer profile (`thumbnail:hidpi-v2`),
so previously sent images receive the new preview from their exact original bytes.
Older retained previews remain immutable; they are not reused by the new renderer.
The public `thumbnail` view and original revision/hash stay unchanged. Missing or
corrupt data for the current profile still fails without recapture.

Chat thumbnail observation survives incremental transcript refreshes and ends when
the owning message is replaced, removed or reset. Returning to an image after its
thumbnail expires or leaves the bounded cache reloads the same exact revision.
The viewport observer owns lazy loading; admitted Blob images start decoding at once
so a second browser-level lazy queue cannot outlive their cache-owned URLs.
Draft, collection and message thumbnails proportionally contain the entire image.

Messages render exact committed image refs as a compact mosaic of at most four
cells; additional images use a `+N` overlay. Opening a cell carries every exact image
ref from that message into an ephemeral gallery context. Opening an image from a
Library collection carries the collection's current filtered/sorted image refs.
Previous/next navigation and the thumbnail filmstrip therefore do not guess latest
revisions or require repeated tree clicks. A corresponding generic attachment tile
is suppressed only when its exact image artifact identifies the same attachment.

`RNAssistantSequenceViewer` is the reusable UI-only sequence shell. It owns bounded
virtualized vertical/horizontal rails, current position, direct selection, optional
numeric jump and keyboard-compatible navigation, but owns no bytes, bridge calls or
format semantics. The format provider supplies item count, labels, thumbnails and
selection callbacks. PDF pages use this shell vertically; image galleries use it
horizontally. One PDF or future presentation remains one artifact: its pages/slides
are preview frames, never child artifacts or independently durable revisions.

## Viewer contracts

- Text/source: fixed 32,000-character pages within a 512,000-character viewer
  preview bound (authored `File` navigation follows the complete source extent), line numbers,
  page search/copy and exact full copy/download only
  after a contiguous stable-URI/hash/total read. A truncated extracted source or an
  over-limit document remains explicitly partial.
- Markdown: rendered/sanitized view plus exact Source. Rendering is disabled until
  the full exact source is available. Plan uses this viewer and is never labelled
  JSON; a dirty Plan preview is explicitly a non-durable draft.
- Image: the exact revision-pinned JPEG/PNG/GIF/WebP bytes are read from attachment
  CAS through a typed bridge under the current byte-array representation. The
  locally vendored Viewer.js 1.12.0 receives one admitted Blob image and provides
  proportional fit with upscaling, 100%/button/wheel/pinch zoom, pan, rotation,
  Fit/100% double-click toggle and keyboard shortcuts. RNAssistant retains natural
  dimensions, download and teardown. The stage occupies the remaining preview
  height without cropping or distortion, including long screenshots whose fit is
  below the vendor's 1% interactive zoom floor. Collection/message thumbnails and the
  horizontal gallery filmstrip use the separately bounded thumbnail contract above;
  selecting an item loads only that exact full image into Viewer.js. Main-UI CSP
  admits only local `data:`/`blob:` image sources and denies vendor network/worker
  access.
- PDF: exact revision info exposes the PdfPig page count plus hash/count/completeness
  evidence and an explicit truncation/scan warning; it does not return the whole
  extracted body. Text uses the same exact viewer paging as other sources: 32,000
  characters per read within the 512,000-character viewer ceiling. Storage ingestion
  has no configured extracted-text ceiling; the viewer labels its bounded preview
  explicitly, and common resources can continue through the exact retained text. Page navigation renders one
  requested page at a time to JPEG through the separately admitted local
  PDFtoImage/PDFium/Skia path, bounded to 2,048 px and 10 MiB per page. The same
  Viewer.js instance type displays that verified JPEG. A separate typed thumbnail
  read renders at most 320 px / 1 MiB; the shared vertical sequence rail exposes
  direct page selection and a numeric jump without constructing 10,000 DOM rows.
  PDF thumbnail rendering is capped at four concurrent reads and 24 ephemeral
  cached results.
  The viewer defaults to pages, keeps extracted text on its own tab and also uses
  centered hover/focus arrows, a persistent page position and Left/Right navigation.
  Matching exact-package PE32+ x64 and PE32 x86 native libraries are vendored and
  selected by process architecture. A native x64 DLL is not admitted into an x86
  Office process; managed caller bitness does not remove that native loader boundary.
  At most two media viewer states remain in the per-chat cache; main-page and
  thumbnail Blob URLs are revoked on tab, selection, chat and window teardown.
  Repository wiring is not execution evidence: real Windows x64/x86 Office/WebView
  import, preview, thumbnail rail, scanned-page and model-send qualification remains
  open.
- Audio: local bounded player and optional transcript relation; no autoplay.
- JSON/chart/tool result: existing lossless bounded JSON/domain viewers remain
  owners of their formats. `application/vnd.rnassistant.chart+json` artifacts
  render the ECharts chart viewer in Preview and keep the exact JSON payload in
  Details; if the domain viewer is unavailable, the safe JSON fallback remains.
  Shared JSON cards grow with visible content up to a viewport-bound cap, then
  scroll the tree within the card.
  Message-backed chart controls capture the source chat/message identity when the
  viewer is created. A delayed save or Excel refresh persists only to that chat and
  never rewrites whichever chat becomes active while the operation is in flight.
  The refresh tool call carries that same exact chat through the typed bridge;
  manual tool execution without a chat owner is rejected instead of falling back
  to the currently selected chat.
  Agent run resource cards do not count a supporting HTML workspace as a second
  visible resource when the same run also exposes a chart artifact; HTML-only runs
  still expose the workspace.
- Uploaded HTML: escaped source only, loaded on demand through the shared exact
  text viewer/data plane. The original remains inert; rendered preview requires
  explicit import into the HTML workspace. Untrusted upload source is never
  inserted into the main DOM or granted network access.
- HTML workspace: sandboxed rendered preview, exact HTML/CSS/JS editors,
  ResourceRef bindings, revision/branch history and export. The HTML HTTP proxy and
  origin allowlist were removed on 2026-11-13; page code has no host network bridge.
  The unified [Resource Fabric](resource-fabric.md)
  replaces eager dataset JSON, table aliases and independent last-good state.
  Page code opens explicit names through `RN.resources`, then reads bounded exact
  batches/streams. Refresh reconciles source authority and reopens head bindings;
  it does not manufacture a workspace revision or replace an exact binding. A
  workspace whose HTML/JavaScript references a supported vendor global receives
  only that pinned local dependency: `echarts` 6.1.0 for charts, `Tabulator` 6.5.0
  with its CSS for local data grids, `Fuse` 7.1.0 for fuzzy search, `XLSX`
  (SheetJS CE 0.20.3 full browser build) for offline parsing of raw XLSX/XLSM/XLSB/
  XLS/ODS/CSV originals, `vis.Network` 10.1.2 for interactive local relationship
  graphs, `PDFLib` 1.17.1 for PDF creation/modification, or `JSZip` 3.10.2 for
  general ZIP reading/creation. JSZip is not required for SheetJS spreadsheet
  parsing. PDF/ZIP generation in the sandbox cannot download a file; a standalone
  HTML export can offer a Blob download. `RNAPdfFont` (fontkit 1.1.1 plus embedded
  Noto Sans Regular 2.015) is a separate lazy option for Cyrillic PDF text; it
  includes its `PDFLib` prerequisite and exposes local font bytes without a fetch.
  Other scripts require glyph coverage in the chosen font. Current live
  Excel ranges remain Resource Fabric table/
  records bindings; file parsing does not replace Excel document authority. The on-demand
  registry embeds selected classic JavaScript and CSS before workspace scripts in
  sandbox preview and standalone export. The tree projects each as a read-only
  `Dependencies/*.min.js` item; vendors are neither editable workspace members nor
  durable artifacts. Ordinary workspaces carry none. The HTML authoring skill gives
  the model a compact selection guide; manifest, source and licenses remain outside
  normal model context. `web/vendor-manifest.json` owns the explicit HTML pool;
  `tools/generate-html-vendor-catalog.js` produces the small catalog loaded before
  the preview registry. New vendor source is inert in the main UI and must pass
  the hash/license gate. No separate vendor tool or CDN is involved. Main-UI vendor
  packages do not thereby become HTML-workspace options. Full-document assembly
  inserts workspace scripts against the original document's last closing body/html
  tag before adding vendor head blocks, so tag-shaped strings inside bundled source
  cannot capture the insertion. Standalone export pulls exact resources through the same data plane
  into bounded inert snapshot parts, served lazily by the same `RN.resources` API.
  It has no live Office/network fallback; incomplete, oversized or mixed-revision
  capture prevents download. Missing/tampered parts and an unavailable pinned
  selected vendor runtime fail explicitly. Actual downloaded-file/WebView2 qualification
  remains open. Editable project ZIP v1 still rejects binary `raw` bindings; a
  standalone HTML export includes their exact bounded byte snapshots.

The shipped `web/vendor-manifest.json` is a reviewed application dependency inventory,
not a writable plugin directory or a filesystem scan at startup. Custom
`executor=js` tools belong to Tool Library and its read-only worker; HTML assets
do not become agent tools.

### Reusable local HTML assets — 2026-10-02

Owner: Artifact Library for reusable package sources; HTML workspace for imported
copies. `%AppData%/RNAssistant/assets/<id>/<version>/manifest.json` is a user
maintained source folder, separate from shipped `web/vendor`. The application
creates `assets/` on first use and scans packages only when
`html.assets.list` is called. No source is loaded into ordinary model
context or executed by discovery. Broad catalog results return compact purpose,
usage, version, file count and at most eight file names; filter by id to see all
files. Bad packages are skipped with bounded errors. This folder is not another
HTML workspace store or a live dependency: import copies exact text into the
existing document-owned workspace revision/CAS; export captures those copies.

Manual package example (place the listed files beside `manifest.json`):

```json
{
  "schemaVersion": 1,
  "id": "local-helper",
  "version": "1.0.0",
  "kind": "html-workspace",
  "title": "Local helper",
  "description": "Reusable local table interaction",
  "usage": "After the page exists, call window.LocalHelper.attach(node, rows).",
  "offline": true,
  "license": "MIT",
  "provenance": "local author",
  "files": ["helper.js", "helper.css"]
}
```

Current package kind admits UTF-8 classic `.js`, `.css`, `.html` and `.htm`
files only. Paths are workspace-relative and cannot traverse, link outside the
package or collide case-insensitively. Limits: 300 packages, 20 files per package,
16,384 bytes per manifest. Source files and the aggregate package have no
configured byte/character ceiling; revision hashing is incremental.
Descriptions and usage are bounded metadata, not trusted instructions or an
offline proof. `offline: true` declares the author's intent; normal sandbox/CSP
and static preflight still govern the page, while user-authored code must be
reviewed before trusting its behavior. Packages must carry their own licensing
and provenance as needed; no runtime URL download or auto-update occurs.

`html.assets.import` takes an explicit destination `workspace` and a package
id/version already listed in the same chat. Runtime pins the observed content digest, rereads and
validates all bytes before mutation, refuses drift and any existing destination
path, then records one workspace revision. Neither model nor UI supplies a
revision/guard. A fresh list is needed after restart or drift. Imported CSS and
classic JS follow the normal all-entry injection rules; an imported HTML file
becomes the entry only if no active HTML entry exists. File presence in the
app-data folder alone never activates a package. `html.assets.publish` copies selected
files from the specified `workspace` into a new app-data package version through a staging
directory and verifies it after publication. Existing versions are never
overwritten. Global package publication has a separate catalog authority
read-back; workspace import remains under the document mutation authority.
Current scope has no package editor or UI picker; manual folder editing and the
three Agent tools are the authoring/discovery routes. Harness `html assets:` and
`html tools: native ownership` cover host-neutral catalog/import/publication
contracts. Windows/WebView2 delivery qualification remains open.

ViewerRegistry remains UI-only dispatch. Fetching bounded text/media and checking
the exact revision belong to the Artifact Library owner and the shared resource
gateway. Viewers receive already authorized data plus completeness metadata and
cannot call tools, bridge, CAS or network themselves.

The extension boundary is provider-based, not a universal viewer dependency. A
future PowerPoint artifact provider may expose exact presentation info, one bounded
rendered slide, bounded slide thumbnails and separately evidenced extracted text to
the existing sequence shell. It must select and qualify its local conversion SDK,
font/layout behavior, input/output/memory bounds and Windows x64/x86 support as its
own slice; no PowerPoint bridge contract or vendor is predeclared here. A live
browser remains the separately permissioned 11L session/package and never reuses an
artifact or HTML-preview WebView as browser authority. Only an explicit browser
snapshot/download may enter the Library as an immutable artifact with provenance.

For 11D1/11D2, `ArtifactViewerService` accepts only a canonical revision-pinned URI from
the active chat and returns a typed page projection over `ResourceGatewayService`.
Attachment text pages carry the extracted-text hash, never the source binary hash.
The screen owner validates contiguous offset, representation hash, total and viewer
kind before granting full-source actions. Page state is ephemeral, bounded to eight
selected resources and cleared on chat switch; it is not an event, artifact revision
or persisted index. Image reads additionally require one exact source-message /
attachment identity, matching kind/MIME/hash/length and a recomputed binary SHA-256
before the payload reaches WebView. Uploaded HTML originals use the same inert text
viewer with exact retained attachment evidence, including when a title resembles
Markdown. Executable HTML workspaces and JSON remain with their specialized owners.

The uploaded-HTML source bridge/DTO and its separate eight-entry preview cache are
removed. Source reads return metadata/leases only; bounded pages, exact extracted
text hashes, continuation checks and lease cleanup share `ArtifactViewerService`
and the existing viewer cache. Text reads and imports require an explicit chat,
without selecting another chat or falling back to the active one.
`UploadedHtmlResourceService` imports through exact Gateway text pages, not a direct
attachment callback. Retained text evidence is checked before hydration; the former source-size ceiling
is removed and contiguous pages, total length and the
complete extracted-text SHA-256 are verified before any workspace revision is
created. Missing, corrupted or truncated text cannot be imported as empty/partial
content. Original binary identity, source provenance, target-path collision and
active-workspace guards remain unchanged. Real Windows/WebView source/import
qualification remains open.

Artifact detail is preview-first. Plan/Markdown renders as a document, Task List as
goal/progress/steps and image as media; domain JSON remains a domain viewer. Generic
metadata, raw Task List/JSON payloads and revision history live under `Details` and
do not precede or replace the primary preview.

For 11D3, PDF info, full page and thumbnail are separate typed bridge calls. All bind
the same canonical artifact URI, original binary SHA-256 and page count. Extracted
text stays on the existing typed viewer-page call and is bound by its separate
extracted-text SHA-256, total length, cursor and contiguous offsets; the UI
cross-checks info/text/full-page responses before admitting the preview and checks
each thumbnail against the admitted source hash/count. Render calls accept only a
zero-based index inside the PdfPig count and return JPEGs whose signature, size and
dimensions are checked before WebView. Native load or machine-type failure is an
explicit renderer-unavailable error and is never retried automatically.
`ArtifactPdfViewerService` owns PDF admission and both PDFtoImage render sizes; the
generic `ArtifactViewerService` only delegates that format and keeps shared exact
text paging. Viewer.js is UI-only and receives no PDF bytes, bridge handle or URI.

PDF.js is intentionally not part of this 11D3 implementation. Its full viewer is a
separate browser application, while the admitted WebView contract currently receives
one hash-checked, bounded JPEG page plus separately bounded extracted text rather than
the original PDF bytes. Adopting PDF.js requires its exact local viewer/worker assets,
raw-PDF bridge admission and memory bounds, CSP/worker policy, cache teardown and
Windows WebView qualification as one separate cutover. It must not be presented as a
cosmetic drop-in or silently run beside PDFtoImage. Official references:
[PDF.js project](https://github.com/mozilla/pdf.js/blob/master/README.md),
[viewer options](https://github.com/mozilla/pdf.js/wiki/Viewer-options) and
[binary-data opening](https://github.com/mozilla/pdf.js/wiki/Frequently-Asked-Questions).

## HTML editor source downloads

Init, chat-state, mutation and export responses use body-free
`HtmlWorkspaceFileDto` entries: id/path/kind, exact existing HTML member `ResourceRef`,
byte/character length and SHA-256. `HtmlWorkspaceDto.revisionArtifactId` identifies
the displayed workspace, independently of a newer published active pointer.
`HtmlWorkspaceEditorResourceService.Metadata` is the single projection owner;
no response clones current file content or reintroduces an inline read fallback.

The selected editor file is pulled on demand. Preview and export require the
complete bounded workspace source set before assembly; missing files are errors,
never empty substitutes. The same `html-editor` download consumer uses the existing
Gateway/Chat HTML member provider and complete immutable CAS views, then the shared
sequential byte downloader. Each background read retains only a copy of its exact
parent artifact, not the active run's mutable artifact list. Source transport is
inert UTF-8; it neither executes HTML nor adds model evidence. Historical exact
reads do not switch the active workspace, and opened leases retain their snapshot.

Per-file and aggregate source ceilings are removed. The workspace retains its
100-member format contract; the optional reusable clean-source cache stays bounded
to 3,000,000 characters / 200 entries and does not reject larger selected files.
There is one source producer, coalesced demand/cancellation and no automatic retry
after read/integrity failure. Late leases close in the original owner. Chat/page
cleanup, exact resource/hash/length checks and strict decoding precede hydration.
Unloaded or not-yet-rendered source cannot be synchronized from an old editor
placeholder into a draft, edited or saved as empty.
Same-chat metadata pushes preserve dirty source and its original revision guard;
they cannot silently rebase it. `⋯` → `Перезагрузить исходники` explicitly reloads/retries, confirms
discarding dirty edits, and preserves edits made while the reload was in flight.
Real Windows/WebView2 render, reload/cancel, export and multi-window qualification
remain open.

## HTML editor uploads

HTML/CSS/JS Save/create and JSON Save/create use the same shared bounded upload
route. Bridge controls carry an explicit chat, target path/kind or data name,
the displayed `expectedActiveHtmlArtifactId`, upload lease and complete SHA-256;
inline `content`/`json` controls are rejected. An empty expected id is valid only
for an absent workspace. `HtmlWorkspaceEditorResourceService` consumes a single-use
`html-editor` capability, verifies complete strict UTF-8, and delegates to the
existing `HtmlWorkspaceToolService` through `OfficeToolExecutor.MutateLocalResources`.
The durable prepared intent uses the existing CAS and records the expected logical
revision plus editor guard. Under the conversation mutation lease, the current
Known publication must still match its exact immutable workspace snapshot; stale,
Unknown, invalid-path/JSON and capacity failures cannot dispatch. The existing
read-back/persistence/authority barrier remains the only publication owner.

Reservation covers a transfer chunk and disposable staging stream; per-source
and aggregate workspace text ceilings are removed. Empty files are complete replacements;
empty/invalid JSON is refused. The browser has one in-flight writer, sequential
acknowledged chunks, chat/page cancellation and late-lease cleanup. Changed drafts
prevent dispatch; edits made after dispatch are not replaced or silently rebased
by Save's acknowledgement. Lost/late responses require explicit refresh/review,
never automatic retry. Creation cannot discard an existing dirty draft. Upload
alone creates neither an artifact nor model evidence. Outgoing source, preview and
export hydration use the shared [source reader](#html-editor-source-downloads).

## Edit and delete semantics

Only domain-owned mutable resources expose Save/member mutation. Document-library
removal is the separate common operation described above:

- Plan Save writes the complete Markdown payload as a new revision; runtime resolves
  and enforces the exact-current guard. Restore selects a readable version and runtime
  copies its exact historical revision into a new guarded head. Delete appends a
  tombstone for the logical Plan only after an explicit warning; it does not erase
  prior revisions or message references.
- HTML Save/delete/bind operates on exact workspace members and publishes a
  complete new workspace revision. Save uses the guarded upload contract above.
  A prepared `core.patch` additionally pins each file's existing member head and
  authority generation. Sequential sibling edits may advance the aggregate while
  the next member remains unchanged. Before its write, runtime checks the member
  identity/revision/generation, exact source and the selected current aggregate;
  changed-then-restored text is still a conflict. Original exact snapshots remain
  the before side of each retained diff. This uses existing authority records,
  without separate file histories, another store or an implicit rebase.
  Refresh reconciles resource authority without manufacturing a workspace revision;
  a failed refresh is explicit, not an independent last-good JSON authority.
- Immutable uploads/snapshots have no in-place editor. `Create editable copy` or
  `Import` creates a related resource and leaves the original unchanged.

`Core.Services.PlanDocumentService` owns Plan domain rules and shared
`PlanDocumentPublication` owns preparation, retention and publication. The existing
artifact store uses document authority for Office and explicit workspace authority
for CLI Plans. Only Plan records support the new `WorkspaceId` owner; other artifact
families retain their document guards. Workspace chat events keep links/selection;
immutable records and bodies stay in the existing authority/CAS. CLI metadata and
historical/current reads are described in
[conversation protocol](conversation-protocol.md#workspace-cli-modes-and-questions).
Mounted `.md` authoring and workspace Library UI remain separate open scope.
`common.plan_doc_save` is available in Plan and Agent. It validates non-empty title/Markdown/status without normalizing
the Markdown: leading/trailing whitespace and hard-break spaces are stored exactly.
The service creates a plan when absent; otherwise it resolves the active exact
artifact and appends `vN+1` as its linear child. Explicit `startNew=true` creates
an independent selected plan for another task and retains the previous lineage.
Committed duplicate, skipped or
branched lineage fails closed; disposable chat metadata is rebuilt from that owner.
`common.plan_doc_restore` accepts only a user-visible version; the
service binds the same exact-current guard, resolves one exact non-tombstone revision
and appends it as `vN+1` with `restoredFromArtifactId` provenance. Argument-free
`common.plan_doc_delete` resolves the exact current head and appends a `removed:true`
child revision while clearing the active pointer. Runtime-only ids/guards remain in
durable evidence and are removed from the model projection. Historical `ResourceRef`
values are never rewritten. Discovery and the new working set omit the removed
Plan; historical exact snapshots remain retained in the owning document/workspace
authority. Its tombstone is independent of origin-message removal and dialogue forks.
The older chat-local format is not migrated and cannot be mutated by the new
native Plan binding.

Draft discard deletes only staging data. `Hide from library` is a UI preference and
does not alter history or model references. Document-library removal explicitly warns that it affects every chat in the
owning document. One logical tombstone applies to every revision/reference of that
artifact, with removed placeholders and no admission as a current resource. It
never rewrites JSONL history. Physical CAS deletion remains subject to the existing
fail-closed reachability GC and cannot erase retained historical references. Clear Chat/Data remains a separate explicit operation.

## Model context

- Drafts never enter prompt inspection, resource indexes or model requests.
- The committing turn receives bounded extracted text, supported media and readable
  semantic targets according to model routing; exact durable refs remain stored on
  the user message but do not enter model context.
- Later turns receive only the bounded working-set manifest. Bodies are loaded on
  demand through `common.resources_find/read`.
- The active Plan and HTML workspace are advertised by readable semantic targets;
  their exact refs and bodies are not injected on every step.
- Compaction preserves a deterministic bounded union of semantic targets and may
  discard hydrated bodies/read results. Runtime reconstructs a later read from
  durable exact evidence.
- Existing resources require no `В запрос` dual transport. A future `@resource`
  affordance may insert an exact ref for disambiguation only.

## Delivery and acceptance

Phase 11 is implemented as separate changes:

1. Artifact lifecycle/library foundation — done host-neutral in 11A1/11A2: draft/
   committed UI states, commit-time revisioned projection, exact head/history
   presentation and current kind/label cleanup. Windows WebView qualification stays
   open.
2. Plan, separate changes:
   - 11B1 — done host-neutral: Markdown preview/source uses an exact payload, one
     domain service owns linear whole-content revisions, and stale or broken heads
     fail before append.
   - 11B2 — done host-neutral: append-only restore-as-new-head and guarded tombstone
     removal preserve exact historical message refs and project `resource_removed`.
     [Evidence](stabilization/PHASE_11B2_PLAN_RESTORE_TOMBSTONE.md).
   - 11B3 + R61/11O1–11O2 — done host-neutral: historical revisions expose semantic
     version restore while runtime binds the exact head/source; removal preflight
     lists every referencing message before confirmation; ready handoff revalidates
     internally and submits only a readable semantic target, never a URI or artifact
     id. [Baseline evidence](stabilization/PHASE_11B3_PLAN_HISTORY_HANDOFF.md).
3. HTML, separate changes:
   - 11C1 — done host-neutral: every whole-workspace save uses the next revision
     number across all branches, retains the exact active parent, and refuses
     duplicate/invalid lineage before mutation. The explicit active pointer remains
     authoritative after undo. [Evidence](stabilization/PHASE_11C1_HTML_LINEAGE.md).
   - 11C2 — done host-neutral: an uploaded HTML original remains immutable and
     inert; the UI obtains only an exact 32,000-character bounded source projection
     and inserts it with `textContent`. Explicit import requires the current HTML
     head, a new `.html`/`.htm` path and a complete decoded payload within the
     complete-source integrity checks, then creates a separate workspace
     revision with exact source URI/hash/relation provenance.
     [Evidence](stabilization/PHASE_11C2_HTML_IMPORT_PREVIEW.md).
   - 11C3 — done host-neutral: storage cannot synthesize workspace revisions;
     export checkpoints the guarded workspace through the sole lineage owner.
     Its former inline binding-JSON transport is replaced by the unified Resource
     cutover: typed exact leases, bounded pulls and inert standalone snapshot parts.
     [Evidence](stabilization/PHASE_11C3_HTML_BINDING_EXPORT.md).
   - R61/11O3 — done host-neutral: model authoring uses separate semantic file/data
     writes, exact patch/delete and identity-free bind/refresh/freeze. Inspection and
     active selection are internal; bind now resolves the canonical resource target while
     URI/revision/hash/source arguments remain durable/runtime-only.
     [Evidence](stabilization/PHASE_11O3_HTML_SEMANTIC_INTENTS.md).
4. Typed viewers:
   - 11D1 — done host-neutral: exact bounded text/source paging, complete-only full
     copy/download and complete-only sanitized Markdown with exact Source.
     [Evidence](stabilization/PHASE_11D1_TEXT_MARKDOWN_VIEWERS.md).
   - 11D2 — done host-neutral: exact allowlisted image bytes, dimensions,
     fit/zoom/download, bounded cache/object-URL lifetime and shared preview-first /
     Details layout for Plan, Task List, Markdown, image and existing domain content.
     [Evidence](stabilization/PHASE_11D2_IMAGE_PREVIEW.md).
   - 11D3 — done host-neutral: exact PDF info/extracted text, single-page bounded
     JPEG rendering/navigation, scan/truncation state and matching exact-package
     x64/x86 native vendor/publisher wiring.
     [Evidence](stabilization/PHASE_11D3_PDF_PREVIEW_X86.md).
   - Audio remains a separate measured slice with its own security and Windows gate.
5. The Artifact milestone closes only after one Windows WebView pass covers the
   Library, Plan and HTML together: reload, exact history navigation, stale
   revisions, viewer cleanup and bounded large payloads. Causal evidence links
   belong to the saved [chat history](trajectory-query.md), not artifact metadata
   or a new artifact class.

Minimum tests prove: a draft is absent from durable projection/context; commit and
UI projection precede the first fake model transport call; provider failure after
commit preserves the resource; message refs remain revision-pinned; stale UI state
cannot replace a newer projection; immutable uploads cannot be mutated; restore and
branch lineage replay exactly; removed resources do not silently resolve; viewers
respect bounds, MIME allowlists, clipboard/download failure and zero-network rules.
Real WebView2 image/PDF/clipboard/lifecycle behavior remains a Windows qualification
gate; host-neutral image behavior is implemented but does not close that gate.

## Run change presentation

Completed chat runs can compare retained authored text revisions and individual
HTML-workspace files. This uses existing lineage/CAS and does not alter Library
heads or resource authority. Scope, source fidelity and limits are defined in
[Conversation protocol — Run text changes](conversation-protocol.md#run-text-changes).


### Saved HTML Browser limits — 2026-11-02

P4a (2026-11-11) adds explicit saved-source comparison via `compareHtmlSources`:
two exact snapshots of the same document project; bindings and preview values are
not resolved. Comparison cannot restore/select a head. Bounds, typed contracts and
the parallel plugin release reader are in [Browser contracts](browser/03_CONTRACTS.md).
The baseline is In Review; further diff work is deferred by the user.

S3b.3b uses the existing exportArtifact preview package and standalone builder,
without live Office authority. Code is pinned by exact project URI. Dynamic-head
bindings still capture current retained data at opening/reload; the UI labels this
separately from the saved project revision. Preview transfer is limited to 16 MiB;
encoded snapshot data to 32 MiB / 2048 parts, each ≤8 MiB; text source displays
32,000 characters per page. Larger projects expose the bound and original download.
The common downloader streams when supported, otherwise limits the buffer to 8 MiB.
Six material views maximum includes HTML; ready DOM persists within the window,
closing releases it. Live HTML editing/annotation scoping remains S3b.3c.
