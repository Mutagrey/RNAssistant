using RNAssistant.Core.Persistence;
using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Storage
{
    // Workspace association only. ResourceAuthorityStore owns content heads; IConversationStore owns sessions.
    public sealed partial class WorkspaceStore
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly AppDataPaths _paths;

        private sealed class WorkspaceAssociation
        {
            public string WorkspaceId { get; set; }
            public string RootPath { get; set; }
            public string Name { get; set; }
            public bool ManifestStored { get; set; }
            public bool HiddenFromProjectTree { get; set; }
        }

        public WorkspaceStore(AppDataPaths paths)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

        public WorkspaceDescriptor Open(string rootPath, bool createIfMissing = true, bool permitManifestWrite = true,
            string expectedWorkspaceId = null)
        {
            return OpenCore(rootPath, createIfMissing, permitManifestWrite, expectedWorkspaceId, false);
        }

        public WorkspaceDescriptor ConnectProject(string rootPath, bool createIfMissing)
        {
            return OpenCore(rootPath, createIfMissing, true, null, true);
        }

        // Import writes into a new, hidden workspace. ConnectProject publishes it after verification.
        public WorkspaceDescriptor CreateHiddenHtmlProject(string rootPath, string name, string entryPath, string[] members = null, RNAssistant.Core.Services.ArtifactTransferOrigin origin = null)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || !ArtifactEntryPath(entryPath))
                throw new InvalidDataException("HTML project configuration is invalid.");
            var root = Path.GetFullPath(rootPath);
            if (Directory.Exists(root) || File.Exists(root)) throw new IOException("Project folder already exists.");
            var definition = members == null ? null : CanonicalDefinition(new HtmlProjectDefinition { EntryPath = entryPath, Members = members });
            return OpenCore(root, true, true, null, false, name, entryPath, true, definition, origin);
        }

        private WorkspaceDescriptor OpenCore(string rootPath, bool createIfMissing, bool permitManifestWrite,
            string expectedWorkspaceId, bool showInProjects, string newName = null, string htmlEntryPath = null,
            bool initiallyHidden = false, HtmlProjectDefinition htmlProject = null, RNAssistant.Core.Services.ArtifactTransferOrigin htmlOrigin = null)
        {
            if (string.IsNullOrWhiteSpace(rootPath)) throw new ArgumentException("A workspace path is required.", nameof(rootPath));
            var root = Path.GetFullPath(rootPath);
            if (!Directory.Exists(root))
            {
                if (!createIfMissing) throw new DirectoryNotFoundException(root);
                Directory.CreateDirectory(root);
            }
            if (StorageFileSystem.IsReparsePoint(root))
                throw new IOException("A workspace root cannot be a symlink or reparse point.");

            var control = Path.Combine(root, ".rnassistant");
            var manifestPath = Path.Combine(control, "workspace.json");
            if (Directory.Exists(control) && StorageFileSystem.IsReparsePoint(control))
                throw new IOException("Workspace control directory cannot be a link.");

            using (StorageFileSystem.AcquireWriteLock(Path.Combine(_paths.WorkspaceDirectory, "catalog.lck")))
            {
                var byPath = AssociationPath(root);
                var previous = ReadAssociation(byPath);
                WorkspaceManifest manifest = null;
                if (File.Exists(manifestPath))
                {
                    if (StorageFileSystem.IsReparsePoint(manifestPath))
                        throw new IOException("Workspace manifest cannot be a link.");
                    manifest = JsonConvert.DeserializeObject<WorkspaceManifest>(File.ReadAllText(manifestPath, Utf8));
                    Validate(manifest);
                }
                if (manifest != null && previous != null && previous.WorkspaceId != manifest.WorkspaceId)
                    throw new InvalidDataException("Workspace manifest conflicts with the saved path association.");

                var id = manifest?.WorkspaceId ?? previous?.WorkspaceId ?? NewId();
                if (expectedWorkspaceId != null && id != expectedWorkspaceId)
                    throw new InvalidDataException("Workspace connection changed.");
                var name = manifest?.Name ?? previous?.Name ?? newName ?? new DirectoryInfo(root).Name;
                if (string.IsNullOrWhiteSpace(name)) name = "Workspace";
                var saved = ReadAssociation(IdPath(id));
                if (expectedWorkspaceId != null && (saved == null || saved.HiddenFromProjectTree))
                    throw new InvalidDataException("Workspace connection is unavailable.");
                if (saved != null && !SamePath(saved.RootPath, root) && Directory.Exists(saved.RootPath))
                    throw new InvalidDataException("Workspace ID is already connected to another existing root. Resolve move or copy explicitly.");
                if (saved != null && !SamePath(saved.RootPath, root))
                    WorkspaceFileService.RelocateLocators(_paths, saved.RootPath, root);

                if (manifest == null && permitManifestWrite)
                {
                    StorageFileSystem.EnsureRegularDirectory(control);
                    manifest = new WorkspaceManifest { SchemaVersion = 1, WorkspaceId = id, Name = name, Root = ".",
                        HtmlEntryPath = htmlProject == null ? htmlEntryPath : null, HtmlProject = htmlProject, HtmlOrigin = htmlOrigin };
                    using (var stream = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream, Utf8)) writer.Write(JsonConvert.SerializeObject(manifest, Formatting.Indented));
                }

                var association = new WorkspaceAssociation
                {
                    WorkspaceId = id, RootPath = root, Name = name, ManifestStored = manifest != null,
                    HiddenFromProjectTree = !showInProjects &&
                        (initiallyHidden || (previous != null && previous.HiddenFromProjectTree) || (saved != null && saved.HiddenFromProjectTree))
                };
                SaveAssociationIfChanged(IdPath(id), saved, association);
                SaveAssociationIfChanged(byPath, previous, association);
                return new WorkspaceDescriptor
                {
                    WorkspaceId = id, Name = name, RootPath = root, HtmlEntryPath = manifest?.HtmlProject?.EntryPath ?? manifest?.HtmlEntryPath,
                    ReadOnly = !permitManifestWrite || manifest == null,
                    Mounts = new[] { new WorkspaceMountDescriptor
                    { Id = "root", Kind = "directory", RootPath = root, ReadOnly = !permitManifestWrite || manifest == null } }
                };
            }
        }

        public WorkspaceConnection[] ListConnected(IConversationStore chats)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            var connections = ListConnectedMetadata();
            foreach (var item in connections)
            {
                item.Available = Directory.Exists(item.RootPath) && !StorageFileSystem.IsReparsePoint(item.RootPath);
                item.Chats = chats.ListHeaders("Workspace", item.WorkspaceId, item.Name)
                    .Where(chat => chat.WorkspaceId == item.WorkspaceId).ToArray();
            }
            return connections.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.WorkspaceId, StringComparer.Ordinal).ToArray();
        }

        // Existing registry projection for navigation; never loads conversation headers/bodies.
        public WorkspaceConnection[] ListConnectedMetadata()
        {
            WorkspaceConnection[] connections;
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(_paths.WorkspaceDirectory, "catalog.lck")))
            {
                var files = Directory.GetFiles(_paths.WorkspaceDirectory, "ws_*.json", SearchOption.TopDirectoryOnly);
                if (files.Length > 1000) throw new InvalidDataException("Workspace catalog exceeds its limit.");
                connections = files.Select(path =>
                {
                    var id = Path.GetFileNameWithoutExtension(path);
                    if (!ValidId(id)) throw new InvalidDataException("Workspace catalog contains an invalid entry.");
                    var association = ReadAssociation(path);
                    if (association == null || association.WorkspaceId != id)
                        throw new InvalidDataException("Workspace catalog identity does not match its entry.");
                    if (association.HiddenFromProjectTree) return null;
                    return new WorkspaceConnection
                    {
                        WorkspaceId = id, Name = association.Name, RootPath = association.RootPath
                    };
                }).Where(item => item != null).ToArray();
            }
            return connections.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.WorkspaceId, StringComparer.Ordinal).ToArray();
        }

        public WorkspaceDescriptor OpenConnected(string workspaceId)
        {
            var association = ConnectedAssociation(workspaceId);
            return OpenCore(association.RootPath, false, true, workspaceId, false);
        }

        public WorkspaceDescriptor OpenConnectedHistory(string workspaceId)
        {
            var association = ConnectedAssociation(workspaceId);
            return new WorkspaceDescriptor
            {
                WorkspaceId = workspaceId, Name = association.Name, RootPath = association.RootPath, ReadOnly = true,
                Mounts = new[] { new WorkspaceMountDescriptor
                { Id = "root", Kind = "directory", RootPath = association.RootPath, ReadOnly = true } }
            };
        }

        private WorkspaceAssociation ConnectedAssociation(string workspaceId)
        {
            if (!ValidId(workspaceId)) throw new ArgumentException("A connected workspace ID is required.", nameof(workspaceId));
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(_paths.WorkspaceDirectory, "catalog.lck")))
            {
                var association = ReadAssociation(IdPath(workspaceId));
                if (association == null || association.WorkspaceId != workspaceId || association.HiddenFromProjectTree)
                    throw new InvalidDataException("Workspace connection is unavailable.");
                return association;
            }
        }

        public void HideProject(string workspaceId)
        {
            if (!ValidId(workspaceId)) throw new ArgumentException("A connected workspace ID is required.", nameof(workspaceId));
            using (StorageFileSystem.AcquireWriteLock(Path.Combine(_paths.WorkspaceDirectory, "catalog.lck")))
            {
                var path = IdPath(workspaceId);
                var association = ReadAssociation(path);
                if (association == null || association.WorkspaceId != workspaceId || association.HiddenFromProjectTree)
                    throw new InvalidDataException("Workspace connection is unavailable.");
                association.HiddenFromProjectTree = true;
                StorageFileSystem.WriteAllTextAtomic(path, JsonConvert.SerializeObject(association), Utf8);
            }
        }

        public ChatSession CreateSession(IConversationStore chats, WorkspaceDescriptor workspace, string title)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            // Workspace identity stays independent of Office document authority.
            var session = chats.CreateTransient("Workspace", workspace.WorkspaceId, workspace.Name, title);
            session.WorkspaceId = workspace.WorkspaceId;
            session.DocumentAuthorityId = null;
            session.DocumentPath = null;
            chats.Commit(session, new ConversationCommit());
            return session;
        }

        public ConversationMetadata ReadSessionMetadata(IConversationStore chats, WorkspaceDescriptor workspace, string sessionId)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            var metadata = chats.ReadMetadata(sessionId);
            if (metadata != null && (metadata.Host != "Workspace" || metadata.DocumentKey != workspace.WorkspaceId ||
                metadata.WorkspaceId != workspace.WorkspaceId))
                throw new InvalidDataException("The session is not associated with this workspace.");
            return metadata;
        }

        public ChatSession LoadSession(IConversationStore chats, WorkspaceDescriptor workspace, string sessionId)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            var session = chats.Load("Workspace", workspace.WorkspaceId, sessionId);
            if (session != null && session.WorkspaceId != workspace.WorkspaceId)
                throw new InvalidDataException("The session is not associated with this workspace.");
            return session;
        }

        public ConversationMessageWindow ReadMessageWindow(IConversationStore chats, WorkspaceDescriptor workspace,
            string sessionId, int beforeIndex, int pageSize)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            var window = chats.ReadMessageWindow("Workspace", workspace.WorkspaceId,
                sessionId, beforeIndex, pageSize);
            if (window != null && window.Metadata.WorkspaceId != workspace.WorkspaceId)
                throw new InvalidDataException("The session is not associated with this workspace.");
            return window;
        }

        public ChatSessionHeader[] ListSessions(IConversationStore chats, WorkspaceDescriptor workspace)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            return chats.ListHeaders("Workspace", workspace.WorkspaceId, workspace.Name)
                .Where(item => item.WorkspaceId == workspace.WorkspaceId).ToArray();
        }

        public ChatSession RenameSession(IConversationStore chats, WorkspaceDescriptor workspace, string sessionId, string title)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200)
                throw new ArgumentException("A title of 1–200 characters is required.", nameof(title));
            var session = LoadSession(chats, workspace, sessionId);
            if (session == null) throw new InvalidOperationException("Workspace session was not found.");
            chats.SetTitle(session, title.Trim());
            return LoadSession(chats, workspace, sessionId);
        }

        public bool DeleteSession(IConversationStore chats, WorkspaceDescriptor workspace, string sessionId)
        {
            if (chats == null) throw new ArgumentNullException(nameof(chats));
            ValidateDescriptor(workspace);
            if (LoadSession(chats, workspace, sessionId) == null) return false;
            return chats.Delete("Workspace", workspace.WorkspaceId, sessionId);
        }

        internal static void ValidateDescriptor(WorkspaceDescriptor value)
        {
            if (value == null || !ValidId(value.WorkspaceId) || string.IsNullOrWhiteSpace(value.RootPath))
                throw new ArgumentException("An opened workspace is required.", nameof(value));
        }

        private string IdPath(string id) { return Path.Combine(_paths.WorkspaceDirectory, id + ".json"); }
        private string AssociationPath(string root)
        {
            return Path.Combine(_paths.WorkspaceDirectory, "path-" + RNAssistant.Core.Tools.TextPatternEngine.Sha256(root) + ".json");
        }

        private static void SaveAssociationIfChanged(string path, WorkspaceAssociation previous, WorkspaceAssociation current)
        {
            if (previous != null && previous.WorkspaceId == current.WorkspaceId && previous.RootPath == current.RootPath &&
                previous.Name == current.Name && previous.ManifestStored == current.ManifestStored &&
                previous.HiddenFromProjectTree == current.HiddenFromProjectTree) return;
            StorageFileSystem.WriteAllTextAtomic(path, JsonConvert.SerializeObject(current), Utf8);
        }

        private static WorkspaceAssociation ReadAssociation(string path)
        {
            if (!File.Exists(path)) return null;
            if (StorageFileSystem.IsReparsePoint(path)) throw new IOException("Workspace association cannot be a link.");
            var value = JsonConvert.DeserializeObject<WorkspaceAssociation>(File.ReadAllText(path, Utf8));
            if (value == null || !ValidId(value.WorkspaceId) || string.IsNullOrWhiteSpace(value.RootPath))
                throw new InvalidDataException("Workspace association is invalid.");
            return value;
        }

        private static void Validate(WorkspaceManifest value)
        {
            if (value == null || value.SchemaVersion != 1 || !ValidId(value.WorkspaceId) ||
                string.IsNullOrWhiteSpace(value.Name) || value.Name.Length > 200 || value.Root != "." ||
                value.HtmlEntryPath != null && !ArtifactEntryPath(value.HtmlEntryPath))
                throw new InvalidDataException("Workspace manifest is invalid or unsupported.");
            if (value.HtmlProject != null)
            {
                var definition = CanonicalDefinition(value.HtmlProject);
                if (value.HtmlEntryPath != null && value.HtmlEntryPath != definition.EntryPath)
                    throw new InvalidDataException("Conflicting HTML project entry paths.");
            }
        }

        private static bool ArtifactEntryPath(string path)
        { return RNAssistant.Core.Services.ArtifactTransferPackage.SafePath(path) &&
            (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)); }

        private static bool ValidId(string id)
        {
            return id != null && id.Length == 35 && id.StartsWith("ws_", StringComparison.Ordinal) &&
                id.Skip(3).All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        }

        private static string NewId() { return "ws_" + Guid.NewGuid().ToString("N"); }
        private static bool SamePath(string left, string right)
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
    }
}
