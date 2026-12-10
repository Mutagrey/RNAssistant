# Session event stream

## Indexed event types — 2026-12-10

Disposable index v31 records the projected event type for each chat write.
Peer, spawn and control locators supply the type for each participating chat.
Opening an older index triggers the existing local rebuild from the canonical
journals. The journal frames and CAS retain their formats.
[Raw page semantics](trajectory-query.md)

## Exact native operation resolution — 2026-11-16

An operation that can outlive the caller carries a runtime-created
`ToolOperationReference`: exact document session, generation, run, call, normalized
call signature, status resource and status view. It is retained in typed progress;
model arguments, source text and arbitrary JSON do not supply this authority.
Power Query is the first consumer. Its timeout publishes one Unknown terminal;
native completion never rewrites that fact or calls its terminal publisher again.

A subsequent accepted `core.read` can carry a typed `ToolOperationObservation`.
A complete, fresh, mutable whole-status observation satisfies only the matching
inspection requirement. Releasing the replay guard additionally requires the
exact operation reference, confirmed terminal/stopped state, safe-to-invoke flag
and an observation later than the original terminal and no earlier than native
completion. Running, unrelated, partial, stale, immutable or source-view reads
cannot release it. This permits a new invocation under the normal guards; it does
not replay the old call, prove its data correct or rewrite its historical outcome.

`StoppedUnverified` is a distinct lifecycle observation: native work is positively
known to have stopped, but its business result remains unverified (for example,
the worksheet overflow check was unavailable after synchronous refresh returned).
It requires positive stop evidence and can release only the exact guard through
the subsequent independent accepted status read. The original Unknown and native
result uncertainty stay unchanged. Plain `Unresolved` cannot acquire stopped/safe
flags. Confirmed session closure ends ownership but never becomes
`StoppedUnverified` or authorizes replay of an effect before closure.

The accepted read remains an ordinary canonical terminal fact. Disposable index
schema v29 adds exact call/resolution locators to `context_required`; index rebuild
reconstructs them from canonical facts. `IToolOperationResolutionStore` /
`IRunOperationResolutionReader` allow bounded kernel restoration to verify the
exact resolution even when its read is outside the replay window. A missing,
foreign, newer-generation or unverifiable locator cannot clear Unknown. Frozen
fork projection preserves provenance. No second durable store or history reset is
introduced. A host restart without a persisted matching observation leaves the
operation unresolved; the runtime never automatically resumes its native effect.

## Full application backup v3 — 2026-11-16

