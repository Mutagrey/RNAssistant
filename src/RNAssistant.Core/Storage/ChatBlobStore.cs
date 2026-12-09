using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Storage
{
    public sealed partial class ChatBlobStore
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly AppDataPaths _paths;
        private readonly string _rootDirectory;
        internal ModelDiagnosticCaptureStore DiagnosticCaptures { get; private set; }
        private readonly Func<StorageProtector> _protectionProvider;

        public ChatBlobStore(AppDataPaths paths)
            : this(paths, null)
        {
        }

        public ChatBlobStore(AppDataPaths paths, Func<StorageProtector> protectionProvider)
        {
            if (paths == null) throw new ArgumentNullException("paths");
            _paths = paths;
            _rootDirectory = paths.ChatBlobDirectory;
            DiagnosticCaptures = new ModelDiagnosticCaptureStore(paths);
            _protectionProvider = protectionProvider ?? new Func<StorageProtector>(new SettingsService(paths).LoadStorageProtector);
        }

        internal IDisposable AcquirePublicationActivity() => RuntimeStorageActivity.Acquire(_paths);

        public ChatBlobReference StoreText(string value, string contentType)
        {
            return StoreBytes(Utf8.GetBytes(value ?? string.Empty), contentType);
        }

        public ChatBlobReference StoreBytes(byte[] bytes, string contentType)
        {
            bytes = bytes ?? new byte[0];
            var hash = Sha256(bytes);
            var protector = Protection();
            return StoreBytes(bytes, contentType, hash, protector);
        }

        public ChatBlobReference StoreFile(string sourcePath, string contentType,
            CancellationToken token = default(CancellationToken), Action<FileTransferProgress> progress = null)
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("Source path is required.", "sourcePath");
            using (var source = new FileStream(
                sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan))
            {
                long byteLength;
                var hash = HashFile(source, out byteLength, token, progress);
                return StoreHashedFile(source, hash, byteLength, contentType, token, progress);
            }
        }

        // The file owner hashes under its existing file lease, then decides
        // whether to reuse a retained revision or publish a new observation.
        internal ChatBlobReference StoreHashedFile(FileStream source, string hash, long byteLength,
            string contentType, CancellationToken token, Action<FileTransferProgress> progress)
        {
            token.ThrowIfCancellationRequested();
            var protector = Protection();
            var path = PathFor(hash);
            if (!Matches(path, hash, byteLength, protector, token, progress))
            {
                if (File.Exists(path)) throw ExistingBlobMismatch();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                StorageFileSystem.PublishNewFile(path, tempPath =>
                {
                    CasBlobCodec.EncodeStream(source, byteLength, contentType, protector,
                        BlobPurpose(hash, byteLength), tempPath, token, progress);
                    if (!Matches(tempPath, hash, byteLength, protector, token, progress))
                        throw new IOException("Streamed CAS payload does not match its source hash.");
                });
                if (!Matches(path, hash, byteLength, protector, token, progress)) throw ExistingBlobMismatch();
            }
            token.ThrowIfCancellationRequested();
            if (source.Length != byteLength)
                throw new IOException("CAS source file changed while it was being stored.");
            return CreateReference(hash, byteLength, contentType, protector);
        }

        internal bool HasVerifiedReference(ChatBlobReference reference)
        {
            if (!ValidReference(reference)) return false;
            var protector = Protection();
            if (!ProtectionMatches(reference, protector)) return false;
            var hash = reference.Sha256;
            var length = reference.ByteLength;
            try
            {
                if (length <= MaximumCachedBodyBytes && ReadCachedBody(reference, protector, CancellationToken.None) != null) return true;
                using (var stored = new FileStream(PathFor(hash), FileMode.Open, FileAccess.Read,
                    FileShare.Read, 81920, FileOptions.SequentialScan))
                {
                    // Larger bodies retain only a fingerprint in the same cache slot.
                    // Every hit still hashes the entire current stored file. Cold snapshots
                    // are bounded to 1 MiB and used only when encoding saves at least half.
                    var encodedLength = stored.Length;
                    if (encodedLength > 1024 * 1024 || encodedLength >= length / 2)
                        return CasBlobCodec.VerifyStream(stored, length, hash, protector, BlobPurpose(hash, length));
                    var verified = _verifiedRead;
                    if (verified != null && verified.PlaintextHash == hash && verified.PlaintextLength == length &&
                        verified.Path == PathFor(hash) && ReferenceEquals(verified.Protector, protector))
                    {
                        if (CasBlobCodec.VerifyStoredBytes(stored, encodedLength, verified.StoredHash)) return true;
                        stored.Position = 0;
                    }
                    byte[] encoded;
                    using (var reader = new BinaryReader(stored, Encoding.UTF8, true))
                        encoded = reader.ReadBytes((int)encodedLength);
                    if (encoded.Length != encodedLength || stored.ReadByte() >= 0) return false;
                    using (var snapshot = new MemoryStream(encoded, false))
                        if (!CasBlobCodec.VerifyStream(snapshot, length, hash, protector, BlobPurpose(hash, length))) return false;
                    _verifiedRead = new VerifiedReadState(PathFor(hash), hash, length, protector, Sha256(encoded), null);
                    return true;
                }
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException || error is CryptographicException)
            { return false; }
        }

        internal StorageSizeSnapshot CreateStorageSizeSnapshot()
        {
            return new StorageSizeSnapshot(_rootDirectory);
        }

        // One catalog read owns this disposable metadata snapshot. Directory enumeration
        // supplies cached file lengths on Windows without a separate stat per reference.
        // Never use these advisory sizes to authorize reads, mutations or CAS deletion.
        internal sealed class StorageSizeSnapshot
        {
            private readonly string _root;
            private readonly Dictionary<string, Dictionary<string, long>> _prefixes =
                new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);

            internal StorageSizeSnapshot(string root) { _root = root; }
            internal int DirectoryScans { get { return _prefixes.Count; } }

            internal bool TryGetStoredByteLength(string sha256, out long byteLength)
            {
                byteLength = 0;
                if (!ValidSha256(sha256)) return false;
                var hash = sha256.ToLowerInvariant();
                var prefix = hash.Substring(0, 2);
                Dictionary<string, long> sizes;
                if (!_prefixes.TryGetValue(prefix, out sizes))
                {
                    sizes = new Dictionary<string, long>(StringComparer.Ordinal);
                    try
                    {
                        foreach (var file in new DirectoryInfo(Path.Combine(_root, prefix)).EnumerateFiles("*.blob"))
                        {
                            var name = Path.GetFileNameWithoutExtension(file.Name);
                            if (ValidSha256(name) && name.StartsWith(prefix, StringComparison.Ordinal))
                                sizes[name] = file.Length;
                        }
                    }
                    catch (IOException) { sizes.Clear(); }
                    catch (UnauthorizedAccessException) { sizes.Clear(); }
                    _prefixes.Add(prefix, sizes);
                }
                if (sizes.TryGetValue(hash, out byteLength)) return true;
                // A later header in the same listing may reference a blob published
                // after this prefix was enumerated. Recheck misses before warning.
                try
                {
                    var file = new FileInfo(Path.Combine(_root, prefix, hash + ".blob"));
                    if (!file.Exists) return false;
                    byteLength = file.Length;
                    sizes[hash] = byteLength;
                    return true;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        private ChatBlobReference StoreBytes(
            byte[] bytes,
            string contentType,
            string hash,
            StorageProtector protector)
        {
            var path = PathFor(hash);
            var verified = Matches(path, hash, bytes.LongLength, protector);
            if (!verified)
            {
                if (File.Exists(path)) throw ExistingBlobMismatch();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var stored = CasBlobCodec.Encode(
                    bytes,
                    contentType,
                    protector,
                    BlobPurpose(hash, bytes.LongLength));
                StorageFileSystem.PublishNewFile(path, stored);
                verified = Matches(path, hash, bytes.LongLength, protector);
            }
            if (!verified)
            {
                throw ExistingBlobMismatch();
            }
            return CreateReference(hash, bytes.LongLength, contentType, protector);
        }

        private static IOException ExistingBlobMismatch()
        {
            return new IOException("Existing CAS object does not match its hash, format or protection. Its bytes were preserved.");
        }

        public string ReadText(ChatBlobReference reference)
        { return ReadText(reference, CancellationToken.None); }

        internal string ReadText(ChatBlobReference reference, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (ValidReference(reference) && reference.ByteLength <= MaximumCachedBodyBytes)
            {
                var protector = Protection();
                if (!ProtectionMatches(reference, protector)) return null;
                try
                {
                    var cached = ReadCachedBody(reference, protector, token);
                    if (cached != null) return cached.ReadText();
                }
                catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException || error is CryptographicException)
                { return null; }
            }
            if (token.CanBeCanceled && ValidReference(reference) && reference.ByteLength > MaximumCachedBodyBytes)
            {
                using (var stream = OpenVerifiedRead(reference, reference.ByteLength, token))
                using (var reader = new StreamReader(stream, StrictUtf8, false))
                {
                    var text = new StringBuilder();
                    var buffer = new char[8192];
                    int count;
                    while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        text.Append(buffer, 0, count);
                    }
                    return text.ToString();
                }
            }
            var bytes = ReadBytes(reference);
            return bytes == null ? null : StrictUtf8.GetString(bytes);
        }

        // Only deterministic derived-view builders may consume these provisional
        // plaintext bytes. The caller publishes no view until full CAS verification
        // succeeds; a failed source may leave only unreferenced CAS parts.
        internal void VisitVerifiedTextBytes(ChatBlobReference reference,
            Action<byte[], int> visit, Action reset)
        {
            if (visit == null || reset == null) throw new ArgumentNullException();
            if (!ValidReference(reference))
                throw new InvalidDataException("The exact text source is unavailable.");
            var protector = Protection();
            if (!ProtectionMatches(reference, protector))
                throw new InvalidDataException("The protected text source is unavailable.");
            if (!CasBlobCodec.VisitVerifiedFile(PathFor(reference.Sha256), reference.ByteLength,
                reference.Sha256, protector, BlobPurpose(reference.Sha256, reference.ByteLength),
                visit, reset, CancellationToken.None))
                throw new InvalidDataException("The exact text source failed CAS verification.");
        }

        public byte[] ReadBytes(ChatBlobReference reference)
        {
            if (!ValidReference(reference)) return null;
            var path = PathFor(reference.Sha256);
            if (!File.Exists(path)) return null;
            var protector = Protection();
            if (!ProtectionMatches(reference, protector)) return null;
            try
            {
                if (reference.ByteLength <= MaximumCachedBodyBytes)
                {
                    var cached = ReadCachedBody(reference, protector, CancellationToken.None);
                    if (cached != null) return (byte[])cached.Body.Clone();
                }
                var stored = File.ReadAllBytes(path);
                var bytes = CasBlobCodec.Decode(
                    stored,
                    reference.ByteLength,
                    protector,
                    BlobPurpose(reference.Sha256, reference.ByteLength));
                return bytes.LongLength == reference.ByteLength &&
                    string.Equals(Sha256(bytes), reference.Sha256, StringComparison.OrdinalIgnoreCase)
                        ? bytes
                        : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (InvalidDataException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
            catch (CryptographicException)
            {
                return null;
            }
        }

        // Returns only a bounded prefix, but authenticates/decompresses/hashes the
        // whole exact source through the same codec before exposing any bytes.
        public byte[] ReadPrefix(ChatBlobReference reference, int maximumBytes, CancellationToken token = default(CancellationToken))
        {
            if (maximumBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            token.ThrowIfCancellationRequested();
            if (!ValidReference(reference) || reference.ByteLength > int.MaxValue) return null;
            var protector = Protection();
            if (!ProtectionMatches(reference, protector)) return null;
            return CasBlobCodec.ReadPrefixFile(PathFor(reference.Sha256), reference.ByteLength, reference.Sha256,
                protector, BlobPurpose(reference.Sha256, reference.ByteLength), maximumBytes, token);
        }

        // Small bodies may use the common bounded verified cache. Large/seek
        // consumers retain the streaming/scratch contract and their own admission.
        public Stream OpenVerifiedRead(ChatBlobReference reference, long maximumBytes,
            CancellationToken token = default(CancellationToken), Action<FileTransferProgress> progress = null,
            bool requireSeek = false)
        {
            if (maximumBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            token.ThrowIfCancellationRequested();
            if (!ValidReference(reference)) throw new InvalidDataException("Invalid CAS reference.");
            if (reference.ByteLength > maximumBytes) throw new InvalidDataException("CAS source exceeds the requested byte budget.");
            var protector = Protection();
            if (!ProtectionMatches(reference, protector)) throw new InvalidDataException("CAS protection does not match its reference.");
            if (!requireSeek && reference.ByteLength <= MaximumCachedBodyBytes)
            {
                var cached = ReadCachedBody(reference, protector, token);
                if (cached != null)
                {
                    var reporter = new FileTransferReporter(FileTransferStage.Verifying, reference.ByteLength, token, progress);
                    reporter.Advance((int)reference.ByteLength); reporter.Complete();
                    return new CachedReadStream(cached, token);
                }
            }
            var stream = CasBlobCodec.OpenVerifiedRead(PathFor(reference.Sha256), reference.ByteLength, reference.Sha256,
                protector, BlobPurpose(reference.Sha256, reference.ByteLength), token, progress);
            return requireSeek ? SeekableBlobReadStream.Create(stream, _rootDirectory, protector, token, progress) : stream;
        }

        internal string PathFor(string sha256)
        {
            var normalized = (sha256 ?? string.Empty).ToLowerInvariant();
            var prefix = normalized.Length >= 2 ? normalized.Substring(0, 2) : "00";
            return Path.Combine(_rootDirectory, prefix, normalized + ".blob");
        }

        internal static bool ValidReference(ChatBlobReference reference)
        {
            return reference != null && reference.ByteLength >= 0 && ValidSha256(reference.Sha256);
        }

        internal static bool ValidSha256(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 64)
            {
                return false;
            }
            for (var index = 0; index < value.Length; index++)
            {
                var character = value[index];
                if (!((character >= '0' && character <= '9') ||
                    (character >= 'a' && character <= 'f') ||
                    (character >= 'A' && character <= 'F')))
                {
                    return false;
                }
            }
            return true;
        }

        internal bool IsCanonicalPath(string path, string sha256)
        {
            if (!ValidSha256(sha256) || string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                return string.Equals(
                    Path.GetFullPath(path),
                    Path.GetFullPath(PathFor(sha256)),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return false;
            }
        }

        private static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(bytes ?? new byte[0]))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        internal static string HashFile(FileStream stream, out long byteLength,
            CancellationToken token, Action<FileTransferProgress> progress)
        {
            using (var sha = SHA256.Create())
            {
                if (stream == null) throw new ArgumentNullException("stream");
                stream.Position = 0;
                byteLength = stream.Length;
                var reporter = new FileTransferReporter(FileTransferStage.Hashing, byteLength, token, progress);
                var buffer = new byte[81920];
                long total = 0;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var count = stream.Read(buffer, 0, buffer.Length);
                    if (count == 0) break;
                    if (count > byteLength - total) throw new IOException("CAS source grew while it was being hashed.");
                    sha.TransformBlock(buffer, 0, count, buffer, 0);
                    total += count;
                    reporter.Advance(count);
                }
                if (total != byteLength || stream.Length != byteLength)
                {
                    throw new IOException("CAS source file changed while it was being hashed.");
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                reporter.Complete();
                return BitConverter.ToString(sha.Hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private bool Matches(string path, string expectedHash, long expectedLength, StorageProtector protector,
            CancellationToken token = default(CancellationToken), Action<FileTransferProgress> progress = null)
        {
            try
            {
                return CasBlobCodec.VerifyFile(path, expectedLength, expectedHash, protector,
                    BlobPurpose(expectedHash, expectedLength), token, progress);
            }
            catch (InvalidDataException) { return false; }
        }

        // Metadata-only hint for an unchanged, already trusted in-memory artifact.
        // New publications, source evidence and mutations require HasVerifiedReference.
        internal bool MayHaveStoredReference(ChatBlobReference reference)
        {
            if (!ValidReference(reference)) return false;
            var protector = Protection();
            if (!ProtectionMatches(reference, protector)) return false;
            try
            {
                var file = new FileInfo(PathFor(reference.Sha256));
                if (!file.Exists) return false;
                return CasBlobCodec.HasValidEnvelope(file.FullName, reference.ByteLength) ||
                    file.Length == protector.StoredByteLength(reference.ByteLength) ||
                    protector.HasStoredPayloadEnvelope(file.FullName);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        internal bool MatchesCurrentProtection(ChatBlobReference reference)
        { return ProtectionMatches(reference, Protection()); }

        private static bool ProtectionMatches(ChatBlobReference reference, StorageProtector protector)
        {
            return reference != null && protector != null &&
                (string.IsNullOrWhiteSpace(reference.Encryption) ||
                    string.Equals(
                        HistoryEncryptionModes.Normalize(reference.Encryption),
                        protector.EncryptionMode,
                        StringComparison.Ordinal)) &&
                (string.IsNullOrWhiteSpace(reference.ProtectionKeyId) ||
                    string.Equals(reference.ProtectionKeyId, protector.KeyId, StringComparison.OrdinalIgnoreCase));
        }

        private static ChatBlobReference CreateReference(
            string hash,
            long byteLength,
            string contentType,
            StorageProtector protector)
        {
            return new ChatBlobReference
            {
                Sha256 = hash,
                ByteLength = byteLength,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                Encryption = protector.EncryptionMode,
                ProtectionKeyId = protector.Encrypts ? protector.KeyId : null
            };
        }

        private StorageProtector Protection()
        {
            return _protectionProvider() ?? throw new InvalidOperationException("CAS protection is unavailable.");
        }

        private static string BlobPurpose(string hash, long length)
        {
            return "blob|" + (hash ?? string.Empty).ToLowerInvariant() + "|" + length;
        }
    }
}
