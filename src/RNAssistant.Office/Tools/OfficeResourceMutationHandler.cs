using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Runtime;
using RNAssistant.Office.Services;
using Result = RNAssistant.Core.Tools.Contracts.ToolResult;

namespace RNAssistant.Office.Tools
{
    // The accepted public call never changes. This is private owner preparation, not another callable alias.
    internal sealed class ResourceMutationPrepared
    {
        public int Version { get; set; } = 3;
        public string ToolId { get; set; }
        public string ArgumentsHash { get; set; }
        public string Operation { get; set; }
        public string Target { get; set; }
        public ResourceRef Source { get; set; }
        public string SourceHash { get; set; }
        public int? ReplacementCount { get; set; }
        public string OwnerSourceHash { get; set; }
        public ResourceHeadState HtmlSourceHead { get; set; }
        public Dictionary<string, object> RoutingArguments { get; set; }
        public string OwnerState { get; set; }
        internal static ResourceMutationPrepared Read(string json)
        {
            var value = JsonConvert.DeserializeObject<ResourceMutationPrepared>(json ?? "null");
            if (value?.Version != 3 || !ResourceMutationToolCatalog.Owns(value.ToolId) || value.RoutingArguments == null)
                throw new InvalidDataException("Missing or incompatible resource mutation preparation.");
            return value;
        }
    }

    internal sealed class OfficeResourceMutationHandler : IPreparableToolHandler, IReplacementSearchOwner, IPlanSourceToolHandler
    {
        private readonly string _id;
        private readonly ResourceGatewayService _gateway;
        private readonly ChatSession _session;
        private readonly VbaToolExecutor _vba;
        private readonly HostRuntime _host;
        private readonly HtmlWorkspaceToolService _html;
        private readonly AuthoredFileService _files;
        private readonly MarkdownDocumentService _markdown;
        private readonly ResourceSearchObservation _search;
        private readonly PromptSettingsService _prompts;
        private readonly SkillAuthoringService _skills;
        internal OfficeResourceMutationHandler(string id, ResourceGatewayService gateway, ChatSession session,
            VbaToolExecutor vba, HostRuntime host, HtmlWorkspaceToolService html, AuthoredFileService files,
            MarkdownDocumentService markdown, ResourceSearchObservation search, PromptSettingsService prompts = null, SkillAuthoringService skills = null)
        { _id = id; _gateway = gateway; _session = session; _vba = vba; _host = host; _html = html; _files = files; _markdown = markdown; _search = search; _prompts = prompts; _skills = skills; }

        public bool HasMatchingSearch(JObject arguments) => _search.MatchesReplacement(arguments);

