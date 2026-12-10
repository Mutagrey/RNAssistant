# VBA mutation journal

The Office document remains authoritative for current live VBA. RNAssistant keeps one separate, document-scoped append-only journal for recovery evidence and rollback snapshots; chat replay, fork, edit, undo, and deletion never replay external VBA effects.

## Durable layout

- `%AppData%/RNAssistant/vba-journals/<document-hash>/mutations.events.jsonl` is the canonical journal.
- VBA source bodies are immutable `text/x-vba` blobs in the shared SHA-256 `chat-blobs` CAS. Journal events contain only hash, byte length, content type, encryption metadata, and key id.
- The backup list is a projection of `backup.created` and retained `before` sides of module/package preparations. There are no mutable backup JSON files or inline source copies.
- Each event has a contiguous sequence, previous hash, and SHA-256 or optional HMAC-SHA256 integrity chain. Only a syntactically incomplete unterminated final JSONL row is removed before the next append, preserving the validated prefix bytes; a valid unterminated row remains readable and needs only a newline before appending. A complete invalid row is retained and rejected even without a final newline. Corruption elsewhere fails closed.
- When the same live Office document receives a new stable key after first save or Save As, the journal moves to the new canonical path and appends `document.identity.changed`. Earlier events and hashes are not rewritten; an interrupted preparation remains recoverable under the live identity.

History protection applies to the VBA journal and its CAS bodies exactly as it does to chat history. HMAC and authenticated encryption are independent and disabled by default. The key comes from the DPAPI-protected API key or a separate DPAPI-protected custom secret; no secret is written to settings, events, or blobs.

## Text representations

Pure VBA text rules live in `Core.Tools.VbaTextCanonicalizer`. Shared `TextPatch` /
`TextEditPlan` resolve original-snapshot line hunks; `core.replace` uses the shared
literal/regex planner after an exact search receipt. Both pass the complete candidate
to `VbaMutationService.WriteWholeModule`, preserving guard, journal-before-COM and
full read-back. The private `VbaPatchEngine`, JSON operation reader, patch DTOs and
patch-specific mutation service/guards are removed. `vba.module.patch` is explicitly
retired, including accepted-history validation; no fallback alias is callable.

Phase 6B placed deterministic name fallback and typed project/module payload
validation in `Office.Vba.VbaReader`. Since 11T9A the reader consumes
`IVbaHostBackend` snapshots directly; the former internal list/module commands and
legacy result conversion no longer exist in production. Callers retain the
HostRuntime gate and mutation/journal ownership. A malformed successful read is
rejected and never converted into live or durable evidence; this does not change
CAS bytes, journal events, reconciliation or COM.

## Editor source reads

Module source in the VBA editor is read through `VbaEditorResourceService` →
`ResourceGatewayService` → the existing bound `VbaResourceProvider`. Shared transfer
capacity is reserved before capture. The provider keeps its complete source snapshot
in the existing CAS before the shared authority publishes the exact revision; later
source pages and the editor download do not recapture live VBA. A fresh unpinned
read still observes external changes. Retaining a whole source does not turn a
delivered partial page into a complete model observation, and an editor read does
not grant model mutation authority.

`getVbaModule` accepts an explicit chat and module name and returns typed metadata,
the exact `ResourceRef`, normalized `codeSha256` write guard and a disposable shared
download capability. The former `ReadVbaModuleForEditor` direct source read,
controller `DataJson` parsing and inline bridge body are removed. Project inventory
remains metadata-only under its existing bound read owner.

The former 1,000,000-character / 4,000,000-byte editor ceiling is removed.
Transfer reserves a bounded chunk; the complete local snapshot remains in CAS. A complete empty module is valid. Truncated, missing,
corrupt or mismatched source never enables editing. The UI verifies the exact raw
byte SHA-256 and complete decoded extent; CRLF, Unicode and final line terminators
are preserved. Raw payload SHA-256 is not the normalized VBA write guard. Saving
requires the module to exist and match that guard before dispatch. A changed or
deleted module returns `stale_vba_module`. Only an explicit editor create request
can create a missing module.

Selection/project/chat change, bridge loss and page close cancel reads; late metadata
and completed/failed reads release the owner-scoped lease. At most two captures may
remain pending during cancellation, without an unbounded queue. No second resource
store, publication path or inline fallback is introduced. Actual controller/STA/COM
and WebView2 editor read/save/cancel qualification remains an open Windows gate.

## Editor source uploads

