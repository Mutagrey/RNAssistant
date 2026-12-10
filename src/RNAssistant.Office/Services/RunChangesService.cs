using RNAssistant.Core.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Contracts;

namespace RNAssistant.Office.Services
{
    internal sealed class RunChangesService
    {
        internal const int MaximumSourceCharacters = 128000;
        internal const int MaximumItems = 100;
        private const int MaximumTotalCharacters = 512000;
        private readonly Func<ChatArtifact, string> _read;
        private readonly Func<VbaMutationQueryRequest, VbaMutationQueryPage> _query;
        private readonly Func<string, VbaMutationDetail> _detail;
        private readonly ResourceAuthorityService _authority;

        public RunChangesService(Func<ChatArtifact, string> read,
            Func<VbaMutationQueryRequest, VbaMutationQueryPage> query, Func<string, VbaMutationDetail> detail,
            ResourceAuthorityService authority = null)
        { _read = read; _query = query; _detail = detail; _authority = authority; }

        internal static string ReadRetainedSource(ChatSession session, ChatArtifact artifact,
            Func<ChatSession, string, bool> hydrate, ResourceGatewayService gateway)
        {
            if (string.IsNullOrEmpty(artifact.DocumentAuthorityId))
            {
                if (!hydrate(session, artifact.Id)) throw new InvalidOperationException("Retained source is unavailable.");
                if (artifact.InlineText == null || artifact.InlineText.Length > MaximumSourceCharacters)
                    throw new InvalidOperationException("Complete retained source is unavailable within the limit.");
                var bytes = System.Text.Encoding.UTF8.GetBytes(artifact.InlineText);
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    var hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                    if (artifact.ContentByteLength != bytes.LongLength || !Same(artifact.ContentSha256, hash))
                        throw new InvalidOperationException("Retained source does not match its exact body reference.");
                }
                return artifact.InlineText;
            }
            var text = new System.Text.StringBuilder();
            string cursor = null;
            do
            {
                var read = gateway.Read(session, new ResourceReadRequest {
                    Reference = RNAssistant.Core.Services.ChatResourceUri.CreateArtifactRevision(session, artifact),
                    Representation = "text", Cursor = cursor, MaxChars = ResourceReadRequest.MaximumCharacters }).Result;
                if (read.Text == null) throw new InvalidOperationException("Retained source is unavailable.");
                text.Append(read.Text);
                if (text.Length > MaximumSourceCharacters) throw new InvalidOperationException("Source exceeds the comparison limit.");
                if (read.Complete) return text.ToString();
                if (string.IsNullOrEmpty(read.NextCursor) || read.NextCursor == cursor)
                    throw new InvalidOperationException("Incomplete retained source.");
                cursor = read.NextCursor;
            } while (true);
        }

