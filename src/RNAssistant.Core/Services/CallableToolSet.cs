using RNAssistant.Core.Tools;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Llm;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Services
{
    // Model-visible callable membership for a request. Execution authority remains
    // the immutable ToolPackSnapshot captured by ConversationKernelAdapter.
    public sealed class CallableToolSet
    {
        private readonly string _mode;
        private readonly string _host;
        private readonly string _runId;
        private readonly IReadOnlyList<ToolCatalogEntry> _catalog;
        private readonly IDictionary<string, ToolCatalogEntry> _catalogById;
        private readonly CallableToolProfile _profile;
        private readonly Func<IReadOnlyList<ToolCatalogEntry>, string> _revision;
        private readonly HashSet<string> _coreIds;
        private readonly List<string> _optionalIds = new List<string>();
        private readonly HashSet<string> _optionalSet = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _pendingIds = new List<string>();
        private readonly HashSet<string> _pendingSet = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unavailableIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _argumentSummaries = new Dictionary<string, string>(StringComparer.Ordinal);
        private string _restorationFailureCode;

        private CallableToolSet(
            string mode,
            string host,
            string runId,
            IReadOnlyList<ToolCatalogEntry> catalog, CallableToolProfile profile,
            Func<IReadOnlyList<ToolCatalogEntry>, string> revision)
        {
            _mode = RNAssistant.Core.Services.ConversationRunPolicy.For(mode).Mode;
            _host = host ?? string.Empty;
            _runId = runId ?? string.Empty;
            _catalog = (catalog ?? new ToolCatalogEntry[0])
                .Where(tool => tool != null && !string.IsNullOrWhiteSpace(tool.Id))
                .GroupBy(tool => tool.Id, StringComparer.Ordinal)
                .Select(group => group.First().Clone())
                .OrderBy(tool => tool.Id, StringComparer.Ordinal)
                .ToArray();
            _catalogById = _catalog.ToDictionary(tool => tool.Id, StringComparer.Ordinal);
            _profile = profile ?? throw new ArgumentNullException(nameof(profile));
            _revision = revision ?? throw new ArgumentNullException(nameof(revision));
            _coreIds = new HashSet<string>(_profile.Select(_catalog).Select(tool => tool.Id), StringComparer.Ordinal);
        }

        public static CallableToolSet Create(
            string mode,
            string host,
            string runId,
            IReadOnlyList<ToolCatalogEntry> catalog,
            CallableToolProfile profile, Func<IReadOnlyList<ToolCatalogEntry>, string> revision,
            IReadOnlyList<ToolPackExtensionEventData> restoredAdmissions = null)
        {
            var pack = new CallableToolSet(mode, host, runId, catalog, profile, revision);
            if (restoredAdmissions != null && restoredAdmissions.Count > 0)
                pack.Restore(restoredAdmissions);
            return pack;
        }

        public IReadOnlyList<ToolCatalogEntry> Tools
        {
            get { return ToolsFor(_optionalIds); }
        }

        public IReadOnlyList<ToolCatalogEntry> Catalog
        {
            get { return _catalog; }
        }

        public int OptionalSchemaCount
        {
            get { return _optionalIds.Count; }
        }

        public string Revision
        {
            get { return SnapshotRevision(Tools); }
        }

        public ChatMessage RestorationStateMessage
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_restorationFailureCode)) return null;
                return new ChatMessage
                {
                    Role = "user",
                    ProtocolMessage = true,
                    Content = new JObject
                    {
                        ["type"] = "tool_pack_state",
                        ["stage"] = "restore",
                        ["restored"] = false,
                        ["code"] = _restorationFailureCode,
                        ["unavailableSchemas"] = new JArray(_unavailableIds.OrderBy(id => id, StringComparer.Ordinal)),
                        ["instruction"] = "Some prior optional admissions changed or are incompatible. Only tools offered in this request are callable; unchanged exact admissions remain available. Read and admit any still-needed unavailable tool again. Raw schema history grants no authority."
                    }.ToString(Formatting.None)
                };
            }
        }

        public JObject CapabilityContext(IEnumerable<SkillDefinition> skills)
        {
            return CapabilityContext(skills, Tools);
        }

        public JObject CapabilityContext(
            IEnumerable<SkillDefinition> skills,
            IReadOnlyList<ToolCatalogEntry> callableTools)
        {
            var result = CapabilityCatalogService.BuildPromptCatalog(_catalog, skills, callableTools);
            if (!string.IsNullOrWhiteSpace(_restorationFailureCode))
                result["reconstructionStatus"] = _optionalIds.Count == 0 ? "invalidated_to_core" : "partially_restored";
            return result;
        }

        public string RevisionFor(IReadOnlyList<ToolCatalogEntry> tools)
        {
            return SnapshotRevision(tools);
        }

        // The catalog is frozen for this pack. Cache only the descriptor projection.
        // Recheck membership, revoked pins and the available space on every request.
        internal IDictionary<string, string> CompactOffers(ISet<string> full, AppSettings settings)
        {
            var offers = new Dictionary<string, string>(StringComparer.Ordinal);
            if (AgentResponseModes.Normalize(settings?.AgentResponseMode) != AgentResponseModes.JsonObject ||
                !full.Contains(CapabilityToolCatalog.ReadToolId) ||
                (_restorationFailureCode != null && _unavailableIds.Count == 0))
                return offers;

            // Bound the extra argument text over the existing ID index. The complete
            // rendered request still goes through normal context budget admission.
            var remaining = ModelContextBudget.InputBudgetTokens(settings) / 24;
            foreach (var tool in _catalog)
            {
                if (full.Contains(tool.Id) || _unavailableIds.Contains(tool.Id) || !tool.BuiltIn ||
                    tool.Exposure != ToolExposure.Direct || tool.Policy == null || tool.Policy.ExecutesCode ||
                    tool.Policy.ExecutionClass == ToolExecutionClass.OpaqueAction) continue;
                if (!_argumentSummaries.TryGetValue(tool.Id, out var summary))
                {
                    summary = ToolSchemaSupport.CompactArguments(tool);
                    _argumentSummaries.Add(tool.Id, summary);
                }
                if (summary == null) continue;
                var cost = ModelContextBudget.EstimateTextTokens(summary, settings);
                if (cost > remaining) continue;
                offers.Add(tool.Id, summary);
                remaining -= cost;
            }
            return offers;
        }

        public bool StageReadResult(ChatMessage message)
        {
            // Raw read evidence proves only that a descriptor was returned. It is
            // never replay authority for a prior admission decision; only a typed
            // durable extension event can reconstruct model-visible membership.
            if (message == null || string.IsNullOrWhiteSpace(_runId) ||
                !string.Equals(message.RunId, _runId, StringComparison.Ordinal)) return false;
            string id;
            if (!TryReadEvidence(message, out id) || _catalogById[id].Exposure == ToolExposure.Skill || _coreIds.Contains(id) || _optionalSet.Contains(id) ||
                !_pendingSet.Add(id)) return false;
            _pendingIds.Add(id);
            return true;
        }

        public ToolPackAdmission PreparePending(
            Func<IReadOnlyList<ToolCatalogEntry>, ChatMessage, bool> canPublish)
        {
            if (_pendingIds.Count == 0) return null;

            var requested = _pendingIds.ToArray();
            var previousRevision = Revision;
            var candidateIds = _optionalIds.Concat(requested).ToArray();
            var candidateTools = ToolsFor(candidateIds);
            var candidateRevision = SnapshotRevision(candidateTools);
            var acceptedMessage = BuildStateMessage(
                requested, true, null, previousRevision, candidateRevision, candidateIds);
            var admitted = canPublish != null && canPublish(candidateTools, acceptedMessage);

            if (admitted) return Admission(true, requested, previousRevision,
                candidateRevision, acceptedMessage, null);

            var rejectedMessage = BuildStateMessage(
                requested,
                false,
                "tool_pack_budget_exceeded",
                previousRevision,
                previousRevision,
                _optionalIds);
            return Admission(false, requested, previousRevision,
                previousRevision, rejectedMessage, "tool_pack_budget_exceeded");
        }

        public void Publish(ToolPackAdmission admission)
        {
            if (admission == null) return;
            if (!string.Equals(Revision, admission.PreviousRevision, StringComparison.Ordinal) ||
                !_pendingIds.SequenceEqual(admission.RequestedIds, StringComparer.Ordinal))
            {
                throw new InvalidOperationException("Tool-pack admission no longer matches the pending extension.");
            }

            if (admission.Admitted)
            {
                var candidateRevision = SnapshotRevision(ToolsFor(_optionalIds.Concat(admission.RequestedIds)));
                if (!string.Equals(candidateRevision, admission.Revision, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Durable tool-pack admission does not match the pending candidate.");
                }
                foreach (var id in admission.RequestedIds)
                {
                    if (_optionalSet.Add(id)) _optionalIds.Add(id);
                    _unavailableIds.Remove(id);
                }
                _restorationFailureCode = _unavailableIds.Count == 0 ? null : "tool_pack_bindings_changed";
            }
            _pendingIds.Clear();
            _pendingSet.Clear();
        }

        private ToolPackAdmission Admission(
            bool admitted,
            IReadOnlyList<string> requestedIds,
            string previousRevision,
            string revision,
            ChatMessage stateMessage,
            string code)
        {
            return new ToolPackAdmission(
                admitted,
                requestedIds,
                previousRevision,
                revision,
                stateMessage,
                new ToolPackExtensionEventData
                {
                    Mode = _mode,
                    Host = _host,
                    Profile = _profile.Id,
                    CatalogRevision = CapabilityCatalogService.ToolCatalogRevision(_catalog),
                    PreviousSnapshotRevision = previousRevision,
                    SnapshotRevision = revision,
                    Admitted = admitted,
                    Code = code,
                    RequestedSchemas = SchemaRevisionRecords(requestedIds)
                });
        }

        private void Restore(IEnumerable<ToolPackExtensionEventData> admissions)
        {
            foreach (var admission in admissions ?? new ToolPackExtensionEventData[0])
            {
                if (!ValidAdmissionEnvelope(admission))
                {
                    ResetRestoration(admission != null && admission.ContractVersion != ToolPackExtensionEventData.CurrentContractVersion
                        ? "tool_pack_contract_changed" : "tool_pack_admission_invalid");
                    continue;
                }
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (admission.RequestedSchemas.Count == 0 || admission.RequestedSchemas.Any(reference =>
                    reference == null || string.IsNullOrWhiteSpace(reference.Id) || !seen.Add(reference.Id) ||
                    string.IsNullOrWhiteSpace(reference.Revision) || reference.Revision.Length != 64 ||
                    reference.Revision.Any(character => !Uri.IsHexDigit(character))))
                {
                    ResetRestoration("tool_pack_admission_invalid");
                    continue;
                }
                // Replay only exact admitted registrations. The current Core/catalog
                // may have changed independently; neither grants optional membership.
                // Later admissions replace earlier pins for the same id, never fall
                // back to an older compatible version after a later pin is revoked.
                foreach (var reference in admission.RequestedSchemas)
                {
                    _optionalSet.Remove(reference.Id);
                    _optionalIds.Remove(reference.Id);
                    _unavailableIds.Remove(reference.Id);
                    if (_coreIds.Contains(reference.Id)) continue;
                    ToolCatalogEntry tool;
                    if (!_catalogById.TryGetValue(reference.Id, out tool) || tool.Exposure == ToolExposure.Skill ||
                        !string.Equals(reference.Revision, RegistrationRevision(tool), StringComparison.Ordinal))
                    {
                        _unavailableIds.Add(reference.Id);
                        continue;
                    }
                    _optionalSet.Add(reference.Id);
                    _optionalIds.Add(reference.Id);
                }
                _restorationFailureCode = _unavailableIds.Count == 0 ? null : "tool_pack_bindings_changed";
            }
        }

        private void ResetRestoration(string code)
        {
            _optionalIds.Clear();
            _optionalSet.Clear();
            _unavailableIds.Clear();
            _restorationFailureCode = code;
        }

        private bool ValidAdmissionEnvelope(ToolPackExtensionEventData admission)
        {
            return admission != null &&
                admission.ContractVersion == ToolPackExtensionEventData.CurrentContractVersion &&
                admission.Admitted &&
                string.Equals(admission.Mode, _mode, StringComparison.Ordinal) &&
                string.Equals(admission.Host ?? string.Empty, _host, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(admission.Profile, _profile.Id, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(admission.PreviousSnapshotRevision) &&
                !string.IsNullOrWhiteSpace(admission.SnapshotRevision) &&
                admission.RequestedSchemas != null;
        }

        private IReadOnlyList<ToolCatalogEntry> ToolsFor(IEnumerable<string> optionalIds)
        {
            return _profile.Select(_catalog, optionalIds);
        }

        private ChatMessage BuildStateMessage(
            IEnumerable<string> requested,
            bool admitted,
            string code,
            string previousRevision,
            string revision,
            IEnumerable<string> optionalIds)
        {
            var requestedIds = (requested ?? new string[0]).ToArray();
            return new ChatMessage
            {
                Role = "user",
                ProtocolMessage = true,
                Content = new JObject
                {
                    ["type"] = "tool_pack_state",
                    ["requestedSchemas"] = admitted
                        ? (JToken)new JArray(requestedIds)
                        : JValue.CreateNull(),
                    ["requestedSchemaCount"] = requestedIds.Length,
                    ["admitted"] = admitted,
                    ["code"] = code == null ? JValue.CreateNull() : (JToken)new JValue(code),
                    ["activeOptionalSchemas"] = admitted
                        ? (JToken)SchemaRefs(optionalIds)
                        : JValue.CreateNull(),
                    ["instruction"] = admitted
                        ? "The requested exact schemas are callable from this model step. Unchanged schemas can be reused in later turns of this chat after exact validation and budget admission; no schema was evicted in this turn."
                        : "The requested schemas were not added because the complete next request would exceed its input budget. Existing schemas remain callable and no schema was evicted. Use only tools offered in the current request."
                }.ToString(Formatting.None)
            };
        }

        private JArray SchemaRefs(IEnumerable<string> ids)
        {
            return new JArray((ids ?? new string[0])
                .Where(id => _catalogById.ContainsKey(id))
                .OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => new JObject
                {
                    ["id"] = id
                }));
        }

        private List<ToolPackSchemaRevision> SchemaRevisionRecords(IEnumerable<string> ids)
        {
            return (ids ?? new string[0])
                .Where(id => _catalogById.ContainsKey(id))
                .OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => new ToolPackSchemaRevision
                {
                    Id = id,
                    Revision = RegistrationRevision(_catalogById[id])
                })
                .ToList();
        }

        private string SnapshotRevision(IReadOnlyList<ToolCatalogEntry> tools)
        {
            return _revision(tools);
        }

        private string RegistrationRevision(ToolCatalogEntry tool)
        {
            return SnapshotRevision(new[] { tool });
        }

        private bool TryReadEvidence(ChatMessage message, out string id)
        {
            id = null;
            RNAssistant.Core.ModelProtocol.ToolResultWireReadResult result;
            string error;
            if (!string.Equals(message.ToolName, CapabilityToolCatalog.ReadToolId, StringComparison.Ordinal) ||
                !ToolResultHistoryReader.TryRead(message, out result, out error) ||
                result.Result.Status != RNAssistant.Core.Tools.Contracts.ToolResultStatus.Ok ||
                !string.Equals(result.Name, CapabilityToolCatalog.ReadToolId, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(result.Result.DataJson)) return false;
            JObject data;
            try
            {
                data = JsonConvert.DeserializeObject<JToken>(result.Result.DataJson,
                    new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }) as JObject;
            }
            catch (JsonException)
            {
                return false;
            }
            if (data == null ||
                data["kind"]?.Type != JTokenType.String || (string)data["kind"] != "tool-schema" ||
                data["loaded"]?.Type != JTokenType.Boolean || !(bool)data["loaded"] ||
                data["complete"]?.Type != JTokenType.Boolean || !(bool)data["complete"] ||
                data["truncated"]?.Type != JTokenType.Boolean || (bool)data["truncated"] ||
                data["id"]?.Type != JTokenType.String || data["revision"]?.Type != JTokenType.String)
            {
                return false;
            }
            id = (string)data["id"];
            ToolCatalogEntry tool;
            if (string.IsNullOrWhiteSpace(id) || !_catalogById.TryGetValue(id, out tool) ||
                !string.Equals(id, tool.Id, StringComparison.Ordinal)) return false;
            if (!string.Equals((string)data["revision"], CapabilityCatalogService.Revision(tool), StringComparison.Ordinal)) return false;
            var descriptor = data["descriptor"] as JObject;
            return descriptor != null && JToken.DeepEquals(descriptor, CapabilityCatalogService.Descriptor(tool));
        }


    }

    public sealed class ToolPackAdmission
    {
        public bool Admitted { get; private set; }
        public IReadOnlyList<string> RequestedIds { get; private set; }
        public string PreviousRevision { get; private set; }
        public string Revision { get; private set; }
        public ChatMessage StateMessage { get; private set; }
        public ToolPackExtensionEventData EventData { get; private set; }

        public ToolPackAdmission(bool admitted, IReadOnlyList<string> requestedIds,
            string previousRevision, string revision, ChatMessage stateMessage,
            ToolPackExtensionEventData eventData)
        {
            Admitted = admitted;
            RequestedIds = requestedIds ?? new string[0];
            PreviousRevision = previousRevision ?? string.Empty;
            Revision = revision ?? string.Empty;
            StateMessage = stateMessage;
            EventData = eventData;
        }
    }
}
