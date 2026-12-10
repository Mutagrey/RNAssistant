# Resource Fabric

## Чтение и причины отказа — 2026-11-20

Публикация обычного чтения использует точный текущий head и ссылки на связанные ресурсы. Изменения live VBA учитывают соседние компоненты. Бюджет, отсутствие публикации, недоступный owner, утрата байтов, нарушение целостности, ошибка защиты, кодировки и I/O сохраняют отдельные коды. Для инфраструктурного отказа Office возвращает `ToolDefect` и `RetryPolicy.None`. Отмена передаётся в обработчики чтения live-документа.

Текущий контракт Core, structured edits и имён: [Text mutations](text-mutations.md).

Status: unified direct cutover **complete host-neutral** (2026-09-07), with explicit
unresolved Outlook source-allocation limits and open Windows gates.
This is not bounded-source qualification or beta/RC/release readiness. Execution order and
acceptance gates belong to [Resource MASTER](stabilization/resource-cutover/MASTER.md).
Read its normative documents in order: [URF](stabilization/resource-cutover/UNIVERSAL_RESOURCE_FABRIC.md),
[Authority](stabilization/resource-cutover/RESOURCE_AUTHORITY.md), then
[Evidence/Compiler](stabilization/resource-cutover/EVIDENCE_CONTEXT_COMPILER.md).
This file maps implementation owners, not a fourth normative architecture.


## Bounded chat overviews — 2026-11-10

`ConversationCatalogAccess` is the shared Office/Workspace owner behind existing
`core.find/read`: Office opts into `scope=chats`, Workspace/plugin into `type=chat`.
It uses `AgentConversationScope`'s saved catalog and exact public addresses;
existence/access does not depend on tabs. Same host/document/workspace and document
authority are checked. `MaxCollaborationAgents=0` rejects access through old handlers
as well. Reading does not recruit a participant or consume a place in the cap.
No default cross-chat enumeration, worker startup, history merge or LLM summarizer.

`IConversationStore.ReadOverview` reads the existing verified projection of chat
events: metadata or first 4 / last 32 message rows. The retiring adapter keeps its
64 KiB protected-row / 1 MiB total admission. ConversationJournal addresses the
same bounded sample through canonical locators, admitting at most 64 KiB per text
body / 1 MiB total before CAS hydration. Private/activity/media and reasoning bodies
stay cold; metadata-only reads hydrate no bodies. Inherited locators remain usable
after ancestor deletion. Both readers use the existing projection extracted into
ChatOverviewProjection; it is not another store. At most 6 excerpts of 600 characters are exposed, with role,
peer sender when present, timestamp and truncation. System/developer, protocol tool
results, activity/runtime projections and model reasoning are excluded. Current v8
assistant responses contribute only visible finish text. An incompatible stream
contributes metadata only, without interpretation or migration.

Shared summaries come only from `DocumentArtifactStore.PublishedContext`, an exact
existing ResourceAuthority head. Local compaction checkpoints are derived projections
and are not a publication source. Up to 4 user/assistant-source claims of 400
characters are copied from a bounded published body (at most 2 MiB); publication
time/status identify freshness and missing/unavailable summaries. Claims remain
model-authored historical data. No raw provenance messages or private checkpoint
body are copied. The resulting JSON text is at most 8000 characters and fits the
run's configured read budget with a 1024-character envelope allowance; reduced
records set `budgetTruncated`. If metadata alone does not fit, reading fails explicitly.

The existing CAS stores an immutable overview observation. Its runtime reference
pins target chat/revision and payload hash, and evidence retains any exact published
summary dependency. `complete=true` covers only this derived observation;
`sourceComplete=false` / `historyComplete=false` never prove a whole-history read or
an external effect. No mutable overview head, new durable catalog or schema migration.
Read and agent-title updates use the same bound Store port in Office/Workspace.
Run-local revision observations authorize only addressed title metadata changes;
callers cannot supply revisions or resource URIs. Accepted evidence survives replay/GC.

Bounds describe warm projection reads. A missing/damaged SQLite cache uses the
existing full event replay to rebuild; cold rebuild cost and very large catalogs
are not newly qualified. Addressed rename loads the existing idle session under its
lease, then appends scalar metadata only. Native controller/UI notification remains
separate Windows evidence; host-neutral checks cover both model/tool routes.
Earlier R61 whole-read/accepted-tool-result binding explanations are superseded.

## Shared text exploration — 2026-10-25

`core.search` replaces the retired common resource-search ID. Office accepts one semantic `target`
or `scope=vba|html`; workspace accepts a relative file `target` or `scope=workspace`.
A workspace with a bound Office document additionally accepts `scope=vba`, or
`type=office` plus target. The same Core closed schema and matcher serve both routes.
Required `query`, optional `mode=literal|regex`, `matchCase`, `limit` (1–50, default 20).
Workspace scope additionally accepts `directory`, `recursive` (default false),
`includeGlobs`/`excludeGlobs` (up to 16 workspace-relative patterns, case-sensitive,
`*`, `?`, `**`, `**/`; no character classes, braces or negation).

Streaming search is line-oriented; regex is .NET culture-invariant with 100 ms
match timeout. Literal and regex matching share the non-overlapping matcher with core.replace;
the public query is single-line. Internal indexed artifact navigation retains part coordinates. No parser/LSP/index
is required, including for unknown extensions. String matches are candidates,
not verified references or a complete call graph. The model chooses queries/depth.
Explicit CR/LF patterns, including regex `\r?\n`, fail as
`resource_search_multiline_unsupported` rather than reporting an ordinary complete
zero-match scan. Negated newline classes and literal escaped backslashes remain
supported. Read the surrounding source and use exact multiline `core.patch` edits.

Results distinguish `scanComplete`, `sourceComplete`, `matchesComplete`, bounded
matches and `unavailableScopes`/`incompleteReasons`. `totalMatches` is cumulative
for a continuation chain and is exact only when `totalMatchesExact=true`.
New matches expose semantic target and 1-based UTF-16 `startLine/startColumn`;
indexed literal artifacts retain their existing `partNumber` navigation.
Exact ResourceRefs remain only in runtime results. Search does not grant complete
source-read or patch authorization; read the selected source before editing.

Continuation is `{afterTarget,afterLine,afterColumn}`; 0/0 means after the entire
target. Repeat the identical options and exact returned coordinates. One ephemeral
chain per handler retains ordered target membership and exact source pins, never
another content store. Changes to membership or observed sources reject it;
restart/catalog refresh may discard the handler and then continuation explicitly
returns `resource_search_stale`. Model projection therefore advertises `next=true`
only for the latest search in the owning run; saved or superseded results expose
`nextExpired=true` and require a fresh semantic search. Start a fresh query without
silently replaying an old page. Previous coverage gaps cannot disappear on a later
page. There is no atomic snapshot of the entire directory tree across independent
calls.

Per-call work bounds: 5000 traversal entries, 100 searched sources, 8 Mi UTF-16
characters; regex lines above 65536 characters are skipped explicitly. A source
page can continue; character/regex limits require narrowing the scope or reading
ranges. Workspace capture/open has a 64 MiB per-source operation budget. These
search-operation budgets do not reinstate a file/source size limit for reads or
writes. Existing live Office capture may still materialize a whole module; this
is not constant-memory COM qualification. Continuation revalidation can reread
prior sources and is not an incremental index. CAS retention remains source-owned.

`core.find` keeps its default directory browsing. Its workspace file
branch additionally accepts recursive/glob selectors for bounded file-only metadata
discovery. An omitted/null recursive selector must remain absent through runtime
normalization: injecting false would incorrectly switch directory browsing to
file-only discovery. Explicit false returns immediate files only; true includes
descendants. Search keeps its existing false default; descriptions explicitly limit
absence claims to the selected directory, depth and filters. Protected paths and links are excluded by the existing file
owner; cancelled/inaccessible/truncated work never proves absence. The new path
returns at most 200 matches and instructs narrowing when incomplete; directory
browser paging remains independent. Model-facing pagination is provided for
content search, not a new opaque discovery cursor.

## Source sizes and context budgets — 2026-10-22

Text source size is not a model-context limit. Complete text is delivered when it
fits the configured model input budget; otherwise `core.read` returns
an exact excerpt with coverage and continuation coordinates. Explicit character
and line selections use that same budget in Office and the workspace runtime,
including workspace Plans and published skill sources/references. Reading a skill
excerpt does not activate its instructions. Internal complete snapshots, CAS,
search and whole-module VBA replacement do not become model observations by
being materialized locally. A partial read never grants whole-source evidence.

Authored-file `core.patch` now streams matching, candidate construction and complete
read-back through the existing artifact owner/CAS (2026-10-29). Metadata resolution
does not hydrate the body. UTF-8/16/32 raw bytes and the retained decoded view share
the same publication; observed character ranges remain separate from that internal
complete snapshot. Other typed artifact mutation paths below still materialize text.

The former source ceilings are removed from VBA/editor, Word/PowerPoint/Outlook
captures, HTML sources and local assets, document text indexes, authored text,
Markdown/Plans, prompts, tool/skill source and their uploads/downloads. Project
file uploads stage to disk; shared editor/attachment uploads now also stage to a
single-use temporary stream and reserve transport chunks, not declared source
length. Disposal/expiry removes temporary data. Final typed text/JSON consumers
still materialize their input; this change does not claim constant-memory Office
capture, arbitrary binary editing or support beyond .NET string/array/offset
representability and available memory/disk. Existing owners and journals remain
unchanged; no second body store or mutation fallback is introduced.

| Remaining bound | Purpose / continuation |
|---|---|
| Model input budget | Final common compiler admission; source selectors expose omitted text |
| 32,000-character provider/index pages; 256 KiB binary chunks; 8 MiB transport batches | Per-transfer portions, not maximum file/document length |
| Transfer concurrency, expiry and queued-work limits | Bound simultaneous work; cancelled busy operations retain their slot until exit |
| HTML membership, package counts, schema depth, path/name/metadata and typed operation limits | Explicit format/operation contracts; not source text length |
| UI history/source caches, viewer/diff/JSON/autocomplete previews and rendered-image dimensions | Optional derived views; exact source/resource reads and original download remain available |
| Excel/Outlook collection and typed table batch limits | Select narrower ranges/items/fields; do not infer complete source coverage from one batch |

Specialized job/configuration contracts (for example Data Templates), network
request/response budgets and diagnostic export budgets are separate from this
source-read/write policy; their existing operation contracts were not broadened.
Real Windows x64/Office x64/WebView2 behavior remains an open qualification gate.

## Goals

Workspace file slice (2026-10-05): `WorkspaceFileService` is the current file
owner for the development CLI. It assigns stable logical file IDs through the
user-state locator catalog, observes exact UTF-8 bytes into the existing CAS and
`ResourceAuthorityStore`, and journals create/patch/replace before dispatch.
An unresolved possible effect blocks ordinary reads and later writes to that file;
explicit recovery inspects the current bytes and records unknown causality without
replaying the command. External edits advance observation rather than silently
accepting a stale replace. Exact historical text reads use published retained CAS
bytes and fail when unavailable. `WorkspaceFileResourceProvider.ReadExact` exposes
that retained text as a typed `ResourceReadObservation` with whole-view payload,
byte length and exact evidence. It uses the existing small-text path or streamed large-source path and rejects
unpublished revisions and missing/corrupt payloads without a live-file fallback.

Office startup reconciles its own mutation domains. A pending file move keeps
both paths tied to one identity. An old move intent paired with a generic
Office unknown terminal requires manual inspection of both paths (`recovery_ambiguous`).

For model context, the resource journal checks pending dispatch and freezes
heads at one cursor. It omits blocked file scopes, so their old evidence is
unavailable and independent files remain usable. Other scopes keep their
publication barrier. The file owner can inspect a single matching dispatched
write under the file lease, checking the failed attempt ID before reconciliation.
If publication succeeded but its acknowledgement was lost, the owner checks
the exact attempt's commit in that file scope. With no pending attempt and a
matching target, it reads the live bytes under the same lease. This observation
can include subsequent external edits. The original call stays Unknown and
retains its replay guard. A different pending attempt blocks this inspection.
An explicit whole-file `core.read` also supports later inspection. Search, range
reads and preparation keep the barrier. See [mutation outcomes](text-mutations.md).

For `excel.range.clear` of values on an explicit sheet and A1 rectangle, the
rectangle owns its cells and views. Other observed resources still receive
conservative invalidation. The synthetic root belongs to unaddressed operations.
After an uncertain clear has a terminal authority commit, the bound gateway
reads that exact whole-text target once. A complete observation permits comparison
while preserving the original Unknown. A verified change
can invalidate the aggregate before another independently guarded call.

Office and Workspace model text searches can scan up to four pages per call
while pages are empty and only the page limit interrupts coverage. Hidden pages
contribute their exact references. The owner rechecks pins before delivery.
Workspace search rechecks the observed revisions and directory membership
before returning a page, including any skipped empty pages. Detected drift
invalidates the continuation with `resource_search_stale`. External editors
can still change files between checks. Writes verify their own source again.
Reading an old revision does not refresh or republish the head; its currentness
still comes from frozen authority.

<a id="historical-input"></a>

**Historical input (2026-12-10).** The shared compiler keeps knowledge of an
earlier read separate from authority over the current revision. A retained
successful `core.read` pair in the active conversation, including a previous
turn, can carry `observation.previousSnapshot`. This requires a single exact
observation, a visible authority scope and an existing head with a projection
of `Superseded` or `Unknown`. The snapshot contains the original model-visible
text, table or tree and its available coverage metadata. The model can compare
versions or calculate from those values. Runtime checks currency, coverage,
policy, binding and live mutation guards independently.

The compiler fits distinct snapshots newest first in the remaining byte and
message budgets, up to 32. It uses the retained inline result or its exact CAS
body. Missing bytes, removed resources, inaccessible scopes, media and frames
outside the active window remain omitted. Normal compaction and eviction apply.
The compiler receipt marks an included snapshot as `historical-read` and records
both physical inclusion and the currentness exclusion. The ordinary current
body stays absent and the snapshot supplies zero entries to `DeliveredObservations`.
A separate complete current observation,
including one returned with a conflict, can independently satisfy a read guard.

Workspace retained observations (2026-11-10): a new run may deliver the exact
retained source again without a live recapture. `CaptureContextAuthority` no longer
rehashes every file mentioned in conversation history. Published currentness is
last observed authority, not a promise that an external process has left a file
unchanged. Explicit live reads and mutations retain their current-source checks.
File mutation guards consume only the actual request's delivered observations,
matching authority scope, logical resource URI, revision, representation and
coverage. A later partial read does not erase a complete delivered view of the same
revision. Excerpts, omitted bodies and equal hashes of other resources confer no
whole-source guard. Preparation captures the addressed live file and refuses a
revision change; dispatch/read-back retain their existing exact prepared guard.
The separate per-run Workspace observation dictionary and implicit post-mutation
updates to it are removed. Verified after-state must be delivered in the next
request before another model write can use it.

Small exact text sources (P4a, 2026-11-11) share the bounded Core CAS read cache
and one lazy line index. Repeated windows retain exact CR/LF/UTF-16 coordinates,
surrogate checks and partial coverage. Current stored bytes/key are checked on every
cache hit; a missing/corrupt body cannot be replaced by a stale cached proof. Live
file capture and mutation preconditions are unchanged. Large text/table/search
paths still need the remaining P4 work; this does not claim bounded live-file I/O.

Current file metadata/body reads, mutations and explicit recovery share
`WorkspaceFileService.AcquireFileScope`. It resolves the locator, acquires that
resource's lease, then verifies that the path still names the same file ID (or its
unresolved move intent). A managed move may finish while the caller waits; a
changed binding returns `target_conflict` before observing bytes, publishing a head
or resolving an attempt. It neither allocates a replacement ID nor retries the
operation. The resource lease then excludes another managed move until release;
unrelated files retain independent leases. Immutable historical/snapshot reads
continue through their existing published-CAS path.

Large source files (2026-10-16): `WorkspaceFileService.CaptureFile` retains a file
through the same locator, per-file lease, CAS and authority. The caller supplies
an explicit byte budget for that operation; the one-MiB whole-view budget is not
a source-file size limit. Hashing, retention and verification use fixed 80-KiB
buffers and the same opened source handle. A completed capture returns a
`WorkspaceFileSnapshot` with exact runtime evidence and no body array. Reobserving
the same bytes reuses the revision only after verifying its retained body; it
cannot silently restore a missing/corrupt historical payload from the live file.

`OpenExactRead` validates path identity, published revision and whole raw view,
then verifies the full retained body before returning a read-only stream on that
same CAS handle. It does not acquire a live-file lease for the parser or refresh
the head. Raw bodies support seeking; compressed/encrypted bodies decode
sequentially by default. A consumer may explicitly request `requireSeek: true`:
sequential bodies are staged once into a delete-on-close temporary handle using
256-KiB blocks. Storage encryption/authentication is preserved per block, with a
unique scratch/block purpose and in-memory SHA-256 checks. The last decoded block
is cached; the whole body is never allocated. Disk use is the decoded byte length
plus protection overhead per block; hash metadata costs 32 bytes per block plus
index/object overhead. Raw seekable CAS needs no staging. Scratch has no durable
manifest, recovery or authority and is removed on success/cancel/failure; staging
errors do not fall back to live files or whole-body allocation. The caller must
hold a runtime storage activity until the stream and pending reads drain; the
workspace application's `WorkspaceSourceReader` owns that lifecycle and the shared
heavy-reader slot. Dispose the stream after each item.
`CancellationToken` covers capture, a busy file-lease
wait, verification and subsequent reads. `FileTransferProgress` reports typed
per-pass byte counters (including `Staging`), coalesced to about 10 Hz plus stage boundaries. Its
callbacks run on the caller's thread; the application executor must schedule
capture/open/consumption off the UI and marshal metadata updates to presentation.

Existing `ReadText`/`ReadBytes`, whole model/preview delivery and guarded text mutations
retain their bounded whole-body contracts. Model-selected line/character windows
use a separately bounded retained source stream. Source capture admission refusal does
not publish a new observation by default; model-context revalidation explicitly
marks a source beyond its 80-MiB budget unknown. Cancellation before authority publication cannot
claim a completed source; any unreferenced fully retained CAS body is handled by
ordinary GC. No source registry, second durable cache or queue store was added.
The focused storage test processes an actual 80-MiB fixture with no whole-source
allocation; it does not qualify Excel parsing, UI responsiveness or Office.

An explicit CLI `--read-only` open denies file mutations even when the workspace
already has a manifest. The descriptor and root mount retain that permission for
the open; workspace identity and later explicitly writable opens are unchanged.

