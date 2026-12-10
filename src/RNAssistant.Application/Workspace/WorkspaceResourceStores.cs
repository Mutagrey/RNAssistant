using System;
using RNAssistant.Core.Models;
using RNAssistant.Core.Persistence;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;

namespace RNAssistant.Runtime
{
    // File, artifact, planning and browser evidence share the same resource journal.
    internal sealed class WorkspaceResourceStores
    {
        internal AppDataPaths Paths { get; }
        internal ResourceJournal Journal { get; }
        internal ChatBlobStore Payloads { get; }
        internal WorkspaceFileService Files { get; }
        internal WorkspaceWebSnapshotStore WebSnapshots { get; }
        private readonly DocumentArtifactStore _artifacts;

        internal WorkspaceResourceStores(AppDataPaths paths, ResourceJournal journal, ChatBlobStore payloads,
            WorkspaceFileService files, Func<StorageProtector> protection = null)
        {
            Paths = paths;
            Journal = journal;
            Payloads = payloads;
            Files = files;
            _artifacts = new DocumentArtifactStore(journal, journal, payloads);
            WebSnapshots = new WorkspaceWebSnapshotStore(paths, files, protection, journal, journal);
        }

        internal ResourceProviderRouter<WorkspaceFileResourceProvider> FileResources(WorkspaceDescriptor workspace)
        { return new ResourceProviderRouter<WorkspaceFileResourceProvider>(new[] { new WorkspaceFileResourceProvider(Files, workspace) }); }

        internal WorkspacePlanService Plans(IConversationStore chats, WorkspaceDescriptor workspace, ChatSession session,
            Func<ToolExecutionContext, ResourceMutationOrigin> origin = null)
        {
            return new WorkspacePlanService(Paths, chats, Payloads, workspace, session, _artifacts, Journal, Journal, origin);
        }

        internal WorkspaceTaskListObserver TaskLists(IConversationStore chats, ChatSession session,
            Func<ToolExecutionContext, ResourceMutationOrigin> origin = null)
        {
            return new WorkspaceTaskListObserver(Paths, chats, Payloads, session, Journal, Journal, origin);
        }
    }
}
