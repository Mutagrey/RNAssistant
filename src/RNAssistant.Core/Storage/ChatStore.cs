using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;

namespace RNAssistant.Core.Storage
{
    public class ChatConcurrencyException : InvalidOperationException
    {
        public ChatConcurrencyException(string message)
            : base(message)
        {
        }
    }

    public sealed class ChatStorageLockTimeoutException : ChatConcurrencyException
    {
        public ChatStorageLockTimeoutException()
            : base("Chat storage is busy. Wait for the current operation to finish, then refresh the chat state.")
        {
        }
    }

    public sealed class ChatProjectionUnavailableException : InvalidOperationException
    {
        internal ChatProjectionUnavailableException(string detail, Exception inner)
            : base("CHAT_PROJECTION_UNAVAILABLE: stored history exists but cannot be read (" + detail +
                "). History was not changed.", inner) { }
    }

    // Reads retained chat archives for recovery, import and CAS maintenance.
    // Shared test fixtures supply the legacy writer used to construct old streams.
    public sealed partial class ChatStore : IConversationArtifactBodyReader
    {
        private const string EventFileSuffix = ".events.jsonl";
        private const int MaxProjectionCacheEntries = 16;
        private const long MaxProjectionCacheCharacters = 16L * 1024 * 1024;
        private const long MaxProjectionCacheTotalCharacters = 32L * 1024 * 1024;
        private const int MaxHeaderCacheEntries = 256;
        private const long MaxHeaderCacheCharacters = 512L * 1024;
        private const long MaxHeaderCacheTotalCharacters = 4L * 1024 * 1024;
        // Document locks serialize writes to the same document. The shared gate only
        // excludes a reachability scan from writes; unrelated documents can proceed.
        private static readonly ReaderWriterLockSlim PersistenceSync =
            new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly HashSet<string> SessionEventProperties = new HashSet<string>(
            new[]
            {
                "SchemaVersion", "SessionId", "Sequence", "EventId", "CreatedUtc", "Type",
                "RunId", "TurnId", "StepId", "PreviousHash", "HashAlgorithm", "ProtectionKeyId",
                "Hash", "Data", "EncryptedData", "Payload"
            },
            StringComparer.Ordinal);

        private readonly AppDataPaths _paths;
        private readonly ChatBlobStore _blobs;
        public DocumentArtifactStore DocumentArtifacts { get; private set; }
        private readonly Func<StorageProtector> _protectionProvider;
        private readonly BoundedLruCache<ProjectionCacheEntry> _projectionCache;
        private readonly BoundedLruCache<HeaderCacheEntry> _headerCache;
        private long _projectionFullReplayCount;
        private long _projectionIncrementalReplayCount;
        private long _headerFullReplayCount;
        private long _headerIncrementalReplayCount;
        public Action<string> PerformanceLog { get; set; }
        internal TimeSpan ReadLockTimeout { get; set; } = TimeSpan.FromSeconds(2);

        private IDisposable AcquirePersistenceRead()
        {
            var timer = Stopwatch.StartNew();
            PersistenceSync.EnterReadLock();
            LogPerformance("lockWait", timer.ElapsedMilliseconds);
            return new PersistenceLease(false);
        }

        private IDisposable AcquirePersistenceWrite()
        {
            var timer = Stopwatch.StartNew();
            PersistenceSync.EnterWriteLock();
            LogPerformance("maintenanceLockWait", timer.ElapsedMilliseconds);
            return new PersistenceLease(true);
        }

        private void LogPerformance(string stage, long milliseconds, string detail = null)
        {
            if (milliseconds < 250 || PerformanceLog == null) return;
            LogStorageDiagnostic("Chat storage timing: stage=" + stage + ", elapsed=" + milliseconds +
                "ms" + (string.IsNullOrEmpty(detail) ? string.Empty : ", " + detail) + ".");
        }

        private void LogStorageDiagnostic(string message)
        {
            try { PerformanceLog?.Invoke(message); }
            catch { /* Diagnostics must not affect storage authority. */ }
        }

        private sealed class PersistenceLease : IDisposable
        {
            private readonly bool _write;
            public PersistenceLease(bool write) { _write = write; }
            public void Dispose()
            {
                if (_write) PersistenceSync.ExitWriteLock();
                else PersistenceSync.ExitReadLock();
            }
        }

