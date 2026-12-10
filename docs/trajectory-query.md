# Trajectory query projection

Office and Workspace use the journal index for raw pages filtered by event
type, visibility, inclusive sequence bounds, or any combination of these. Multiple types match by case-insensitive
OR. A peer delivery or control has a sender type and a recipient input type.
The index selects the type for the requested chat before applying the page limit.

Total events count the whole snapshot. Matches count the filtered range before
the exclusive cursor. Visibility accounts for later commits outside the range.
Reading journal records costs the snapshot checks plus the selected receipts.
SQLite can still scan index entries for exact counts and ordering. Filters on
content, status or correlations still read history.

Native raw pages use sequence locators in the disposable journal index. The Inspector request list uses per-chat request ordinals and the optional run and step identifiers. Opening a payload validates the exact event locator and chat revision. In the run view, typed operations in a verified `chat.committed` frame supply accepted calls, results and runtime acceptance. The accepted response text is read from its addressed CAS body when needed. The selected run uses indexed event locators for that run, including tool, input, peer and control correlations. Its counts refer to that run. Pagination binds a cursor to the chat, run and frozen source sequence. Whole-chat derived correlations and free-text filters still reconstruct the complete projection.

Phase 9A exposes a host-neutral `run-causal` projection over these source events.
Phase 9B supplies the shared JSON viewer and Phase 9C renders the projection as
an expandable host-neutral chat history:
[R32 — run journal and shared JSON viewer](stabilization/R32_DIAGNOSTICS_JSON_VIEWER.md).
Existing query/export authority and raw pagination remain intact; the journal is not
a second durable log.

The [Diagnostics entry](diagnostics.md) opens **Запуски** for the selected document /
workspace and chat. It loads the saved `run-causal` view on demand, starting with
the latest run. **Показать весь чат** removes that run filter. The same toolbar
owns view selection, additional filters and export. **Приложение** contains the
separate, ephemeral application log and performance/maintenance tools.
Requests open in the same diagnostics area; returning preserves the journal DOM,
filters, expansions and scroll. Evidence → journal has **К запросу** to restore
the suspended reader. Correlation Back restores the same-source selection and
scroll, loading only the prior bounded range. Large bodies remain on-demand.
The VBA editor owns the code diff; journal mutation evidence remains available.

## Query contract

Office and workspace use the same query, payload reader and export. Workspace
requests carry explicit `workspaceId` and `chatId`; each response confirms both.
`ChatDiagnosticsScope` validates a connected workspace/session before event reads,
including saved history while its source folder is unavailable. It also owns the
shared scope check used by Model Context; its old private workspace loader is removed.
Office and workspace scope resolution reads only stored identity/authority/revision
from the verified projection, without hydrating a conversation or recovering its run.
Contention returns `chat_storage_busy`; the UI may request the read again explicitly.
Indexed raw pages validate the chat revision and resolve the selected journal
receipts under the same document boundary.
Workspace payload/export leases use `trajectory-payload:<workspaceId>` and
`trajectory-export:<workspaceId>`. Office owners remain unchanged.

The full journal pins its source chat when opened from a run, step or action.
Removing correlation filters keeps that chat. Workspace routes cannot select the
Office VBA journal; missing or foreign response identity is rejected before render,
payload reads or download. Late delivery after a source change closes the original
lease without rebinding it. These are host-neutral/browser checks; native
Windows/WebView2 controller delivery and lease liveness remain unqualified.

Raw results and existing aggregate views are ordered newest first. `run-causal` is
ordered chronologically. `pageSize` defaults to 100 and is capped at 200. Raw
`nextCursor` is an exclusive sequence cursor (`seq:<n>`), so later appends do not shift older pages.

Filters compose with AND:

- inclusive `minSequence` / `maxSequence`;
- exact event types;
- run, turn and step correlation;
- tool-call id, artifact id, exact canonical `resourceUri`, and status extracted from typed event data; retained `ResponseStatus` on older assistant-message operations is diagnostic metadata, not the current run outcome;
- `current`, `shadowed` or `log-only` visibility;
- case-insensitive tokenized full-text search over event metadata and materialized event data.

CAS payload bodies are intentionally excluded from full-text search and remain lazy. Their hash, content type and size metadata remain searchable/visible, and Diagnostics loads a bounded body preview only after an explicit body action for the exact event id.

Every returned raw-event row retains `sourceEventSeqs`, `sourceEventIds`, and deduplicated revision evidence in `resourceRefs`.