        public async Task<ToolPreparationResult> PrepareAsync(ToolHandlerContext context, CancellationToken token)
        {
            try
            {
                using (DocumentAccessGate.BeginOperation())
                {
                    var target = Value(context.Arguments, "target");
                    var prepared = new ResourceMutationPrepared { ToolId = _id, Target = target,
                        ArgumentsHash = TextPatternEngine.Sha256(context.Execution.Call.ArgumentsJson),
                        RoutingArguments = new Dictionary<string, object>() };
                    if (PlanSourceDocument.IsTarget(target))
                    {
                        var result = await PlanOwner().PrepareAsync(context, token).ConfigureAwait(false);
                        if (result.Result.Status != RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok) return result;
                        var plan = PlanResourcePrepared.Read(result.PreparedStateJson);
                        prepared.Operation = plan.Operation;
                        prepared.OwnerState = result.PreparedStateJson;
                        return new ToolPreparationResult(result.Result, JsonConvert.SerializeObject(prepared), patchTarget: result.PatchTarget);
                    }
                    var requested = _id == ResourceMutationToolCatalog.Replace ? Count(context) : null;
                    var searchPin = requested.HasValue ? _search.Require(target, Value(context.Arguments, "query"),
                        Mode(context), Flag(context, "matchCase"), requested.Value,
                        context.Execution.RunId + ":" + context.Execution.StepId) : null;
                    var selected = ResolveTarget(target, allowCreate: _id == ResourceMutationToolCatalog.Write);
                    if (selected != null && context.Execution.ExpectedTargetAbsent)
                        throw new InvalidDataException("The requested new resource already exists.");
                    RequireHtmlTarget(selected);
                    var filePatch = _id == ResourceMutationToolCatalog.Patch && selected?.Descriptor.Kind == ChatArtifactKinds.File;
                    var source = selected == null || filePatch ? null : Read(selected.Reference, token);
                    prepared.Source = filePatch ? selected.Reference : source?.Resource.Reference;
                    prepared.SourceHash = source == null ? null : TextPatternEngine.Sha256(source.Text);
                    prepared.OwnerSourceHash = source == null ? null : VbaTextCanonicalizer.LiveCodeSha256(source.Text);
                    if (_id == ResourceMutationToolCatalog.Replace && source == null)
                        throw new ResourceRequestException("Replacement requires one existing exact source.", "resource_not_found", false);
                    if (source != null)
                    {
                        if (_id == ResourceMutationToolCatalog.Replace)
                        {
                            if (searchPin != null && (searchPin.Uri != prepared.Source.Uri || searchPin.Revision != prepared.Source.Revision))
                                throw _search.SourceChanged();
                            if (source.SourceComplete == false)
                                throw new InvalidDataException("The exact editable source is incomplete; narrow the target before replacing.");
                        }
                        else if (_id != ResourceMutationToolCatalog.Restore && _id != ResourceMutationToolCatalog.Patch)
                            RequireObservation(context, source, _id == ResourceMutationToolCatalog.Write);
                    }
                    var editPlan = source == null ? null : BuildEditPlan(prepared.Source, context, source.Text, requested, token);
                    if (_id == ResourceMutationToolCatalog.Replace) prepared.ReplacementCount = editPlan.Edits.Count;
                    Route(prepared, selected, context.Arguments);
                    if (_id == ResourceMutationToolCatalog.Copy || _id == ResourceMutationToolCatalog.Move)
                        RequireAbsent(Value(context.Arguments, "destination"));
                    var owner = Owner(prepared);
                    var args = Arguments(prepared, context, source?.Text, editPlan);
                    if (selected?.Descriptor.Kind == ChatHtmlResourceCatalog.FileKind)
                        prepared.HtmlSourceHead = _html.PrepareSourceMutation(_session, selected, source.Text, _id == ResourceMutationToolCatalog.Delete ? source.Text : Value(args, "content"));
                    var preparable = owner as IPreparableToolHandler;
                    PatchTargetPlan filePlan = null;
                    if (preparable != null)
                    {
                        var result = await preparable.PrepareAsync(OwnerContext(context, prepared, args), token).ConfigureAwait(false);
                        if (result.Result.Status != RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok)
                        {
                            if (filePatch && (result.PatchDiagnostic?.Code == "source_changed" || result.PatchDiagnostic?.Code == "observation_required"))
                            {
                                var recovery = new ToolRecoveryContract(
                                    ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                                    selected.Reference.Identity, ResourceRepresentations.Text, target,
                                    readScope: ToolRecoveryReadScope.RelevantLines);
                                return new ToolPreparationResult(result.Result, recovery: recovery,
                                    patchDiagnostic: result.PatchDiagnostic, resourceEvidence: RefreshSource(recovery, token));
                            }
                            return result;
                        }
                        prepared.OwnerState = result.PreparedStateJson;
                        if (filePatch)
                        {
                            filePlan = result.PatchTarget ?? throw new InvalidDataException("The file patch has no prepared source.");
                            prepared.SourceHash = filePlan.SourceHash;
                        }
                    }
                    var replacementPreview = prepared.ReplacementCount.HasValue
                        ? JsonConvert.SerializeObject(PatchBatchResult.PreparedReplacement(prepared.Target, editPlan.Edits)) : null;
                    return new ToolPreparationResult(Result.Ok(prepared.ReplacementCount.HasValue
                        ? "Prepared " + prepared.ReplacementCount.Value + " exact replacements for confirmation."
                        : "Resource operation prepared.", replacementPreview), JsonConvert.SerializeObject(prepared),
                        patchTarget: filePlan ?? (_id == ResourceMutationToolCatalog.Patch ? new PatchTargetPlan {
                            Source = prepared.Source, SourceHash = prepared.SourceHash, SourceGuard = prepared.HtmlSourceHead,
                            EffectIdentity = PatchEffectIdentity(selected, prepared.Source),
                            Preview = PatchPreview.From(editPlan.Edits) } : null));
                }
            }
            catch (Exception ex) when (ex is ResourceRequestException || ex is InvalidDataException || ex is TextPatternException)
            {
                var recovery = Recovery(context, ex);
                return new ToolPreparationResult(Error(ex), recovery: recovery, patchDiagnostic: PatchDiagnostic.From(ex),
                    resourceEvidence: RefreshSource(recovery, token));
            }
        }