        public RunChangesDto Read(ChatSession session, string runId, string toolCallId = null)
        {
            if (session == null || string.IsNullOrWhiteSpace(runId)) throw new ArgumentException("An exact chat/run is required.");
            var result = new RunChangesDto { ChatId = session.Id, RunId = runId, ToolCallId = toolCallId };
            if (!string.IsNullOrEmpty(toolCallId))
            {
                var patch = PatchChangesProjection.Read(session, runId, toolCallId, _authority?.Payloads,
                    (reference, maximum) => PatchChangesProjection.ReadSource(_authority, reference, maximum),
                    (reference, after, body) => PatchChangesProjection.ReadFragments(_authority, reference, after, body));
                if (patch != null) return patch;
            }
            var messages = session.Messages ?? new List<ChatMessage>();
            var callMessages = new HashSet<string>(messages.Where(m => m != null && Same(m.RunId, runId) &&
                (Same(m.ToolCallId, toolCallId) || Same(m.Activity?.ToolCallId, toolCallId)))
                .Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
            if (toolCallId != null && (string.IsNullOrWhiteSpace(toolCallId) || callMessages.Count == 0))
                throw new ArgumentException("The exact call does not belong to this chat/run.");
            var patchCalls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var patchArtifacts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (toolCallId == null)
            {
                var remainingPatch = MaximumTotalCharacters;
                foreach (var terminal in messages.Where(m => Same(m.RunId, runId) && m.ToolName == ResourceMutationToolCatalog.Patch &&
                    m.AcceptedCallOrigin == null && m.ToolResultProtocolVersion == RNAssistant.Core.ModelProtocol.ToolResultWire.CurrentVersion).Take(MaximumItems))
                {
                    if (patchCalls.Contains(terminal.ToolCallId)) continue;
                    var patch = PatchChangesProjection.Read(session, runId, terminal.ToolCallId, _authority?.Payloads,
                        (reference, maximum) => PatchChangesProjection.ReadSource(_authority, reference, maximum),
                        (reference, after, body) => PatchChangesProjection.ReadFragments(_authority, reference, after, body), remainingPatch);
                    if (patch == null) continue;
                    patchCalls.Add(terminal.ToolCallId);
                    result.EvidenceFound = true; result.Complete &= patch.Complete;
                    result.Diagnostic = result.Diagnostic ?? patch.Diagnostic;
                    foreach (var item in patch.Items)
                    {
                        if (result.Items.Count >= MaximumItems) { result.Complete = false; break; }
                        result.Items.Add(item);
                        remainingPatch -= (item.Before?.Length ?? 0) + (item.After?.Length ?? 0) + (item.IntendedAfter?.Length ?? 0) +
                            (item.Hunks?.Sum(h => h.Before.Length + h.After.Length) ?? 0);
                    }
                    foreach (var target in terminal.ResourceEffect?.Targets ?? new ResourceTargetEffect[0])
                        foreach (var reference in new[] { target.Source, target.After }.Concat(
                            (target.Effect?.Impacts ?? new ResourceImpact[0]).SelectMany(impact => new[] { impact.Before, impact.After })).Where(r => r != null))
                        {
                            var segments = ResourceUri.Parse(reference.Uri).Segments;
                            for (var i = 0; i + 1 < segments.Count; i++)
                                if (segments[i] == "artifact") patchArtifacts.Add(segments[i + 1]);
                        }
                }
            }
            var all = (session.Artifacts ?? new List<ChatArtifact>()).Where(a => a != null && !string.IsNullOrEmpty(a.Id))
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);
            var selected = all.Values.Where(a => Same(a.RunId, runId) && IsSource(a) && !patchArtifacts.Contains(a.Id) &&
                (toolCallId == null || callMessages.Contains(a.SourceMessageId))).ToList();
            result.EvidenceFound |= selected.Count > 0;
            // Collapse only linear parent chains belonging to this run. Never merge by title/time.
            var parents = new HashSet<string>(selected.Where(a => !string.IsNullOrEmpty(a.ParentArtifactId))
                .GroupBy(a => a.ParentArtifactId, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
                .Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
            var tips = selected.Where(a => !parents.Contains(a.Id)).OrderBy(a => a.CreatedUtc).ToList();
            if (tips.Count == 0 && selected.Count != 0) result.Complete = false;
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tip in tips.Take(MaximumItems))
            {
                var first = tip;
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { first.Id };
                ChatArtifact parent;
                while (!string.IsNullOrEmpty(first.ParentArtifactId) && all.TryGetValue(first.ParentArtifactId, out parent) &&
                    selected.Any(a => Same(a.Id, parent.Id)) && Same(parent.Kind, first.Kind) &&
                    selected.Count(a => Same(a.ParentArtifactId, parent.Id)) == 1 && visited.Add(parent.Id)) first = parent;
                covered.UnionWith(visited);
                all.TryGetValue(first.ParentArtifactId ?? "", out parent);
                try
                {
                    if (!string.IsNullOrEmpty(first.ParentArtifactId) && (parent == null || !Same(parent.Kind, first.Kind) || visited.Contains(parent.Id)))
                        throw new InvalidOperationException("Missing retained baseline.");
                    if (tip.Kind == ChatArtifactKinds.File && DocumentArtifactStore.FileEncoding(tip) != null &&
                        tip.ContentByteLength > MaximumSourceCharacters * 4L)
                    {
                        var hunks = visited.Select(id => all[id]).OrderBy(item => item.Revision)
                            .SelectMany(item => (JsonConvert.DeserializeObject<AuthoredFileMetadata>(item.MetadataJson ?? "{}")?.Changes ??
                                new List<AuthoredFileChange>()).Select(change => new RunTextHunkDto {
                                    Version = item.Revision, Offset = change.Offset, Removed = change.Removed,
                                    Inserted = change.Inserted, Before = change.Before, After = change.After }))
                            .Take(101).ToList();
                        if (hunks.Count > 100) throw new InvalidOperationException("The bounded file diff is incomplete.");
                        Add(result, new RunTextChangeDto { Id = tip.Id, Title = tip.Title, BeforeTitle = parent?.Title,
                            Scope = "Файл", BeforeExists = parent != null, AfterExists = true,
                            Availability = hunks.Count == 0 && parent == null ? "copied" : "hunks", Hunks = hunks });
                        continue;
                    }
                    var beforeExists = parent != null && !PlanDocumentService.IsTombstone(parent);
                    var afterExists = !PlanDocumentService.IsTombstone(tip);
                    var before = beforeExists ? ReadSource(parent) : null;
                    var after = afterExists ? ReadSource(tip) : "";
                    if (tip.Kind == ChatArtifactKinds.HtmlWorkspace)
                        AddWorkspace(result, tip.Id, before, after);
                    else
                        Add(result, new RunTextChangeDto { Id = tip.Id, Title = tip.Title, BeforeTitle = parent?.Title,
                            Scope = "Текст", BeforeExists = beforeExists, AfterExists = afterExists,
                            Before = before ?? "", After = after, Availability = "available" });
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException || ex is JsonException || ex is ArgumentException)
                { AddGap(result, tip.Id, tip.Title, "Текст", "unavailable"); }
            }
            if (tips.Count > MaximumItems || selected.Any(a => !covered.Contains(a.Id))) result.Complete = false;
            AddVba(result, session, runId, toolCallId, patchCalls);
            var remaining = MaximumTotalCharacters;
            foreach (var item in result.Items)
            {
                var length = (item.Before?.Length ?? 0) + (item.After?.Length ?? 0) + (item.IntendedAfter?.Length ?? 0) +
                    (item.Hunks?.Sum(hunk => (hunk.Before?.Length ?? 0) + (hunk.After?.Length ?? 0)) ?? 0);
                if (length > remaining)
                {
                    item.Before = item.After = item.IntendedAfter = null;
                    item.Hunks = null;
                    if (item.Availability != "unverified") item.Availability = "too_large";
                }
                else remaining -= length;
            }
            return result;
        }

        private string ReadSource(ChatArtifact artifact)
        {
            if (artifact.ContentByteLength > MaximumSourceCharacters * 4L)
                throw new InvalidOperationException("Source exceeds the comparison limit.");
            var source = _read(artifact);
            if (source == null || source.Length > MaximumSourceCharacters)
                throw new InvalidOperationException("Complete retained source is unavailable within the comparison limit.");
            return source;
        }

        private static bool IsSource(ChatArtifact artifact)
        {
            if (artifact.Kind == ChatArtifactKinds.HtmlWorkspace || artifact.Kind == ChatArtifactKinds.Markdown ||
                artifact.Kind == ChatArtifactKinds.PlanDocument) return true;
            // Uploads, extracted PDF/Office text, tool output and generated data snapshots are not authored source.
            if (artifact.Kind != ChatArtifactKinds.File) return false;
            var mime = (artifact.MimeType ?? "").Split(';')[0].Trim().ToLowerInvariant();
            return mime.StartsWith("text/", StringComparison.Ordinal) || mime == "application/json" ||
                mime == "application/javascript" || mime == "application/xml" || mime == "application/yaml";
        }

        private static Dictionary<string, HtmlWorkspaceFile> Files(string source)
        {
            if (source == null) return new Dictionary<string, HtmlWorkspaceFile>(StringComparer.Ordinal);
            var snapshot = JsonConvert.DeserializeObject<WorkspaceSource>(source);
            if (snapshot?.Files == null || snapshot.Files.Any(f => f == null || string.IsNullOrWhiteSpace(f.Id) || f.Content == null) ||
                snapshot.Files.GroupBy(f => f.Id, StringComparer.Ordinal).Any(g => g.Count() != 1))
                throw new InvalidOperationException("Incomplete workspace snapshot.");
            return snapshot.Files.ToDictionary(f => f.Id, StringComparer.Ordinal);
        }

        private sealed class WorkspaceSource
        {
            [JsonProperty("Files", Required = Required.Always)]
            public List<HtmlWorkspaceFile> Files { get; set; }
        }

        private static void AddWorkspace(RunChangesDto result, string id, string before, string after)
        {
            var oldFiles = Files(before);
            var newFiles = Files(after);
            foreach (var key in oldFiles.Keys.Union(newFiles.Keys, StringComparer.Ordinal))
            {
                HtmlWorkspaceFile oldFile, newFile;
                oldFiles.TryGetValue(key, out oldFile); newFiles.TryGetValue(key, out newFile);
                Add(result, new RunTextChangeDto { Id = id + ":" + key, Scope = "HTML-проект",
                    Title = newFile?.Path ?? oldFile?.Path, BeforeTitle = oldFile?.Path,
                    BeforeExists = oldFile != null, AfterExists = newFile != null,
                    Before = oldFile?.Content ?? "", After = newFile?.Content ?? "", Availability = "available" });
            }
        }

        private void AddVba(RunChangesDto result, ChatSession session, string runId, string toolCallId, ISet<string> patchCalls)
        {
            if (_query == null) return;
            var callRuns = (session.Messages ?? new List<ChatMessage>())
                .Where(m => m != null && m.ProtocolMessage && !string.IsNullOrEmpty(m.ToolCallId) && !string.IsNullOrEmpty(m.RunId))
                .GroupBy(m => m.ToolCallId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last().RunId, StringComparer.OrdinalIgnoreCase);
            var correlated = callRuns.Where(pair => Same(pair.Value, runId) && (toolCallId == null || Same(pair.Key, toolCallId))).Select(pair => pair.Key).ToList();
            if (correlated.Count > MaximumItems) result.Complete = false;
            VbaMutationQueryPage page;
            try { page = _query(new VbaMutationQueryRequest { RunId = runId, ToolCallId = toolCallId, PageSize = MaximumItems,
                CorrelatedToolCallIds = correlated.Take(MaximumItems).ToArray() }); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException)
            { AddGap(result, "vba-journal", "Журнал VBA недоступен", "VBA", "unavailable"); result.Complete = false; return; }
            if (page.HasMore) result.Complete = false;
            // All components in this diff share one publication history. Current heads are unnecessary.
            var publications = new Lazy<ResourceAuthoritySnapshot>(() => _authority.Store.CaptureAddressed(
                ResourceAuthorityScopeId.Document(new DocumentAuthorityId(session.DocumentAuthorityId)),
                Array.Empty<ResourceIdentity>()));
            var chains = new Dictionary<string, RunTextChangeDto>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in page.Rows.Where(r => !patchCalls.Contains(r.ToolCallId) && Same(r.SessionId, session.Id) && (toolCallId == null || Same(r.ToolCallId, toolCallId))).OrderBy(r => r.FirstSequence))
            {
                string callRun;
                if (!string.IsNullOrEmpty(row.ToolCallId) && callRuns.TryGetValue(row.ToolCallId, out callRun) && !Same(callRun, runId)) continue;
                result.EvidenceFound = true;
                if (result.Items.Count >= MaximumItems) { result.Complete = false; break; }
                if (row.ComponentCount > MaximumItems)
                { AddGap(result, row.MutationId, row.ModuleName ?? "Пакет VBA", "VBA", "too_large"); chains.Clear(); continue; }
                VbaMutationDetail detail;
                try { detail = _detail(row.MutationId); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException || ex is ArgumentException)
                { AddGap(result, row.MutationId, row.ModuleName ?? "Пакет VBA", "VBA", "unavailable"); chains.Clear(); continue; }
                if (Same(detail.Operation, "rename") && detail.Components.Count == 2)
                {
                    var oldName = detail.Components.FirstOrDefault(c => c.BeforeExists && !c.IntendedAfterExists);
                    var newName = detail.Components.FirstOrDefault(c => !c.BeforeExists && c.IntendedAfterExists);
                    var renamedSource = newName == null ? null : VbaAfterSource(session, runId, row, newName, publications);
                    if (oldName != null && newName != null &&
                        !(MatchesExactState(oldName, false) && MatchesExactState(newName, false)) &&
                        !(oldName.ActualExists == false && newName.ActualExists == true && renamedSource != null))
                    {
                        AddIntendedPreview(result, row.MutationId, newName.ModuleName,
                            true, oldName.BeforeCode, true, newName.IntendedAfterCode, oldName.ModuleName);
                        chains.Remove(oldName.ModuleName); chains.Remove(newName.ModuleName);
                        continue;
                    }
                    if (oldName != null && newName != null && oldName.ActualExists == false &&
                        newName.ActualExists == true && oldName.BeforeCode != null && renamedSource != null)
                    {
                        RunTextChangeDto prior;
                        if (chains.TryGetValue(oldName.ModuleName, out prior) && prior.AfterExists && prior.After == oldName.BeforeCode)
                        {
                            prior.BeforeTitle = prior.BeforeTitle ?? oldName.ModuleName;
                            prior.Title = newName.ModuleName; prior.After = renamedSource;
                        }
                        else
                        {
                            prior = new RunTextChangeDto { Id = row.MutationId, Title = newName.ModuleName,
                                BeforeTitle = oldName.ModuleName, Scope = "VBA", BeforeExists = true, AfterExists = true,
                                Before = oldName.BeforeCode, After = renamedSource, Availability = "available" };
                            Add(result, prior);
                        }
                        chains.Remove(oldName.ModuleName); chains[newName.ModuleName] = prior;
                        continue;
                    }
                }
                foreach (var component in detail.Components)
                {
                    var key = component.ModuleName ?? "VBA";
                    var exactBefore = MatchesExactState(component, false);
                    if (exactBefore) continue;
                    var after = VbaAfterSource(session, runId, row, component, publications);
                    if (after == null)
                    {
                        AddIntendedPreview(result, row.MutationId + ":" + key, key,
                            component.BeforeExists, component.BeforeCode,
                            component.IntendedAfterExists, component.IntendedAfterCode);
                        chains.Remove(key); continue;
                    }
                    var change = new RunTextChangeDto { Id = row.MutationId + ":" + key, Title = key, Scope = "VBA",
                        BeforeExists = component.BeforeExists, AfterExists = component.ActualExists == true,
                        Before = component.BeforeExists ? component.BeforeCode : "",
                        After = after, Availability = "available" };
                    if (change.Before == null || change.After == null || change.Before.Length > MaximumSourceCharacters || change.After.Length > MaximumSourceCharacters)
                    { AddGap(result, change.Id, key, "VBA", "unavailable"); chains.Remove(key); continue; }
                    RunTextChangeDto prior;
                    if (chains.TryGetValue(key, out prior) && prior.AfterExists == change.BeforeExists && prior.After == change.Before)
                    { prior.After = change.After; prior.AfterExists = change.AfterExists; }
                    else { Add(result, change); chains[key] = change; }
                }
            }
            result.Items.RemoveAll(item => item.Availability == "available" && item.BeforeExists == item.AfterExists &&
                item.Before == item.After && (item.BeforeTitle == null || item.BeforeTitle == item.Title));
        }