CLI exposes relative paths through `core.find/read`; a workspace-bound
filesystem provider now uses the shared Core `ResourceProviderRouter<TProvider>`.
The Office `ResourceGatewayService` also uses this router and retains its authority,
publication and host guards. Both consumers use Core `ResourceFindPage`, semantic
candidates and `ResourceReadProjection`; `ResourceReadObservation` binds the read
to its exact evidence. Provider dispatch remains specific to each host. Historical text
restoration is guarded by a current accepted revision and records the exact source.
CLI `core.find` scans one selected directory, returns at most 200
accessible semantic targets, and accepts an optional case-insensitive filename substring.
It scans at most 5000 entries; truncation reports `complete=false` with a narrowing
hint. Unavailable entries populate `unavailableScopes` and cannot prove an empty
result. `scannedEntries` remains diagnostic metadata, outside the model projection. File descriptors expose metadata/stat without reading content or
claiming an exact revision. The returned targets are sorted within the
captured window, not across a truncated directory. Default directory discovery has no pagination; explicit recursive/glob discovery
and scoped content-search continuation are described above. The same file owner's application browser uses offsets and
50-row metadata pages within that sorted window; it reports scan truncation separately
from remaining pages. Browsing stats entries without retaining bodies or publishing
source authority. Protected metadata and credential-shaped names stay hidden.
The file branch defaults to `type="file"`. Omitted/null/empty `directory` selects
the workspace root; `/`, `.`, `..` and absolute paths are not aliases. A rejected
directory keeps the file owner's error code and supplies this root-selection hint.
File and skill selectors are closed schema alternatives in both the runtime gate
and model wire: `directory` belongs only to file discovery, `referencePath` only
to skill reads, and the skill branch requires explicit `type="skill"`. Wrong-kind
selectors fail before dispatch rather than being silently ignored. Chat exposes
only the file branch. Existing nullable optional arguments preserve their defaults.
CLI `core.read(target)` returns complete UTF-8 text when it fits this
run's model input budget; otherwise it returns the first exact character window
and can be continued by selectors. Whole, line-pair and character-pair reads are
separate closed schema alternatives for workspace files, skills and Plans; a model
cannot combine both selector families in one call. This uses the same file owner, retained payload,
coverage and evidence as explicit windows. File reads also accept paired `startLine`
(1-based) and `lineCount` (positive, within the model read budget), or `startChar` (zero-based UTF-16) and a positive
`charCount` up to the context-derived limit in the offered tool schema. A range
that splits a surrogate pair is rejected. Each call
captures the current revision; ranges from different revisions are never combined
into a whole observation. Line and character slicing
preserves CR/LF/CRLF and Unicode; exact character coverage uses UTF-16 offsets.
The internal materialized `ReadText` path retains a one-MiB bound; this is not a
limit on model or application text access. Selected line and UTF-16 character
windows pin and stream strict UTF-8 sources through fixed decode buffers.
`core.patch` streams exact UTF-8 source and result without the former 80-MiB
whole-source ceiling; its structured targets/edits input has the explicit bounded contract in
[Text mutations](text-mutations.md). `core.write` stages larger text
and verify exact read-back; an interrupted possible effect still requires explicit
reconciliation. The selected model result is bounded by the run's configured
model input budget; the compiler still checks the full request and explicitly
omits or refuses content that cannot fit alongside other context.
The selected text payload has exact character-range evidence, `complete=false`,
`sourceCoverage` and `sourceEndChar` for continuation; the descriptor reports the
full source byte length. Model context preparation revalidates these files through
complete streamed raw source capture, without a configured whole-file size ceiling.
A failed revalidation cannot treat a prior excerpt as current. Explicitly bounded
capture callers can still refuse their own byte budget. UTF-16 positions and
selected character counts currently use `Int32`; this is the remaining coordinate
representability boundary, not a configured whole-file size cap.

CLI prepares fresh current-run
authority through the same file owner, then passes the frozen tuple and accepted
kernel facts to the existing `ModelContextCompiler`, now in Core. The compiler owns
projection, freshness filtering, budgeting, receipt and frozen format repair for
both CLI and Office; it never calls a live provider. Office supplies its pure domain
projection through an explicit dependency. The separate CLI result projector and
request assembler are removed. A prior-turn read without freshly admitted authority
is unavailable. A body omitted by the compiler, or an incomplete/stale read, cannot
authorize a CLI overwrite. A delivered current excerpt can authorize `core.patch`
when it contains the exact nonempty `before` and every context anchor. For a source above 1 MiB, the file
owner scans the retained revision with fixed buffers, requires one matching
byte/UTF-8 start, stages the result through CAS, rechecks the live source against
the exact revision before atomic replacement, and verifies streamed read-back.
The prepared journal retains the intended result. Interrupted possible effects
block ordinary reads and writes until explicit reconciliation; recovery inspects
current bytes without replay or automatic rollback.
Overlapping starts count separately. Empty, missing and ambiguous anchors return
`invalid_edit`, `context_not_found` and `ambiguous_context`; external drift returns
`target_conflict`. Patch leaves untouched line endings intact. `core.write`
retains the complete-read prerequisite. For a copy to a new path with no delivered
source, preparation pins the current Workspace file. A conflicting delivered
revision or a change during confirmation blocks the copy.
`resources.copy/move/delete` accept a current
delivered exact text window as the source guard; the file owner validates the
whole retained UTF-8 source and rechecks the live revision before dispatch.
Large copies stage exact retained bytes, preserve source provenance through a
whole raw dependency and publish only after streamed target read-back. Large
move/delete read back the moved bytes without whole-body materialization.
Managed text restore and its restart reconciliation stream the retained raw payload;
its binary MIME type does not impose the separate binary-operation byte budget.

Verified mutations publish exact after-revisions; a model-visible after-source
is included only when a bounded text view is available. A partial patch returns verified new text with
`complete=false`; a large patch reads a bounded patch-centered excerpt from its
retained after-revision. A cache entry alone grants no subsequent write.
Prepared file mutations persist that exact observation (prepared-state version 1)
across explicit approval/restart. Unsupported preparations fail explicitly and
require a new read/action; execution never reconstructs authority from a nearby
historical read. `inspect` exposes the persisted context receipt.