        public async Task<ToolHandlerResult> ExecuteAsync(ToolHandlerContext context, CancellationToken token)
        {
            try
            {
                using (DocumentAccessGate.BeginOperation())
                {
                    var prepared = ResourceMutationPrepared.Read(context.PreparedStateJson);
                    if (prepared.ToolId != _id || prepared.Target != Value(context.Arguments, "target") ||
                        prepared.ArgumentsHash != TextPatternEngine.Sha256(context.Execution.Call.ArgumentsJson))
                        throw new InvalidDataException("Prepared resource intent does not match this call.");
                    if (PlanDocumentToolCatalog.Owns(prepared.Operation))
                        return await PlanOwner().ExecuteAsync(new ToolHandlerContext(context.Execution, context.Arguments,
                            prepared.OwnerState, context.MarkDispatchPossible, result => context.Complete(result)), token).ConfigureAwait(false);
                    ResourceReadResult source = null;
                    ResourceIntentTarget selected = null;
                    if (prepared.Source != null)
                    {
                        selected = ResolveTarget(prepared.Target);
                        RequireHtmlTarget(selected);
                        if (prepared.Operation == AuthoredFileToolCatalog.PatchToolId)
                        {
                            if (selected.Reference.Uri != prepared.Source.Uri || selected.Reference.Revision != prepared.Source.Revision)
                                throw new ResourceRequestException("Resource changed after preparation; read it again.", "target_conflict", false);
                            return await Owner(prepared).ExecuteAsync(OwnerContext(context, prepared,
                                Arguments(prepared, context, null, null)), token).ConfigureAwait(false);
                        }
                        source = Read(selected.Reference, token);
                        if (TextPatternEngine.Sha256(source.Text) != prepared.SourceHash)
                            throw new ResourceRequestException("Resource changed after preparation; read it again.", "target_conflict", false);
                        if (selected.Descriptor.Kind != ChatHtmlResourceCatalog.FileKind &&
                            (prepared.HtmlSourceHead != null || source.Resource.Reference.Uri != prepared.Source.Uri ||
                                source.Resource.Reference.Revision != prepared.Source.Revision))
                            throw new ResourceRequestException("Resource changed after preparation; read it again.", "target_conflict", false);
                    }
                    else
                    {
                        RequireAbsent(prepared.Target);
                    }
                    if (_id == ResourceMutationToolCatalog.Copy || _id == ResourceMutationToolCatalog.Move)
                        RequireAbsent(Value(context.Arguments, "destination"));
                    if (_id == ResourceMutationToolCatalog.Replace && !prepared.ReplacementCount.HasValue)
                        throw new InvalidDataException("Replacement has no prepared match count.");
                    var plan = BuildEditPlan(prepared.Source, context, source?.Text, prepared.ReplacementCount, token);
                    var args = Arguments(prepared, context, source?.Text, plan);
                    if (selected?.Descriptor.Kind == ChatHtmlResourceCatalog.FileKind)
                    {
                        // Sibling edits advance the aggregate snapshot, but not this member's head.
                        // Pin the existing member authority, including ABA/republication generation.
                        var current = _html.PrepareSourceMutation(_session, selected, source.Text,
                            _id == ResourceMutationToolCatalog.Delete ? source.Text : Value(args, "content"));
                        if (prepared.HtmlSourceHead == null || !current.SameAuthority(prepared.HtmlSourceHead) ||
                            current.AuthorityGeneration != prepared.HtmlSourceHead.AuthorityGeneration)
                            throw new ResourceRequestException("HTML file changed after preparation; read this target again.", "target_conflict", false);
                    }
                    if (_id == ResourceMutationToolCatalog.Patch && prepared.Operation != ExcelPowerQuerySourceToolHandler.Operation &&
                        plan.Text == source.Text)
                        return new ToolHandlerResult(Result.Ok("Source already matches the prepared patch."), ToolEffectEvidence.VerifiedNoChange);
                    return await Owner(prepared).ExecuteAsync(OwnerContext(context, prepared, args), token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is ResourceRequestException || ex is InvalidDataException || ex is TextPatternException)
            {
                var failure = !context.MayHaveDispatched && ex is ResourceRequestException conflict &&
                    conflict.ErrorCode == "target_conflict" && _id == ResourceMutationToolCatalog.Replace && Count(context).HasValue
                    ? _search.SourceChanged() : ex;
                var recovery = context.MayHaveDispatched ? null : Recovery(context, failure);
                return new ToolHandlerResult(context.MayHaveDispatched ? Result.Unknown(ex.Message) : Error(failure),
                    context.MayHaveDispatched ? ToolEffectEvidence.Unknown : ToolEffectEvidence.None,
                    recovery: recovery, resourceEvidence: RefreshSource(recovery, token));
            }
        }

        private PlanResourceToolHandler PlanOwner()
        {
            var authority = _gateway.Authority;
            var owner = new RNAssistant.Core.Storage.DocumentArtifactStore(authority.Store, authority.Revisions, authority.Payloads);
            return new PlanResourceToolHandler(_session, owner,
                target => PlanResourceToolHandler.ResolveCurrent(owner, _session, target), (context, source, whole) =>
                {
                    var accepted = _session.Messages.FirstOrDefault(m => m.AcceptedCallOrigin != null && m.ToolCallId == context.Execution.Call.Id);
                    if (accepted != null) PlanResourceToolHandler.RequireObservation(context, source, whole,
                        accepted.ResourceEvidence ?? new List<ResourceEvidence>());
                    else if (!_session.Artifacts.Any(artifact => artifact.Kind == ChatArtifactKinds.PlanDocument &&
                        ChatResourceUri.CreateArtifactRevision(_session, artifact).Uri == source.Resource.Reference.Uri &&
                        ChatResourceUri.CreateArtifactRevision(_session, artifact).Revision == source.Resource.Reference.Revision))
                        throw new ResourceRequestException("The editor's Plan revision is stale. Read the current Plan before saving.", "source_changed", false);
                });
        }

        private ResourceIdentity PatchEffectIdentity(ResourceIntentTarget selected, ResourceRef source)
        {
            if (selected.Descriptor.Kind == ChatArtifactKinds.Markdown)
            {
                string owner, artifactId; int revision;
                if (!ChatResourceUri.TryParseArtifactRevision(source, out owner, out artifactId, out revision))
                    throw new InvalidDataException("Markdown patch source has no exact snapshot identity.");
                return MarkdownDocumentIdentity.Identity(_session, MarkdownDocumentIdentity.LogicalId(artifactId));
            }
            if (selected.Descriptor.Kind != ChatHtmlResourceCatalog.FileKind) return source.Identity;
            return HtmlWorkspaceIdentity.MemberIdentity(_session,
                HtmlWorkspaceIdentity.LogicalId(selected.Descriptor.Metadata["revisionArtifactId"]),
                selected.Descriptor.Metadata["logicalMemberKey"]);
        }

        private ResourceIntentTarget ResolveTarget(string target, bool allowCreate = false)
        {
            // A dated note identifies one revision, even if another note has that literal title.
            var exactNote = ResourceGatewayService.IsDatedNoteTarget(target);
            try { return _gateway.ResolveIntentTarget(_session, target, allowUniqueBase: !exactNote); }
            catch (ResourceRequestException ex) when (allowCreate && !exactNote &&
                (ex.ErrorCode == "RESOURCE_NOT_FOUND" || ex.ErrorCode == "resource_not_found" || ex.ErrorCode == "resource_target_not_found"))
            {
                if (_id == ResourceMutationToolCatalog.Write && target.StartsWith("HTML file: ", StringComparison.Ordinal) &&
                    (!target.Contains(" in HTML workspace: ") || target.Contains(" in HTML snapshot: "))) throw;
                return null;
            }
        }

        private void RequireHtmlTarget(ResourceIntentTarget selected)
        {
            // Patch validates the same selection with its member head and candidate.
            if (selected != null && selected.Descriptor.Kind == ChatHtmlResourceCatalog.DataKind)
                _html.RequireCurrentSource(_session, selected);
        }

        private void RequireAbsent(string target)
        {
            if (ResolveTarget(target, allowCreate: true) != null)
                throw new InvalidDataException("The destination already exists: " + target);
        }

        private ResourceReadResult Read(ResourceRef reference, CancellationToken token)
        {
            var descriptor = _gateway.Resolve(_session, reference.Uri).Resource;
            var representation = descriptor.Representations.Contains(ResourceRepresentations.Source) ? ResourceRepresentations.Source : ResourceRepresentations.Text;
            var result = _gateway.ReadWhole(_session, new ResourceRef(reference.Uri), representation, token).Result;
            if (result.Text == null || !result.Complete) throw new InvalidDataException("Complete editable source is unavailable.");
            return result;
        }

        private void RequireObservation(ToolHandlerContext context, ResourceReadResult source, bool complete)
        {
            var accepted = _session.Messages.FirstOrDefault(m => m.AcceptedCallOrigin != null && m.ToolCallId == context.Execution.Call.Id);
            if (accepted == null) return; // Manual editor has its explicit owner guard.
            var evidence = CurrentEvidence(accepted.ResourceEvidence, source.Resource.Reference, source.Text);
            if (complete)
            {
                if (evidence.Any(e => e.Complete && e.Coverage.Kind == ResourceCoverageKinds.Whole)) return;
                long covered = 0;
                foreach (var e in evidence.Where(e => e.Coverage.Kind == ResourceCoverageKinds.CharacterRange).OrderBy(e => e.Coverage.Start))
                    if (e.Coverage.Start <= covered && e.Coverage.End.HasValue) covered = Math.Max(covered, e.Coverage.End.Value);
                if (covered == source.Text.Length && evidence.Any(e => e.Complete && e.Coverage.End == covered)) return;
            }
            else if (evidence.Length > 0) return;
            throw new ResourceRequestException(complete ? "core.write requires complete current source in model context; read it first." : "Read the current source before changing it.", "source_observation_required", false);
        }

        private ResourceEvidence[] CurrentEvidence(IEnumerable<ResourceEvidence> delivered, ResourceRef current, string source)
        {
            return (delivered ?? Enumerable.Empty<ResourceEvidence>()).Where(e =>
                (e.Resource.Uri == current.Uri && e.Resource.Revision == current.Revision) ||
                CurrentHtmlEvidence(e, current, source)).ToArray();
        }

        private bool CurrentHtmlEvidence(ResourceEvidence evidence, ResourceRef current, string source)
        {
            ResourceAddress before, after;
            if (evidence?.Resource == null || evidence.ContentSha256 != TextPatternEngine.Sha256(source) ||
                !ResourceUri.TryParse(evidence.Resource.Uri, out before) || !ResourceUri.TryParse(current.Uri, out after) ||
                before.Provider != "chat" || after.Provider != "chat" || before.Segments.Count != 8 || after.Segments.Count != 8 ||
                before.Segments[0] != after.Segments[0] || before.Segments[6] != "file" || after.Segments[6] != "file" ||
                before.Segments[7] != after.Segments[7] || HtmlWorkspaceIdentity.LogicalId(before.Segments[2]) == null ||
                HtmlWorkspaceIdentity.LogicalId(before.Segments[2]) != HtmlWorkspaceIdentity.LogicalId(after.Segments[2])) return false;
            return _gateway.Authority != null && new EvidenceStateReducer().Reduce(evidence,
                _gateway.Authority.CaptureMany(new[] { evidence.ScopeId })).State == EvidenceState.Current;
        }

        private List<Tuple<long, long>> CurrentVbaExcerptRanges(ChatMessage accepted, string text, ResourceRef reference, out bool stale)
        {
            stale = false;
            var observed = new List<Tuple<long, long>>();
            ResourceAddress current;
            if (!ResourceUri.TryParse(reference.Uri, out current) || current.Provider != "vba" || current.Segments.Count < 3) return observed;
            foreach (var evidence in accepted.ResourceEvidence ?? new List<ResourceEvidence>())
            {
                ResourceAddress address; int first, end;
                if (!ResourceUri.TryParse(evidence.Resource.Uri, out address) || address.Provider != "vba" || address.Segments.Count != 5 ||
                    address.Segments[0] != current.Segments[0] || address.Segments[1] != "module-lines" ||
                    VbaResourceProvider.ComponentIdentity(current.Segments[0], address.Segments[2]).Uri != current.Uri ||
                    !int.TryParse(address.Segments[3], out first) || !int.TryParse(address.Segments[4], out end)) continue;
                if (_gateway.Authority == null || new EvidenceStateReducer().Reduce(evidence,
                    _gateway.Authority.CaptureMany(new[] { evidence.ScopeId })).State != EvidenceState.Current)
                { stale = true; continue; }
                var excerpt = _gateway.ReadObservedText(evidence);
                if (excerpt == null) continue;
                var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                var live = string.Join("\n", lines.Skip(first - 1).Take(end - first));
                if (VbaTextCanonicalizer.NormalizeLiveCode(excerpt) == VbaTextCanonicalizer.NormalizeLiveCode(live))
                {
                    var beginOffset = TextEditPlan.Position(text, first, 1);
                    var endOffset = end > lines.Length ? text.Length : TextEditPlan.Position(text, end, 1);
                    observed.Add(Tuple.Create((long)beginOffset, (long)endOffset));
                }
            }
            return observed;
        }

        private void Route(ResourceMutationPrepared prepared, ResourceIntentTarget selected, IDictionary<string, object> input)
        {
            var target = prepared.Target;
            var args = prepared.RoutingArguments;
            if (_id == ResourceMutationToolCatalog.Restore && selected?.Descriptor.Kind == VbaResourceProvider.BackupKind)
            {
                prepared.Operation = VbaToolCatalog.RestoreBackup;
                prepared.OwnerSourceHash = null; // The backup is not the live target; restore pins its own before-state.
                args["target"] = selected.Target;
            }
            else if (target.StartsWith("VBA module: ", StringComparison.Ordinal))
            {
                if (_vba == null || !_vba.HostSupportsVba()) throw new InvalidDataException("VBA is unavailable in this host.");
                args["moduleName"] = selected?.Descriptor.Title ?? target.Substring(12);
                args["mode"] = prepared.Source == null ? "createOnly" : "updateOnly";
                args["componentType"] = Value(input, "resourceType") == "" || Value(input, "resourceType") == "text" ? "StdModule" : Value(input, "resourceType");
                string existingType;
                if (selected?.Descriptor.Metadata.TryGetValue("componentType", out existingType) == true)
                    args["componentType"] = existingType;
                prepared.Operation = _id == ResourceMutationToolCatalog.Write || _id == ResourceMutationToolCatalog.Patch ||
                    _id == ResourceMutationToolCatalog.Replace ? VbaToolCatalog.WriteModule :
                    _id == ResourceMutationToolCatalog.Delete ? VbaToolCatalog.DeleteModule :
                    _id == ResourceMutationToolCatalog.Move ? VbaToolCatalog.RenameModule :
                    _id == ResourceMutationToolCatalog.Restore ? VbaToolCatalog.RestoreBackup : null;
                if (_id == ResourceMutationToolCatalog.Copy)
                {
                    var destination = Value(input, "destination");
                    if (!destination.StartsWith("VBA module: ", StringComparison.Ordinal)) throw new InvalidDataException("Only same-project VBA component copies are supported.");
                    var componentType = selected.Descriptor.Metadata["componentType"];
                    if (componentType != "StdModule" && componentType != "ClassModule" && componentType != "MSForm")
                        throw new InvalidDataException("Document modules cannot be copied as ordinary components.");
                    prepared.Operation = VbaToolCatalog.WriteModule; prepared.OwnerSourceHash = null;
                    args["moduleName"] = destination.Substring(12); args["mode"] = "createOnly"; args["componentType"] = componentType;
                }
                if (_id == ResourceMutationToolCatalog.Move)
                {
                    var destination = Value(input, "destination");
                    if (!destination.StartsWith("VBA module: ", StringComparison.Ordinal)) throw new InvalidDataException("Only same-project VBA component rename is supported.");
                    args["newModuleName"] = destination.Substring(12);
                }

            }
            else if (target.StartsWith(ExcelResourceProvider.QueryPrefix, StringComparison.Ordinal))
            {
                if (selected == null || selected.Descriptor.Kind != ExcelResourceProvider.QueryKind)
                    throw new ResourceRequestException("Create a Power Query definition with excel.query.create before editing it.", "creation_target_invalid", false);
                if (_id != ResourceMutationToolCatalog.Write && _id != ResourceMutationToolCatalog.Patch && _id != ResourceMutationToolCatalog.Replace)
                    throw new ResourceRequestException("Power Query currently supports source patch/write; rename, copy, delete and restore are not published capabilities.", "unsupported_resource_operation", false);
                prepared.Operation = ExcelPowerQuerySourceToolHandler.Operation;
                args["queryName"] = ExcelResourceProvider.QueryNameFromTarget(selected.Target);
                args["expectedRevision"] = prepared.Source.Revision;
            }
            else if (_id == ResourceMutationToolCatalog.Delete && selected?.Descriptor.Kind == ChatHtmlResourceCatalog.DataKind)
            {
                prepared.Operation = HtmlWorkspaceToolCatalog.DeleteToolId;
                args["target"] = selected.Descriptor.Title;
                args["workspace"] = _html.WorkspaceTarget(_session, selected.Reference);
            }
            else if (target.StartsWith("HTML file: ", StringComparison.Ordinal))
            {
                args["path"] = selected?.Descriptor.Title ?? target.Substring(11).Split(new[] { " in HTML workspace: " }, StringSplitOptions.None)[0];
                args["workspace"] = selected != null ? _html.WorkspaceTarget(_session, selected.Reference) :
                    target.Substring(target.LastIndexOf(" in HTML workspace: ", StringComparison.Ordinal) + 4);
                prepared.Operation = _id == ResourceMutationToolCatalog.Write ? HtmlWorkspaceToolCatalog.WriteFileToolId :
                    _id == ResourceMutationToolCatalog.Patch || _id == ResourceMutationToolCatalog.Replace ? HtmlWorkspaceToolCatalog.ApplyPatchToolId :
                    _id == ResourceMutationToolCatalog.Delete ? HtmlWorkspaceToolCatalog.DeleteToolId : null;
                if (_id == ResourceMutationToolCatalog.Delete) args["target"] = args["path"];
            }
            else if (selected?.Descriptor.Kind == "prompt")
            {
                if (_prompts == null || !_prompts.CanUse) throw new InvalidDataException("Prompt settings are unavailable.");
                if (_id != ResourceMutationToolCatalog.Write && _id != ResourceMutationToolCatalog.Patch && _id != ResourceMutationToolCatalog.Replace)
                    throw new InvalidDataException("Prompt templates support source edits only.");
                prepared.Operation = PromptToolCatalog.SaveToolId;
                args["promptKey"] = ResourceUri.Parse(selected.Reference.Uri).Segments[1];
            }
            else if (selected?.Descriptor.Kind == "skill")
            {
                if (_skills == null || !_skills.CanUse) throw new InvalidDataException("Skill authoring is unavailable.");
                if (_id != ResourceMutationToolCatalog.Patch)
                    throw new InvalidDataException("Use core.patch to edit an existing custom skill body, or skills.upsert to change its metadata.");
                prepared.Operation = SkillAuthoringCatalog.UpsertToolId;
                args["id"] = ResourceUri.Parse(selected.Reference.Uri).Segments[1];
                args["mode"] = "updateOnly";
            }
            else if (selected?.Descriptor.Kind == "skill-reference" || selected == null && target.StartsWith("skill reference: ", StringComparison.Ordinal))
            {
                if (_skills == null || !_skills.CanUse) throw new InvalidDataException("Skill authoring is unavailable.");
                string skillId, path;
                if (selected != null)
                {
                    var address = ResourceUri.Parse(selected.Reference.Uri);
                    skillId = address.Segments[1]; path = "references/" + address.Segments[3];
                }
                else
                {
                    var parts = target.Substring(17).Split(new[] { " / " }, StringSplitOptions.None);
                    if (parts.Length != 2) throw new InvalidDataException("Use skill reference: <custom skill ID> / references/<name>.md.");
                    skillId = parts[0]; path = parts[1];
                    var skill = ResolveTarget("skill: " + skillId);
                    if (skill.Descriptor.Kind != "skill") throw new InvalidDataException("An existing custom skill is required.");
                }
                prepared.Operation = _id == ResourceMutationToolCatalog.Delete ? SkillAuthoringCatalog.ReferenceDeleteToolId :
                    _id == ResourceMutationToolCatalog.Write || _id == ResourceMutationToolCatalog.Patch || _id == ResourceMutationToolCatalog.Replace ? SkillAuthoringCatalog.ReferenceUpsertToolId : null;
                args["id"] = skillId; args["referencePath"] = path;
                if (_id != ResourceMutationToolCatalog.Delete) args["mode"] = selected == null ? "createOnly" : "updateOnly";
            }
            else if (selected?.Descriptor.Kind == ChatArtifactKinds.Markdown || target.StartsWith("note: ", StringComparison.Ordinal))
            {
                prepared.Operation = _id == ResourceMutationToolCatalog.Write || _id == ResourceMutationToolCatalog.Patch || _id == ResourceMutationToolCatalog.Replace
                    ? MarkdownDocumentToolCatalog.SaveToolId : _id == ResourceMutationToolCatalog.Restore ? MarkdownDocumentToolCatalog.RestoreToolId : null;
                if (selected != null) args["target"] = selected.Target;
                args["title"] = selected?.Descriptor.Title ?? target.Substring(6);
                string description;
                args["description"] = selected?.Descriptor.Metadata.TryGetValue("description", out description) == true ? description : Convert.ToString(args["title"]);
                if (_id == ResourceMutationToolCatalog.Restore)
                {
                    object version; if (!input.TryGetValue("version", out version) || version == null) throw new InvalidDataException("Select a version from the document history.");
                    args["version"] = version;
                }
            }
            else if (selected?.Descriptor.Kind == ChatArtifactKinds.File || target.StartsWith("file: ", StringComparison.Ordinal) ||
                _id == ResourceMutationToolCatalog.Copy && selected?.Descriptor.Kind == ChatArtifactKinds.Attachment)
            {
                prepared.Operation = _id == ResourceMutationToolCatalog.Write ? (selected == null ? AuthoredFileToolCatalog.CreateToolId : AuthoredFileToolCatalog.UpdateToolId) :
                    _id == ResourceMutationToolCatalog.Patch ? AuthoredFileToolCatalog.PatchToolId :
                    _id == ResourceMutationToolCatalog.Replace ? AuthoredFileToolCatalog.UpdateToolId :
                    _id == ResourceMutationToolCatalog.Copy ? AuthoredFileToolCatalog.CopyToolId : null;
                args["target"] = selected?.Target ?? target; args["name"] = selected?.Descriptor.Title ?? target.Substring(6);
                if (_id == ResourceMutationToolCatalog.Copy)
                {
                    var destination = Value(input, "destination");
                    if (!destination.StartsWith("file: ", StringComparison.Ordinal)) throw new InvalidDataException("Use a file: destination for an authored file copy.");
                    args["source"] = selected.Target; args["name"] = destination.Substring(6);
                }
            }
            if (prepared.Operation == null)
            {
                if (selected != null)
                    throw new ResourceRequestException("This resource target does not support the requested operation. Use an operation supported by its owner.",
                        "unsupported_resource_operation", false);
                if (_id == ResourceMutationToolCatalog.Write)
                {
                    var type = Value(input, "resourceType");
                    if (IsVbaComponentType(type))
                        throw new ResourceRequestException("A new VBA module needs an explicit owner prefix. Use target: \"VBA module: " +
                            (IsBareVbaModuleName(target) ? target : "Module1") + "\" and resourceType: " +
                            (string.Equals(type, "ClassModule", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(type, "MSForm", StringComparison.OrdinalIgnoreCase) ? type : "StdModule") + ". A bare name does not select VBA.",
                            "creation_target_invalid", false);
                    throw new ResourceRequestException("No supported resource owner matches this creation target. Use an explicit category such as " +
                        "\"VBA module: Module1\", \"HTML file: index.html in HTML workspace: <target>\", \"file: <name>\", or \"note: <title>\".",
                        "creation_target_invalid", false);
                }
                throw new InvalidDataException("This resource owner does not support the requested operation. Use an explicit editable source target.");
            }
        }

        private static bool IsBareVbaModuleName(string target)
        {
            return !string.IsNullOrWhiteSpace(target) && target.Length <= 31 &&
                (char.IsLetter(target[0]) || target[0] == '_') &&
                target.All(value => char.IsLetterOrDigit(value) || value == '_');
        }

        private static bool IsVbaComponentType(string value)
        {
            return string.Equals(value, "StdModule", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "ClassModule", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "MSForm", StringComparison.OrdinalIgnoreCase);
        }

        // Preview, candidate and owner arguments reuse this plan within a phase.
        // On confirmation, rebuild from the guarded live source instead of storing a second plan.
        private TextEditPlan BuildEditPlan(ResourceRef reference, ToolHandlerContext context, string source, int? count, CancellationToken token)
        {
            if (_id == ResourceMutationToolCatalog.Patch)
                return SourcePatch(source, reference, context, token);
            if (_id != ResourceMutationToolCatalog.Replace) return null;
            return TextEditPlan.Replace(source, Value(context.Arguments, "query"), Value(context.Arguments, "replacement"),
                Mode(context), Flag(context, "matchCase"), count, token);
        }

        private IDictionary<string, object> Arguments(ResourceMutationPrepared prepared, ToolHandlerContext context, string before, TextEditPlan plan)
        {
            var args = new Dictionary<string, object>(prepared.RoutingArguments);
            if (prepared.Operation == AuthoredFileToolCatalog.PatchToolId)
            {
                args["edits"] = TextPatch.FromArguments(context.Arguments);
                return args;
            }
            string content = null;
            if (_id == ResourceMutationToolCatalog.Write) content = Value(context.Arguments, "content");
            else if (_id == ResourceMutationToolCatalog.Copy && prepared.Operation == VbaToolCatalog.WriteModule) content = before;
            if (plan != null) { content = plan.Text; if (!PromptToolCatalog.Owns(prepared.Operation) && !SkillAuthoringCatalog.Owns(prepared.Operation)) args["resolvedTextEdits"] = plan.Edits; }
            if (content != null)
            {
                if (PromptToolCatalog.Owns(prepared.Operation)) args["value"] = content;
                else if (prepared.Operation == SkillAuthoringCatalog.UpsertToolId) args["bodyMarkdown"] = content;
                else if (prepared.Operation == SkillAuthoringCatalog.ReferenceUpsertToolId) args["referenceMarkdown"] = content;
                else { args["content"] = content; args["code"] = content; args["markdown"] = content; }
            }
            return args;
        }
        private TextEditPlan SourcePatch(string source, ResourceRef reference, ToolHandlerContext context, CancellationToken token)
        {
            ResourceAddress address;
            var vba = reference != null && ResourceUri.TryParse(reference.Uri, out address) && address.Provider == "vba";
            var patch = TextPatch.FromArguments(context.Arguments);
            var accepted = _session.Messages.FirstOrDefault(m => m.AcceptedCallOrigin != null && m.ToolCallId == context.Execution.Call.Id);
            if (accepted != null)
            {
                var delivered = accepted.ResourceEvidence ?? new List<ResourceEvidence>();
                var current = CurrentEvidence(delivered, reference, source);
                var ranges = TextPatch.Coverage(current);
                var staleExcerpt = false;
                if (ranges != null && vba)
                    ranges = ranges.Concat(CurrentVbaExcerptRanges(accepted, source, reference, out staleExcerpt)).ToArray();
                if (current.Length == 0 && ranges.Count == 0)
                {
                    if (staleExcerpt || delivered.Any(e => e.Resource.Uri == reference.Uri))
                        throw new ResourceRequestException("Source changed after the delivered read; read the relevant current lines before patching.", "source_changed", false);
                    throw new ResourceRequestException("Read the current source before changing it.", "source_observation_required", false);
                }
                patch = patch.WithCoverage(ranges);
            }
            return TextEditPlan.Patch(source, patch, token,
                vba ? (Func<string, string>)VbaTextCanonicalizer.NormalizeVbeComparableLine : null);
        }
        private IToolHandler Owner(ResourceMutationPrepared prepared)
        {
            var operation = prepared.Operation;
            if (PromptToolCatalog.Owns(operation)) return new PromptSaveToolHandler(_prompts, prepared.SourceHash);
            if (SkillAuthoringCatalog.Owns(operation)) return new SkillAuthoringToolHandler(operation, _skills, prepared.SourceHash);
            if (VbaToolCatalog.Owns(operation)) return new VbaToolHandler(operation, _vba, _host, _session, prepared.OwnerSourceHash);
            if (operation == ExcelPowerQuerySourceToolHandler.Operation)
                return new ExcelPowerQuerySourceToolHandler(_gateway, _host, _session, prepared.SourceHash);
            if (HtmlWorkspaceToolCatalog.Owns(operation)) return new HtmlWorkspaceToolHandler(operation, _session, _html);
            if (AuthoredFileToolCatalog.Owns(operation)) return new AuthoredFileToolHandler(_files, _session);
            if (MarkdownDocumentToolCatalog.Owns(operation)) return new MarkdownDocumentToolHandler(_markdown, _session);
            throw new InvalidDataException("Unsupported source owner.");
        }
        private static ToolHandlerContext OwnerContext(ToolHandlerContext context, ResourceMutationPrepared prepared, IDictionary<string, object> args)
        { return new ToolHandlerContext(context.Execution, args, prepared.OwnerState, context.MarkDispatchPossible,
            result => context.Complete(result), prepared.Operation); }
        private static string Value(IDictionary<string, object> args, string key) { object value; return args.TryGetValue(key, out value) ? Convert.ToString(value) : ""; }
        private static string Mode(ToolHandlerContext context) { var mode = Value(context.Arguments, "mode"); return mode.Length == 0 ? "literal" : mode; }
        private static bool Flag(ToolHandlerContext context, string key) { object value; return context.Arguments.TryGetValue(key, out value) && value != null && Convert.ToBoolean(value); }
        private static int? Count(ToolHandlerContext context)
        { object value; return context.Arguments.TryGetValue("expectedMatches", out value) && value != null ? (int?)Convert.ToInt32(value) : null; }
        private ToolRecoveryContract Recovery(ToolHandlerContext context, Exception error)
        {
            var code = (error as ResourceRequestException)?.ErrorCode;
            if (code == ResourceSearchObservation.RequiredCode)
                return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.MatchingSearch);
            if (code == "source_observation_required" || code == "observation_required" || code == "target_conflict" || code == "source_changed")
            {
                try
                {
                    var target = Value(context.Arguments, "target");
                    var current = ResolveTarget(target).Descriptor;
                    var view = current.Representations.Contains(ResourceRepresentations.Source) ? ResourceRepresentations.Source : ResourceRepresentations.Text;
                    return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.RefreshRequired,
                        current.Reference.Identity, view, ResourceGatewayService.IntentTarget(current),
                        readScope: _id == ResourceMutationToolCatalog.Write
                            ? ToolRecoveryReadScope.Whole : ToolRecoveryReadScope.RelevantLines);
                }
                catch (ResourceRequestException) { }
            }
            return new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.Replan);
        }
        private IReadOnlyList<ResourceEvidence> RefreshSource(ToolRecoveryContract recovery, CancellationToken token)
        {
            if (recovery?.RetryPolicy != ToolRetryPolicy.RefreshRequired || recovery.ResourceIdentity == null)
                return new ResourceEvidence[0];
            try
            {
                using (DocumentAccessGate.BeginOperation())
                {
                    var current = ResolveTarget(recovery.SemanticTarget);
                    if (!current.Reference.Identity.Equals(recovery.ResourceIdentity)) return new ResourceEvidence[0];
                    var read = _gateway.ReadAdaptiveText(_session, current.Reference, current.Descriptor, recovery.View, 16384, token).Result;
                    return _gateway.Evidence(_session, read).Where(e => recovery.ResourceIdentity.Equals(e.Resource.Identity) && e.View == recovery.View).ToArray();
                }
            }
            catch (Exception error) when (error is ResourceRequestException || error is IOException || error is InvalidOperationException)
            { return new ResourceEvidence[0]; } // Keep the original rejection; never guess a replacement target or retry a write.
        }
        private static Result Error(Exception error) { return Result.Error(error.Message, JsonConvert.SerializeObject(new ResourceMutationError { Code = error is ResourceRequestException resource ? resource.ErrorCode : error is TextPatternException text ? text.ErrorCode : "resource_mutation_conflict" })); }
        private sealed class ResourceMutationError { [JsonProperty("code")] public string Code { get; set; } }
    }
}