## Diagnostic presentation

History is a disclosure tree: **run → step → action → source events**. The latest
selected run starts open with its recorded outcome and a compact step overview;
steps can be expanded together. Action boundaries/results share one call branch.
Model exchange (with separate attempts when needed), step bookkeeping and run
lifecycle live in quieter collapsed branches. Problems propagate to ancestor
summaries; an unknown effect remains explicit even when another row says cancelled.
A branch never derives a run/step terminal from successful tool rows. Long descriptions
wrap without line clamps; expanded data uses the history pane's vertical scroll,
not a second height-limited reader.

Grouping uses recorded RunId/StepId/ToolCallId/ModelAttemptId, scoped to the exact
run. A missing step can use a unique same-run call/attempt → step link. Conflicting,
missing or foreign-run correlations remain in labelled unbound branches; sequence
adjacency never fills a gap. Each row appears once; step numbers are positions in
the loaded selection, not reconstructed runtime ordinals. Filtering retains the
matching ancestor paths. Bulk problem expansion is limited to 50 source rows plus
their ancestors. JSON/body reading remains explicit; collapsing any ancestor
unmounts hidden readers, cancels body loads and suppresses late delivery. An accepted
call origin is the primary action link. A shared logical StepId used by several model
attempts does not erase that exact origin and never adds a null owner; a second
different exact owner or an unknown explicit step remains a conflict.

The category selector and shared action menus retain exact navigation. Changing a
view retains the selected chat/run filter. Back restores the preceding same-source
selection, action-content choice and tree disclosures, including explicitly collapsed defaults.
The bounded stack and expansion keys are disposable UI state, pruned to the loaded
tree. History controls never dirty settings.

The disclosure row is shared with the approved prototype timeline: 13px text,
28px minimum height, small project icons, neutral rows and the existing semantic
warning/error tokens. No separate diagnostic palette or coloured edge cards remain.
An expanded action initially shows its short result and one **Result / Arguments /
Events** selector. Result/arguments are exact subtrees of the loaded projection,
selected with the shared lossless parser; invalid, duplicate top-level or truncated
wrappers show an explicit notice and retain the source-event route. Numeric lexemes
and duplicate keys inside the subtree remain unchanged. This is structure browsing,
not a new tool-result interpretation or a storage/read path.

Model-exchange branches and the model-step view open the existing Model Context
reader for the same owner/workspace/chat and run/step; a recorded HTTP request id
opens that exact exchange, without substituting the latest request. Its return
button restores the history pane, disclosures and scroll. The reader still owns
message/response/JSON composition and its leases. Derived usage rows show typed
input/output/total/provider cost; event lists support Up/Down and Home/End without
extra navigation buttons. All eight alternate views remain available in the selector.

Technical events retain a resizable list/detail split. One lossless JSON viewer
switches between event data, links and an explicitly loaded body, without a
synthetic `data/evidence/payload` root. Copy refers to the selected source. Body
MIME metadata remains in links, and the viewer states completeness. A journal row
also mounts only one data/links/body viewer at a time; CAS loading remains lazy
and bound to the selected event/chat.

The shared JSON tree keeps short string values beside their keys. Complete valid
objects/arrays encoded inside strings expand as labelled `JSON в строке` nodes,
within cumulative character/node and depth/DOM limits. Malformed strings and scalar
strings remain strings. The lossless parser retains duplicate keys and numeric
lexemes; raw/text modes and node/source copy preserve the original encoding.
Nested decoded paths are marked `::<json>` and are display paths only.
History enables the reader's compact presentation: one mode selector, one action
menu, smaller indentation and no decorative closing-brace rows. Node copy controls
appear on hover/focus (remain visible for touch); Escape closes their menu. The
parser, limits, error/completeness states and original bytes are unchanged.

### Expanded chat steps

Step details show the tool id, optional error code and original result message,
followed by a bounded, disposable preview and collapsed arguments/result JSON.
The shared lossless JSON viewer opens in tree mode, grows with visible rows and
scrolls its body once it reaches the viewport-bound height cap.
The context inspector remains available through the context meter.

`getToolResultPresentation` takes exact `chatId`, `runId` and `toolCallId` and
returns typed `text`, `list`, `table` and `text_changes` blocks. The local
`ToolResultPresentationService` reads the retained activity projection; it rejects
missing/ambiguous calls and mismatched runs. The content adapter recognizes existing
list/table/text shapes through typed inputs. Unknown shapes keep raw JSON;
malformed/oversized inputs show an unavailable notice. Content preview is bounded to
512K UTF-16 source characters, 200 rows, 12 columns and 12,000 text characters;
clipped fields/incomplete pages are labelled. Numeric table cells are formatted on
the host as strings, preserving integers beyond JavaScript's safe range.

