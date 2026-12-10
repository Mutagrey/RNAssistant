using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;

namespace RNAssistant.Core.Storage
{
    public sealed class WorkspaceFileException : IOException
    {
        public string Code { get; private set; }
        public ResourceIdentity InspectionTarget { get; private set; }
        internal string InspectionAttemptId { get; private set; }
        public WorkspaceFileException(string code, string message, ResourceIdentity inspectionTarget = null,
            string inspectionAttemptId = null) : base(message)
        { Code = code; InspectionTarget = inspectionTarget; InspectionAttemptId = inspectionAttemptId; }
    }

    public sealed class WorkspaceFileObservation
    {
        public string RelativePath { get; internal set; }
        public string Text { get; internal set; }
        [JsonIgnore] public byte[] Bytes { get; internal set; }
        public ResourceRef Reference { get; internal set; }
        public string ContentSha256 { get; internal set; }
        public ResourceEvidence Evidence { get; internal set; }
        public ResourceAuthorityCommit AuthorityCommit { get; internal set; }
        public int Offset { get; internal set; }
        public int? TotalCharacters { get; internal set; }
        [JsonIgnore] public long? SourceByteLength { get; internal set; }
    }

    // Runtime-only source pin. Content is opened separately, never serialized as
    // a whole byte array or sent through a model/UI metadata response.
    public sealed class WorkspaceFileSnapshot
    {
        public string RelativePath { get; private set; }
        public ResourceEvidence Evidence { get; private set; }
        public ResourceRef Reference { get { return Evidence.Resource.Copy(); } }
        public long ByteLength { get { return Evidence.Payload.ByteLength; } }
        public string ContentSha256 { get { return Evidence.ContentSha256; } }
        internal ResourceAuthorityCommit AuthorityCommit { get; set; }

        internal WorkspaceFileSnapshot(string relativePath, ResourceEvidence evidence)
        { RelativePath = relativePath; Evidence = evidence; }
    }

    public enum WorkspaceRecoveryOutcome
    {
        AbandonedBeforeDispatch,
        AlreadyPublished,
        UnknownAfterDispatch
    }

    public sealed class WorkspaceFileRecoveryResult
    {
        public WorkspaceRecoveryOutcome Outcome { get; internal set; }
        public WorkspaceFileObservation Current { get; internal set; }
        public bool Exists { get; internal set; }
    }

    public sealed class WorkspaceFileDeletion
    {
        public string RelativePath { get; internal set; }
        public ResourceRef DeletedReference { get; internal set; }
        public ResourceAuthorityCommit AuthorityCommit { get; internal set; }
    }

    public sealed class WorkspaceDirectoryPage
    {
        public IReadOnlyList<string> Names { get; internal set; }
        public IReadOnlyList<WorkspaceDirectoryEntry> Entries { get; internal set; }
        public bool Truncated { get; internal set; }
        public int ScannedEntries { get; internal set; }
        public int MatchedEntries { get; internal set; }
        public int Offset { get; internal set; }
        public bool ScanLimitReached { get; internal set; }
    }

    public sealed class WorkspaceDirectoryEntry
    {
        public string Name { get; internal set; }
        public bool IsDirectory { get; internal set; }
        public long? ByteLength { get; internal set; }
    }

    // One file owner for retained sources, bounded views and text writes.
    // The locator catalog is not a head store.
    public sealed partial class WorkspaceFileService
    {
        internal const int MaximumTextBytes = 1024 * 1024;
        // UTF-16 offsets and totals in the current resource wire are Int32.
        // Source bytes are streamed independently of this coordinate boundary.
        public const int MaximumWindowTextCharacters = int.MaxValue;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly AppDataPaths _paths;
        private readonly ChatBlobStore _blobs;
        private readonly IResourceAuthorityStore _authority;
        private readonly IResourceRevisionStore _revisions;
        private readonly IResourceMutationJournal _journal;
        internal Action<string> FaultPoint { get; set; }

        private sealed class FileLocator
        {
            public string FileId { get; set; }
            public string AbsolutePath { get; set; }
        }

        private sealed class FileMoveIntent
        {
            public string AttemptId { get; set; }
            public string FileId { get; set; }
            public string WorkspaceId { get; set; }
            public string SourceRelativePath { get; set; }
            public string TargetRelativePath { get; set; }
            public string SourceAbsolutePath { get; set; }
            public string TargetAbsolutePath { get; set; }
            public string ExpectedSha256 { get; set; }
        }

        public WorkspaceFileService(AppDataPaths paths, Func<StorageProtector> protectionProvider = null)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _blobs = new ChatBlobStore(paths, protectionProvider);
            var resources = new ResourceJournal(paths,
                protectionProvider == null ? new SettingsService(paths).LoadStorageProtector() : protectionProvider());
            _authority = resources;
            _revisions = resources;
            _journal = resources;
        }