        private static bool MatchesExactState(VbaMutationComponentDetail component, bool intended)
        {
            var exists = intended ? component.IntendedAfterExists : component.BeforeExists;
            var hash = intended ? component.IntendedAfterCodeSha256 : component.BeforeCodeSha256;
            return component.ActualExists == exists && (!exists || Same(component.ActualCodeSha256, hash));
        }

        private string VbaAfterSource(ChatSession session, string runId, VbaMutationQueryRow row,
            VbaMutationComponentDetail component, Lazy<ResourceAuthoritySnapshot> publications)
        {
            // Read the exact publication of this call, never the current Office/authority head.
            // A comparable hash alone cannot turn planned text into captured source.
            if (_authority?.Payloads != null && component.ActualExists == true &&
                !string.IsNullOrWhiteSpace(session.DocumentAuthorityId) && !string.IsNullOrWhiteSpace(row.ToolCallId))
            {
                try
                {
                    var commitIds = (session.Messages ?? new List<ChatMessage>())
                        .Where(m => m != null && m.RunId == runId && m.ToolCallId == row.ToolCallId &&
                            ToolResultHistoryReader.TryReadHeader(m, out _) && !string.IsNullOrEmpty(m.AuthorityCommitId))
                        .Select(m => m.AuthorityCommitId).Distinct(StringComparer.Ordinal).ToArray();
                    if (commitIds.Length == 1)
                    {
                        var snapshot = publications.Value;
                        var commit = snapshot.Commits.SingleOrDefault(c => c.CommitId == commitIds[0]);
                        var identity = VbaResourceProvider.ComponentIdentity(session.DocumentAuthorityId, component.ModuleName);
                        var impacts = commit?.Effect?.Impacts.Where(i => i.Identity.Equals(identity) &&
                            i.Relation == ResourceImpactRelation.Exact && i.After?.IsExact == true).ToArray();
                        if (impacts?.Length == 1)
                        {
                            var exact = impacts[0].After;
                            var metadata = _authority.RequirePublished(snapshot, exact);
                            var view = _authority.Revisions.GetView(snapshot.ScopeId, exact, ResourceRepresentations.Source);
                            if (Same(metadata.ContentSha256, component.ActualCodeSha256) &&
                                Same(view?.ContentSha256, component.ActualCodeSha256) &&
                                view?.Coverage.Kind == ResourceCoverageKinds.Whole && view.Payload != null &&
                                view.Payload.ByteLength <= MaximumSourceCharacters * 4L)
                            {
                                var code = _authority.Payloads.ReadText(view.Payload.ToBlobReference());
                                if (code != null && code.Length <= MaximumSourceCharacters &&
                                    Same(VbaTextCanonicalizer.LiveCodeSha256(code), component.ActualCodeSha256)) return code;
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.IO.IOException || ex is ArgumentException)
                { /* Missing retained evidence leaves the journal-backed preview available. */ }
            }
            return MatchesExactState(component, true)
                ? component.IntendedAfterExists ? component.IntendedAfterCode : ""
                : null;
        }

        private static void AddIntendedPreview(RunChangesDto result, string id, string title,
            bool beforeExists, string before, bool intendedExists, string intended, string beforeTitle = null)
        {
            before = beforeExists ? before : "";
            intended = intendedExists ? intended : "";
            var complete = before != null && intended != null &&
                before.Length <= MaximumSourceCharacters && intended.Length <= MaximumSourceCharacters;
            Add(result, new RunTextChangeDto { Id = id, Title = title, BeforeTitle = beforeTitle, Scope = "VBA",
                BeforeExists = beforeExists, Before = complete ? before : null,
                IntendedAfterExists = intendedExists, IntendedAfter = complete ? intended : null,
                Availability = "unverified" });
        }

        private static void Add(RunChangesDto result, RunTextChangeDto item)
        {
            if (item.Availability == "available" && item.BeforeExists == item.AfterExists && item.Before == item.After &&
                (item.BeforeTitle == null || item.BeforeTitle == item.Title)) return;
            if (result.Items.Count >= MaximumItems) { result.Complete = false; return; }
            result.Items.Add(item);
        }
        private static void AddGap(RunChangesDto result, string id, string title, string scope, string availability)
        { Add(result, new RunTextChangeDto { Id = id, Title = title, Scope = scope, Availability = availability }); }
        private static bool Same(string a, string b)
        { return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