Only `RunChangesService` produces text-change blocks. Its optional exact call filter
selects VBA journal rows before chain folding, including confirmation correlation;
artifact revisions require a matching `SourceMessageId` belonging to that call.
A run id, title, time or read reference alone cannot attribute a revision. Unlinked
sources remain unavailable at step level. `evidenceFound` distinguishes a verified
empty comparison from absent evidence. Reads with no effect do not load the mutation
journal. The shared run/step diff renderer keeps confirmed and planned/unverified
comparisons separate; raw result fields named `before`/`after` have no special power.

The UI has one renderer per block kind, independent of tool names. A new view adds a
typed block, its local projection and a renderer without altering tool schemas,
model results or storage. Views load only on step expansion, cancel on collapse or
removal/chat switch, discard late/mismatched delivery and reload across an in-flight
chat revision change. Unknown block kinds retain the raw JSON route. The replaced
browser payload-shape/diff inference path is removed; no adapter or second store is
introduced. Windows/Office/WebView2 delivery qualification remains open.

## Payload preview delivery

`TrajectoryPayloadService` resolves one exact event in the explicitly addressed
chat through `IEventStore.Read(RequireComplete)`. The shared resource data plane
reserves a download slot before event/CAS capture. `getChatEventPayload` returns
only typed source metadata, `returnedCharacters`, `textTruncated` and the existing
download capability; there is no inline body or alternate legacy path.

`ChatBlobStore.ReadPrefix` streams through the existing CAS codec: authentication,
decompression and whole-source length/SHA-256 verification must finish before any
preview is exposed. This diagnostic operation rejects sources above 32 MiB and
retains at most `4 * (512 * 1024 + 1)` source bytes. The preview contains at most
`512 * 1024` UTF-16 code units without splitting a surrogate pair. It does not
allocate the whole source body. Empty exact UTF-8 is valid; missing, corrupt,
inaccessible, ambiguous or oversized evidence fails explicitly.

The original `sha256`/`byteLength` identify the whole CAS source; `data.payload`
identifies the returned preview bytes. Transport MIME is inert
`text/plain; charset=utf-8`; original MIME is only a renderer hint. Raw diagnostics
and Run Journal share `RNAssistantTrajectoryPayload` and the sequential bounded
`RNAssistantResourceDownload` reader, which verifies preview SHA-256 before strict
UTF-8 decoding. BOM, duplicate JSON keys and numeric lexemes remain unchanged.
At most two browser captures are pending, with no unbounded queue. Selection/chat
change, row collapse/unmount and page close cancel capture/read; success, failure
and late metadata revoke the exact lease. A late response cannot rebind or render.

The preview is disposable, not a published resource/head or a new CAS root/store.
Complete journal replay is still required; bounded cold replay/checkpoints and
real Windows/WebView2 capture/read/cancel qualification remain open gates.

## Derived views

The same `ITrajectoryQuery` rebuilds seven correlated, read-only projections:

- `run-causal`: one chronological row stream for persisted user/run boundaries,
  exact model request/response/rejection/acceptance, runtime-owned accepted call
  origin, tool activity/dispatch, domain effect, artifact, summary and UI projection
  evidence. It exposes `ModelAttemptId`, `ToolCallId`, `MutationId`, `JournalRunId`,
  exact source events and revision-pinned `ResourceRef`; `ui.projected` remains only
  projected, never delivered;
- `model-replay`: model step boundaries, request/response/chunk payload references, format repairs, failures, attempts and usage;
- `tool-execution`: a tool call from protocol record through running/waiting/terminal states;
- `artifact-lineage`: immutable artifact revision metadata and `parentArtifactId` links;
- `confirmation-pauses`: waiting interval and its pending/resolved/failed/cancelled outcome;
- `failure-retries`: model, tool and terminal-turn failures with retry counts; model-declared `blocked` and `refused` turns are included, while `awaiting_user` is terminal but not a failure;
- `turn-usage`: lifecycle timing, model/tool/confirmation/failure counts, actual and estimated tokens, and provider-reported USD cost.

