using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    public sealed partial class ChatStore
    {
        public ConversationMetadata ReadMetadata(string chatId)
        {
            if (string.IsNullOrWhiteSpace(chatId)) return null;
            foreach (var path in SafeFindSessionFiles(chatId))
            {
                var source = ReadMetadataAtPath(path, chatId);
                if (source != null) return source;
            }
            return null;
        }

        internal ChatSessionHeader ReadSessionHeader(string chatId, bool includeStorageUsage = false)
        {
            if (string.IsNullOrWhiteSpace(chatId)) return null;
            var storageSizes = includeStorageUsage ? _blobs.CreateStorageSizeSnapshot() : null;
            foreach (var path in SafeFindSessionFiles(chatId))
            {
                // Exact existing header projection: no transcript or message CAS hydration.
                var header = LoadHeader(path, null, null, null, storageSizes, null);
                if (header != null && string.Equals(header.Id, chatId, StringComparison.OrdinalIgnoreCase)) return header;
            }
            return null;
        }

        public ConversationMetadata ReadMetadata(string host, string documentKey, string chatId)
        {
            if (string.IsNullOrWhiteSpace(chatId)) return null;
            return ReadMetadataAtPath(GetSessionPath(host, documentKey, chatId), chatId);
        }

        private ConversationMetadata ReadMetadataAtPath(string path, string chatId)
        {
            using (AcquirePersistenceRead())
            using (AcquireDocumentPathLockForRead(path))
            {
                if (!File.Exists(path)) return null;
                return ReadSqliteProjection(path, connection =>
                {
                    var cursor = EnsureSqliteProjection(connection, path);
                    if (cursor == null) return null;
                    if (!string.Equals(cursor.SessionId, chatId, StringComparison.OrdinalIgnoreCase))
                        throw new ChatConcurrencyException("The diagnostic source does not match the requested chat.");
                    // The existing verified index owns identity. Do not hydrate messages,
                    // runtime CAS, artifacts or an execution just to address a journal.
                    var root = cursor.Root;
                    return new ConversationMetadata(cursor.SessionId, cursor.Sequence,
                        (string)root["Host"], (string)root["DocumentKey"], (string)root["WorkspaceId"],
                        (string)root["DocumentAuthorityId"]);
                });
            }
        }

        public ConversationMessageWindow ReadMessageWindow(string chatId, int beforeIndex, int pageSize)
        {
            if (string.IsNullOrWhiteSpace(chatId)) return null;
            if (pageSize <= 0 || pageSize > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
            foreach (var path in SafeFindSessionFiles(chatId))
            {
                var page = ReadMessageWindowAtPath(path, chatId, beforeIndex, pageSize);
                if (page != null) return page;
            }
            return null;
        }

        public ConversationMessageWindow ReadMessageWindow(string host, string documentKey,
            string chatId, int beforeIndex, int pageSize)
        {
            if (string.IsNullOrWhiteSpace(chatId)) return null;
            if (pageSize <= 0 || pageSize > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
            var path = GetSessionPath(host, documentKey, chatId);
            return File.Exists(path) ? ReadMessageWindowAtPath(path, chatId, beforeIndex, pageSize) : null;
        }

        private ConversationMessageWindow ReadMessageWindowAtPath(string path, string chatId,
            int beforeIndex, int pageSize)
        {
            using (AcquirePersistenceRead())
            using (AcquireDocumentPathLockForRead(path))
            return ReadSqliteProjection(path, connection =>
            {
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var cursor = EnsureSqliteProjection(connection, path);
                    if (cursor == null || !string.Equals(cursor.SessionId, chatId, StringComparison.OrdinalIgnoreCase))
                        return null;
                    try
                    {
                        ConversationMessageWindow page;
                        List<ChatArtifact> artifacts;
                        List<ChatArtifactLink> links;
                        HashSet<string> sourceIds;
                        using (var transaction = connection.BeginTransaction(true))
                        {
                            if (!SqliteCursorMatches(connection, transaction, cursor)) continue;
                            var total = Convert.ToInt32(Scalar(connection, transaction, "SELECT COUNT(*) FROM messages"));
                            if (beforeIndex < 0 || beforeIndex > total)
                                throw new ArgumentOutOfRangeException(nameof(beforeIndex));
                            var start = Math.Max(0, beforeIndex - pageSize);
                            var messages = ReadSqliteMessageWindow(connection, transaction,
                                cursor.SessionId, start, beforeIndex - start);
                            var artifactRows = ReadSqliteList(connection, transaction, "artifacts", cursor.SessionId);
                            try
                            {
                                // A history page needs neither the aggregate nor its execution,
                                // settings or HTML workspace. Read only its presentation inputs.
                                var root = cursor.Root;
                                artifacts = artifactRows.ToObject<List<ChatArtifact>>();
                                links = root["ArtifactLinks"]?.ToObject<List<ChatArtifactLink>>();
                                page = new ConversationMessageWindow
                                {
                                    Metadata = new ConversationMetadata(cursor.SessionId, cursor.Sequence,
                                        (string)root["Host"], (string)root["DocumentKey"], (string)root["WorkspaceId"],
                                        (string)root["DocumentAuthorityId"]),
                                    PageMessages = messages.ToObject<List<ChatMessage>>(),
                                    Artifacts = artifacts,
                                    ActiveHtmlArtifactId = (string)root["ActiveHtmlArtifactId"],
                                    ActivePlanDocumentArtifactId = (string)root["ActivePlanDocumentArtifactId"],
                                    ActiveTaskListArtifactId = (string)root["ActiveTaskListArtifactId"],
                                    StartIndex = start,
                                    TotalCount = total
                                };
                            }
                            catch (Exception ex) when (IsInvalidProjectionValue(ex)) { throw new ProjectionDataException(ex); }
                            sourceIds = new HashSet<string>(page.PageMessages.Where(message => message != null)
                                .Select(message => message.Id).Where(id => !string.IsNullOrWhiteSpace(id)),
                                StringComparer.OrdinalIgnoreCase);
                            // Retain existence evidence for off-page tombstones, never fake messages.
                            foreach (var id in artifacts.Where(item => item != null).Select(item => item.SourceMessageId)
                                .Where(id => !string.IsNullOrWhiteSpace(id) && !sourceIds.Contains(id))
                                .Distinct(StringComparer.OrdinalIgnoreCase))
                                if (Scalar(connection, transaction,
                                    "SELECT 1 FROM messages WHERE item_id=$p0 COLLATE NOCASE", id) != null)
                                    sourceIds.Add(id);
                        }
                        Interlocked.Add(ref _materializedMessageCount, page.PageMessages.Count);
                        ArtifactWorkingSet.Validate(page.Metadata, links);
                        ProjectResourceMetadata(page.Metadata, page.PageMessages, artifacts, links,
                            page.ActiveHtmlArtifactId, page.ActivePlanDocumentArtifactId);
                        var removed = DocumentArtifacts.ProjectRemovals(page.Metadata, artifacts);
                        if (removed.Contains(page.ActiveHtmlArtifactId)) page.ActiveHtmlArtifactId = null;
                        if (removed.Contains(page.ActivePlanDocumentArtifactId)) page.ActivePlanDocumentArtifactId = null;
                        RebuildContextCheckpointProjection(page.Metadata, page.PageMessages, artifacts);
                        RebuildChartActivityProjection(page.Metadata, page.PageMessages, artifacts);
                        var uniqueArtifacts = UniqueArtifacts(artifacts);
                        page.DetachedArtifactIds = new HashSet<string>(uniqueArtifacts
                            .Where(item => ArtifactWorkingSet.IsDetached(page.Metadata, links, item)).Select(item => item.Id),
                            StringComparer.OrdinalIgnoreCase);
                        page.ApplicableTombstoneIds = new HashSet<string>(uniqueArtifacts
                            .Where(item => PlanDocumentService.IsApplicableTombstone(page.Metadata, sourceIds, item)).Select(item => item.Id),
                            StringComparer.OrdinalIgnoreCase);
                        return page;
                    }
                    catch (Exception ex) when (IsInvalidProjectionValue(ex) && !(ex is ArgumentOutOfRangeException))
                    {
                        // Repair malformed typed index data once; domain failures cannot
                        // be repaired by replaying the same source again.
                        if (ex is ProjectionDataException && !cursor.SourceVerified) throw;
                        throw ProjectionUnavailable(path, ex);
                    }
                }
                throw new ChatConcurrencyException("Chat index changed while the message page was being read.");
            });
        }

        public void SetTitle(ChatSession session, string title)
        {
            CommitScalarMetadata(session, new JObject { ["Title"] = title });
        }

        public void SetModel(ChatSession session, string model)
        {
            CommitScalarMetadata(session, new JObject
            {
                ["Model"] = model == null ? JValue.CreateNull() : new JValue(model)
            });
        }

        public void SetReasoningEnabled(ChatSession session, bool enabled)
        {
            CommitScalarMetadata(session, new JObject { ["ReasoningEnabled"] = enabled });
        }

        private void CommitScalarMetadata(ChatSession session, JObject metadata)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var path = GetSessionPath(session.Host, session.DocumentKey, session.Id);
            using (AcquirePersistenceRead())
            using (AcquireDocumentPathLock(path))
            {
                if (!File.Exists(path))
                    throw new ChatConcurrencyException("The chat event log no longer exists.");
                var previousRevision = session.Revision;
                var previousUpdatedUtc = session.UpdatedUtc;
                var attempt = new AppendAttempt(session);
                session.UpdatedUtc = DateTime.UtcNow;
                metadata["UpdatedUtc"] = session.UpdatedUtc;
                try
                {
                    var operations = new[] { Operation(SessionOperationTypes.SessionMetadataSet, metadata) };
                    var pending = new[] { PendingEvent(SessionEventTypes.SessionCommit,
                        new JObject { ["Operations"] = JArray.FromObject(operations) }, null,
                        CurrentRunId(session), CurrentTurnId(session), null) };
                    var appended = AppendEvents(path, session.Id, previousRevision,
                        session.StorageHeadHash, session.StorageByteLength,
                        session.StorageLastWriteUtcTicks, session.StorageTailByteOffset,
                        pending, null, attempt);
                    var tail = appended[appended.Count - 1];
                    session.Revision = tail.Sequence;
                    session.StorageHeadHash = tail.Hash;
                    session.StorageTailByteOffset = tail.StorageByteOffset;
                    CaptureStorageState(session, path);
                    RemoveProjectionCache(path);
                    RemoveHeaderCache(path);
                }
                catch
                {
                    RecoverOwnAppend(session, path, attempt, previousRevision, previousUpdatedUtc);
                    throw;
                }
            }
        }

        private ChatSession ReadSqliteSession(string path, bool hydrateActiveArtifacts, bool rebuildDerivedProjections)
        {
            return ReadSqliteProjection(path, connection =>
            {
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var cursor = EnsureSqliteProjection(connection, path);
                    if (cursor == null) return null;
                    JObject root;
                    using (var transaction = connection.BeginTransaction(true))
                    {
                        if (!SqliteCursorMatches(connection, transaction, cursor)) continue;
                        root = (JObject)cursor.Root.DeepClone();
                        root["Messages"] = ReadSqliteList(connection, transaction, "messages", cursor.SessionId);
                        root["Artifacts"] = ReadSqliteList(connection, transaction, "artifacts", cursor.SessionId);
                    }
                    // Retain only a fully verified source root before typed hydration.
                    // Subsequent attempts use the same bounded cache and exact tail check.
                    if (cursor.SourceVerified && !cursor.IncompleteTail)
                        StoreProjectionCache(path, root, cursor.SessionId, cursor.Sequence, cursor.HeadHash,
                            cursor.TailOffset, cursor.ByteLength, cursor.LastWriteUtcTicks);
                    var session = ProjectSqliteSession(path, root, cursor, hydrateActiveArtifacts, rebuildDerivedProjections);
                    if (session != null && !cursor.IncompleteTail && !cursor.SourceVerified)
                        StoreProjectionCache(path, root, session);
                    return session;
                }
                throw new ChatConcurrencyException("Chat index changed while the session was being read.");
            });
        }

        // The runtime command names its writes. Existing finish locators supply
        // related call/evidence rows; no unrelated message body enters the write basis.
        private ChatSession ReadRuntimeCommitBasis(string path, ConversationRunCommit commit, string checkpointSourceId,
            out JObject basis, out long messageCount, out bool checkpointSourceExists)
        {
            JObject selected = null;
            long count = 0;
            var sourceExists = false;
            var session = ReadSqliteProjection(path, connection =>
            {
                var cursor = EnsureSqliteProjection(connection, path);
                if (cursor == null) return null;
                if (cursor.SessionId != commit.SessionId || cursor.Sequence != commit.ExpectedRevision)
                    throw new ChatConcurrencyException("Chat changed before the runtime commit.");
                using (var transaction = connection.BeginTransaction(true))
                {
                    if (!SqliteCursorMatches(connection, transaction, cursor))
                        throw new ChatConcurrencyException("Chat index changed before the runtime commit.");
                    count = cursor.MessageCount;
                    var protector = Protection();
                    sourceExists = !string.IsNullOrWhiteSpace(checkpointSourceId) &&
                        (commit.Messages.Any(write => string.Equals(write.Message.Id, checkpointSourceId, StringComparison.OrdinalIgnoreCase)) ||
                        Scalar(connection, transaction, "SELECT 1 FROM messages WHERE item_id=$p0", checkpointSourceId) != null);
                    var ids = new HashSet<string>(commit.Messages.Select(write => write.Message.Id), StringComparer.OrdinalIgnoreCase);
                    var calls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var call in commit.Messages.Select(write => write.Message.ToolCallId ?? write.Message.Activity?.ToolCallId)
                        .Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
                        foreach (var locator in ReadFinishFactLocators(connection, transaction, cursor.SessionId,
                            protector, "call_id=$p0", new object[] { call }))
                        {
                            string otherCall;
                            if (calls.TryGetValue(locator.MessageId, out otherCall) && otherCall != call)
                                throw new ProjectionDataException(new JsonException("Runtime call locators share a message identity."));
                            ids.Add(locator.MessageId);
                            calls[locator.MessageId] = call;
                        }
                    var messages = new JArray();
                    foreach (var id in ids)
                    {
                        using (var command = connection.CreateCommand())
                        {
                            command.Transaction = transaction;
                            command.CommandText = "SELECT item_id,payload FROM messages WHERE item_id=$p0";
                            command.Parameters.AddWithValue("$p0", id);
                            using (var reader = command.ExecuteReader())
                            if (reader.Read())
                            {
                                var value = ReadSqliteItem(cursor.SessionId, "messages", reader.GetString(0), reader[1], protector);
                                string call;
                                if (calls.TryGetValue(id, out call) && call != ((string)value["ToolCallId"] ?? (string)value["Activity"]?["ToolCallId"]))
                                    throw new ProjectionDataException(new JsonException("Runtime call locator disagrees with its message row."));
                                messages.Add(value);
                            }
                        }
                    }
                    selected = (JObject)cursor.Root.DeepClone();
                    selected["Messages"] = messages;
                    selected["Artifacts"] = ReadSqliteList(connection, transaction, "artifacts", cursor.SessionId, protector: protector);
                }
                // Never cache this internal subset as a complete session projection.
                return ProjectSqliteSession(path, selected, cursor, false, false);
            });
            basis = selected;
            messageCount = count;
            checkpointSourceExists = sourceExists;
            return session;
        }

        private ChatSession ProjectSqliteSession(string path, JObject root, SqliteCursor cursor,
            bool hydrateActiveArtifacts, bool rebuildDerivedProjections)
        {
            try
            {
                return Project(root, cursor.Sequence, cursor.HeadHash, cursor.TailOffset, cursor.ByteLength,
                    cursor.LastWriteUtcTicks, hydrateActiveArtifacts, rebuildDerivedProjections);
            }
            catch (Exception ex) when (IsInvalidProjectionValue(ex))
            {
                // Only malformed typed SQLite data warrants index repair. Domain
                // projections, or data just rebuilt from source, cannot be repaired here.
                if (ex is ProjectionDataException && !cursor.SourceVerified) throw;
                throw ProjectionUnavailable(path, ex);
            }
        }

        // The routine read trusts an exact tail checkpoint. The explicit maintenance audit
        // compares the entire validated event projection with the disposable index.

        private void AdvanceSqliteProjection(string path, IReadOnlyList<SessionEvent> appended)
        {
            if (appended == null || appended.Count == 0) return;
            var newChat = !File.Exists(path + ".projection.sqlite") && appended[0].Sequence == 1;
            if (!newChat && !File.Exists(path + ".projection.sqlite")) return;
            try
            {
                using (var connection = OpenProjectionDatabase(path))
                {
                    if (newChat)
                    {
                        MaterializeSqliteProjection(connection, path, null);
                        return;
                    }
                    using (var transaction = connection.BeginTransaction())
                    {
                        var saved = ReadSqliteCursor(connection, transaction);
                        if (saved == null || saved.IncompleteTail ||
                            saved.Sequence != appended[0].Sequence - 1 ||
                            !string.Equals(saved.HeadHash, appended[0].PreviousHash, StringComparison.OrdinalIgnoreCase))
                            return;
                        var root = saved.Root;
                        var header = saved.Header;
                        var protector = Protection();
                        var current = CaptureStorageFileState(path);
                        if (current == null) return;
                        for (var index = 0; index < appended.Count; index++)
                        {
                            var item = appended[index];
                            HydrateEventData(item, protector);
                            header.Apply(item);
                            IndexProjectionEvent(connection, transaction, item,
                                index + 1 < appended.Count ? appended[index + 1].StorageByteOffset : current.ByteLength, protector);
                            if (saved.Materialized && IsProjectionEvent(item)) ApplySqliteEvent(connection, transaction, ref root, item,
                                index + 1 < appended.Count ? appended[index + 1].StorageByteOffset : current.ByteLength, protector);
                        }
                        var tail = appended[appended.Count - 1];
                        saved.Sequence = tail.Sequence;
                        saved.HeadHash = tail.Hash;
                        saved.ByteLength = current.ByteLength;
                        saved.NextOffset = current.ByteLength;
                        saved.TailOffset = tail.StorageByteOffset;
                        saved.LastWriteUtcTicks = current.LastWriteUtcTicks;
                        saved.MessageCount = Convert.ToInt64(Scalar(connection, transaction, "SELECT COUNT(*) FROM messages"));
                        saved.ArtifactCount = Convert.ToInt64(Scalar(connection, transaction, "SELECT COUNT(*) FROM artifacts"));
                        saved.Root = root;
                        saved.Header = header;
                        StoreSqliteCursor(connection, transaction, saved, protector);
                        transaction.Commit();
                    }
                }
            }
            catch (Exception ex)
            {
                LogPerformance("projectionIndexLag", 250, ex.GetType().Name);
                // The fsynced event stream is authoritative. The next read catches up.
            }
        }
    }
}