        internal long ProjectionFullReplayCount
        {
            get { return Interlocked.Read(ref _projectionFullReplayCount); }
        }

        internal long ProjectionIncrementalReplayCount
        {
            get { return Interlocked.Read(ref _projectionIncrementalReplayCount); }
        }

        public long HeaderFullReplayCount
        {
            get { return Interlocked.Read(ref _headerFullReplayCount); }
        }

        public long HeaderIncrementalReplayCount
        {
            get { return Interlocked.Read(ref _headerIncrementalReplayCount); }
        }

        public ChatStore(AppDataPaths paths)
            : this(paths, null)
        {
        }

        public ChatStore(AppDataPaths paths, Func<StorageProtector> protectionProvider)
        {
            _paths = paths ?? throw new ArgumentNullException("paths");
            _protectionProvider = protectionProvider ?? new Func<StorageProtector>(new SettingsService(paths).LoadStorageProtector);
            _blobs = new ChatBlobStore(paths, _protectionProvider);
            var authority = new ResourceAuthorityStore(paths);
            DocumentArtifacts = new DocumentArtifactStore(authority, authority, _blobs);
            _projectionCache = new BoundedLruCache<ProjectionCacheEntry>(
                MaxProjectionCacheEntries,
                MaxProjectionCacheCharacters,
                MaxProjectionCacheTotalCharacters,
                entry => entry == null ? 0 : entry.EstimatedCharacters,
                StringComparer.OrdinalIgnoreCase);
            _headerCache = new BoundedLruCache<HeaderCacheEntry>(
                MaxHeaderCacheEntries,
                MaxHeaderCacheCharacters,
                MaxHeaderCacheTotalCharacters,
                entry => entry == null ? 0 : entry.EstimatedCharacters,
                StringComparer.OrdinalIgnoreCase);
        }

