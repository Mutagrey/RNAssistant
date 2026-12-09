using System;
using System.Collections.Generic;
using System.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Services;
using RNAssistant.Core.Tools;
using RNAssistant.Office.Tools;
using RNAssistant.Office.Vba;

namespace RNAssistant.Office.Services
{
    // Domain intent algebra only. Currentness is exclusively EvidenceStateReducer's job.
    internal interface IResourceMutationDomain
    {
        bool Owns(string operation);
        IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot);
    }

    internal static class ResourceMutationDomains
    {
        private static readonly IResourceMutationDomain[] Domains = {
            new VbaResourceMutationDomain(), new CatalogResourceMutationDomain(),
            new LocalHtmlAssetMutationDomain(),
            new ResourceDefinitionMutationDomain(),
            new ConversationResourceMutationDomain(), new ExcelPowerQueryMutationDomain(), new OfficeResourceMutationDomain() };

        internal static bool IsDocumentArtifactOperation(string operation)
        { return PlanDocumentToolCatalog.Owns(operation) || HtmlWorkspacePublication.Owns(operation) ||
            MarkdownDocumentToolCatalog.Owns(operation) || AuthoredFileToolCatalog.Owns(operation); }

        internal static ResourceAuthorityScopeId Scope(ResourceAuthorityService authority, ChatSession session, string operation)
        {
            if (ExternalBrowserToolHandler.Owns(operation)) return authority.Scope(session, false);
            if (IsDocumentArtifactOperation(operation)) return authority.Scope(session, true);
            if (LocalHtmlAssetMutationDomain.OwnsOperation(operation))
                return new ResourceAuthorityScopeId("catalog", "local");
            if (new CatalogResourceMutationDomain().Owns(operation)) return new ResourceAuthorityScopeId("catalog", "local");
            return authority.Scope(session, !new ConversationResourceMutationDomain().Owns(operation) && !ResourceDefinitionToolHandler.Owns(operation));
        }

        internal static IReadOnlyList<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            return Domains.First(domain => domain.Owns(operation)).Impacts(scope, operation, arguments, snapshot)
                .GroupBy(impact => impact.Identity.Uri, StringComparer.Ordinal).Select(group => group.First()).ToArray();
        }

        internal static string Argument(IDictionary<string, object> arguments, string key)
        {
            object value;
            return arguments != null && arguments.TryGetValue(key, out value) && value != null ? Convert.ToString(value) : null;
        }

        internal static string Provider(ResourceIdentity identity)
        {
            ResourceAddress address;
            return ResourceUri.TryParse(identity.Uri, out address) ? address.Provider : string.Empty;
        }
    }

    internal sealed class ExcelPowerQueryMutationDomain : IResourceMutationDomain
    {
        internal static bool OwnsOperation(string operation)
        { return operation == ExcelPowerQuerySourceToolHandler.Operation ||
            operation == ExcelPowerQueryToolCatalog.Create || operation == ExcelPowerQueryToolCatalog.Refresh ||
            operation == ExcelPowerQueryToolCatalog.Load; }

        public bool Owns(string operation) { return OwnsOperation(operation); }

        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            var query = ResourceMutationDomains.Argument(arguments, "queryName");
            if (string.IsNullOrWhiteSpace(query)) throw new InvalidOperationException("Prepared Power Query identity is required.");
            var source = ExcelResourceProvider.QueryIdentity(scope.Id, query);
            var status = ExcelResourceProvider.QueryStatusIdentity(scope.Id, query);
            var execution = operation == ExcelPowerQueryToolCatalog.Refresh || operation == ExcelPowerQueryToolCatalog.Load;
            yield return new ResourceImpact(execution ? status : source, ResourceImpactRelation.Exact);
            if (!execution)
            {
                yield return new ResourceImpact(status, ResourceImpactRelation.Exact);
                object tables;
                if (arguments.TryGetValue("affectedTables", out tables))
                    foreach (var name in (tables as IEnumerable<string>) ?? new string[0])
                        yield return new ResourceImpact(new ResourceIdentity(ResourceUri.Create("excel", scope.Id, "table", name)),
                            ResourceImpactRelation.DependsOn);
                yield break;
            }
            var table = ResourceMutationDomains.Argument(arguments, "table");
            var sheet = ResourceMutationDomains.Argument(arguments, "sheet");
            if (string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(sheet))
                throw new InvalidOperationException("Prepared worksheet load identity is required.");
            yield return new ResourceImpact(new ResourceIdentity(ResourceUri.Create("excel", scope.Id, "table", table)),
                ResourceImpactRelation.Exact);
            // A load may grow. Invalidate already-known ranges on its destination
            // sheet, never unrelated queries/sheets or the whole document root.
            foreach (var head in snapshot.Heads.Values)
            {
                ResourceAddress address;
                if (!ResourceUri.TryParse(head.Identity.Uri, out address) || address.Provider != "excel" ||
                    address.Segments.Count < 3 || address.Segments[0] != scope.Id) continue;
                if ((address.Segments[1] == "sheet" || address.Segments[1] == "range") && address.Segments[2] == sheet)
                    yield return new ResourceImpact(head.Identity, ResourceImpactRelation.Intersects);
            }
        }
    }

    internal sealed class LocalHtmlAssetMutationDomain : IResourceMutationDomain
    {
        internal static bool OwnsOperation(string operation)
        { return operation == HtmlWorkspaceToolCatalog.PublishAssetToolId; }

        public bool Owns(string operation) { return OwnsOperation(operation); }

        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope,
            string operation, IDictionary<string, object> arguments,
            ResourceAuthoritySnapshot snapshot)
        {
            var id = ResourceMutationDomains.Argument(arguments, "id");
            var version = ResourceMutationDomains.Argument(arguments, "version");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
                throw new InvalidOperationException("Asset id and version are required.");
            yield return new ResourceImpact(new ResourceIdentity(
                ResourceUri.Create("catalog", "html-assets", id, version)),
                ResourceImpactRelation.Exact);
        }
    }

    internal sealed class VbaResourceMutationDomain : IResourceMutationDomain
    {
        public bool Owns(string operation) { return operation.StartsWith("vba.module.", StringComparison.Ordinal); }
        internal static IEnumerable<string> Modules(IDictionary<string, object> arguments)
        {
            object modules;
            if (arguments != null && arguments.TryGetValue("modules", out modules) && modules is IEnumerable<string>)
                foreach (var name in (IEnumerable<string>)modules)
                    if (!string.IsNullOrWhiteSpace(name)) yield return VbaReader.NormalizeModuleName(name);
            foreach (var key in new[] { "moduleName", "newModuleName" })
            {
                var value = ResourceMutationDomains.Argument(arguments, key);
                if (!string.IsNullOrWhiteSpace(value)) yield return VbaReader.NormalizeModuleName(value);
            }
        }
        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            var modules = new HashSet<string>(Modules(arguments).Select(module =>
                VbaResourceProvider.ComponentIdentity(scope.Id, module).Uri), StringComparer.Ordinal);
            foreach (var module in modules)
                yield return new ResourceImpact(new ResourceIdentity(module), ResourceImpactRelation.Exact);
            yield return new ResourceImpact(new ResourceIdentity(ResourceUri.Create("vba", scope.Id, "project")),
                ResourceImpactRelation.ContainerMembership);
            // Line windows have their own retained identities. A write to their
            // owning module invalidates them without deleting exact history.
            foreach (var head in snapshot.Heads.Values)
            {
                var module = SourceComponent(head.Identity);
                if (module != null && (modules.Count == 0 || modules.Contains(module.Uri)))
                    yield return new ResourceImpact(head.Identity, ResourceImpactRelation.Exact);
            }
            foreach (var head in snapshot.Heads.Values.Where(head => ResourceMutationDomains.Provider(head.Identity) == "context"))
                yield return new ResourceImpact(head.Identity, ResourceImpactRelation.DependsOn);
        }

        internal static IEnumerable<ResourceIdentity> RelatedSources(ResourceIdentity identity,
            ResourceAuthoritySnapshot snapshot)
        {
            var module = SourceComponent(identity);
            if (module == null) yield break;
            foreach (var head in snapshot.Heads.Values)
                if (!head.Identity.Equals(identity) &&
                    module.Equals(SourceComponent(head.Identity)))
                    yield return head.Identity;
        }

        internal static ResourceIdentity SourceComponent(ResourceIdentity identity)
        {
            ResourceAddress address;
            if (!ResourceUri.TryParse(identity.Uri, out address) || address.Provider != "vba") return null;
            if (address.Segments.Count == 3 && address.Segments[1] == "component") return identity;
            return address.Segments.Count == 5 && address.Segments[1] == "module-lines"
                ? VbaResourceProvider.ComponentIdentity(address.Segments[0], address.Segments[2]) : null;
        }
    }

    internal sealed class CatalogResourceMutationDomain : IResourceMutationDomain
    {
        internal static bool OwnsOperation(string operation)
        {
            return operation.StartsWith("tools.", StringComparison.Ordinal) ||
                operation.StartsWith("skills.", StringComparison.Ordinal) || operation.StartsWith("prompts.", StringComparison.Ordinal);
        }
        public bool Owns(string operation) { return OwnsOperation(operation); }
        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            var kind = operation.StartsWith("tools.", StringComparison.Ordinal) ? "tools" :
                operation.StartsWith("skills.", StringComparison.Ordinal) ? "skills" : "prompts";
            yield return new ResourceImpact(new ResourceIdentity(ResourceUri.Create("catalog", kind)),
                ResourceImpactRelation.CatalogGeneration);
        }
    }

    internal sealed class ConversationResourceMutationDomain : IResourceMutationDomain
    {
        internal static bool IsHistoryMutation(string operation)
        {
            return operation == "common.chat_clear" || operation == "common.chat_edit" ||
                operation == "common.chat_fork" || operation == "common.chat_delete_message";
        }
        internal static string StateName(string operation)
        {
            return operation.StartsWith("plan.", StringComparison.Ordinal) ? "plan-document" :
                operation.StartsWith("task.", StringComparison.Ordinal) ? "task-list" : null;
        }
        public bool Owns(string operation)
        {
            return operation.StartsWith("plan.", StringComparison.Ordinal) || operation.StartsWith("task.", StringComparison.Ordinal) ||
                operation == "excel.chat.chart.create" || IsHistoryMutation(operation);
        }
        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            if (IsHistoryMutation(operation))
            {
                if (operation == "common.chat_fork" && snapshot.Generation != 0)
                    throw new InvalidOperationException("Fork publication requires an unpublished target authority.");
                foreach (var name in new[] { "task-list", "artifacts" })
                    yield return new ResourceImpact(ResourceStateProvider.Identity(scope, name), ResourceImpactRelation.ContainerMembership);
                // Clear removes active conversation-owned definitions as well, but never
                // deletes retained exact revisions or changes document/catalog authority.
                if (operation == "common.chat_clear")
                    foreach (var head in snapshot.Heads.Values.Where(head => ResourceMutationDomains.Provider(head.Identity) == "state"))
                        yield return new ResourceImpact(head.Identity, ResourceImpactRelation.Exact);
                object copies;
                if (operation == "common.chat_fork" && arguments != null && arguments.TryGetValue("copiedResources", out copies) && copies != null)
                {
                    var references = copies as IEnumerable<ResourceRef>;
                    if (references == null) throw new InvalidOperationException("Typed fork resource references are required.");
                    foreach (var reference in references)
                    {
                        var address = ResourceUri.Parse(reference.Uri);
                        if (!reference.IsExact || (address.Provider != "state" && address.Provider != "context") || address.Segments.Count != 3 ||
                            address.Segments[0] != scope.Kind || address.Segments[1] != scope.Id)
                            throw new InvalidOperationException("Copied resource belongs to another fork scope.");
                        yield return new ResourceImpact(reference.Identity, ResourceImpactRelation.Exact);
                    }
                }
                yield break;
            }
            yield return new ResourceImpact(ResourceStateProvider.Identity(scope, StateName(operation) ?? "artifacts"),
                ResourceImpactRelation.ContainerMembership);
        }
    }

    internal sealed class ResourceDefinitionMutationDomain : IResourceMutationDomain
    {
        public bool Owns(string operation) { return ResourceDefinitionToolHandler.Owns(operation); }
        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            yield return new ResourceImpact(ResourceStateProvider.Identity(scope, ResourceDefinitionToolHandler.NodeName(operation, arguments)),
                operation == ResourceDefinitionToolHandler.Publish ? ResourceImpactRelation.CatalogGeneration : ResourceImpactRelation.Exact);
        }
    }

    internal sealed class OfficeResourceMutationDomain : IResourceMutationDomain
    {
        public bool Owns(string operation) { return true; }
        public IEnumerable<ResourceImpact> Impacts(ResourceAuthorityScopeId scope, string operation,
            IDictionary<string, object> arguments, ResourceAuthoritySnapshot snapshot)
        {
            var root = new ResourceIdentity(ResourceUri.Create("document", scope.Id, "root"));
            // An addressed clear owns its rectangle. The synthetic document root
            // guards unaddressed operations and has no readable cell contents.
            var inspection = ExcelResourceProvider.ClearInspection(scope.Id, operation, arguments);
            // A verified clear invalidates the rectangle's cells and views.
            // An uncertain clear still blocks this aggregate until inspection.
            if (inspection != null)
                yield return new ResourceImpact(inspection.ResourceIdentity, ResourceImpactRelation.Subtree);
            else yield return new ResourceImpact(root, ResourceImpactRelation.Subtree);
            var arbitrary = operation == VbaToolCatalog.RunMacro || !new[] { "excel.", "word.", "powerpoint.", "outlook." }
                .Any(prefix => operation.StartsWith(prefix, StringComparison.Ordinal));
            foreach (var head in snapshot.Heads.Values)
            {
                var provider = ResourceMutationDomains.Provider(head.Identity);
                if (inspection != null && head.Identity.Equals(root)) continue;
                if (provider == "document" || provider == "context" || provider == "excel" ||
                    arbitrary && provider == "vba" && !head.Identity.Uri.Contains("/backup/"))
                    yield return new ResourceImpact(head.Identity, ResourceImpactRelation.Intersects);
            }
        }
    }
}