The current application envelope is `rnassistant-application-backup-v3`, owned by
`CasMaintenanceService`. It supersedes the open mixed-generation backup note in the
historical cutover sections below. The manifest covers validated legacy and native
journals, CAS, settings/DPAPI bytes, drafts/prompts, attachments/local assets,
tools/skills/vendors, managed plugin/HTML copies and Workspace/Office identities.
Restore verifies the manifest and byte closure, rebuilds the native index and publishes
only to a new root outside the live root. External projects/live documents remain a
separate cold-filesystem operation. Old-writer quiescence, power loss and Windows/
Office/DPAPI qualification remain open. Contract:
[CAS maintenance](cas-maintenance.md#full-application-backup-and-clean-restore--in-review-2026-11-16).

## Native tool outcomes and successive writes — 2026-11-16

`17.3.6-dev` completes the existing conversation/resource composition for registered
typed mutation and opaque-action tools. Dispatch admission uses the exact captured
runtime policy instead of a second tool-name allowlist in storage. The resource
observer uses the existing domain intent, preparation, dispatch and read-back owner.
Each prepared attempt still binds the accepted call and durable runtime entry;
terminal publication requires that call's exact resource receipt, an atomic
supported metadata change, a verified no-effect or an honest Unknown. A tool name
alone never supplies effect proof.

Native VBA module authority intent uses the exact live component already resolved
by the typed prepared owner, bound to its version, operation and accepted arguments.
A semantic backup target does not fall back to the invalidated project container
as the mutation target. Explicit restore still rechecks the pinned backup/current
component and keeps its own new dispatch/read-back/terminal lifecycle.

An unversioned aggregate preparation may follow a coarse Unknown head caused by a
verified owner change. For a normal-return opaque invocation, it additionally needs
the exact persisted `ToolCompleted` fact with `OpaqueActionCompleted=true`, its
resource outcome link and terminal cursor. The next accepted invocation is distinct;
the previous head-producing receipt must still match. This optional
`PreviousInvocation` witness is part of the prepared fact's fingerprint, is verified
outside the resource append lock, and is checked again on rebuild. It does not
reclassify the previous effect or prove the contents of the document. Missing,
foreign, superseded or unconfirmed terminals do not release a genuine Unknown;
exact/version-pinned targets keep their existing guards. Rebuild never dispatches.

`core.patch` retains targets in accepted order. The journal checks each publication
against its target ordinal, owner effect, status, after-state and impacts. A target
verified unchanged before dispatch keeps its exact source as the after-state and
needs no publication. Lost acknowledgement leaves the affected target Unknown,
including when a durable receipt exists. Rebuild checks the same evidence. See
[text mutations](text-mutations.md) for Office and Workspace batch limits.

Workspace binds each file mutation to the accepted call and its runtime entry
when preparing the resource attempt. This covers write, patch, replace, copy,
move, delete and restore, including streamed files. A patch also records the
target ordinal. If the file publication survives an interruption before the chat
terminal, recovery retains the owner receipt and reports the interrupted call
as Unknown. Reopening the chat never repeats the file operation.

The terminal retains the exact inspection target for uncertain file writes.
Replay rebuilds the outstanding inspection from the same facts. A later complete
live observation of that target allows progress while cumulative health stays
Unknown. A failed exact inspection can require manual verification. An unrelated
read or a retained historical body leaves the obligation open.

Workspace freezes the active history and restores bounded candidates once per
model preparation phase. Authority selection and compilation share that window
with the actual prompt budget. Compaction starts a fresh phase. Stop reaches
journal admission, candidate loading and cancellable body reads before HTTP.

Current-chat `chat.rename` validates the accepted title, self target and changed/
no-op status against metadata in that same terminal commit. Addressed rename writes
the exact target metadata first and stores a deterministic target OperationId/revision
in the source terminal; the journal validates that target commit before acceptance.
A stale, busy, unavailable or substituted target is rejected before mutation. Neither
self nor addressed rename fabricates a document resource receipt.

Focused integration cases use the actual router, resource journal and Office tool
executor with a fake Office backend. They cover Excel sequential writes and
confirmation, opaque return versus unresolved effect, routed VBA replace/patch/
delete/restore, skill publication, metadata rename, lost acknowledgements and
native rebuild. They supplement older isolated/legacy adapter fixtures and do not
qualify COM, Windows/.NET Framework or WebView2. Legacy imports and bounded native
context wiring are already present in base `06664fc`; this slice preserves them.

## Explicit native history import — 2026-11-16

The requested upgrade recovery supports an explicit transfer from a retained legacy
chat into the ordinary storage-v2 catalog. `ChatStore.ImportLegacyRecoveryChat`
reads a pinned source/revision; `ConversationJournalRouter` and the existing native
journal own publication. Chat ID, document/workspace scope, dates, title and readable
messages from readable legacy formats 6/7/8 are retained. Office authority must match the persisted identity registry;
Workspace identity must match its saved connection. The active document is never
used as a substitute. A current chat or deletion tombstone with the same ID refuses
import; existing data is not merged or replaced.

One atomic `chat.imported` fact references an immutable original snapshot, bounded
message chunks and a complete CAS manifest. Historical rows have explicit
`LegacyHistory` provenance and the UI marker «Перенесённая история». Plain human
text can remain conversation context; old protocol/tool/runtime/effect rows are
presentation only and excluded from new model context. No native run, checkpoint,
accepted call, input, approval or effect is fabricated from history. The ordinary
128-message commit limit and native execution validators are unchanged. A later
user message starts normal current-contract work; it cannot resume the old run.

Office composes the bulk upgrade path as `LegacyChatMigrationService`. It owns one
in-memory job, reads legacy catalog pages of at most 25 records, and invokes the same
exact `ImportLegacyRecoveryChat` transaction once per readable source. The job holds
one `RuntimeStorageActivity` marker for its lifetime so CAS garbage collection, full
backup, restore and runtime clear remain excluded; it does not hold the global
registry while reading the archive or between imports. Catalog reads therefore remain
available, while destructive maintenance fails closed until the job ends. Typed
start/status/cancel operations expose bounded progress and the first 50 issues.
Cancellation finishes the admitted import and starts no later one. WebView visibility
does not own the job; application shutdown cancels it. The job itself is intentionally
not persisted. A later start revalidates the archive and returns existing durable
receipts as `alreadyImported`, without duplicating or overwriting native history.

Saved attachments and supported immutable artifact revisions must have verified
bytes and prior publication proof. Immutable resource metadata/snapshot heads are
staged through the native resource owner before chat visibility. Mutable Office,
context and workspace heads are not rewound. Original snapshot and embedded CAS
references are reachable through the native manifest, so index rebuild and backup
do not depend on retaining the old chat files. Bounds: 200 000 messages, 64 MiB
snapshot/chunk/manifest, 64 messages per chunk, 256 MiB per embedded CAS object,
1 GiB total embedded CAS bytes and 10 000 linked resource revisions. Missing or
unsupported closure refuses the chat before publication; partial staging can leave
only immutable resources, never a partially visible chat.
In particular, a retained removed artifact/snapshot whose deletion cannot be
preserved by the supported native closure refuses the whole chat. Import must not
turn a former removal into a visible live artifact. Archive preview remains available.

The receipt is keyed by exact chat/source/revision. Repeated import returns the
prior receipt without overwriting later edits. `getLegacyChatImport` is read-only;
after an unknown acknowledgement UI reconciles through it without replay. Receipts
remain available after subsequent messages or deletion; `targetDeleted` prevents
reopening a deleted chat. Indexes are disposable, while the
journal and CAS remain authoritative. Legacy journals are not rewritten or deleted,
and normal reads do not silently fall back to them. Migration is explicit rather
than automatic on startup. Real Windows/Office/DPAPI qualification remains open.

## Explicit legacy archive access — 2026-11-16

The active storage-v2 composition is unchanged. Diagnostics now offers an explicit
read-only legacy archive through `ChatStore.ReadLegacyRecoveryChats` and
`ReadLegacyRecoveryTranscript`. The reader reuses legacy event validation,
decryption and projection reducers; it never rebuilds SQLite, appends facts,
selects an active chat, hydrates a continuation or resumes an old run. No implicit
fallback or dual write is introduced. The former unconditional notice that old data
was preserved is replaced with directions to an explicit check of the actual profile.

Catalog pages contain at most 50 records (UI: 25). Transcript requests address a
catalog source ID and exact revision with message/character cursors; one response
contains at most 65 536 characters and 100 messages (UI: 32 000 characters).
The text includes retained protocol/tool-call rows as inert text. Attachment names
are shown; separate CAS result bodies remain outside this transcript. The reader
does not claim a complete export of resources, run evidence or plugin releases.

Each chat journal is bounded to 64 MiB, 8 MiB per event and 200 000 events. Changed,
incomplete, oversized, unreadable/protected-with-wrong-key and linked paths produce
explicit refusal/status without repair, truncation or deletion. Regular ancestor
paths and source identities are checked; canonical files are held for read during
validation. Existing storage/run coordination continues to exclude maintenance.
Plugin migration and source recovery are owned by [Plugins](plugins.md#explicit-registration-import--2026-11-16).

Missing addressed active-store sessions have a typed `chat_session_not_found`
bridge failure. Only the exact selected uncommitted draft may be read from memory;
a persisted cache cannot resurrect a deleted/unavailable chat. UI stops background
polling for that address until a successful explicit reload. A successful addressed
history import can trigger that reload; merely seeing the error never imports data.

## Storage-v2 production composition — 2026-11-16

Office, Workspace and plugin application roots now use the same production
composition: `ConversationJournalRouter` for conversation/event ports,
`ResourceJournal` for authority/revision/mutation ports, one `DocumentArtifactStore`,
`WorkspaceFileService` and `ChatBlobStore`. Groups, Plan/Task observers, HTML
versions, vendor packages, plugin registrations/results, attachments, workspace
files and run recovery receive those existing owners explicitly.

Production uses `ChatStore` to read retained archives, prepare explicit imports and
audit CAS reachability. The legacy stream writer lives in
[shared test fixtures](../tests/RNAssistant.Testing/LegacyStorage/ChatStore.Fixture.cs).
Harness and MockDemo compile those partials alongside Core sources. Check the standalone
Core project when changing this boundary. Group changes use
`ConversationGroupService` and the scoped resource journal in every host.

Workspace Browser contributions receive the same authority, revision, mutation and
CAS ports for each run, including the configured protection key. They do not create
an unprotected journal. Runtime clear removes the canonical data; journal owners
reopen the disposable projection on the next operation. Plugin reset recreates all
conversation-dependent owners together and transfers HTML version notifications to
the new owner, detaching the previous one.

Default Workspace application and plugin readers load the configured protector
before creating resource owners. A missing configured key rejects construction;
they cannot install an unprotected journal beside protected CAS.

A new, uncommitted chat may read an empty input journal before its first submit.
This exception requires revision zero, the exact document/workspace scope and an
unused chat ID across retained cards, including tombstones. It creates no durable
chat and does not relax persisted, stale, deleted or foreign identity checks.

Run reservation, maintenance and nested journal/CAS activity share one synchronous
run-registry coordination owner per canonical path and thread. Reentry does not
flow to Task.Run; asynchronous tool/skill mutations acquire and release the gate
inside their worker. Waiting for an occupied exact run lease releases the registry
between attempts so the current owner can publish its terminal journal facts.
Maintenance still excludes new reservations and observes the existing activity and
exact run leases.

A retained `ChatStore` instance is read-only maintenance/archive input used to inventory CAS
references and explicitly read the preserved legacy generation. It performs no active chat/resource
write. On a load interrupted by a concurrent metadata revision, the journal retries a
consistent full read a bounded two times rather than returning a mixed projection.

The original cutover started with empty history. Legacy chat and resource JSONL, CAS,
settings, keys, tools, skills, workspace associations and documents were left outside
the active reader. The explicit migration above now transfers supported selected
history and plugin registrations without changing the retained generation. Initial
UI state directs users to inspect and transfer their old data. Real Windows x64,
Office x64, DPAPI and WebView2 behavior, writer quiescence across old processes,
power-loss durability and full mixed-generation application restore remain release
qualification gates.

## Isolated storage-v2 root — 2026-11-16

Canonical `ConversationJournal`, `ResourceJournal`, `StorageJournal` inventory and
the disposable SQLite index now address one explicit `storage-v2` root. A
create-only `generation.json` records the generation; conversation stream and
resource locks no longer alias legacy chat/resource directories. Existing legacy
chat and resource JSONL files remain untouched and are neither imported nor read by
the new owner. Immutable CAS, settings, keys and identity owners remain with their
current owners until the combined production composition switch.

The root is now the default writer target. A read-only legacy CAS inventory remains;
mixed-generation application backup and Windows/Office evidence remain open.

## Scope-routed journal composition — 2026-11-16

One internal `ConversationJournalRouter` now composes the existing per-scope
`ConversationJournal` owners for Office documents and Workspace projects. The
shared index resolves an addressed chat to its canonical stream; creation,
catalog, selection, move, delete, Store and event operations resolve the exact
document authority or workspace identity through the existing address fields.
The router owns no facts, mutable registry or second read model.

Office resolves the selected document authority before creating a transient chat.
Only an exact current host/key may use the adapter's runtime identity and current
path. Historical addresses use their retained authority; a new addressed document
uses its explicit path or exact catalog entry. Unknown or ambiguous addresses are
rejected. The runtime-only authority argument is validated against the destination
journal. Group tools resolve their owner from the exact source session on each call,
so switching the active document does not retain the startup document's group scope.

Missing index recovery scans canonical stream headers once before rebuilding the
single disposable index. Unknown chats do not inherit another scope or create a
journal. Actual `ChatSessionService` and `WorkspaceStore` consumers pass across
three scopes, addressed restart/index-loss recovery and host/key mismatch refusal.
Production roots now use this router. Windows/Office evidence and cross-process old
writer quiescence remain open.

Indexed reads check both byte offsets against the open segment before seeking.
If a restored segment ends before the indexed frame, the reader reports the
segment, sequence, required length and actual length. Workspace CLI exits with
code 5 before delivering the input. Only journal recovery may repair a torn suffix.

Accepted chat-frame fingerprints are checked against the stored raw object payload,
not a typed deserialize/reserialize round-trip. Optional/default properties added to
current model types therefore cannot invalidate an already accepted frame during
index repair. The outer journal hash and typed semantic validation still apply.

## Retained model attempts — 2026-11-14

Each HTTP request has one immutable AttemptId. The shared accumulator freezes one
transport-ended snapshot; protocol admission and runtime acceptance remain separate.
Protocol/provider rejection, cancellation, superseded input and runtime rejection
publish mandatory `ModelAttemptRetained` through AgentKernel/ConversationRunCommit
before another model request. The body contains only actually received visible
message/reason/decision, provider reasoning and refusal, with bounded fields and
explicit truncation/transport outcome. Partial JSON is never executed.

ConversationJournal stores the semantic ModelEvent, the run checkpoint and its
visible message in one existing chat.commit frame. ModelEvent and message share the
same CAS body and exact run/step; rebuild validates that closure. Existing bounded
history pages expose the activity. The legacy adapter uses `model.attempt.retained`;
this is no storage cutover or dual write. RuntimeProjection/ExcludeFromModelContext
keep retained attempts out of accepted assistant history. Optional raw trace is not
part of this guarantee.

Mandatory append does not use the cancelled model-request token. A recovered exact
receipt resolves a lost ACK without re-appending or requesting the model again.
Failed retention stops automatic retry, removes its uncommitted row from the accepted
native projection, and exposes an explicitly unsaved body in the existing live/view
projection. ConversationRunOwner retains the latest preview/unsaved body for view
reopen through existing Office/Workspace reads. ConversationModelProgress carries
AttemptId, revision, sequence, all visible fields and frozen transport outcome;
UI uses the same full-snapshot reducer. Only successful commits promise restart
persistence. Normal journal index-section admission has a bounded wait and typed
`index_sections_busy` failure; full repair has a separate bounded admission and
`index_repair_busy`. The actual repair and durable write remain synchronous and
mandatory once admitted. Uncommitted text is not process-crash storage.



## Bound catalog and plugin/browser consumers — 2026-11-14

The existing conversation port now owns bounded overview reads and attributed
agent-title writes. Native overviews use indexed first-four/last-32 locators with
pre-hydration byte/privacy limits; headers and metadata overviews read no bodies.
The shared catalog access keeps exact scope, idle lease and observed-revision guards.
Office/Workspace catalog enumeration and endpoint Store references use their bound
port, without constructing another adapter at each access.

Plugin/browser metadata and run-owner checks share the Workspace conversation
owner; WorkspaceHtmlVersionService requires that port explicitly. PluginStore
accepts the existing conversation/file/resource ports, and a Run Save cannot be
admitted without its exact active header. Partial resource/file/conversation
composition is rejected before creating owners. No backend lookup/fallback, replay or new
store is added. Native publication/receipt/rebuild and isolated journal/CAS restore
are checked through the existing plugin saved-version owner.

This removes the direct ChatStore reads in these consumers. Global Office/Workspace
scope composition, group/other resource-owner wiring, P3 costs and complete backup /
writer quiescence still precede P7. Default production storage and Windows/Office
qualification are unchanged.

## Journal definition-copy fork — 2026-11-14

Native fork facts now retain the existing ResourceForkService copy provenance in
one immutable CAS body (at most 256 source links / 128 copied revisions). The fork
frame contains its reference; later commits must preserve the exact hash. Full
load restores the typed links, while headers and message pages keep them cold.
CAS maintenance follows the reference; missing provenance fails load/rebuild.

The existing Office preparation and mutation observer remain the owners: preparing
or persisting copies alone does not publish heads. Only the verified authority
commit enables reads, including retained copies that were not selected as heads.
Schema/mapping/virtual definitions rebind through the existing graph copier;
materialized data and supplied-note bodies keep their original CAS references.
Historical messages and source evidence are not rewritten.

Actual Office tools/fork/gateway cover two mapping revisions, nested copies, deleted
ancestors and bounded reads. Receipt tests cover append/index faults, lost ACK and
isolated journal/CAS restore without inventing publication. Full Office backup still
refuses its unhandled documents.json identity registry. Workspace has no production
supplied-note/definition producer today; its fork feature is not expanded here.
Default composition remains ChatStore. Remaining consumers/composition, P3 costs,
complete owner backup/quiescence and P7 are open; Windows evidence is separate.

## Journal Workspace original fork — 2026-11-14

Workspace forks now inherit original-attachment locators through the existing
chat_attachment index in the same fork transaction. Headers remain in the accepted
ancestor message; original, extracted text and analysis bytes keep their CAS refs.
Lookup verifies the frozen ancestry even after parent edits or deletion. Presentation
refs use the child chat; historical payloads/evidence and source-message IDs do not
change. No snapshot/body copy, resource publication, new schema or store is added.

Local original membership must be referenced by the exact prefix and retained by the
parent. Injected off-prefix originals or changed attachment metadata are rejected.
A later reference can retain metadata even when its source occurrence is hidden;
this does not invent a visible attachment for Workspace semantic discovery.

Actual Workspace fork/read consumers, mixed shared Plans/originals, cold pages,
failed append, index failure, lost acknowledgement, two deleted ancestors and
journal/CAS restore are covered. The older Workspace path already preserves these
attachments; this is native cutover integration, not a default-writer switch.
Office supplied-data/definition copies are connected above. Remaining composition
consumers, P3, complete owner backup/quiescence and P7 are open; Windows evidence is separate.

## Workspace history Task authority — 2026-11-14

Workspace edit/delete already clear local Task selection. They now commit through
WorkspaceTaskListObserver, which prepares a Task-head reset before the history write
and publishes Unavailable only after durable read-back. The bounded intent records
the prior revision, removed message ID and, for edit, replacement user message ID.
Read-back requires a later revision, the requested removal/replacement and no active
Task selection. It proves this local reset, not the outcome of any previous tool.

Recovery tolerates later independent input. Lost chat/resource acknowledgement is
reconciled from saved state without replaying history; absent/mismatched proof
publishes Unknown. Original tool outcomes/repeat guards and canonical snapshot/CAS
roots remain intact. An already absent/unavailable Task head needs no extra resource
publication. Both default public Workspace consumers and native journal consumers
use the same owner; no new store, schema, adapter or hidden fallback.

Targeted checks cover delete/edit, both journal acknowledgements, failed append,
read-back mismatch, new explicit Task mutations, rebuild and journal/CAS restore.
P3 history/metadata costs, remaining resource consumers, complete owner backup/P7
and Windows qualification remain separate.

## Journal Task fork — 2026-11-14

Local Task snapshots now use the existing native fork/snapshot index boundary.
TaskListPublication prepares the exact prefix selection and parent closure for both
Office and Workspace; only the selected body hydrates. A closed prefix keeps its
history without activating an older revision. Snapshot metadata and CAS bodies
retain original locators; the child adds no copied snapshot delta or tool execution.

TaskListToolHandler returns typed snapshot references through ToolResultPersistence.
Office no longer reconstructs Task links from activity JSON, or rewrites historical
call/result/activity payload URIs during fork. Only presentation links rebase.
Source evidence and inherited Unknown guards keep their original identities.

Office uses its existing publication observer. WorkspaceTaskListObserver prepares
the child head, commits the fork, reads back the exact parent revision/boundary and
selected snapshot/hash, then publishes authority. Lost acknowledgement reconciles
only the exact saved state; missing or different state becomes Unknown without
replaying a Task operation or creating the child. Child edits, source deletion,
rebuild and Workspace journal/CAS restore retain independent authority.

The default Workspace consumer also gains correct Task selection/publication.
Default storage is still ChatStore. Workspace originals and Office definition copies
are connected above. Remaining composition consumers precede P7; P3 metadata/header/context/
summary usage, complete owner backup/quiescence and Windows evidence remain open.
Workspace history edit/delete authority is connected above.

## Journal checkpoint fork — 2026-11-14

Native forks accept local compaction checkpoints through the existing Office and
Workspace consumers. ContextCompactionRuntime owns their common preparation: retain
prefix metadata and its parent lineage, hydrate only the exact selected checkpoint.
Selection follows only when both its boundary and source activity remain in the
prefix. A shorter prefix or invalidated source selection never chooses an older
summary. Missing selected bytes fail before acceptance. This also fixes the default
Workspace consumer, which previously dropped checkpoint selection.

The same chat commit inherits chat_snapshot locators in the index transaction;
canonical metadata and CAS bodies stay in their original frames. Snapshot lookup
validates immutable fork ancestry. Message presentation links rebase to the child,
while claims, shared-publication provenance, tool evidence and payloads retain their
original identities. No new store, schema, copied snapshot delta or child execution.

Child compaction may append a revision to the inherited lineage. Lost acknowledgement
retry, two ancestor deletions, rebuild and Workspace journal/CAS restore preserve the
selected summary. Cold message pages read no checkpoint bodies. An inherited summary
does not discharge Unknown or prevent independent reads; history edits still clear
selection. Tasks/Workspace originals and Office supplied-data/definition copies are
connected above. P3 costs, complete owner backup, P7 and Windows/Office
qualification remain open; default storage is still ChatStore.

## Journal shared resource fork — 2026-11-14

Atomic native forks also accept published document/workspace resources through the
same Office publication observer and Workspace fork owner: shared Plans, document
HTML and document-owned originals. Historical member refs, attachment analysis and
HTML checkpoints retain their exact source occurrence; they create no child tool
execution or shared resource publication. Existing schema 27 and CAS roots suffice.

ArtifactWorkingSet copies shared metadata, links and exact selection independently
of the dialogue prefix, including detached resources and off-prefix tombstones.
ChatArtifact.CopyMetadata preserves origin/availability/removal fields without
serializing bodies. It replaces incomplete manual/JSON clones in both fork consumers;
the default Workspace path also benefits from this correction. Selected HTML still
hydrates through its existing preparation/read owner. Later shared publication
cannot retarget the fork's retained revision, and stale writes remain rejected.

For a document attachment inherited by a fork, the journal checks the complete
message header against the exact parent entry. New attachment bindings still
require the published original. An unavailable shared reference must already
belong to the pinned parent revision. An acknowledgement retry checks membership
against the accepted child receipt, so later parent changes cannot alter it.

Canonical validation retains the parent's shared membership, links and selection;
existing publication validation checks exact ownership. Lost acknowledgement retry,
source deletion, rebuild and Workspace journal/CAS restore preserve references and
bytes. Local Tasks/checkpoints/Workspace originals are connected above.

Document removal can hide a saved Plan or HTML selection after the parent chat's
last commit. Fork creation preserves that exact reference in the membership
manifest when the document authority confirms removal. Replay can therefore
validate the original selection independently of later document changes. Readers
apply removal when projecting the active selection.

Office supplied-data/definition graphs now use their existing preparation/publication
owners at the native boundary, as described above. Shared metadata/full-load costs remain P3; default production storage and Windows gates are
unchanged. Full application-owner backup remains open.

## Journal atomic text fork — 2026-11-14

Native ConversationJournal now accepts text-history forks through the existing
Office preparation/publication observer and Workspace fork owner. One chat commit
records immutable source address/revision/hash, prefix boundary and a CAS membership
manifest. Message locators retain original bounded frames and CAS bodies; copied
call/result presentation is never appended as child execution. A 140-message prefix
does not enter the 128-message delta field, and pages do not hydrate the manifest.
Source must be idle and exactly revision-fenced. Run, confirmation and assignment
state cannot be resumed by fork creation; altered source evidence is rejected.

The existing index copies frozen Unknown/repeat obligations, including those outside
the visible prefix, and reserves source T/E/R aliases. Schema 27 keys context_required
and context_dependency by chat as well as operation; source cleanup cannot change a
child's projection. Canonical operations, result receipts and resource effect proof
retain their original owner. Details and guards validate immutable fork ancestry.
Current-run recovery is not inherited. No new store, registry or authority exists.

Finish admission resolves inherited E aliases through that frozen ancestry and its
source revision, then rereads the original call/start/terminal records. The selected
child must still retain the complete exchange. Nested forks and source rewrites do
not rebind that proof; results created in a parent after the frozen revision cannot
become child evidence. A child's own later alias is resolved to its own execution.

Source rewrites/deletion and child history edits preserve inherited obligations.
Rebuild and journal/CAS restore reconstruct multi-generation membership and guards.
Lost acknowledgements retry only the same accepted command, even after source deletion.
Incomplete inherited tool exchanges are excluded in the disposable model view;
later history edits keep their canonical locators. Independent reads and new runs
remain available; possible unverified effects are not replayed.

This initial slice covers text and retained runtime presentation; shared resources
and checkpoints are connected above. Other local graphs still require their copy/publication
boundary. Their source preparation below remains available. Full-load/cloning costs, ancestry/header work
and inherited usage attribution remain P3. Production roots now use the journal
composition described above; Windows/Office qualification and complete application
backup are open.

## Journal fork preparation — 2026-11-14

Fork preparation now reads exact artifact bodies through IConversationStore, using
the loaded source revision and immutable metadata. ConversationJournal checks that
revision and delegates document bodies to DocumentArtifactStore; local Task bodies
keep their existing snapshot/CAS owner. This read neither reloads history nor
publishes a chat, resource head or execution outcome. Missing selected bytes fail
explicitly; a stale source revision is a concurrency error.

ChatCloneService hydrates only the selected Task and selected document HTML. Other
retained document revisions stay cold, including an unavailable older body. Shared
HTML keeps document identity/dependencies; it does not trigger conversation-owned
definition copies. Existing chat-owned HTML still requires its retained dependency
graph until the old composition is removed. Checkpoint cloning now retains exact
shared-publication provenance and failure state instead of dropping those fields.
Office uses the conversation port for preparation; Workspace uses it for transient
creation and commit. The existing adapter delegates only to the current default.

Text/shared acceptance and inherited execution obligations are connected above.
Tasks/originals and Office definition copies are connected above. Copied evidence
cannot become a new execution or permission to retry. Default storage remains ChatStore until whole-port
P7; no fallback, import or dual-write is added by preparation or text acceptance.

## Journal context state — 2026-11-14

Native ConversationJournal accepts typed context notes and local compaction through
the existing conversation port. Notes keep their user-instruction or supplied-data /
Office-observation role and exact payload; previews never replace source bytes.
Workspace now supplies these notes and their authority scopes to the shared compiler,
as Office already does. This consumer correction also applies before storage cutover.

ContextCompactionRuntime remains the checkpoint producer. Its local immutable body,
typed boundary metadata and activity are committed together; the reference manifest
adds optional ActiveContext. Existing snapshot storage now serves Task Lists and
compaction, with one chat_snapshot locator in JournalIndex schema 26. The source
frame field retains its existing TaskLists name; no second format/read path or store
is introduced. DocumentArtifactStore / ResourceJournal still owns optional shared
context publication. A failed shared publication never becomes a successful one
through the local checkpoint.

Full load reads only the selected checkpoint body; all checkpoint artifact metadata
stays cold on pages and headers. The selected in-memory claims must match immutable
CAS bytes. A missing or invalid selected body fails explicitly, without silently
choosing another summary. History edits invalidate selection; canonical history,
checkpoint CAS roots and execution receipts remain. Summary claims cannot resolve
Unknown or reset the addressed replay guards; independent input remains usable.

CAS maintenance follows typed note/checkpoint containers once per distinct body,
including nested instruction/evidence payloads. This traversal belongs to exclusive
audit/backup/restore, not metadata pages or ordinary header reads. Direct storage
usage counters do not yet attribute those nested bodies; that remains P3.

Checked through actual Office/Workspace kernel requests: two compactions, exact
notes, selected restoration, index/ack loss and idempotent retry, metadata pages,
history invalidation, Unknown, rebuild and Workspace journal/CAS restore. Full
application backup (Office identity and Workspace connections), remaining fork scopes, P3 and P7
cutover remain open. Default writer stays ChatStore; Windows/Office evidence is open.

## Journal HTML consumers — 2026-11-14

The native composition now retains document HTML selection and exact message
checkpoints in the existing resource manifest/headers. Published artifact metadata,
HTML aggregates and workspace-project snapshots keep their DocumentArtifactStore /
ResourceJournal owner. Chat persists references only; no HTML body, navigation
history, alternate store or index schema is added. Member references on a page
address their root snapshot metadata. Selection rejects detached/removed or foreign
HTML; incompatible chat-owned HTML is not imported.

HtmlWorkspaceNavigationService owns projection reconstruction for both store paths;
the former ChatStore implementation is removed. Full load hydrates only selected
HTML and reads navigation metadata from published lineage. Missing/corrupt source
produces explicit noneditable recovery, retaining selection and independent chat
input. Metadata pages stay cold. Logical Unknown prevents another mutation while
exact snapshot reads remain available; recovery never replays an operation.

Office uses actual skill admission, native tool execution, publication and exact
outcome links. Reference-only SelectedSkills and exact tool pins now survive native
run commits; SkillTaskService still revalidates all pins for each request. Unconnected
mutation owners, including HTML asset publication, remain explicitly rejected.
Document/Workspace HTML version services and working-set selection accept existing
resource ports; Workspace copy/import uses that same file owner. Run-owned version
saves validate one addressed IConversationStore.ReadHeader without loading history.

Checked: real Office kernel creation/write and selected reconstruction, pages,
checkpoint/selection receipt loss, corrupt source, Unknown and restart/rebuild;
actual Workspace version save, exact actor validation, offline-root restart/copy,
and journal/CAS backup/restore. Workspace connection metadata is not in that backup:
[complete owner backup remains open](stabilization/BACKLOG.md#native-workspace-connection-backup--2026-11-14).
Context-state is covered above; fork, P3 metadata/header/working-set costs and whole-port cutover
remain open. Default writers and Windows/Office qualification are unchanged.

## Journal Task List snapshots — 2026-11-14

Task Lists remain conversation-owned. ConversationJournal appends only new immutable
snapshot headers with CAS body addresses; the existing resource manifest retains
membership and optional exact ActiveTask selection. The schema 25 task locator is
now shared chat_snapshot in schema 26, applied with the chat cursor
and usage counters. It is rebuilt from facts, never another authoritative store.
Existing revisions cannot change body, metadata or parent. Historical facts keep
CAS roots after visible history is cleared; no import, dual-write or fallback exists.

Office and Workspace kernel consumers use TaskListPublication and the supplied
resource authority/revision/mutation ports. Publication follows durable snapshot
acceptance and read-back, with accepted-call origin linking the exact outcome.
Both hosts validate the selected snapshot against frozen authority: Unknown is an
unavailable current-list projection and cannot authorize another task save.
Independent input and exact historical reads remain available. Restart never
replays an interrupted mutation or promotes a saved body to verified effect proof.

Load hydrates only the active bounded Task body (128 KiB); accepted commits release
inactive bodies from the session. Message pages address referenced metadata without
Task-body hydration and expose exact active selection. History editing selects by
metadata (including blocked) and requests just the selected body. Immutable source
metadata is not rewritten when message presentation links change.

Checked host-neutral: actual Office/Workspace kernel save, update, blocked and close;
index failure, lost acknowledgement, retry, restart/rebuild, cold history rewind,
Unknown guards and Workspace backup/restore, including CAS retained after clear.
Working-set/header scans and Workspace observer full read-back remain P3 costs.
HTML/context-state consumers and fork remain open. Default storage is still ChatStore;
complete owner backup, whole-port cutover/removal and Windows qualification are open.

## Journal Plan resources — 2026-11-14

ConversationJournal now retains Plan membership and exact active selection through
its existing reference-only resource manifest. The former attachment-only helper
is extended in the same owner; the serialized frame field keeps its existing name
`Attachments`, with no alternate format or fallback. The optional ActivePlan is
an exact snapshot reference. Metadata and Markdown remain in DocumentArtifactStore /
ResourceJournal; chat events do not become another Plan store. Schema 24 is unchanged.

Office and Workspace native compositions publish through the same Plan owner.
WorkspacePlanService consumes the supplied authority/revision/mutation ports and
passes accepted-call origin to the resource journal. Native managed write/patch/
delete/restore retain exact outcome proof; other unconnected owners remain rejected.
Published metadata/body mismatches, foreign snapshots, detached active selections
and active tombstones fail before chat acceptance. Message-link presentation fields
do not overwrite resource provenance.

Load and message pages restore selection, metadata and tombstone semantics without
Plan-body hydration. For Plan families on a page, the latest retained snapshot
metadata is addressed too, so an off-page tombstone cannot revive an old card.
User history rewrites retain shared Plan lineage. Resource publication survives
a lost chat acknowledgement; its operation receipt prevents redispatch. Interrupted
Plan dispatch is reconciled as Unknown while independent chat input remains usable.

Checked host-neutral: actual Office/Workspace kernel creation, shared lifecycle
publication/restore/delete, page selection, lost ack/index failure, rebuild,
Workspace recovery and backup/restore. Task/HTML/context-state consumers, fork, P3
and whole-port cutover remain open. Default writers and Windows qualification
are unchanged.

## Journal attachments and queued originals — 2026-11-14

Native ConversationJournal accepts committed user attachments and queued input files.
Headers retain immutable upload metadata and original/extraction CAS addresses;
inline extraction previews are omitted, and analysis text has its own CAS reference.
Pending inputs root their files before a user message exists. Input transitions
preserve accepted files, and Applied proves the exact attachments as well as text.
Staged-only, missing-CAS and rebound originals fail before acceptance.

Attachment working-set membership and attach/detach decisions are a reference-only
CAS manifest. Original metadata remains with the accepted Workspace message or
DocumentArtifactStore. Schema 24 adds only a disposable chat_attachment locator to
JournalIndex, updated atomically with the message and cursor. Pages address source
headers without hydrating old message/analysis/file bodies; catalogs hydrate none.
A page with original references additionally reads the working-set manifest. Its
metadata size and repeated authority/working-set reads remain P3 costs.

Existing Office ingestion and Workspace attachment providers consume this path.
Retry, index failure, restart, rebuild, document relocation, attachment-bearing
text edits/clear and Workspace backup/restore retain exact originals. Clearing
chat history does not remove document publications. Plan/Task/HTML/context-state and
Workspace original fork consumers are connected above. Default composition still uses ChatStore; complete
Office backup and Windows qualification are separate gates.

## Journal visible history and retained replay guards — 2026-11-14

Explicit text edit/delete/clear now use the existing ConversationCommit.RewriteHistory
command and ConversationJournal. A CAS manifest names ordered visible message
locators and exact removals; only changed/new user text enters the bounded frame.
More than 128 retained messages therefore does not overflow the frame limit. The
existing chat_message index keeps removed IDs with a null ordinal, preventing their
resurrection. Pages still address original frames directly; normal page reads do
not hydrate the membership manifest. Explicit rewrites remain proportional to the
selected history. No store, registry, index schema or protocol version is added.

Rewrites require an exact chat revision and an idle accepted run. They may reset
visible run/context projections; accepted calls, results, authority links, aliases,
Unknown requirements and CAS roots remain canonical. Reordered occurrences, runtime
text edits, peer-provenance edits and active/pending runs are rejected. Workspace
text replacement may append one new user occurrence. A retry with the same command
returns its exact receipt; changed content conflicts. The manifest and projection
cursor apply atomically, including recovery after acknowledgement/index failure.
Feed notices invalidate message pages and cleared run presentation.

Before each proposed tool dispatch, Office/Workspace run ports query the exact
call signature through IEventStore/IRunStore. The existing context index selects
one canonical unresolved terminal; AgentProgressTracker applies the same policy.
Clearing visible history cannot authorize an uncertain repeat. Other work remains
available; opaque actions still require a fresh explicit confirmation, never auto
approval. This is an action guard, not a history-length limit or a second runtime.

RetainedReplayGuards is an explicit migration capability: ConversationJournal owns
it; ChatEventStoreAdapter declares unsupported and keeps the existing transcript
path. Remove the capability branch with that adapter at P7. No fallback is taken
when a native lookup fails. UI-only history commands continue through the existing
Office mutation observer; Workspace deletion uses its existing Store port.

Checked: Office editor/clear plus resource read-back, Workspace deletion and an
actual kernel repeat after an Unknown file write, bounded pages, fault/retry,
rebuild/Workspace restore and opaque confirmation. Attachment scope is connected
above; fork and remaining resource-state/history consumers stay open. Office documents.json is
still outside the new journal backup, which correctly refuses that mixed root;
[the existing backup owner must include it](stabilization/BACKLOG.md#native-office-identity-backup--2026-11-14).
Default writers and Windows/Office qualification are unchanged.

## Journal catalog storage usage — 2026-11-13

ConversationJournal now supports both catalog overloads including storage usage.
The existing index (schema 23) keeps retained frame-byte, unique CAS-count and
logical-byte counters in chat_state, plus the chat_blob reference index. Every
accepted fact updates these in the same transaction as its other projections and
cursor. Native reducers reuse the accepted frame; primitive reducers address only
that new frame. No history/body hydration or second durable source is introduced.

Frame bytes are attributed to each participating chat; a shared move/delivery frame
can therefore appear in several cards. Segment headers and resource-journal bytes
are not charged to a chat. CAS is deduplicated per chat across retained facts, not
globally across cards. These are advisory per-chat figures, not an exclusive disk
total or a promise of space reclaimed by clearing/deleting a visible conversation.
Resource-owned bodies remain owned by the existing resource journal/closure path.

Logical counters are read directly. A usage catalog reads indexed hashes through
the existing ChatBlobStore size snapshot: compressed/encrypted file lengths and
missing bodies are observed without decoding payloads. `includeStorageUsage:false`
omits filesystem size reads but retains logical counters. A fresh catalog snapshot
does not preserve stale missing-file warnings. Sizes never authorize execution,
read integrity, garbage collection or restore; canonical closure checks still do.

Office ChatSessionService.GetChatSummaries and WorkspaceStore.ListSessions consume
these fields through their existing Store port. Lost acknowledgement, failed index
application, rebuild/restore and Unknown/resource outcomes retain exact counters.
Physical size enumeration remains proportional to referenced hashes/CAS prefixes;
broader metadata/header optimization remains P3.

Session-based summaries request the same usage with the existing addressed
`ReadHeader(chatId, includeStorageUsage: true)`. `ChatSessionHeaderFactory` combines
that advisory snapshot with live session fields; it never derives usage from
`StorageByteLength`, which remains the physical append/recovery cursor. Reading
usage cannot advance the session revision or make a stale writer current. A
`chat.selected` fact is included even when the live session receipt is unchanged.
Transient sessions have zero persisted usage. Metadata-only factory callers and
`ReadHeader`'s default `includeStorageUsage: false` do not enumerate CAS sizes.
Fresh summary/catalog reads share the existing counters and CAS size owner without
loading message bodies or replaying healthy indexed histories. Rebuild and restore
still validate canonical journals and recreate the same disposable index.

Text history rewrites are connected above; resource-bearing history/consumers,
production cutover and Windows evidence remain open.

## Journal chat relocation — 2026-11-13

The existing ConversationJournal implements both `IConversationStore.Move` and
`MoveDocument`. `chat.moved` / `document.moved` retain stable chat and authority IDs;
only host/key/title/path and document-key lineage change. A compact predicate,
prior sequence/hash, count and witness identify the batch without a target array.
All matching chats must have terminal/absent runs before append. The existing
resource scope lease serializes relocation with group mutation and deletion.
Workspace relocation cannot change its workspace authority/key.

One index transaction changes every selected card and metadata head. Single-chat
Move selects that chat; whole-document Move preserves selection. Later creation,
metadata and selection stay outside the accepted boundary. Clearing an old address
does not clear a selection that has already moved. Transient Move stays in memory;
stale, retained-deleted and foreign identities cannot be recreated by relocation.

Schema 22 extends the existing chat-write key with chat ID: one canonical batch
frame can have several chat locators. Reads derive metadata through addressed move
predecessors back to the last ordinary commit; no message/context body is rewritten
or hydrated by relocation. Load applies the current address to retained context.
This still costs O(live scope metadata) for a batch and O(address changes since the
last metadata commit) per moved header. Header/lineage costs remain P3 work.

Exact canonical read-back resolves lost flush/index acknowledgement without another
append; unavailable proof throws. Partial index application rolls back. The scope
boundary check also recognizes a verified successor header left by an interrupted
append, so Move and DeleteDocument rebuild from that prefix. History, CAS, groups,
Unknown outcomes and resource proofs retain their identities through rebuild/restore.
Office Save As/alias reconciliation and Workspace consumers are checked host-neutral.
Default writers, remaining Store/resource operations, P7 and Windows/Office evidence
remain open; no production backend switch is made by this slice.

## Journal document chat deletion — 2026-11-13

`IConversationStore.DeleteDocument` now appends one `document.deleted` fact for the
exact host/document key in its bound journal. The fact retains the preceding journal
sequence/hash, target count and one witness chat, not an array of targets. Before
append, live metadata is enumerated and every matching run must be terminal (or
absent). One active run rejects the entire operation without deleting idle chats.
The existing resource scope lease serializes it with group membership; append
admission serializes the boundary with chat creation and run commits.

One index transaction replaces the selected card locators with the tombstone and
removes their live metadata, aliases and selection. Chats created after the pinned
boundary and other document keys survive, including a newer active selection.
The existing `chat_write_history` index supplies an exact last metadata write when
checking that a card belongs to the deletion predicate and boundary. Retained IDs
cannot be recreated. No new table, schema, registry or store is introduced.

The witness supplies exact canonical acknowledgement even if flush/index confirmation
was lost or another writer has since created a chat. Failed partial index application
rolls back and replays atomically; unavailable read-back throws instead of reporting
success or redispatching. History, CAS, groups and Unknown/resource proof remain
retained through rebuild/restore. This is logical chat deletion, not reclamation.
Metadata work is proportional to live chats in the scope; healthy-index deletion
does not hydrate historical bodies. The frame stays bounded independently of count.

Four host-neutral cases cover Office/Workspace consumers, fault boundaries, active
run/scope lease guards, concurrent later creation and retained Unknown/resource proof.
Default writers and controller composition remain unchanged. Relocation is covered
above; other Store/resource ports, P7 and Windows/Office qualification remain open.

## Journal single-chat deletion — 2026-11-13

`IConversationStore.Delete` now uses one `chat.deleted` fact in the existing
ConversationJournal. The typed fact pins the exact address/revision and prior hash.
Its canonical locator replaces the existing card locator; live alias, metadata and
active selection disappear in one index transaction. Retained identity rejects
recreation through Store, primitive creation and spawn. No table/schema migration,
physical journal deletion or CAS removal is involved: canonical history and evidence
remain available to closure/rebuild/backup, while normal Store/feed/peer access sees
an unavailable chat. This is logical deletion, not storage-space reclamation.

Deletion takes the same resource scope lease as group membership. Exact scope/head
and terminal-run guards are rechecked inside append admission; running, waiting,
unresolved confirmation and a run not yet checkpointed must be stopped/reconciled
first. Groups and other chats survive, and membership reads filter the deleted ID.
No group payload or participant history is rewritten. The add/delete race is tested
host-neutral, including refusal during the membership lease and after deletion.

A lost flush acknowledgement or index update is resolved only by the exact canonical
tombstone, without reappending. Unavailable read-back throws instead of reporting
success; restart/rebuild retains the accepted deletion. An already absent chat returns
false and does not dispatch. Office ChatSessionService selects a surviving chat;
WorkspaceStore retains its existing selection behavior. Four checks cover these
consumers, guards, faults, retained Unknown/resource proof after deletion, rebuild
and clean Workspace restore. Whole-document chat deletion is covered above;
Relocation is covered above; production cutover and Windows/Office qualification remain open.

## Journal chat groups — 2026-11-13

The existing ConversationGroupService now accepts native conversation/resource
ports bound to one document/workspace. Group heads and immutable CAS bodies remain
in ResourceJournal; no group stream, table, schema change or second store. Reads
select the group prefix in 100-head pages, validate generation and verify payloads.
Membership uses scoped metadata; model aliases use the existing Inbox/event index.
Catalog capture uses an explicit scope-only address (`Id=null`), so its temporary
carrier never impersonates a new, unpersisted chat at the native scope guard.
It never loads member histories or changes their runs, queues or participant roster.

Create/rename/add/remove/delete keep exact revision, unique name, deduplication and
creation-key/tombstone guards. A write holds the resource scope lease across guards,
prepared, dispatch, authority publication and exact head read-back. Model preparation
binds the accepted call; the kernel terminal links its existing ResourceOutcomeLink.
List/no-op return no effect. Lost publication acknowledgement leaves source Unknown
even when the group is durable; restart, rebuild and restore do not retry or upgrade
that terminal. Runtime authority commits are excluded from model/UI JSON.

Native single-chat Delete now shares this lease; its add/delete race has host-neutral
coverage above. Document chat deletion shares that lease too; Move remains
unsupported and must preserve the same serialization. Group reads still hydrate
all group bodies in the scope; Publish's existing authority snapshot and broader
metadata/header costs remain separate work.

## Journal assignment pages — 2026-11-13

`agents.list(assignments=incoming|outgoing)` now reads native Send/Resolve/spawn
intake through the existing event port and Application/Inbox owners. The same
assignment DTO/excerpt contract lives in Core; no separate assignment store or
durable projection. Schema 21 adds an assignment flag and two directional partial
indices to existing `agent_delivery`, rebuilt from canonical acceptance facts.
Queries select at most 51 IDs to return 50 rows and NextRequest. Each page validates
the exact current chat revision/scope and canonical request, resolution and local
input locators. The request-ID cursor does not pin a snapshot across later pages.

Cold listing does not create/replay an Inbox or enumerate chat catalog. Only request
bodies on the returned page are verified/read for the existing trim and 160-character
surrogate-safe excerpt. Report bodies stay behind Inbox FIFO/policy; outgoing input
status describes this chat's received report, never the recipient's private queue.
Native Open/ResolutionReceived means canonical intake, not successful external work
or an upgrade of an Unknown source tool terminal. Partial legacy Prepared states are
not fabricated from native frames. Listing never changes a chat or schedules work.

Two checks cover real Office/Workspace `agents.list` model wire, 50+1 paging, scope/
stale guards, restart/rebuild and clean Workspace restore. A cold incoming page with
61 retained inputs reads 103 canonical records and exactly 50 request bodies in both
hosts; unrelated input bodies and report bodies are not hydrated. This is logical
I/O evidence, not a history cost curve or Windows latency qualification.

Default writers remain unchanged. AssignmentsEvents explicitly serves the retiring
backend and is removed with the capability/adapters at whole-port P7. Next: group
operations, other Store/resource consumers and metadata/header costs; P4 stays deferred.
[Evidence](audits/storage-context-optimization.md#p5--native-assignment-pages-2026-11-13).

## Journal peer cancellation — 2026-11-13

Native `agents.cancel` uses the existing typed control port and `queue.control`
frame. Source call/runtime entry, both observed heads, target run/checkpoint and
the live owner lifetime (or reserved cold wait) are pinned before acceptance.
Canonical read-back pauses the existing Inbox before signalling that exact live
owner. Requested proves the signal, never target termination or external effects.
The kernel owns live termination; saved effect-free waits/peer pauses use the
existing ConversationWaitCancellation and CommitRun under the exact lease/CAS.
Only target terminal read-back permits Cancelled. Queued input, history, run identity,
budget and uncertain effects remain; cancellation never resumes the model/tools.

Lost request acknowledgement resolves to the same frame within that invocation.
Unavailable read-back sends no signal and recovers Unknown. A lost target-terminal
acknowledgement retains Unknown at the source even when target cancellation is
durable. Existing requests, replay/rebuild/restore cannot dispatch cancellation again.
Competing cold owners refuse before acceptance. Cancellation of a live peer pause
signals its CTS while holding the existing Inbox locks, before clearing pause
authority could wake a continuation. View notification follows proof outside locks.

The existing native pause/resume DTO/port is now AgentControlCommand/AcceptAgentControl;
no second control path, table, registry or schema bump. Source terminal links its
exact request through the existing control index. Seven scenarios cover both real
Office and Workspace consumers, including live/saved peer pauses and receipt faults.
Native cancellation uses zero catalog reads in these fixtures; no CPU/history-cost
or Windows latency claim is made.

Default writers are unchanged. CancelEvents remains explicit only for the retiring
backend; whole-port P7 removes it with the other event adapters/control branches.
Next: group operations, remaining Store/resource operations and
metadata/header costs. P4 remains deferred; Windows/Office evidence stays open.
[Evidence](audits/storage-context-optimization.md#p5--native-peer-cancellation-2026-11-13).

## Journal peer pause and resume — 2026-11-13

The existing Application service/Inbox and journal event port now accept native
`agents.pause` / `agents.resume`. One `queue.control` frame binds the source's exact
accepted call/runtime entry, both observed chat heads, target run, live run-owner
lifetime and PauseId. Indexed alias lookup avoids catalog enumeration. Exact frame
read-back precedes live cursor publication and notification. Lost acknowledgement
resolves to that receipt; unavailable proof retains Unknown without another request.

Requested does not prove safe pause. The current model/tool/read-back or pending
wait finishes its safe boundary before the kernel writes `Waiting + PauseId` and
Inbox acknowledges. Resume releases only the matching live peer pause; it preserves
run budget/counts and cannot release user Stop, recovery or a newer user pause.
The live owner lifetime survives internal checkpoint invocation changes but not
restart. Cold replay drops peer authority and pauses even an unacknowledged request.
Inputs remain FIFO and preserve control authority; they cannot implicitly resume.

Input-less user controls and safe-pause acknowledgements also use direct control
frames, bound to one observed chat head. They no longer copy mutable run metadata or
write chat/context bodies. Input changes retain their atomic input/control snapshot.
Office/Workspace checkpoint construction and cursor publication share the existing
Inbox lock with native controls; model/user waits and UI callbacks remain outside.
Schema 20 extends existing `control_fact` with source-call provenance and native
notice indices. Feed/read/rebuild/restore consume the same frames without a second
store or CAS body hydration for the controls.

Seven cases exercise both real runtime consumers: pause/resume with pending input,
lost ack, Stop, restart/rebuild/restore, Unknown, pending wait and user takeover with
stale release. Native peer controls use zero catalog reads in these fixtures; no
history cost curve, CPU/allocation or Windows latency claim is made.

Default writers are unchanged. Explicit `PauseEvents` exists only for the retiring
backend and is removed with the capability branch/adapters at whole-port P7; native
controls have no fallback. Native cancel is connected above; next are group operations, other
Store/resource consumers and metadata/header costs. P4 remains deferred; Windows/
Office qualification stays open.
[Evidence](audits/storage-context-optimization.md#p5--native-peer-pause-and-resume-2026-11-13).

## Journal application spawn — 2026-11-13

The existing native `agent.spawned` frame now creates a normal Store chat: child
metadata/context, immutable creation provenance, chain membership, optional initial
Inbox input/control and both chat heads share one acceptance. The child inherits
mode/mutation restrictions, effective model and reasoning preference; it receives
no history, resource aliases, run or approval. Idle creation does not select a tab
or start a run. The initial input uses the same native Inbox/Resolve path as Send.

The existing Application service, Inbox and journal/event port own the flow. Dispatch
requires the exact accepted call, runtime entry and source revision. Verified frame,
intent and CAS read-back precede live cursors and fresh Inbox adoption. Only that
fresh adoption permits scheduling; an already loaded or recovered queue keeps its
pause/worker. Lost append acknowledgement resolves to the original child; unavailable
read-back recovers Unknown without scheduling or another creation. Notification or
scheduler failure after proof cannot erase creation/intake evidence.

Schema 19 adds a sender/sequence index to `agent_spawn`. Its Store metadata is located
through existing `chat_write`/`chat_state`; input/control/delivery retain their existing
indices. Source and child feeds expose one notice each, without duplicate delivery
rows or CAS hydration. Backup reachability includes the child's empty context body.

Four new scenarios use real Office run service and Workspace runtime ports, covering
idle creation, Plan/Deny inheritance, effective model, native child Resolve, Store
rename, receipt loss, Unknown, restart/rebuild and clean Workspace restore. They
record zero catalog reads and one shared acceptance frame. No spawn history cost
curve, CPU/allocation or Windows latency claim is made.

Default production composition is unchanged. The explicit atomic capability keeps
`SpawnEvents` only for the retiring backend until whole-port P7; the native branch
never invokes it, a separate Store commit or a second initial Send. Remaining work:
group operations, ordinary Store/resource operations, metadata/header
costs and Windows/Office qualification remain open.
[Evidence](audits/storage-context-optimization.md#p5--application-spawn-on-the-journal-2026-11-13).

## Journal outbound Send and Resolve — 2026-11-13

Application Send/Resolve now use the existing event port's explicit atomic-delivery
capability. ConversationJournal resolves the exact peer alias through its scoped
index; the existing scope creates the endpoint without catalog enumeration. The
registry lock is released before endpoint validation or persistence. Ordered Inbox
locks protect both live cursors; scheduling runs after read-back and outside these
locks. Incoming input signals the existing Inbox and cannot release a user/recovery
pause. Closing views does not change delivery ownership.

The native acceptance requires the current sender run, exact accepted call/step,
canonical runtime entry and both observed chat revisions. Its policy comes from the
accepted run. Membership, input/control and both heads remain one frame. A terminal
with an effect must match that call's canonical delivery; successful intake does not
prove recipient execution or an assignment's external effects. A lost append
acknowledgement can return queued only after exact frame, intent and body read-back,
without another append. Unavailable proof leaves an interrupted attempt; recovery
retains Unknown, does not promote the outcome or schedule/replay the input.

Three new Office run-service / Workspace runtime-port scenarios cover Send followed
by Resolve, receipt loss, unavailable read-back/recovery, live notification, a stopped
queue, restart, rebuild and clean Workspace restore. Known-address Send/Resolve use
zero catalog reads in these fixtures. There is no CPU/latency or full input-history
boundedness claim. Schema 18 and durable frame shapes are unchanged.

The retiring event backend explicitly keeps SendEvents until whole-port P7; an
atomic backend never falls back to Prepared/Submit/Accepted writes. No new store,
adapter, imported history or dual-write. Spawn and pause/resume are connected above;
group operations, remaining Store/resource owners and production
composition remain open.
Windows/Office qualification is separate. [Evidence](audits/storage-context-optimization.md#p5--application-sendresolve-on-the-journal-2026-11-13).

## Journal peer Inbox and correlated waits — 2026-11-13

For integrated Store chats, native `agent.accepted` now commits delivery/membership,
the recipient's typed Inbox input/control and both chat cursors in one frame. The
text remains in CAS. Schema 18 extends the existing chat head and sender/recipient
delivery indices; no second store or event envelope is introduced. Mixed integrated
and primitive-only chat cards are rejected. Runtime binding comes from the caller.

Inbox uses its existing Pending/Delivering/Applied transitions. Peer text and
provenance cannot be edited or dropped; Applied requires the exact persisted user
message receipt. Cold restart pauses delivery. Lost acceptance acknowledgement
resolves to the original receipt without another append; rebuild and clean
Workspace restore retain that receipt. Each chat feed exposes the shared native
frame under its own cursor: outgoing `agent.accepted`, incoming input change.

The existing event port now reads typed outgoing request references by exact IDs
(1–32), scoped to the caller's chat and revision. Common wait code no longer parses
legacy Prepared records; their parsing stays inside the retiring event adapter.
Saved reply/completion waits consume native peer input through real Office run
service and Workspace runtime ports/shared input channel, preserving the original
run/call/deadline and applying the reply once. This proves reception/correlation;
an assignment outcome is the peer's assessment, not external effect evidence.

Native publication is injected at the persistence boundary in these earlier checks;
application Send/Resolve and live notification are covered by the slice above.
Application spawn, pause/resume and cancel are connected above; default production
composition remains open. Full input-history
boundedness, metadata/header costs, remaining Store/resource owners and Windows/Office
qualification remain open. [Evidence](audits/storage-context-optimization.md#p5--journal-peer-inbox-and-correlated-waits-2026-11-13).

## Journal event feed and metadata reconnect — 2026-11-13

The existing event-reader port now returns typed notices. ConversationJournal pages
through its existing `chat_write` index, verifies canonical frames at exact cursor
locators and pins the requested high water. Interleaved chats and later appends do
not enter that page. Model, input and chat notices require no CAS body hydration.
Native `chat.committed` notices identify affected metadata/context/message/run
projections; their operation labels are invalidation categories, not legacy replay
envelopes or execution evidence. The retiring reader owns legacy operation parsing.

Workspace ReadEvents/SubscribeEvents now validate metadata through WorkspaceStore
and reuse their configured event port. The unconditional full-chat load and extra
ChatEventStoreAdapter construction are removed. Both routes work with unavailable
message CAS and reject another Workspace's identity. Invalid canonical data becomes
typed HistoryUnavailable; it is not an empty successful page. Subscriptions keep
existing backpressure/cancellation and hold no storage/run lock during delivery.

Five targeted cases plus four feed regressions cover actual Office/Workspace runtime,
Workspace reconnect, bounded pages, scope/hash guards, concurrent append, lost ack,
rebuild/restore, corruption and cancellation. At H=100/1000/10000 messages, two-notice
pages read 5 canonical records (~87 KB), idle polls read 2, and a new event after
another writer's append reads 4; CAS body reads remain 0.
These are indexed logical-I/O measurements, not Windows latency or cold-rebuild costs.
Schema 17 and durable facts are unchanged; no new index/store/adapter.

Patch 16.15.2-dev covers the active Workspace metadata reconnect improvement.
Default writers remain on ChatStore; journal production composition, Office UI
subscription adoption, application outbound peer delivery/controls and remaining resource/Store owners
are still open. Windows/Office qualification remains separate.
[Evidence](audits/storage-context-optimization.md#p5--journal-event-feed-and-metadata-reconnect-2026-11-13).

## Journal user Inbox delivery — 2026-11-12

Text user input now uses the existing journal owner: acceptance/edit/removal,
delivery state and its queue-control snapshot share one `chat.committed` frame and
cursor. Input-less controls use direct `queue.control` frames as described above.
Text lives in CAS. Schema 17 adds request identity to the existing input index;
no new durable store or projection is introduced. Initial Pending (Office queue)
and Delivering with an accepted run (Workspace) preserve the existing intake contract.
Paused, undelivered inputs can still be explicitly removed or resumed.

Applied requires an exact prior journal message receipt: same input ID, user role,
run when accepted, provenance and CAS body. Index rows are locators, not proof.
The event port owns validation of its format; legacy envelope parsing has moved
from the common input journal into the existing retiring event adapter. Its behavior
and P7 removal condition are unchanged. No ChatStore optimization or extra adapter.

Read-only receipt lookup is fenced to the supplied chat revision, including stale
projections. Input replay selects indexed controls and hydrates only latest input
bodies through the existing Inbox owner. Full replay still grows with input/control
transitions; this is not a bounded-history or metadata/header-cost completion claim.
Lost acceptance/message/Applied acknowledgement, restart, rebuild and clean Workspace
journal/CAS restore preserve receipts without automatic redelivery. Office queue and
steer run through its real consumer; Workspace initial intake runs through shared
Inbox and real runtime ports. Workspace steer transport and default composition
remain part of cutover evidence.

Native peer input/feed and correlated waits are connected in the slice above.
Attachments, peer projections, remaining Store/resource
operations and P3 metadata/header costs stay open; P4 stays deferred. Production
writers remain unchanged. Windows/Office qualification is open.
[Evidence](audits/storage-context-optimization.md#p1p2--journal-user-inbox-delivery-2026-11-12).

## Journal saved waits and queue control — 2026-11-12

Unfiltered `agents.wait` now runs through the real Office/Workspace consumers on the
isolated journal. ToolWaiting retains the exact context/condition/deadline in checkpoint
CAS and a locator in the existing call index; it creates no terminal/E. An explicit
kernel continuation claim changes invocation under CAS while retaining Waiting. It
cannot replace the saved deadline/budget or bypass a paused queue. Timeout and cancel
resolve the original call once; shutdown and lost claim acknowledgement retain the wait.

Inbox user pause/resume initially shared a chat frame with the queue-control fact;
the peer-control slice above replaces input-less writes with direct control frames.
Input replay reads that chat's indexed control records, without scanning
message bodies. Schema 16 adds the control-page index; no new durable owner or table.
Cold Inbox still pauses a saved wait until explicit user resume, even if an earlier
Resume receipt survived an acknowledgement loss. User input is connected in the
slice above; native correlated reply/completion waits and peer feed are connected
in the peer slice. Application delivery and pause/resume are connected above;
native cancel is connected above.
This wait slice alone does not qualify delivery.

Five Office/Workspace checks cover timeout, cancellation, claim/control acknowledgement
loss, changed deadline and pause fencing; rebuild and clean Workspace journal/CAS
restore retain the facts. Office backup still requires its remaining resource owners.
Default production composition is unchanged; Windows/Office qualification remains open.
[Evidence](audits/storage-context-optimization.md#p1p2--journal-saved-waits-and-queue-control-2026-11-12).

## Journal interrupted-run recovery — 2026-11-12

The kernel records a lost run owner as `Failed` with reason `runtime_interrupted`.
The shared chat projection reports `interrupted` so Office, Workspace and plugins
can show the recovery reason and any uncertain effect after reopening.

Office and Workspace retain the existing lease and exact run/cursor fence. Recovery
now submits the kernel interruption through `ConversationRunCommit`: an entered read
gets Error, a possible write gets Unknown, and its terminal/counts/diagnostic are
committed atomically. A saved terminal is retained even before result presentation.
An abandoned approval claim before runtime entry closes without inventing a tool
terminal; an unclaimed approval stays pending. Input saved before the first kernel checkpoint gets a plain interruption
diagnostic, without inventing a runtime or tool result. No recovery path invokes a tool/model.

The same persistence boundary serves the current backend and the isolated journal.
Journal recovery preparation validates the observed revision; its model/tool boundary
closes with the recovery checkpoint, without a preliminary journal write. Existing
resource receipts may be linked but cannot promote an Unknown execution to Ok.
Restart, lost recovery acknowledgement, repeat recovery, rebuild and clean journal/CAS
restore retain the result. Full application restore, application outbound peer delivery, remaining owners/
Store/control consumers, P3 and production cutover remain open. Windows/Office is
unqualified. [Evidence](audits/storage-context-optimization.md#p1p2--journal-interrupted-run-recovery-2026-11-12).

## Journal mutation confirmation — 2026-11-11

The isolated `core.write` integration now supports explicit approval through the
existing Office run service and Workspace runtime. Pending preparation stays in
the kernel checkpoint/CAS. Its compact ID/hash and an addressed locator in the
existing call index (schema 15) identify the approval without another durable store.
Pending activity has no execution terminal or E; no source attempt is prepared while
waiting. Restart/rebuild retains the same accepted call, preparation and budget.

Resume first commits a new invocation claim in the original run. Only the exact
unconsumed preparation may re-enter the runtime; its new start consumes the pending
locator atomically. A stale approval or changed prepared state fails before source
dispatch. Lost claim acknowledgement leaves the durable claim intact and does not
automatically execute or recreate approval. The recovery integration above closes that
abandoned claim without dispatch.
Workspace denial records NotDispatched, clears approval and cancels the run. Its
terminal receipt can describe rejection but cannot prove a successful write.

Checked scope is single-call file/VBA `core.write`, including later journal/CAS
restore. Other mutation owners, application outbound peer delivery, remaining control/Store ports
and production cutover remain open; Windows/Office evidence is separate.
[Report](audits/storage-context-optimization.md#p1p2--journal-mutation-confirmation-2026-11-11).

## Bound mutation calls on the journal — 2026-11-11

The isolated integration now executes `core.write` through the real Workspace file
and Office VBA owners. Before dispatch, `resource.prepared` retains its runtime-owned
conversation/chat/run/call/step origin and exact accepted-call/runtime-entry journal
positions. The resource owner verifies those immutable facts; the existing shared
index (schema 14) locates one attempt per origin. Re-entry cannot prepare another
invocation. Neither the model nor the UI supplies this authority.

An atomic chat terminal links the exact resource authority receipt, including its
effect and attempt. Lost authority acknowledgement may leave the runtime outcome
Unknown even when the resource receipt exists; persistence must not promote it to
Ok. Without read-back, the prepared/dispatched attempt remains unresolved and the
unknown obligation survives restart/rebuild. Explicit later inspection adds an
addressed resource link without rewriting the original terminal. Unrelated work
remains available; unsafe writes to the unresolved target remain blocked.

Office and Workspace catalog publications use the injected resource ports in this
composition. Unsupported mutation commands and unconnected `core.write` owners
reject before invocation. Confirmation, saved waits and interrupted-run reconciliation are connected above;
remaining semantic owners, other Store/Inbox/control/feed operations and P3 request
preparation still need integration. Default production composition is unchanged;
there is no import, fallback, dual-write or additional store. Full backup/root switch
and Windows/Office qualification remain open.
[Evidence](audits/storage-context-optimization.md#p1p2--bound-mutation-calls-2026-11-11).

## Atomic read-tool runtime on the journal — 2026-11-11

Real Office and Workspace consumers now execute read-tool turns through the
existing `ConversationJournal` ports. Accepted calls, runtime entry and terminal
results use its existing call/result/context reducers within `chat.committed`:
message delta, kernel checkpoint and derived index cursor advance together.
Office keeps its existing order: persist execution terminal first, materialize the
model result afterwards. Presentation failure cannot erase the terminal or permit
another dispatch of that accepted call. Lost acknowledgement recovers the exact
own receipt; restart, rebuild and restore never execute it.

The journal allocates T/E and revision-specific R aliases. New R bindings live in
the canonical delta; the disposable index locates them without copying the full
reference history into each commit. ToolPack admission reads select exact runs.
Finish admission selects current calls and cited terminal aliases, verifies their
canonical call/start/result records and retained identities, and hydrates accepted
bodies only through the existing evidence admission owner. Wrong citations are
corrected without repeating tools; a delivered historical E remains usable on the
next turn. Admission bodies are read outside the append lock. Schema 13 rebuilds
these projections from journals/CAS.

This remains an isolated integration, not the production switch. The mutation slice
above adds the first bound write and confirmation; interrupted-run recovery is now connected.
Saved waits and native correlated input are connected above. Application outbound
peer delivery, remaining Store/Inbox/control/feed consumers, P3 request preparation and
full backup/cutover gates stay open. No ChatStore optimization, adapter, dual-write
or fallback is added. [Evidence](audits/storage-context-optimization.md#p1p2--atomic-read-tool-runtime-2026-11-11).

## Atomic no-tool runtime on the journal — 2026-11-11

`ConversationJournal` now accepts `IConversationStore.CommitRun` directly. One
`chat.committed` frame combines the existing run checkpoint with the accepted
response/presentation delta. The same index transaction updates chat/message/run
locators and the stream cursor; no second runtime history or store is introduced.
Checkpoint state, context receipts and model manifests live in CAS. Headers retain
run metadata without the kernel body. A presentation update preserves message
identity, text/reasoning bodies and protocol origin; new runtime messages require
the atomic kernel checkpoint. Generic metadata cannot replace accepted state,
policy or model. A model `finish` alone does not mark the runtime completed.

The existing event port writes typed model manifests/diagnostics to that same
stream. Full event reads expose native `chat.committed` metadata and model events;
legacy operation replay is not synthesized. Callable membership uses an addressed
`ReadToolPackAdmissions` query instead of reading all events. The legacy adapter
retains its previous internal read until cutover. The read-tool slice above adds
indexed admission and finish evidence; feed/cursor delivery remains separate work,
without falling back to the old store.

Office `ConversationRunService` and Workspace runtime ports pass reflection, finish,
restart and a second turn through AgentKernel and an actual scripted HTTP endpoint.
Workspace runtime, Plan and task-list composition consume `IConversationStore`;
the existing artifact owner is supplied explicitly. Production composition still
uses the old backend until the complete port switch. Remaining mutation/resource owners,
Inbox/control consumers remain open. Rebuild and restore retain an unfinished checkpoint without executing
it. Backup still refuses roots containing legacy resource journals; full application
backup requires their migration. No Windows/Office/DPAPI qualification is implied.

## Direct journal text Store integration — 2026-11-11

The existing `ConversationJournal` directly implements `IConversationStore` in an
isolated, exact document/workspace root. This first slice supports plain user/assistant
text creation and append, scalar preferences, active selection, metadata, catalog
headers, bounded message windows and explicit full loading. Indexed catalog usage
is now connected as described above.
`chat.committed` atomically retains address/card, expected revision, append delta and
CAS body/context references; `chat.selected` retains the active chat. The existing
shared disposable index (schema 12) holds current locators, message ordinals/counts
and activity. Metadata/header/append reads do not hydrate historical bodies; a page
hydrates only its selected text/reasoning bodies. Full loading remains proportional
to the requested history. Metadata changes preserve last activity; stale writers and
reuse of an operation with different contents fail explicitly. Retrying the same
in-memory command returns its accepted receipt without another append and cannot
rewind a newer session projection. This does not yet supply a bridge retry receipt.

Office `ChatSessionService`, bridge page presentation and `WorkspaceStore` exercise
this owner directly. WorkspaceStore takes `IConversationStore`; its concrete
ChatStore overloads are removed. Production composition still uses its existing
`ChatConversationStoreAdapter`. No new adapter, store, flag, import or fallback is
introduced; this slice does not alter `ChatStore` itself.

No-tool runtime/protocol messages and `CommitRun` are now connected as described
above. Single-chat deletion is connected by `chat.deleted`. Other resource/attachment
owners and resource-bearing history/forks remain open; text rewrites, relocation and catalog usage are covered above. Reading an unconnected tool/
agent chat must not return an apparently complete text history. Remaining operations must move to
the same owner before P7 removes the old backend; verified backup, stopped legacy
writers and Windows/Office photo evidence still gate that switch. Existing journal
closure/backup/restore includes the new facts and CAS references.

## Ordered tool batch confirmation — 2026-11-11

`PendingConfirmation.RemainingCalls` retains the unstarted suffix as call IDs and
captured local policies. Arguments remain in the original accepted event; no second
copy of tail bodies or separate queue/store is introduced. Restore requires an
exact suffix of the latest accepted batch, without duplicate/resolved/foreign IDs.
The shared history reader reconstructs that batch from per-call occurrences in both
Office and Workspace, rejecting gaps, changed origin/count and premature results.
Explicit confirmation resumes only its pending call and then the retained suffix;
every subsequent call rechecks its live policy and prepares against current state.
Error/Unknown/Stop/denial/supersession closes each remaining call as NotDispatched.
Completed effects never replay automatically. No event schema migration is needed.

## Retained result bodies — 2026-11-10

Office and Workspace terminal messages use Core `ToolResultPersistence`. A typed
text/source read retains raw view text in CAS and a versioned `ResultBody` header
with projection metadata; the compact occurrence keeps call/run/step, outcome,
eligibility and evidence separately. Large opaque data retains its exact JSON
body, without inferring source fields from names such as `text` or `rows`.
`ResultPayload` is not a serialized call envelope for this contract. Selected
request/presentation consumers reconstruct the envelope from header + exact body.
Missing or incompatible terminal bodies fail explicitly; no legacy payload reader
or data migration is introduced. Other typed context-note payloads keep their own
contract. Historical cloning preserves the header; body-omission projections clear it.

Since 17.12.39-dev, both Office completion checkpoints omit typed source text from the activity.
The details view reads the exact terminal body. If execution stops between the
terminal commit and message projection, the view resolves that committed result
by document scope, chat, run, call, activity ID and tool name. It reads the same
CAS payload even when the live file has changed. The Harness exercises this
interval by removing only the projected message from an in-memory replay.

The original isolation checks covered `StorageJournal` and `ConversationJournal`
accepted calls/results, runtime T/E allocation,
bounded keyset windows, exact receipts, source hydration and shared-index repair.
Only eligible terminals receive E. One reducer serves append, suffix catch-up and
streaming rebuild; index failure cannot undo accepted JSONL. Repair drains short
metadata sections, keeps run/CAS leases and inventories canonical streams without
using the failed index. SQL error 1 is not classified as damaged data.
The isolated resource stream also retains prepared/dispatch/outcome and immutable
conversation linkage. Local `agent.accepted` accepts input, receipt and membership
in one scope frame; `input.changed` retains exact revision/run application. Applied
peer messages derive from the original CAS body/provenance. Indexed message/reply
correlation survives eviction/rebuild; a pending input does not grant permission
to start or resume a run. No production input/communication consumer is switched yet.
Multi-target resources, remaining consumers and production cutover remain open in
[ADR-0019](decisions/ADR-0019-bounded-jsonl-storage.md) and the
[implementation evidence](audits/storage-context-optimization.md).

The isolated generation additionally accepts `agent.spawned` (child + membership +
optional first input), `run.checkpoint` and `queue.control`. Kernel checkpoint body
is CAS-owned and lists nested prepared-state references; metadata holds exact
run/invocation, revision, limits and monotonic counts. Control requests and safe-
boundary acknowledgements are distinct. User/recovery pause cannot be released by
a peer token; pending work is not started by replay. Live Inbox/lease/admission
integration and eviction remain open, so these are not production storage claims.

New-generation maintenance independently inventories all canonical files, validates
strict complete prefixes with the same reducers, and retains typed CAS/nested run
references even without an index cursor. Backup/restore is internal and refuses
mixed old/new roots; restored history is byte-identical and SQLite is rebuilt.
See [CAS maintenance](cas-maintenance.md#new-generation-journal-closure-and-backup--2026-11-10).
No production journal writer is switched by this maintenance integration.

## Indexed context requirements — 2026-11-11

The isolated `ConversationJournal.Context` reducer derives recent eligible receipts,
source-body locators, unresolved recovery and unknown effects in the same disposable
SQLite index (schema 9). Append, suffix catch-up and rebuild use one reducer; no new
canonical event, membership journal or dual-write is introduced. Every unknown stays
addressable independently of prompt budgets; presence queries and bounded pages
avoid loading/counting the complete backlog. Exact call signatures reuse the kernel
tracker's canonical JSON signature. Externalized arguments needed during repair are
read outside append/SQL locks, with one transient prepared signature at a time.

Successful later facts resolve typed recovery only for the same stream/chat and
matching target, view, coverage or changed dependency revision. Earlier/failed reads
and other chats cannot resolve it. Such recovery never clears an unknown effect or
its replay guard; late resource-proof adjudication remains an explicit integration
step. Resolved dependency rows are removed with the derived requirement. Whole and
partial/revision-specific body locators coexist. Compiler selection and final actual
delivery remain the sole source of model observation authority.

Workspace and Office pass the active message window to `RestoreWorkingSet`.
The journal checks the exact chat revision and looks up the active tool operations
in the call index. Only archived candidates need their call and result records
materialized. This keeps recent reads eligible after compaction moves them out of
the replay tail. `RestoreContext` also supports explicit bounded journal windows.
Both paths use the same selection and requirement queries.

## Named chat groups — 2026-11-05

The original group implementation used the following layout. Current writers use
[storage-v2](#storage-v2-production-composition--2026-11-16).
one runtime state/chat_group_* head per group, exact document/workspace scope. Group
payload contains name, unique member ChatIds, revision and creation operation key.
No dedicated journal, hidden owner chat, membership dual-write or history rewrite.
The authority journal is already a CAS reachability source; empty groups survive GC.

Group mutation shares chat deletion's persistence/document lock and compares the
expected revision. Delete publishes Removed; reusing the creation operation never
resurrects it. Reads filter out missing chat event files; deleting a creator doesn't
delete groups or children. Unknown publication/read-back never authorizes replay.
A group is navigation metadata, separate from causal-chain ParticipantReserved facts.

ChatHeaderReducer now projects existing DocumentAuthorityId and AgentCreation.Creator
as DocumentAuthorityId/CreatorChatId. Disposable SQLite projection version 10 rebuilds
older version 9; canonical chat events and stream version stay unchanged. Unsupported
streams are not silently migrated. Old group/list tool admissions must reload exact
current contracts (group v1/list v4/communication skill v10).

## Active-step admission — 2026-11-05

Kernel events `ExecutionQueued` / `ExecutionAdmitted` reuse existing `run.updated`
and AgentRunState projection. Optional boolean `ExecutionQueued` defaults to false;
queued sets it, the next kernel fact clears it. Queue time does not charge iterations
or tool steps. This is diagnosis, not a durable semaphore or dispatch authority.
No new stream, side store, protocol version, history rewrite or dual-write.

Live Office phase is queued_execution; Workspace sends typed executionQueued only
for a live owner. Agent discovery reports queued under the same ownership condition.
Interruption clears the flag. Restart never reconstructs a permit or starts a queued
Running automatically; existing interrupted-Run rules apply. Saved Waiting/Paused
continue through existing explicit recovery, retaining IDs/counters/evidence.

## Agent communication journal — 2026-11-03

Exact user control (3a, 2026-11-04) adds typed bridge/projection fields only: `runPaused`
and `waitTarget {sessionId,runId,revision}`. No stream/schema migration or second store.
Single live pause resume checks the existing owner and cancellation token under Inbox
lock, then writes the existing Resume event. Batch recovery continues to admit only
cold selections before starting owners. Cold user cancel uses the same lease/CAS,
CancelWait/CommitRun and durable read-back as `agents.cancel`; its Inbox pause reason
identifies the user. No fabricated peer communication event or tool call is appended.
Stale or uncertain UI commands never automatically replay; a changed owner cannot be
cancelled by the old saved-run target. Closing a view only disposes its presentation.

Cooperative pause (3a, 2026-11-04) uses the same streams, no second checkpoint store.
RunSummary optionally carries PauseId: Waiting has either a pure PendingWait or a
PauseId with closed accepted history. Input changes optionally carry typed
AgentPause {RunId,PauseId}; it survives ordinary input appends, while user pause/resume
clears peer authority. Replay always discards this live authority and pauses saved
Waiting even with no queued input. Old current-format records omit the optional
fields; no data rewrite, fallback or dual-write. Older runtimes cannot reconstruct
a pause checkpoint without its new typed contract.

Source PausePrepared/PauseRecorded and ResumePrepared/ResumeRecorded pin target Run
and PauseId; live control also compares owner cancellation identity. Prepared-only
is Unconfirmed and never replayed. Requested intake precedes kernel safe-boundary
Waiting; Released permits progress but proves no work completion. Early release is
observed under the same Inbox lock; there is no polling. Shutdown retains Waiting;
explicit user recovery reuses the existing wait continuation and CAS. Cold pause
cancellation is SummaryChanged/Cancelled with unchanged counts and no invented tool
result. Waiting with PendingWait retains the existing ToolCompleted cancellation.

Addressed cancellation (3a, 2026-11-04) extends the same communication event with
CancelPrepared/CancelRecorded, TargetRunId and an optional typed Cancellation receipt.
The exact target is pinned before signalling; Prepared without a receipt never
replays. Live control also compares the exact cancellation source: a later invocation
of the same Run cannot receive an old signal. Its kernel owns terminal outcomes.

For a dormant effect-free wait, AgentKernel.CancelWait produces a ToolCompleted fact
with the original context, NotDispatched/cancelled and unchanged counts. Application
ConversationWaitCancellation projects it through CommitRun under the existing lease
and CAS, preserving the accepted result role. Cancelled requires durable read-back.
Partial append/failed receipt remains unknown; queued input stays paused and intact.
No new event type, store, schema migration, model dispatch or tool replay is introduced.
Current-format chats require no rewrite; cancel/pause/resume v1/communication skill v10 use the
current catalog. Abandoned ordinary execution and pending approval are not turned
into a wait cancellation.

User batch wait resume (2026-11-04) introduces no event/store/schema migration.
Each selected exact session/run/revision is leased and uses the existing Inbox
resume event. Admission happens for all eligible selections before queue starts;
there is no cross-chat transaction. A partial/unknown response never authorizes
replaying tools or resuming a newer wait. Restart still requires explicit user
action even if the previous process saved Resume before it stopped.

`conversation.agents.changed` is a mandatory conversation event. As of 2026-11-05,
`ParticipantReserved` in the root chain records a new target before spawn/first
send. Unique targets plus the root count toward `MaxCollaborationAgents`; recursive
creation and recruitment share the root Inbox lock. An unresolved reservation
conservatively keeps its place. `Prepared` reserves the exact source message
operation before destination intake; `Accepted` records read-back of that exact
Inbox operation. Message bodies remain in existing CAS/conversation/tool events;
there is no independent membership/outbox store. `Granted` is read-only history;
its writer and message quotas are removed. Old chains with operations but no
membership facts fail explicitly; the journal is never rewritten or deleted.

`SpawnPrepared` records the exact creation operation in the root conversation,
after participant reservation and before a new ordinary ChatSession is committed.
`Spawned` records its read-back. Both use the existing mandatory event type and
index; no second store/schema is introduced. `AgentCreation` is whitelisted session
metadata carrying creator/root, operation ID and fingerprint. It is provenance, not
authority or a mandatory hierarchy. Root Inbox serialization protects concurrent
reservations; restart reads the same records. An unresolved creation is not replayed.
If a matching saved child is found, an exact duplicate returns its identity.
Creation and optional initial delivery have separate receipts; an unknown delivery
cannot erase the known created child. Re-observing historical uncertainty does not
invent a new invocation dispatch.

Correlation slice 2a adds runtime `MessageId`, `ExpectReply`, `ReplyTo` to the same
Prepared/Accepted events and immutable input provenance. Source Prepared records
the request ID before destination intake; read-back verifies the same ID. Operation
fingerprints include reply expectation and the referenced message. A reply must
reference an applied incoming message addressed back to its recorded sender;
it inherits that message's causal chain, not whichever unrelated input arrived last.
Matching uses canonical Inbox metadata (including applied inputs) and the source's
recorded request recipient. The state check and wake-signal capture share intake's
lock, so early replies are retained and cannot fall between check/subscription.
Stage 2a adds durable correlation. Stage 2b.2 persists the unfinished wait in the
same run summary: Waiting + PendingToolWait (original execution context and a bounded
AgentWaitCondition). ToolWaiting updates the existing activity using MessageUpdated;
it is not ToolExecutionFinished and supplies no model-facing terminal result.
The existing CAS append claims a continuation while retaining Waiting until its
single terminal result commits. Run/turn/step/call identities, deadline and budgets
survive reload. No separate wait journal/store or automatic tool replay is introduced.
An idle recovered Inbox with a pending wait is paused even when it has no inputs.
Only explicit resume restores the read-only observation; changed bindings fail closed.
Shutdown leaves an unresolved wait durable; user cancellation resolves it as cancelled.

Completed timeouts now carry optional `ToolExecutionProgress.WaitTimedOut` through
the existing terminal result/activity facts. Replay preserves the distinction from
an unchanged snapshot read; absent metadata grants no exception. The flag comes
from the typed wait outcome, never model/result text, and cannot accompany errors,
effects, resource evidence or independent snapshot reads. It neither clears other
replay guards nor checkpoints an unfinished wait; no new journal/store is added.

`ConversationInput.AgentCommunication` and the matching `ChatMessage` retain the
same message/reply IDs, chain, sender address/run, root, accepted permission ceiling
and pinned limit. Inbox replay validates provenance;
peer text cannot be edited or steered, but pending input can be removed. Peer
intake never clears a paused queue, approves a pending action or produces typed
human answers. Receipt retries are idempotent, including after a view closes.
A prepared operation without a confirmed receipt is never replayed; its slot stays
charged conservatively. If only the sender receipt write fails, already accepted
destination work is still scheduled. User extension is scoped to the current chain
and serialized with intake; repeating its operation ID cannot grant twice.

Budget recovery reads only these canonical records through the existing disposable
SQLite event locators (`RequireCompleteAgentCommunicationJournal`). Projection
schema 9 adds the new event type; an old sidecar is rebuilt, user events are retained.
Budget queries do not materialize model trace bodies or the full message journal.
Closing the application retains pending inputs as paused; view close changes neither
discovery nor new delivery or execution. Scope bindings read the canonical chat
catalog; their live status is not another durable projection. Older peer inputs with
no recorded policy are refused at run admission, not silently granted permissions.
Windows/Office delivery evidence remains open.

## Decision

Workspace association slice (2026-10-04): new CLI chats are ordinary `ChatSession`
event streams with `WorkspaceId` and no `DocumentAuthorityId`. `WorkspaceStore`
currently routes them through the existing ChatStore partition fields
`Host="Workspace"` and `DocumentKey=WorkspaceId`; this temporary adapter is
listed in the [migration map](stabilization/MIGRATION_MAP.md#workspace-first-adapters--2026-10-04).
The workspace manifest and file locator catalog do not replace this event
stream or resource authority. Existing document chat streams are not rewritten.

RNAssistant uses one append-only event stream per chat as its durable source of truth. A disposable SQLite projection indexes messages, artifacts, header state and the validated event cursor. It can be deleted and rebuilt from JSONL. There is no writable chat snapshot, separate HTML-body store, or migration from the previous v1-v3 snapshot formats.

```text
%AppData%/RNAssistant/
  chats/<document-hash>/<session-hash>.events.jsonl
  chats/<document-hash>/<session-hash>.events.jsonl.projection.sqlite
  chat-blobs/<sha-prefix>/<sha256>.blob
  attachments/staging/...
  history-protection.salt
  history-secret.bin
```

`ChatSession` is an in-memory projection. Its `Revision` is the last durable event sequence, not an independently stored counter. The SQLite sidecar stores encrypted payload blobs when history protection is enabled; its table keys, counts and cursor metadata are not encrypted. Windows uses the OS `winsqlite3.dll` through managed NuGet assemblies, without a bundled SQLite native binary. The host-neutral harness uses the platform `sqlite3` provider.

The first catalog read validates the complete JSONL stream and builds its header reducer plus exact event locators in the existing SQLite sidecar. It does not build message/artifact rows or hydrate CAS. The cursor explicitly records whether the full projection is materialized. Opening that chat or reading a message page materializes only its located projection events, verifying each canonical record; it does not scan model/SSE trace bodies a second time. The initial validation remains proportional to file size; it does not delete or rewrite the source. Later reads verify the exact last indexed record at its byte offset. A longer stream is caught up from the validated suffix; shrink, same-length replacement, incomplete tail or protection mismatch triggers a rebuild. Append first flushes JSONL to stable storage, then advances the derived index transactionally, preserving a header-only index until the chat is opened. Failure to advance the index never replaces a successful JSONL append; the next read catches up or rebuilds it.

SQLite projection schema 8 adds the shared `event_locators` table and its count at
the existing cursor. Earlier sidecars rebuild once on demand. Locators bind the
event type, sequence, hash and exact byte range to the session; they use the same
history protection as other index rows. Missing rows or invalid bindings cause
the bounded sidecar repair, never an empty inbox. A batch shares one JSONL reader
and one protector, avoiding a file open and settings/key read for every record.

Catalog/startup, full-session and paged reads share one bounded recovery boundary
for malformed SQLite metadata, row payloads and missing/corrupt schema. It disposes
the connection, removes only the derived sidecars and retries once from validated
events. The header checkpoint and, when read, the full root must match the indexed session id;
missing or foreign header identity requires a rebuild, never a generated chat id.
Busy/I/O failures are not treated as index corruption. All chat event
readers share the same integrity/error contract: malformed authoritative streams
remain untouched and unavailable, without stopping the catalog of healthy chats.

Typed session deserialization is distinct from derived document/material projection.
Only a disposable index data failure permits index repair; a domain projection
failure does not. A cursor rebuilt from verified source records carries that fact
only for the current read. Its full canonical JSON root can enter the existing
bounded cache before typed hydration, so repeated attempts do not rebuild the same
verified source while that entry remains valid. No error/quarantine store is added.
An unrecoverable projection failure propagates `ChatProjectionUnavailableException`,
not a missing-chat result; startup recovery defers only the affected chat. Screen
diagnostics include the hashed file name, exception type, JSON field and SQLite
codes, without message bodies. Genuine index damage still repairs once. After
restart/cache eviction another verification may be needed; unreadable source data
is neither rewritten nor silently substituted.

Within one process, up to 16 recently used canonical projection roots are also cached in memory (maximum about 16 million characters each and 32 million in total). An unchanged warm read checks the exact final record. The cache and SQLite projection are disposable and do not serve trajectory export or CAS reachability. Routine tail checks are a checkpoint trust boundary: a changed prefix that preserves the exact tail and file metadata is detected by the explicit full maintenance audit, not by every navigation read. That audit validates every JSONL event, compares the canonical projection with SQLite and repairs divergence. This preserves fast routine reads without presenting the sidecar as an independent authority.

Catalog reads also use the existing bounded header cache: at most 256 entries,
512 Ki characters per entry and 4 Mi characters total. Each hit still validates
the exact tail and recomputes advisory CAS sizes from the listing's fresh snapshot.
An owned, fsynced append advances this reducer from its accepted batch without
rereading the same JSONL records. Full maintenance audits invalidate both memory
caches. SQLite row batches capture their protection configuration once instead of
checking settings/key files for every message or finish locator.

Recovery and document-alias resolution explicitly request metadata-only headers
(`includeStorageUsage: false`); they validate the same stream/cursor but do not
enumerate CAS directories to calculate advisory stored sizes or missing-body counts.
The displayed catalog still requests fresh storage usage. Metadata-only results
must not be used to present storage health. This choice belongs to the service/read
contract, independently of the chat renderer.

Record validation parses `Data` once and streams the unchanged canonical JSON
encoding into SHA/HMAC. It does not clone the parsed subtree or allocate a complete
canonical string and UTF-8 array per record. The JSONL reader reuses its record
buffer, retaining at most 1 MiB between records; larger records remain readable and
release their buffer after decoding. Event hashes, schema and strict error handling
are unchanged. SQLite schema remains 8; these changes require no index rebuild.

Writes to separate documents may proceed concurrently under their existing ordered
cross-process document locks. A shared reader/writer gate excludes CAS reachability
scans from writes without serializing ordinary writes across documents. Full-session
reads, catalog/header reads and message pages use the same document lock as appends, including projection
indexing and cursor capture. They cannot index a changing log or turn an ordinary
concurrent append into a missing chat. The lock is released before model/user waits. Slow
projection reads, trace appends and saves report stage timings without chat content. An
indexed cold read still materializes all messages needed by an active conversation;
the bridge sends only the newest 80 and requests older pages by ordinal from SQLite.
Routine Office `listChats` reads return only `ChatCatalogResponse` (selected ID,
headers and open documents); they do not reload the selected session or build its
message, inbox, context or artifact presentation. A changed Office document or a
deleted selection still resolves a new active binding. New header revisions cause
the visible UI to request the addressed chat detail separately. Queue execution
and queued confirmation continuations skip the unused return DTO; their post-worker
completion callback pushes addressed detail without rescanning the global
chat/document or tool/skill catalogs. Direct edit/confirmation callers still receive
their requested response. Persistence, leases and failure recovery are unchanged.
Active-pointer, catalog, message-page, diagnostic scope, full-session and validated/complete event reads use a two-second wait for that document lock;
the timeout is a typed busy result and cannot be treated as a missing chat. Writes retain
their ten-second lock wait. Startup recovery defers a busy document and reconciles an
unfinished run when its chat is next opened. Slow-lock diagnostics identify the lock by
an opaque hash prefix and report a tracked in-process holder when one exists,
including the waiting and holding operation names. Slow completed holds report
`documentLockHeld` after release; raw validated scans report `eventReadValidated`.
The bridge maps contention to `chat_storage_busy` with an actionable message,
without treating it as an unexpected failure or automatically repeating an action.
SQLite itself also has a two-second managed busy timeout; busy/locked errors become
the same typed busy result and never cause sidecar deletion or a missing-chat result.
Startup recovery serializes attempts but does not retain a thrown exception for
the pane lifetime, so a transient failure can be retried. Its initial catalog scan
and document-alias scan still scale with the number and size of cold streams.
An unavailable exact pending/in-flight CAS body is a typed runtime-payload error.
Global recovery logs and defers that chat while continuing with healthy chats;
opening the affected chat still fails explicitly. No terminal outcome is invented,
the event stream is unchanged and no tool is replayed to reconstruct lost evidence.
The Help screen also keeps a bounded, memory-only timing view for the current pane:
UI navigation queue/bridge/render, slow bridge handle/JSON, slow Office UI WebView
posts, model HTTP phases and supported JavaScript long tasks. No timer or chat read
is started by opening this view. The HTTP preparation number begins in `LlmClient`;
it does not include earlier Application context compilation. Bridge handle time
still combines storage, host gating and orchestration until measured separately.
Slow storage diagnostics separate a header catalog pass into SQLite open/cursor,
header/CAS size calculation, and directory enumeration/sort. Startup recovery and
document-alias scans identify their own catalog passes. Complete event reads report
their JSONL bytes and retained event count after lock acquisition; this includes
the first inbox replay. That replay shares the validated SQLite cursor and event
locators with catalog/session reads; it rereads exact input changes and session
commits, without reparsing unrelated model/SSE traces or materializing messages.
All transitions and delivery evidence are validated, but CAS text is hydrated only
for each input's latest revision (including terminal receipts). Recovery hydrates
only changed inputs, and finishes required body reads before advancing its live
projection. Historical bodies remain available through explicit event reads.
These timings do not include the document lock wait, reported separately.
Index-reset diagnostics identify missing/schema-version/damaged sidecars and
cursor/tail/source invalidation. Slow index builds report record count and byte
totals for session commits, model requests and other events without their contents.
Thus a photo can distinguish an expected first rebuild from repeated invalidation
and reveal which event category dominates a large journal. Initial existing-chat
recovery still validates every cold chat before its first detail response; its cost scales
with all retained JSONL bytes, not with the selected chat's visible message count.

### Chat selection ownership and performance

Saved diagnostics resolve immutable `ConversationMetadata` (identity,
document/workspace authority and observed revision) through `ReadMetadata` on the
existing verified SQLite projection. It has no history, artifacts or executable
continuation and cannot be submitted to either conversation write port. Event
`Read`, `OpenReader` and `ReadPayload` also accept this metadata; live callers
capture its six scalar values explicitly. No partial `ChatSession` is created for
these reads. They do not load message/artifact bodies, hydrate execution CAS,
scan the catalog, bind the current Office document or
recover an interrupted run. An exact unsaved selected draft remains an empty,
unpersisted diagnostic source. This removes the normal chat-loading path from
trajectory, export, payload and saved Model Context reads. Cold index validation
and full raw event scans still take the document lock and can be expensive; the
short acquisition timeout does not bound their execution time.

Download/upload leases and attachment draft staging consume the same metadata.
Exact owner/workspace checks, byte limits, cancellation and publication at the run
boundary are unchanged. Diagnostic lease liveness now uses this metadata route
instead of loading the full addressed chat. Metadata is not live document authority;
actual viewers, editor mutations and attachment linking retain their existing full
domain context. Aggregate commit/load remain separate P1 work.

`ConversationMessageWindow` returns metadata, the requested messages and artifact
presentation data; it no longer exposes a writable partial `ChatSession`. Office
and Workspace consume this contract directly. Existing resource owners resolve
detached membership, applicable tombstones and selected heads. Off-page source
existence is retained as tombstone IDs, without sending synthetic messages to the
consumer. Exact resource cards, raw message indexes and workspace scope are unchanged.
The page reads its scalar scope, selections, links and requested rows directly;
it neither clones the metadata root nor constructs a temporary `ChatSession`.
`LastRun` and its opaque execution CAS bodies are not hydrated for history display.
Missing/corrupt execution evidence does not hide older messages. The canonical run
is unchanged; full session loading still requires its exact body and fails explicitly
when unavailable. Full loads and pages share existing scoped resource, removal,
context-message and chart projections. Off-page source existence is an ID set;
no synthetic messages are created. Pages skip HTML workspace/body/history recovery,
which belongs to the editor and is absent from the page contract. Visible chart and
compaction messages still hydrate their artifact bodies. Typed page inputs retain
the existing one-rebuild repair boundary for a damaged disposable index.
Artifact metadata and compaction history are still enumerated; their cost is not
bounded by page size. Specialized Plan/text APIs, ordinary Store operations and
new-journal integration remain separate work.

Office navigation serializes selection and drains already admitted catalog and
preference requests before a possible host switch. This prevents an old controller
request from changing the newly selected binding; queue time is reported separately
from bridge and rendering time. The bridge dispatches storage work off the Office
UI thread. `ChatSessionService.SelectSession` owns explicit selection and persists
its active pointer once, including during deferred document migration; the service owns run
recovery. `SelectChat` must not persist that same pointer a second time; its deferred
preview carries selection metadata and does not initialize the inbox. A host switch
uses `InitializeSelectedChat` to load and present the selected session once, rather
than discarding a complete `SelectChat` DTO before loading it again for initialization.

Fresh chat creation does not load the previously selected transcript, run global
startup recovery or enumerate the catalog. The session service shares document
binding preparation with selection: known Save As migration remains synchronous,
while alias discovery stays pending for an ordinary catalog/selection read.
Empty drafts remain transient; explicit persistent creation writes its new active
pointer once. The controller returns complete empty detail and typed `catalogChanges`
(one upsert and any replaced transient ID), not a partial `chats` snapshot. Web
applies that delta through the existing revision-aware catalog merger. Creation
still drains admitted navigation/catalog requests to preserve exact document binding;
that wait and actual Save As migration can therefore still delay the response.

Deletion reuses the exact session reloaded under the controller's reservation;
`DeleteAndSelectNext` does not load the deleted transcript again. Removing the last
chat scans its document catalog once before creating a transient replacement.
It still loads the next selected chat and returns its full state/catalog. Slow
deletion reports load, delete/select and response-projection timings separately;
these operations and the serialized navigation queue can still delay confirmation.

Core `ChatStore` owns stream validation, locators, caching and lazy materialization;
Application `ConversationInputJournal`/inbox own transition validation and delivery.
Web rendering consumes the bounded message DTO (80 newest messages) and cannot
choose the storage/replay strategy. A CSS or renderer change must not add a second
detail request, reread the event stream or move cache policy into the DOM layer.

Content-save notifications update the selected in-memory session but write the
active pointer only when its transient draft first becomes durable. Explicit
selection remains the pointer owner; saving an already persisted run cannot
overwrite a newer selection from another pane.

Completion/cancellation still commits terminal state, preserves exact revision CAS
and flushes the append-only events before UI publication. `ChatStore` omits a
`MessageUpdated` operation only when its serialized value equals the stored value.
Input, accepted-call, execution and result fact kinds are never suppressed by this
comparison. Runtime writes now read only addressed message rows and related call/
evidence rows through existing finish locators. Exact revision and indexed total
count guard the write; active checkpoint source membership is checked by ID without
loading its body. Locators with invalid bindings trigger the existing index repair.
New rows append in chronological delta order without a whole-history reorder.
The internal selected write basis is never cached as a complete session. Ordinary
history rewrites still use the full aggregate. Metadata/header processing, requested
update serialization and derived artifact rebuilds remain separate costs; none
permits weakening persistence or publication ownership.
The storage regression checks assert exact event equivalence, no trace reads on
indexed input replay, header-to-session reuse, foreign-append catch-up, index damage
recovery and incomplete-stream refusal independently of UI markup. The opt-in
300-message/large-trace profile separates catalog, selected-session and inbox cost.
Explicit full session loads and initial cold validation still scale with
retained data; these checks do not claim constant-time cold opening or Windows
Office/WebView2 qualification.
Paged artifact presentation checks retained source-message IDs separately, so a
model-linked tombstone outside the page does not disappear from its resource cards.
Workspace older-history reads use the same bounded SQLite window through the exact
`WorkspaceId` partition and validate the session association before presentation.
Opening and polling a Workspace chat still materialize the full session for run
recovery and state; the page path does not change that lifetime boundary.

Document relocation checks source existence and destination availability under both
ordered document locks before appending the new binding. A missing persisted source
is a concurrency error in both save and move; relocation has no recreation bypass.
An occupied destination (file or directory), unavailable destination parent or
invalid projection leaves the source event stream and caller's document identity
unchanged. A transient draft only changes its binding until an explicit commit.
Metadata append and file rename are still separate durable operations: a crash or
I/O failure after append can leave the stream at its old path with the new binding.
No automatic relocation recovery or replay is claimed.

A pre-append concurrency refusal preserves the caller's revision/hash and storage
cursor. Reading a newer foreign tail does not refresh the stale projection or grant
it write authority. Scalar title/model/reasoning commits follow this rule; callers
must explicitly reload before a subsequent write. Recovery after an actual append
failure remains separate from refusal before writing.

Agent `chat.rename` changes the bound session's `Title` and `TitleAssignedByAgent`
metadata in the same kernel commit as its terminal tool result. Reload/replay
retains the naming flag; automatic draft, fallback and smart-title updates respect
it, including already pending generation. Office persists the provisional title
and accepted model in the first run record and retains them across confirmation.
A completed new or resumed run uses its final assistant message to request a
title. The committed rename publishes one revisioned Office catalog row.
[Chat naming](tool-library.md#chat-naming--2026-11-03).

Chat-list/header reads use a separate reducer checkpoint in SQLite. It retains scalar header/run metadata, message ids/protocol flags, minimal active-HTML artifact references/counts and CAS reference metadata. Warm header reads do not read or deserialize the full projection root. Cold header builds reduce event metadata without storing message/tool bodies or context or hydrating CAS. HTML counts come only from artifact event metadata; old events without that metadata report zero counts. A later full read verifies the materialization flag again inside its read transaction so a concurrent header rebuild cannot appear as empty history.

The indexed header derives per-chat storage usage. `JsonlByteLength` is the exact event file length. CAS totals deduplicate retained references by plaintext SHA-256: `CasLogicalByteLength` sums declared plaintext lengths, while `CasStoredByteLength` sums actual compressed/encrypted blob file lengths without loading their bodies. Shared blobs are counted for every chat that references them, so per-chat totals are diagnostic attribution rather than globally additive disk usage. Missing, invalid, or length-conflicting references raise a critical warning. Healthy chats warn at 64 MiB JSONL, 256 MiB combined JSONL plus stored CAS, or 512 MiB logical CAS; critical size thresholds are 256 MiB, 1 GiB, and 2 GiB respectively. These warnings are advisory: RNAssistant has no event retention or automatic history deletion.

Each header listing shares a fresh, in-memory CAS size snapshot: each referenced
SHA prefix directory is enumerated once, using file lengths from directory metadata
instead of issuing a filesystem query for every reference in every chat. A missing
entry is rechecked directly for blobs published during the listing. The snapshot
is discarded after that listing, so deletion/restoration is observed on the next
poll even when JSONL has not changed. It is advisory metadata only, never read
authority or a reachability/GC index.

Index building applies only `session.created`, `session.forked` and `session.commit` to the chat projection while validating every event. Diagnostic events advance its cursor and header metadata without accumulating their bodies. Raw trajectory/export reads still use their full event path.

## Event contract

Every `SessionEvent` contains `SchemaVersion`, `SessionId`, contiguous `Sequence`, `EventId`, UTC time, type, optional run/turn/step correlation, `PreviousHash`, hash algorithm/key metadata, `Hash`, JSON data or encrypted data, and an optional content-addressed payload reference. This top-level envelope is closed: duplicate or unknown fields invalidate the stream instead of remaining outside the authenticated canonical projection.

- `session.created` seeds the initial projection.
- `session.forked` seeds an independent projection and records parent session id, source revision, and boundary message id.
- `session.commit` applies typed operations such as user/assistant messages, tool calls/results, tool execution boundaries, run state, metadata, context, active references, and artifact revisions. Accepted assistant messages carry `ResponseProtocolVersion:6`; the model envelope has only `message`, `action` and `tool_calls`, and model calls contain only `name`/`arguments`. Each accepted call carries its runtime `ToolCallId` plus immutable `AcceptedCallOrigin { StepId, ModelAttemptId, CallIndex }` in that same commit. `AcceptedCallOrigin`, not provider-native `ToolCalls` or configured result role, classifies the initial operation as `tool.call.recorded`; a newly appended protocol result without that origin is `tool.result.recorded`. Tool execution start/finish operations are emitted only when the same message enters that state for a tool-call/run pair. Later sequence/run annotations or result hydration of the same state use `message.updated` and cannot create duplicate causal boundaries. The entire accepted batch is durable before its first dispatch; raw response payloads are not rewritten to inject IDs. Any retained `ResponseStatus` is runtime projection metadata, not a model-owned field or an effect claim derived from `Content`.
- When `DocumentKey` changes during first save or Save As, replay retains the prior key in `PreviousDocumentKeys`. This is derived from the same metadata operations and keeps existing opaque live-document/VBA URIs resolvable without rewriting historical messages.
- Schema 3 uses `message.updated` for an existing message and `artifact.revision.created` for immutable artifact metadata. Generic `message.upsert` / `artifact.upsert` operations are not accepted.
- Logical Plan deletion is another `artifact.revision.created`: an exact-current guarded `removed:true` child becomes the tombstone and the active Plan reference becomes null. It never emits `artifact.remove` and never rewrites historical message `ResourceRef` values. Replay, prune and fork derive removal from the applicable tombstone; a model-linked tombstone follows its source message, while a direct UI tombstone is session-level. Exact reads of retained removed revisions report `resource_removed`.
- `turn.started` / `turn.ended` delimit one logical user turn. `TurnId` remains stable across a confirmation pause; older v7 runs could resume under a new runtime `RunId`, while v8 keeps the original one. Their data records the response protocol version; `turn.ended.Status` is a runtime-owned lifecycle projection, never a model-declared completion.
- `step.started` / `step.ended` delimit one model request. Startup recovery appends a synthetic interrupted end for a request that never reached a terminal event.
- `llm.request` is a mandatory compact dispatch manifest, flushed before HTTP. It
  retains request/run/step/attempt, frozen settings, final wire hash/length, compiler
  build, prompt instruction hashes, schema/generations, preparation timing and
  ordered selected provenance/coverage. Exclusions retain at most 16 candidates
  plus aggregate reason counts; they are not a second full history receipt.
  The same exclusion bound now applies in the compiler's `LastContextReceipt`;
  `OmittedContext` counts transfer to the manifest without reconstructing entries.
  Existing source `OriginalPayload` references keep their semantic owner. A manifest
  is not exact-wire replay: changed prompts/renderers cannot reconstruct old bytes.
- Raw capture is opt-in. `DebugModelTraffic` enables a ten-minute process buffer.
  `PersistModelTraffic` additionally selects a DPAPI CurrentUser profile store for
  newly captured bodies, with a 24-hour deadline. Both policies cap one body at
  8 MiB and the store at 64 MiB / 256 entries. Manifests retain the event kind,
  correlation, byte length, hash, expiry and capture status. The optional bytes
  have a separate lifetime from semantic history and CAS. Profile backup excludes them.
- `llm.response`, `llm.failure`, `agent.response.rejected` and accepted verdicts are
  compact best-effort diagnostic metadata. Raw non-stream responses and normalized
  streaming JSON are identified separately. Numeric usage survives without a copy
  of the full usage object. Accepted messages/calls/results remain mandatory facts.
- Ordinary SSE belongs to transient UI delivery and creates no `assistant.chunk`
  events. The explicitly invoked diagnostic runner can still capture bounded SSE
  for its own report; it does not configure the semantic persistence adapter.
- `tool_pack.extension.accepted` / `tool_pack.extension.rejected` are typed
  `ToolPackExtensionEventData` v2 records at the next model-step boundary. They carry
  mode/host/profile, catalog and before/after snapshot revisions. Each requested
  revision pins the complete single-tool registration: descriptor, policy and binding.
  The append is mandatory and precedes live callable publication; failure sends no
  next request and grants no authority. Reconstruction reads ordered accepted deltas
  from the current turn and retained read runs in the same chat, validates each pin
  against the filtered catalog and restores unchanged tools independently. A later
  pin replaces an earlier pin for the same ID, even when it is now incompatible.
  Before/after snapshots remain the in-run publication barrier and diagnostics;
  unrelated catalog/Core changes do not revoke optional admissions. Invalid envelopes
  or v1 records explicitly reset optional membership; there is no legacy-pin fallback.
  Historical v7 `RunId` may change across confirmation; v8 retains it. Rejected events and raw tool-result history
  remain diagnostics, never replay authority. Drift leaves deterministic core and
  unchanged optional tools plus a visible `tool_pack_state` with `stage=restore` and
  unavailable IDs; a later exact read/admission can replace those pins. These events
  do not mutate the `ChatSession` projection or add a
  second store.
- Historical `qualification.*` events from the removed Qualification Center stay
  readable in existing streams. There is no active writer, runner or replay of
  those operations.

Phase 9D3 exposes current top-level chat events to Office through one narrow
`IEventStore` adapter over this same `ChatStore`. New port writes select a
`SessionEventKind`; its closed canonical descriptor fixes four independent facts:
Agent or Domain Diagnostic lane, authority or diagnostic meaning, mandatory or
best-effort durability, and Office-port or storage-internal write ownership.
Neither a raw event type string nor a tool name can choose these properties.
The model-trace adapter rejects an unknown source type instead of relabelling it as a
failure, and the causal writer accepts only best-effort Domain Diagnostic kinds.

Office and Workspace configure the same Core `ModelTracePersistenceService` over
`IEventStore`. Request manifest failure propagates before HTTP. Optional raw capture
and outcome diagnostic failures are contained. The old raw write queue, terminal
queue drain and duplicate debug-file JSON writes are removed. Compact outcome
metadata still appends synchronously; no asynchronous throughput claim is made.
Inspector reads exact bytes only while the capture is present, otherwise reports
manifest-only/unavailable; it never substitutes reconstruction. Existing historical
CAS payloads keep their owners. Authorization headers are never trace payloads.

| Event group | Lane | Meaning | Durability | Writer |
|---|---|---|---|---|
| `session.*`, `turn.*`, `step.*` | Agent | authority | mandatory | `ChatStore` internal only |
| `llm.request` | Agent | authority | mandatory | event port |
| `llm.response`, `llm.failure` | Agent | diagnostic | best effort | event port |
| `agent.response.rejected` | Agent | diagnostic | best effort | event port |
| `tool_pack.extension.rejected` | Agent | diagnostic | mandatory | event port |
| `model.response.accepted` | Agent | diagnostic marker | best effort | event port |
| `tool_pack.extension.accepted` | Agent | authority | mandatory | event port |
| run/tool/domain/UI causal observations | Domain Diagnostic | diagnostic | best effort | event port |

Accepted response/call/result authority still lives in the storage-internal
`session.commit`; `model.response.accepted` cannot replace it. The mandatory request manifest closes the delivery boundary; publication rejection
retains its existing consumer contract. Neither proves a tool effect. Storage-internal descriptors are not
appendable through `IEventStore`. Historical unknown event types remain readable
through validated stream reads, but cannot be manufactured by active Office writers.
External payload hydration additionally requires the selected chat and rejects an
event envelope with another `SessionId`. The adapter does not change JSONL schema,
type strings, correlation, hashing, revision CAS or accepted-fact authority.
The replaced raw `ChatStore` append/read members are storage-internal, so production
consumers outside Core cannot bypass the typed port.
See [Phase 9D3 evidence](stabilization/PHASE_9D3_TYPED_EVENT_STORE.md).

Phase 9D4 exposes the current conversation aggregate to application consumers through
one minimal `IConversationStore`. `ChatConversationStoreAdapter` delegates to the same
`ChatStore` instance as the event adapter: `ChatSession` load/save and revision CAS,
transient creation, header/active projection, move/delete and one interruption-recovery
intent operation. Session/controller/kernel consumers no longer depend on concrete
storage. The recovery operation closes the existing storage-owned open step boundary
and returns retained open-tool evidence; `ChatSessionService` still owns recovery
policy and the final projection save.

Artifact-body hydration, HTML revision activation, raw event/payload operations,
projection reducers and CAS health/GC are not exposed by this port. Replaced broad
conversation methods are Core-internal. The port now also exposes bounded message
windows from the derived index and direct scalar metadata commits to the canonical
stream. The original
9D4 cutover changed no format, replay rule, stream, writable snapshot or dual-write
path. See
[Phase 9D4 evidence](stabilization/PHASE_9D4_CONVERSATION_STORE.md).

Phase 1B adds metadata-only causal observations in this same stream: top-level
`run.started`, `model.response.accepted`, `tool.execution.started/completed`,
`domain.effect.prepared/dispatched/verified`, `run.summary.created`, and
`ui.projected`. Existing request/rejection events carry `Data.Stage` instead of
duplicating their payloads. Model `Data.StepId` is the logical conversation step;
their envelope `StepId` remains the transport request id for existing lifecycle and
recovery. `Data.ModelAttemptId` links each completion attempt. No event schema bump,
new replay decisions, second store or durable index is introduced. New observations
are best effort; mandatory pre-dispatch request persistence is unchanged. See
[correlation, stage semantics and limits](stabilization/PHASE_1B_CAUSAL_TRACE.md).

Phase 3B2 carries immutable `ChatRunRecord.KernelState` through the existing
`run.updated` operation: `RunSummary`, captured limits and an optional in-flight
`ToolExecutionContext`. No event envelope/schema bump, side store or durable ID
index is added. Phase 9D5 derives one immutable `RunViewState` from that kernel
state plus source-owned `ToolExecutionEvidence`, stamps visible run messages and
replays the same state into headers. Full bridge responses carry the session event
sequence as their ordering revision. The old flat `ExecutionSummary` type and
message/run/bridge fields are removed; retained unknown JSON fields are ignored and
cannot seed UI authority or confirmation execution. A run without current
`KernelState` requires the explicit new-chat/reset path.

Finish correction (2026-11-04) adds optional immutable `FinishCorrection` to the same
`KernelState` / `run.updated` projection. It retains the bounded parsed proposal,
selected claim, typed cause, source attempt and unchanged-rejection count through
reflection, interruption and continuation. It is diagnostic state, not accepted
history or a replayable response. New input/terminal tool facts and accepted finish
clear it; no second body store or event envelope is introduced. Bounds and stop/reset
rules belong to the [v8 contract](protocols/CONVERSATION_RESPONSE_V8.md).

Normal macro return (2026-11-03) adds source-owned `InvocationCompleted` to the
existing execution evidence and `OpaqueActionCompleted` to `ToolExecutionProgress`.
Missing values remain false. These facts survive terminal materialization and
continuation without promoting `Unknown` effect to verified success or replaying
an operation. `ChatActivity.StepReason` is an accepted-response presentation field;
cloning, result materialization and bridge projection preserve it alongside the
existing step identity, without another store or new event envelope.

`ChatRunRecord.SelectedSkills` also travels through `run.updated`: exact package
revision, publication dependency, selection call and tool pins. Successful load or
removal is persisted with the existing accepted tool terminal. Compaction keeps this
run state independently of transcript text. Restart revalidates its publications;
missing or changed bindings are explicitly unavailable. New user turns copy only
selection pins from the previous run, without its request authority, confirmation
or prepared state. Explicit removal survives restart; new chats and history resets
start empty. The
receipt's Arsenal is a read projection, not another store or permission authority.

`ConversationKernelAdapter.Store` saves accepted responses and execution boundaries
before dispatch, and records actual counts before optional result/media/context
materialization. Office and workspace runtime adapters use `ConversationRunCommit`
through `IConversationStore.CommitRun(command)` / the existing `ChatStore`. The
command carries exact session/scope/run, expected revision and message count,
current non-history state and explicit message writes. It retains no caller message
archive. Office captures the appended tail by list position instead of scanning all
message IDs. The runtime fact
selects accepted-response and execution operations; the exact runtime call identity
distinguishes a result from its media helper. Helpers use `message.updated`, never
a user-request or tool-result event. `done`, `blocked` and `needs_input`
remain assistant responses even when their transport uses `ProtocolMessage`.
A commit names appended/updated messages, including the stamped run-view projection
and released media. Storage serializes those messages and preserves paired batch
ordering without diffing every message body. Omitting a new message fails before
append. Initial/user admission is saved before the first kernel fact.
Office progress publishes a detached activity. The kernel's exact tool event owns
changes to the retained tool activity.

`ConversationRunCommit.Persist` submits once and applies the confirmed cursor and
derived state to the caller without replacing its messages. A returning handler
without a receipt is an error. Own-append recovery may advance that cursor on an
exception; it does not acknowledge success or adopt a foreign tail. The generic
`Commit` rejects runtime commands. The existing backend temporarily reconstructs
its canonical message prefix internally, applies the delta and preserves declared
tail order independently of lifecycle operation order. This removes history from
the runtime write boundary, not from the backend: full replay, normalization and
projection/cache maintenance still depend on history size. Ordinary commits/read
DTOs remain separate P1 work.

Core `ConversationRunProjection` now owns the common kernel run-state and accepted
response projection. Office/Workspace use the same decision/call construction,
exact step/model-attempt origin, first-call reasoning/usage and accepted-argument
CAS publication. Saved-wait cancellation uses the same run projection. Office
attaches actual request-delivery evidence and builds host presentation separately;
terminal results retain their existing `ToolResultPersistence` owner.

Both hosts append results in occurrence order. Office no longer inserts a result
beside its earlier call: that insertion escaped tail capture and caused a mandatory
commit failure. Existing request compilation owns call/result pairing, including
batch replay after restart. No whole-history ID capture or new ordering store is
needed. Durable-before-dispatch and effect-before-optional-delivery barriers remain.

Office model-input preparation names changes to existing messages through
`ConversationRunInput.UpdatedMessages`. The kernel drains these into its next
explicit commit: initial attachment analysis precedes the first model request;
confirmation analysis and accepted-call replay updates precede the next request.
Controller finalization also names earlier messages touched during preparation,
including its failure path. A message's position before the current run is not a
reason to omit its update; no whole-history message diff is restored.

The invocation cursor guards kernel appends; the store retains its existing
current-session revision CAS. Other owners use `ConversationCommit`: user intake
names its user-message append; checkpoints name updated messages; history rewrites
name their remaining messages and exact removals. A state-only commit never
serializes or compares every message body. Undeclared additions/removals fail before
append. The generic `Save` API and `ResolveUpsertType` classifier are removed;
UI status, role and protocol fields cannot manufacture tool execution events.
Explicit user cancellation records its protocol result with `ToolResult`; that
message is distinct from an execution outcome owned by a kernel fact.
Initial creation/fork still stores a complete initial projection. Bulk `Save`
exists only in test fixture setup and emits ordinary message updates.
This is not an O(1) save claim: normalization, metadata/artifact comparison and
projection/cache maintenance still depend on session size. Own causal-trace appends may
advance that revision without invalidating the kernel cursor. A stale reloaded
confirmation fails its first save before execution. Mandatory save failure escapes
as `RunStoreException` with explicitly unpersisted evidence; controller error
handling never retries or saves that in-memory projection. Agent start and
confirmation release their run ownership, reload the exact persisted session and
invoke the same single-chat reconciliation used by startup recovery. A durable
pending confirmation remains pending when its claim failed before dispatch; an open
possible write becomes unknown. Active cache replacement uses the canonical
projection while the recovery lease is still held. Recovery append conflict is not
retried, and failure of immediate recovery preserves the original exception for the
caller while startup recovery remains the fallback.

Recovery never replays a tool. An in-flight possible write becomes unknown; an
in-flight read becomes an error. Already persisted terminal counts remain known,
including a crash before result projection. An incomplete protocol exchange is
excluded from replay without suppressing completed exchanges from that run. Shared
Core pairing recognizes tool/user/developer results and interleaved batch calls;
Office and CLI persist accepted batch calls individually, so an unfinished sibling
cannot hide a completed read or effect receipt. Durable calls/results are retained,
and repeated recovery is inert. These are minimal summary/recovery adaptations; the complete
persistence/UI matrix remains Phase 9. [Phase 3B2 evidence](stabilization/PHASE_3B2_KERNEL_CUTOVER.md)
covers actual event replay, pending/cancelled confirmation, stale CAS and faults.

Application `ConversationRecoveryService` supplies the same recovery decision and
exact run/cursor fence to Office and Workspace after their conversation lease is
acquired. A saved `running` label cannot override a terminal or awaiting kernel
lifecycle. If canonical cursor or run changed since observation, that observation
does not authorize interruption. Domain mutation evidence and diagnostic writes
remain with the respective adapter; neither path retries a tool.

### Workspace run control

Workspace and plugin Stop read the scoped chat head and its run checkpoint from the
same journal receipt. Stop checks the run ID and event cursor before signalling,
and the live owner checks the cursor again. An unavailable message on an older
history page cannot block cancellation. Approval uses the same scoped read for
the model digest, then loads continuation state under its existing session lease.

The project-chat submit/approval boundary reports an unavailable session run
lease as typed `project_chat_busy`. It does not accept input while another
process owns that chat; the UI can refresh its state before another submission.
Terminal progress for an owned run is published only after the run reservation and
exact session lease leave their owner scopes. This keeps the visible terminal state
aligned with admission readiness and lets the active-request projection remove the
finished run immediately. A retained model attempt and the cancelled terminal
diagnostic of the same run remain separate durable facts, but share one visible
retained-attempt explanation in the common chat projection.

Opening or polling a project/plugin source chat reconciles an abandoned run through
`WorkspaceConversationService.RefreshSession`. It attempts the session lease once,
without the submission lock's retry wait, then reloads and checks the exact run ID
and event cursor before applying the existing interruption/input-delivery recovery.
A held or unavailable lease leaves the run untouched; missing IPC alone never proves
abandonment. The returned snapshot and history come from the same recovered session,
so input and history actions can unlock from its canonical terminal state.
Pending approvals retain their explicit resolution route. Plain `GetSession` and
`ReadState` inspection remain read-only. No model/tool execution is resumed by opening
a chat; an in-flight write remains unknown and is never replayed.

For the independent workspace CLI, plain `resume` takes the session's cross-process
lease, reloads the canonical chat, and marks an abandoned `running` run interrupted.
An in-flight file mutation is recorded as a possible effect; its original call is
never replayed. Incomplete protocol exchanges are excluded from later model
context, while user input and completed exchanges remain in history. The old
CLI acceptance assessment becomes `unknown`. `resume` then reports the stopped
run and requires explicit new input; it does not continue that run's model budget.
Any unresolved file journal attempt requires explicit `recover` before editing
that file. Pending confirmations retain their separate approve/deny route.

Explicit `resume --continue` uses `WorkspaceRunControlRequest` (session, run ID,
exact inspect cursor), acquires that same lease and rechecks the canonical cursor
before calling the shared coordinator/kernel `ContinueAsync`. The kernel claims
the invocation cursor with a mandatory append before any model request. No user
message or run ID is generated; accepted history, call IDs, original limits,
iterations, charged tool steps and known outcomes are retained. A request abandoned
during model wait still consumed its iteration. Narrative/rejected-call progress
guards are restored, so interruption cannot reset their allowance.
The first kernel append records a new invocation ID and a resume checkpoint under
the same run and turn. The journal checks the saved state and preserves limits,
policy, model and effect counts. An interrupted HTTP request stays attached to its
original invocation. The CLI takes the continuation and approval model from the
accepted run configuration and projects the final model outcome on every path.

Only an abandoned Running checkpoint, an eligible Cancelled checkpoint or the
existing `runtime_interrupted` recovery result may continue. The accepted history
must contain closed, ordered call/result exchanges. An in-flight tool, excluded
current-run protocol exchange, pending approval, unknown write, terminal model
decision or exhausted iteration limit rejects continuation without model dispatch.
Task criteria and model/endpoint/digest/context/protocol/thinking settings stay
bound to the accepted run. Workspace captures and checks the endpoint hash after
removing trailing slashes. Approval and continuation both require a recorded
endpoint hash, positive context budget and protocol roles. An incomplete Workspace
configuration requires a new turn. Current source authority is refreshed through
existing owners and the frozen compiler. New model calls are allowed; old calls never replay.

Workspace compaction uses the same Core checkpoint/artifact owner as Office. The
CLI saves its checkpoint in the conversation journal before emitting `compacted` or sending
a request based on the new window. `ReadState`/`inspect.ContextCheckpointId` exposes
the active canonical checkpoint. A fresh process restores that checkpoint for
model context and retains the latest user task verbatim. Request preparation uses
published authority and selected retained observations; it no longer recaptures all
historically read live files. Explicit reads and mutation preparation/dispatch still
validate the addressed current source. Kernel counters and recovery still use complete accepted
history, including exchanges before the checkpoint. Neither compaction nor resume
can grant mutation authority from a summary or reset acceptance requirements.

`CancelRunAsync` is a bounded local signal to the process holding the run lease.
Its ephemeral current-user named pipe carries an exact cursor and acknowledgement.
The same pipe also answers a read-only `preview` request with the owning process's
current bounded `WorkspaceModelProgress` snapshot. `ReadState` uses that snapshot
only for the matching running session/run when no local preview exists; a missing
owner or timed-out read returns no preview within 250 ms and marks the transient
owner unavailable, so a stale browser preview is cleared. Preview reads never
append events, cancel a run or create a second durable store. Both the caller
and owner check run/checkpoint scope. The owner requires an append after invocation
start, so an old request cannot cancel a later continuation of the same run.
Cursor drift returns `StaleState` without dispatch. The project/plugin UI may refresh
and retry that Stop once while the original view and run still match; other failures
and uncertain delivery are not retried. CLI callers refresh before another explicit
request. `Requested` confirms signal acceptance only. `Unconfirmed` covers a missing
owner, delivery timeout or a run whose kernel start has not yet been recorded;
it never means the run stopped. `AlreadyStopped` leaves pending approvals intact.
Only the owning kernel persists cancellation and effect evidence. CLI run, answer,
approval and continuation share this cancellation lifetime and Ctrl+C handling.
Mac process/HTTP checks qualify cancellation and cross-process preview locally;
Windows/Office delivery remains unverified.

The default SHA-256 hash-chain detects accidental edits, truncation in the middle of the log, and reordered records. Optional HMAC-SHA256 prevents recomputing valid edited records without the selected secret. Neither mode prevents deletion of an unanchored final suffix.

## Blobs and artifacts

Large immutable content is stored once by SHA-256 in `chat-blobs`; the event stream keeps hash, byte length, and content type.

Byte and file writers publish create-only and verify an existing/concurrent winner.
Hash/format/protection mismatch fails without changing its bytes, including when
the caller supplies the original plaintext. Default owners resolve root protection
through SettingsService; a missing key cannot select plaintext implicitly.

Externalized accepted calls retain `AcceptedCallNarration` alongside origin and
payload references. A silent call stores an empty string, including when the
model omitted the optional message. Hydration verifies narration against the exact
accepted wire and can confirm silence in an older record with a null header.

The latest or unresolved call requires its exact arguments. For an older completed
write outside the request budget, the compiler folds the result and uses the
header for commentary without reading the argument body or parsing the storage
placeholder as a model response. Folding rejects missing narration metadata when
it would need that header. Commentary and outcome evidence have separate costs.
See [Conversation context](conversation-protocol.md#conversation-context).

New text/JSON/XML/VBA CAS bodies of at least 1 KiB are gzip-compressed only when the versioned envelope plus payload saves at least 128 bytes and 5%. SHA-256 and `ByteLength` always describe the original plaintext, so deduplication, references, exports, and health verification remain content-stable. Existing raw blobs remain readable and are not silently rewritten. With history encryption enabled, compression happens first and the complete compression envelope is then authenticated and encrypted; reads decrypt, bounded-decompress to the declared plaintext length, and finally verify SHA-256.

An artifact body that was just stored or successfully hydrated keeps a transient
trusted `(text, SHA-256, byte length)` tuple. Later metadata-only saves of that
unchanged artifact reuse an availability hint without rereading unrelated bodies.
A supplied/copied body without that trusted tuple goes through verified `StoreText`,
which delegates to the byte writer and verifies an existing CAS object before reuse.
Presence/length is not publication integrity. Explicit reads, reference-only
publication and CAS health checks authenticate the complete content.

- committed attachment bytes and extracted text use CAS references;
- HTML workspace, chart, Markdown plan document, Task List, compaction, and other artifact bodies use the same CAS;
- generic tool data that exceeds its inline model budget becomes a `tool_result` artifact with a bounded protocol preview and an exact `ResourceRef`;
- chart activity stores an exact resource pointer in the event stream and reconstructs render data from its CAS-backed chart artifact;
- exact model request/response payloads use the same CAS;
- equal bytes across chats or revisions deduplicate automatically.

Explicit local-data clearing validates all durable roots before deleting their
contents and invalidates the in-process resource journal cache. It leaves the active
WebView profile untouched because open browser files cannot be reliably removed.

When history encryption is enabled, committed CAS files contain authenticated ciphertext while their references retain the plaintext SHA-256 and byte length for deterministic identity and post-decryption verification.

Authenticated-encryption writes place AES ciphertext directly into the final envelope buffer and compute HMAC incrementally over purpose plus envelope body. Reads authenticate the original stored buffer and decrypt its ciphertext slice without allocating separate full-size body, HMAC-input, or ciphertext copies. The on-disk `RNAENC01` format and key derivation remain unchanged.

File-backed CAS ingestion (committed attachment bytes and extracted-text sidecars) uses a bounded streaming path. It hashes the staging file incrementally, gzip-compresses eligible content to a temporary candidate beside that staging source, and streams the candidate or original file through AES/HMAC into the atomic CAS write. Verification authenticates ciphertext before streaming decryption/decompression directly into SHA-256; it creates no decrypted temporary file and no full-size managed payload arrays. CAS health uses the same verifier. Existing `RNACAS01` and `RNAENC01` formats remain byte-compatible; model/HTTP payloads stay byte-buffered because the same materialized bytes are required by `HttpContent`.

Draft ingestion requires the metadata to name its own staged content and extracted-text sidecar, and requires the content size to match at load and CAS commit. A missing, redirected, or size-changed draft fails before the chat event is saved.

Artifact metadata and lineage remain in the session stream. Each HTML whole-workspace
`artifact.revision.created` uses the next revision number across the complete logical
workspace graph, including inactive branches, and records the exact active artifact
as parent. Duplicate revision numbers or a parent that is not older than its child
block HTML mutation/restoration and require explicit reset/new chat; replay never
renumbers history. HTML undo follows the active artifact's parent. Redo is derived
only from its direct children: one child is deterministic, while multiple children
require an explicit artifact id. The bridge exposes child revision/count metadata
without loading their CAS bodies, and no mutable redo stack is stored. Chart UI data
is derived from a chart artifact. Context checkpoints are derived from compaction
artifacts. These values are not persisted again as competing state.

An explicit uploaded-HTML import is an ordinary HTML
`artifact.revision.created`, not a mutation of the attachment revision. Its metadata
records the exact `importedFromUri`, source artifact id/hash and imported path, and
its relation keeps the immutable source reachable. Descendant workspace revisions
retain that source provenance. The original user-message `ResourceRef`, attachment
metadata and CAS bytes are not rewritten, and bounded source preview appends no
artifact or durable viewer state.

Text/source and Markdown viewer paging is likewise a transient UI projection over an
exact revision-pinned gateway read. The bridge page carries representation hash,
offset, total and completeness, while the screen owner keeps only a bounded per-chat
cache and clears it on chat switch. Completing, searching, copying or downloading a
viewer source appends no event and creates no artifact/CAS body; durable authority
remains the original artifact revision and its existing attachment/text evidence.

`HtmlWorkspaceArtifactService` is the only owner allowed to append whole-workspace
revisions. A generic `ChatStore.Save` externalizes chat-owned artifact bodies only;
document/workspace-owned bodies remain with `DocumentArtifactStore`. It cannot
re-encode a hydrated authored-file view, compare mutable workspace state or
manufacture a revision. Successful
binding refresh may update the in-memory projection; it becomes durable only at the
next explicit chat/export checkpoint through that owner. Therefore an unrelated save
cannot replace last-good recovery state or create an invisible branch. Export is an
ordinary exact-parent revision when state changed and returns its revision-pinned URI
and CAS hash; unchanged state reuses the already committed exact head. Binding
snapshots retain exact JSON strings, their SHA-256 and explicit payload completeness.

Model context virtualizes these bodies. Durable messages, deterministic compaction reference unions, media handoff, and trajectory projections carry canonical revision-pinned `ResourceRef` values; internal artifact ids remain only inside the artifact lineage graph and domain-specific active pointers. The bounded prompt working set exposes only semantic targets plus kinds, titles, sizes and representation hints; `rna://` URI, revision/hash, cursor, provider identity, local paths and bodies remain absent. `common.resources_read` resolves one semantic target to the exact active-session/CAS reference and assembles all bounded provider pages under one revision guard before publishing a complete text representation or an ephemeral model-media attachment. Drift, provider truncation or insufficient model context fails explicitly; a partial prefix is never reported as success. The ephemeral read reuses the original CAS reference and creates neither a new blob nor a competing durable representation; the materialized model request is still recorded before dispatch.

Media is scoped to the next logical ModelProtocol step. Its materialized accepted prompt is reused for internal format/provider retries and request-local schema fallback; those requests may resend the same media (R24). `ConversationKernelAdapter.Model` releases it in `finally` when that protocol step returns or fails, before the next tool/model step. It is not released between repair attempts. Durable ResourceRef values remain; no retry creates a new resource revision. See [the active ModelProtocol boundary](conversation-protocol.md#modelprotocol-boundary-phase-2).

HTML recovery is derived from the same validated artifact graph and CAS on every replay. If the active artifact metadata is missing, or its body is unavailable or invalid, the editable workspace projection is empty and all HTML mutations fail closed. Ordinary chat commits remain allowed, retain the active artifact id, and cannot create an empty replacement revision. Recovery candidates contain metadata only; selecting one verifies and parses that exact CAS body before moving `ActiveHtmlArtifactId`. If only an ancestor is broken, the readable active revision remains editable and undo history stops at the damaged edge with a degraded warning.

## Optional history protection

Settings → Diagnostics → History protection controls two independent features. Both are off by default: events use the ordinary SHA-256 chain and history remains plaintext.

- HMAC-SHA256 authenticates the complete canonical event envelope, including data/ciphertext and CAS references. HMAC does not encrypt content.
- Authenticated encryption uses AES-256-CBC with HMAC-SHA256. It encrypts every chat and VBA journal event `Data` value and every committed `chat-blobs` payload; event type, sequence, time, correlation ids, hashes, key id, CAS plaintext hash/length, and content equality remain visible.
- The selected key source is the API key by default or a separate custom secret. Both secrets are stored with DPAPI CurrentUser and never enter settings, events, diagnostics, or exports.
- Keys are derived with PBKDF2-SHA256 and a portable installation salt, then domain-separated for encryption, ciphertext authentication, and event-chain HMAC.
- Changing the enabled modes, key source, or effective key is rejected while legacy
  chat/VBA/resource journals, native `storage-v2` files (including a retained derived
  index) or CAS blobs exist. Clear Chats/Data first. In particular, rotating an API
  key used for protection requires clearing or a future explicit re-key operation.
- Clear Chats/Data reports a failure when a managed file or child directory cannot be removed; it never reports a completed reset while known data remains.
- A missing settings file uses defaults. An existing unreadable, malformed, or `null` settings file fails closed; saving settings does not replace its bytes with defaults.
- For ordinary sharing, use the disposable trajectory export and keep its default metadata redaction. Canonical protected history can still be transferred with a custom secret plus `history-protection.salt`, communicating the secret separately; never share an API key.

Current history encryption does not cover transient attachment staging, settings, runtime logs, or WebView data. Committed attachments and VBA snapshots are protected after they enter the shared CAS; document-scoped VBA journal data is protected without making it chat-owned.

## Durability and recovery

- A document-scoped cross-process lock and event-tail compare-and-swap prevent stale writers.
- Each append is flushed to stable storage before returning.
- The final materialized model request remains a synchronous durability barrier before network dispatch. Model response/failure is another barrier: every earlier queued `assistant.chunk` batch for that session is durable before the terminal event is appended.
- Adjacent lifecycle and trace/commit records remain separate hash-linked lines but share one locked durable append batch.
- Normal saves and scalar metadata commits share a private typed append attempt:
  not appended, appended, or indeterminate. Exception recovery advances the caller
  only after validating the complete own batch by sequence/EventId/hash against a
  stable log and flushing it durably. A foreign tail or partial batch cannot grant
  authority to the stale in-memory projection. Otherwise the whole original cursor
  and timestamp remain unchanged. The exception is still propagated; the caller
  stops and reloads, never automatically repeats a possible effect. Derived caches
  are invalidated after recovered durable append. Fault fixtures cover before-write,
  after-record, after-flush and partial multi-record append; this is not power-loss
  or Office COM qualification.
- Only an unterminated syntactically incomplete final JSONL fragment is recoverable and ignored; a valid unterminated final row remains readable. A complete row rejected by the event contract, even without a final newline, invalidates the stream and is never discarded. Any terminated blank or malformed row also invalidates the stream. The next successful append adds a newline to a valid unterminated row or atomically copies only the validated byte prefix over an incomplete fragment; it does not deserialize and rewrite the full history.
- First indexing and explicit maintenance audit validate sequence continuity and the complete hash-chain. Routine reads revalidate the exact indexed final record; a longer file validates only its suffix. Shrink, replacement and incompatible protection rebuild the index. A corrupt stream is not projected or listed once validation reaches the corrupt record.
- Startup recovery marks tool effect as unknown only when the stream contains `tool.execution.started` without the matching `tool.execution.finished` for that run.
- Recovery closes open model steps with `step.ended { Status: "interrupted", Synthetic: true }`, then closes the logical turn through the normal persisted run transition.
- Missing or corrupt CAS content leaves its metadata visible but is never hydrated as trusted content.
- HTML branch recovery never guesses or auto-replays content: an unreadable active revision requires explicit selection of a verified revision; an unreadable ancestor only truncates derived navigation.
- CAS health scans every validated chat stream and VBA journal, then verifies referenced bodies and reports missing, corrupt, and orphaned blobs. Garbage collection rebuilds this reachability under the maintenance gate and deletes only exact canonical orphan files. Any invalid, unreadable, misplaced, or incomplete source blocks deletion; see [cas-maintenance.md](cas-maintenance.md).
- VBA preparations left without a terminal record are compared with live module state on the next safe VBA access and closed as `committed`, `not_applied`, or `unknown`; recovery never replays an Office mutation.

## Transient stream rendering

`ModelProtocolClient` creates one `ConversationStreamProgressProjector` per stable
HTTP AttemptId. It publishes a first visible fragment synchronously, coalesces a
single bounded snapshot and flushes pending changes after 100 ms even without a new
chunk. Both hosts consume these snapshots through their existing observers/revisions.
The request owner flushes exactly one terminal on completion, cancellation or error;
late callbacks cannot change the frozen body. `IsEventStream` records observed
transport, not the requested setting. This boundary does not accept a protocol
response or complete a task. Durable retention is a separate commit responsibility.


Chat-tree siblings are ordered by `LastActivityUtc` descending, then chat id for
equal timestamps. This disposable header/summary value is the latest retained
message timestamp or run start, bounded below by chat creation. Navigation, title
and settings changes, and diagnostic/storage timestamps do not count as activity.
The UI sorts the latest accepted summaries on each render, including background
updates, so selecting a chat does not trigger a delayed ordering change.

Web stream/reasoning deltas update the transient run immediately; the first delta
and later bursts share one scheduled animation-frame paint. Ordinary token paints
update only the current run's output leaf, without serializing/regrouping activities,
rebuilding transcript units or resource navigation, or detaching history. A changed
run or transition between thinking, draft and accepted work reconciles the relevant
projection. An activity-only update reconciles live run units without rebuilding the
bounded history, including when an output draft is already visible. Full projection
changes still reconcile the transcript, retaining
unchanged attached DOM nodes. Background progress coalesces chat-list rendering
at 100 ms without dropping deltas. A chat change uses the current full projection.
This changes presentation cost only, not event/CAS persistence or commit barriers.

The common bounded history window merges overlapping pages across revisions by
exact message IDs, with incoming rows winning the overlap. It retains loaded
prefix/suffix rows within the 240-message cap; explicit latest, truncation or an
identity discontinuity resets the window. A new tail page does not by itself retire
an applied input already shown in history. Run units use runtime run/first-step
identity across live/saved delivery, with a separate transient flag. Owned containers
are patched in place: unchanged nodes never pass through a detached replacement,
preserving selection and embedded viewer lifecycle as well as disclosures/focus.

Streamed text and reasoning belong to the active run article. The text uses normal
contrast and a quiet “Черновик ответа · …” request-stage status, replacing the ambient thinking label
while a draft is visible. Only an accepted final answer receives the divider after
actions. An attempt reset replaces only the live slot after the preceding rejected body has
passed its mandatory retention barrier. Retained history remains in the same run.
Stop freezes the received preview and ignores late deltas while cancellation is
pending; the runtime still owns terminal lifecycle and effect evidence.
An active-chat terminal snapshot retires the live run even without a chat catalog.
A repeated attempt before step acceptance shows
“Повторная попытка…” even before replacement output arrives; ordinary next steps
do not acquire that label. Accepted text continues as step narration or a final
answer; transient drafts are never an additional durable message.
A saved completed/failed/cancelled run suppresses late draft replay immediately,
without waiting for the inbox's idle snapshot. The next runtime `RunId` establishes
its own projection even when its first progress event is only a reset or delta.
The selected Office chat uses its newer detail `RunViewState` over an older catalog
entry for the same run. Project/plugin controls, observer and live output use the
matching kernel `RunViewState` lifecycle over a stale shell status. An equal-revision
Workspace read cannot replace a terminal run with a running projection or remove
already accepted messages from the same bounded page.

Transient progress is scoped by chat and runtime `RunId`: the first event for a new
run clears the preceding run's live activities, stream and reasoning even when an
inbox worker starts the next turn without an idle interval. Saved `step` markers,
tool/control activities and the terminal diagnostic form one transcript segment
for that run. Its final `RunViewState` determines the displayed lifecycle; earlier
running markers cannot leave separate active cards after failure. A changed
`RunViewState` on an existing message also invalidates its rendered unit. Step
narration and accepted `StepReason` are rendered once. During active work, silent
steps continue the preceding comment and completed actions may be collapsed below
it; current work and attention states stay visible. On completion, failure,
cancellation, reload or a split at applied user input, comments and reasons remain
visible while technical actions fold into the history. Accepted reasoning remains
on the same step during the live-to-saved handoff. Final answers, pending questions
and terminal causes stay visible. This presentation preserves original step/call identities and
the terminal run's full expandable activity history; see [Conversation protocol](conversation-protocol.md).
An applied user input splits the transcript into ordered segments of the same run.
Earlier segments and their comments stay before that input; only the last
segment merges with live activities, excluding already represented prefix steps. A full history refresh
restores the same run's transient output before painting, and applies its inbox
projection with the messages in one render. Pending echoes bridge the interval
between an intake receipt, queue removal and the corresponding history projection;
they are disposable UI state, never a durable queue or delivery authority.
An accepted idle inbox snapshot clears its chat's transient progress even if the
chat is in the background or no running snapshot was observed. Catalog-only
application retains this inbox update, and a standalone inbox refresh repaints the
chat-list indicator. Stale inbox revisions and pending direct requests cannot end
current tracking.

An idle selected chat with `RunViewState.lifecycle=awaiting_user` shows a static
“Нужен ваш ответ” notice above the composer, with an “Ответить” action that focuses
the input without changing its draft. The input invites a reply and the send
control says “Отправить ответ”. This comes only from the typed run state, never
from question marks or model prose. Sending, attachment preparation, message
editing, navigation, unavailable chat detail or bridge hide the notice. It does
not alter execution health, resume work automatically or represent tool approval.

`common.questions_ask` completes its accepted call/result frame before the run
waits for a user answer. The result records the question set, not its rendering or
an answer. Question data follows ordinary activity CAS externalization
above 8,192 characters. The Web interaction reads typed `questions` through
`getToolResultPresentation` for the exact chat/run/call, for both inline and CAS
bodies; it never depends on the metadata page retaining `DataJson`. Missing data
produces a visible explanation and reload action instead of an empty waiting card.
Question results are not converted to generic Tool Result artifacts: their existing
call/result and activity payloads retain the interaction body.
Office and CLI use Core `UserQuestionAnswers` to resolve the accepted result,
hydrate its CAS body and validate exact run/set/question/option identities. Web
submits typed `answers` through `submitChatInput`, preserving the composer draft;
only runtime creates readable question/answer text (including explicit skips,
without JSON or runtime IDs). Office checks again under
the run reservation before appending queued answers. Stale/already-answered sets
are rejected; answer inputs cannot be edited as arbitrary text. A protocol result
with the `user` role does not count as a human answer when rendering question cards.

## Inspection

Settings → Diagnostics → Trajectory queries the same stream through disposable `ITrajectoryQuery`. Raw results use exclusive sequence cursors, newest-first pages, tokenized text search and filters for sequence, event type, run/turn/step, tool call, artifact, status and reconstructed `current`/`shadowed`/`log-only` visibility. Retained `ResponseStatus` may be shown as raw accepted-history/provider diagnostic metadata, but it is not the lifecycle/effect source for `RunViewState`. Snapshot-paged derived views correlate model replay, tools, artifact lineage, confirmation pauses, failures/retries and per-turn timing/usage; every row carries its complete source event sequences and ids. Event metadata and state operations are inline; model payloads and streaming-frame batches are fetched lazily by event id and shown as a bounded preview. Selected chat rows can be exported as a bounded ZIP with metadata-only default, optional credential-field redaction, or explicit full decrypted data/CAS; protection keys never enter it. CAS storage audits all retained chat/VBA references and exposes an explicitly confirmed orphan cleanup. The bridge never includes API keys, history secrets or authorization headers. See [trajectory-query.md](trajectory-query.md) and [trajectory-export.md](trajectory-export.md).

The composer’s model-context window reads this same stream through typed
`getModelContext` / `getModelContextPayload` bridge requests. Attempt lists are
metadata-only pages of 50; detailed exchange selection is bound to the exact request
event, chat, run and recorded transport RequestId. Absent correlation IDs never
join unrelated historical records. The selected body's complete CAS hash is verified
before a disposable `model-context` download lease is published. Local-original reads
resolve only the selected request's recorded provenance entry. Close/chat changes
cancel pending UI work and release leases. The legacy bounded Diagnostics preview
remains separate; full context downloads respect the shared 50 MiB transfer budget.

Незавершённые lifecycle/evaluation решения вынесены в
[backlog](stabilization/BACKLOG.md#deferred-product-decisions); этот документ
остаётся единственным владельцем текущего session/recovery contract.

## Format policy

`ChatSession.CurrentFormatVersion` remains 8. Formats 6 and 7 remain readable history;
neither can authorize a new run or pending confirmation. Normalization never
upgrades them. `MutationPolicy` belongs to session metadata and
`ConversationPolicy` pins the accepted run, including `AutoConfirmToolActions`
(absent means false). Settings changes cannot rewrite a pending run's approval
authority; restart and explicit continuation retain that snapshot.
`SessionEvent.CurrentSchemaVersion` remains 4: v8 changes the response and chat
stream format, not the event envelope. No historical bytes or CAS payloads are
rewritten. Full-history preflight requires format-8 accepted responses with
complete call origins, required typed references, explicit finish outcome with a
nonblank answer, and terminal results for accepted calls before model
preparation. A pending confirmation without valid v8 history and `KernelState`
cannot continue and must be cancelled or resubmitted in a new chat. Unsupported
event schemas and old snapshot files are refused rather than guessed or migrated.
Reset is explicit;
protocol failures never automatically delete user chats, CAS, settings or keys.
See [the current conversation contract](protocols/CONVERSATION_RESPONSE_V8.md)
and the historical [unified-agent cutover](conversation-protocol.md#unified-agent-audit-and-cutover-2026-10-13).

Finish `outcome` remains inside the accepted v8 response body. `RunViewState.ModelOutcome`
is its replayable model-assessment projection, not a second task verdict or source
of runtime health/effect counts. Earlier outcome-less finishes are refused by
preflight; no outcome is guessed, no source body is rewritten or removed.
Finish claims keep the existing `criterion/evidence/assessment` shape. A normally
returned opaque call remains `Unknown` and may support only an explicit
unverified/partial assessment; the cited call/terminal and effect health stay owned
by their existing canonical events. No extra claim-scope field or second evidence
store is added.

## Conversation input queue

`conversation.input.changed` is a typed, mandatory Agent-authority event written
through `IEventStore`. Its `ConversationInputEvent` records input identity,
operation-id correlation, expected-revision transitions, delivery mode, pending /
delivering / applied / removed status, original runtime document key, attachment CAS
references and queue pause state. Message text is an immutable CAS event payload;
attachment references remain in event metadata for reachability scanning.

Replay reconstructs the queue; UI caches and service snapshots are not durable
stores. Intake and run appends share the live session cursor and ChatStore's existing
persistence serialization. The inbox never concurrently edits the run's message list.
Only the run owner projects consumed user messages. A claim precedes delivery;
`applied` follows durable user-message persistence. After interruption, explicit
resume reconciles claimed IDs against persisted messages and never reruns an already
recorded input. Shared replay checks that the matching ordinary user message was
persisted before each `applied` transition. A later explicit `message.remove` from a
history edit or deletion may remove it from the current chat without invalidating
the original receipt; missing messages without that removal still fail. A colliding
non-user/duplicate ID is not delivery evidence. Office resume uses the
same check before resolving `delivering` and before writing `applied`. Restart
pauses retained input independently of the last saved pause flag. A newly submitted
idle input can run without resuming retained older work. Its applied receipt
authorizes only the run identified by the persisted local user message. Other
input transitions preserve that scope. A later stop or resume clears it. An empty
old pause is cleared in the new input's own durable intake event. Replay rejects
one operation ID assigned to multiple inputs or changes to an
input's immutable request fingerprint, run/question IDs or runtime target across
transitions; neither Office nor workspace may acknowledge that history as accepted.

Editing and rerunning in Office records the release of an empty queue's pause
before changing history. With retained input, an edit can start after explicit
queue resume or removal of the retained input.

An Office immediate steer is admitted through the shared Application inbox only
for the exact running kernel run. A steer while a tool confirmation is pending
also stores the exact pending ID. The inbox refuses a stale run/pending target;
an already accepted but unconsumed exact steer remains visible and cannot become
a new turn after that target ends. Only an explicit Queue input enters FIFO.
The inbox checks an exact steer operation ID and immutable fingerprint before
checking whether its run or pending confirmation is still live. An identical
retry therefore returns the original receipt after the target closes; a changed
request remains a conflict. Workspace no longer holds the inbox lock around its
own canonical receipt read or shared admission. The kernel input-close decision
uses the same locked inbox projection without re-entering its public lookup.
Office confirmation resumes the original kernel run ID, including when a steer
supersedes the pending tool; live progress uses that same ID. These checks use
the existing input event and kernel summary, without a second lifecycle store.
Missing CAS input bodies fail explicitly. Old event streams need no backfill;
absence of input events means an empty queue.

`ConversationInboxService.EndRun` owns the common terminal scheduling policy:
Completed permits later input even with historical failed/unknown attempts;
Failed/Cancelled pause it. Effect verification remains a kernel/tool responsibility.
This includes a Failed run with `repeated_finish_no_progress`; receiving a peer reply
does not clear that pause or retry the rejected finish automatically.
Completion never clears explicit Stop or a replay pause.
Optional assignments reuse `conversation.agents.changed` Prepared/Accepted and
the same input journal. Prepared records Assignment, a bounded AssignmentSummary,
or Resolution (Completed/Failed/Declined) plus ReplyTo. Destination input and the
applied ChatMessage carry typed Assignment/Resolution provenance. Original public
MessageId is the request ID; there is no new event type, Task store or backfill.
Legacy entries have Assignment=false and no Resolution. Source check+Prepared is
serialized under its existing Inbox lock, released before destination intake. A
prepared terminal report prevents another operation reporting on that assignment;
receipt uncertainty cannot cause replay/replacement. Accepted receipt and durable
destination input are separate local observations, never an invented transaction.
The assignment list derives from these facts (bounded output, currently full local
metadata read); it distinguishes queued/applied/removed input from reported outcome.
Result text remains in the input's existing immutable body, linked by MessageId,
ReplyTo and SenderRunId. No full result is duplicated into assignment metadata.
Run terminal state does not change assignment state. Reporting Completed does not
prove an external effect; the existing tool terminal/read-back evidence still owns
that distinction. PendingToolWait.Condition persists the optional Completion flag
alongside RequestIds/All/absolute DeadlineUtc; the same kernel continuation applies.
Changed tool bindings require fresh admission; old suspended admissions are not
silently migrated or replayed.

Kernel boundaries and `agents.wait` use transient wake signals and ready input
IDs in this same Inbox projection. They select the leading queued agent inputs without
skipping human FIFO; the existing run input channel claims, persists and applies each
message before the next model step. No delivery mode/provenance is rewritten and no
second durable queue is created. Cancellation/restart cannot replay an unresolved
delivery or recreate the wait automatically. Ready messages retain individual sender
identity and arrive in the existing run after the current model request/tool call,
before the next dispatch. Peer input never cancels an in-flight call. Undispatched
accepted calls receive terminal NotDispatched facts. Each wait has its own timeout;
there is no separate cumulative waiting quota. Office queued binding uses the existing
exact runtime-session guard; a stale path after Save As cannot override that identity.
A closed/reopened document at the same path is still a different runtime session.

Application `ConversationInboxService` owns persisted-delivery reconciliation for
both consumers and updates its live projection with the same appended event. Before
recovery it incorporates newer canonical input events into an already loaded
projection. Workspace activation/explicit resume keeps a missing user message in
`delivering`; Office explicit inbox resume returns that missing input to `pending`.
Neither path replays a run or a tool.
Office pending snapshots and Workspace pending-steer snapshots use the same
Application undelivered-input selector. A claimed input with a persisted user
message is absent from both pending lists even before its `applied` event is
recorded; the receipt remains unconfirmed until that event exists. Workspace
inspection reads canonical input events without reconciling or replaying them,
and loads text bodies only for visible pending inputs.

### Application input receipts and event reconnect

Core `ConversationInputJournal` owns the existing input event/CAS serialization,
request fingerprinting and conflict validation for Office and the workspace
application service. Queue scheduling stays with its application owner. Inputs
retain `RequestFingerprint` and optional `AcceptedRunId` / answer-run/set metadata
in that same event; no store or event type is added.
`OperationId` is the caller's request ID (or a runtime-generated ID when omitted).
The accepted revision precedes user-message persistence and kernel invocation;
the `applied` revision follows durable persistence of that message with the input
ID. Input metadata never enters model context.
Application inbox projects the first accepted event and latest input through one
identity/fingerprint check for Office and Workspace. Office's live owner reads its
cached projection; cross-process Workspace reconnect reads the canonical journal.
Both lookup paths are read-only and never infer delivery from a bridge reply.
Admission also rejects reusing one input ID under a different operation ID; a
matching request fingerprint alone cannot turn that collision into a duplicate.

`SubmitInputAsync` returns the original accepted identity for the same session,
request ID and submitted intent. The fingerprint includes text/typed answers,
supplied mode/thinking and acceptance criteria; endpoint/model configuration is
not reapplied on a duplicate. Reusing an ID for different input fails with
`request_id_conflict`. Receipt lookup precedes model availability and the run
lease, with another lookup inside the lease before acceptance. A duplicate does
not append events, start/reconcile a run, re-grade acceptance or replay tools.
Caller-supplied IDs require a pre-existing session.

The shared workspace draft owner retains an unacknowledged input's request ID
across project/plugin navigation and WebView recreation. Retrying the same
text/mode/thinking uses that identity, including when acceptance succeeded but
the bridge reply was lost. Office inbox retries retain their operation ID too.
Both UI send paths await a protected draft save before dispatch. Acknowledgement
removes only the matching pending input; draft clearing separately checks its
version. `PendingChatInput.MatchesDraftVersion` records that relation in the same
protected draft snapshot. Rehydration uses the saved relation, never text equality,
to bind the receipt to the restored version. A missing/false relation preserves
the text, including a newer identical draft. Receipt acknowledgement and clearing
are saved together; an edit receipt does not erase the base composer draft.
Both Web consumers now use `RNAssistantConversationInput` for this flush/dispatch/
receipt gate. Office requires the response chat ID and accepted input operation ID,
durable revision/status and, for steer, the exact run ID; a successful bridge reply
alone cannot clear its draft. Workspace requires the exact session/request and
durable input cursor/sequence: ordinary input waits for `DeliveryRecorded`, while
exact-run steer may acknowledge its persisted admission before delivery.
Workspace typed question answers use the same submit/receipt path as text input;
the question card closes only after a matching durable receipt. Its retry keeps
the question form's request ID. A response for another project/session is rejected
before it can replace the selected chat snapshot.
The separate CurrentUser-DPAPI file stores unsent input and staged
resource IDs, not chat events, resource bodies or a second durable input journal.
Abrupt-close timing and Windows DPAPI/WebView2 behavior still require target-host
evidence.

Workspace delivery publishes separate `InputAccepted` (journal admission) and
`InputApplied` (user message and applied transition persisted) receipt snapshots.
The typed WebView progress payload carries `inputReceipt` under the original
transport request ID; `submitProjectChat` also returns that receipt, including
duplicate submissions. A successful transport response alone does not acknowledge
the input. The request-scoped UI callback clears only the matching draft version
after the matching receipt is confirmed, without waiting for model completion. Repeated
receipts cannot clear a later draft; background receipts never alter the Office
composer. Missing/mismatched/unconfirmed receipts retain the draft and request ID.
On open/navigation and recovery reconciliation, `getProjectChat.receiptRequestId`
asks for the one unresolved input. The typed `inputReceipt` is read from the
existing input journal through the session's exact event revision. A read-only
observer never combines a newer `Applied` event with an older message snapshot;
the next refreshed snapshot observes the later transition. The lookup loads no
drafts or bodies, calls no model and does not reconcile or replay input. Unknown
IDs omit the receipt; admission without a persisted applied transition remains
`DeliveryRecorded=false`. This query observes identity; submit still validates
the full request fingerprint. An exact delivered receipt also settles a matching
outstanding submit in the UI and removes its transport timer, even if progress
already cleared the draft but the reply was lost. It does not cancel the run.
No automatic resubmit occurs. Background receipts never replace the selected
chat or Office draft; resolved inputs are no longer queried.
`submitProjectChat` returns that receipt and a canonical snapshot after input
delivery and the first persisted kernel checkpoint, without awaiting the model.
Application `ConversationApplicationService` tracks the worker and its admission,
receipt, completion and cancellation lifetime for Workspace and Office. Workspace
still owns its exact session/runtime-use leases and domain preparation until execution
ends. Its terminal `SubmitInputAsync`
API (used by CLI) awaits the same worker with caller cancellation still attached.
UI request cancellation applies before durable admission;
after admission, losing/cancelling the bridge request cannot cancel the run.
For UI input, an occupied exact run lease returns typed `project_chat_busy`
without waiting or writing an input. CLI `SubmitInputAsync` retains cancellable
lease waiting; an already accepted operation ID is looked up before either path
tries to acquire the lease.
Explicit `cancelProjectChat` still addresses the exact run/cursor. Progress is an
observer: a closed or throwing bridge cannot abort execution. The UI follows the
canonical snapshot/progress independently of the completed submit request.
After each persisted kernel fact, the Workspace bridge forwards an exact
workspace/session/run/cursor change notice. It carries no inferred lifecycle:
the UI reads the canonical snapshot once and the kernel projection decides whether
the run is still active. Model preview remains a separate leaf update. A locally
observed run no longer loads its full chat every 1.2 seconds; an opened
run without a connected push source is reconciled every 10 seconds, and a
silent/lost source is checked after 30 seconds without push. An idle chat has no
observer timer. A recreated pane can therefore recover terminal state without
resubmitting input or relying on the old bridge request.
The selected idle chat keeps its address for saved change notices without starting
a timer. Smart title generation runs after terminal; its committed title publishes
the same scoped cursor notice, which refreshes that chat and its catalog. The old
two-second full-chat title watcher is removed. A manually renamed or deselected
chat cannot receive an obsolete generated title in the visible projection.

Application shutdown refuses new workers, cancels existing workers and awaits
their drain before releasing plugin results; the pane's drain includes this owner.
Exceptions are observed, while outcomes and recovery remain in the canonical
kernel/event path. No second run store or tool replay is introduced.

The same Application owner selects and drains Office FIFO input from the shared
inbox. Its Office port reloads the bound document, validates its runtime key and
prepares a new turn or exact pending confirmation; it does not select the next
input. Workspace submit and confirmation share one tracked operation that starts queued
input after the direct run releases its session lease. New turns, confirmations
and explicit continuations use the same scope for the input channel, active run
and control listener. The listener closes before the active run is released. Workspace
FIFO admission and the common Web conversation controller remain separate work.

Office bridge confirmations now enter the same tracked Application owner. Its queue port,
already inside that worker, calls the exact owned continuation directly instead of nesting
a second worker. Bridge caller cancellation and application shutdown therefore share the
Workspace continuation lifecycle.

Direct Office message edits use the same tracked owner for their history rewrite and
following model turn. The public bridge method delegates to `ExecuteAsync`; there is no
separate controller lifecycle for this continuation.

Approval continuation (`resolveProjectChat`) uses the same tracked Application
owner. It returns a canonical snapshot after the kernel's first persisted resume
checkpoint consumes the exact pending confirmation, before waiting for dispatch
and the next model response. The run store signals admission immediately after
that commit, independently of progress delivery. The UI admission path refuses an occupied session
lease without waiting; under the acquired lease it reloads and validates the
pending ID and accepted run configuration. A duplicate cannot dispatch the call
again, including after restart; it gets a busy/stale error rather than an invented
success receipt. Rejection also uses this owner and records kernel cancellation
without tool/model dispatch. Bridge cancellation before admission is respected;
after admission, only run Stop/application shutdown cancels UI-owned continuation.
Terminal `ResolvePendingAsync` (CLI) awaits the same worker and retains caller
cancellation. Queue/steer remains separate work. Project-chat abandoned-run
recovery is described above.

Office `submitChatInput` requires an operation ID and uses the same conflict check.
Its fingerprint covers text or typed answers, draft IDs, delivery mode and exact
steer run/pending target. Lookup
precedes draft loading, so a retry works after drafts were consumed; a matching
receipt never restarts the worker. Queue edits preserve the original fingerprint.
Receipts without a fingerprint are explicitly unavailable for retry. `sendChat`
and its controller/browser path are removed; UI and MockDemo use this inbox route.

Office `getChatInbox` accepts up to 128 `receiptOperationIds`. Its typed `receipts`
contain only the known input's ID, operation ID, revision and status, including
Applied/Removed, from the existing replayed input projection. Unknown IDs produce
no receipt. Queue updates return a receipt for the changed operation. Regular
snapshots still contain only pending items; terminal history is not copied into
every poll or a second store.

Web reconciles snapshots, submit acknowledgements and receipts through one
per-input revision check. Removed drops its echo; Applied retains it until the
exact message ID arrives in history. A terminal revision survives only while an
outstanding submission can acknowledge an older state. Polls prioritize unresolved
echoes and fetch history for explicit Applied receipts or run/epoch transitions,
not mere queue edits/removals. Absence from the queue is never proof of delivery.
After a successful submit acknowledgement, a deliberate identical send gets a new
operation ID. An acknowledged pending echo is never selected by text fingerprint
as a transport retry; unconfirmed submissions retain their idempotency key.

Receipt `DeliveryRecorded` means the `applied` event was persisted, not that a run
completed or a tool had an effect. It may advance from false to true. A receipt
survives an interrupted process or a crash before delivery; false leaves delivery
unconfirmed and never authorizes automatic resubmission. Explicit workspace
`resume` checks a `delivering` input against its exact persisted user message and
records the missing `applied` transition once, without restarting the run. If the
message is absent, the receipt stays unconfirmed; inspect state and submit new
input explicitly. Duplicate lookup remains read-only. These receipts are rebuilt
from canonical events, including after deletion of the disposable SQLite projection.

`ReadState` returns the canonical conversation snapshot's opaque `Cursor`, binding
session ID, event sequence and hash. Resource availability hints are checked by
their own authority owners; this is not an atomic snapshot of all workspace files.
`ConversationEventFeed` reads the same stream through `IEventStore.OpenReader`;
the selected backend owns canonical hash/sequence and locator validation, returning
typed notices without exposing its replay format to the common feed.
`ReadEvents(after, through?, limit)` returns 1–100 event notices per nonempty page,
with `HighWater`, exclusive `NextCursor` and `HasMore`. Pin subsequent pages to the
returned `HighWater` using `through`; later appends cannot change that prefix.
Notices carry event/correlation metadata and operation kinds, never event bodies,
CAS payloads or a second replay protocol. Consumers refresh state as needed.

Malformed/cross-session cursors, missing or replaced positions and unavailable or
corrupt canonical records produce explicit `ResyncRequired` with a typed reason. Obtain
a fresh snapshot (or resolve unavailable history explicitly); no mutation is
repeated. Kernel invocation counters remain private and are not transport cursors.
`SubscribeEventsAsync` and CLI `events --follow` deliver those same bounded pages,
starting strictly after the supplied snapshot cursor. Pages drain to a pinned
high-water before following later appends. Delivery is awaited (no unbounded queue);
polling at 250 ms and callbacks hold no persistence/run lease. The first page is
also delivered when empty; subsequent empty polls are suppressed. Cancellation or
optional CLI `--timeout-seconds` ends only the subscriber. Resync delivers one final
notification and stops, without model calls, reconciliation or lifecycle writes.

Readers retain only their address/boundaries and at most the requested page.
The retiring ChatStore reader still validates a cold/changed prefix by streaming;
unchanged pages reuse checked offsets, and incomplete tails require resync. Native
journal reads use the existing chat-write index and shared catch-up/repair owner.
Its existing recovery handles only unaccepted incomplete suffixes; complete corrupt
frames fail closed. Cursor validation and page projection do not hydrate CAS.
Workspace's initial scope check reads metadata rather than the full transcript.
Legacy changed-file validation remains O(history); native index rebuild is also
separate from the bounded indexed-page cost. No additional event store/index exists.
Office UI subscription adoption and bounded resource body transport remain open.

### Interactive workspace CLI presentation

The CLI run/answer/approval/continuation surface renders short progress messages,
file effects and verification summaries. Terminal stdin and stdout enable prompts;
`--no-interactive` disables them, `--interactive` requires both terminals and
conflicts with `--jsonl`. Redirected input and JSONL never wait for answers: the
existing `needs_input`/approval status and exit 3 remain. Machine progress/results
retain their existing fields and add the typed `activity`/`presentation` metadata.

Workspace assesses requested acceptance criteria when the kernel publishes a
non-running summary. The same run checkpoint stores the assessment and its counters.
After a restart, `inspect` reports that assessment from the journal.

`WorkspaceRunPresentation`, also returned by `ReadState`, is rebuilt from accepted
call/result facts for the latest run and its typed-question lineage. File paths
come from the accepted arguments matched by run, call and tool. Live inline calls
use the v8 envelope. Journal calls use their exact argument payload. Patch rows
use the per-target results. The presentation contains
the latest 32 file operations with explicit incompleteness and bounded path excerpts
(1024 characters), never source bodies or a filesystem scan. Verified changes and
unknown possible effects remain distinct; failed/no-effect and verified-no-change
calls do not claim a changed file. These facts record effects when executed, not
the present contents of each path. Assistant narrative and task-list statuses
cannot populate this projection. There is no new store or event type.

The latest browser observation is read through its exact saved verification
resource, matched to the accepted session/run/call. It carries a typed status,
snapshot/record identity and counts. Unavailable evidence is explicit. A passed
snapshot never overrides current-file acceptance; missing task criteria are shown
as not requested. Human excerpts strip terminal control/format characters and mark
truncation. Canonical messages, effects, resource references and model requests
remain unchanged.

Terminal answers use runtime question/option IDs with the existing typed answer
validation and `SubmitInputAsync`. Recommended choices have no implicit default.
Approval requires explicit `yes`; `no` uses `ResolvePendingAsync` without dispatch,
and Enter leaves approval pending. Esc/Ctrl+D leaves a question pending. Ctrl+C
returns 130. User waits happen only after the application call releases its run
lease. `resume` can present these same pending questions/approvals after restart;
it does not automatically execute interrupted work. Every submitted answer or
decision is revalidated by the application owner. No tool replay or new agent loop
is introduced. Automatic approval is a separate explicit per-run opt-in (see
[the approval contract](conversation-protocol.md#automatic-action-approval));
pending decisions retain their original policy. Windows terminal behavior remains
unqualified by the Mac PTY tests.

## Typed model references — 2026-10-30

`ToolCallReference` (T) is allocated in accepted-call commits; `EvidenceReference`
(E) only in eligible terminal execution commits. Trusted eligibility is captured in
`ExecutionProgress`; pending confirmation cannot issue E. `ToolCallReferenceSequence`
and `EvidenceReferenceSequence` are independent replay-derived high waters. JSON and
SQLite share reducers; removal, compaction and forks preserve counters and bindings.
SQLite projection version 5 rebuilds only derived state. Resource allocation is unchanged.

New format-8 chats persist `ReferenceContractVersion=4`. Earlier/missing revisions
remain read-only; incompatible continuations are not hydrated/recovered and no write
or implicit upgrade is permitted. Canonical IDs, events/CAS and old raw bodies remain
untouched. Revision 4 keeps T internal and pairs model-facing JSON batches by
`call_index`; see [reference revision 4](protocols/CONVERSATION_RESPONSE_V8.md#typed-references-revision-4).
Windows/Office/WebView2 qualification remains open.