Every row retains the complete contributing `sourceEventSeqs` and `sourceEventIds`. Derived pagination uses `view:<view>:<snapshotSequence>:<offset>`: all pages use the same upper event-stream boundary even if new events are appended. A changed view or filter starts a fresh cursor.

`run-causal` adds a synthetic `diagnostic.evidence.missing` row only after a typed
terminal turn when an accepted call has no dispatch/terminal evidence, or a completed
model transport response has no parser verdict. The row links the observed source
and terminal events and explicitly states that absence proves neither success nor
failure. Waiting/confirmation/user pauses do not create gaps. No effect is inferred
from tool name, response prose or timestamps.

Accepted call/result classification at write time is owned by runtime
`AcceptedCallOrigin`, not by the configured provider-facing tool-result role or
presence of native `ToolCalls`. Phase 9A corrected current event writes accordingly.
Trajectory readers now trust only the exact persisted current operation type: an
earlier `tool.result.recorded` carrying `AcceptedCallOrigin` is exposed in
`run-causal` as `incompatible` with `requiresReset=true` and is excluded from
`tool-execution`. It is never reinterpreted, rewritten or granted replay/execution
authority.

Diagnostics turns row correlations into navigation rather than another index: run/turn/step/tool-call filters reopen the relevant chat projection, artifact and parent ids open lineage, and a source-event action opens the bounded raw sequence range. Summary metrics are scoped to the loaded selection: if a correlation/search/page filter excludes the run terminal, the journal says it was not found in that selection and never claims the canonical run has no terminal. Document-scoped VBA mutation rows use their recorded `SessionId` to navigate back to the originating chat without treating VBA as a chat artifact.

The Phase 9C UI defaults Diagnostics to the latest known run, requests at most 200
chronological rows per page and passes already loaded DTOs to `RNAssistantRunJournal`.
It keeps filters, expansion and scroll in UI memory only. Expanded rows show accepted
arguments, executor result/data and typed effect evidence. Exact API request/response
rows have a dedicated filter and explicit body action that loads a bounded persisted
CAS preview through the existing Diagnostics callback. Opening a branch or a row
does not fetch a body; manual refresh remains available. The journal itself still reads no bridge, network, CAS or
storage. Projection correlation IDs are collapsed under a technical section, while the
source-range action still returns to raw JSONL rows. Missing evidence and `ui.projected`
retain their non-proof wording.

New `llm.response` events keep compact actual token usage inline beside the immutable CAS response reference. Retained attempts also keep optional numeric usage on their existing atomic body, so the run footer can include accepted, format-rejected, runtime-rejected and repair attempts. Deduplicate by RequestId/ModelAttemptId, not by visible message; a missing or partial response remains unknown rather than zero. Older streams fall back to token usage in replayable assistant-message operations. Cost is shown only when the provider persisted it in `usage`; RNAssistant does not recalculate historical cost from mutable current price tables.

## Visibility projection

The query assigns visibility against the full chat snapshot, including events
outside the requested range and page. The same rule applies to native
`chat.committed` and legacy `session.commit` events.

- `current` marks the session seed or a commit that still supplies at least one
  current message, artifact, run or other projection target.
- `shadowed` marks a commit with no remaining current targets.
- `log-only` marks other events, including model traces and lifecycle notices.

The disposable journal index tracks the latest sequence for each target.
An indexed visibility filter uses these sequences across the entire chat
snapshot when counting matches and selecting rows. For example, a later edit
can make an earlier commit `shadowed` even when the edit falls beyond
`maxSequence`. Queries that also require content or correlation filters
reconstruct the same visibility from the full history.

## Export

Diagnostics can export the current chat trajectory selection as a bounded disposable ZIP. The service rereads a complete validated event stream, applies the same raw/derived filters, resolves full `sourceEventSeqs`, and records referenced CAS metadata. It never writes an index or export copy into RNAssistant storage.

The default `metadata` mode removes event/row data, content-derived row titles, the search phrase, and all CAS bodies. `secrets` recursively replaces known credential-named fields but may still contain prompts or document text. `none` preserves decrypted event data and is the only mode that can include CAS bodies; each included body is decrypted and verified through `ChatBlobStore` before packaging.

`manifest.json` records selection, source-stream head evidence, reference metadata, and file hashes. `checksums.sha256` covers all preceding bundle files including the manifest, while the bridge reports the ZIP SHA-256. Because redaction changes the records, exported source hashes are evidence linked to the canonical stream rather than a self-contained replacement hash chain. See [trajectory-export.md](trajectory-export.md).