Editor save/create sends source through the existing shared upload route, not an
inline `code` field. `beginVbaModuleUpload` reserves a chunk and a staging stream for the explicit
chat and `vba-editor` consumer; `saveVbaModule`/`createVbaModule` carry that single-use
capability, raw source SHA-256, module metadata and (for save) the mandatory normalized
editor read guard. Attachment ingestion cannot consume or close a VBA upload, and
VBA cannot consume an attachment upload. Both use one sequential browser uploader,
the same 256 KiB POST chunks, four-upload cap, shared transfer quota and expiry.

`VbaEditorResourceService` consumes complete UTF-8/hash-verified source once, before
the existing `ExecuteManual` → typed VBA mutation owner prepares, dispatches and
verifies the write. Empty and large complete sources are valid; staged transport
does not impose an additional source-size ceiling. Uploads do not create attachments, publish VBA revisions or grant
model observations. CAS preimages/intended state, write guards, CodeOnly UserForms
and authority publication stay with the existing mutation/journal owners.

The addressed chat is reserved only for opening or final consumption/write, not
while the UI transfers bytes. Duplicate UI writes are rejected without queuing.
Edit/selection/project/chat change, bridge loss and page close cancel pending work;
late capabilities close, and late write/refresh responses cannot mark newer edits
saved or replace their text. An uncertain write is never automatically repeated.
Controller/STA/COM and WebView2 save/create/cancel still require Windows qualification.

## Mutation ownership

Phase 6C moves the complete `core.patch` workflow and shared module
prepare/dispatch/terminal orchestration to `Office.Vba.VbaMutationService`.
`Office.Vba.VbaVerifier` owns module write/delete read-back and before/intended
assessment. Phase 6D replaces the temporary command/result seam with typed
document/read/backend/journal ports and `Ok/Error/Unknown`; rollback is never
inferred from prose. Phases 6E–6G move whole-module write, delete and restore
guards, dispatch and verification into that same owner. Restore uses a dedicated
guard that binds the exact backup id/module/type/loaded-source hash together with
the current target existence/source hash before confirmation; changing either
side blocks the action before preparation/dispatch. Phase 6J moves rename guard,
two-identity preparation, typed backend action, read-back and recovery into the same
`Office.Vba.VbaMutationService`. 11T9A replaced the old document/read/backend
compatibility adapters with a narrow host backend bound to the exact retained
Excel/Word/PowerPoint session; module/package/macro calls no longer construct
`ToolCommand`, serialize backend payloads or receive legacy `ToolResult` from the
host. Since 11T9B `VbaToolHandler` owns the exact native public binding. Preparation
stores the resolved target and guard as bounded opaque ToolRuntime pending state;
it does not mutate accepted arguments or use `RuntimeGuardJson`, and confirmed
execution never re-prepares. `VbaToolExecutor` retains only native argument/state
mapping plus custom package/manual/reconciliation UI projections. Package journal/
read-back/reconciliation belongs to `Office.Vba.VbaPackageService`; CAS bytes and
durable event formats remain unchanged.

Public VBA source operations now use the same `core.write/patch/replace` and
`resources.move/copy/delete/restore` contracts as other text owners; see
[Text mutations](text-mutations.md). `target` is a semantic resource such as
`VBA module: Module1`, and `destination` selects another component in the same
project. `core.write` is an implicit upsert: runtime pins existence and current
source before confirmation. `resourceType` is a creation hint, never a type change.
The accepted public call/policy is immutable; private owner commands preserve the
existing VBA journal, guard and read-back workflow.

Restore selects a discovered backup target or the latest backup of an existing
module. The exact backup and prepared guard stay runtime-owned. To restore a deleted
component, discover its retained backup and use that target. UserForms remain CodeOnly.

| Representation | Purpose / existing transformation |
|---|---|
| Transport / raw CAS bytes | Exact stored source bytes; CAS SHA-256 is not a normalized text hash |
| Live canonical text | `NormalizeLiveCode` / `LiveCodeSha256`: normalize real CRLF/CR to LF, remove one terminal newline; preserve other whitespace, blank lines and ownership comments |
| Package canonical text | `NormalizePackageCode` / `PackageCodeSha256`: additionally strip recognized export headers and RNAssistant ownership markers, trim outer whitespace |
| VBE-comparable fingerprint | `NormalizeVbeComparableCode` / `VbeComparableCodeSha256`: existing token-based comparison; quoted strings/bracketed names and apostrophe/Rem comment text remain significant; not replacement source |
| Package-comparable fingerprint | `PackageComparableCodeSha256`: package normalization followed by VBE-comparable normalization |

