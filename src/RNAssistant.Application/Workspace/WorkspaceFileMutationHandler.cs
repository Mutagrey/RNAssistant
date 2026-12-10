using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Agent;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;

namespace RNAssistant.Runtime
{
    internal sealed class WorkspaceFileMutationHandler : IPlanSourceToolHandler, IPreparableToolHandler, IReplacementSearchOwner
    {
        private sealed class PreparedFileState
        {
            public int Version { get; set; }
            public string ToolId { get; set; }
            public string ArgumentsHash { get; set; }
            public string Path { get; set; }
            public int? ReplacementCount { get; set; }
            public ResourceEvidence Source { get; set; }
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public ResourceEvidence[] AdditionalSources { get; set; }
            public ResourceRef RestoreSource { get; set; }

            public bool CanUse(ResourceEvidence item)
            {
                if (item?.Resource?.IsExact != true || item.Payload == null) return false;
                if (ToolId == ResourceMutationToolCatalog.Move || ToolId == ResourceMutationToolCatalog.Copy ||
                    ToolId == ResourceMutationToolCatalog.Delete) return true;
                if (item.View != ResourceRepresentations.Text && item.View != ResourceRepresentations.Source) return false;
                if (item.Complete && item.Coverage.Kind == ResourceCoverageKinds.Whole) return true;
                return ToolId == ResourceMutationToolCatalog.Patch && item.Coverage.Kind == ResourceCoverageKinds.CharacterRange;
            }

            public IEnumerable<ResourceEvidence> Observations()
            {
                if (Source == null && ToolId != ResourceMutationToolCatalog.Patch && AdditionalSources == null) yield break;
                if (Source?.Resource?.IsExact != true || Source.Payload == null ||
                    ToolId == ResourceMutationToolCatalog.Patch && !CanUse(Source))
                    throw new WorkspaceFileException("preparation_invalid", "Missing exact prepared file source.");
                yield return Source;
                if (AdditionalSources == null) yield break;
                foreach (var item in AdditionalSources)
                {
                    if (ToolId != ResourceMutationToolCatalog.Patch || !CanUse(item) ||
                        !Source.ScopeId.Equals(item.ScopeId) || item.Resource.Uri != Source.Resource.Uri ||
                        item.Resource.Revision != Source.Resource.Revision || item.ContentSha256 != Source.ContentSha256 ||
                        item.Coverage.Kind != ResourceCoverageKinds.CharacterRange)
                        throw new WorkspaceFileException("preparation_invalid", "Prepared excerpts must belong to the same exact file.");
                    yield return item;
                }
            }

            public TextPatch CoveredPatch(ToolHandlerContext context)
            {
                return TextPatch.FromArguments(context.Arguments).WithCoverage(TextPatch.Coverage(Observations()));
            }
        }

        private readonly WorkspaceFileService _files;
        private readonly WorkspaceDescriptor _workspace;
        private readonly IReadOnlyDictionary<string, ResourceEvidence> _delivered;
        private readonly string _operation;
        private readonly ResourceSearchObservation _search;
        private readonly IToolHandler _office;
        private readonly PlanResourceToolHandler _plan;
        private readonly Func<ToolExecutionContext, ResourceMutationOrigin> _mutationOrigin;

        private readonly Func<ToolExecutionContext, bool, CancellationToken, string> _checkBeforeEdit;

        internal WorkspaceFileMutationHandler(WorkspaceFileService files, WorkspaceDescriptor workspace,
            string operation, ResourceSearchObservation search, IToolHandler office = null,
            IReadOnlyDictionary<string, ResourceEvidence> delivered = null, PlanResourceToolHandler plan = null,
            Func<ToolExecutionContext, ResourceMutationOrigin> mutationOrigin = null,
            Func<ToolExecutionContext, bool, CancellationToken, string> checkBeforeEdit = null)
        {
            _files = files;
            _workspace = workspace;
            _operation = operation;
            _search = search;
            _office = (office as ResourcePatchBatchHandler)?.TargetHandler ?? office;
            _delivered = delivered ?? throw new ArgumentNullException(nameof(delivered));
            _plan = plan;
            _mutationOrigin = mutationOrigin;
            _checkBeforeEdit = checkBeforeEdit;
        }