CLI resources also accept `type="skill"`: discovery returns up to 50 enabled
host-visible metadata entries with explicit incompleteness; read selects the
published core by skill id or a listed `referencePath`. Core
`SkillPublicationService` supplies the same exact CAS body/descriptor used by
Office's catalog provider. Its evidence depends on the committed catalog root;
raw authoring drift is not activation. The CLI adds that catalog scope and skill
generation to the compiler's frozen authority. Skill reads grant neither file
write authority nor file-read acceptance. Skill reads use this run's model input
budget; CLI skill-reference continuation is open scope. See
[skills](skills.md#independent-workspace-runtime) for selection and publication.

Task Lists use shared Core `TaskListPublication` for
`state/conversation/<chat>/task-list`. Office and Workspace pin the same conversation
scope, check selected snapshots against frozen authority, and expose Unknown as an
unavailable current-list projection. Unknown cannot authorize another save;
independent work and exact snapshot reads remain available. WorkspaceTaskListObserver
accepts the same resource ports/origin as its surrounding composition; Office keeps
its bound gate. Both persist before publication. In the native composition,
ConversationJournal/CAS owns immutable Task snapshots and selection; the resource
journal owns logical head/effect proof. Load hydrates only the active bounded body,
metadata pages stay cold, and history rewind loads just its selected body.
Production Office/Workspace/plugin composition now supplies the shared conversation
journal and resource ports; the old aggregate is maintenance-only. No extra adapter
or store was added. [Native Task contract](session-events.md#journal-task-list-snapshots--2026-11-14).

The file owner publishes mutation effects. Guarded `resources.delete` moves an accepted
UTF-8 file into `.rnassistant/trash`, verifies its retained preimage and publishes an
unavailable head. Explicit `resources.restore` moves that managed preimage back only
when the original path is absent and the latest head is the matching deletion; it
publishes a new revision with `RestoredFrom` provenance. Large restores stream
verification of the trash preimage and restored bytes. An interrupted delete
requires explicit reconciliation before restore. This is workspace-local managed
trash, not the OS recycle bin or permanent deletion. Guarded `resources.move` preserves
the logical file ID, advances its revision, and changes its locator only after an
accepted exact source read. It requires an existing target parent and never
overwrites a target or prior target identity. A durable two-path move intent lets
`recover` inspect either path after an interrupted dispatch; both paths are blocked
from ordinary reads until reconciliation. An uncertain move is never replayed.
Move/delete/restore verify the retained CAS body before preparation/dispatch;
corrupt bytes yield `snapshot_unavailable`, even when file size and envelope match.
Large copy/move/delete and restore return verified effects without claiming
complete after-text evidence; subsequent text access uses exact selected windows.
Cross-volume move semantics, binary mutations, trash retention policy
and full symlink/hardlink race guarantees remain open M3–M5 work. Bounded raw and
PNG/JPEG application views are implemented below. They and the shared compiler do
not complete workspace-first plan §8.1: large/format-specific views, remaining preview/viewer
consumers and a shared Office/filesystem operation API remain open scope. These
close when the corresponding consumers use the common contracts with bounded
coverage, exact evidence and existing host guards; the target architecture is unchanged. See
[progress](stabilization/PROGRESS.md#workspace-first-implementation--2026-10-04-in-progress).

Development `verify` / `web.verify` select the workspace-bound filesystem provider
through the same router as model resource reads. They observe the current reference,
read its exact retained bytes through that provider, check byte length/hash, refresh
each source and require current evidence against one frozen authority snapshot.
The verifier no longer reads `WorkspaceFileService` directly. Only the captured
bytes are served from a bounded in-memory snapshot on loopback to isolated Chromium;
missing retained bytes fail before browser launch. The browser cannot
open the writable workspace through that server. The tool records exact file
evidence alongside its result; CLI acceptance refreshes those files and requires
the evidence to remain current at completion. Dependency discovery currently
covers quoted HTML script/stylesheet/image/icon references, CSS imports/URLs and
static JS imports, including bounded PNG/JPEG assets. Dynamic asset discovery,
other binary formats, behavior beyond the observation window
and configured functional checks, and remaining preview/viewer routing stay open.
CSV assertions use this same verifier and retained manifest; the separate Node
grader and its workspace reader have been removed.

### Retained web project snapshots — 2026-10-05

Core `WorkspaceWebSnapshotStore` owns immutable manifests and verification records
in the existing `ResourceAuthorityStore` journal and CAS, under the workspace-bound
`workspace-web` scope. It adds no database or mutable source mirror. A manifest pins
the entry and at most 32 relative asset routes / four MiB to exact file revisions
and retained payloads. Metadata is bounded to 128 KiB; each source body is bounded
to one MiB. Members pin their exact `text` or `raw` view; existing text manifests
remain historical text observations. Revision dependencies record provenance and view `Parts` root
the source payloads for CAS maintenance. A staged revision/view is unreadable until
its head publication commits. Missing/corrupt metadata or bodies fail explicitly.

The publication owner checks every member through `WorkspaceFileService` before
issuing a `RetainedWebSnapshot` handle. Only this workspace-bound runtime handle
allows the filesystem provider to reopen its exact members after a source move,
replacement or deletion. The provider delegates byte reads to the same file owner;
historical routes never resolve to new live files or republish their heads.

`verify` and model `web.verify` publish a pending verification record before capture,
attach the manifest before browser launch, then append a terminal revision. Records
include source mode, snapshot, timestamps, bounded errors/hints, browser and optional
session/run/tool-call origin. A killed process leaves `Pending` (no terminal result);
cancellation records `NotRun`. Reading/listing records never retries browser work.
An optional immutable `WebFunctionalChecks` contract is accepted before the run
and included in the pending record. Terminal records retain ordered typed step
results bound to the same snapshot. A passing result requires every requested step
to pass, with observed values matching the operation's typed expectation. Core
rechecks text/numbers, ordered CSV rows and proportional bar geometry at publication.
Smoke-only,
missing/renamed assertions and checks for another entry cannot satisfy that contract.
`verifications` returns at most 20 records in resource order with total, generation
and next offset; concurrent new publications require refreshing the listing.
Terminal results cannot be overwritten. Tool results retain the exact verification
resource reference as runtime metadata; these IDs do not enter model prompts.
Failed browser evaluations also retain the exact source evidence of their
published snapshot. CLI refreshes all those dependencies before freezing context,
including files the model did not explicitly read. The common compiler keeps the
original diagnostic but marks it historical when its sources change; it cannot
be presented indefinitely as a failure of the current files. Preparation failures
without a published snapshot do not claim complete source evidence. Browser error
evidence does not authorize writes or satisfy run acceptance.
Failed published snapshots declare typed `ChangeRequired` recovery against their
exact dependency revisions. A subsequent confirmed whole-resource mutation of a
checked dependency can release the identical verification call; ordinary reads,
no-op writes, unrelated changes, partial impacts and uncertain effects cannot.
The recovery references remain runtime-only and survive canonical history replay.
Retry eligibility does not certify repair: the new browser snapshot and its
assertions must pass independently, with current-file acceptance rechecked at done.

CLI `verify --snapshot <id>` reopens a retained manifest after restart and performs
a new explicitly historical browser check. Its result does not certify current
workspace files; existing agent acceptance still refreshes current file evidence
at `done`. Acceptance reads the exact saved result reference, checks its
session/run/tool-call origin, functional contract and manifest members against the
tool's evidence, then freezes refreshed authority. Model-facing data contains only
semantic check results; the contract digest and resource references stay in runtime.
`verification --id <id>` reads a recorded result without running a browser.
The saved digest describes captured routes/bytes; the manifest's own CAS payload
also pins entry and exact revisions. Additional binary formats and Office UI preview
routing remain open M5–M7 work. Development snapshot preview and retained browser
diagnostics are described below.
The development verifier supports bounded pointer clicks, text/numeric assertions,
input/select changes, CSV uploads, table/export comparison and SVG bar geometry
in one captured document, without caller-supplied evaluator code or navigation.
Inputs/expected outputs are frozen values from a caller-selected contract outside
the writable project. Fixture files and actual downloads exist only in a fresh
browser profile, removed on teardown. Uploads use a file input; export checks click
the real button and observe one completed browser download, named by its browser
UUID rather than a page-suggested path. Permission to download is scoped to that
assertion. The download must come from the snapshot origin or a blob/data CSV,
fit 64 KiB and 700 decoded characters, and match the expected ordered CSV cells.
Malformed/truncated/extra data fails. No project file is opened by this check runner;
all source materialization remains with the filesystem provider and file owner.

### Retained browser diagnostics

Each development verification attempts a viewport PNG after checks/observation
and a typed CDP observation journal. `WebDiagnosticDescriptor` reports `Captured`
with a payload and exact terminal verification reference, or `Unavailable` with
a bounded reason. Older records with an empty diagnostic list have no recorded
capture. A missing browser produces `NotRun` and unavailable diagnostics. Capture
failure or a size limit does not change the check outcome; a screenshot is never
an acceptance assertion or source-read authority.

The existing `WorkspaceWebSnapshotStore` publishes `browser-screenshot` and
`browser-trace` views before committing the terminal head. The primary verification
view's `Parts` roots both payloads in the existing CAS. PNG admission checks its
header, dimensions (at most 2048 per side) and 512 KiB byte bound; it is not a
general image decoder. Trace JSON is limited to 128 KiB and 256 entries, with
explicit `Truncated`/`DroppedEntries`. Names/details are bounded to 128/700 UTF-16
characters. The trace pins verification, snapshot, digest and outcome, and records
ordered lifecycle, navigation, request/response, error and check events. Network
entries omit query strings, fragments and user information; request bodies,
headers, cookies, evaluator code and upload fixture paths are not recorded.
This is a bounded CDP journal, not a Playwright archive or full DOM recording.

The typed application `OpenWebDiagnostic` validates workspace ownership, published
exact reference, whole-view coverage, payload integrity and trace correlation.
Missing/corrupt bytes fail explicitly; reads never rerun the browser, resolve live
files or change the saved check outcome. CLI returns metadata by default and exact
bytes only with redirected `--raw` stdout; `--raw` and `--jsonl` are incompatible:

```text
rna diagnostic --workspace <path> --id <verification-id> --kind screenshot --jsonl
rna diagnostic --workspace <path> --id <verification-id> --kind screenshot --raw > screenshot.png
rna diagnostic --workspace <path> --id <verification-id> --kind trace --raw > trace.json
```

Use `verification --id` to inspect unavailable captures. Binary bodies are excluded
from metadata JSON, and diagnostic references remain runtime/application data,
outside model tool results. Preview does not create these verification records.
Office UI presentation remains part of M7. Caller process loss is covered by the
development lifetime owner below; interrupted verification stays `Pending`, with
no fabricated terminal screenshot/trace or automatic retry.

### Application resource views and development preview

The workspace application service exposes typed `FindResources`, `OpenResourceView`
and `OpenPreviewAsync` contracts for the CLI and later UI consumers. Files still
use `ResourceProviderRouter` → `WorkspaceFileResourceProvider` →
`WorkspaceFileService`; these entry points add no reader or authority store.

```text
rna resources --workspace <path> [--directory <relative-path>] [--query <filename>] [--limit 50] --jsonl
rna open --workspace <path> --path app.js [--view text|metadata|raw|image] [--max-chars 4096] --jsonl
rna open --workspace <path> --path app.js --uri <returned-uri> --revision <returned-revision> --offset <NextOffset> --jsonl
rna open --workspace <path> --path app.js --snapshot <retained-web-snapshot> --jsonl
rna open --workspace <path> --path picture.png --view image --jsonl
rna open --workspace <path> --path picture.png --view raw --raw > exported-picture.png
rna preview --workspace <path> [--entry index.html | --snapshot <id>] [--timeout-seconds 300] [--headless] --jsonl
```

Discovery returns descriptors, a 1–200 item bound (default 50), scanned-entry count
and explicit incompleteness. It does not load source bodies or claim an exhaustive
directory when truncated. `open --view metadata` can inspect directories/binary
files without decoding them. Whole text reads retain the one-MiB UTF-8 bound.
For larger current files, text `open` pins the exact source and decodes one bounded
window from the retained revision; exact continuation reads that same raw-only
revision after live edit or deletion. Delivery is 128–32000 UTF-16 characters,
default 4096. A fragment may stop one character early to avoid splitting a
surrogate pair. Each fragment reports exact reference, coverage, returned/total
characters and `NextOffset`. Continuation requires that exact URI/revision or a
retained manifest, so external edits cannot silently join two versions. Only a
whole body has `complete=true`; the last fragment alone is not whole evidence.
Missing historical payloads fail without a current-file fallback; a missing or
corrupt published text view is never substituted with a raw view. Retained manifest
members remain readable after live paths move or disappear. These runtime references
are application transport metadata, not model arguments.

Raw views return whole exact bytes up to one MiB, with coverage and payload metadata.
They share the text reader's confinement, identity, mutation lease, unresolved-effect
guards, authority and CAS. Materializing another view of unchanged bytes keeps the
same revision/head. UTF-8 text and raw views share that retained body. Exact reads
require a published matching view; missing/corrupt historical bytes cannot borrow
current files. A retained manifest permits its exact members after move/deletion.
An unmaterialized view is explicitly unavailable, without a hidden read fallback.

Image delivery admits PNG and common 8-bit baseline/extended/progressive JPEG
headers up to 4096 pixels per side, within the same one-MiB bound. The pure Core
`RasterImageHeader` supplies MIME/dimensions and also serves screenshot admission;
it does not decode pixels or create thumbnails. Only an admitted exact image gains
the `image` capability. Other binaries remain metadata/raw resources. The typed
application result carries `ResourceBinaryView`; bytes are excluded from JSON.
CLI emits bytes only with redirected `--raw` stdout, without `--jsonl`. Raw reads
are whole-file, without text offsets. Model discovery does not advertise these
application-only views as model read capabilities; `core.read` remains
complete UTF-8 text. Binary/UI inspection never grants a model write observation.

The browser snapshot uses this exact byte path for both text and PNG/JPEG, with
extension/header MIME agreement for raster assets. HTML image/icon and CSS URL
routes are captured before launch; unsupported/missing dependencies fail explicitly.
Both preview and verify serve the pinned bytes/MIME with `nosniff`. Verification
also rejects incomplete/undecoded HTML images, bounded to 256 elements. This does
not grade image content or establish complete CSS/pixel-rendering correctness.
Context preparation and final acceptance refresh raw dependencies through the same
file owner, so an external image change invalidates a previously passing snapshot.
Neither browser evidence nor raw application reads count as accepted model text reads.

`open` is inert, including for HTML. Neither resource views nor preview append
accepted model reads, alter a conversation or grant file mutation authority.
Preview freezes the existing bounded, coherent web snapshot and opens a fresh
Chromium profile through the same development runner and exact-route server as
`verify`. It serves only captured assets, never the workspace root. It has no
agent/native bridge. Preview-specific CSP sandbox blocks frames, workers, forms,
popups and downloads; CDP denies permissions/downloads and permits only same-origin
GETs, with document navigation pinned to the selected entry. The existing dead
proxy and disabled non-proxied WebRTC policy further constrain browser networking.
Request interception follows the [Chromium Fetch contract](https://chromedevtools.github.io/devtools-protocol/tot/Fetch/).
Diagnostics are bounded to 16 entries of at most 701 characters.

`preview.opened` includes source mode `snapshot`, manifest, captured paths and an
ephemeral URL. The foreground lifetime defaults to 300 seconds, maximum 3600;
the application caller closes it with its cancellation token. CLI Ctrl+C closes
only this viewer (exit 130). Normal expiry returns `preview.closed`/exit 0 after
browser, temporary profile and server teardown. An aborted/closed WebSocket during
a requested observation deadline is classified by the actual tokens: caller cancellation propagates,
own lifetime expiry completes normally. Without a requested deadline, transport
errors remain failures. Missing Chromium returns
`NotAvailable`/exit 4. Browser startup/transport failures return exit 5; `Closed` certifies viewer
lifetime completion, not functional correctness. Preview never publishes a
verification record or satisfies run acceptance. Its URL is diagnostic; the
supported viewer is the owned isolated browser, not a user's existing profile.

The shared development runner delegates Chromium/profile lifetime to the small
`RNAssistant.BrowserHost` process. This framework-dependent .NET 8 helper is shipped
with Runtime/CLI; it has no workspace, resource, model or conversation dependency.
It creates a fresh profile and launches the browser itself. Its private stdin pipe
is held by the caller and is not inherited by Chromium. EOF (including caller
`SIGKILL`) or normal release closes only that browser tree and removes that profile.
There is no persisted PID lookup or global process/profile sweep. The exact-route
HTTP server remains in the caller and its sockets close on caller process loss.

Normal completion awaits the helper; failed/timed-out cleanup is an explicit
failure. The helper has a safety lifetime of 120 seconds for verification, or the
requested preview lifetime plus 60 seconds (at most 3660). It drains browser output
without retaining it. It cannot read or update verification/session records.
Real headless Chromium on Mac covers loss after opening, isolation from another
active viewer and interrupted verification; a controlled process checks loss before
DevTools readiness. Ordinary expiry/Ctrl+C and a published CLI distribution pass.
Simultaneous termination of the helper, OS/machine loss, self-contained packaging
and Windows/Linux behavior are not qualified by these checks; no next-start orphan
sweep is implemented. Existing user browser profiles are never cleanup targets.

This is a development snapshot viewer, not a production localhost application
server. Working previews, additional image/PDF renderers, Office UI integration
remain open. Retained verification screenshots/traces are implemented above.

One resource identity, shared current-state authority, immutable historical evidence
and one model-context compiler serve model reads, HTML and viewers. Reading content
never admits a tool schema, activates a stored package or authorizes a mutation.
Domain owners retain typed guard/dispatch/read-back responsibilities.

## Domain model

### Large document text navigation — 2026-10-14

Current uploaded text/code and extracted Office-document attachments are
resource-only in model requests, including the initial request, preview and format
repair. The compiler excludes their implicit extracted bodies before admission;
the bounded resource index supplies discovery targets, and content enters through
explicit resource reads. Durable originals and their extraction metadata remain
intact. Current image/audio/PDF delivery keeps its existing routing.

Committed attachments of user messages expose a scoped semantic target:
`message attachment: <filename> [sent <UTC timestamp>; uploaded <UTC timestamp>]`.
Core `ChatMessageAttachmentService` derives it from the retained message and attachment
metadata and binds it to that message's exact artifact `ResourceRef`; it creates
no registry or durable alias. The Office prompt index prioritizes the latest input and
discovery returns the same target for locally linked originals. Its Gateway resolves
this target through `ChatArtifactResourceProvider` without enumerating the document
catalog. Unavailable unrelated records therefore cannot block this selected input.
Reads, within-file search, outline and copy share that resolution path.

HTML visual selections from the Office preview use this same staged-attachment
and CAS path. The trusted controller pins the addressed chat's active HTML
artifact revision in attachment metadata and the accepted user-message link;
the bounded JSON body contains DOM evidence and a semantic source title, never
the runtime URI. Intake rejects a draft after the active source revision changes.
The model discovers and reads the selection through `core.find/read/search`, and a
selection by itself is not authority to edit an inferred source file.
The selection DTO, bounded-body admission policy and message/artifact link are
shared Core owners; the Office bridge payload supplies only the Office-specific
source binding. Workspace input can accept a staged visual-selection draft bound
to the exact chat and a retained plugin release in that workspace. The accepted
input event and user message carry the same attachment metadata; the body stays
in the existing immutable attachment CAS. `WorkspaceChatAttachmentResourceProvider`
derives the semantic target from the accepted user message, verifies its artifact
link and exact body, and serves it through workspace `core.find/read`.
Ambiguous targets, missing bodies and foreign selectors fail explicitly. Plugin-frame
capture and composer staging now use this same accepted body; Windows WebView2
injection remains unqualified. Core supplies one source-edit instruction shared by
the Office HTML and workspace plugin authoring skills. It does not establish a
DOM-to-file mapping or grant mutation authority; exact source matching, guarded
patching and visible preview verification remain separate steps.

Workspace/project/plugin chats also accept ordinary files through the same scoped
binary upload and AttachmentStore path (2026-11-03). They no longer copy uploads to
`chat-files/` or insert paths in the composer. The accepted input event and user
message retain exact original/extraction hashes and source links. `core.find`
returns message-attachment targets; `core.read` streams verified extracted UTF-8
into the shared bounded ResourceTextWindow, preserving UTF-16 boundaries, source
truncation and cancellation. Current image/audio delivery uses the existing LlmClient
attachment readers. PDF page selectors and explicit historical media reads in this
Workspace provider remain open parity work; unavailable representations fail explicitly.

The provider still verifies document ownership, committed publication, original
metadata and explicit removal; content reads retain exact hash/length checks.
Missing links/metadata, ambiguous labels and damaged originals fail explicitly;
there is no filename/latest-upload or message-body fallback. Same-name uploads
have distinct targets, and an earlier target keeps its original after compaction
and restart because full durable messages retain their resource links. Runtime
URIs remain outside model projections. Incomplete global discovery still reports
`complete=false`; it does not make explicit message attachment targets unreadable.

Document-owned uploaded text/code, authored text/code files and authored Markdown/Plans retain a deterministic
`artifact-(extracted-)?text-index-v4` view under their exact revision. Its CAS
manifest holds 32,000-character parts, UTF-16 character coverage, line ranges,
Markdig Markdown headings (ATX and Setext, visible title, line, level and parent)
and advisory C#/VBA/JS/TS declarations. The source is
verified through the protected CAS decoder while the index is built incrementally;
no plaintext temporary file, head, second store or read evidence is created.
The index has no configured whole-source byte ceiling; long lines remain addressable by parts. Derived parts remain CAS retention roots. A missing/corrupt part is rebuilt
from the same exact source; unavailable source bytes fail closed.

`core.find` discovers semantic targets under a one-million-character
cross-resource budget; unindexed inline bodies contribute at most 128,000
characters each. A prefix-only negative reports incomplete coverage.
`core.search(target, query)` scans one selected
indexed text completely and returns bounded literal
snippets, a total match count, `scanComplete`, `sourceComplete` and a matching
`partNumber`. A negative result proves absence only when `scanComplete=true`.
`resources.outline(target, fromPart, limit)` pages exact part/line ranges.
Workspace files use the same tool with a workspace-relative `.md`/`.markdown`
target (default `type=file`); bound Office artifacts use `type=office`.
Workspace part numbers paginate the navigation map only: read those files with
`section` or line/character selectors, not the artifact-only `partNumber`.
Markdown navigation uses the same `MarkdownAnalysisService` as the viewer. A
complete parse is bounded to 1,048,576 UTF-16 characters, 4,096 sections and
16,384 links. Larger artifact texts retain their streamed parts and return
`symbolsComplete=false`; workspace structure requests fail explicitly and retain
ordinary text-window reads. Partial source text is never parsed as a complete map. Heading display names are
bounded to 200 characters; `nameTruncated=true` directs callers to source windows
instead of passing the shortened label as a section selector.

The Markdown viewer graph uses explicit links and `[[wiki references]]` from that
same parse. Its lookup stays within the opened document's catalog or the requested
folder of one Workspace. Duplicate names remain ambiguous. An incomplete corpus
or graph budget leaves unresolved destinations pending. The graph is a presentation
snapshot with source lines. Model reads still use the semantic target contract above.

Markdown heading names and code declarations are navigation hints. The code
symbol grammar is deliberately partial (`symbolsComplete=false`), including
minified/very long lines. `core.read` accepts `partNumber` for indexed
artifact text/source and returns at most 32,000 characters with `partCount` and
character-range evidence. A successful selected part reports
`selectionComplete=true` and `complete=false` in the model result; its exact
coverage and `sourceComplete` remain separate. Neither a part nor a
search/outline result grants whole-source mutation authority. Other provider families retain their typed capture and representation contracts,
with the shared context budget governing model text delivery.
Live VBA modules have no indexed outline or `partNumber` selector. Read the VBA
project `structure` for module inventory; read a module's `source` and continue
large sources with `startLine`/`lineCount` using the returned line bounds.
More than 500 lines alone does not force a partial read: bounded probes determine
whether the complete source fits the selected context budget and provider capture
capacity, then an authoritative whole capture supplies the observation. Probed
windows are never stitched into whole-source evidence. Module mutations and
observed source drift invalidate all retained current line windows of that module;
their exact historical bytes and unrelated modules remain available.

VBA source reads also accept `procedure` (case-insensitive name without brackets)
and optional `procedureKind` (`sub`, `function`, `property-get`, `property-let`,
`property-set`), exclusive of other selectors. Office uses `representation=source`;
workspace/CLI uses the same selector on UTF-8 files, or `type=office` for its bound
Office target. The shared Core boundary parser scans the complete exact source for
uniqueness and returns the declaration through its matching terminator, preserving
line endings and Unicode. Output `procedure` identifies the resolved kind, half-open
UTF-16 character span, inclusive line bounds and `conditionalCompilation` status.
It does not evaluate conditional branches or claim VBA compilation. Duplicate
matching declarations, incomplete/cross-branch boundaries and missing names fail
explicitly with `resource_procedure_*` errors; line/character reads remain available.

Only the selected procedure must fit the configured model read budget; there is no
new module/file size ceiling. Live VBA reuses its authoritative whole capture;
workspace files scan retained UTF-8 bytes with bounded buffers, then extract from
that same revision without recapturing the live file. Evidence retains only the
selected body and exact character coverage. Model `selectionComplete=true`,
`complete=false` and `sourceComplete=false` remain distinct even when the procedure
spans the entire source. A procedure read never grants whole-source overwrite
rights; existing full-module mutation preparation and replacement are unchanged.

JSON file artifacts, complete JSON text attachments and workspace UTF-8 files
support `representation=tree` with
an explicit [RFC 6901 JSON Pointer](https://www.rfc-editor.org/rfc/rfc6901)
(`pointer=""` selects the root), `depth` (default 1) and zero-based `offset`/
positive `limit` over the selected node's immediate children. The common Core
scanner consumes one exact revision through paged Gateway text or verified file
bytes; source length has no selector ceiling. Returned nodes contain canonical
child pointers, type, scalar preview and child count. `totalChildren` and
`nextOffset` support further pages; `depth=0` returns only the selected node.
Escaped `~0`/`~1`, empty and whitespace-bearing keys remain exact. Duplicate
keys along a pointer or among selected object's children, missing pointers,
incomplete sources and invalid JSON fail explicitly. Numeric previews are marked
`valueExact=false` because the JSON parser can normalize numeric lexemes; use
source text windows when original spelling matters. An oversized selected tree
fails against the model read budget with a narrower pointer/depth/limit hint.
Shared context and other service artifacts cannot use this selector. This is a
navigation view, not a raw JSON rewrite surface. Evidence keeps the
exact source revision, `json-path` coverage with selected child range, requested
depth and distinct selection/representation/source completeness; it never grants
whole-source mutation authority.

Complete YAML `.yaml`/`.yml` artifacts and workspace UTF-8 files use the same
`representation=tree`, pointer/depth/child paging and exact-revision read path.
The tree declares `format=yaml` and retains `yaml-path` partial coverage. Mapping
keys are decoded scalar text, with `~0`/`~1` pointer escaping; scalar values are
decoded previews (`valueExact=false`), not YAML schema-resolved values or original
source lexemes. Duplicate keys on a selected path, aliases needed by the selected
path or view, plain merge keys and complex keys in traversed mappings, and multiple
documents fail explicitly instead of choosing or expanding a value. Unselected
aliases are skipped; they do not become evidence for referenced content. Raw source
windows remain available.
The only size bound is the model output budget; source parsing itself is streamed.
Provider-specific tree views remain separate work.

Within-target search requires an advertised `text` or `source` representation.
A VBA project exposes its component inventory as `structure`. Use
`core.search(scope=vba, query=...)` for literal or regex matches across modules.
Use `core.find(scope=vba, query=...)` to discover modules by name or content,
then pass a returned module target to `core.search` to narrow the search.
Project discovery and tool guidance expose this route. A structure-only target
fails with non-retryable `resource_search_unsupported` and actionable guidance
before a text read; it is never silently searched as a different scope.
A renamed or removed VBA module target returns `resource_target_not_found` with
`core.find(scope=vba)` as the recovery route. When a session's last
complete source observation is stale, a later partial read does not refresh its
rename guard; observe the complete current source before retrying.

Agent `core.write` creates a text/code file with an explicit extension;
`resources.copy` creates an independent authored `File` from an exact complete
uploaded or authored text source; `core.patch` replaces
unique non-overlapping structured substring edits on the selected current authored revision,
using `targets: [{target, edits}]`. Every target
prepares before writes; sequential execution retains per-target partial/unknown facts.
Copy requires an explicit `destination` such as `file: report.md`;
the rename does not alter the source bytes.
Call arguments must fit model context; runtime identities remain hidden. There is
no separate 32,000-character edit ceiling. Copy retains source
provenance and exact bytes; patch preserves supported UTF-8/UTF-16/UTF-32 encoding,
BOM and untouched line endings, rejecting unroundtrippable text. The runtime
checks the selected head before dispatch and verifies the complete new CAS bytes
at read-back before publishing a new immutable version. Unknown possible effects
are not replayed. The model receives the semantic mutation result; retained hunk previews belong to UI, while
the original bytes, hashes and exact references remain runtime evidence. Large
authored files use the same indexed parts for subsequent reads/search/outline.

The shared layer currently owns identity, exact revision, view capabilities,
coverage (`character-range`, `line-range`, `page-range`, `cell-range`,
`record-range`, `json-path`, `yaml-path`), bounded reads and cursors. JSON/YAML
tree is a typed selector for complete structured text, not yet one provider-wide
navigation contract.
`resources_outline` is an indexed document-text operation. PDF attachment and
workspace PDF text can now be read through `core.read` with
`representation=text` and zero-based `pageIndex`; optional `startChar`/`charCount`
select UTF-16 text within that page.
`startPage`/`pageCount` instead selects consecutive complete extracted page texts
within the current model read budget. The response reports the requested interval,
the actual exclusive-end `page-range`, `selectionComplete`, and `nextPageIndex` when
another page is needed. If the first page cannot fit, the read fails explicitly;
use `pageIndex` with `startChar`/`charCount` to continue within that page. Range
and page-local selectors cannot be combined.
Office and workspace/CLI use one Core admission rule for PDF page selectors:
only target, optional resource type, text representation and the selected page
or range/window fields may be present. Extra structural or other selectors fail
with `resource_page_selector_invalid` before provider read.
Both providers re-extract the selected page or pages from the hash-checked original of the
exact revision, independently of the flattened extraction and `PageTextLengths`.
The result reports page-local `character-range` coverage, page count and separate
selection/whole-source completeness. A parent `page-range` is reported only when
the complete extracted page text was selected; a partial window is identified by
its `pageIndex` and page-local coverage address. It never treats
extracted text as proof of visual or scanned content. The automatic first page
window is bounded by the model context; explicit windows can continue through
`totalCharacters`. Page views retain distinct CAS keys from flattened `text`.
Range views also retain distinct CAS keys; coverage proves only the returned
extracted pages and never the complete visual PDF.
Accepted page/window and range reads carry the stable PDF content-order
extraction profile and original page count in `ResourceReadMetadata`. The
enclosing evidence supplies the exact original revision and actual coverage;
requested coverage records
the caller's page/window intent. Together these facts identify the derived
text without treating extraction as OCR or visual completeness. Older evidence
without a profile leaves extractor provenance unknown.
PDF rendering remains an application data-plane view. The CLI Office binding
uses the direct Office model-read schema with a required `type=office` discriminator,
including the same page, section, tree, table, procedure and text-window alternatives.
Office discovery uses one Core query contract in the direct tool and workspace/CLI
binding. The bound route adds `type=office`, defaults to its pinned `document`, and
admits only `document`, `selection` and `vba` scopes; both routes limit a nonempty
query to 500 characters. Other Office discovery scopes remain available only in
the direct document chat.
General navigation and available-view discovery
across providers remain open.

`sourceComplete` distinguishes a complete retained text representation from a
complete original. A clipped extraction or PDF with unextracted pages cannot
produce whole-source evidence even when all retained text was read. Model result
projection exposes semantic targets, typed bounded content fields and the actual
`coverage` kind and coordinates for a read. Final transport projection also retains
`sourceCoverage`, `sourceEndChar` and `sourceTotalLines`, when supplied, so source
coordinates and continuation bounds reach the model. Successful `startLine`/`lineCount`
and zero-based UTF-16 `startChar`/`charCount` reads also report
`selectionComplete=true`: every existing character in the requested interval was
returned, including when it reaches EOF. A character range that splits a surrogate
pair is rejected; an automatic first character window may shorten its end by one
to preserve the pair. `complete=false` still denies whole-representation observation;
`complete=true` on an explicit subresource covers only that target, while
`sourceComplete` concerns the original source. Exact `rna://` references,
revisions, cursors, source hashes and
the internal `offset` remain runtime-only. Literal URI-shaped text inside source,
snippets or headings is preserved as user content, while operational envelopes
are sanitized.

Model `table` reads report requested `offset`/`limit` as `requestedOffset`/
`requestedRows` and actual `record-range` coverage. `selectionComplete=true`
means the returned rows fill the requested window through its limit or EOF;
byte-bounded early stops report false. Model `complete=false` for every bounded
table page, including a terminal page with provider `Complete=true`: a completed
row window is not a whole-resource observation. The table's `totalRows` and
actual coverage give the next safe offset.

Accepted `core.read` results in Office and workspace/CLI retain typed
`ReadMetadata` on the existing immutable `ResourceEvidence`. It records requested
line/character/row coverage (with table path/fields), JSON Pointer child range
and depth, section/part or procedure name and optional kind,
actual parent-source coordinates when supplied, and separate nullable
`selectionComplete`, `representationComplete` and `sourceComplete` facts from the
read projection. Actual target coverage stays on `ResourceEvidence.Coverage`.
The same metadata can retain a read-time snapshot of provider-reported kind,
MIME, physical byte length, representations, general capabilities and typed view
bounds. The shared Office and workspace/CLI handlers use the accepted result's
descriptor; they do not query a live provider during context compilation or
Inspector display. This snapshot describes claims made at that read, including
application-only views; it proves neither current view availability nor model
readability, transformation provenance or token cost. Missing fields in older
traces remain unknown.

For a selected saved request, the Inspector may look up retained view metadata
for names in its exact observations and read-time descriptor, within the same
authorized authority scope. This finds at most one retained coverage variant per
name. A separate paginated inventory lists every registered view/coverage variant
for the selected exact revision in that scope, in append order. The first page's
`snapshotCount` bounds later pages, so views registered after it appear only in a
fresh inventory; the Inspector displays one page at a time. Pages expose coverage,
payload-registration and part count as metadata; they do not read the live
provider or authenticate CAS bytes. An omitted name is unknown, not proof that
a live provider cannot read it. Explicit checks verify the revision payload,
one known-name view or one selected inventory variant by ordinal and the pinned
first-page count. The runtime resolves that
variant again in the authorized exact revision, then verifies its payload and
all retained parts by full hash and length without accepting CAS addresses from
the UI. Checks record transient per-body status and check time; a valid view does
not establish currentness, semantic transformation validity or delivery to the
model.

For a registered `text` or `source` view with an explicit UTF-8 `text/*` MIME, or a
`tree` view with an explicit UTF-8 `application/json` MIME, one payload and no
parts, Inspector reports a baseline estimate for that retained body's bytes:
`ceil(byteLength / 4)`. Office and workspace tree reads retain their selected JSON
view with this MIME even when the source is YAML. The same estimate appears in
known-name metadata and each inventory variant. This uses the existing raw
text-token heuristic without model calibration; it is not the serialized tool
message or total prompt cost. MIME and length are retained metadata claims until
CAS verification, and the estimate does not establish live availability or
delivery. Indexed/multipart, binary, non-UTF-8 and unclassified views keep an
unknown token estimate rather than treating their metadata payload as model text.
An accepted text-serialized `core.read` with one exact evidence link can also
show an estimate for its whole serialized model-facing tool message in the saved
request trace. This is request-specific and includes the tool-result envelope;
it does not turn retained-body estimates into prompt costs or split a message
among multiple views. The [conversation contract](conversation-protocol.md)
defines its attribution guard.

An adaptive first window retains the original whole-read intent rather than
rewriting it to the provider's chosen window. Completeness of that chosen fragment
does not prove completion of the original whole-read request. EOF can shorten
actual coverage while completing an explicitly requested interval.

These facts flow through saved evidence and request diagnostics; they do not alter
the existing `Complete`/coverage/currentness checks used to authorize mutations.
Old observations without the metadata remain unknown. Context-claim binding and
fork copying preserve known metadata; a new sliced observation never inherits
the completeness of its previous whole-body observation.

Model `core.read` may select an exact unique visible ATX or Setext heading with
`section` and `representation=text` for document Markdown/Plans, complete uploaded
Markdown, authored Markdown files and workspace `.md`/`.markdown` files. The same
Markdig parse computes nested section ends and ignores heading-like fenced code.
Duplicate visible titles remain ambiguous; use source line/character selectors.
Workspace selection captures once and reads its range from the same immutable
bytes, even if the live file changes while parsing. This uses the same provider/authority/evidence path and retains only
character-range coverage, even for a complete selected section. It cannot satisfy
a whole-resource refresh requirement. The model result reports
`selectionComplete=true` and `complete=false`; exact runtime evidence may mark
the selected section complete, but its character-range coverage still prevents
whole-resource authorization. Bounds, unsupported sources and ambiguity
fail explicitly; see [Artifact Library](artifact-library.md#implemented-markdown-section-reads--2026-09-08).

Sent originals now have `DocumentArtifactStore` as their immutable publication
owner in the existing document authority journal and CAS (artifact slice 1a).
The retained metadata view roots original/extraction payloads; chat projections
hold links only. `ChatArtifactResourceProvider` projects these records for Gateway
discovery and exact viewers independently of the origin chat. Historical `chat`
in the URI provider namespace does not imply conversation ownership: these refs
carry `DocumentAuthorityId` as owner, and descriptors expose document scope.
Original and extracted payloads must pass CAS integrity verification before any
revision or head is published; availability metadata alone is insufficient.
`DocumentArtifactStore.Read/List/InspectMetadata/InspectMetadataList/SnapshotHistory/IsRemoved`
accept immutable `ConversationMetadata`, not a conversation aggregate. Exact ownership,
publication barriers, revision/body matching, removal and unavailable-record behavior
remain with this owner. Office/Workspace callers capture the existing six scalar
values; neither history nor run state enters these reads. Identity helpers share
their validation with live callers. This metadata does not grant mutation authority.
Message pages and full loads share scoped resource metadata/removal projection.
Pages retain selected heads, detached membership, exact cards and source-existence
tombstones without constructing a conversation aggregate. They hydrate chart and
compaction presentation, but leave HTML workspace/body recovery to full editor loads.
Artifact metadata/history enumeration remains; this is not resource pagination.
New Plan snapshots and per-Plan logical heads are also document-owned (2026-09-08).
The existing mutation observer prepares the selected exact base and publishes
snapshot/head read-backs together; chat persistence follows publication and keeps
selection only. Current reads depend on the logical Plan head. Native binding v3
rejects stale selection before dispatch; chat clear/fork no longer publishes a
conversation Plan head. The CLI Plan slice (2026-10-05) extends the same owner to workspace
scope: `ChatArtifact.WorkspaceId`, never a fabricated document identity. Shared
Core Plan preparation/retention/publication owns both document and workspace
lineages; the Office wrapper retains its gate. CLI semantic Plan reads use exact
CAS snapshots and logical-head dependencies through the same frozen compiler.
Current title reads select their exact version; historical reads do not. Chat
projections retain links only. This service artifact path does not yet turn Plans
into mounted `.md` source files. File-backed authored resources, other independent
Markdown ownership and their workspace UI remain pending under
[Artifact Library](artifact-library.md#authorized-document-ownership-cutover--2026-09-07).

`ResourceIdentity` is logical identity; `ResourceRef` adds an exact revision.
`DocumentAuthorityId`, runtime binding and physical locator are separate identities.
A revision ID is not a content hash. Restoring equal bytes creates new lineage
with Parent/RestoredFrom while the existing CAS deduplicates bytes.
VBA journal preparations record the exact known preimage resource when proven.
Restore pins that origin before confirmation, or pins the independently captured
backup resource itself. Equal hashes never select a historical origin.
Unknown heads never advertise an old revision as current. Explicit document artifact
removal publishes typed `HeadKnowledge.Removed`, with no current revision. Discovery,
attachment and mutations exclude that logical identity; immutable historical
publication evidence remains retained. Exact semantics belong to
[Artifact Library](artifact-library.md#document-artifact-removal--2026-10-13).

Descriptors separate physical type, capabilities, views, coverage, schema/mapping
refs and dependencies. `ResourceCoverage` qualifies the observation; a transport
batch is not a complete source. Core contracts live in `Resource*Models.cs` and
`ModelContextModels.cs`. `PayloadRef` is durable; `ResourceLease` is transient access.

## Providers

`ExternalBrowserResourceProvider` serves one chat-owned live page and its retained
observations in the Office Gateway (`scope=browser`) and standalone Workspace
(`type=browser`). Discovery reads metadata. Native capture checks the
exact owner/document generation and marks `sourceComplete=false`.

External Browser research (P6g, 2026-11-11) uses the existing conversation authority
and CAS. Each live read publishes an immutable observation with bounded semantic
text, native capture time, page title and source URL without credentials/query/fragment.
The live page head remains the action guard; the immutable observation records its
exact provenance through an `immutable-snapshot` dependency. Navigation and uncertain
live effects do not discard captured historical facts from model context. Context
budgeting and CAS validation remain unchanged.

`core.read` returns a semantic `Browser observation: <UTC capture time>` snapshotTarget;
`core.find` discovers retained source metadata. Exact retained reads work after close
or restart, fail on missing/corrupt bytes and never recapture a website. A historical
read is marked `browser-observation`. Live `inspect` binds text and media to one
immutable observation with independent hashes. Typed explicit-read and after-action
provenance can authorize input when the corresponding view reached the model.
PNG and completed download bytes use the existing CAS and resource data plane.
Native download completion publishes the exact resource in its original conversation.
Inspection reports the published reference when the page is still available.
[Browser contract](browser/03_CONTRACTS.md#визуальный-ввод--2026-11-25)

Core `ResourceProviderRouter<TProvider>` owns canonical provider registration, selection
and URI routing for Office and CLI. It is a router, not the common find/read contract.
`ResourceGatewayService` owns Office-specific
authority, publication, guarded reads and bounded projections; the workspace file
provider delegates discovery/read/frozen authority to `WorkspaceFileService`.
Registered Office owners are chat artifacts/attachments, bound Office
document/VBA, Excel ranges/formulas, conversation state/definitions, typed context
and catalogs. `ContextResourceProvider` discovers attached supplied data in the
conversation scope and Office observations in the exact bound document scope.
Instructions/untyped notes are not resources; display previews never supply bodies.
Whole-read assembly preserves absent text for body-free metadata views. Retaining
tool evidence must not replace a published null payload with an empty-text CAS
payload for the same revision/view/coverage.
HTML data bindings expose disjoint complete, structural and page-view argument
shapes. Structural paths are limited to `$` and explicit object properties; Excel
search scopes remain discovery evidence and cannot substitute for range/table/name
tabular sources.
Model-facing discovery marks Excel search scopes as discovery-only and points value
reads to range/table/name targets. Oversized search reads carry the same explicit
recovery route and prohibit an unchanged retry.
`core.find` projects only representations accepted by
`core.read`; application binary views (`raw`, `image`, thumbnails and
PDF renders) remain on runtime descriptors but are not model read offers. Discovery
also exposes reported MIME and byte length when known. These are source metadata,
not measured token cost, verified bytes or an observation.
`ResourceSnapshotReadService` reads state/context and retained Office views from
whole captured views or the canonical revision payload. Partial views cannot substitute for whole bodies;
continuations bind logical revision and URI/view, never an equal content hash.
Exact historical reads retain access after drift/removal without moving heads.
Gateway Office continuations require an exact logical reference and reject
cross-revision, URI/view or old hash-bound tokens before provider dispatch.
`ResourceAuthorityService` translates the logical token to the retained physical
view guard only inside dispatch, validates the provider continuation and returns
a logical token. It owns no second cursor/head store. Available exact Office views
use the common snapshot reader even for the last known head; fresh head reads still
observe the provider. Missing/corrupt retained CAS never falls back to live bytes.
An exact revision with only prepared metadata cannot borrow another revision's head
or cached index to become readable; copied context becomes readable after the
owning atomic fork publication.
`ResourceGatewayService.Binary` captures CAS image/thumbnail/PDF-page views using
the existing renderer owners. Providers retain interpretation/materialization.

VBA component source capture now retains the complete bounded source already read
under the document gate in the existing CAS. A returned page still has partial
coverage; the retained whole view enables later exact reads without another COM
read, even after external drift. New unpinned reads still capture live source and
publish its current logical revision. Truncated captures never acquire whole-view
coverage, and corrupt retained bytes never fall back to current Office content.
`VbaEditorResourceService` uses this same Gateway capture and shared download data
plane: `getVbaModule` carries typed metadata and an exact resource reference, not
source code inside `ToolRunResult.DataJson`. The editor only enables complete,
integrity-checked code and keeps the normalized VBA write guard separate from the
raw CAS/transport SHA-256. See [VBA journal](vba-mutation-journal.md#editor-source-reads).
Equal normalized guards do not certify equal immutable bytes: a fresh complete
capture with changed line endings receives a new logical revision. Repeated exact
bytes retain that revision; historical LF/CRLF snapshots are never rewritten.

Model discovery/read uses `core.find/read` with runtime-resolved
semantic targets and exact internal references/continuations. Live document/VBA
search providers return typed, non-serialized scan captures independently of matches.
For HTML, `structure` belongs to the workspace root and lists members; an exact
`HTML file` target exposes complete `source`. If a model requests `structure` on
that file target, the model-facing reader explicitly returns complete `source`
and reports the actual representation. Other unsupported views still fail.
HTML discovery enumerates current workspaces in the document, independently of chat
selection. `html.workspace.create {title}` creates a named empty logical workspace.
Its stable working target uses the first publication's title and timestamp; file/data
targets retain their name and creation timestamp under that parent. Model mutations
resolve this explicit workspace into an operation-local typed command, never a UI
selection. `html.data.write/bind/freeze` and `html.assets.import/publish` require
`workspace`; `html.assets.list` remains a global catalog read. New file writes need
an explicit workspace parent. Ambiguous short targets fail without choosing a tab.
Origin lookup scans only the first-revision URI range (at most 1,000 heads), excluding
exact member heads created by reads; they cannot become extra workspace origins.
Refresh-required failures supply the complete discovered target usable by `core.read`.
`snapshotTarget` uses an `HTML snapshot:` parent and remains read-only, pinned to
retained bytes after edits, deletion and restart. Historical lookup is bounded to
1,000 snapshot metadata records; current HTML discovery to 4,000 metadata records.
Missing bodies, ambiguous labels and incomplete metadata fail explicitly.
Current file evidence depends on the file's published logical head. Verified
changes advance the affected file head; equal unchanged siblings retain theirs.
Delete/recreate advances member authority even with equal bytes, and restore
advances affected heads. Older publications without file heads conservatively
depend on the aggregate until that file receives a verified publication.
This projection does not rewrite retained structure bytes or move logical heads.
Ordinary filename/content discovery still searches current members; an exact
qualified HTML query is a point lookup into retained snapshots. `backups` is the
VBA journal scope, not HTML workspace history.
Whole-file HTML replacement requires a complete source observation shown to the
model in an accepted request of the same run. The guard checks the stable file
member identity and exact content hash, so later context reduction or changes to
other workspace files do not force another read. A changed file, another run's
observation, or a read excluded from model context cannot authorize replacement.
Verified HTML writes attach complete current member source observations from the
published aggregate snapshot. The next accepted request carries those file bodies
and their currentness evidence, so a following whole-file replacement can use the
source the model has just seen. The conversation compiler applies the same source/text
carry-forward rule to VBA and document-authored text resources; an older revision is
excluded when the authority head or dependency changes.
For a single complete source that cannot fit the request budget, the compiler keeps
the successful operation/effect receipt and a `bodyIncluded=false` observation
notice with a bounded-read recovery action. Omitted bytes confer no whole-source
write authority; they remain in local CAS. Other request/invariant budget failures
remain explicit and do not silently trim user instructions or task state.
Office `core.read` accepts `startLine` (1-based) plus `lineCount`
(positive), or `startChar` (zero-based UTF-16) plus positive `charCount`, for
text/source. Each excerpt must fit the configured model input budget. This uses the
provider's bounded capture when available: Word main-story ranges and PowerPoint
slide/notes text use character windows, while live VBA uses line windows without
materializing the complete module. These live windows retain exact coverage and
source continuation bounds. For very long VBA lines and other text providers, character selectors slice the
existing revision-pinned complete snapshot. Internal capture does not grant whole observation. An excerpt selector cannot be
combined with other selectors. Semantic metadata projections such as a
workspace root/shared-context archive cannot be bypassed with bounded text reads.
Character windows can split a long line where that provider exposes them; live VBA
currently requires a line window to fit the per-read character budget. The configured
model input budget chooses whole text or an automatic first window; per-call
selector bounds and provider-specific capabilities remain distinct from source size.
An exact domain target query such as `Sheet!A1:B20`, `Excel table: Sales`,
`Excel name: Sales`, `Word range: 0:100`, or `PowerPoint slide: 2` is a point
lookup: it resolves that target without scanning unrelated resource catalogs or
inheriting their availability. Provider descriptors retain canonical record paths
as runtime-owned routing. Model and HTML structured reads omit `path` for those
targets; runtime applies the canonical value, while a conflicting explicit value
is a no-effect `Replan` rejection.
Current `document:` and `selection:` targets are singleton point lookups too; their
resolution does not enumerate Excel ranges, tables or defined names. All exact Tool
Result resource references, including produced resources and `relation=result`,
remain durable/runtime evidence and are removed from every model projection.
Generic result prose/data also cannot carry runtime `rna://` values into the model;
semantic discovery is the only continuation path.
Gateway publishes each captured view through the shared authority before binding
bounded match evidence to that exact logical revision. Zero-match scans therefore
publish observed drift too. Complete captures stay in the existing CAS for historical
reads. A complete VBA module scan publishes its full source even when only a short
snippet is returned. A partial scan retains its actual coverage. Backup searches
can retain an already-materialized whole body separately from scan coverage.
Metadata-only discovery neither reads nor publishes source bodies;
it may advertise an existing authority head, never a provider hash as a revision.
Discovery consumes ordinary list continuations before claiming completeness.
`Truncated=true` on a terminal provider page remains incomplete source coverage,
even when a query leaves only one or zero matches. A later complete provider cannot
erase that flag. `complete=false` reports incomplete coverage; `unavailableScopes`
reports unavailable sources. An empty result proves absence only when `complete=true`.
The internal `Empty` and `Partial` conveniences are derived, not independently stored
flags; the model receives neither these duplicates nor `refineQuery`.
Artifact search reports incomplete coverage for a bounded text prefix, truncated
attachment extraction, unavailable expected source, or an unscanned remainder at
the result limit. A missing attachment text read is not converted to empty text.
Artifact/member search matches retain the creation timestamp needed to reconstruct
the exact semantic target even when the item lies outside the bounded list.
The prompt working set admits only complete, JSON-quoted semantic targets within
the whole-index token budget; shown counts reflect admitted rows and omitted
resources have a `core.find` recovery route.
The generic semantic-target resolver refuses incomplete enumeration with
`resource_scope_incomplete` rather than assuming the observed name is unique.
Explicit `message attachment:` targets instead resolve the selected message's
committed original directly, with the binding and original guards described above.
A `document: <title>` target is resolved against the live document provider's
explicit document kind; the exact returned target/title and bound-session guards
still apply. It no longer enumerates unrelated Excel names/tables or artifact
catalogs to establish document identity. Other domain-owned target resolution and
already pinned exact reads retain their own admission rules.
A mutable semantic
target captures its current head on the first read, then pins all internal pages
to that exact revision; it cannot get stuck on discovery's previous observation.
The `catalogs` scope discovers definitions without execution admission.
`CatalogResourceProvider` serves committed metadata, exact skill bodies/reference
Markdown and tool-source JSON children, including historical publications. Its text continuations bind publication
revision plus URI/view through the shared exact cursor rules, not payload hashes;
equal-byte publications/restores remain distinct. Capability reference `action=next`
reconstructs the same logical cursor from durable evidence. Catalog children have
no synthetic heads: the common reducer checks their immutable identity and exact
root-publication dependency. Open leases remain pinned after publication changes.
Model-facing semantic targets are opaque labels copied verbatim from
`RUNTIME_CONTEXT` or `core.find`; they never use a `scheme://` form.
The shared resolver rejects every URI-shaped target (`rna://`, retired `vba://`,
`cas://`, file/network URIs and equivalent schemes) before provider or Office
access. Current-history validation applies the same rule to resource reads, HTML
data bindings and VBA backup restores; retained calls containing such targets are
explicit reset-only, not replayed or silently translated.
`CatalogPublicationService` proves visibility from canonical authority commits,
never prepared metadata alone. Catalog reads preserve the shared reader's missing
and integrity errors. Historical reads neither activate a generation nor
heal Unknown authority. Each member read hydrates its root once; public root
projection remains in the catalog owner. Remaining domain-specific read consumers
are tracked below.

Model source inspection now discovers host-visible `tool source` targets through
`core.find` and reads those same catalog children through
`core.read`. It records publication-dependent resource evidence, not
callable admission. The direct authoring-file reader is removed; exact snapshots
and generic bounds are shared with the Library. See
[Model source reads](tool-library.md#model-source-reads).

Prompt inspection uses the same provider: metadata-only keys lead to exact field
children of `prompts` and the source-owned `prompt-defaults` publication. The latter
is captured once at builtin publication, not regenerated on read. Bounded individual
values carry their exact root dependency; current-settings drift cannot replace
published text and reads cannot activate/reset defaults. The direct model settings
reader is removed. Bounds, fields and save authority belong to
[Published prompt inspection](conversation-protocol.md#published-prompt-inspection).

`PromptEditorResourceService` reuses those exact field snapshots for selected UI
source reads via shared downloads. Initialization/settings DTOs expose only controls
and prompt refs; dirty field batches use the same single-use upload service before
the existing guarded settings writer/catalog commit barrier. There is no inline
settings-body fallback or second publication owner. Bounds, stale-draft preservation,
explicit reset/review and cancellation belong to
[Prompt editor transport](conversation-protocol.md#prompt-editor-transport).

`SkillEditorResourceService` uses that published catalog and exact Gateway/CAS
source for Library core/reference editing, including read-only built-ins.
Catalog DTOs contain body metadata only; opening a source pulls its text through
`readSkillSource`. This one read action carries metadata and
a shared bounded download lease, not Markdown or a whole package. It reserves
capacity before hydration and requires the displayed package revision; no authoring
file fallback or model observation is created. Complete-source/read-only, cache
conflict and existing save-guard rules belong to
[Skill Library](skills.md#editor-source-reads). Metadata-only edits explicitly
preserve the guarded body without fetching it. The same owner consumes core batches
and reference upserts as bounded typed UTF-8 JSON through the existing single-use
upload route. Bridge write controls carry only chat/lease/hash; structural/body
validation precedes the existing sequential guarded authoring/commit path.
No upload publishes a resource or creates model evidence. Limits, cancellation,
partial outcomes and draft rules belong to
[Skill mutation uploads](skills.md#editor-mutation-uploads).

`ToolEditorResourceService` reads metadata-addressed Library source through the
same Gateway/CAS and shared bounded download. Custom and source-owned built-in
tool children depend on existing catalog publications; document-local tools prove
their exact live VBA component refs, with no second document catalog authority.
All outgoing Library DTOs omit source bodies. Hydration, draft conflicts and
selected-source cache rules belong to [Tool source reads](tool-library.md#library-source-reads).
Generated builtin human documentation now shares this owner: publication captures
source-owned policy-derived Markdown into CAS parts, and exact `/documentation`
children are read without Office access. UI controls carry only metadata and a
bounded download; generated bodies never enter callable registrations or compact
catalog projections. Bounds, comparison-only verification, cache and cancellation
rules belong to [Tool documentation](tool-library.md#human-documentation-without-model-context-cost).
The same owner consumes the single-use upload route:
ordinary Save and save-before-VBA-install send chat/lease/hash-only
controls and one bounded typed batch. Existing Tool authoring, catalog commit and
document access owners retain their responsibilities. No upload grants execution
or publication authority. Bounds and verified-prefix/draft rules are owned by
[Tool Library](tool-library.md#library-mutation-uploads).

## Excel Power Query resources — 2026-11-16

Owner: the existing `ExcelResourceProvider` and shared mutation gateway in Office;
`IExcelPowerQueryBackend` is an optional bound host capability. The COM implementation
belongs to OfficeHosts, and both dispatched and UI-thread adapters preserve that
optional backend. Core owns only the common resource/evidence protocol.

`core.find` in document scope discovers compact `excel-query` metadata without
capturing every M definition. Filter by the query name or use `query="Excel query"`
for a bounded list. Copy the exact `Excel query: <name>` target. Query
names retain their spelling; the runtime creates document-scoped identities and
revisions. An M definition, its connection/load configuration, an execution
generation and an output table remain different facts and resources.

Source reads set `rawContentIncluded=true` for the delivered M body while keeping
their exact whole/partial coverage and completion flag. The shared model context
owner can therefore carry that observed text into the next accepted patch/write;
metadata views and source validation do not gain M-body observation authority.

| View | Observed content | Execution |
|---|---|---|
| `source` (default) | Exact M text with common revision-bound paging, source selectors and CAS retention | None |
| `metadata` | Name, description, source length and actual host capabilities; return type remains unknown | None |
| `bindings` | Exact connection matches, worksheet table targets, observed dimensions and completeness/ambiguity | None |
| `dependencies` | Name/dependency/source-access analysis remains `not_checked`; this read does not invoke the optional syntax analyzer | None |
| `status` | Session-owned native operation state, native observation time and exact completion evidence | Observer read; no COM probe or refresh |
| Loaded `Excel table: ...` | Existing table/range resource and bounded values | None |

The source identity is `rna://excel/<document-authority>/query/<exact-name>`;
status has its own `/status` child identity. These addresses are runtime-only.
The status read has a deliberate fast path before live COM target resolution and
the document gate: a synchronous native refresh can hold the STA. A recent status
serialization is not presented as a new native probe. Source/metadata/binding/data
reads retain the normal exact-session gate.
Resolving the status child inspects only cached session metadata and does not
confirm that the native query still exists. The common data plane reads its
current observer snapshot without COM; an exact historical status revision uses
the shared retained view only and never falls back to a current observation.

`excel.query.validate(kind=source)` captures an exact source revision through this
same reader/CAS path, then analyzes it outside the document gate with the optional
fixed offline parser. Bounded diagnostics refer to that snapshot, not implicitly to
later M. `sourceMatchesCurrent=false/null` exposes changed/unavailable live source.
The returned source refs preserve provenance; the validation tool does not deliver
the M body or grant a whole-source overwrite observation. A syntax pass does not
prove name resolution, dependency coverage, source access or evaluation. Mere
source/metadata/dependencies reads do not invoke the parser.

Existing M is edited through `core.patch/write` and the private
`excel.query.source.write` owner. It captures source/native identity during
preparation, pins the binding version used for known affected table identities,
rechecks them at dispatch and reads back exact `Formula` after the
setter, including a safe read-back after a setter exception. No-op still checks
native identity. The shared journal/CAS owns preparation, terminal facts and
source revisions; no query-specific durable store is introduced. A source change
invalidates known dependent output observations without refreshing them.
The guards are not an atomic compare-and-set against a human or another add-in.

Catalog capture is bounded to 1000 queries; an M capture is bounded to one million
UTF-16 characters. Discovery preserves incomplete coverage. Exact source reads use
the existing model/context budget and common excerpts; a partial read does not
authorize a whole overwrite. Native binding metadata omits credentials, connection
strings and COM identities. Exact requested M is document source and can itself
contain sensitive literals; metadata discovery does not hydrate it.
The current semantic/URI route accepts names up to 255 characters, preserves
Unicode, internal spaces and case, and explicitly rejects boundary whitespace,
control characters, slash/backslash and dot-only path names. Unsupported names
are not silently trimmed or redirected to another query. Catalog discovery keeps
supported entries, counts omitted unsupported names, and exposes incomplete
coverage with the name-rule reason. Direct supported query targets stay readable.

`excel.query.create/refresh/load/validate` are described in
[Tool Library](tool-library.md#excel-power-query--2026-11-16). Native load targets
are resolved from actual objects and the exact Mashup `Location`, never from a
`Query - ...` label. Dynamic dependencies are not fully known, and status does not
prove current external data or business correctness. Windows Excel/STA behavior
remains a separate qualification gate.

## Excel range reads

`excel.read_range` is removed from catalog, native bindings and the Excel core pack.
Model/manual callers use `core.read` with an explicit semantic target
such as `Excel range: Data!A1:B4`: `text` returns values, `formulas` formulas,
`structure` the existing domain-owned profile, and `table`/`records` bounded rows.
Excel marks returned value and formula text with `rawContentIncluded=true`.
The context compiler credits the observation to the next call only while the
delivered body is visible and its revision is current. Coverage still limits
which cells the observation describes. A verified no-op in another chat keeps
the observation current. An uncertain change invalidates it.

When sheet and A1 address are known, the caller can form this exact range target
and read it directly; metadata discovery is not required first. A search tool is
for locating text, not enumerating values from a known range.
Generated range targets use Excel single-quote syntax, for example
`Excel range: 'Sales Report'!A1` or `Excel range: 'O''Brien'!A1`.
The quotes delimit the reference; doubled internal apostrophes decode to one
literal apostrophe. Separate `sheet` fields and host-enumerated names remain
literal, including spaces and quotes. Double quotes are not alternative reference
delimiters. This follows Microsoft's [cell-reference grammar](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oe376/e531ebe0-a152-4978-a876-28e2a68f746e)
and [worksheet-name rules](https://support.microsoft.com/en-gb/excel/rename-a-worksheet).
Resource URI segments preserve significant boundary whitespace: `Sheet` and
` Sheet ` are distinct identities, with spaces percent-encoded. Whitespace-only,
dot and slash-containing segments remain invalid; providers own semantic names.
Discover used ranges through `core.find`; omitted active-sheet/selection
defaults of the removed tool are not silently translated. `excel.inspect` remains
the bounded workbook-object metadata action.

Range discovery uses the existing `workbook` inspection snapshot, whose sheet
entries include `UsedRange`. The lightweight `sheets` snapshot remains sufficient
for search-scope discovery. Missing used-range metadata is an explicit snapshot
error, not a reason to silently omit a worksheet. Enumeration materializes no cell
values or formulas; a used-range address alone does not prove non-empty contents.
The 200-item inspection bound and 50-item pages remain. Range/table/name/search
catalogs share revision-bound paging: terminal pages preserve source truncation,
and changes to either the descriptors or source coverage invalidate continuation.
Semantic discovery returns at most 20 candidates. Browsing without a query reads
no cell bodies; a query may additionally search the existing bounded document
preview. The Excel preview's 2000-cell-per-sheet ceiling remains unchanged.

Resource reads of range bodies use `ExcelResourceProvider` over `ExcelReadService`
and the bound backend. `excel.columns.summarize` is a separate bounded local
analysis action over selected cells. The 100000-cell raw-read ceiling precedes
values/formulas materialization.
For ranges within that ceiling, the profile keeps existing counts, headers and
ten-row sample; it is not a complete values/formulas representation. Each requested view records exact resource evidence
and complete captured bytes in the existing CAS. Internal text continuations stay
on the first logical revision; retained historical profile reads perform no Office
I/O. Drift observed in a fresh view uses shared authority and evidence reduction.
HTML bindings use the same Gateway/provider, not accepted direct-tool JSON.
Old accepted `excel.read_range` calls fail explicit protocol validation; no alias,
replay translation or public domain-output wrapper remains. Real Windows Excel/STA
and final catalog/model qualification are still open.

### Large Excel range overview

Owner: Excel range provider / read domain. A `structure` read of an explicit range
above 100000 cells returns a typed `range-overview`: the live resolved sheet/address,
row/column/cell counts, `valuesRead=false`, and small `sampleTargets`. The internal
metadata read validates the bound worksheet and rectangle without reading `Value2`
or `Formula`; unexpected cell matrices fail domain validation. An absent worksheet
is an error, not an arithmetic-only successful read.

The plan contains at most nine non-overlapping rectangles, up to three rows by
four columns each, spanning the beginning, middle and end of both axes. All targets
are ordinary quoted `Excel range:` references. No samples are automatically loaded;
the model chooses relevant slices or a different explicit rectangle. This is spatial
orientation, not representative sampling or proof of whole-range totals, missing
values or formula counts. Exact evidence and retained bytes describe the complete
**structure view**, never a values/formulas read of the large range.

Raw reads retain the 100000-cell ceiling. Current `table`/`records` selectors apply
after source capture, so `limit=1` does not bypass it; refusal points to `structure`
or a smaller A1 target. A small cell count is not a token guarantee either: long
cell contents still go through the existing request budget. Internal 32000-character
pages are assembled for complete reads and are not a model-response size limit.

The overview implements orientation and exact slice access, not full large-table analysis.
See the [large-range follow-up](stabilization/BACKLOG.md#large-excel-analysis-without-full-model-context--2026-10-21).
The full-sheet host-neutral fixture covers 17179869184 cells without materializing
them, then reads one selected small slice. Real Excel metadata latency/COM delivery
and live model choice/token cost remain unqualified.

### Large Excel column analysis

Owner: Excel read/analysis domain. `excel.columns.summarize` takes a literal `sheet`,
explicit A1 `address` rectangle and 1–8 distinct absolute column letters inside it.
It scans every row of those columns locally, including empty cells, in single-column
chunks of at most 1024 cells. At most 2000000 selected cells are admitted per call;
the bound is checked before Office access. It returns a compact typed result with
`rowsScanned`, `cellsScanned`, `complete=true`, and per-column numeric, empty and
other counts plus numeric sum, minimum, maximum and average. Text such as `"12"`,
booleans and errors are not coerced to numbers. A column with no numbers has null
numeric statistics. The source is raw Excel `Value2`: dates are numeric serials,
and formulas contribute their calculated values. Neither cell values nor the
scanned matrix reach the model.
The scan uses the existing document-bound read gate and checks cancellation between
chunks and rows. A failed chunk or cancellation cannot publish a partial result.

`complete=true` means that all selected cells were visited successfully; it does
not mean that the entire wide rectangle was read or that the workbook was frozen.
Coordinates and dimensions are checked before, during and after the scan. Values
can still change concurrently without changing those coordinates. The result names
this limit `consistency=sequential-observation`; it is not a transactional snapshot
or a claim about unselected columns. For large ranges, use the `structure` overview
to choose an exact rectangle, then request the needed columns explicitly. Exact
row/column pushdown for `table`/`records`, filtering and grouping remain separate
work. Windows/Excel latency, COM behavior and live model tool choice are unqualified.

### Named Excel tables

`Excel table: Sales` is discovered and read through the same generic tools and
`ExcelResourceProvider`, not a separate table reader. The `excel-table` kind uses
the bound document token plus case-normalized table name as its logical identity;
moving or resizing the table does not turn a binding into a fixed A1 range.
The existing typed `CaptureStructure("tables")` supplies metadata only. Named
resolution requires a complete bounded catalog (up to 200 entries), one matching
name and a local A1 rectangle. Ambiguous/missing names, incomplete catalogs and
invalid extents fail explicitly; the 100000-cell bound precedes range capture.

`text` and `formulas` retain the existing typed range snapshot, including sheet,
address and dimensions. Those coordinates are part of the captured bytes, so a
move with unchanged cell values still supersedes old evidence. `structure` keeps
the existing profile. `table`/`records` use explicit path `$.values`, including the
full table range (headers/totals when present), with shared row coverage and CAS
parts. No second JSON store or fallback to the former address is introduced.
Historical exact reads/projections need no table lookup or Office I/O; missing CAS
does not read the current table. Native bound-STA/closed-workbook behavior is checked
with fakes; real Windows ListObject/model/WebView2 qualification remains open.

### Excel catalog discovery and document reads

Name/table discovery returns the bounded captured metadata (up to 200 entries)
with terminal `Truncated=true` when the backend capture is incomplete. Visible
pages do not close that source gap. Collection fingerprints include completeness,
so a coverage change invalidates continuation even if the captured descriptors
are identical. Duplicate catalog identities still fail explicitly.

Excel metadata search scans one list page (up to 50 items) and returns at most 20
matches. It propagates both source/page truncation and result clipping. Filtering
to zero matches cannot claim complete absence. This uses existing completeness
fields and bounded capture, without raising limits or adding a catalog store.
Point reads of a named table/name still require complete unambiguous identity
evidence; explicit A1 range and `document:` reads do not depend on that catalog.

The user's 2026-09-08 failure (`RESOURCE_SNAPSHOT_TOO_LARGE`, incomplete defined-name
catalog during `document:` text read) is covered by a host-neutral 201-name fixture:
model-facing document/range reads succeed, strict name reads still refuse incomplete
identity, and terminal/search coverage remains honest. The workbook itself has not
been retested on Windows/Office. The separately reported upstream HTTP 502 is not
resolved by this resource-routing correction.

### Excel Defined Names

`Excel name: Sales` and `Excel name: Data!Sales` use the existing Excel provider
and generic discovery/read tools. The `excel-defined-name` identity is the bound
document token plus the case-normalized exact name reported by Excel; sheet
qualification is preserved, never guessed or aliased to a workbook-scoped name.
Resolution requires one match in a complete catalog of at most 200 names.

The typed backend classifies `RefersToRange`: only `BoundRange` (one area whose
worksheet belongs to the exact bound workbook runtime) permits cell capture.
`Unresolved`, `ForeignRange` and `MultipleAreas` expose metadata only, even if a
snapshot contains sheet/address fields. Constants, unresolved formulas and external
references are not evaluated by the provider or redirected to a local sheet.
Dynamic definitions use their observed single bound extent when available. Local
A1 validation and the 100000-cell bound precede capture; unsupported/full-column
extents remain discoverable as metadata but fail an unsupported/oversized body read.

`metadata` retains the full definition; discovery carries only a bounded preview.
`text`/`formulas` capture the definition and typed range snapshot together;
`structure` wraps the existing domain profile with the same definition.
`table`/`records` use `$.range.values`. Definition changes or extent changes advance
the revision even when cell values remain equal. Exact retained reads/projections
use shared CAS without resolving the live name, including after its removal;
missing CAS never falls forward. Fresh observations are not continuous monitoring.
Host-neutral tests cover this routing and bound-STA/closed-session refusal. Real
Windows name resolution, external/dynamic/multi-area COM behavior and WebView2
qualification remain open, as does finer Excel impact/coverage qualification.

### Excel search

`excel.cells.find` routes ordinary `mode=literal` queries of at most 255 characters
to bound Excel `Range.Find`/`FindNext`. The backend visits candidate cells only;
`ExcelFindReplaceService` applies the requested case, whole-word and
values/formulas/both filters and counts all matches. The Excel provider publishes
the completed, query-bound result through Gateway/CAS as exact evidence, including
zero matches. Its model result contains coordinates and bounded previews, not a
whole-sheet cell snapshot; returned match JSON is capped at 32,000 characters.
The result resource is runtime evidence, not a model-facing read target.

`Excel search scope: workbook`, `selection`, `sheet 'Name'` and
`range 'Name'!A1:B10` expose exact text JSON with scope and captured cell fields.
Workbook, selection and named-sheet scopes are body-free discoverable; explicit
range scopes can also be discovered/resolved. Apostrophes in sheet names are doubled.
Omitting a sheet retains the existing bound active-sheet behavior; omitted tool
scope still infers range from address, sheet from sheet name, otherwise workbook.
An explicit address with any scope other than `range`, or `scope=range` without an
address, is rejected before Excel access; the address is never silently ignored.
Named/multi-area range interpretation remains with the bound Excel backend.

Regex and longer literal queries still capture through `ExcelSearchResourceService`
→ the existing Excel provider/Gateway/CAS and run pure matching over the exact cell
snapshot. The operation cancellation token passes through Gateway/provider reads
and is checked before capture, between cells and after capture; an in-flight
synchronous COM call is not forcibly interrupted. Capture admits at most
100,000 cells and one million aggregate field characters; non-formula cells retain
only their value, avoiding a duplicate `Formula` body. Serialized JSON has its
own one-million-character cap. Bound range cell counts are checked before cell
materialization. Invalid/duplicate cells and oversized sources fail explicitly.
For these bounded scans, use `excel.inspect` with `kind=workbook` for UsedRange
addresses and search smaller explicit `scope=range` slices if necessary.
Literal native search bounds candidate cells at 100,000 and reports an error if the
scan cannot complete; a limited match list sets `truncated=true` while preserving
the complete match count. No prefix is reported as a complete search.
Invalid regex is refused before capture. Positive, zero-match and blank-cell results
retain complete exact evidence; drift and replacement invalidate previous evidence.
Historical pages do no Excel I/O, and missing CAS never falls forward. Search scopes
share the existing provider's exact paging owner, not a second store or transport.
Replacement preparation/read-back stays with its existing domain owner. Windows COM
selection/named-range/count limits, real model and WebView qualification remain open.

## Word text reads

`word.read_text` is removed. Document and selection targets discovered through
`core.find`, and explicit `Word range: start:end` targets, use
`core.read` (`text`). Range positions are main-story, zero-based,
start-inclusive/end-exclusive; reversed, out-of-document and noncanonical targets
are rejected, never clamped or given an implicit end.

The existing `LiveDocumentResourceProvider` routes all Word source reads through
`WordService.CaptureText` and the bound `IWordBackend`; it does not call the generic
adapter's document/selection text fallback. Complete captures use existing CAS and
authority, so internal pages and historical exact reads do not recapture live Word.
Whole captures have no configured one-million-character ceiling. An unqualified
main-story read uses metadata bounds and the model budget to choose complete text
or a first exact window; character selectors continue through the source.
Empty exact ranges remain readable.
The document `structure` view reads only the main-story `start`/`end` positions
through the bound Word backend. It does not materialize document text, so a large
document can be navigated with explicit `Word range: start:end` targets. A range
read reports `sourceCoverage` as the exact main-story character interval and
`selectionComplete=true`; `complete=true` refers to that range target, while
`sourceComplete=false` prevents treating it as the whole document. Structure
bounds are a live observation, so a later range read resolves current Word state
and refuses coordinates that have become invalid. This host-neutral behavior does
not qualify COM positions on Windows.
HTML uses this same provider. Word inspection and mutations keep their specialized
owners. Real Word range/selection/STA and final catalog qualification remain open
on Windows.

`word.text.find` keeps its semantic literal/regex/main/selection/all contract but
executes through `WordSearchResourceService` → Gateway → the existing document
provider → `WordService.CaptureSearch`. Matching is a pure Word domain operation
over the retained snapshot; the direct tool-adapter/backend search path is removed.
`Word search scope: main|selection|all` are discoverable scope-collection resources:
their exact JSON contains scope plus story kind/start/end/text, not runtime story
IDs. They share the existing document authority and CAS; no search store or separate
freshness state is introduced. Historical source pages can be read through the
ordinary resource reader without new Word I/O.

Capture bounds are 256 stories and one million aggregate text/range characters;
the provider also caps serialized JSON at one million characters. The bound backend
checks story count and aggregate ranges before `Range.Text`, then verifies the actual
text extent. Invalid regex is refused before capture; malformed/oversized snapshots
fail explicitly. Matching retains absolute coordinates within each named story,
case/whole-word behavior and output limits. Both positive and zero-match searches
carry complete exact CAS evidence; later observed scope drift or document mutation
invalidates previous evidence through the shared reducer. Search results no longer
expose scope/content hashes as public coordinates. Missing retained payloads never
fall forward. Actual Word story enumeration, COM and WebView qualification remain
open; other host-specific searches are covered by their own sections. Generic
`resources_find` scan publication uses the shared provider/Gateway path above.

## PowerPoint slide reads

`powerpoint.read_slides` is removed. Use `core.read` with a discovered
document target or `PowerPoint slide: N` (positive one-based index). The `text`
view contains slide text; `source` is an ordered JSON array of slide id/index,
text and speaker notes, including for a single slide. `structure` remains metadata,
not a slide-content alias. Noncanonical and nonexistent slide targets fail explicitly.

`PowerPoint notes: N` selects the speaker notes of one slide as a separate `text`
resource. Its `structure` view reports UTF-16 text bounds without reading the
body. An ordinary model read returns a complete small notes view or an exact first
window; `startChar`/`charCount` continue through large notes with selected source
coverage. The bound backend reads only selected COM `TextRange.Characters` and
refuses split surrogate pairs. This target uses the common resource read and
evidence path. The existing `source` JSON view still has its whole-capture bound;
large slide text and notes remain individually readable through their text targets.

The existing document provider calls `PowerPointService.CaptureSlides` and the bound
`IPowerPointBackend`; document/slide reads no longer call the adapter's clipped
document snapshot. Complete captures use the shared authority, CAS and evidence;
internal continuations and retained historical reads never recapture Office.
The backend enforces 500 slides, 1000 shapes per slide/notes page and a shared
one-million-character capture budget. Shape text length is checked before COM
`TextRange.Text`; over-limit decks/slides fail without a prefix-as-complete result.
Serialized view size is bounded too. HTML binds through the same Gateway.
Search, object inspection and mutations remain specialized. The existing selection
observation is separate and unchanged; it does not expose the slide `source` view.
Real COM shape/notes capture, selection and final catalog/model qualification remain
open on Windows.

### PowerPoint search

`powerpoint.text.search` keeps its literal/regex, case/whole-word, notes and
shape-local coordinate semantics. `PowerPointSearchResourceService` captures through
Gateway/CAS and invokes pure `PowerPointService.Search` over that exact snapshot;
the direct adapter search path and public scope/content hashes are removed.
`PowerPoint search scope: deck` and `deck+notes` are body-free discoverable resources;
`slide:N` and `slide:N+notes` resolve a positive one-based slide explicitly. They
expose `metadata` and exact `text` JSON containing slide index, shape name, kind and
text, not private target IDs. As before, tool `slideIndex=0` searches the deck.

Bound capture enforces 500 slides, 1000 shapes per slide/notes page, 5000 text
targets and one million aggregate text characters; serialized JSON is also limited
to one million characters. Search checks native text length before materialization
and does not swallow COM read errors as empty text. Invalid regex is refused before
capture. Complete evidence accompanies positive, zero-match and empty-scope results;
observed drift or document mutation invalidates prior evidence. Historical pages
use retained CAS without Office reads; missing payloads fail without live fallback.
Mutation preparation/read-back retains its existing domain owner and is not a
second search path. Real COM limits/enumeration and WebView qualification stay open.

## Outlook mail reads

`OutlookService.CaptureMail` is the typed owner of complete mail-source capture
and reply/update preparation. `outlook.read_mail` and its output wrapper are removed.
Model/manual reads and HTML bindings use the existing Gateway/document provider,
shared authority, CAS and evidence. Source continuations retain the first capture;
historical pages do not read Outlook or fall forward to another mail.

`core.find` discovers `Outlook mail` targets from header-only bounded
discovery (up to 500 folder items; truncation remains explicit). Targets use subject,
sender and received time; identical targets fail as ambiguous. Runtime owns EntryID
and resource keys. An Inspector admits only its retained mail, including an unsaved
mail; a folder lookup supplies its StoreID and verifies parent StoreID/EntryID.
Moved/out-of-scope mail cannot be freshly read through a previously discovered URI.
The document/selection aliases mean current selected/open mail, not the whole folder.
Use a discovered mail child for stable mail identity within this bound scope.

The `text` view contains the full body; `source` includes headers, body and attachment
metadata (not attachment bytes); `structure` includes headers/attachment metadata
without reading body. Internal message captures retain the complete body or fail explicitly; model
delivery uses the shared context budget and exact character windows.
The backend reads body once and derives the preparation token from those same
captured fields; source/attachment getter failures are not replaced by empty values.
Attachment-only capture does not access body or create a mutation token.
`BodyCaptured` distinguishes no body capture from a genuinely empty body.
Missing body/token/attachment metadata, mismatched explicit targets and cancellation
fail before the snapshot reaches a caller or a mutation dispatch.

Outlook OOM exposes `MailItem.Body` as one string; removing the old character
ceiling does not make that COM property acquisition incremental. Bounded body acquisition
and real large-mail execution remain open. Mutation read-back remains a specialized
existing contour; folder search uses the exact projection described below. Real Inspector/folder/store
membership, unsaved-mail identity, WebView2 and final catalog/model qualification
remain open; this reader switch does not close those gates.

### Outlook attachment content (user-authorized, 2026-09-08)

`Outlook attachment: <mail title> / <index>: <file name>` is a semantic target.
Filename discovery covers the selected/open mail only; Explorer coverage is explicitly
partial. Other mail `structure`/`source` views advertise attachment targets; pass a
copied target to `core.find`, then `core.read`. Target resolution
requires unique complete mail discovery (at most 500 folder items); open an Inspector
when folder discovery is incomplete. Attachment coverage does not gate other resource
families. No mailbox-wide attachment-content search is introduced.

`metadata` reads no file bytes; `text` reads text/CSV or extracted PDF/OOXML text; `media`
uses the existing model attachment/vision routing for images and PDFs. Auto selects
media for images and PDFs with little/no page text. Explicit PDF text includes a warning
when visual content is absent from extraction. No separate OCR, model protocol or UI is
introduced. DOCX/XLSX/PPTX now extract bounded OOXML text (Word paragraphs/tables,
spreadsheet cells with sheet/address labels, slides and notes) without Office
automation. Legacy DOC/XLS/PPT, archives, embedded messages and OLE attachments
remain unsupported; malformed or protected content fails explicitly.

`OutlookService.CaptureAttachment` validates the typed request/result. The bound
`OutlookInteropBackend` saves only `olByValue` into a uniquely named temporary directory,
checks reported size before saving and actual file length before allocating bytes, then
checks attachment metadata and mail modification time again. There is no separate file/text size ceiling beyond current importer representation. Temporary files are removed in `finally`;
new attachment/collection and owned Explorer-mail COM references are released. No mail mutation/open/execute
occurs. Attachment capture itself never obtains `MailItem.Body`.

Runtime keys pin the parent mail, attachment index and metadata fingerprint, preventing
an already-resolved slot from silently following a renamed/replaced attachment. Original
bytes and extracted text are parts of one private CAS source view registered before
shared authority publication. `CompleteViewParts` is runtime-only capture metadata;
there is no new store or legacy reader. Text continuations and historical media use that
exact source, never another live capture; later observed byte changes publish drift.
The private manifest and its payload references never enter model-facing text.

Host-neutral Outlook, CAS retention/drift, model media and bound-STA/closed-window checks
pass. Actual Windows x64 + Office x64 + VS 2022 build and Outlook/COM checks remain open:
Inspector/Explorer and store identity, SaveAsFile/read-back/cleanup, large files,
protected/corrupt PDFs, unsaved/inline attachments, and real vision-model delivery.
Existing Windows/x86 PDF and source-allocation gates are unchanged.

Folder collection uses the same document provider, shared authority and CAS;
`outlook.collect_mail`, its handler/request/output and monthly JSON wrapper are
removed, including accepted-call replay. `core.find` exposes an
`Outlook collection` target. `text` is the complete JSON projection; `records/table`
at `$.messages` and HTML bindings derive from that exact retained text snapshot.
No separate collection store, bulk result tool or compatibility alias remains.
The singleton collection resolves directly, so a truncated list of individual mail
targets cannot block it with `resource_scope_incomplete`. The semantic target
`Outlook collection: latest:N` (N = 1–500) limits the Outlook capture itself;
`maxRows` limits only a derived records page after capture. Capture failure remains
explicit; smaller N reduces requested work.

This is a bounded projection of at most 500 newest **folder items** (mail rows only),
not a complete mailbox or full-body capture. The JSON envelope reports
`totalFolderItems` and `collectionTruncated`. Rows expose subject, sender, received,
`month` (`yyyy-MM`), `bodyPreview` (at most 1000 characters) and `bodyTruncated`.
Read the envelope before interpreting record totals; `complete` on a records page
means completion of this captured projection, not the whole folder. Monthly grouping
belongs to the consumer; full bodies use individual mail resources. Folder paths and
EntryIDs are not projected into the body. Empty folders/previews remain valid.
An individual mail target from an incomplete folder listing still cannot be
assumed unique; that read returns `resource_scope_incomplete` with guidance rather
than silently selecting one matching message.

The typed `OutlookService.CaptureCollection` validates row identity/extent and a
complete captured data without the former 750,000/1,000,000-character ceilings. The collection backend captures each preview once, with explicit
truncation and no mutation-token/second body read. Header/getter failures cannot
become empty successful captures. OOM still materializes the full body before
trimming, so this does not close the pre-COM allocation gate. Inspector runtimes
cannot read their parent folder. Fresh reads publish observed collection drift;
exact historical text/records and opened continuations never fall forward.

### Outlook search

`outlook.mail.search` retains literal/regex, case/whole-word, field-local coordinates
and subject/sender/recipients/body matching. `OutlookSearchResourceService` obtains
one Gateway/CAS snapshot and invokes pure `OutlookService.SearchMail`. Search output
contains semantic mail targets and bounded matching previews, not EntryIDs, folder
paths or repeated body copies. The obsolete `maxBodyChars` argument and direct tool
adapter search branch are removed without fallback; complete mail bodies use
`core.read`. Duplicate semantic mail targets remain explicitly ambiguous.

The document provider exposes `Outlook search scope: latest:N` (headers only) and
`latest:N+body`, where N is 1–500 newest folder items; the default 100-item scopes are
discoverable without body reads. The exact text JSON includes the capture limit,
body-capture flag, folder extent/truncation and complete selected mail fields.
The old body, header and aggregate character cutoffs are removed. `maxItems` and
selected fields still determine capture work; backend truncation remains explicit. `senderEmailTruncated` and
`recipientsTruncated` mark incomplete prefixes. One long recipient list no longer
rejects a subject, sender or body search by itself. `sourceTruncated` includes these markers
only when the corresponding sender or recipient field was searched, so zero-match
results never claim complete coverage of an incomplete searched field.
Header-only search never reads Body; body search reads it once without a mutation
token, preserves surrogate boundaries and never substitutes empty text after errors.

`sourceTruncated` and the returned overall `truncated` flag include incomplete
searched-field prefixes as well as folder truncation; `matchCount` counts only
captured fields.
Complete evidence means the complete bounded projection, not the entire mailbox or fields outside the selected capture. Positive, zero-match and empty-folder searches retain exact CAS
evidence and publish observed drift; historical reads do no Office I/O and missing
payloads never fall forward. Inspector runtimes cannot search their parent folder.
The old search-body duplicate field and unused folder-path snapshot field are removed.
Real Windows/COM, OOM pre-materialization and WebView/model qualification remain open.

### Outlook mailbox archive (host-neutral implementation; Windows COM open)

Desktop offers stable mailbox chats keyed from StoreID. `outlook.archive.index`
scans the selected mailbox and optionally attached PST stores for an inclusive UTC
date range. Each batch checkpoints up to 25 matching mails. Explicit
`maxBatches` accepts 1–20. By default the runtime can start additional batches
after the first 20 while elapsed time is below two seconds, up to 80 total.
Each native read releases its gate. Resume the same period with `refresh=false`. Folder or mail chats receive `outlook_mailbox_required`; the
user must select the Outlook account chat for a mailbox scan. The backend walks
folders, excludes recognised search folders, reads each matching body once, and
records folder/read errors. A source signature
checks folder identities and item counts between batches; unchanged counts do not
prove that messages stayed unchanged during the scan. `refresh=true` explicitly
starts a new scan. Large bodies have separate exact mail targets and are read through
the normal resource cursor.

CAS holds indexed bodies and pages; a pointer is a rebuildable cache checkpoint.
CAS GC traverses its manifest/page/body references. `core.find/read`
exposes `Outlook archive page` text JSON with period, coverage, page/row source
context, duplicate flags and attachment counts. Search over indexed page text is
literal and reports unavailable pages. Each row exposes up to 20 exact attachment
targets. Reading one captures its live bytes from the indexed store (including an
attached PST), verifies the stored modification timestamp and attachment count,
then retains original and extracted content through the existing attachment
resource path. Unread attachment contents remain unexamined; old checkpoints
without timestamps require an explicit refresh before attachment reads.
`Outlook archive digest` groups distinct indexed messages by ConversationID, or by
subject and sender when that ID is absent. Pages rank groups by message count and
show bounded first/last samples with source page and row; the rank measures activity,
not severity or importance. The model must inspect cited full rows before claiming
decisions or complete issue coverage.
Automatic multi-run classification/report coordination remains open. Real Outlook 2013/2016 COM
enumeration, binding, cancellation and WebView navigation need Windows qualification.

## Conversation loop

Installed skill publication is distinct from task selection. `SkillTaskService`
resolves the frozen published skill/tool catalogs; it never reads live package
files during compilation. Complete selected instructions are compiler invariants,
independent of retained historical tool results. Supporting files keep ordinary
resource evidence semantics. Per-request Arsenal metadata records exact bindings;
the dispatcher checks the originating receipt and rejects subsequent catalog drift.
This uses the existing catalog authority and `run.updated`, with no new runtime,
store or execution path. See [skills](skills.md#manifest-and-task-selection).

Controller clear/edit/message-delete/fork use typed `ChatResourceMutationIntent`
through the existing mutation observer/journal. `ChatHistoryEditService` and
`ChatCloneService` own history/resource preparation; conversation state is durable
before workspace/plan/task/membership heads become visible in one commit. Clear
removes active conversation definitions too, retaining exact revisions/CAS. Edit
publishes a new restore revision only for changed logical state. Failed publication
blocks fresh captures; recovery records Unknown and never replays the command.
Fork keeps the live document authority and creates child conversation resources.
Copied artifact bindings are rebased into a new workspace snapshot, not rewritten
inside old immutable bodies. Missing exact checkpoints fail closed.
Historical chat-owned HTML snapshots retain chat ownership when fork rebind or
explicit recovery creates a new revision. Selecting a readable historical body
repairs a degraded active pointer before that revision is captured; it does not
silently promote the snapshot into document authority. Native HTML mutation still
requires a published document-owned workspace.
`ResourceForkService` prepares the bounded dependency graph for schema/mapping/
virtual and materialized derived resources plus supplied context. Required copy
preparation retains exact CAS/revision metadata without publishing heads. One fork
commit publishes all selected definitions and workspace state after persistence.
`ResourceCopyLink` facts in conversation events preserve exact copy provenance and
source publication order, including nested forks and multiple retained revisions;
they never become a current-head store or an implicit cross-chat read alias.
Fork preparation and retained reads use the same authority-owned publication proof:
copy provenance is eligible only after the verified fork commit, including historical
copies that were not selected as heads. Preparation caches only its bounded graph's
publication order, not an independently rebuilt publication history.
Only deliberately copied artifacts and references are rebound. Materialized data
reuses its CAS body; typed definitions get new bodies when their internal refs change.
Cycles, missing/unpublished dependencies and size/depth bounds fail before publication.
Native ConversationJournal persists the same bounded copy links in an immutable
fork CAS body. Subsequent metadata/history writes cannot replace this provenance;
reopen restores it only for the existing publication proof above. Headers/pages
never hydrate the copy graph. Supplied-data and definition copies through the Office
owner survive nested forks and ancestor deletion; their persistence alone grants no
resource access. See [journal contract](session-events.md#journal-definition-copy-fork--2026-11-14).

`ConversationRunService` → `AgentKernel` remains the only lifecycle/outcome loop.
`ConversationKernelAdapter` captures published catalogs at request boundaries.
`ConversationModelSession` freezes history/high-water, resource authority, tool pack,
skills and schemas before `ModelContextCompiler`. Normal requests, protocol repair,
compaction and Inspector use that compiler; compilation does not consult COM,
mutable files/catalogs or another chat's live transcript. Explicit shared-context
reads use immutable CAS archives published by the existing DocumentArtifactStore
facet, with source revisions/payloads retained by the same authority graph.
The compiler derives per-claim currentness; see
[shared context](artifact-library.md#discovery-descriptions-and-model-context).

`EvidenceStateReducer` classifies Current/Superseded/Unknown/Unavailable against
frozen authority. Only a `Known` head supplies a current revision. `Removed` maps
to `Unavailable` for both the observation and its current-state dependencies;
immutable-snapshot dependencies keep their exact historical meaning. Removal
does not rewrite observations or delete retained bytes. Correctness filtering,
terminal-write collapse and deduplication
precede budget selection and CAS hydration. `ContextReceipt` records generations,
exclusions and hydration. Compaction retains structured source-grounded claims;
free summary prose cannot resurrect superseded resource bodies.

`ContextNote.Role` distinguishes explicit user instructions, supplied data and
bound Office observations. Instructions use an exact `InstructionPayload`; data
and observations use `ResourceEvidence.Payload`. The compiler hydrates these only
after correctness filtering, never from mutable `Text`/`Preview`. Those fields are
bounded UI previews. Draft skill/tool/prompt attachments remain data, not activation
authority. Untyped old notes require explicit reattachment; normalization cannot
infer their role. Upsert and fork preserve the typed role and exact payload/evidence.

## Ingestion and derived data

Existing ingestion promotes chat drafts before model dispatch. Immutable bodies
reuse `ChatBlobStore` CAS, without a second resource payload store.
`ResourceStructuredViewService` stores bounded indexes/parts for record/table
views; ambiguous JSON paths/properties and unsafe integer precision fail explicitly.
Structured/virtual continuations use shared exact-reference guards before source
capture, index/definition CAS hydration or implicit artifact identity resolution.
Their binding pins URI, view and the requested projection: JSON path and ordered
field names remain case-sensitive; omitted/empty fields both mean all fields.
The first head read rebinds outgoing cursors to its resolved exact address.
Collection-style guards and lowercased projection bindings are removed without
compatibility tokens. Excel snapshot bounds remain explicit.

`ResourceDefinitionToolHandler` owns draft/validated publication. Only exact
published schema heads enter `SchemaRegistrySnapshot`. Mappings pin source/schema
revisions. `ResourceDerivedViewService` preserves transitive dependencies for
virtual/materialized views; drafts have no authority before publication. Virtual
tables expose only the root record projection and reject unsupported paths.
`ResourceAuthorityService.RequirePublished` guards retained text, structural indexes,
virtual definitions and catalog roots against prepared-revision exposure. Committed
history remains readable after head changes without publishing or healing authority.
`ResourcePublicationReader.ReadPayload` reports `RESOURCE_SNAPSHOT_MISSING` for
absent CAS bytes and `RESOURCE_SNAPSHOT_INTEGRITY` for a failed integrity check.
Both errors stop the exact read without retry or live recapture. The reader also
distinguishes protection, encoding and I/O failures. Domain owners enforce their
own size and shape bounds and may report `RESOURCE_SNAPSHOT_UNAVAILABLE` for
an unusable view.

## Context and storage

### Native Plan consumers — 2026-11-14

The native conversation resource manifest now includes published Plan references,
working-set links and exact active selection. Office keeps its existing mutation
observer; WorkspacePlanService uses injected authority/revision/mutation ports
instead of constructing legacy stores inside the native composition. Both preserve
accepted-call origin, publication barrier and exact resource-outcome links.

Plan metadata/Markdown stay with DocumentArtifactStore and ResourceJournal. Chat
load/pages hydrate metadata only, including off-page removal for visible Plan
families. Restore appends a revision; clear does not resurrect a tombstone or
delete shared lineage. Unknown recovery never replays the mutation. Remaining
Task/HTML/context-state owners, fork, P3 and default cutover are separate work.
[Storage contract](session-events.md#journal-plan-resources--2026-11-14).

### Native attachment consumers — 2026-11-14

Office ChatResourceIngestionService publishes originals through the existing
DocumentArtifactStore backed by ResourceJournal; ConversationJournal accepts only
matching original metadata. Workspace keeps its accepted message as the source,
with an addressed disposable locator for later resource-reference pages. The
existing WorkspaceChatAttachmentResourceProvider reads the same CAS files after
restart/restore. No parallel resource owner or attachment store is introduced.

Chat-owned membership stores exact references and attach/detach decisions; it
does not copy artifact authority. Original/extraction/analysis payloads and queued
input files participate in canonical CAS closure. Delivery without the accepted
files is rejected, even if user text matches. Remaining resource-state owners,
fork, P3 and production cutover remain open.
[Storage contract](session-events.md#journal-attachments-and-queued-originals--2026-11-14).

### Native text history consumers — 2026-11-14

Office chat edit/clear uses the existing ResourceMutationAuthorityObserver with the
new Store port. Workspace message deletion persists through IConversationStore.
Only visible membership and explicit user text change; resource read-back and
canonical effect/Unknown evidence retain their existing owners. The kernel's exact
replay guard survives deleting the visible call/result pair. Fork and resource-bearing
history remain unconnected; this does not enable the remaining Plan/Task/HTML/context owners.
Office's existing document identity registry also remains a P6/P7 backup dependency.
[History contract](session-events.md#journal-visible-history-and-retained-replay-guards--2026-11-14).

### Accepted mutation origin — 2026-11-11

The new-root composition supplies `ResourceMutationOrigin` through existing
Workspace file and Office mutation owners. `ResourceJournal.Prepare` binds it to
the exact accepted call and durable runtime entry before source dispatch; the
binding is inherited by dispatch and authority resolution. The existing attempt
index has a unique origin locator, preventing a second invocation for that call.
Verification reads immutable conversation frames outside resource/index locks;
rebuild does not acquire another journal's append lock or enumerate chat history.

`ConversationJournal` selects the authority receipt by that origin and commits its
link with the kernel terminal. A late receipt never upgrades an Unknown execution;
later explicit inspection links its own proof without replacing the old terminal.
Current checked scope is `core.write` for a Workspace file and Office VBA source,
with existing guards/read-back and real catalog publication owners. Unconnected
semantic owners reject before invocation in this composition. Other mutations and
default production switching remain open.
[Contract](session-events.md#bound-mutation-calls-on-the-journal--2026-11-11).

### Direct journal resource ports — 2026-11-11

In isolated new roots, `ResourceJournal` directly implements the existing authority
and revision ports plus the extracted `IResourceMutationJournal` contract. Real
`WorkspaceFileService` and Office `ResourceMutationAuthorityObserver` use those
ports without a storage adapter. Revisions/views/parts remain immutable CAS roots;
prepared and possible-dispatch facts precede invocation. An authority frame publishes
all affected heads, effect and attempt resolution atomically. `Resolve` checks that
receipt; it cannot manufacture a terminal outcome. Unknown retains its evidence,
blocks unsafe writes to its target, and never replays on restart or explicit inspection.

Current heads and exact revision/view pages use the shared disposable index (schema
15; the original direct-port slice used 12). Snapshot history loads only on explicit `Commits` access, pinned to generation
and canonical hash; mutation recovery uses `FindMutationCommit(attemptId)`. Capturing
heads is still proportional to the number of current heads. The existing advisory
observer list moved to the journal owner; no second notification registry was added.

Checked host-neutral: actual file create/replace/delete/restore/move, interrupted
dispatch, independent file access, multi-head Office publication, unknown recovery,
lost acknowledgement, index rebuild and resource-journal/CAS restore. The mutation
slice above adds the first kernel call/result linkage. Production composition now
uses the resource journal for active writes while legacy JSONL remains preserved and
unimported. Real Office evidence remains separate. Application backup v3 now combines
resource journals with Workspace identities/locators, move intents and the other local
application owners; external project contents remain a separate cold-filesystem copy.
See [CAS maintenance](cas-maintenance.md#full-application-backup-and-clean-restore--in-review-2026-11-16).
[Slice report](audits/storage-context-optimization.md#p1p2--direct-resource-ports-2026-11-11).

### Current production composition

`ResourceAuthorityStore` is the shared append-only head/effect/revision/view
authority, scoped to document, conversation or catalog. One scoped commit atomically
publishes all affected heads, one effect and generation. Cross-window catch-up reads
journal tails; the rebuildable in-memory scope cache is bounded. Known heads require
durable exact revision metadata before publication.
An explicit local-data reset invalidates that cache in all controllers of the same
process and clears transient document authority bindings; an unexpected journal
truncation still fails closed.

`ResourceMutationJournal` records Prepared and possible dispatch before invocation.
`ResourceMutationAuthorityObserver` durably captures verified read-back before
terminal publication and the tool-result event. Uncaptured affected views become
Unknown. Interrupted attempts are never automatically replayed/restored.
HostRuntime/document serialization covers guard through read-back, not model/user waits.

As of 2026-11-05, first catalog/skill captures wait for the existing short catalog
publication lease, then re-read the head under that lease. Concurrent fresh Runs
reuse one committed initial snapshot instead of failing on the nonblocking lock.
The existing storage wait is bounded to 10 seconds; it does not retry tool effects,
republish Unknown heads, or hold a document gate during model/agent waits.
`resource cutover: concurrent catalog initialization` covers contention and reuse;
the 1/2/4/8-agent fixture exercises fresh preparation without views. Windows/Office
qualification remains separate.

When the context compiler folds identical current reads, it keeps their original
call/result pairs and compares scope, exact identity/revision/view/coverage and
actual source bytes. A matching active body suppresses an independent current view;
metadata alone does not. It checks the final budgeted request before linking the
surviving body with `retainedAt`. If budgeting omits that body, earlier read receipts
explicitly say `bodyIncluded=false` and carry no destination pointer. This applies
to full, partial and structured reads. Original coverage remains visible in the
receipt/Inspector. The durable reads and exact evidence remain unchanged; omitted
bodies confer no write authority. See [P4 composition](conversation-protocol.md#p4-chronological-bodies--2026-10-30).

Session events use schema 4; incompatible streams require explicit new/reset without
deleting user history or fallback. Large accepted arguments, activity/results and
pending execution payloads use CAS refs. Registered revisions, views and their parts
remain retention roots even before the first head commit. Current retention is
conservative. New checkpoints/retention optimization are not prerequisites for
cutover unless a concrete correctness or boundedness failure requires them.

## Domain projections and UI

HTML bindings hold ResourceRef, head/exact policy, view/path and optional schema/
mapping refs, never current dataset JSON or executable tool calls. Head policy is
resolved on open; existing handles remain exact. Static JSON is a chat resource.
New built-in model reads, discovery and HTML/JS inputs select `table` for bounded
rows. Historical saved bindings, v1 transfer packages and custom JS inputs may
still carry `records`; the internal data plane reads their original view/path
without silently rewriting them. Its removal gate is recorded in the
[migration map](stabilization/MIGRATION_MAP.md#historical-structural-records-view--2026-10-21).

`html.data.write` stores JSON and immediately creates a named `text`
binding. Its result exposes the readable JSON `sourceTarget`, view and policy;
no second bind is needed. Mutation member entries and model workspace-structure
reads expose directly readable semantic targets. `scope=html` includes the
document-owned workspace root as well as its members. The prompt working set
omits superseded HTML snapshots already known in the chat; their history remains
durable, but current discovery cannot resolve those old root targets.

HTML member listing validates continuation against metadata for the complete
ordered collection, including UTF-8 byte lengths and binding metadata. Content
hashes are not part of that collection fingerprint and are computed only for the
returned page. Returned descriptors remain complete; structure/member resolution
still computes every requested hash. Snapshot parsing remains whole-snapshot work
under the existing owner, without a separate metadata index.

An `HTML data` member is binding metadata, not the dataset. Model text reads expose
name/view/path/policy/sourceTarget instead of internal references. Bind refuses a
workspace or binding member as a data source before mutation; structured model and
JS reads of those targets direct the caller to the source. An identical binding is
a verified no-op. Binding metadata is not restored as raw source after compaction.
Page stream views are fixed at binding/open: `text/source` yields `batch.text`,
while `table` and historical `records` yield `batch.rows` and `batch.columns`.
The HTML skill does not override a saved binding's view with a hard-coded table
stream view.

`RN.resources` opens named capabilities, reads bounded batches/streams and closes
them. `ResourceDataPlaneService`/`ResourceDataRouter` serve the internal
`https://rnassistant.local-resource/v1/<opaque-lease>` WebView route, not a server.
The agent JS worker uses the same data-plane service through a local process pipe:
the parent resolves semantic bindings and retains exact revisions, then serves
bounded `open/read/close` requests. The pipe is an execution transport, not a
second resource authority or a model-visible `rna://` route.
Access is owner-scoped, exact, sequential and cancellable: one read per handle,
four opens, 64 leases and ten-minute expiry bound work.

Attachment ingestion uses the same router at `/v1/upload/<opaque-lease>`.
`beginChatResourceUpload`, `completeChatResourceUpload` and cancellation carry only
typed metadata/capabilities. Binary POST chunks have an exact acknowledged byte
offset and count, at most 256 KiB each; CORS preflight admits only POST/Content-Type
from the opaque local origin. There is one in-flight operation per upload, at most
four uploads within the shared in-flight buffer and 64-lease budgets.
The browser materializes one chunk as an `ArrayBuffer` before POST, with explicit
`application/octet-stream`; it never posts a Blob/File-backed body or reads the
whole file up front. This avoids WebView2's reported missing binary request-content
path ([upstream issue](https://github.com/MicrosoftEdge/WebView2Feedback/issues/2162)).
Cancellation/currentness is rechecked after the file read and before dispatch.
The former 20 MiB/file and 50 MiB/message admission ceilings are removed.
Uploads stage to disposable temporary files; final typed consumers materialize
verified bytes, subject to .NET array/string representability. Ten-minute expiry is
checked on access and swept periodically; close/dispose releases idle buffers.
A cancelled busy lease retains its reservation until the operation actually exits.
Chat ingestion accepts XLSM/XLSB/XLS/ODS and common template/add-in variants as
signature-checked, immutable `file` originals with spreadsheet MIME types. They
have no host-side extracted text; the HTML workspace can bind their exact `raw`
bytes for local SheetJS parsing. XLSX keeps its existing bounded text extraction;
CSV/TSV/FODS remain text originals. A parsed file is not live Excel document authority.

Incomplete, malformed or cancelled uploads cannot create a resource publication.
Completion consumes the capability and stages managed bytes through the existing
`ChatResourceIngestionService`/`AttachmentStore`; CAS promotion and message resource
linking still happen only at send. Known late drafts are discarded, uncertain
chunks/completion are not replayed. The UI awaits staging in the addressed chat,
even if another chat becomes active.
File picker, clipboard and file drops over the conversation/composer share this
ingestion path. Progress and failures are visible beside the composer and scoped
to the addressed chat. Text drags retain normal editing behavior; file drops
outside the conversation cannot navigate the app away. Navigation, message editing
and pending submit refuse new attachments explicitly.
Extraction runs off the UI thread; the bounded WebView request stream is consumed
on its STA. Each active upload read uses at most 64 KiB of scratch space in addition
to the reserved body: stream reads always use buffer offset zero, then copy into
the exact upload offset. This handles partial reads and the WebView2 SDK's
`COMStreamWrapper`, which rejects nonzero destination offsets. Unexpected WebView
response failures are logged with their exception and return typed
`RESOURCE_TRANSPORT_UNAVAILABLE` JSON instead of an empty 503 response.
No base64 staging route/adapter or
second durable upload store remains. Real Windows POST/preflight/close-during-PDF
qualification is still open.

VBA editor save/create now uses the same upload route, byte reservations and shared
sequential browser uploader. Its capability is scoped to the addressed chat and
`vba-editor` consumer, distinct from attachment staging. `VbaEditorResourceService`
consumes verified complete UTF-8 source once; only the existing guarded mutation
owner can then write/publish live VBA. Control DTOs contain upload identity and raw
source hash, never source code; save also requires its normalized editor read guard.
There is no attachment/publication side effect from uploading alone. Bounds and
cancel/late-response semantics are in [VBA journal](vba-mutation-journal.md#editor-source-uploads).

HTML workspace file and JSON Save/create now consume the same upload route under
the distinct `html-editor` owner. Only typed target/chat/expected-workspace/lease/hash
controls cross the bridge; complete source enters the existing CAS-backed mutation
intent and existing HTML writer/commit barrier. Before dispatch, the editor guard,
Known logical publication and exact immutable source must agree under the mutation
lease. Draft/lease cancellation and bounds are in
[Artifact Library](artifact-library.md#html-editor-uploads). Outgoing workspace
files are now metadata plus exact existing member refs in every init/chat/mutation/
export projection. Selected source, preview and export use the same HTML member
provider's complete CAS views and shared download owner, with one bounded browser
producer and no inline body fallback. Unloaded source cannot become an empty draft;
dirty drafts keep their original workspace guard across newer metadata pushes.
Read/cancel/reload bounds are in [source downloads](artifact-library.md#html-editor-source-downloads).

Trajectory ZIP export uses the same owner-scoped data plane at
`/v1/download/<opaque-lease>`, with metadata-only bridge setup, sequential 256 KiB
GET chunks and full-payload SHA-256 verification before download. At most two
downloads share capture/lease limits and chunk-buffer reservations with uploads;
reservation precedes source validation and production. Whole-source length is not
a transfer reservation; complete download consumers can still retain a byte array. The ZIP remains a transient
projection of one validated event snapshot, not a synthetic published resource or
second store. Redaction, bounds and lifetime are owned by
[Trajectory export](trajectory-export.md). Binary/raw resource views use the shared
route described below; a separate cold-replay optimization is not a blanket gate.

Diagnostic event payload previews also use these download slots and the same
sequential reader. `TrajectoryPayloadService` resolves the exact event in a complete
validated journal, and the existing CAS codec verifies the whole bounded source
while retaining only a prefix. Source and preview hashes remain separate; bridge
setup contains no text. Both raw diagnostics and Run Journal use one cancellable
UI consumer, with no new publication/store. Bounds, UTF-8 handling and remaining
qualification gates are owned by [Trajectory query](trajectory-query.md#payload-preview-delivery).

Context Inspector's opt-in request JSON uses `PromptContextInspectorDownloadService`
and the same download slots/reader. The bridge carries snapshot metadata and a
`rawData` lease, never `rawRequestJson`. Reservation precedes inspection; the existing
512,000-character preview is surrogate-safe and transported as strict UTF-8 inert
text within 2 MiB. The browser verifies the payload before rendering, retains one
bounded raw-text cache and closes the lease on success/failure, panel close or chat
change, including late setup responses. Closing cancels delivery, not an already
running synchronous compiler capture. This is a disposable diagnostic projection,
not a new resource publication/store; compiler and context-budget semantics are
unchanged. Raw JSON now serializes directly into a bounded preview writer and stops
enumerating the request at the first character beyond the limit. String/property
prefixes also bound Json.NET escape-buffer allocation before serialization. Small
requests retain their exact JSON; large ones retain the same surrogate-safe prefix
and explicit truncation marker. No full intermediate JSON string is built. This
closes the Inspector serialization-allocation defect host-neutral, not the memory
cost of the existing compiler/input snapshot or real WebView2 qualification.

Saved Model Context event and original bodies use a separate opt-in download lease.
The owner opens the exact retained CAS body with full hash verification before
exposing any bytes; the shared data plane keeps that stream and serves sequential
256-KiB chunks without a whole-body allocation or a 50-MiB source ceiling. The
file-backed Web save checks each chunk hash before writing, aborts on failure and
closes the lease. WebViews without a file picker use the legacy whole-Blob save;
the Inspector's 50-MiB in-memory viewer bound applies only to rendering, not to
file download. Windows/WebView2 file-picker behavior still needs target-host evidence.

The unused `getRuntimeLog`/`clearRuntimeLog` bridge commands, inline response DTO
and exclusive tail/clear helpers are removed, not replaced by a new download.
The existing UI log is WebView-session-local (`app-core.js`/`app-logs.js`), with no
runtime-file reader. Runtime file logging remains unchanged; existing log files
are neither cleared nor migrated by the cutover. Retired commands fail as unknown
bridge messages.

Text/Markdown/PDF text pages, images, thumbnails and PDF renders travel through
that data plane. Typed bridge DTOs carry metadata/leases, not page text or base64.
Text leases close after each bounded page; media leases close on replacement,
eviction and chat change, including late responses. Full text is an explicit
bounded user action, not an eager workspace cache.

Artifact list/resolve descriptors now advertise admitted binary views through the
existing `representations` and typed `viewCapabilities`: image (current byte-array representation), image
thumbnail (512 KiB), PDF page (10 MiB) and PDF thumbnail (1 MiB). The existing media
owner supplies these metadata-only capabilities only for matching exact attachment
evidence and admitted kind/MIME/extent; an unconfigured attachment reader advertises
no attachment binary views. These are `maxPayloadBytes` object bounds, not renderer availability.
Binary views advertise sequential byte offsets/streaming and separate 256 KiB
`maxBatchBytes`/`maxItemsPerBatch` limits. Gateway rejects unsupported views and row/field
selectors before source hydration. Captured and retained views obey the same
per-view byte limit and MIME contract; retained data cannot bypass negotiation.
Newly retained PDF page and page-thumbnail metadata views carry their exact
zero-based `page-range`, not whole-PDF coverage. A selected page must be within
the exact attachment's page extent before rendering or retained lookup. A retained
page record must name that page and the same source page count; mismatches fail
without recapture. Older internal page metadata recorded as `whole` remains
readable when its page identity checks pass, but Inspector reports that stored
coverage as unknown rather than claiming the entire PDF. Real renderer delivery
still needs target-host qualification.
The same owner also exposes `raw` for exact attachment-backed image/file/attachment
artifacts, including empty originals. It reads and verifies original byte length
and SHA-256, never extracted text or rendered output. The retained `binary:raw`
view uses the existing CAS and must still match the exact source evidence; missing
CAS never falls back to the original reader. Control setup contains metadata only.
Delivery uses the same binary lease with sequential byte offsets and chunks up to
256 KiB; raw has no row/field/page selectors. The source MIME stays
in the descriptor; the raw payload/HTTP MIME is inert `application/octet-stream`
under the shared no-sniff/CSP route. HTML bindings accept `view: raw`, and the same
`RN.resources` binary consumer and standalone export return original byte chunks.
The same raw owner also admits committed CAS originals for file, Markdown, plan,
task-list and chart artifacts, without requiring an attachment reader. Discovery
checks kind, exact hash/length, byte-array representability and absence of attachment
provenance, without loading bodies. Reads verify the original CAS bytes directly;
they never reserialize JSON, normalize text, hydrate `InlineText` or reconstruct a
missing original. Broken/ambiguous attachment provenance and malformed metadata
cannot become a stored-body fallback, including on retained reads. Internal
checkpoints and HTML workspace aggregates are not raw files. Exact raw views and
their byte payloads use the same authority retention roots and historical access.
Workspace file members also offer `raw`: UTF-8 bytes of the exact committed file
source, not bytes of the parent workspace JSON. BOM, CRLF and Unicode are preserved;
the byte hash matches the same member's `source` CAS payload. Empty files are valid.
The existing member catalog verifies complete encoded bytes. Data-binding
members deliberately do not offer `raw`: a binding descriptor is not the bound data;
consumers read that resource's advertised view instead.
`ChatArtifactResourceProvider` owns all raw capture through `IResourceRawSource`;
the former viewer raw-reader is removed. Gateway resolves the exact descriptor,
preserving member identity, verifies length/hash before registering a view and uses
the existing binary retention/chunk route. Workspace edits do not replace historical
file reads, and missing retained CAS is not rebuilt from the parent snapshot.
No new reader tool or store is introduced. The implemented original-byte domains
(attachments including PDF/image/text, stored file/JSON artifacts and workspace
files) now negotiate raw through this path. `UpsertDataSource` already publishes a
JSON file artifact; its binding is not another raw source. This does not require
inventing `raw` for every live Office, catalog or state projection. Real
Windows/WebView2 qualification remains open.

Retained binary metadata is read through the shared snapshot reader, with a 4 KiB
JSON bound, strict UTF-8 and bounded typed parsing. CAS failures retain the
shared reader's error code. Invalid record structure, mismatched payloads and
extra JSON return `RESOURCE_SNAPSHOT_UNAVAILABLE`. The embedded payload must match the view hash and
its exact retained part (hash, length, MIME and protection), so readable metadata
cannot bypass the authority's CAS retention roots. Failed reads publish no head
or generation and do not repair the retained record.

Binary opens reserve capture capacity before provider work in the existing 50 MiB
upload/download transfer budget. A lease verifies and retains its bounded CAS body
once on the first chunk, then serves sequential slices without per-chunk CAS
rehydration. Completion frees the buffer/reservation; close, expiry and failure
invalidate the lease, keeping busy-operation capacity until that operation exits.
Empty resources still verify their CAS on a zero-byte read. No second durable
store or producer queue is introduced; full bounded CAS verification remains, not
constant-memory decoding from disk.
Artifact image/PDF/thumbnail consumers use the shared verified chunk accumulator
before creating cache-owned blob URLs; cache eviction/chat close cancels pending
delivery and revokes URLs. No image element points directly at the capability URL.
`RN.resources.read/stream` yields byte chunks with `offset`, `nextOffset`, `done`;
fields and out-of-sequence offsets are rejected. Standalone export manifest v2
stores bounded binary parts with byte offsets and lazy verified offline slicing;
v1 manifests are explicitly refused by the current assembler, with no fallback or
rewriting of previously exported HTML files.

Authority notifications coalesce to bounded scope/generation metadata.
`RN.resources.subscribe` receives authorized binding names only; it does not create
a pushed dataset or another freshness cache. Notifications currently reach
in-process windows; other processes catch up on fresh shared authority capture.

`HtmlWorkspaceExportService` prepares export leases through the same data plane.
After capture, all head bindings must match one frozen authority tuple; explicitly
historical bindings stay exact. Head opens and the final export set use the common
`EvidenceStateReducer` against resource and dependency scopes. Matching the derived
head alone cannot pass when its schema/mapping/source has changed or is unknown.
Exact historical views remain readable. Export never changes binding policy or creates a
second head/body store. The UI pulls the complete export in bounded sequential
batches: at most 32 bindings and 8 MiB per part, without a total-part or
aggregate transport-byte ceiling. Failure, cancellation/chat change or mixed revisions prevent download and
release prepared leases. No bulk body crosses the ordinary control bridge.

The standalone HTML contains inert, integrity-checked snapshot parts plus exact
resource/coverage metadata. The same `RN.resources` handles/streams use a read-only
snapshot transport; parts hydrate only when read, with field/row/character bounds,
expiry and close/backpressure. Text/source, table/records and negotiated binary
views are supported. There is no live host/network fallback or head subscription.
Integrity checks require Web Crypto; missing/tampered parts fail explicitly.
ECharts remains the pinned local dependency. These host-neutral contracts do not
qualify actual Windows WebView2 capture or downloaded-file browser behavior.

## Audit decisions

The three normative contracts supersede conflicting pre-cutover area explanations.
[PROGRESS](stabilization/PROGRESS.md) records current work/Windows gates and
[MIGRATION_MAP](stabilization/MIGRATION_MAP.md) records completed consumer removal
and the remaining qualification, separately from optional improvements.
Existing Office adapters, mutation journal, event store and CAS remain canonical
owners, not parallel legacy/new paths.

The [2026-10-22 Resource Context audit](audits/resource-context-current-state.md)
adapts the new proposal to these existing owners. It distinguishes Office whole/
part reads from Workspace text limits and records request-provenance gaps. It
does not restart direct cutover or introduce another Gateway/compiler/store.

## Removed architecture

Removed in touched contours: per-chat VBA observation/refresh hash dictionaries and
callbacks; `VbaToolExecutor.Observations`; `HtmlAcceptedReadSourceResolver`; HTML
binding tool IDs/arguments/transforms/current JSON; independent model history/repair
assembly; free-summary resource authority; inline large pending payload duplication;
viewer text/base64 bridge transport; attachment base64 staging bridge and decoder;
trajectory ZIP base64 bridge body and decoder;
diagnostic event payload inline bridge text and whole-body-then-clip preview reads;
direct VBA editor module reads, controller JSON parsing and inline source bridge
body (now the same Gateway/CAS snapshot and bounded download owner);
inline VBA save/create code DTOs and the attachment-only browser chunk loop
(now shared bounded upload transport with separate consumer capabilities);
uploaded-HTML source bridge/DTO and independent preview cache, plus direct
attachment-text import reads (now exact Gateway pages through the same owners);
mutable-disk skill reference activation;
direct Skill Library reference reads and their inline body/fake mutation-result
bridge response (now published catalog → Gateway/CAS → shared bounded download);
inline SkillPackageDto core text in catalog/mutation projections and the separate
reference-only bridge action (now one pull-based skill source reader);
inline Skill Library core/reference mutation bodies and reference source echo
(now one bounded upload consumer, retaining the existing guarded mutation owner);
inline Tool Library mutation requests in Save and save-before-install
(now one bounded upload consumer through the same guarded authoring/commit owner);
inline Tool Library schema/code/README/component catalog and response bodies,
plus the UI whole-catalog body serializer/component reconstruction fallback
(now exact selected source through Gateway/CAS and shared download);
inline generated builtin documentation controls and state-wide documentation/body
request caches (now committed documentation CAS parts, exact catalog children and
the same bounded download owner, with one selected cache and no generator fallback);
`common.tools_definition_read` and its direct authoring-file reader/native binding
(now metadata discovery and exact tool-source reads with catalog-dependent evidence);
`common.prompts_read`, its current/defaults bundle and direct-settings native reader
(now exact published prompt/default field resources through the same generic reader);
separate state/Office retained text readers, externally hash-bound Office/state/catalog
continuations, and read-side exposure of prepared state/context/catalog identities.
HTML workspace file/data Save/create inline bridge bodies are also removed; the
four UI callers share one upload writer and the existing guarded domain owner.
Outgoing `HtmlWorkspaceDto.Files` domain-body cloning is removed from all four
projection sites; editor/preview/export now pull exact source through the same
member provider/CAS/download. Preview assembly refuses missing source bodies.
No compatibility alias, dual-write or feature flag restores these paths.

The acceptance reconciliation below replaces the former blanket TODOs for
"remaining consumers", named resources and cold-replay/retention optimization.
Do not treat those labels as authorization for further provider expansion.

## MASTER acceptance reconciliation — 2026-09-07

This reconciles MASTER §8 with the implementation and focused host-neutral checks.
It is not Windows qualification or an assertion that every repository path was
exhaustively proved. Final closure is host-neutral only (2026-09-07); the user
initially deferred two source-allocation limits; Inspector serialization is now
corrected host-neutral, while Outlook remains unresolved.
Test method names below are in `tests/RNAssistant.Harness`; implementation owners
are in `src/RNAssistant.Office/Services` unless another layer is stated.

| MASTER scenario | Current implementation / existing check | Remaining acceptance gap |
|---|---|---|
| Historical exact revision; continuation cannot cross revisions | Gateway/ResourceSnapshotReadService; `ResourceLiveContinuationsUseLogicalRevisions`, `ResourceRetainedPayloadsFailClosed` | No new architecture required by this review |
| Restore/rollback create new lineage even with equal bytes | ResourceMutationAuthorityObserver; `LocalResourceRestorePublishesNewLogicalRevision`, `VbaRestorePreservesExactSourceLineage` | Real Office restore remains Windows evidence |
| Save As preserves logical document identity | Document authority binding; `DocumentAuthoritySurvivesSaveAsAndSeparatesCopy` | Real COM/window lifetime remains Windows evidence |
| Guarded write cannot publish over unexpected head | HostRuntime/domain guard, mutation lease, authority compare-and-publish; extended `VbaConfirmedMutationRejectsStaleSnapshot` | Checked host-neutral: another chat observes a replacement revision while confirmation waits; stale confirmation performs no mutation/publication or backup. Guard mismatch may separately publish conservative ExternalDriftObserved/Unknown; the competing historical snapshot remains intact |
| Changed/no-op/unknown effects; cross-chat invalidation | ResourceMutationAuthorityObserver/OfficeResourceMutationDomain + Core EvidenceStateReducer; `ResourceTwoChatMutationsReachCompiler` | Checked through two executors sharing document authority, native Excel read/write, persisted paired read facts and actual ConversationModelSession.CreateRequest. No-op retains current evidence; changed-without-captured-after-state and lost-read-back remove uncertain content. Compiler/historical reads perform no Office I/O or replay |
| One coherent frozen authority tuple | UseInput carries the captured catalog generation through CreateAsync/RebindAuthority; CompileCurrent checks it against the same frozen CaptureMany tuple | Fixed host-neutral: intervening publication fails before compilation/request dispatch; the extended `ResourcePromptPublicationIsFrozen` checks rejection, fresh rebind and retained request/repair |
| Every normal model request uses one compiler | ConversationKernelAdapter.Model → ConversationModelSession.CreateRequest → ModelContextCompiler; repair also uses compiler; `ResourceCompilerFiltersBeforeBudget` | Preserved in final cleanup; no second builder |
| Large payloads remain reference-first/bounded | Existing CAS/download/upload owners; `ResourceRuntimePayloadStorage`, `ResourceCompletedCallDoesNotHydrateArguments`, binary/raw admission cases | Known source-allocation limits below are not closed by transport bounds |
| HTML/viewers use Gateway, not copied current JSON | ResourceDataPlaneService and resource-backed bindings; `ResourceBoundedTableLeaseUsesOneSnapshot`, `tests/web/resource-data-plane.test.js` | Real WebView2 qualification; HtmlWorkspaceDataSource now contains binding metadata, not the removed Json body |
| Slow consumer cannot create unbounded buffering | Pull-based reads, busy/lease/byte limits; `ResourceBinaryChunkBudget`, sequential stream/download/upload browser cases | Real WebView2 responsiveness qualification |
| Schema/mapping change invalidates derived currentness | ResourceStateProvider/ResourceDerivedViewService + reducer dependencies; `ResourceSchemaMappingDerivedPublication` | No new semantic layer required by this review |
| Wave 5 retention roots and unavailable historical payloads | Core CasMaintenanceService scans chats, VBA journal, authority revisions/views/parts and mutation journal; `ResourceUnpublishedRevisionRetention`, retained missing/corrupt-CAS cases | Conservative retention already protects roots; do not invent a new GC/checkpoint subsystem |

Finite closure status:

1. **Catalog capture correctness — complete host-neutral.** The generation from
   `UseInput` accompanies the active tools/skills/prompts into the model session.
   `CompileCurrent` compares it with the catalog scope in its single frozen
   `CaptureMany` result, before compilation or receipt publication. An intervening
   publication returns `RESOURCE_CATALOG_CHANGED`; no mixed request reaches the
   provider, and no automatic model/tool replay is introduced. Fresh capture/rebind
   permits the next request. Publication after freeze cannot alter that request;
   repair also closes over the original catalog/settings/budget rather than later
   rebound session fields. The existing frozen-prompt test now deterministically
   covers this interval. Published global-tool projection does not rediscover
   document VBA; bound host/document registrations come from the input owner.
   Local closed-document runs and default publication refresh perform no incidental
   Office discovery. Explicit Library/document discovery keeps its existing guarded
   owner. Owner: existing catalog capture/model-session owners.
2. **Integrated mutation acceptance — complete host-neutral.** The new two-chat
   scenario covers changed/no-op/unknown through native Excel execution, the shared
   journal/authority and the next actual model request. Verified change without a
   captured complete after-state yields an Unknown head, while the durable effect
   remains VerifiedChanged (distinct from UnknownAfterDispatch). No-op preserves
   the head/generation; prior frozen requests and historical CAS remain unchanged.
   The existing stale VBA confirmation case now checks competing authority state,
   no mutation publication/backup, separate conservative guard-drift publication
   and retained replacement bytes. Two focused checks cover all four scenarios;
   no production change was required. Finer sectional validity is not mandatory:
   Evidence/Compiler §5 and Authority §47 permit conservative head semantics.
3. **Source allocation — Outlook unresolved; Inspector fixed host-neutral.** Outlook `MailItem.Body`
   allocates before its ceiling is checked (tracked in RISK_REGISTER). Inspector
   JSON serialization now stops at its bounded preview, including bounded escape
   buffers; compiler/input allocation is unchanged. Owners and revisit triggers are in
   [BACKLOG](stabilization/BACKLOG.md#user-deferred-source-allocation--2026-09-07);
   risks remain open. This is permission to finish host-neutral cleanup, not evidence
   of bounded-source safety or a new diagnostics/performance project.
4. **Final cleanup — complete host-neutral.** The removed public readers have no
   execution/catalog path; their remaining identifiers reject incompatible accepted
   history explicitly. The copied HTML data API/store is absent. Final corrections
   separate normalized VBA guards from immutable raw bytes and remove incidental
   document discovery from global publication projection. Reviewed R61 inventory
   (66 ids/66 variants), current HTML diagnostics and delivered Plan/VBA resource
   assets replace stale fixtures; completed backlog items are removed. Fourteen
   focused harness cases and eight Plan browser-script cases pass, not a full-suite
   or Office validation. Conservative retention roots are already implemented;
   checkpoints/finer coverage are optional improvements, not unfinished migration.
5. **Remaining required qualification — Windows/Office/WebView2.** Accumulated
   live-provider, COM/lifetime, model and UI evidence remains open before formal
   release or claims that those environments are qualified. No new provider kinds,
   universal raw expansion or generic
   cleanup workstream is scheduled.

## Delivery order

MASTER waves are one dependency-ordered implementation: shared foundation →
mutation/evidence → frozen compiler → reference-first HTML/viewers → schema/derived/
catalog/retention cleanup. Host-neutral checks do not close real Windows x64 +
Office x64 + VS 2022/WebView2 qualification or any release gate.

## Shared selectors and retained context — 2026-10-01

Read, HTML binding and JS share `ResourceSelectorContract`: semantic target,
explicit value view, optional record-array path and separate integer `pageIndex`
for rendered pages. Office record paths are runtime-owned; omit path. HTML's view
is required and binding policy defaults to head, with explicit exact snapshots.
Whole resource and core skill reads use the same bounded, revision-pinned Gateway
assembler; partial pages cannot masquerade as complete loads.
The retained reader transfers its already verified complete text within the read
operation. `ReadWhole` consumes that text directly instead of rereading CAS for
each internal page; `ReadLines` slices the same materialization and records only
the excerpt as observation bytes. Publication, exact revision and whole-read size
checks remain required. Other paginated providers still use the bounded assembler.
No body survives as a cache for another operation.

After compaction `ContextWorkingSet` supplies original archived call/result
candidates and mandatory/optional priority. `ModelContextCompiler` owns currentness,
exact coverage deduplication, hydration and projected token budgeting for both
active and archived bodies. Active visible coverage takes priority; an input
reference alone cannot replace source bytes. Archive admission retains at most
32 bodies, considers at most 64 body candidates and charges cumulative input bytes
against the request payload limit before hydration. Bodies then consume their
actual projected token cost, removing the earlier byte-as-character estimate.
Current mutation sources use the same lazy path. The compiler creates operation
receipts from the original facts and applies the residual budget. Mandatory unresolved outcomes
remain required, including with no optional budget. Optional receipts are selected
newest first within the 24-receipt/2,048-token bound. Materialization examines at
most 64 optional candidates and charges call/result input bytes before CAS reads,
capped by the smaller of 256 KiB and the request payload limit. Rejected receipts
still consume this allowance; earlier affordable candidates remain eligible
within it. Accepted calls supply semantic targets absent from result data, without
including write arguments in the receipt. Missing selected exact bodies fail
explicitly rather than substituting an externalization header. The context receipt
records actual hydration and each original payload, including omitted candidates.
No operation is executed by this path. It never rereads
Office to construct a prompt and never replays mutations. Bodies may leave the
request budget without changing their original terminal outcome or existence.
See the [continuity contract](conversation-protocol.md#agent-continuity-audit--2026-10-01).

## Model resource labels — 2026-10-26

[Reference revision 4](protocols/CONVERSATION_RESPONSE_V8.md#typed-references-revision-4)
keeps T calls internal and exposes eligible E results. R identity/provenance is unchanged;
lookup accepts `r1@V2` but does not normalize semantic targets or source text.
R never becomes a tool argument or finish evidence.

[ADR-0018](decisions/ADR-0018-typed-model-references.md) permits short `R1@v2`
labels beside the actual model source block: `data.ref` on a delivered
`core.read`, or `ref` on a hydrated current-source header. No floating
`resource_refs` list is emitted. `R1` is scoped logical identity; `v2` is the
ordinal of an observed exact revision, not a resource authority generation or edit
count. One canonical conversation-store allocator records bindings from typed message observations and
exact saved-request links in the existing chat stream. Inspector only reads bindings;
resource grouping uses scope/URI/revision, never display aliases. Same scope/URI/revision keeps its label; another scope cannot share identity.
The model still supplies semantic targets, never these labels as a revision/guard.
Body omission, coverage and currentness retain their existing explicit contracts.
The single typed observation must match the displayed view/coverage and the exact
scoped binding. Multiple excerpts of one revision keep one `R` and separate ranges.
Search/discovery/outline do not currently persist per-item scoped bindings, so
their targets/snippets remain navigation without inferred resource labels. Historical
operation receipts retain `E`; an omitted body gains no source-delivery label.
This is a model wire projection only; canonical result/CAS/evidence and diagnostic
resource navigation remain unchanged. Exact saved requests expose the new placement.