The public `core.patch` accepts only `targets[] → edits[] → old, new,
anchors_before?, anchors_after?`. See [Text mutations](text-mutations.md) for
literal EOL, insertion/deletion and package outcomes. `old` is a nonempty observed
substring; insertion replaces an existing fragment with itself plus added text.
Ordered full-line anchors may be distant or repeated; they never imply procedure
scopes. All edits address one original source; ambiguity/overlap rejects preparation.
Exact matching wins. Full-line VBA canonical matching tolerates identifier case and
token spacing while preserving quoted strings, bracketed names and comments;
substrings and EOL stay exact. Snapshot revision/hash checks remain strict.
Normalized fingerprints never become replacement source. Delivered module-line
excerpts must also remain Current in the existing resource authority: equal excerpt
bytes do not authorize a patch after the module revision changes.

Whole overwrite needs complete delivered source; patch can use relevant delivered
excerpts if every changed fragment and anchor is inside their coverage. Internal reads do not
grant model observation. Every target prepares before any write, then every target
is checked again immediately before execution. An earlier module write may alter
later modules: stop and report partial effects, never replay or roll back the batch.
The existing per-target journals and read-back publications remain authoritative.

Internal mutation snapshots have no configured character ceiling. The complete
candidate is assembled in memory, validated and journaled before COM. `ReplaceCode`
rewrites the entire existing CodeModule (DeleteLines then InsertLines); the old
`TextLineEdits` bottom-up path is removed. Full-module read-back decides the outcome.
A possible partial effect without verified read-back is unknown. UserForms stay
CodeOnly. This requires real Windows/VBE qualification, including normalization
across modules and failure between the two COM operations; host-neutral tests do
not qualify Office. Model read windows remain separately bounded.

A whole-write conflict returns complete current source up to 16,384 characters
and a changed-span diff in typed recovery. This diagnostic text is not a published
resource-read observation. Whole-source conflicts for an existing module declare `RefreshRequired`
with `readScope=whole`, even when that diagnostic body is complete. A successful
complete read of the named module releases the previous failed call; the model
can explicitly retry the reconciled arguments under normal guards. Classifying
this as `Replan` would leave the identical call blocked after the requested read.
Larger/truncated sources return only the semantic target and refresh requirement;
no stitched head/tail body or synthetic
diff is inserted into the mandatory error result. Such a body can itself exhaust
the request budget and is not an exact resource view. Complete current after-state delivered by runtime, including a
body restored after compaction, can authorize the next replacement. A successful
historical read whose body was omitted by the context budget cannot.
`vba_snapshot_refresh_required` reports this missing/stale model observation; it
does not establish an Office access denial. If the whole source does not fit,
`core.read` with `representation=source`, `startLine` and `lineCount`
provides an exact excerpt for `core.patch`. Do not repeat an unchanged
whole-read/write loop, invent a cursor, or create another module to bypass the
guard. Excerpts never authorize a whole-source replacement.

Related edits from one snapshot should remain one hunk array against the original source when that
is the natural single mutation. Each model mutation is a singleton call followed
by its result; unknown effects remain cumulative run evidence.

Accepted model calls retain the resource evidence from the input snapshot that
produced that exact call. VBA observation guards use that retained evidence against
current authority, not all later tool results in the chat. A same-response sequence
`core.patch → core.read → core.write` cannot use the sibling read to authorize
whole source already authored before that read completed. The stale write returns
`vba_snapshot_refresh_required` before VBA journal preparation or dispatch; a new
model response can use the delivered current source. Manual/editor writes retain
their existing observation/explicit-hash guards. Each write's read-back proves its
own intended source at that time, not preservation of all earlier user requirements
after a subsequent, newly authorized whole-source replacement.

Live-source validation also rejects export-only headers, unclosed string literals,
C/JSON-style backslash quote escaping, common C-style operators/braces and
unbalanced conditional-compilation blocks. JSON `\"` remains valid transport
escaping; rejection applies only when a literal backslash reaches live VBA source
before an opening quote. Existing hidden/control, joined-terminator and duplicate
procedure/property checks remain fail-closed before journal preparation or COM.

## Transaction protocol

The native handler prepares and persists an exact live guard before confirmation,
then consumes that same opaque state after confirmation. After guard revalidation,
but before COM dispatch, every public `write`, `patch`, `delete`, and `restore`
persists `mutation.prepared` with:

- stable and runtime document identity, module/type, and existence;
- live-text and VBE-comparable before/intended hashes plus exact-byte CAS references;
- rollback backup id when a before state exists;
- chat/session, run, turn, step, and tool-call correlation.

An exact patch whose resolved hunks produce the current source is already satisfied, not a mutation: its execution returns success and writes neither a backup nor journal events.

After the Office operation and read-back, one `mutation.terminal` records:

- `committed` — verified intended state;
- `not_applied` — verified before state;
- `rolled_back` — a structured backend disposition explicitly reports rollback and live state matches before; message text is never classification evidence;
- `failed` — reserved for a definite terminal failure without an uncertain external effect;
- `unknown` — live state is unreadable or matches neither side.

Host replacement failure preserves structured stage, exception type/HRESULT, root
cause and rollback disposition. A verified restoration/removal is a definite error
(`vba_module_replace_failed`); inability to verify rollback is
`vba_module_replace_rollback_failed` with unknown effect. Generic
`vba_access_error` no longer hides this replacement distinction.
Creation follows the same rule: verified removal reports
`vba_module_create_failed`; failed or unidentifiable cleanup reports an unknown
effect. The host passes verified rollback as a typed disposition to the journal;
diagnostic text and JSON labels do not classify it.
If an unidentifiable create reports unknown and the requested module is absent,
the journal still records unknown: that target read-back cannot rule out a new
component under another name.

Excel, Word and PowerPoint macro dispatch qualifies the requested
module/procedure with the exact bound document name before `Application.Run`.
An incoming document qualifier is replaced rather than trusted, preventing an
active or same-named external document from receiving the call.

The typed domain outcome is only `ok`, `error`, or `unknown`. Verified intended state maps to `ok`; verified before/not-applied maps to a definite `error`; unreadable or divergent state maps to non-retryable `unknown`. Existing live components must match the recorded component type as well as the applicable source hash: a create race that leaves identical source under another type is `unknown`, not committed. Delete `ok` requires verified absence after the compare-and-swap backend action; backend success while the component remains is not success. Source read-back verifies the requested text/type state, not VBA compilation or runtime behavior.

For single-module writes/restores/deletes, a committed outcome separately carries
typed `Changed` evidence from before/actual existence and `LiveCodeSha256` comparison.
VBE-comparable verification may succeed while VBE has restored the original casing;
that result is `ok` with `changed: false` and `VerifiedNoChange`, even after dispatch.
It does not advance the resource revision or reset the kernel's no-progress guard.
The terminal remains committed because the requested VBE-equivalent state was
verified. Rename certifies an identity change through its two-component read-back.
An unclassified dispatched success cannot become `VerifiedChange` in the handler.
Exact pre-write guards, literal/comment-sensitive comparable hashes and unknown
effect handling remain separate from this effect classification.

Durable/manual domain results retain `mutationId`, `rollbackBackupId`, hashes and bounded actual-effect evidence, but never infer the internal journal status from prose. The model projection removes those runtime identities, including hash/ID literals inside nested exception messages, and keeps only semantic domain evidence. The UI may display the full durable diagnostic. If terminal persistence fails after inspection, the durable result is non-retryable `unknown` with `terminalRecorded=false`; the prepared record stays open for later read-only reconciliation and the mutation is not replayed merely to write a terminal. Restore is not a special side channel: its typed service reloads and validates the exact guard-bound CAS backup, rechecks current target state/type, journals current source as the new before/rollback state, performs one create-or-replace action, verifies source/type, and appends its own terminal event. Backup substitution, missing guard evidence, stale target, and incompatible existing component type fail before journal/dispatch.

Package install/remove writes one `package.mutation.prepared` before COM dispatch. It contains package identity, session/persistent scope, exact required ownership marker and every component's before/intended existence, type, normalized and VBE-comparable package source hashes, explicit before-marker presence/evidence, and CAS reference. Session records additionally carry one `LifecycleId` shared by install and cleanup. The comparable hash excludes import headers and RNAssistant ownership markers, while verification separately requires the recorded marker state. Install passes the prepared existence/type/comparable-source/marker guard to the shared backend and rejects post-prepare drift before its first component mutation. Persistent operations retain component backup ids; temporary session injection keeps recovery references without exposing long-lived rollback backups. One `package.mutation.terminal` records the overall status plus every component's actual existence/type/hashes and whether it matches before and/or intended state. Mixed, marker-divergent or unreadable component state is `unknown`, never partial success. Package orchestration belongs to the typed package service. Rename deliberately keeps this existing two-component durable wire through a narrow `IVbaRenameJournal` adapter over the same store, while its domain API and owner are rename-specific; no second journal, generic transaction layer or dual-write exists. Common results omit internal journal status and never infer rollback from exception/result prose.