        internal void ScanCasReferences(CasReachabilityScan scan)
        {
            if (scan == null) throw new ArgumentNullException("scan");
            var paths = StorageFileSystem.GetFilesRecursive(
                _paths.ChatDirectory,
                "*" + EventFileSuffix,
                (path, message) => scan.AddSourceIssue(
                    CasHealthIssueKinds.SourceUnreadable,
                    "chat",
                    CasMaintenanceService.RelativePath(_paths.ChatDirectory, path),
                    message)).ToArray();

            foreach (var path in paths.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                scan.ChatStreamCount += 1;
                var sourceId = CasMaintenanceService.RelativePath(_paths.ChatDirectory, path);
                try
                {
                    using (AcquirePersistenceWrite())
                    {
                        using (AcquireDocumentPathLock(path))
                        {
                            var log = ReadEventLog(path);
                            if (log == null || log.Events.Count == 0)
                            {
                                scan.AddSourceIssue(CasHealthIssueKinds.SourceInvalid, "chat", sourceId,
                                    "The chat event stream is empty or invalid.");
                                continue;
                            }
                            foreach (var sessionEvent in log.Events)
                            {
                                scan.AddReference(sessionEvent.Payload, "chat", sourceId,
                                    "event#" + sessionEvent.Sequence + ".Payload");
                                scan.AddTokenReferences(sessionEvent.Data, "chat", sourceId,
                                    "event#" + sessionEvent.Sequence + ".Data");
                            }
                            if (log.HasIncompleteTail)
                            {
                                scan.AddSourceIssue(CasHealthIssueKinds.IncompleteTail, "chat", sourceId,
                                    "The chat event stream has an incomplete final record.");
                            }

                            var projected = Project(log, false);
                            if (projected == null)
                            {
                                scan.AddSourceIssue(CasHealthIssueKinds.SourceInvalid, "chat", sourceId,
                                    "The chat event stream cannot be projected.");
                                continue;
                            }
                            try { AuditSqliteProjection(path, log); }
                            catch (Exception ex)
                            {
                                scan.Issues.Add(new CasHealthIssue
                                {
                                    Kind = CasHealthIssueKinds.ProjectionIndexUnavailable,
                                    SourceType = "chat",
                                    SourceId = sourceId,
                                    Message = "The chat projection index could not be audited or repaired: " + ex.Message,
                                    BlocksGarbageCollection = false
                                });
                            }
                            var canonicalPath = GetSessionPath(projected.Host, projected.DocumentKey, projected.Id);
                            if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(canonicalPath), StringComparison.OrdinalIgnoreCase))
                            {
                                scan.AddSourceIssue(CasHealthIssueKinds.SourceInvalid, "chat", sourceId,
                                    "The chat event stream is outside its canonical document/session path.");
                            }
                        }
                    }
                }
                catch (Exception ex) when (
                    ex is IOException || ex is UnauthorizedAccessException || ex is JsonException ||
                    ex is InvalidOperationException || ex is ArgumentException || ex is CryptographicException ||
                    ex is DecoderFallbackException)
                {
                    scan.AddSourceIssue(CasHealthIssueKinds.SourceUnreadable, "chat", sourceId,
                        "The chat event stream could not be validated: " + ex.Message);
                }
            }
        }

        public bool LoadArtifactBody(ChatSession session, string artifactId)
        {
            if (session == null || string.IsNullOrWhiteSpace(artifactId)) return false;
            var artifact = FindArtifact(session, artifactId);
            return HydrateArtifact(ConversationMetadata.From(session), artifact);
        }

        public void LoadArtifactBodies(ChatSession session, IEnumerable<string> artifactIds)
        {
            if (session == null || artifactIds == null) return;
            foreach (var id in artifactIds.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                LoadArtifactBody(session, id);
            }
        }

        private ChatSession Project(EventLogReadResult log, bool hydrateActiveArtifacts)
        {
            return Project(log, hydrateActiveArtifacts, true);
        }

        private ChatSession Project(EventLogReadResult log, bool hydrateActiveArtifacts, bool rebuildDerivedProjections)
        {
            if (log == null || log.Events.Count == 0) return null;
            var root = ReplayProjectionRoot(log.Events, null);
            var tail = LastEvent(log);
            return Project(root, tail.Sequence, tail.Hash, tail.StorageByteOffset,
                log.ByteLength, log.LastWriteUtcTicks, hydrateActiveArtifacts, rebuildDerivedProjections);
        }

        private static void NormalizeSession(ChatSession session, string host, string documentKey, string documentTitle)
        {
            ChatSessionNormalizer.Normalize(session, host, documentKey, documentTitle);
        }

        private static SessionEvent LastEvent(EventLogReadResult log)
        {
            return log == null || log.Events.Count == 0
                ? null
                : log.Events[log.Events.Count - 1];
        }

        private sealed class EventLogReadResult
        {
            public List<SessionEvent> Events { get; private set; }
            public bool HasIncompleteTail { get; set; }
            public bool IsStableSnapshot { get; set; }
            public long ByteLength { get; set; }
            public long LastWriteUtcTicks { get; set; }
            public long TailNextByteOffset { get; set; }

            public EventLogReadResult()
            {
                Events = new List<SessionEvent>();
            }
        }

        private sealed class StorageFileState
        {
            public long ByteLength { get; set; }
            public long LastWriteUtcTicks { get; set; }
        }

        private sealed class HeaderReadResult
        {
            public ChatHeaderReducer Reducer { get; set; }
            public SessionEvent Tail { get; set; }
            public bool HasIncompleteTail { get; set; }
            public bool IsStableSnapshot { get; set; }
            public long ByteLength { get; set; }
            public long LastWriteUtcTicks { get; set; }
            public long TailNextByteOffset { get; set; }
        }

        private sealed class HeaderCacheEntry
        {
            public string SessionId { get; set; }
            public long Sequence { get; set; }
            public string HeadHash { get; set; }
            public long TailByteOffset { get; set; }
            public long ByteLength { get; set; }
            public long LastWriteUtcTicks { get; set; }
            public ChatHeaderReducer Reducer { get; set; }
            public long EstimatedCharacters { get; set; }
        }

        private sealed class ProjectionCacheEntry
        {
            public string SessionId { get; set; }
            public long Sequence { get; set; }
            public string HeadHash { get; set; }
            public long TailByteOffset { get; set; }
            public long ByteLength { get; set; }
            public long LastWriteUtcTicks { get; set; }
            public JObject Root { get; set; }
            public long EstimatedCharacters { get; set; }
        }
    }
}