        internal static bool IsOffice(string target) => target.Contains(": ");

        private static PreparedFileState ReadPreparation(string json, string path, string operation, string arguments)
        {
            var state = JsonConvert.DeserializeObject<PreparedFileState>(json ?? "null");
            if (state?.Version != 2 || state.Path != path || state.ToolId != operation ||
                state.ArgumentsHash != TextPatternEngine.Sha256(arguments)) return null;
            return state;
        }

        internal static IEnumerable<ResourceEvidence> PendingObservations(ToolCall call, string path, string json)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("Pending file mutation has no semantic path.");
            var prepared = ReadPreparation(json, path, call.Name, call.ArgumentsJson);
            if (prepared == null)
                throw new InvalidOperationException("Pending file observation is incompatible or belongs to another call; request a new mutation.");
            return prepared.Observations();
        }

        public bool HasMatchingSearch(JObject arguments)
        {
            if (arguments["target"]?.Type != JTokenType.String) return false;
            if (IsOffice((string)arguments["target"]))
                return _office is IReplacementSearchOwner owner && owner.HasMatchingSearch(arguments);
            return _search.MatchesReplacement(arguments);
        }

        public Task<ToolPreparationResult> PrepareAsync(ToolHandlerContext context, CancellationToken token)
        {
            if (PlanSourceDocument.IsTarget(Value(context, "target")) && _plan != null) return _plan.PrepareAsync(context, token);
            if (_mutationOrigin != null && IsOffice(Value(context, "target")))
                return Task.FromResult(new ToolPreparationResult(ToolResult.Error("Journal mutation owner is not connected for this target.")));
            if (_workspace.ReadOnly) return Task.FromResult(new ToolPreparationResult(ToolResult.Error("This workspace is read-only; only Plan source edits are available.")));
            if (IsOffice(Value(context, "target")) && _office is IPreparableToolHandler preparable) return preparable.PrepareAsync(context, token);
            try
            {
                token.ThrowIfCancellationRequested();
                var path = Value(context, "target");
                var requested = _operation == ResourceMutationToolCatalog.Replace ? Count(context) : null;
                var searchPin = requested.HasValue ? _search.Require(path, Value(context, "query"),
                    Mode(context), Flag(context, "matchCase"), requested.Value,
                    context.Execution.RunId + ":" + context.Execution.StepId) : null;
                var blocked = _checkBeforeEdit?.Invoke(context.Execution, false, token);
                if (blocked != null) return Task.FromResult(new ToolPreparationResult(ToolResult.Error(blocked),
                    recovery: new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.Replan)));
                var prepared = new PreparedFileState { Version = 2, ToolId = _operation, Path = path,
                    ArgumentsHash = TextPatternEngine.Sha256(context.Execution.Call.ArgumentsJson) };
                WorkspaceFileSnapshot current = null;
                if (_operation == ResourceMutationToolCatalog.Restore && context.Arguments.TryGetValue("version", out var version) && version != null)
                    throw new WorkspaceFileException("unsupported_version", "Workspace restore selects the latest managed deletion.");
                if (_operation != ResourceMutationToolCatalog.Restore)
                {
                    try { current = _files.CaptureFile(_workspace, path, long.MaxValue, token); }
                    catch (FileNotFoundException) { if (_operation != ResourceMutationToolCatalog.Write) throw; }
                    if (current != null)
                    {
                        if (_operation == ResourceMutationToolCatalog.Replace)
                        {
                            if (searchPin != null && (searchPin.Uri != current.Reference.Uri || searchPin.Revision != current.Reference.Revision))
                                throw _search.SourceChanged();
                            prepared.Source = current.Evidence;
                        }
                        else
                        {
                            var candidates = _delivered.Values.Where(item => item.ScopeId.Equals(current.Evidence.ScopeId) &&
                                item.Resource.Uri == current.Reference.Uri).ToArray();
                            var usable = candidates.Where(item => item.Resource.Revision == current.Reference.Revision &&
                                prepared.CanUse(item) && (_operation != ResourceMutationToolCatalog.Patch || item.ContentSha256 == current.ContentSha256))
                                .OrderByDescending(item => item.Complete && item.Coverage.Kind == ResourceCoverageKinds.Whole).ToArray();
                            prepared.Source = usable.FirstOrDefault();
                            if (_operation == ResourceMutationToolCatalog.Patch && usable.Length > 1 &&
                                prepared.Source.Coverage.Kind == ResourceCoverageKinds.CharacterRange)
                                prepared.AdditionalSources = usable.GroupBy(item => new { item.Coverage.Start, item.Coverage.End })
                                    .Skip(1).Select(group => group.First()).ToArray();
                            if (prepared.Source == null && candidates.Any(item => item.Resource.Revision != current.Reference.Revision))
                                throw new WorkspaceFileException("target_conflict", "Source changed after the delivered read.");
                            // A copy to a new path needs only the exact source pin. CopyText
                            // validates that pin again after confirmation. Never rebase a delivered read.
                            if (_operation == ResourceMutationToolCatalog.Copy && candidates.Length == 0)
                                prepared.Source = current.Evidence;
                            if (prepared.Source == null)
                                throw new WorkspaceFileException("source_observation_required", "Read the current source before editing; core.write requires its complete content.");
                        }
                    }
                }
                List<PatchPreview> patchPreview = null;
                if (_operation == ResourceMutationToolCatalog.Patch)
                    patchPreview = _files.ValidateTextEdits(current, prepared.CoveredPatch(context), token);
                TextEditPlan replacementPlan = null;
                int? replacementCount = null;
                if (_operation == ResourceMutationToolCatalog.Replace)
                {
                    replacementPlan = _files.PlanReplacement(current,
                        Value(context, "query"), Value(context, "replacement"), Mode(context), Flag(context, "matchCase"), requested, token);
                    replacementCount = replacementPlan.Edits.Count;
                }
                var confirmationData = replacementPlan == null ? null :
                    JsonConvert.SerializeObject(PatchBatchResult.PreparedReplacement(path, replacementPlan.Edits));
                prepared.ReplacementCount = replacementCount;
                if (_operation == ResourceMutationToolCatalog.Restore)
                    prepared.RestoreSource = _files.CaptureDeletedTextVersion(_workspace, path);
                return Task.FromResult(new ToolPreparationResult(ToolResult.Ok(replacementCount.HasValue
                        ? "Prepared " + replacementCount.Value + " exact replacements for confirmation."
                        : "Resource source pinned.", confirmationData),
                    JsonConvert.SerializeObject(prepared),
                    patchTarget: patchPreview == null ? null : new PatchTargetPlan {
                        Source = prepared.Source.Resource, SourceHash = prepared.Source.ContentSha256, Preview = patchPreview }));
            }
            catch (Exception error) when (error is IOException || error is ResourceRequestException || error is TextPatternException)
            {
                var failure = PreparationFailure(context, error);
                var recovery = Recovery(context, failure);
                return Task.FromResult(new ToolPreparationResult(Failure(failure), recovery: recovery, patchDiagnostic: PatchDiagnostic.From(failure),
                    resourceEvidence: RefreshSource(recovery, token)));
            }
        }

        public Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
        {
            if (PlanSourceDocument.IsTarget(Value(context, "target")) && _plan != null) return _plan.ExecuteAsync(context, token);
            if (_workspace.ReadOnly) return Task.FromResult(new ToolHandlerResult(ToolResult.Error("This workspace is read-only."), ToolEffectEvidence.None));
            if (IsOffice(Value(context, "target")) && _office != null) return _office.ExecuteAsync(context, token);
            try
            {
                token.ThrowIfCancellationRequested();
                var path = Value(context, "target");
                var blocked = _checkBeforeEdit?.Invoke(context.Execution, true, token);
                if (blocked != null) return Task.FromResult(new ToolHandlerResult(ToolResult.Error(blocked), ToolEffectEvidence.None,
                    recovery: new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.Replan)));
                var state = ReadPreparation(context.PreparedStateJson, path, _operation, context.Execution.Call.ArgumentsJson);
                if (state == null)
                    throw new WorkspaceFileException("preparation_invalid", "Resource preparation is missing or incompatible.");
                var expected = state.Source?.Resource;
                var origin = _mutationOrigin?.Invoke(context.Execution);
                WorkspaceFileObservation changed;
                if (_operation == ResourceMutationToolCatalog.Delete)
                {
                    var deleted = _files.DeleteText(_workspace, path, expected, context.MarkDispatchPossible, _operation, origin);
                    return Return(ToolResult.Ok("Resource moved to managed trash and verified.", JsonConvert.SerializeObject(new { path, deleted = true })),
                        ToolEffectEvidence.VerifiedChange, authorityCommit: deleted.AuthorityCommit);
                }
                if (_operation == ResourceMutationToolCatalog.Restore)
                    changed = _files.RestoreDeletedText(_workspace, path, context.MarkDispatchPossible, state.RestoreSource, _operation, origin);
                else if (_operation == ResourceMutationToolCatalog.Copy)
                    changed = _files.CopyText(_workspace, path, expected, Value(context, "destination"), context.MarkDispatchPossible, _operation, origin);
                else if (_operation == ResourceMutationToolCatalog.Move)
                {
                    changed = _files.MoveText(_workspace, path, expected, Value(context, "destination"), context.MarkDispatchPossible, _operation, origin);
                }
                else if (_operation == ResourceMutationToolCatalog.Write)
                {
                    changed = expected == null ? _files.CreateText(_workspace, path, Value(context, "content"), context.MarkDispatchPossible, _operation, origin)
                        : _files.ReplaceText(_workspace, path, expected, Value(context, "content"), context.MarkDispatchPossible, _operation, origin);
                }
                else
                {
                    changed = _operation == ResourceMutationToolCatalog.Patch
                        ? _files.ApplyTextEdits(_workspace, path, expected, state.CoveredPatch(context),
                            context.MarkDispatchPossible, token, effectOperation: _operation, origin: origin)
                        : _files.ReplaceMatches(_workspace, path, expected, Value(context, "query"), Value(context, "replacement"),
                            Mode(context), Flag(context, "matchCase"), Count(context) ?? state.ReplacementCount ??
                                throw new WorkspaceFileException("preparation_invalid", "Replacement count was not prepared."),
                            context.MarkDispatchPossible, token, effectOperation: _operation, origin: origin);
                }
                path = changed.RelativePath;
                var didChange = expected == null || expected.Uri != changed.Reference.Uri || expected.Revision != changed.Reference.Revision;
                return Return(ToolResult.Ok(didChange ? "Resource change verified by read-back." : "Source already matched; no change.",
                    JsonConvert.SerializeObject(new { path, changed = didChange })),
                    didChange ? ToolEffectEvidence.VerifiedChange : ToolEffectEvidence.VerifiedNoChange,
                    changed.Evidence, changed.AuthorityCommit);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ResourceRequestException || error is TextPatternException)
            {
                var unknown = context.MayHaveDispatched || error is WorkspaceFileException file && file.Code == "effect_unknown";
                var failure = unknown ? error : PreparationFailure(context, error);
                if (unknown)
                {
                    var identity = (error as WorkspaceFileException)?.InspectionTarget;
                    var target = _operation == ResourceMutationToolCatalog.Copy || _operation == ResourceMutationToolCatalog.Move
                        ? Value(context, "destination") : Value(context, "target");
                    var inspection = identity == null ? null : new ToolRecoveryContract(ToolFailureKind.UnconfirmedEffect,
                        ToolRetryPolicy.None, identity, ResourceRepresentations.Text, target, readScope: ToolRecoveryReadScope.Whole);
                    if (inspection != null && error is WorkspaceFileException uncertain && uncertain.InspectionAttemptId != null)
                    {
                        var inspected = inspection.InspectCurrent(() =>
                            new WorkspaceFileResourceProvider(_files, _workspace)
                                .InspectModelText(target, 16384, token, uncertain.InspectionAttemptId).Evidence.SingleOrDefault(),
                            out var observed, out var detail);
                        return Return(ToolResult.Unknown(error.Message + " " + detail, JsonConvert.SerializeObject(new { target })),
                            ToolEffectEvidence.Unknown, observed, recovery: inspected);
                    }
                    return Return(ToolResult.Unknown(error.Message + (identity == null ? " Manual verification required." :
                        " Inspect the current file with core.read: " + target)),
                        ToolEffectEvidence.Unknown, recovery: inspection);
                }
                var recovery = Recovery(context, failure);
                return Return(Failure(failure), ToolEffectEvidence.None,
                    RefreshSource(recovery, token).FirstOrDefault(), recovery: recovery);
            }
        }
        private static string Value(ToolHandlerContext context, string name)
        { object value; return context.Arguments.TryGetValue(name, out value) ? Convert.ToString(value) : ""; }
        private static string Mode(ToolHandlerContext context) { var value = Value(context, "mode"); return value.Length == 0 ? "literal" : value; }
        private static bool Flag(ToolHandlerContext context, string name) { object value; return context.Arguments.TryGetValue(name, out value) && value != null && Convert.ToBoolean(value); }
        private static int? Count(ToolHandlerContext context)
        { object value; return context.Arguments.TryGetValue("expectedMatches", out value) && value != null ? (int?)Convert.ToInt32(value) : null; }
        private Exception PreparationFailure(ToolHandlerContext context, Exception error)
        {
            if (error is WorkspaceFileException conflict && conflict.Code == "target_conflict" &&
                _operation == ResourceMutationToolCatalog.Replace && Count(context).HasValue)
                return _search.SourceChanged();
            return error;
        }
        private ToolRecoveryContract Recovery(ToolHandlerContext context, Exception error)
        {
            var code = error is WorkspaceFileException file ? file.Code : error is ResourceRequestException resource ? resource.ErrorCode :
                error is TextPatternException pattern ? pattern.ErrorCode : null;
            if (code == ResourceSearchObservation.RequiredCode)
                return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.MatchingSearch);
            if (code == "source_observation_required" || code == "observation_required" || code == "target_conflict")
            {
                try
                {
                    var target = Value(context, "target");
                    var current = _files.Describe(_workspace, target);
                    return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                        current.Reference.Identity, ResourceRepresentations.Text, target,
                        readScope: _operation == ResourceMutationToolCatalog.Write ? ToolRecoveryReadScope.Whole : ToolRecoveryReadScope.RelevantLines);
                }
                catch (Exception lookup) when (lookup is IOException || lookup is UnauthorizedAccessException) { }
            }
            return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.Replan);
        }
        private IReadOnlyList<ResourceEvidence> RefreshSource(ToolRecoveryContract recovery, CancellationToken token)
        {
            if (recovery?.RetryPolicy != ToolRetryPolicy.RefreshRequired || recovery.ResourceIdentity == null)
                return new ResourceEvidence[0];
            try
            {
                var read = new WorkspaceFileResourceProvider(_files, _workspace).ReadModelText(recovery.SemanticTarget, 16384, token);
                return read.Evidence.Where(e => recovery.ResourceIdentity.Equals(e.Resource.Identity) && e.View == recovery.View).ToArray();
            }
            catch (Exception error) when (error is IOException || error is ResourceRequestException || error is UnauthorizedAccessException)
            { return new ResourceEvidence[0]; }
        }
        private static ToolResult Failure(Exception error)
        {
            var code = error is WorkspaceFileException file ? file.Code : error is ResourceRequestException resource ? resource.ErrorCode :
                error is TextPatternException pattern ? pattern.ErrorCode : "resource_unavailable";
            return code == "effect_unknown" ? ToolResult.Unknown(error.Message, JsonConvert.SerializeObject(new { code })) : ToolResult.Error(error.Message, JsonConvert.SerializeObject(new { code }));
        }
        private static Task<ToolHandlerResult> Return(ToolResult result, ToolEffectEvidence effect,
            ResourceEvidence evidence = null, ResourceAuthorityCommit authorityCommit = null, ToolRecoveryContract recovery = null)
        { return Task.FromResult(new ToolHandlerResult(result, effect,
            resourceEvidence: evidence == null ? null : new[] { evidence }, authorityCommit: authorityCommit, recovery: recovery)); }
    }
}