Rename guard preparation resolves and binds the exact source/destination names,
source live hash, source component type and code-only UserForm state before
confirmation. Execution re-reads both identities, persists the two-name preparation,
and passes source hash/type CAS evidence to the host backend before one rename
dispatch. `ok` requires old-name absence plus new-name source/type match and a durable
terminal. Complete before state is a definite error; both names present, both absent,
divergent type/source or unreadable state is non-retryable `unknown`. Terminal loss
leaves the preparation open; the next safe access only classifies complete-before,
complete-intended or mixed state and never repeats rename.

R41 is fixed host-neutral in 6I. A completed session install and later cleanup are
correlated by durable lifecycle id, and probe combines live ownership/source/type
with all lifecycle records. A missing or unknown cleanup remains visible even after
the marker is stripped: macro execution and persistent overwrite are blocked.
Read-only reconciliation remains the only automatic recovery action. Exact cleanup
requires a new policy-authorized operation and fresh prepared record; no recovery
replay/remove/overwrite or macro run is synthesized.

Phase 1B observes the existing journalled module/rename/package wrappers through
metadata-only `domain.effect.prepared/dispatched/verified` events in the chat stream.
They carry the real mutation id, call/step, observed runtime document id and
`JournalRunId` (which may precede the confirmation execution run). `verified` records
the existing assessment, including `unknown`, before terminal journal persistence;
it is not a success assertion. Optional trace failures never alter journal or tool
outcomes. Read-back, guards, recovery and the journal format are unchanged. See
[causal trace semantics](stabilization/PHASE_1B_CAUSAL_TRACE.md).

## Native authority intent — 2026-11-16

The production resource observer derives module mutation impacts from the existing
`VbaNativePreparedState`, with matching version, operation and accepted-argument
hash. This matters when `resources.restore` names a semantic backup: the prepared
owner has resolved its live component, while the original public arguments may
contain no `moduleName`. The module is the exact mutation target; an Unknown project
container left by an earlier verified delete is not substituted for it. Rename
retains both prepared source and destination names.

This adds no backup-selection path, restore replay or project-health upgrade.
Existing guard-bound backup bytes, current target/type checks, one dispatch and
read-back remain mandatory. Native conversation/resource receipts bind that result
to the accepted call and survive index rebuild. A separate explicit restore after a
verified delete is covered by the production-composition integration fixture; real
Office/VBE qualification remains open.

## Recovery

On the next safe VBA access for the active document, runtime finds module and package preparations without a terminal record and compares live state with recorded before/intended hashes, types and required package ownership marker. It appends `committed`, `not_applied`, or `unknown`. Package reconciliation assesses the complete set and retains mixed per-component evidence. Recovery never retries a write, creates/deletes a component, runs a macro, or restores a backup automatically. A completed session install without a committed correlated cleanup remains `session_cleanup_required`/`recovery_required` until exact explicit cleanup succeeds.

This differs deliberately from HTML navigation. HTML undo/redo only changes the active id among immutable chat artifacts. VBA undo is an explicit, confirmed restore that creates a new external mutation; there is no automatic VBA redo stack.

## Remaining work

- CAS health/reachability and fail-closed garbage collection now include every VBA journal; invalid or incomplete journals block all deletion.
- Diagnostics now rebuilds one paged module/package history from the validated journal. Its cursor pins the journal sequence snapshot, every row retains its prepared/terminal event ids and sequences, and search never scans CAS bodies.
- Per-component before/intended-after source is read and verified from CAS only when the operator opens a diff. Terminal actual existence/type/hash and before/intended match assessments remain metadata; live Office source is not silently substituted for durable evidence.
- Run Changes resolves the current protocol result by run and call ID. Its authority commit identifies the exact published module revision. One document history snapshot serves the whole comparison. The retained source must match the journal's actual hash. If VBE normalized the edit and the captured bytes cannot be verified, the intended text stays a preview.
- Restore is available only when a retained before backup exists. The UI requires an explicit confirmation and then uses the normal typed guarded restore workflow, which binds the exact backup and records a new prepared/terminal mutation.
