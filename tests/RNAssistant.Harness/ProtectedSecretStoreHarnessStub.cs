using System;
using System.IO;

namespace RNAssistant.Core.Storage
{
    // SettingsService is source-linked; DPAPI is not available in this harness.
    // Only absent fixture secrets are supported. Never simulate encryption or
    // silently consume a secret file: those paths require Windows validation.
    public sealed class ProtectedSecretStore : ISecretStore
    {
        internal static Func<byte[], byte[]> ProtectDraft { get; set; }
        internal static Func<byte[], byte[]> UnprotectDraft { get; set; }
        public static byte[] ProtectBytes(byte[] bytes) =>
            ProtectDraft?.Invoke(bytes) ?? throw new NotSupportedException("Draft encryption requires Windows DPAPI validation.");
        public static byte[] UnprotectBytes(byte[] bytes) =>
            UnprotectDraft?.Invoke(bytes) ?? throw new NotSupportedException("Draft decryption requires Windows DPAPI validation.");
        private readonly string _path;

        public ProtectedSecretStore(string path) { _path = path; }

        public string LoadApiKey() { return LoadSecret(); }

        public string LoadSecret()
        {
            if (File.Exists(_path)) throw new NotSupportedException("Secret reads require Windows DPAPI validation.");
            return string.Empty;
        }

        public void SaveSecret(string value)
        {
            throw new NotSupportedException("Secret writes require Windows DPAPI validation.");
        }
    }
}
