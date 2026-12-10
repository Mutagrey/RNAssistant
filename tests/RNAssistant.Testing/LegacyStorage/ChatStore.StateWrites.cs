using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    public sealed partial class ChatStore
    {
        private static readonly JsonSerializerSettings ProjectionJsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new ChatProjectionContractResolver(),
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };
        private static readonly JsonSerializerSettings RuntimeProjectionJsonSettings = new JsonSerializerSettings
        {
            ContractResolver = new ChatProjectionContractResolver(false),
            DateTimeZoneHandling = DateTimeZoneHandling.Utc
        };
        private static readonly string[] MetadataProperties =
        {
            "FormatVersion", "ReferenceContractVersion", "Id", "ParentSessionId", "ParentSessionRevision", "ForkedThroughMessageId", "ResourceCopies",
            "Host", "DocumentKey", "PreviousDocumentKeys", "DocumentTitle", "DocumentPath", "DocumentAuthorityId", "LastContextReceipt",
            "Title", "TitleAssignedByAgent", "AgentCreation", "Model", "Mode", "MutationPolicy", "ReasoningEnabled", "CreatedUtc", "UpdatedUtc", "ArtifactLinks"
        };

        private JObject ToProjectionToken(ChatSession session, bool includeMessages = true)
        {
            ArtifactWorkingSet.Validate(session);
            var root = JObject.FromObject(session, JsonSerializer.Create(includeMessages
                ? ProjectionJsonSettings : RuntimeProjectionJsonSettings));
            // Document artifacts and workspace Plans are reconstructed from exact refs.
            // The conversation never becomes a second owner of artifact metadata.
            root["Artifacts"] = new JArray(((JArray)root["Artifacts"] ?? new JArray()).Where(item =>
                string.IsNullOrWhiteSpace((string)item["DocumentAuthorityId"]) &&
                string.IsNullOrWhiteSpace((string)item["WorkspaceId"])));
            RuntimePayloadService.ExternalizeProjection(root, _blobs);
            return root;
        }

        private static List<SessionOperation> BuildStateOperations(JObject before, JObject after)
        {
            var operations = new List<SessionOperation>();

            var metadata = new JObject();
            foreach (var property in MetadataProperties)
            {
                if (!JToken.DeepEquals(before[property], after[property]))
                {
                    metadata[property] = after[property] == null ? JValue.CreateNull() : after[property].DeepClone();
                }
            }
            if (metadata.HasValues) operations.Add(Operation(SessionOperationTypes.SessionMetadataSet, metadata));

            AddSetOperation(operations, before, after, "Context", SessionOperationTypes.ContextSet);
            AddRunOperation(operations, before["LastRun"], after["LastRun"]);
            AddListOperations(operations, before, after, "Artifacts", "Id",
                SessionOperationTypes.ArtifactRevisionCreated, SessionOperationTypes.ArtifactRemove, SessionOperationTypes.ArtifactsReorder);

            var active = new JObject();
            foreach (var property in new[] { "ActiveContextCheckpointId", "ActiveHtmlArtifactId", "ActiveTaskListArtifactId", "ActivePlanDocumentArtifactId" })
            {
                if (!JToken.DeepEquals(before[property], after[property]))
                {
                    active[property] = after[property] == null ? JValue.CreateNull() : after[property].DeepClone();
                }
            }
            if (active.HasValues) operations.Add(Operation(SessionOperationTypes.ActiveReferencesSet, active));
            return operations;
        }

        private static void AddSetOperation(
            ICollection<SessionOperation> operations,
            JObject before,
            JObject after,
            string property,
            string operationType)
        {
            if (!JToken.DeepEquals(before[property], after[property]))
            {
                operations.Add(Operation(operationType, new JObject
                {
                    ["Value"] = after[property] == null ? JValue.CreateNull() : after[property].DeepClone()
                }));
            }
        }

        private static void AddRunOperation(ICollection<SessionOperation> operations, JToken before, JToken after)
        {
            if (JToken.DeepEquals(before, after)) return;
            var type = IsNull(before)
                ? SessionOperationTypes.RunStarted
                : IsNull(after)
                    ? SessionOperationTypes.RunEnded
                    : SessionOperationTypes.RunUpdated;
            var data = new JObject
            {
                ["Value"] = after == null ? JValue.CreateNull() : after.DeepClone()
            };
            if (string.Equals(type, SessionOperationTypes.RunEnded, StringComparison.Ordinal))
            {
                data["Previous"] = before == null ? JValue.CreateNull() : before.DeepClone();
            }
            operations.Add(Operation(type, data));
        }

        private static bool IsNull(JToken value)
        {
            return value == null || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined;
        }

        private static void AddListOperations(
            ICollection<SessionOperation> operations,
            JObject before,
            JObject after,
            string property,
            string idProperty,
            string upsertType,
            string removeType,
            string reorderType)
        {
            var beforeItems = (before[property] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var afterItems = (after[property] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var beforeById = beforeItems.Where(item => !string.IsNullOrWhiteSpace((string)item[idProperty]))
                .ToDictionary(item => (string)item[idProperty], item => item, StringComparer.OrdinalIgnoreCase);
            var afterById = afterItems.Where(item => !string.IsNullOrWhiteSpace((string)item[idProperty]))
                .ToDictionary(item => (string)item[idProperty], item => item, StringComparer.OrdinalIgnoreCase);

            foreach (var item in afterItems)
            {
                var id = (string)item[idProperty];
                JObject previous = null;
                var existed = !string.IsNullOrWhiteSpace(id) && beforeById.TryGetValue(id, out previous);
                if (!existed || !JToken.DeepEquals(previous, item))
                {
                    operations.Add(Operation(upsertType,
                        new JObject { ["Value"] = item.DeepClone() }));
                }
            }
            foreach (var item in beforeItems)
            {
                var id = (string)item[idProperty];
                if (!string.IsNullOrWhiteSpace(id) && !afterById.ContainsKey(id))
                {
                    operations.Add(Operation(removeType, new JObject { ["Id"] = id }));
                }
            }

            var beforeOrder = beforeItems.Select(item => (string)item[idProperty]).ToList();
            var afterOrder = afterItems.Select(item => (string)item[idProperty]).ToList();
            var replayOrder = beforeOrder
                .Where(id => !string.IsNullOrWhiteSpace(id) && afterById.ContainsKey(id))
                .ToList();
            replayOrder.AddRange(afterOrder.Where(id =>
                !string.IsNullOrWhiteSpace(id) && !beforeById.ContainsKey(id)));
            if (!replayOrder.SequenceEqual(afterOrder, StringComparer.OrdinalIgnoreCase))
            {
                operations.Add(Operation(reorderType, new JObject { ["Ids"] = JArray.FromObject(afterOrder) }));
            }
        }

        private static SessionOperation Operation(string type, JObject data)
        {
            return new SessionOperation { Type = type, Data = data ?? new JObject() };
        }

        private sealed class ChatProjectionContractResolver : DefaultContractResolver
        {
            private readonly bool _includeMessages;
            internal ChatProjectionContractResolver(bool includeMessages = true) { _includeMessages = includeMessages; }

            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                var property = base.CreateProperty(member, memberSerialization);
                if (!_includeMessages && member.DeclaringType == typeof(ChatSession) && member.Name == "Messages")
                    property.ShouldSerialize = value => false;
                if (member.DeclaringType == typeof(ChatArtifact) &&
                    string.Equals(member.Name, "InlineText", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value => string.IsNullOrWhiteSpace((value as ChatArtifact)?.ContentSha256);
                }
                if (member.DeclaringType == typeof(ChatSession) &&
                    string.Equals(member.Name, "HtmlWorkspace", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value => false;
                }
                if (member.DeclaringType == typeof(ChatSession) &&
                    string.Equals(member.Name, "ContextCheckpoints", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value => false;
                }
                if (member.DeclaringType == typeof(ChatMessage) &&
                    string.Equals(member.Name, "Content", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value => !IsCompactionMessage(value as ChatMessage);
                }
                if (member.DeclaringType == typeof(ChatActivity) &&
                    string.Equals(member.Name, "ResultMessage", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value => !IsCompactionActivity(value as ChatActivity);
                }
                if (member.DeclaringType == typeof(ChatActivity) &&
                    string.Equals(member.Name, "DataJson", StringComparison.Ordinal))
                {
                    property.ShouldSerialize = value =>
                    {
                        if (IsCompactionActivity(value as ChatActivity)) return false;
                        JObject ignored;
                        return !ChartArtifactPayload.TryParse((value as ChatActivity)?.DataJson, out ignored);
                    };
                }
                return property;
            }

            private static bool IsCompactionMessage(ChatMessage message)
            {
                return message != null && IsCompactionActivity(message.Activity) &&
                    message.ResourceRefs != null && message.ResourceRefs.Count > 0;
            }

            private static bool IsCompactionActivity(ChatActivity activity)
            {
                return activity != null &&
                    string.Equals(activity.Kind, "compaction", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(activity.Status, "completed", StringComparison.OrdinalIgnoreCase);
            }
        }

        private long _artifactCasExternalizationCount;

        internal long ArtifactCasExternalizationCount
        {
            get { return Interlocked.Read(ref _artifactCasExternalizationCount); }
        }

        private void ExternalizeArtifacts(ChatSession session)
        {
            foreach (var artifact in session.Artifacts ?? new List<ChatArtifact>())
            {
                // Published document/workspace bodies belong to DocumentArtifactStore.
                // A decoded display projection must never replace its original bytes.
                if (artifact == null || HasArtifactOwner(artifact) || string.IsNullOrEmpty(artifact.InlineText)) continue;
                if (CanReuseArtifactBody(artifact)) continue;
                Interlocked.Increment(ref _artifactCasExternalizationCount);
                var reference = _blobs.StoreText(artifact.InlineText,
                    string.IsNullOrWhiteSpace(artifact.MimeType) ? "text/plain; charset=utf-8" : artifact.MimeType);
                artifact.ContentSha256 = reference.Sha256;
                artifact.ContentByteLength = reference.ByteLength;
                RememberArtifactBody(artifact);
            }
        }

        private bool CanReuseArtifactBody(ChatArtifact artifact)
        {
            return artifact != null && artifact.ContentByteLength.HasValue &&
                artifact.StorageContentByteLength.HasValue &&
                artifact.ContentByteLength.Value == artifact.StorageContentByteLength.Value &&
                artifact.StorageInlineTextTrusted &&
                string.Equals(artifact.ContentSha256, artifact.StorageContentSha256, StringComparison.OrdinalIgnoreCase) &&
                _blobs.MayHaveStoredReference(ArtifactBodyReference(artifact));
        }

        private static void EnsureChartArtifacts(ChatSession session, IEnumerable<ChatMessage> messages = null)
        {
            if (session == null) return;
            session.Artifacts = session.Artifacts ?? new List<ChatArtifact>();
            foreach (var message in messages ?? session.Messages ?? new List<ChatMessage>())
            {
                var activity = message == null ? null : message.Activity;
                JObject chart;
                if (activity == null || !ChartArtifactPayload.TryParse(activity.DataJson, out chart)) continue;
                message.ResourceRefs = message.ResourceRefs ?? new List<ResourceRef>();
                var referencedIds = new HashSet<string>(
                    ChatResourceUri.CurrentArtifactIds(session, message.ResourceRefs),
                    StringComparer.OrdinalIgnoreCase);
                var linked = session.Artifacts.LastOrDefault(item => item != null &&
                    referencedIds.Contains(item.Id) &&
                    string.Equals(item.Kind, ChatArtifactKinds.Chart, StringComparison.OrdinalIgnoreCase));
                var normalized = chart.ToString(Formatting.None);
                if (linked != null && string.Equals(linked.InlineText, normalized, StringComparison.Ordinal)) continue;
                var artifact = new ChatArtifact
                {
                    Kind = ChatArtifactKinds.Chart,
                    Title = (string)chart["title"] ?? (string)chart["Title"] ?? activity.Title ?? "Диаграмма",
                    MimeType = "application/vnd.rnassistant.chart+json",
                    SourceMessageId = message.Id,
                    RunId = message.RunId,
                    ParentArtifactId = linked == null ? null : linked.Id,
                    Revision = linked == null ? 1 : Math.Max(1, linked.Revision + 1),
                    InlineText = normalized
                };
                session.Artifacts.Add(artifact);
                if (linked != null) RemoveArtifactReference(message, linked.Id);
                message.ResourceRefs.Add(ChatResourceUri.CreateArtifactRevision(session, artifact));
            }
        }

        private static void RemoveArtifactReference(ChatMessage message, string artifactId)
        {
            if (message == null || message.ResourceRefs == null || string.IsNullOrWhiteSpace(artifactId)) return;
            message.ResourceRefs.RemoveAll(reference =>
            {
                string ignoredSessionId;
                string referencedArtifactId;
                int ignoredRevision;
                return ChatResourceUri.TryParseArtifactRevision(
                    reference, out ignoredSessionId, out referencedArtifactId, out ignoredRevision) &&
                    string.Equals(referencedArtifactId, artifactId, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static void EnsureUniqueArtifactIdentities(ChatSession session)
        {
            var ambiguous = (session == null ? new List<ChatArtifact>() : session.Artifacts ?? new List<ChatArtifact>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() != 1);
            if (ambiguous != null)
            {
                throw new InvalidOperationException(
                    "Chat artifact identity is ambiguous and cannot be saved: " + ambiguous.Key);
            }
        }
    }
}