        internal WorkspaceFileService(AppDataPaths paths, IResourceAuthorityStore authority,
            IResourceRevisionStore revisions, IResourceMutationJournal journal)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _blobs = new ChatBlobStore(paths);
            _authority = authority ?? throw new ArgumentNullException(nameof(authority));
            _revisions = revisions ?? throw new ArgumentNullException(nameof(revisions));
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        }

        public WorkspaceDirectoryPage ListPage(WorkspaceDescriptor workspace, string relativeDirectory = "",
            string query = null, int limit = 200, int offset = 0, CancellationToken token = default(CancellationToken))
        {
            if (limit < 1 || limit > 500) throw new ArgumentOutOfRangeException(nameof(limit));
            token.ThrowIfCancellationRequested();
            if (offset < 0 || offset >= 5000) throw new ArgumentOutOfRangeException(nameof(offset));
            if (query != null && (query.Length > 128 || query.Any(char.IsControl)))
                throw new WorkspaceFileException("invalid_find_query", "Filename query exceeds the bounded text contract.");
            var directory = ResolvePath(workspace, relativeDirectory, true);
            if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
            var names = new List<string>();
            var scanned = 0;
            var truncated = false;
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (scanned == 5000) { truncated = true; break; }
                scanned++;
                var name = Path.GetFileName(path);
                if (!StorageFileSystem.IsReparsePoint(path) && IsVisibleFileName(name) &&
                    (string.IsNullOrWhiteSpace(query) || name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    names.Add(name);
                }
            }
            names.Sort(StringComparer.Ordinal);
            offset = names.Count == 0 ? 0 : Math.Min(offset, (names.Count - 1) / limit * limit);
            var page = names.Skip(offset).Take(limit).ToArray();
            var entries = page.Select(name => {
                token.ThrowIfCancellationRequested();
                var path = ResolvePath(workspace, string.IsNullOrEmpty(relativeDirectory) ? name : relativeDirectory.TrimEnd('/', '\\') + "/" + name, false);
                var isDirectory = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
                return new WorkspaceDirectoryEntry { Name = name, IsDirectory = isDirectory,
                    ByteLength = isDirectory ? (long?)null : new FileInfo(path).Length };
            }).ToArray();
            return new WorkspaceDirectoryPage
            { Names = page, Entries = entries, Truncated = truncated || offset + page.Length < names.Count,
                ScannedEntries = scanned, MatchedEntries = names.Count, Offset = offset, ScanLimitReached = truncated };
        }

        // Metadata-only discovery. An identity-only reference is never proof that
        // the current bytes equal a previously observed revision.
        public ResourceDescriptor Describe(WorkspaceDescriptor workspace, string relativePath)
        {
            var path = ResolvePath(workspace, relativePath, false);
            if (Directory.Exists(path))
            {
                var segments = new[] { "directory", workspace.WorkspaceId }
                    .Concat(relativePath.Replace('\\', '/').Split('/')).ToArray();
                var directory = new ResourceDescriptor
                {
                    Reference = new ResourceRef(ResourceUri.Create("file", segments)),
                    Provider = "file", Kind = "directory", Title = Path.GetFileName(path),
                    Mutable = false, Tracking = "metadata-only"
                };
                directory.Representations.Add(ResourceRepresentations.Metadata);
                directory.Metadata["relativePath"] = relativePath;
                return directory;
            }
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                ResolvePath(workspace, relativePath, false);
                var file = new FileInfo(path);
                if (!file.Exists)
                {
                    ObserveMissing(scope, id);
                    throw new FileNotFoundException("Workspace file was not found.", path);
                }
                var descriptor = new ResourceDescriptor
                {
                    Reference = new ResourceRef(ResourceUri.Create("file", id)),
                    Provider = "file", Kind = "file", Title = file.Name,
                    ByteLength = file.Length, Mutable = !workspace.ReadOnly,
                    Tracking = "metadata-only"
                };
                descriptor.Representations.Add(ResourceRepresentations.Metadata);
                descriptor.Representations.Add(ResourceRepresentations.Raw);
                if (!RasterImageHeader.IsSupportedExtension(relativePath))
                    descriptor.Representations.Add(ResourceRepresentations.Text);
                // Image capability is advertised only after inspecting the exact bytes.
                descriptor.Metadata["relativePath"] = relativePath;
                return descriptor;
            }
        }

        private static bool IsVisibleFileName(string name)
        {
            return !name.Equals(".rnassistant", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals(".git", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals(".codex", StringComparison.OrdinalIgnoreCase) &&
                !name.StartsWith(".env", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".pem", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith(".key", StringComparison.OrdinalIgnoreCase);
        }

        public WorkspaceFileObservation ReadText(WorkspaceDescriptor workspace, string relativePath,
            CancellationToken token = default(CancellationToken))
        { return ReadContent(workspace, relativePath, false, token); }

        // A model read admits only the selected text into memory. A source that
        // fits the delivery budget can still become a complete text observation.
        public WorkspaceFileObservation ReadModelText(WorkspaceDescriptor workspace, string relativePath,
            int maximumCharacters, CancellationToken token = default(CancellationToken))
        {
            if (maximumCharacters < 1 || maximumCharacters > MaximumWindowTextCharacters)
                throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
            if (maximumCharacters < MaximumTextBytes)
                return ReadTextWindow(workspace, relativePath,
                    new ResourceTextWindow(0, maximumCharacters, false, maximumCharacters, true), token,
                    promoteCompleteText: true);
            try
            {
                var whole = ReadText(workspace, relativePath, token);
                if (whole.Text.Length <= maximumCharacters) return whole;
            }
            catch (WorkspaceFileException error) when (error.Code == "file_too_large") { }
            return ReadTextWindow(workspace, relativePath,
                new ResourceTextWindow(0, maximumCharacters, false, maximumCharacters, true), token,
                promoteCompleteText: true);
        }

        public WorkspaceFileObservation ReadTextLines(WorkspaceDescriptor workspace, string relativePath,
            int startLine, int lineCount, CancellationToken token = default(CancellationToken),
            int maximumCharacters = MaximumWindowTextCharacters)
        {
            if (startLine < 1 || lineCount < 1 ||
                maximumCharacters < 1 || maximumCharacters > MaximumWindowTextCharacters)
                throw new WorkspaceFileException("resource_lines_invalid", "Use positive startLine and lineCount within the model read budget.");
            return ReadTextWindow(workspace, relativePath, new ResourceTextWindow(startLine, lineCount, true, maximumCharacters), token);
        }

        public WorkspaceFileObservation ReadTextCharacters(WorkspaceDescriptor workspace, string relativePath,
            int startChar, int charCount, CancellationToken token = default(CancellationToken),
            int maximumCharacters = MaximumWindowTextCharacters)
        {
            if (startChar < 0 || startChar > MaximumWindowTextCharacters || charCount < 1 ||
                maximumCharacters < 1 || maximumCharacters > MaximumWindowTextCharacters ||
                charCount > maximumCharacters)
                throw new WorkspaceFileException("resource_chars_invalid",
                    "Use zero-based startChar and a positive charCount within the selected read budget.");
            return ReadTextWindow(workspace, relativePath, new ResourceTextWindow(startChar, charCount, false, maximumCharacters), token);
        }

        public WorkspaceFileObservation ReadVbaProcedure(WorkspaceDescriptor workspace, string relativePath,
            string name, string kind, int maximumCharacters, out ResourceProcedureSelection procedure,
            CancellationToken token = default(CancellationToken))
        {
            VbaProcedureSelector.Validate(name, kind);
            var snapshot = CaptureFile(workspace, relativePath, long.MaxValue, token);
            try
            {
                using (var input = OpenExactRead(workspace, relativePath, snapshot.Reference, long.MaxValue, token))
                using (var reader = new StreamReader(input, StrictUtf8, false, 81920))
                    procedure = VbaProcedureSelector.Select(reader, name, kind, token);
            }
            catch (DecoderFallbackException)
            { throw new WorkspaceFileException("encoding_ambiguous", "Only strict UTF-8 text is supported."); }
            VbaProcedureSelector.RequireFits(procedure, maximumCharacters);
            // Decode the same immutable bytes, never recapture a possibly newer file.
            return ReadTextWindow(workspace, relativePath,
                new ResourceTextWindow(procedure.StartChar, procedure.EndChar - procedure.StartChar, false, maximumCharacters), token, snapshot);
        }

        internal MarkdownDocumentAnalysis ReadMarkdownAnalysis(WorkspaceDescriptor workspace, string relativePath,
            out WorkspaceFileSnapshot snapshot, out string text, CancellationToken token)
        {
            if (!DocumentArtifactStore.IsMarkdownPath(relativePath))
                throw new WorkspaceFileException("resource_section_unsupported", "Markdown structure requires an .md or .markdown file.");
            var maximumBytes = 4L * MarkdownAnalysisService.MaximumCharacters + 3;
            snapshot = CaptureFile(workspace, relativePath, maximumBytes, token);
            var source = new StringBuilder();
            try
            {
                using (var input = OpenExactRead(workspace, relativePath, snapshot.Reference, maximumBytes, token))
                using (var reader = new StreamReader(input, StrictUtf8, false, 81920))
                {
                    var buffer = new char[81920];
                    int count;
                    while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (source.Length > MarkdownAnalysisService.MaximumCharacters - count)
                            throw new WorkspaceFileException("markdown_too_large", "Markdown exceeds the structure analysis bound; use source line/character selectors.");
                        source.Append(buffer, 0, count);
                    }
                }
            }
            catch (DecoderFallbackException)
            { throw new WorkspaceFileException("encoding_ambiguous", "Only strict UTF-8 text is supported."); }
            text = source.ToString();
            try { return MarkdownAnalysisService.Analyze(text, false); }
            catch (MarkdownAnalysisException error) { throw new WorkspaceFileException(error.Code, error.Message); }
        }

        public WorkspaceFileObservation ReadMarkdownSection(WorkspaceDescriptor workspace, string relativePath,
            string section, int maximumCharacters, CancellationToken token = default(CancellationToken))
        {
            WorkspaceFileSnapshot snapshot;
            string text;
            var analysis = ReadMarkdownAnalysis(workspace, relativePath, out snapshot, out text, token);
            MarkdownSection selected;
            try { selected = MarkdownSectionSelector.Select(analysis, section, maximumCharacters); }
            catch (MarkdownSectionException error) { throw new WorkspaceFileException(error.Code, error.Message); }
            // Select from the captured immutable bytes; do not recapture the live file.
            return ReadTextWindow(workspace, relativePath,
                new ResourceTextWindow(selected.Start, selected.End - selected.Start, false, maximumCharacters), token, snapshot);
        }

        // Application-only bounded text view. An exact continuation consumes only
        // its published raw revision; a missing/corrupt text view is not repaired.
        public WorkspaceFileObservation ReadTextViewCharacters(WorkspaceDescriptor workspace, string relativePath,
            int startChar, int charCount, ResourceRef exact = null, CancellationToken token = default(CancellationToken))
        {
            if (startChar < 0 || startChar > MaximumWindowTextCharacters ||
                charCount < ResourceReadRequest.MinimumCharacters || charCount > ResourceReadRequest.MaximumCharacters)
                throw new WorkspaceFileException("resource_chars_invalid",
                    "Use zero-based startChar and charCount from 128 to 32000.");
            WorkspaceFileSnapshot pinned = null;
            if (exact != null)
            {
                RequireExactPath(workspace, relativePath, exact);
                var raw = PublishedEvidence(exact, ResourceRepresentations.Raw);
                if (_revisions.GetView(raw.ScopeId, exact, ResourceRepresentations.Text) != null)
                    throw new WorkspaceFileException("snapshot_unavailable",
                        "The published text view must be read without substituting a raw view.");
                pinned = new WorkspaceFileSnapshot(relativePath, raw);
            }
            return ReadTextWindow(workspace, relativePath,
                new ResourceTextWindow(startChar, charCount, false, ResourceReadRequest.MaximumCharacters, true), token, pinned);
        }

        private WorkspaceFileObservation ReadTextWindow(WorkspaceDescriptor workspace, string relativePath,
            ResourceTextWindow window, CancellationToken token, WorkspaceFileSnapshot pinned = null,
            bool promoteCompleteText = false)
        {
            // Pin raw bytes once; decode the retained revision with fixed buffers.
            // A selected text range never claims the whole raw/text view.
            var snapshot = pinned ?? CaptureFile(workspace, relativePath, long.MaxValue, token);
            using (var input = OpenExactRead(workspace, relativePath, snapshot.Reference,
                long.MaxValue, token))
            {
                window.Read(input, token);
            }
            var text = window.Text;
            var payload = PayloadRef.FromBlob(_blobs.StoreText(text, "text/plain; charset=utf-8"));
            var raw = snapshot.Evidence;
            var complete = promoteCompleteText && window.Start == 0 && window.End == window.TotalCharacters;
            var coverage = complete ? ResourceCoverage.Whole() :
                new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: window.Start, end: window.End);
            if (complete)
                _revisions.RegisterView(raw.ScopeId, new ResourceRevisionView(snapshot.Reference,
                    ResourceRepresentations.Text, snapshot.ContentSha256, payload, coverage));
            return new WorkspaceFileObservation { RelativePath = relativePath, Text = text,
                Reference = snapshot.Reference, Offset = window.Start, TotalCharacters = window.TotalCharacters,
                SourceByteLength = snapshot.ByteLength, ContentSha256 = snapshot.ContentSha256,
                Evidence = new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), raw.ScopeId,
                    raw.Resource, ResourceRepresentations.Text, coverage,
                    complete, raw.AuthorityGeneration, payload, raw.Dependencies, contentSha256: raw.ContentSha256) };
        }

        // Slice a captured/read-back source, never a candidate or a new live read.
        public WorkspaceFileObservation SelectTextRange(WorkspaceFileObservation source, int start, int length)
        {
            if (source?.Text == null || start < 0 || length < 0 || start > source.Text.Length - length || source.Offset != 0)
                throw new ArgumentException("A bounded range of a complete captured source is required.");
            var whole = source.Evidence ?? PublishedEvidence(source.Reference, ResourceRepresentations.Text);
            if (!whole.Complete || whole.Coverage.Kind != ResourceCoverageKinds.Whole)
                throw new ArgumentException("A complete captured source is required.");
            var text = source.Text.Substring(start, length);
            var payload = PayloadRef.FromBlob(_blobs.StoreText(text, "text/plain; charset=utf-8"));
            return new WorkspaceFileObservation { RelativePath = source.RelativePath, Text = text,
                Reference = source.Reference.Copy(), Offset = start, TotalCharacters = source.Text.Length,
                SourceByteLength = source.SourceByteLength ?? whole.Payload.ByteLength,
                ContentSha256 = source.ContentSha256, AuthorityCommit = source.AuthorityCommit,
                Evidence = new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), whole.ScopeId,
                    whole.Resource, whole.View, new ResourceCoverage(ResourceCoverageKinds.CharacterRange, start: start, end: start + length),
                    false, whole.AuthorityGeneration, payload, whole.Dependencies, contentSha256: whole.ContentSha256) };
        }

        public WorkspaceFileObservation ReadBytes(WorkspaceDescriptor workspace, string relativePath)
        { return ReadContent(workspace, relativePath, true); }

        public WorkspaceFileSnapshot CaptureFile(WorkspaceDescriptor workspace, string relativePath, long maximumBytes,
            CancellationToken token = default(CancellationToken), Action<FileTransferProgress> progress = null,
            bool markUnknownOnSizeRefusal = false)
        { return CaptureFileCore(workspace, relativePath, maximumBytes, token, progress, markUnknownOnSizeRefusal, false); }

        // Only explicit inspection or the owner of this exact failed write can
        // reconcile it. Check the attempt under the same lease as the observation.
        internal WorkspaceFileObservation InspectModelText(WorkspaceDescriptor workspace, string relativePath,
            int maximumCharacters, CancellationToken token, string expectedAttemptId = null)
        {
            if (maximumCharacters < 1 || maximumCharacters > MaximumWindowTextCharacters)
                throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
            var snapshot = CaptureFileCore(workspace, relativePath, long.MaxValue, token, null, false, true, expectedAttemptId);
            try
            {
                return ReadTextWindow(workspace, relativePath,
                    new ResourceTextWindow(0, maximumCharacters, false, maximumCharacters, true), token, snapshot, true);
            }
            catch (WorkspaceFileException error)
            { throw new WorkspaceFileException(error.Code, error.Message, snapshot.Reference.Identity); }
        }

        private WorkspaceFileSnapshot CaptureFileCore(WorkspaceDescriptor workspace, string relativePath, long maximumBytes,
            CancellationToken token, Action<FileTransferProgress> progress, bool markUnknownOnSizeRefusal, bool inspect,
            string expectedAttemptId = null)
        {
            if (maximumBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            token.ThrowIfCancellationRequested();
            var path = ResolvePath(workspace, relativePath, false);
            using (AcquireFileScope(path, out var id, out var scope, token))
            {
                token.ThrowIfCancellationRequested();
                ResolvePath(workspace, relativePath, false);
                var pending = _journal.Unresolved(scope);
                if (expectedAttemptId != null)
                {
                    // Publication can be durable even when its acknowledgement was lost.
                    // In that case inspect the live file below, without resolving the attempt again.
                    var matches = pending.Count == 0
                        ? _authority.CaptureAddressed(scope, Array.Empty<ResourceIdentity>()).FindMutationCommit(expectedAttemptId)?.HeadChanges
                            .Any(change => change.Identity.Equals(Identity(id))) == true
                        : pending.Count == 1 && pending[0].AttemptId == expectedAttemptId;
                    if (!matches)
                        throw new WorkspaceFileException("inspection_changed", "The pending file operation changed before inspection.");
                }
                if (pending.Count != 0)
                {
                    if (!inspect) throw UnresolvedFile();
                    if (pending.Count != 1 || pending[0].State != MutationAttemptState.DispatchMayHaveOccurred ||
                        !pending[0].Target.Equals(Identity(id)) || pending[0].Operation == "files.mkdir" ||
                        ((pending[0].Operation == "files.create" || pending[0].Operation == "files.replace") &&
                            pending[0].Payload?.ContentType == "application/octet-stream"))
                        throw new WorkspaceFileException("recovery_ambiguous", "The pending operation requires manual inspection.", Identity(id));
                    try
                    {
                        var result = ReconcileUnderLease(workspace, relativePath, path, id, scope, pending, token);
                        var current = result.Current;
                        if (current == null)
                            throw new WorkspaceFileException("resource_not_found", "The file is absent after inspection. The earlier effect remains unknown.");
                        if (current.RelativePath != relativePath)
                            throw new WorkspaceFileException("target_changed", "The file is now at " + current.RelativePath + ". Read that path explicitly.");
                        var revision = _revisions.GetRevision(scope, current.Reference);
                        _revisions.RegisterView(scope, new ResourceRevisionView(current.Reference, ResourceRepresentations.Raw,
                            revision.ContentSha256, revision.Payload, ResourceCoverage.Whole()));
                        return new WorkspaceFileSnapshot(relativePath, PublishedEvidence(current.Reference, ResourceRepresentations.Raw));
                    }
                    catch (WorkspaceFileException error) when (error.Code != "target_changed")
                    { throw new WorkspaceFileException(error.Code, error.Message, Identity(id)); }
                    catch (Exception error) when (error is UnauthorizedAccessException || error is IOException && !(error is WorkspaceFileException))
                    { throw new WorkspaceFileException("inspection_unavailable", error.Message, Identity(id)); }
                }
                if (!File.Exists(path))
                {
                    ObserveMissing(scope, id);
                    throw new FileNotFoundException("Workspace file was not found.", path);
                }
                using (var source = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 81920, FileOptions.SequentialScan))
                {
                    return CaptureOpened(relativePath, source, id, scope, maximumBytes, token, progress, markUnknownOnSizeRefusal);
                }
            }
        }

        private WorkspaceFileSnapshot CaptureOpened(string relativePath, FileStream source, string id,
            ResourceAuthorityScopeId scope, long maximumBytes, CancellationToken token,
            Action<FileTransferProgress> progress = null, bool markUnknownOnSizeRefusal = false)
        {
            if (source.Length > maximumBytes)
            {
                if (markUnknownOnSizeRefusal) ObserveUnknown(scope, id, "file_too_large");
                throw new WorkspaceFileException("file_too_large", "Source exceeds this operation's byte budget.");
            }
            long length;
            var hash = ChatBlobStore.HashFile(source, out length, token, progress);
            var state = _authority.Capture(scope);
            var previous = state.GetHead(Identity(id));
            var retained = previous?.Knowledge == HeadKnowledge.Known
                ? _revisions.GetRevision(scope, previous.Revision) : null;
            ResourceRef exact;
            if (retained?.ContentSha256 == hash)
            {
                // A live match cannot silently repair a missing/corrupt
                // historical body. Validate its retained content first.
                using (OpenRetainedStream(retained.Payload, maximumBytes, token, progress)) { }
                exact = previous.Revision.Copy();
                _revisions.RegisterView(scope, new ResourceRevisionView(exact, ResourceRepresentations.Raw,
                    hash, retained.Payload, ResourceCoverage.Whole()));
            }
            else
            {
                var payload = PayloadRef.FromBlob(_blobs.StoreHashedFile(source, hash, length,
                    "application/octet-stream", token, progress));
                token.ThrowIfCancellationRequested();
                exact = NewRevision(id);
                _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash, payload, previous?.Revision));
                _revisions.RegisterView(scope, new ResourceRevisionView(exact, ResourceRepresentations.Raw,
                    hash, payload, ResourceCoverage.Whole()));
                token.ThrowIfCancellationRequested();
                _authority.Publish(ResourceAuthorityCommit.Create(scope, state.Generation, null,
                    new[] { new ResourceHeadChange(Identity(id), previous,
                        ResourceHeadState.Known(exact, state.Generation + 1)) },
                    previous == null ? AuthorityCommitReason.InitialObservation : AuthorityCommitReason.ExternalDrift));
            }
            return new WorkspaceFileSnapshot(relativePath, PublishedEvidence(exact, ResourceRepresentations.Raw));
        }

        // The caller owns/disposes the stream and schedules this work off the UI
        // thread. No file lease is held while a parser consumes retained bytes.
        public Stream OpenExactRead(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact, long maximumBytes,
            CancellationToken token = default(CancellationToken), Action<FileTransferProgress> progress = null,
            bool requireSeek = false)
        {
            if (maximumBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            token.ThrowIfCancellationRequested();
            RequireExactPath(workspace, relativePath, exact);
            var evidence = PublishedEvidence(exact, ResourceRepresentations.Raw);
            if (evidence.Payload.ByteLength > maximumBytes)
                throw new WorkspaceFileException("file_too_large", "Source exceeds this operation's byte budget.");
            return OpenRetainedStream(evidence.Payload, maximumBytes, token, progress, requireSeek);
        }

        // Metadata-only provenance validation for a captured page/annotation; never refreshes the working file.
        public WorkspaceFileSnapshot DescribeExactSource(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact)
        {
            RequireExactPath(workspace, relativePath, exact);
            return new WorkspaceFileSnapshot(relativePath, PublishedEvidence(exact, ResourceRepresentations.Raw));
        }

        public ResourceEvidence PublishTreeView(WorkspaceFileSnapshot snapshot, string body, ResourceCoverage coverage)
        {
            if (snapshot == null || body == null || coverage == null ||
                coverage.Kind != ResourceCoverageKinds.JsonPath && coverage.Kind != ResourceCoverageKinds.YamlPath)
                throw new ArgumentException("An exact structured tree selection is required.");
            var raw = PublishedEvidence(snapshot.Reference, ResourceRepresentations.Raw);
            if (raw.ContentSha256 != snapshot.ContentSha256)
                throw new WorkspaceFileException("snapshot_unavailable", "Exact structured source changed.");
            var payload = PayloadRef.FromBlob(_blobs.StoreText(body, "application/json; charset=utf-8"));
            _revisions.RegisterView(raw.ScopeId, new ResourceRevisionView(snapshot.Reference,
                ResourceRepresentations.Tree, snapshot.ContentSha256, payload, coverage));
            return new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), raw.ScopeId,
                snapshot.Reference, ResourceRepresentations.Tree, coverage, false, raw.AuthorityGeneration, payload,
                raw.Dependencies, contentSha256: snapshot.ContentSha256);
        }

        public ResourceEvidence PublishPdfPageText(WorkspaceFileSnapshot snapshot, int pageIndex,
            string body, ResourceCoverage coverage, int pageCount)
        {
            if (snapshot == null || body == null || pageIndex < 0 || pageCount <= pageIndex ||
                coverage?.Kind != ResourceCoverageKinds.CharacterRange ||
                coverage.Address != "pdf-page:" + pageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                !coverage.Start.HasValue || !coverage.End.HasValue ||
                coverage.End.Value - coverage.Start.Value != body.Length)
                throw new ArgumentException("An exact PDF page text window is required.");
            var raw = PublishedEvidence(snapshot.Reference, ResourceRepresentations.Raw);
            if (raw.ContentSha256 != snapshot.ContentSha256)
                throw new WorkspaceFileException("snapshot_unavailable", "Exact PDF original changed.");
            var payload = PayloadRef.FromBlob(_blobs.StoreText(body, "text/plain; charset=utf-8"));
            var key = PdfAttachmentTextExtractor.PageViewProfile + ":" +
                pageIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                ":" + coverage.Start.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                ":" + coverage.End.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _revisions.RegisterView(raw.ScopeId, new ResourceRevisionView(snapshot.Reference,
                key, snapshot.ContentSha256, payload, coverage));
            return new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), raw.ScopeId,
                snapshot.Reference, ResourceRepresentations.Text, coverage, false, raw.AuthorityGeneration,
                payload, raw.Dependencies, contentSha256: snapshot.ContentSha256,
                readMetadata: new ResourceReadMetadata(extractionProfile: PdfAttachmentTextExtractor.PageViewProfile,
                    sourcePageCount: pageCount));
        }

        public ResourceEvidence PublishPdfPageRangeText(WorkspaceFileSnapshot snapshot, string body,
            ResourceCoverage coverage, int pageCount)
        {
            if (snapshot == null || body == null || coverage?.Kind != ResourceCoverageKinds.PageRange ||
                !coverage.Start.HasValue || !coverage.End.HasValue || coverage.End.Value <= coverage.Start.Value ||
                pageCount < coverage.End.Value)
                throw new ArgumentException("An exact PDF page range is required.");
            var raw = PublishedEvidence(snapshot.Reference, ResourceRepresentations.Raw);
            if (raw.ContentSha256 != snapshot.ContentSha256)
                throw new WorkspaceFileException("snapshot_unavailable", "Exact PDF original changed.");
            var payload = PayloadRef.FromBlob(_blobs.StoreText(body, "text/plain; charset=utf-8"));
            var key = PdfAttachmentTextExtractor.RangeViewProfile + ":" +
                coverage.Start.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                coverage.End.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _revisions.RegisterView(raw.ScopeId, new ResourceRevisionView(snapshot.Reference,
                key, snapshot.ContentSha256, payload, coverage));
            return new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), raw.ScopeId,
                snapshot.Reference, ResourceRepresentations.Text, coverage, false, raw.AuthorityGeneration,
                payload, raw.Dependencies, contentSha256: snapshot.ContentSha256,
                readMetadata: new ResourceReadMetadata(extractionProfile: PdfAttachmentTextExtractor.RangeViewProfile,
                    sourcePageCount: pageCount));
        }

        private Stream OpenRetainedStream(PayloadRef payload, long maximumBytes, CancellationToken token,
            Action<FileTransferProgress> progress, bool requireSeek = false)
        {
            if (payload == null) throw new WorkspaceFileException("snapshot_unavailable", "Exact source payload is unavailable.");
            try { return _blobs.OpenVerifiedRead(payload.ToBlobReference(), maximumBytes, token, progress, requireSeek); }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                error is UnauthorizedAccessException || error is CryptographicException)
            { throw new WorkspaceFileException("snapshot_unavailable", "Exact source payload is missing or corrupt."); }
        }

        private WorkspaceFileObservation ReadContent(WorkspaceDescriptor workspace, string relativePath, bool raw,
            CancellationToken token = default(CancellationToken))
        {
            token.ThrowIfCancellationRequested();
            var path = ResolvePath(workspace, relativePath, false);
            using (AcquireFileScope(path, out var id, out var scope, token))
            {
                EnsureNoUnresolved(scope);
                ResolvePath(workspace, relativePath, false);
                if (!File.Exists(path))
                {
                    ObserveMissing(scope, id);
                    throw new FileNotFoundException("Workspace file was not found.", path);
                }
                byte[] bytes;
                string text;
                try { bytes = ReadBounded(path); text = raw ? null : Decode(bytes); }
                catch (WorkspaceFileException ex) when (ex.Code == "encoding_ambiguous")
                {
                    ObserveUnknown(scope, id, ex.Code);
                    throw;
                }
                token.ThrowIfCancellationRequested();
                var exact = Observe(scope, id, bytes, raw);
                var snapshot = _authority.Capture(scope);
                var viewName = raw ? ResourceRepresentations.Raw : ResourceRepresentations.Text;
                var view = _revisions.GetView(scope, exact, viewName);
                if (view?.Payload == null || snapshot.GetHead(Identity(id))?.Revision?.Revision != exact.Revision)
                    throw new WorkspaceFileException("snapshot_unavailable", "Exact observed file view is unavailable.");
                return new WorkspaceFileObservation
                { RelativePath = relativePath, Text = text, Bytes = bytes, Reference = exact, ContentSha256 = Hash(bytes),
                    SourceByteLength = bytes.LongLength,
                    Evidence = new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), scope, exact,
                        viewName, ResourceCoverage.Whole(), true, snapshot.Generation, view.Payload,
                        contentSha256: Hash(bytes)) };
            }
        }

        public ResourceAuthoritySnapshotSet CaptureAuthority(IEnumerable<ResourceEvidence> evidence)
        {
            var scopes = (evidence ?? Enumerable.Empty<ResourceEvidence>()).Where(item => item != null)
                .Select(item => item.ScopeId).Distinct().ToArray();
            try { return ResourceJournal.CapturePublished(_authority, _journal, scopes, false, CancellationToken.None); }
            catch (ResourceRequestException error) when (error.ErrorCode == "RESOURCE_AUTHORITY_NOT_READY")
            { throw UnresolvedFile(); }
        }

        public WorkspaceFileObservation ReadExactText(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact)
        { return ReadExactContent(workspace, relativePath, exact, ResourceRepresentations.Text); }

        public WorkspaceFileObservation ReadExactBytes(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact)
        { return ReadExactContent(workspace, relativePath, exact, ResourceRepresentations.Raw); }

        private WorkspaceFileObservation ReadExactContent(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact, string view)
        {
            RequireExactPath(workspace, relativePath, exact);
            return ReadPublishedContent(relativePath, exact, view);
        }

        private void RequireExactPath(WorkspaceDescriptor workspace, string relativePath, ResourceRef exact)
        {
            var path = ResolvePath(workspace, relativePath, false);
            var id = FileIdentity(path);
            if (exact == null || !exact.IsExact || exact.Uri != ResourceUri.Create("file", id))
                throw new WorkspaceFileException("invalid_resource_ref", "Exact reference does not belong to this file.");
        }

        internal WorkspaceFileObservation ReadSnapshotText(WorkspaceDescriptor workspace,
            RetainedWebSnapshot snapshot, string relativePath)
        { return ReadSnapshotContent(workspace, snapshot, relativePath, false); }

        internal WorkspaceFileObservation ReadSnapshotBytes(WorkspaceDescriptor workspace,
            RetainedWebSnapshot snapshot, string relativePath)
        { return ReadSnapshotContent(workspace, snapshot, relativePath, true); }

        private WorkspaceFileObservation ReadSnapshotContent(WorkspaceDescriptor workspace,
            RetainedWebSnapshot snapshot, string relativePath, bool raw)
        {
            if (snapshot == null || snapshot.WorkspaceId != workspace.WorkspaceId)
                throw new WorkspaceFileException("invalid_resource_ref", "Snapshot belongs to another workspace.");
            var file = snapshot.Files.SingleOrDefault(item => item.Path == relativePath);
            if (file == null) throw new WorkspaceFileException("invalid_resource_ref", "Path is not in this exact snapshot.");
            var observed = ReadPublishedContent(relativePath, file.Reference, raw ? file.View : ResourceRepresentations.Text);
            if (!file.Matches(observed.Evidence.Payload))
                throw new WorkspaceFileException("snapshot_unavailable", "Snapshot file payload does not match its exact revision.");
            return observed;
        }

        private WorkspaceFileObservation ReadPublishedContent(string relativePath, ResourceRef exact, string viewName)
        {
            var evidence = PublishedEvidence(exact, viewName);
            if (evidence.Payload.ByteLength > MaximumTextBytes)
                throw new WorkspaceFileException("file_too_large", "Exact file exceeds the one MiB whole-read bound; use a retained source stream.");
            var bytes = _blobs.ReadBytes(evidence.Payload.ToBlobReference());
            if (bytes == null)
                throw new WorkspaceFileException("snapshot_unavailable", "Exact file payload is missing or corrupt.");
            return new WorkspaceFileObservation
            { RelativePath = relativePath, Text = viewName == ResourceRepresentations.Text ? Decode(bytes) : null,
                Bytes = bytes, Reference = exact.Copy(), ContentSha256 = evidence.ContentSha256, Evidence = evidence,
                SourceByteLength = bytes.LongLength };
        }

        // Presentation-only read of an exact revision already scoped by the calling chat.
        // No live path lookup, refresh, replay or new authority is performed here.
        public string ReadRetainedComparisonText(ResourceRef exact, int maximumCharacters)
        {
            if (maximumCharacters < 1) throw new ArgumentOutOfRangeException(nameof(maximumCharacters));
            var address = ResourceUri.Parse(exact.Uri);
            if (!exact.IsExact || address.Provider != "file" || address.Segments.Count != 1)
                throw new WorkspaceFileException("invalid_resource_ref", "An exact file revision is required.");
            var scope = Scope(address.Segments[0]);
            var view = _revisions.GetView(scope, exact, ResourceRepresentations.Text) != null
                ? ResourceRepresentations.Text : ResourceRepresentations.Raw;
            var evidence = PublishedEvidence(exact, view);
            if (evidence.Payload.ByteLength > maximumCharacters * 4L)
                throw new WorkspaceFileException("file_too_large", "Retained comparison exceeds its display budget.");
            var bytes = _blobs.ReadBytes(evidence.Payload.ToBlobReference());
            if (bytes == null) throw new WorkspaceFileException("snapshot_unavailable", "Retained comparison is unavailable.");
            var text = Decode(bytes);
            if (text.Length > maximumCharacters) throw new WorkspaceFileException("file_too_large", "Retained comparison exceeds its display budget.");
            return text;
        }

        private ResourceEvidence PublishedEvidence(ResourceRef exact, string viewName)
        {
            var address = ResourceUri.Parse(exact.Uri);
            if (!exact.IsExact || address.Provider != "file" || address.Segments.Count != 1)
                throw new WorkspaceFileException("invalid_resource_ref", "A published exact file reference is required.");
            var id = address.Segments[0];
            var scope = Scope(id);
            var snapshot = _authority.Capture(scope);
            if (!snapshot.Commits.Any(commit => commit.HeadChanges.Any(change =>
                change.After.Knowledge == HeadKnowledge.Known &&
                change.After.Revision.Revision == exact.Revision)))
                throw new WorkspaceFileException("snapshot_unavailable", "Exact file revision was not published.");
            var revision = _revisions.GetRevision(scope, exact);
            var view = _revisions.GetView(scope, exact, viewName);
            if (view?.Payload == null || view.Coverage?.Kind != ResourceCoverageKinds.Whole ||
                view.ContentSha256 != view.Payload.Sha256 || revision?.ContentSha256 != view.ContentSha256)
                throw new WorkspaceFileException("snapshot_unavailable", "Exact whole-file view is unavailable.");
            return new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), scope, exact,
                    viewName, ResourceCoverage.Whole(), true, snapshot.Generation, view.Payload,
                    contentSha256: view.ContentSha256);
        }

        public WorkspaceFileObservation CreateText(WorkspaceDescriptor workspace, string relativePath, string text,
            Action onDispatch = null, string effectOperation = null, ResourceMutationOrigin origin = null)
        {
            if (TextByteLength(text) > MaximumTextBytes)
                return WriteStagedText(workspace, relativePath, text, null, onDispatch, effectOperation, origin);
            return CreateTextCore(workspace, relativePath, text, null, "files.create", onDispatch, effectOperation, origin);
        }

        public WorkspaceFileObservation CopyText(WorkspaceDescriptor workspace, string sourceRelativePath,
            ResourceRef expectedSource, string targetRelativePath, Action onDispatch = null, string effectOperation = null,
            ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var sourcePath = ResolvePath(workspace, sourceRelativePath, false, true);
            if (RequiresStreamedFile(sourcePath, expectedSource))
                return CopyStreamedText(workspace, sourceRelativePath, expectedSource,
                    targetRelativePath, onDispatch, effectOperation, origin);
            var source = ReadText(workspace, sourceRelativePath);
            if (expectedSource == null || expectedSource.Uri != source.Reference.Uri ||
                expectedSource.Revision != source.Reference.Revision)
                throw new WorkspaceFileException("target_conflict", "Source changed since the accepted complete read.");
            return CreateTextCore(workspace, targetRelativePath, source.Text,
                source.Reference, "files.copy", onDispatch, effectOperation, origin);
        }

        // An in-workspace move keeps the logical file id but advances its revision:
        // old path observations must be refreshed after the locator changes.
        public WorkspaceFileObservation MoveText(WorkspaceDescriptor workspace, string sourceRelativePath,
            ResourceRef expectedSource, string targetRelativePath, Action onDispatch = null, string effectOperation = null,
            ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var source = ResolvePath(workspace, sourceRelativePath, false, true);
            var target = ResolvePath(workspace, targetRelativePath, false, true);
            if (source == target)
                throw new WorkspaceFileException("target_conflict", "Move source and target must differ.");
            var streamed = RequiresStreamedFile(source, expectedSource);
            if (streamed) AcceptedStreamedTextSource(workspace, sourceRelativePath, expectedSource);
            using (AcquireFileScope(source, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (expectedSource == null || !expectedSource.IsExact || expectedSource.Uri != Identity(id).Uri)
                    throw new WorkspaceFileException("target_conflict", "An exact accepted source read is required.");
                if (!File.Exists(source))
                {
                    ObserveMissing(scope, id);
                    throw new WorkspaceFileException("target_conflict", "Move source is missing.");
                }
                byte[] bytes = null;
                try { if (!streamed) { bytes = ReadBounded(source); Decode(bytes); } }
                catch (WorkspaceFileException ex) when (ex.Code == "encoding_ambiguous" || ex.Code == "file_too_large")
                {
                    ObserveUnknown(scope, id, ex.Code);
                    throw;
                }
                var snapshot = _authority.Capture(scope);
                var head = snapshot.GetHead(Identity(id));
                if (head?.Knowledge != HeadKnowledge.Known || head.Revision.Revision != expectedSource.Revision)
                    throw new WorkspaceFileException("target_conflict", "Source authority changed since the accepted read.");
                var revision = _revisions.GetRevision(scope, expectedSource);
                if (revision?.Payload == null)
                    throw new WorkspaceFileException("snapshot_unavailable", "The retained move preimage is unavailable.");
                if (streamed) VerifyLargePatchSource(source, revision);
                var hash = streamed ? revision.ContentSha256 : Hash(bytes);
                if (!streamed && revision.ContentSha256 != hash)
                {
                    Observe(scope, id, bytes);
                    throw new WorkspaceFileException("target_conflict", "Source changed outside RNAssistant since the accepted read.");
                }
                if (!_blobs.HasVerifiedReference(revision.Payload.ToBlobReference()))
                    throw new WorkspaceFileException("snapshot_unavailable", "The retained move preimage is unavailable.");
                if (!Directory.Exists(Path.GetDirectoryName(target)))
                    throw new WorkspaceFileException("target_parent_missing", "Move target parent must already exist.");
                if (File.Exists(target) || Directory.Exists(target) || ExistingLocatorId(target) != null ||
                    PendingMoveFileId(target) != null)
                    throw new WorkspaceFileException("target_exists", "Move never overwrites a target or its prior identity.");
                var attempt = _journal.Prepare(scope, "files.move", Identity(id), expectedSource.Revision, revision.Payload, origin: origin);
                var intent = new FileMoveIntent { AttemptId = attempt.AttemptId, FileId = id,
                    WorkspaceId = workspace.WorkspaceId, SourceRelativePath = sourceRelativePath,
                    TargetRelativePath = targetRelativePath, SourceAbsolutePath = source,
                    TargetAbsolutePath = target, ExpectedSha256 = hash };
                var dispatched = false;
                try
                {
                    SaveMoveIntent(intent);
                    ResolvePath(workspace, sourceRelativePath, false, true);
                    ResolvePath(workspace, targetRelativePath, false, true);
                    if (streamed) VerifyLargePatchSource(source, revision);
                    if ((!streamed && Hash(ReadBounded(source)) != hash) ||
                        File.Exists(target) || Directory.Exists(target) ||
                        ExistingLocatorId(target) != null || PendingMoveFileId(target) != id)
                        throw new WorkspaceFileException("target_conflict", "Move paths changed just before dispatch.");
                    onDispatch?.Invoke();
                    _journal.MarkDispatchMayHaveOccurred(attempt.AttemptId);
                    dispatched = true;
                    File.Move(source, target);
                    FaultPoint?.Invoke("after-dispatch");
                    ResolvePath(workspace, targetRelativePath, false, true);
                    if (File.Exists(source))
                        throw new WorkspaceFileException("read_back_mismatch", "Move read-back did not match its retained preimage.");
                    if (streamed) VerifyLargePatchReadBack(target, revision.Payload);
                    else if (Hash(ReadBounded(target)) != hash)
                        throw new WorkspaceFileException("read_back_mismatch", "Move read-back did not match its retained preimage.");
                    RelocateLocator(source, target, id);
                    FaultPoint?.Invoke("after-locator");
                    var exact = NewRevision(id);
                    _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash,
                        revision.Payload, expectedSource));
                    _revisions.RegisterView(scope, new ResourceRevisionView(exact,
                        streamed ? ResourceRepresentations.Raw : ResourceRepresentations.Text, hash,
                        revision.Payload, ResourceCoverage.Whole()));
                    var current = _authority.Capture(scope);
                    var currentHead = current.GetHead(Identity(id));
                    if (currentHead == null || !currentHead.SameAuthority(head))
                        throw new WorkspaceFileException("authority_conflict", "File authority changed before move publication.");
                    var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), effectOperation ?? "files.move",
                        ResourceEffectOutcome.VerifiedChanged,
                        new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                            before: expectedSource, after: exact, changeKind: "text-move") },
                        "source absent; target bytes and locator verified");
                    var commit = ResourceAuthorityCommit.Create(scope, current.Generation, effect,
                        new[] { new ResourceHeadChange(Identity(id), currentHead,
                            ResourceHeadState.Known(exact, current.Generation + 1, "files.move")) },
                        AuthorityCommitReason.MutationEffect, attempt.AttemptId);
                    _authority.Publish(commit);
                    _journal.Resolve(attempt.AttemptId, commit.CommitId);
                    RemoveMoveIntent(attempt.AttemptId);
                    return new WorkspaceFileObservation { RelativePath = targetRelativePath,
                        Text = streamed ? null : Decode(bytes), Reference = exact, ContentSha256 = hash,
                        SourceByteLength = revision.Payload.ByteLength, AuthorityCommit = commit,
                        Evidence = streamed ? null : new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"),
                            scope, exact, "text", ResourceCoverage.Whole(), true,
                            current.Generation + 1, revision.Payload, contentSha256: hash) };
                }
                catch (Exception ex)
                {
                    if (!dispatched)
                    {
                        _journal.AbandonBeforeDispatch(attempt.AttemptId);
                        RemoveMoveIntent(attempt.AttemptId);
                        throw;
                    }
                    throw new WorkspaceFileException("effect_unknown",
                        "Move dispatch or publication is uncertain; reconcile before retry. " + ex.Message, attempt.Target);
                }
            }
        }

        private WorkspaceFileObservation CreateTextCore(WorkspaceDescriptor workspace, string relativePath,
            string text, ResourceRef copySource, string operation, Action onDispatch, string effectOperation = null, ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var path = ResolvePath(workspace, relativePath, false, true);
            if (File.Exists(path) || Directory.Exists(path))
                throw new WorkspaceFileException("target_exists", "Create does not overwrite an existing target.");
            var bytes = Encode(text);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (File.Exists(path)) throw new WorkspaceFileException("target_exists", "Target appeared before dispatch.");
                var head = _authority.Capture(scope).GetHead(Identity(id));
                if (head != null) throw new WorkspaceFileException("target_conflict", "The path has prior resource history; inspect it before reuse.");
                return Mutate(scope, id, relativePath, bytes, null, null, operation, onDispatch, markDispatch =>
                {
                    ResolvePath(workspace, relativePath, false, true);
                    markDispatch();
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    ResolvePath(workspace, relativePath, false, true);
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
                }, path, copySource, effectOperation: effectOperation, origin: origin);
            }
        }

        public WorkspaceFileObservation ReplaceText(WorkspaceDescriptor workspace, string relativePath,
            ResourceRef expected, string text, Action onDispatch = null, string effectOperation = null, ResourceMutationOrigin origin = null)
        {
            if (TextByteLength(text) > MaximumTextBytes || IsLargeExpected(expected))
                return WriteStagedText(workspace, relativePath, text, expected, onDispatch, effectOperation, origin);
            try { return ReplaceTextCore(workspace, relativePath, expected, text, null, "files.replace", onDispatch, effectOperation, origin); }
            catch (WorkspaceFileException error) when (error.Code == "file_too_large")
            { return WriteStagedText(workspace, relativePath, text, expected, onDispatch, effectOperation, origin); }
        }

        public WorkspaceFileObservation RestoreHistoricalText(WorkspaceDescriptor workspace, string relativePath,
            ResourceRef expectedCurrent, ResourceRef historical, Action onDispatch = null)
        {
            var text = ReadExactText(workspace, relativePath, historical).Text;
            return ReplaceTextCore(workspace, relativePath, expectedCurrent, text,
                historical, "files.restore", onDispatch);
        }

        // Move the accepted whole text to workspace-local managed trash. No unlink
        // fallback is allowed if the move or read-back cannot be verified.
        public WorkspaceFileDeletion DeleteText(WorkspaceDescriptor workspace, string relativePath,
            ResourceRef expected, Action onDispatch = null, string effectOperation = null,
            ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var path = ResolvePath(workspace, relativePath, false, true);
            var streamed = RequiresStreamedFile(path, expected);
            if (streamed) AcceptedStreamedTextSource(workspace, relativePath, expected);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (expected == null || !expected.IsExact || expected.Uri != Identity(id).Uri)
                    throw new WorkspaceFileException("target_conflict", "An exact accepted file read is required.");
                if (!File.Exists(path))
                {
                    ObserveMissing(scope, id);
                    throw new WorkspaceFileException("target_conflict", "Observed file is missing.");
                }
                byte[] bytes = null;
                try { if (!streamed) { bytes = ReadBounded(path); Decode(bytes); } }
                catch (WorkspaceFileException ex) when (ex.Code == "encoding_ambiguous" || ex.Code == "file_too_large")
                {
                    ObserveUnknown(scope, id, ex.Code);
                    throw;
                }
                var snapshot = _authority.Capture(scope);
                var head = snapshot.GetHead(Identity(id));
                if (head?.Knowledge != HeadKnowledge.Known || head.Revision.Revision != expected.Revision)
                    throw new WorkspaceFileException("target_conflict", "File authority changed since the accepted read.");
                var revision = _revisions.GetRevision(scope, expected);
                if (revision?.Payload == null)
                    throw new WorkspaceFileException("snapshot_unavailable", "The retained delete preimage is unavailable.");
                if (streamed) VerifyLargePatchSource(path, revision);
                if (!streamed && revision.ContentSha256 != Hash(bytes))
                {
                    Observe(scope, id, bytes);
                    throw new WorkspaceFileException("target_conflict", "File changed outside RNAssistant since the accepted read.");
                }
                if (!_blobs.HasVerifiedReference(revision.Payload.ToBlobReference()))
                    throw new WorkspaceFileException("snapshot_unavailable", "The retained delete preimage is unavailable.");
                var trashDirectory = TrashDirectory(workspace, id);
                var attempt = _journal.Prepare(scope, "files.delete", Identity(id), expected.Revision, revision.Payload, origin: origin);
                var trashPath = Path.Combine(trashDirectory, attempt.AttemptId + ".utf8");
                var dispatched = false;
                try
                {
                    ResolvePath(workspace, relativePath, false, true);
                    if (File.Exists(trashPath)) throw new IOException("Managed trash target already exists.");
                    if (streamed) VerifyLargePatchSource(path, revision);
                    else if (Hash(ReadBounded(path)) != revision.ContentSha256)
                        throw new WorkspaceFileException("target_conflict", "File changed just before delete.");
                    onDispatch?.Invoke();
                    _journal.MarkDispatchMayHaveOccurred(attempt.AttemptId);
                    dispatched = true;
                    File.Move(path, trashPath);
                    FaultPoint?.Invoke("after-dispatch");
                    if (File.Exists(path))
                        throw new WorkspaceFileException("read_back_mismatch", "Delete read-back did not match its retained preimage.");
                    if (streamed) VerifyLargePatchReadBack(trashPath, revision.Payload);
                    else if (Hash(ReadBounded(trashPath)) != revision.ContentSha256)
                        throw new WorkspaceFileException("read_back_mismatch", "Delete read-back did not match its retained preimage.");
                    var current = _authority.Capture(scope);
                    var currentHead = current.GetHead(Identity(id));
                    if (!currentHead.SameAuthority(head))
                        throw new WorkspaceFileException("authority_conflict", "File authority changed before deletion publication.");
                    var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), effectOperation ?? "files.delete",
                        ResourceEffectOutcome.VerifiedChanged,
                        new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                            before: expected, changeKind: "text-delete-to-managed-trash") }, "source absent; managed trash preimage verified");
                    var commit = ResourceAuthorityCommit.Create(scope, current.Generation, effect,
                        new[] { new ResourceHeadChange(Identity(id), currentHead,
                            ResourceHeadState.Unavailable(Identity(id), current.Generation + 1, "files.delete")) },
                        AuthorityCommitReason.MutationEffect, attempt.AttemptId);
                    _authority.Publish(commit);
                    _journal.Resolve(attempt.AttemptId, commit.CommitId);
                    return new WorkspaceFileDeletion
                    { RelativePath = relativePath, DeletedReference = expected.Copy(), AuthorityCommit = commit };
                }
                catch (Exception ex)
                {
                    if (!dispatched) { _journal.AbandonBeforeDispatch(attempt.AttemptId); throw; }
                    throw new WorkspaceFileException("effect_unknown",
                        "Delete dispatch or publication is uncertain; reconcile before retry. " + ex.Message, attempt.Target);
                }
            }
        }

        public ResourceRef CaptureDeletedTextVersion(WorkspaceDescriptor workspace, string relativePath)
        {
            var path = ResolvePath(workspace, relativePath, false, true);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (File.Exists(path) || Directory.Exists(path)) throw new WorkspaceFileException("target_conflict", "Restore never overwrites an existing path.");
                var snapshot = _authority.Capture(scope);
                var deletion = snapshot.Commits.LastOrDefault(commit => commit.NewGeneration == snapshot.Generation &&
                    (commit.Effect?.Operation == "files.delete" || commit.Effect?.Operation == "resources.delete") && commit.MutationAttemptId != null);
                var change = deletion?.HeadChanges.SingleOrDefault();
                if (snapshot.GetHead(Identity(id))?.Knowledge != HeadKnowledge.Unavailable || change?.Before?.Knowledge != HeadKnowledge.Known)
                    throw new WorkspaceFileException("snapshot_unavailable", "No verified managed deletion is available.");
                return change.Before.Revision.Copy();
            }
        }

        // Restores only the latest verified (or explicitly reconciled) managed
        // deletion. The new head gets a fresh revision with exact provenance.
        public WorkspaceFileObservation RestoreDeletedText(WorkspaceDescriptor workspace,
            string relativePath, Action onDispatch = null, ResourceRef expectedDeleted = null, string effectOperation = null,
            ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var path = ResolvePath(workspace, relativePath, false, true);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (File.Exists(path) || Directory.Exists(path))
                    throw new WorkspaceFileException("target_conflict", "Restore never overwrites an existing path.");
                var snapshot = _authority.Capture(scope);
                var head = snapshot.GetHead(Identity(id));
                var deletion = snapshot.Commits.LastOrDefault(commit => commit.NewGeneration == snapshot.Generation &&
                    (commit.Effect?.Operation == "files.delete" || commit.Effect?.Operation == "resources.delete") && commit.MutationAttemptId != null);
                var change = deletion?.HeadChanges.SingleOrDefault();
                if (head?.Knowledge != HeadKnowledge.Unavailable || change?.Before?.Knowledge != HeadKnowledge.Known ||
                    !change.After.SameAuthority(head))
                    throw new WorkspaceFileException("target_conflict", "The current head is not a recoverable managed deletion.");
                var previous = change.Before.Revision;
                if (expectedDeleted != null && (expectedDeleted.Uri != previous.Uri || expectedDeleted.Revision != previous.Revision))
                    throw new WorkspaceFileException("target_conflict", "The selected deletion changed after preparation.");
                var retained = _revisions.GetRevision(scope, previous);
                if (retained?.Payload == null || !_blobs.HasVerifiedReference(retained.Payload.ToBlobReference()))
                    throw new WorkspaceFileException("snapshot_unavailable", "The retained deleted text is unavailable.");
                var trashPath = Path.Combine(TrashDirectory(workspace, id, false), deletion.MutationAttemptId + ".utf8");
                if (!File.Exists(trashPath) || StorageFileSystem.IsReparsePoint(trashPath))
                    throw new WorkspaceFileException("snapshot_unavailable", "The managed trash preimage is unavailable.");
                if (retained.Payload.ByteLength > MaximumTextBytes ||
                    new FileInfo(trashPath).Length > MaximumTextBytes)
                    return RestoreStreamedDeletedText(workspace, scope, id, relativePath,
                        path, trashPath, head, previous, retained, onDispatch, effectOperation, origin);
                var bytes = ReadBounded(trashPath);
                Decode(bytes);
                if (Hash(bytes) != retained.ContentSha256)
                    throw new WorkspaceFileException("snapshot_unavailable", "The managed trash preimage changed.");
                return Mutate(scope, id, relativePath, bytes, null, previous, "files.restore", onDispatch, markDispatch =>
                {
                    ResolvePath(workspace, relativePath, false, true);
                    if (File.Exists(path) || Directory.Exists(path))
                        throw new WorkspaceFileException("target_conflict", "Restore target appeared before dispatch.");
                    markDispatch();
                    File.Move(trashPath, path);
                }, path, expectedHead: head, effectOperation: effectOperation, origin: origin);
            }
        }

        private WorkspaceFileObservation ReplaceTextCore(WorkspaceDescriptor workspace, string relativePath,
            ResourceRef expected, string text, ResourceRef restoredFrom, string operation, Action onDispatch, string effectOperation = null, ResourceMutationOrigin origin = null)
        {
            RequireWritable(workspace);
            var path = ResolvePath(workspace, relativePath, false, true);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                EnsureNoUnresolved(scope);
                if (expected == null || !expected.IsExact || expected.Uri != Identity(id).Uri)
                    throw new WorkspaceFileException("target_conflict", "An exact accepted file observation is required.");
                if (!File.Exists(path)) throw new WorkspaceFileException("target_conflict", "Observed file is missing.");
                byte[] before;
                string beforeText;
                try { before = ReadBounded(path); beforeText = Decode(before); }
                catch (WorkspaceFileException ex) when (ex.Code == "encoding_ambiguous" || ex.Code == "file_too_large")
                {
                    ObserveUnknown(scope, id, ex.Code);
                    throw;
                }
                var head = _authority.Capture(scope).GetHead(Identity(id));
                if (head?.Knowledge != HeadKnowledge.Known || head.Revision.Revision != expected.Revision)
                    throw new WorkspaceFileException("target_conflict", "File authority changed since the accepted read.");
                if (_revisions.GetRevision(scope, expected)?.ContentSha256 != Hash(before))
                {
                    Observe(scope, id, before);
                    throw new WorkspaceFileException("target_conflict", "File changed outside RNAssistant since the accepted read.");
                }
                var updated = PreserveLineEndings(text, beforeText);
                // UTF-8 decoding retains U+FEFF. A whole-file replacement from a
                // model usually omits it, so preserve the source BOM explicitly.
                if (before.Length >= 3 && before[0] == 0xef && before[1] == 0xbb && before[2] == 0xbf &&
                    !updated.StartsWith("\uFEFF", StringComparison.Ordinal))
                    updated = "\uFEFF" + updated;
                var bytes = Encode(updated);
                if (Hash(bytes) == Hash(before))
                    return new WorkspaceFileObservation
                    { RelativePath = relativePath, Text = Decode(before), Reference = expected.Copy(), ContentSha256 = Hash(before),
                        Evidence = PublishedEvidence(expected, "text") };
                return Mutate(scope, id, relativePath, bytes, expected, restoredFrom, operation, onDispatch, markDispatch =>
                {
                    var temp = path + ".rna-" + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
                        // This recheck narrows, but cannot eliminate, races with uncoordinated editors.
                        FaultPoint?.Invoke("before-replace-check");
                        ResolvePath(workspace, relativePath, false, true);
                        if (Hash(ReadBounded(path)) != Hash(before))
                            throw new WorkspaceFileException("target_conflict", "File changed just before replace.");
                        markDispatch();
                        File.Replace(temp, path, null);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }, path, effectOperation: effectOperation, origin: origin);
            }
        }

        // Resolves an interrupted attempt by inspecting current bytes. The effect
        // remains causally unknown even when the intended bytes are present.
        public WorkspaceFileRecoveryResult ReconcileUncertain(WorkspaceDescriptor workspace, string relativePath)
        {
            var path = ResolvePath(workspace, relativePath, false);
            using (AcquireFileScope(path, out var id, out var scope))
            {
                return ReconcileUnderLease(workspace, relativePath, path, id, scope, _journal.Unresolved(scope), CancellationToken.None);
            }
        }

        private WorkspaceFileRecoveryResult ReconcileUnderLease(WorkspaceDescriptor workspace, string relativePath,
            string path, string id, ResourceAuthorityScopeId scope, IReadOnlyList<MutationAttempt> attempts, CancellationToken token)
        {
            if (attempts.Count == 0)
                throw new WorkspaceFileException("no_pending_effect", "This file has no unresolved mutation attempt.");
            foreach (var prepared in attempts.Where(item => item.State == MutationAttemptState.Prepared))
            {
                _journal.AbandonBeforeDispatch(prepared.AttemptId);
                if (prepared.Operation == "files.move") RemoveMoveIntent(prepared.AttemptId);
            }
            var dispatched = attempts.Where(item => item.State == MutationAttemptState.DispatchMayHaveOccurred).ToArray();
            if (dispatched.Length == 0)
                return new WorkspaceFileRecoveryResult
                { Outcome = WorkspaceRecoveryOutcome.AbandonedBeforeDispatch, Exists = File.Exists(path) };
            if (dispatched.Length != 1)
                throw new WorkspaceFileException("recovery_ambiguous", "Multiple dispatched attempts require manual inspection.");
            var attempt = dispatched[0];
            var snapshot = _authority.Capture(scope);
            var published = snapshot.FindMutationCommit(attempt.AttemptId);
            if (attempt.Operation == "files.move")
                return ReconcileMove(workspace, scope, id, attempt, snapshot, published);
            if (published != null)
            {
                _journal.Resolve(attempt.AttemptId, published.CommitId);
                return new WorkspaceFileRecoveryResult
                { Outcome = WorkspaceRecoveryOutcome.AlreadyPublished, Exists = File.Exists(path) || attempt.Operation == "files.mkdir" && Directory.Exists(path),
                    Current = File.Exists(path) && attempt.Payload?.ContentType != "application/octet-stream" &&
                        new FileInfo(path).Length <= MaximumTextBytes
                        ? ReadCurrentUnderLease(scope, id, relativePath, path) : null };
            }

            var before = snapshot.GetHead(Identity(id));
            WorkspaceFileObservation observed = null;
            ResourceHeadState after;
            if (File.Exists(path) || attempt.Operation == "files.mkdir" && Directory.Exists(path))
            {
                var raw = attempt.Payload?.ContentType == "application/octet-stream" ||
                    File.Exists(path) && new FileInfo(path).Length > MaximumTextBytes;
                string text = null; PayloadRef body;
                if (attempt.Operation == "files.mkdir") body = attempt.Payload;
                else if (raw)
                {
                    using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        if (input.Length > 256L * 1024 * 1024 &&
                            attempt.Operation != "files.patch" &&
                            attempt.Operation != "files.restore" &&
                            attempt.Payload?.ContentType != "text/plain; charset=utf-8")
                            throw new WorkspaceFileException("file_too_large", "Recovery exceeds the binary file budget.");
                        long length; var digest = ChatBlobStore.HashFile(input, out length, token, null);
                        body = PayloadRef.FromBlob(_blobs.StoreHashedFile(input, digest, length, "application/octet-stream", token, null));
                    }
                }
                else { var bytes = ReadBounded(path); text = Decode(bytes); body = PayloadRef.FromBlob(_blobs.StoreBytes(bytes, "text/plain; charset=utf-8")); }
                var hash = body.Sha256;
                var exact = before?.Knowledge == HeadKnowledge.Known &&
                    _revisions.GetRevision(scope, before.Revision)?.ContentSha256 == hash ? before.Revision.Copy() : NewRevision(id);
                if (before?.Revision?.Revision != exact.Revision)
                    _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash, body, before?.Revision));
                _revisions.RegisterView(scope, new ResourceRevisionView(exact, attempt.Operation == "files.mkdir" ? ResourceRepresentations.Metadata : raw ? ResourceRepresentations.Raw : "text", hash, body, ResourceCoverage.Whole()));
                after = ResourceHeadState.Known(exact, snapshot.Generation + 1, "reconciled-unknown-effect");
                observed = new WorkspaceFileObservation
                { RelativePath = relativePath, Text = text, Reference = exact, ContentSha256 = hash };
            }
            else after = ResourceHeadState.Unavailable(Identity(id), snapshot.Generation + 1,
                "reconciled-missing-file-after-unknown-effect");
            var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), attempt.Operation,
                ResourceEffectOutcome.UnknownAfterDispatch,
                new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                    before: before?.Revision, after: observed?.Reference, changeKind: "reconciled-current-state") },
                "Current state inspected; causality of interrupted dispatch is not proven.");
            var commit = ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(Identity(id), before, after) },
                AuthorityCommitReason.Reconciliation, attempt.AttemptId);
            _authority.Publish(commit);
            _journal.Resolve(attempt.AttemptId, commit.CommitId);
            return new WorkspaceFileRecoveryResult
            { Outcome = WorkspaceRecoveryOutcome.UnknownAfterDispatch, Exists = observed != null,
                Current = observed };
        }

        private WorkspaceFileRecoveryResult ReconcileMove(WorkspaceDescriptor workspace,
            ResourceAuthorityScopeId scope, string id, MutationAttempt attempt,
            ResourceAuthoritySnapshot snapshot, ResourceAuthorityCommit published)
        {
            var intent = ReadMoveIntent(attempt.AttemptId);
            if (intent == null || intent.FileId != id || intent.WorkspaceId != workspace.WorkspaceId ||
                intent.AttemptId != attempt.AttemptId || intent.ExpectedSha256 != attempt.Payload?.Sha256)
                throw new WorkspaceFileException("recovery_ambiguous", "The durable move intent is missing or inconsistent.");
            var source = ResolvePath(workspace, intent.SourceRelativePath, false);
            var target = ResolvePath(workspace, intent.TargetRelativePath, false);
            if (Directory.Exists(source) || Directory.Exists(target))
                throw new WorkspaceFileException("recovery_ambiguous", "A move path became a directory.");
            var sourceExists = File.Exists(source);
            var targetExists = File.Exists(target);
            if (published != null)
            {
                RelocateLocator(source, target, id);
                _journal.Resolve(attempt.AttemptId, published.CommitId);
                RemoveMoveIntent(attempt.AttemptId);
                return new WorkspaceFileRecoveryResult
                { Outcome = WorkspaceRecoveryOutcome.AlreadyPublished, Exists = targetExists };
            }
            if (sourceExists && targetExists)
                throw new WorkspaceFileException("recovery_ambiguous", "Both move paths now contain files; inspect them manually.");
            var previous = snapshot.GetHead(Identity(id));
            if (previous?.Knowledge != HeadKnowledge.Known ||
                previous.Revision.Revision != attempt.ExpectedRevision)
                throw new WorkspaceFileException("recovery_ambiguous", "Move source authority changed before reconciliation.");
            WorkspaceFileObservation observed = null;
            ResourceHeadState after;
            if (targetExists)
            {
                var streamed = new FileInfo(target).Length > MaximumTextBytes;
                long length;
                string text, hash;
                if (streamed)
                { hash = HashUtf8File(target, out length); text = null; }
                else
                { var bytes = ReadBounded(target); text = Decode(bytes); hash = Hash(bytes); length = bytes.Length; }
                if (hash != intent.ExpectedSha256 || length != attempt.Payload.ByteLength)
                    throw new WorkspaceFileException("recovery_ambiguous", "Moved target no longer matches the prepared preimage.");
                if (streamed) VerifyLargePatchReadBack(target, attempt.Payload);
                RelocateLocator(source, target, id);
                var exact = NewRevision(id);
                _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, intent.ExpectedSha256,
                    attempt.Payload, previous.Revision));
                _revisions.RegisterView(scope, new ResourceRevisionView(exact,
                    streamed ? ResourceRepresentations.Raw : ResourceRepresentations.Text, intent.ExpectedSha256,
                    attempt.Payload, ResourceCoverage.Whole()));
                after = ResourceHeadState.Known(exact, snapshot.Generation + 1, "reconciled-unknown-move");
                observed = new WorkspaceFileObservation { RelativePath = intent.TargetRelativePath,
                    Text = text, Reference = exact, ContentSha256 = hash, SourceByteLength = length };
            }
            else if (sourceExists)
            {
                var streamed = new FileInfo(source).Length > MaximumTextBytes;
                long length;
                string text, hash;
                byte[] bytes = null;
                if (streamed)
                { hash = HashUtf8File(source, out length); text = null; }
                else
                { bytes = ReadBounded(source); text = Decode(bytes); hash = Hash(bytes); length = bytes.Length; }
                RelocateLocator(target, source, id);
                var exact = hash == intent.ExpectedSha256 ? previous.Revision.Copy() : NewRevision(id);
                if (exact.Revision != previous.Revision.Revision)
                {
                    PayloadRef payload;
                    if (streamed)
                    {
                        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read,
                            FileShare.Read, 81920, FileOptions.SequentialScan))
                            payload = PayloadRef.FromBlob(_blobs.StoreHashedFile(input, hash, length,
                                "text/plain; charset=utf-8", CancellationToken.None, null));
                    }
                    else payload = PayloadRef.FromBlob(_blobs.StoreBytes(bytes, "text/plain; charset=utf-8"));
                    if (streamed)
                    {
                        long checkedLength;
                        if (HashUtf8File(source, out checkedLength) != hash || checkedLength != length)
                            throw new WorkspaceFileException("recovery_ambiguous", "Move source changed during reconciliation.");
                    }
                    _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash, payload, previous.Revision));
                    _revisions.RegisterView(scope, new ResourceRevisionView(exact,
                        streamed ? ResourceRepresentations.Raw : ResourceRepresentations.Text, hash,
                        payload, ResourceCoverage.Whole()));
                }
                if (streamed && exact.Revision == previous.Revision.Revision)
                {
                    long checkedLength;
                    if (HashUtf8File(source, out checkedLength) != hash || checkedLength != length)
                        throw new WorkspaceFileException("recovery_ambiguous", "Move source changed during reconciliation.");
                }
                after = ResourceHeadState.Known(exact, snapshot.Generation + 1, "reconciled-unknown-move");
                observed = new WorkspaceFileObservation { RelativePath = intent.SourceRelativePath,
                    Text = text, Reference = exact, ContentSha256 = hash, SourceByteLength = length };
            }
            else
            {
                RelocateLocator(target, source, id);
                after = ResourceHeadState.Unavailable(Identity(id), snapshot.Generation + 1,
                    "reconciled-missing-file-after-unknown-move");
            }
            var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), "files.move",
                ResourceEffectOutcome.UnknownAfterDispatch,
                new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                    before: previous.Revision, after: observed?.Reference,
                    changeKind: "reconciled-current-location") },
                "Current paths inspected; causality of interrupted move is not proven.");
            var commit = ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(Identity(id), previous, after) },
                AuthorityCommitReason.Reconciliation, attempt.AttemptId);
            _authority.Publish(commit);
            _journal.Resolve(attempt.AttemptId, commit.CommitId);
            RemoveMoveIntent(attempt.AttemptId);
            return new WorkspaceFileRecoveryResult
            { Outcome = WorkspaceRecoveryOutcome.UnknownAfterDispatch, Exists = observed != null, Current = observed };
        }

        private WorkspaceFileObservation ReadCurrentUnderLease(ResourceAuthorityScopeId scope, string id,
            string relativePath, string path)
        {
            var bytes = ReadBounded(path);
            var text = Decode(bytes);
            return new WorkspaceFileObservation
            { RelativePath = relativePath, Text = text, Reference = Observe(scope, id, bytes), ContentSha256 = Hash(bytes) };
        }

        private WorkspaceFileObservation Mutate(ResourceAuthorityScopeId scope, string id, string relativePath,
            byte[] bytes, ResourceRef before, ResourceRef restoredFrom, string operation,
            Action onDispatch, Action<Action> dispatch, string path, ResourceRef copySource = null,
            ResourceHeadState expectedHead = null, string effectOperation = null, ResourceMutationOrigin origin = null)
        {
            var payload = PayloadRef.FromBlob(_blobs.StoreBytes(bytes, "text/plain; charset=utf-8"));
            var attempt = _journal.Prepare(scope, operation, Identity(id), before?.Revision, payload, origin: origin);
            var dispatched = false;
            try
            {
                dispatch(() =>
                {
                    onDispatch?.Invoke();
                    _journal.MarkDispatchMayHaveOccurred(attempt.AttemptId);
                    dispatched = true;
                });
                FaultPoint?.Invoke("after-dispatch");
                var afterBytes = Tools.ToolReadBackTiming.Measure(() =>
                {
                    var actual = ReadBounded(path);
                    if (Hash(actual) != payload.Sha256)
                        throw new WorkspaceFileException("read_back_mismatch", "Written file did not match the intended bytes.");
                    return actual;
                });
                var exact = NewRevision(id);
                _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, payload.Sha256,
                    payload, before ?? (expectedHead?.Knowledge == HeadKnowledge.Unavailable ? restoredFrom : null), restoredFrom,
                    dependencies: copySource == null ? null : new[] {
                        new ResourceDependency(copySource, "text", ResourceCoverage.Whole(), "immutable-snapshot") }));
                _revisions.RegisterView(scope, new ResourceRevisionView(exact, "text", payload.Sha256,
                    payload, ResourceCoverage.Whole()));
                var snapshot = _authority.Capture(scope);
                var head = snapshot.GetHead(Identity(id));
                if (expectedHead != null ? head == null || !head.SameAuthority(expectedHead) :
                    head?.Revision?.Revision != before?.Revision)
                    throw new WorkspaceFileException("authority_conflict", "File authority changed before publication.");
                var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), effectOperation ?? operation,
                    restoredFrom == null ? ResourceEffectOutcome.VerifiedChanged : ResourceEffectOutcome.Restored,
                    new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                        before: before, after: exact,
                        changeKind: restoredFrom != null ? "text-restore" :
                            copySource != null ? "text-copy" : "text-write") }, "exact read-back");
                var commit = ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                    new[] { new ResourceHeadChange(Identity(id), head,
                        ResourceHeadState.Known(exact, snapshot.Generation + 1)) },
                    restoredFrom == null ? AuthorityCommitReason.MutationEffect : AuthorityCommitReason.Restore,
                    attempt.AttemptId);
                _authority.Publish(commit);
                _journal.Resolve(attempt.AttemptId, commit.CommitId);
                return new WorkspaceFileObservation
                { RelativePath = relativePath, Text = Decode(afterBytes), Reference = exact,
                    ContentSha256 = payload.Sha256,
                    Evidence = new ResourceEvidence("ev_" + Guid.NewGuid().ToString("N"), scope, exact, "text",
                        ResourceCoverage.Whole(), true, snapshot.Generation + 1, payload, contentSha256: payload.Sha256),
                    AuthorityCommit = commit };
            }
            catch (Exception ex)
            {
                if (!dispatched)
                {
                    _journal.AbandonBeforeDispatch(attempt.AttemptId);
                    throw;
                }
                throw new WorkspaceFileException("effect_unknown",
                    "File dispatch or publication is uncertain. " + ex.Message, attempt.Target, attempt.AttemptId);
            }
        }

        private ResourceRef Observe(ResourceAuthorityScopeId scope, string id, byte[] bytes, bool raw = false)
        {
            var hash = Hash(bytes);
            var viewName = raw ? ResourceRepresentations.Raw : ResourceRepresentations.Text;
            var snapshot = _authority.Capture(scope);
            var previous = snapshot.GetHead(Identity(id));
            if (previous?.Knowledge == HeadKnowledge.Known &&
                _revisions.GetRevision(scope, previous.Revision)?.ContentSha256 == hash)
            {
                // Materialize an additional exact view of the same bytes; never advance
                // authority or regenerate a missing historical body from live content.
                var retained = _revisions.GetRevision(scope, previous.Revision).Payload;
                _revisions.RegisterView(scope, new ResourceRevisionView(previous.Revision, viewName,
                    hash, retained, ResourceCoverage.Whole()));
                if (raw) RegisterUtf8View(scope, previous.Revision, retained, bytes);
                return previous.Revision.Copy();
            }
            var payload = PayloadRef.FromBlob(_blobs.StoreBytes(bytes, raw ? "application/octet-stream" : "text/plain; charset=utf-8"));
            var exact = NewRevision(id);
            _revisions.RegisterRevision(scope, new ResourceRevisionMetadata(exact, hash, payload, previous?.Revision));
            _revisions.RegisterView(scope, new ResourceRevisionView(exact, viewName, hash, payload, ResourceCoverage.Whole()));
            if (raw) RegisterUtf8View(scope, exact, payload, bytes);
            _authority.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, null,
                new[] { new ResourceHeadChange(Identity(id), previous,
                    ResourceHeadState.Known(exact, snapshot.Generation + 1)) },
                previous == null ? AuthorityCommitReason.InitialObservation : AuthorityCommitReason.ExternalDrift));
            return exact;
        }

        private void RegisterUtf8View(ResourceAuthorityScopeId scope, ResourceRef exact, PayloadRef payload, byte[] bytes)
        {
            try { Decode(bytes); }
            catch (WorkspaceFileException) { return; }
            _revisions.RegisterView(scope, new ResourceRevisionView(exact, ResourceRepresentations.Text,
                payload.Sha256, payload, ResourceCoverage.Whole()));
        }

        private void ObserveMissing(ResourceAuthorityScopeId scope, string id)
        {
            var snapshot = _authority.Capture(scope);
            var previous = snapshot.GetHead(Identity(id));
            if (previous == null || previous.Knowledge == HeadKnowledge.Unavailable) return;
            var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), "filesystem.external_delete",
                ResourceEffectOutcome.ExternalDriftObserved,
                new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                    before: previous.Revision, changeKind: "external-delete") }, "File missing during exact read.");
            _authority.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(Identity(id), previous,
                    ResourceHeadState.Unavailable(Identity(id), snapshot.Generation + 1, "external-delete")) },
                AuthorityCommitReason.ExternalDrift));
        }

        private void ObserveUnknown(ResourceAuthorityScopeId scope, string id, string cause)
        {
            var snapshot = _authority.Capture(scope);
            var previous = snapshot.GetHead(Identity(id));
            if (previous?.Knowledge == HeadKnowledge.Unknown && previous.Cause == cause) return;
            var effect = new ResourceEffect("fx_" + Guid.NewGuid().ToString("N"), "filesystem.external_unrepresentable",
                ResourceEffectOutcome.ExternalDriftObserved,
                new[] { new ResourceImpact(Identity(id), ResourceImpactRelation.Exact,
                    before: previous?.Revision, changeKind: cause) }, "File cannot be represented by the requested bounded view.");
            _authority.Publish(ResourceAuthorityCommit.Create(scope, snapshot.Generation, effect,
                new[] { new ResourceHeadChange(Identity(id), previous,
                    ResourceHeadState.Unknown(Identity(id), snapshot.Generation + 1, cause)) },
                AuthorityCommitReason.ExternalDrift));
        }

        private void EnsureNoUnresolved(ResourceAuthorityScopeId scope)
        {
            if (_journal.Unresolved(scope).Count != 0)
                throw UnresolvedFile();
        }

        private static WorkspaceFileException UnresolvedFile()
        {
            return new WorkspaceFileException("unresolved_previous_effect",
                "A possible previous file effect is unresolved. Inspect the current file with a whole core.read before another write.");
        }

        private IDisposable AcquireFileScope(string absolutePath, out string id, out ResourceAuthorityScopeId scope,
            CancellationToken token = default(CancellationToken))
        {
            id = FileIdentity(absolutePath);
            scope = Scope(id);
            FaultPoint?.Invoke("before-file-lease");
            var lease = _journal.AcquireScope(scope, true, token);
            try
            {
                // A move may have changed this path while we waited. Holding the
                // old resource's lease alone cannot authorize observation/recovery
                // of the path. Revalidate without allocating a replacement identity.
                var currentId = ExistingLocatorId(absolutePath) ?? PendingMoveFileId(absolutePath);
                if (currentId != id)
                    throw new WorkspaceFileException("target_conflict", "File path changed while acquiring access.");
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        private string FileIdentity(string absolutePath)
        {
            var directory = Path.Combine(_paths.WorkspaceDirectory, "file-locators");
            StorageFileSystem.EnsureRegularDirectory(directory);
            var locatorPath = LocatorPath(directory, absolutePath);
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(directory, "locators.lck")))
            {
                var saved = ReadLocator(locatorPath, absolutePath);
                var pendingId = PendingMoveFileId(absolutePath);
                if (saved != null && pendingId != null && saved.FileId != pendingId)
                    throw new WorkspaceFileException("recovery_ambiguous", "A move conflicts with this path's file identity.");
                if (saved != null) return saved.FileId;
                if (pendingId != null) return pendingId;
                var id = "file_" + Guid.NewGuid().ToString("N");
                using (var stream = new FileStream(locatorPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, StrictUtf8))
                    writer.Write(JsonConvert.SerializeObject(new FileLocator { FileId = id, AbsolutePath = absolutePath }));
                return id;
            }
        }

        private string ExistingLocatorId(string absolutePath)
        {
            var directory = Path.Combine(_paths.WorkspaceDirectory, "file-locators");
            StorageFileSystem.EnsureRegularDirectory(directory);
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(directory, "locators.lck")))
                return ReadLocator(LocatorPath(directory, absolutePath), absolutePath)?.FileId;
        }

        private static string LocatorPath(string directory, string absolutePath)
        { return Path.Combine(directory, RNAssistant.Core.Tools.TextPatternEngine.Sha256(absolutePath) + ".json"); }

        private static FileLocator ReadLocator(string locatorPath, string absolutePath)
        {
            if (!File.Exists(locatorPath)) return null;
            if (StorageFileSystem.IsReparsePoint(locatorPath)) throw new IOException("File locator cannot be a link.");
            var saved = JsonConvert.DeserializeObject<FileLocator>(File.ReadAllText(locatorPath, StrictUtf8));
            if (saved == null || saved.AbsolutePath != absolutePath || string.IsNullOrWhiteSpace(saved.FileId))
                throw new InvalidDataException("File locator is invalid.");
            return saved;
        }

        private void RelocateLocator(string source, string target, string id)
        {
            var directory = Path.Combine(_paths.WorkspaceDirectory, "file-locators");
            StorageFileSystem.EnsureRegularDirectory(directory);
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(directory, "locators.lck")))
            {
                var sourcePath = LocatorPath(directory, source);
                var targetPath = LocatorPath(directory, target);
                var oldLocator = ReadLocator(sourcePath, source);
                var newLocator = ReadLocator(targetPath, target);
                if (oldLocator?.FileId != id && newLocator?.FileId != id)
                    throw new WorkspaceFileException("recovery_ambiguous", "The move's file locator is missing.");
                if (oldLocator != null && oldLocator.FileId != id ||
                    newLocator != null && newLocator.FileId != id)
                    throw new WorkspaceFileException("target_conflict", "A move path has another file identity.");
                if (newLocator == null)
                    StorageFileSystem.WriteAllTextAtomic(targetPath,
                        JsonConvert.SerializeObject(new FileLocator { FileId = id, AbsolutePath = target }), StrictUtf8);
                if (oldLocator != null) File.Delete(sourcePath);
            }
        }

        private string MoveIntentDirectory()
        { return Path.Combine(_paths.WorkspaceDirectory, "file-moves"); }

        private void SaveMoveIntent(FileMoveIntent intent)
        {
            var directory = MoveIntentDirectory();
            StorageFileSystem.EnsureRegularDirectory(directory);
            var path = Path.Combine(directory, intent.AttemptId + ".json");
            var locatorDirectory = Path.Combine(_paths.WorkspaceDirectory, "file-locators");
            StorageFileSystem.EnsureRegularDirectory(locatorDirectory);
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(locatorDirectory, "locators.lck")))
            {
                if (File.Exists(path)) throw new IOException("Move intent already exists.");
                StorageFileSystem.WriteAllTextAtomic(path, JsonConvert.SerializeObject(intent), StrictUtf8);
            }
        }

        private FileMoveIntent ReadMoveIntent(string attemptId)
        {
            var path = Path.Combine(MoveIntentDirectory(), attemptId + ".json");
            if (!File.Exists(path)) return null;
            if (StorageFileSystem.IsReparsePoint(path)) throw new IOException("Move intent cannot be a link.");
            var intent = JsonConvert.DeserializeObject<FileMoveIntent>(File.ReadAllText(path, StrictUtf8));
            if (intent == null || intent.AttemptId != attemptId || string.IsNullOrWhiteSpace(intent.FileId) ||
                string.IsNullOrWhiteSpace(intent.WorkspaceId) || string.IsNullOrWhiteSpace(intent.SourceRelativePath) ||
                string.IsNullOrWhiteSpace(intent.TargetRelativePath) || string.IsNullOrWhiteSpace(intent.ExpectedSha256))
                throw new InvalidDataException("Move intent is invalid.");
            return intent;
        }

        private void RemoveMoveIntent(string attemptId)
        {
            try
            {
                var directory = Path.Combine(_paths.WorkspaceDirectory, "file-locators");
                StorageFileSystem.EnsureRegularDirectory(directory);
                using (StorageFileSystem.AcquireWriteLock(Path.Combine(directory, "locators.lck")))
                    File.Delete(Path.Combine(MoveIntentDirectory(), attemptId + ".json"));
            }
            catch (IOException) { /* A resolved journal attempt remains authoritative. */ }
            catch (UnauthorizedAccessException) { /* Stale intent is ignored after resolution. */ }
        }

        private string PendingMoveFileId(string absolutePath)
        {
            var directory = MoveIntentDirectory();
            if (!Directory.Exists(directory)) return null;
            StorageFileSystem.EnsureRegularDirectory(directory);
            string id = null;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                FileMoveIntent intent;
                try
                {
                    if (StorageFileSystem.IsReparsePoint(path)) throw new IOException("Move intent cannot be a link.");
                    intent = JsonConvert.DeserializeObject<FileMoveIntent>(File.ReadAllText(path, StrictUtf8));
                }
                catch (FileNotFoundException) { continue; } // The move owner removed a completed intent.
                if (intent == null || string.IsNullOrWhiteSpace(intent.AttemptId) ||
                    Path.GetFileNameWithoutExtension(path) != intent.AttemptId ||
                    string.IsNullOrWhiteSpace(intent.FileId))
                    throw new InvalidDataException("Move intent is invalid.");
                if (intent.SourceAbsolutePath != absolutePath && intent.TargetAbsolutePath != absolutePath) continue;
                var scope = Scope(intent.FileId);
                var attempt = _journal.Unresolved(scope).SingleOrDefault(item => item.AttemptId == intent.AttemptId);
                if (attempt == null)
                {
                    // Older Office startup could close this attempt without relocating
                    // its locator. Never assign either path a fresh identity in that case.
                    var commit = _authority.CaptureAddressed(scope, new ResourceIdentity[0]).FindMutationCommit(intent.AttemptId);
                    if (commit?.Reason == AuthorityCommitReason.MutationEffect &&
                        commit.Effect?.Outcome == ResourceEffectOutcome.UnknownAfterDispatch)
                        throw new WorkspaceFileException("recovery_ambiguous", "Interrupted move was closed without file reconciliation. Inspect both paths: " +
                            intent.SourceRelativePath + " and " + intent.TargetRelativePath);
                    continue;
                }
                if (attempt.Operation != "files.move") throw new InvalidDataException("Move intent has a different operation.");
                if (!attempt.ScopeId.Equals(Scope(intent.FileId)) || !attempt.Target.Equals(Identity(intent.FileId)))
                    throw new InvalidDataException("Move intent does not match its mutation attempt.");
                if (id != null && id != intent.FileId)
                    throw new WorkspaceFileException("recovery_ambiguous", "More than one unresolved move names this path.");
                id = intent.FileId;
            }
            return id;
        }

        private static string TrashDirectory(WorkspaceDescriptor workspace, string id, bool create = true)
        {
            var control = Path.Combine(workspace.RootPath, ".rnassistant");
            if (!StorageFileSystem.IsRegularDirectory(control))
                throw new WorkspaceFileException("workspace_unavailable", "Workspace control directory is unavailable or linked.");
            var root = Path.Combine(control, "trash");
            var directory = Path.Combine(root, id);
            if (create)
            {
                StorageFileSystem.EnsureRegularDirectory(root);
                StorageFileSystem.EnsureRegularDirectory(directory);
            }
            else if (!StorageFileSystem.IsRegularDirectory(root) ||
                !StorageFileSystem.IsRegularDirectory(directory))
                throw new WorkspaceFileException("snapshot_unavailable", "Managed trash directory is unavailable or linked.");
            return directory;
        }

        internal static void RelocateLocators(AppDataPaths paths, string oldRoot, string newRoot)
        {
            var directory = Path.Combine(paths.WorkspaceDirectory, "file-locators");
            if (!Directory.Exists(directory)) return;
            StorageFileSystem.EnsureRegularDirectory(directory);
            var oldPrefix = Path.GetFullPath(oldRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var newPrefix = Path.GetFullPath(newRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(directory, "locators.lck")))
            {
                var intentDirectory = Path.Combine(paths.WorkspaceDirectory, "file-moves");
                if (Directory.Exists(intentDirectory))
                {
                    StorageFileSystem.EnsureRegularDirectory(intentDirectory);
                    foreach (var path in Directory.EnumerateFiles(intentDirectory, "*.json"))
                    {
                        if (StorageFileSystem.IsReparsePoint(path)) throw new IOException("Move intent cannot be a link.");
                        var intent = JsonConvert.DeserializeObject<FileMoveIntent>(File.ReadAllText(path, StrictUtf8));
                        if (intent == null || string.IsNullOrWhiteSpace(intent.SourceAbsolutePath) ||
                            string.IsNullOrWhiteSpace(intent.TargetAbsolutePath))
                            throw new InvalidDataException("Move intent is invalid.");
                        var changed = false;
                        if (intent.SourceAbsolutePath.StartsWith(oldPrefix, comparison))
                        { intent.SourceAbsolutePath = newPrefix + intent.SourceAbsolutePath.Substring(oldPrefix.Length); changed = true; }
                        if (intent.TargetAbsolutePath.StartsWith(oldPrefix, comparison))
                        { intent.TargetAbsolutePath = newPrefix + intent.TargetAbsolutePath.Substring(oldPrefix.Length); changed = true; }
                        if (changed) StorageFileSystem.WriteAllTextAtomic(path, JsonConvert.SerializeObject(intent), StrictUtf8);
                    }
                }
                var moves = new List<Tuple<string, string, FileLocator>>();
                foreach (var source in Directory.EnumerateFiles(directory, "*.json"))
                {
                    if (StorageFileSystem.IsReparsePoint(source)) throw new IOException("File locator cannot be a link.");
                    var locator = JsonConvert.DeserializeObject<FileLocator>(File.ReadAllText(source, StrictUtf8));
                    if (locator == null || string.IsNullOrWhiteSpace(locator.FileId) || string.IsNullOrWhiteSpace(locator.AbsolutePath))
                        throw new InvalidDataException("File locator is invalid.");
                    if (!locator.AbsolutePath.StartsWith(oldPrefix, comparison)) continue;
                    var targetPath = newPrefix + locator.AbsolutePath.Substring(oldPrefix.Length);
                    var target = Path.Combine(directory, RNAssistant.Core.Tools.TextPatternEngine.Sha256(targetPath) + ".json");
                    if (File.Exists(target))
                    {
                        var existing = JsonConvert.DeserializeObject<FileLocator>(File.ReadAllText(target, StrictUtf8));
                        if (existing?.FileId != locator.FileId || existing.AbsolutePath != targetPath)
                            throw new InvalidDataException("Relocated file identity collides with another source.");
                    }
                    moves.Add(Tuple.Create(source, target, new FileLocator { FileId = locator.FileId, AbsolutePath = targetPath }));
                }
                foreach (var move in moves)
                {
                    if (!File.Exists(move.Item2))
                        StorageFileSystem.WriteAllTextAtomic(move.Item2, JsonConvert.SerializeObject(move.Item3), StrictUtf8);
                    File.Delete(move.Item1);
                }
            }
        }

        private static string ResolvePath(WorkspaceDescriptor workspace, string relativePath,
            bool directory, bool forWrite = false)
        {
            if (workspace == null || string.IsNullOrWhiteSpace(workspace.RootPath)) throw new ArgumentException("Opened workspace required.");
            if (!Directory.Exists(workspace.RootPath) || StorageFileSystem.IsReparsePoint(workspace.RootPath))
                throw new WorkspaceFileException("workspace_unavailable", "Workspace root is unavailable or linked.");
            if (directory && string.IsNullOrEmpty(relativePath)) return workspace.RootPath;
            var parts = PathParts(relativePath, forWrite);
            var path = workspace.RootPath;
            foreach (var part in parts)
            {
                if (Directory.Exists(path))
                {
                    var collision = Directory.EnumerateFileSystemEntries(path)
                        .Select(Path.GetFileName)
                        .FirstOrDefault(name => string.Equals(name, part, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(name, part, StringComparison.Ordinal));
                    if (collision != null) throw new WorkspaceFileException("case_collision", "Path collides by case with " + collision);
                }
                path = Path.Combine(path, part);
                if ((File.Exists(path) || Directory.Exists(path)) && StorageFileSystem.IsReparsePoint(path))
                    throw new WorkspaceFileException("path_outside_mount", "Linked path components are not supported.");
            }
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(workspace.RootPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new WorkspaceFileException("path_outside_mount", "Path is outside the workspace root.");
            return full;
        }

        // Import can check every member before creating any destination files.
        public static void ValidateWritePath(string relativePath) { PathParts(relativePath, true); }

        private static string[] PathParts(string relativePath, bool forWrite)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath) ||
                relativePath.IndexOf(':') >= 0 || relativePath.Any(char.IsControl))
                throw new WorkspaceFileException("path_outside_mount", "A safe relative path is required.");
            var parts = relativePath.Replace('\\', '/').Split('/');
            if (parts.Any(part => part.Length == 0 || part == "." || part == ".." ||
                part.Equals(".rnassistant", StringComparison.OrdinalIgnoreCase) ||
                part.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                part.Equals(".codex", StringComparison.OrdinalIgnoreCase) ||
                part.StartsWith(".env", StringComparison.OrdinalIgnoreCase) ||
                part.EndsWith(".pem", StringComparison.OrdinalIgnoreCase) ||
                part.EndsWith(".key", StringComparison.OrdinalIgnoreCase) ||
                forWrite && (part.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase) ||
                    part.Equals("SKILL.md", StringComparison.OrdinalIgnoreCase))))
                throw new WorkspaceFileException("path_outside_mount", "Path escapes or modifies workspace control metadata.");
            return parts;
        }

        private static byte[] ReadBounded(string path)
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (input.Length > MaximumTextBytes) throw new WorkspaceFileException("file_too_large", "File exceeds the one MiB whole-read bound.");
                var bytes = new byte[input.Length];
                var offset = 0;
                while (offset < bytes.Length)
                {
                    var count = input.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new IOException("File changed during read.");
                    offset += count;
                }
                if (input.Length != bytes.Length) throw new IOException("File changed during read.");
                return bytes;
            }
        }

        private static string Decode(byte[] bytes)
        {
            try { return StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException) { throw new WorkspaceFileException("encoding_ambiguous", "Only strict UTF-8 text is supported."); }
        }
        private static byte[] Encode(string text)
        {
            var bytes = StrictUtf8.GetBytes(text ?? string.Empty);
            if (bytes.Length > MaximumTextBytes) throw new WorkspaceFileException("file_too_large", "Text exceeds the one MiB write bound.");
            return bytes;
        }
        private static string PreserveLineEndings(string next, string previous)
        {
            next = next ?? string.Empty;
            if (previous.Contains("\r\n") && !previous.Replace("\r\n", "").Contains("\n"))
                return next.Replace("\r\n", "\n").Replace("\n", "\r\n");
            return next;
        }
        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        private static ResourceIdentity Identity(string id) { return new ResourceIdentity(ResourceUri.Create("file", id)); }
        private static ResourceAuthorityScopeId Scope(string id) { return new ResourceAuthorityScopeId("file", id); }
        private static ResourceRef NewRevision(string id) { return new ResourceRef(Identity(id).Uri, "r_" + Guid.NewGuid().ToString("N")); }
        private static void RequireWritable(WorkspaceDescriptor workspace)
        {
            if (workspace == null || workspace.ReadOnly) throw new WorkspaceFileException("read_only_mount", "Workspace is read-only.");
        }
    }
}
