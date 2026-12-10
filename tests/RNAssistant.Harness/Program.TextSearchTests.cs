using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;
using RNAssistant.Core.Agent;
using RNAssistant.Core.ModelProtocol;
using RNAssistant.Core.Services;
using RNAssistant.Core.Storage;
using RNAssistant.Core.Tools;
using RNAssistant.Core.Tools.Contracts;
using RNAssistant.Office.Contracts;
using RNAssistant.Office.Services;
using RNAssistant.Office.Tools;

namespace RNAssistant.Harness
{
    internal static partial class Program
    {
        private static void WorkspaceFindDefaultKeepsDirectories()
        {
            WithTempPaths(paths => {
                var workspace = new WorkspaceStore(paths).Open(Path.Combine(paths.Root, "find-default"));
                Directory.CreateDirectory(Path.Combine(workspace.RootPath, "src"));
                Directory.CreateDirectory(Path.Combine(workspace.RootPath, ".git"));
                File.WriteAllText(Path.Combine(workspace.RootPath, "src", "invoice.ts"), "needle");
                File.WriteAllText(Path.Combine(workspace.RootPath, ".git", "hidden.txt"), "hidden");
                var schema = RNAssistant.Runtime.WorkspaceResourceSchema.Create(true, true, false, 2000, false);
                var provider = new WorkspaceFileResourceProvider(new WorkspaceFileService(paths), workspace);
                var handler = new RNAssistant.Runtime.WorkspaceResourceHandler(provider, null, () => null, true, null, 2000);
                var fixture = new ToolRuntimeFixture(RuntimeRegistration("core.find", schema: schema));
                fixture.Handler.Run = handler.ExecuteAsync;
                Func<string, string[]> find = arguments => {
                    var record = fixture.Runtime.ExecuteAsync(fixture.Context(arguments), CancellationToken.None).GetAwaiter().GetResult();
                    AssertEqual(ToolExecutionOutcome.Ok, record.Outcome, "find succeeds through actual runtime argument normalization");
                    return JObject.Parse(record.Result.DataJson)["items"].Select(item => (string)item["target"]).ToArray();
                };
                AssertEqual("src", string.Join(",", find("{}")), "omitted selectors browse directories, excluding hidden paths");
                AssertEqual("src", string.Join(",", find("{\"type\":\"file\",\"recursive\":null,\"includeGlobs\":null,\"excludeGlobs\":null}")),
                    "strict optional nulls preserve ordinary directory browsing");
                AssertEqual(0, find("{\"recursive\":false}").Length, "explicit false still selects immediate files only");
                AssertEqual("src/invoice.ts", string.Join(",", find("{\"recursive\":true}")), "explicit recursion finds nested files only");
                AssertEqual("src/invoice.ts", string.Join(",", find("{\"directory\":\"src\",\"includeGlobs\":[\"**/*.ts\"]}")),
                    "explicit glob still selects files without injected recursion");
            });
        }

        private static void TextSearchWorkspaceAndContinuation()
        {
            WithTempPaths(paths => {
                var workspace = new WorkspaceStore(paths).Open(Path.Combine(paths.Root, "search-workspace"));
                Directory.CreateDirectory(Path.Combine(workspace.RootPath, "src"));
                Directory.CreateDirectory(Path.Combine(workspace.RootPath, ".git"));
                File.WriteAllText(Path.Combine(workspace.RootPath, ".git", "hidden.txt"), "needle");
                File.WriteAllText(Path.Combine(workspace.RootPath, ".env"), "needle");
                File.WriteAllText(Path.Combine(workspace.RootPath, "src", "a.unknown"), "α😀 needle\r\nneedle again\rthird needle");
                File.WriteAllText(Path.Combine(workspace.RootPath, "src", "b.cs"), "void Other() {}\nneedle");
                if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
                {
                    var outside = Path.Combine(paths.Root, "outside.txt"); File.WriteAllText(outside, "needle");
                    File.CreateSymbolicLink(Path.Combine(workspace.RootPath, "linked.txt"), outside);
                }
                var provider = new WorkspaceFileResourceProvider(new WorkspaceFileService(paths), workspace);
                foreach (var change in new[] { "edit", "add", "remove" })
                {
                    var directory = Path.Combine(workspace.RootPath, "drift");
                    Directory.CreateDirectory(directory);
                    var firstPath = Path.Combine(directory, "a.txt");
                    File.WriteAllText(firstPath, "old");
                    File.WriteAllText(Path.Combine(directory, "b.txt"), "needle");
                    var query = new ResourceTextSearchRequest { Scope = "workspace", Directory = "drift", Query = "needle" };
                    var sources = provider.SearchSources(query, CancellationToken.None);
                    var last = sources.Items.Last();
                    var open = last.Open;
                    last.Open = token => {
                        if (change == "edit") File.WriteAllText(firstPath, "needle");
                        if (change == "add") File.WriteAllText(Path.Combine(directory, "c.txt"), "needle");
                        if (change == "remove") File.Delete(firstPath);
                        return open(token);
                    };
                    AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() =>
                        new ResourceTextSearch().SearchModel(query, sources, CancellationToken.None)).ErrorCode,
                        "single-page late " + change + " invalidates the total");
                    Directory.Delete(directory, true);
                }
                var missingTarget = new ResourceTextSearchRequest { Target = "src/missing.txt", Query = "needle" };
                var missingError = RuntimeThrows<ResourceRequestException>(() =>
                    new ResourceTextSearch().Search(missingTarget,
                        provider.SearchSources(missingTarget, CancellationToken.None), CancellationToken.None));
                AssertEqual("resource_not_found", missingError.ErrorCode,
                    "an explicit absent file is a typed failure rather than a successful partial search");
                var unavailableScope = new ResourceSearchSources { Items = new List<ResourceSearchSource> {
                    new ResourceSearchSource { Target = "src/unavailable.txt", Open = token =>
                        throw new ResourceRequestException("File unavailable", "resource_not_found", false) }
                } };
                var scoped = new ResourceTextSearchRequest { Scope = "workspace", Query = "needle" };
                var partial = new ResourceTextSearch().Search(scoped, unavailableScope, CancellationToken.None);
                AssertTrue(!partial.SourceComplete && partial.IncompleteReasons.Contains("source_unavailable") &&
                    partial.UnavailableScopes.Contains("src/unavailable.txt"),
                    "multi-source discovery retains truthful partial coverage without guessing absence");
                var request = new ResourceTextSearchRequest { Scope = "workspace", Recursive = true, Query = "needle", Limit = 1 };
                var engine = new ResourceTextSearch();
                Func<ResourceWithinSearchPage> search = () => engine.Search(request, provider.SearchSources(request, CancellationToken.None), CancellationToken.None);
                var first = search();
                AssertEqual("src/a.unknown", first.Matches.Single().Target, "unknown language uses text tools");
                AssertEqual(5, first.Matches.Single().StartColumn.Value, "UTF-16 Unicode column");
                AssertTrue(!first.ScanComplete && first.Continuation != null && first.ExactReferences.Single().IsExact, "bounded page has exact runtime pin");
                request.Continuation = first.Continuation;
                var second = search();
                AssertEqual(2, second.Matches.Single().StartLine.Value, "CRLF continuation neither duplicates nor skips");
                request.Continuation = second.Continuation;
                var third = search();
                AssertEqual(3, third.Matches.Single().StartLine.Value, "CR line coordinates");
                request.Continuation = third.Continuation;
                AssertEqual("src/b.cs", search().Matches.Single().Target, "cross-file continuation");
                request.Continuation = first.Continuation;
                AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() => search()).ErrorCode, "foreign/out-of-order continuation refused");
                request.Continuation = null; first = search(); request.Continuation = first.Continuation;
                File.AppendAllText(Path.Combine(workspace.RootPath, "src", "a.unknown"), "changed");
                AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() => search()).ErrorCode, "external edit refuses old coordinates");
                AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() => new ResourceTextSearch().Search(request,
                    provider.SearchSources(request, CancellationToken.None), CancellationToken.None)).ErrorCode, "restart has no inferred continuation authority");
                request.Continuation = null; request.IncludeGlobs = new[] { "**/*.unknown" }; request.Limit = 20;
                var filtered = search();
                AssertEqual(3, filtered.Matches.Count, "glob filters and hidden-file exclusions");
                AssertTrue(filtered.ScanComplete && filtered.SourceComplete, "complete selected scope");
                var discovered = provider.FindPaths("", "a", true, new[] { "**/*.unknown" }, null, CancellationToken.None);
                AssertEqual("src/a.unknown", discovered.Items.Single().Target, "recursive metadata discovery");
                AssertEqual(0, discovered.ResourceRefs.Count, "metadata discovery cannot grant read authority");
                request.ExcludeGlobs = new[] { "src/**" }; AssertEqual(0, search().Matches.Count, "explicit exclusions");
                using (var cancel = new CancellationTokenSource())
                { cancel.Cancel(); RuntimeThrows<OperationCanceledException>(() => provider.SearchSources(request, cancel.Token)); }
                request.Directory = "../";
                RuntimeThrows<WorkspaceFileException>(() => provider.SearchSources(request, CancellationToken.None));
            });
        }

        private static void TextSearchRegexAndCoverage()
        {
            var revision = new ResourceRef("rna://file/test", "r1");
            var body = "prefix\r\nCall(α)\nCall(β)\n";
            Func<ResourceSearchSources> sources = () => new ResourceSearchSources { Items = new List<ResourceSearchSource> {
                new ResourceSearchSource { Target = "any.xyz", Open = token => new ResourceSearchText { Reference = revision,
                    Reader = new StringReader(body) } } } };
            var request = new ResourceTextSearchRequest { Target = "any.xyz", Query = @"Call\([αβ]\)", Mode = "regex" };
            var result = new ResourceTextSearch().Search(request, sources(), CancellationToken.None);
            AssertEqual(2, result.Matches.Count, "language-independent regex");
            AssertEqual(2, result.Matches[0].StartLine.Value, "regex line coordinate");
            body = "Case xlXYScatterSmooth, _\r\n    xlXYScatterSmoothNoMarkers\r\n";
            request.Query = @"xlXYScatterSmooth, _";
            AssertEqual(1, new ResourceTextSearch().Search(request, sources(), CancellationToken.None).Matches.Count,
                "the photographed single-line VBA fragment is searchable");
            foreach (var query in new[] { @"xlXYScatterSmooth, _\r?\n\s+xlXYScatterSmoothNoMarkers",
                @"_\n", @"_\x0a", @"_\u000A", @"_\cJ", "_\r\n", @"_[\r\n]+" })
            {
                request.Query = query;
                var failure = RuntimeThrows<ResourceRequestException>(() =>
                    new ResourceTextSearch().Search(request, sources(), CancellationToken.None));
                AssertEqual("resource_search_multiline_unsupported", failure.ErrorCode,
                    "unsupported newline patterns cannot report a complete zero-match search");
                AssertContains(failure.Message, "core.patch", "the error gives a supported multiline editing route");
            }
            foreach (var query in new[] { @"[^\r\n]+", @"[^\n]+", @"xlXYScatterSmooth,\s+_" })
            {
                request.Query = query;
                AssertTrue(new ResourceTextSearch().Search(request, sources(), CancellationToken.None).Matches.Count > 0,
                    "ordinary line-local character classes and whitespace remain supported");
            }
            body = @"literal \n and \r";
            request.Query = @"\\n";
            AssertEqual(1, new ResourceTextSearch().Search(request, sources(), CancellationToken.None).Matches.Count,
                "an escaped backslash searches literal backslash-n, not a newline");
            request.Query = "a+"; request.Limit = 1; body = "aaa";
            var nonoverlapping = new ResourceTextSearch();
            result = nonoverlapping.Search(request, sources(), CancellationToken.None);
            request.Continuation = result.Continuation;
            result = nonoverlapping.Search(request, sources(), CancellationToken.None);
            AssertEqual(0, result.Matches.Count, "regex continuation resumes after the matched span");
            AssertTrue(result.TotalMatchesExact && result.TotalMatches == 1, "regex quantifier does not duplicate suffixes");
            request.Continuation = null;
            request.Query = "[";
            RuntimeThrows<ResourceRequestException>(() => new ResourceTextSearch().Search(request, sources(), CancellationToken.None));
            request.Query = "needle"; request.Limit = 1;
            body = new string('x', ResourceTextSearch.MaximumLineCharacters + 1) + "\nneedle\nneedle";
            var engine = new ResourceTextSearch();
            result = engine.Search(request, sources(), CancellationToken.None);
            AssertTrue(result.IncompleteReasons.Contains("line_too_long") && result.Continuation != null, "long regex line is explicit incomplete coverage");
            request.Continuation = result.Continuation;
            result = engine.Search(request, sources(), CancellationToken.None);
            request.Continuation = result.Continuation;
            result = engine.Search(request, sources(), CancellationToken.None);
            AssertTrue(!result.ScanComplete && result.IncompleteReasons.Contains("line_too_long"), "later pages cannot hide earlier gaps");
            request.Continuation = null; request.Mode = "literal"; request.Limit = 20;
            body = new string('x', 100000) + "needle";
            AssertEqual(1, new ResourceTextSearch().Search(request, sources(), CancellationToken.None).Matches.Count, "literal search supports long lines");
            request.Mode = "regex"; request.Query = "(a+)+$"; body = new string('a', 16000) + "!";
            result = new ResourceTextSearch().Search(request, sources(), CancellationToken.None);
            AssertTrue(!result.ScanComplete && result.IncompleteReasons.Contains("regex_timeout"), "pathological regex has a bounded failure");
        }

        private static void TextSearchAutomaticPageLimit()
        {
            var autoRequest = new ResourceTextSearchRequest { Scope = "workspace", Query = "needle" };
            var cappedSources = new ResourceSearchSources { ValidateOnReturn = true };
            var revision = "r1";
            for (var i = 0; i <= 400; i++)
            {
                var index = i;
                var target = index.ToString("D4") + ".txt";
                ResourceRef Current() => new ResourceRef("rna://fixture/" + index, index == 0 ? revision : "r1");
                cappedSources.Items.Add(new ResourceSearchSource {
                    Target = target, CurrentReference = token => Current(),
                    Open = token => new ResourceSearchText {
                        Reference = Current(), Reader = new StringReader(index == 400 ? "needle" : "other") }
                });
            }
            var capped = new ResourceTextSearch();
            foreach (var stale in new[] { false, true })
            {
                autoRequest.Next = false;
                var first = capped.SearchModel(autoRequest, cappedSources, CancellationToken.None);
                AssertTrue(!first.ScanComplete && first.Continuation != null && first.Matches.Count == 0 &&
                    first.ExactReferences.Count == 400, "four empty pages retain all pins and stop before file 401");
                capped.RecordResult("run", "first", first);
                autoRequest.Next = true;
                if (stale)
                {
                    revision = "r2";
                    AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() =>
                        capped.SearchModel(autoRequest, cappedSources, CancellationToken.None)).ErrorCode, "next checks the first hidden page");
                    AssertTrue(!capped.OwnsResult("run", "first"), "stale next is discarded");
                }
                else
                {
                    var last = capped.SearchModel(autoRequest, cappedSources, CancellationToken.None);
                    AssertTrue(last.ScanComplete && last.TotalMatchesExact && last.TotalMatches == 1 &&
                        last.Matches.Single().Target == "0400.txt", "explicit next reaches file 401 exactly once");
                }
            }
        }

        private static void TextSearchSchemasAndPresentation()
        {
            var search = new ToolCatalogEntry { Id = "core.search", Policy = ResourceModelSearchSchema.Policy,
                ArgumentSchemaJson = ResourceModelSearchSchema.Create(true, false) };
            AssertTrue(search.Policy.AllowsSequentialBatch && !search.Policy.IndependentLocalRead &&
                search.Policy.EvidenceEligibility == EvidenceEligibility.None, "search keeps its cursor and evidence restrictions");
            var first = V8Call(search.Id, new JObject { ["target"] = "a.txt", ["query"] = "x" });
            var next = V8Call(search.Id, new JObject { ["target"] = "a.txt", ["query"] = "x", ["next"] = true });
            AssertTrue(ParseV8(V8Envelope(V8Call(), first), V8ReadTool(), search).Success, "read and one search");
            AssertEqual(ConversationResponseError.InvalidBatch, ParseV8(V8Envelope(first, next), search).ErrorKind,
                "a batch cannot consume an unseen search cursor");
            var schema = JObject.Parse(ResourceModelSearchSchema.Create(true, true)); string error;
            AssertTrue(ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"query\":\"x\",\"recursive\":true}"), schema, false, out error), "workspace variant");
            AssertTrue(ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"query\":\"x\",\"detail\":\"context\"}"), schema, false, out error), "bounded context search variant");
            AssertTrue(!ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"query\":\"x\",\"detail\":\"unsafe\"}"), schema, false, out error), "unknown detail refused");
            AssertTrue(ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"query\":\"x\",\"next\":true}"), schema, false, out error), "semantic continuation accepted");
            AssertTrue(!ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"query\":\"x\",\"continuation\":{\"afterTarget\":\"x\",\"afterLine\":1,\"afterColumn\":1}}"), schema, false, out error), "model cannot supply internal continuation coordinates");
            AssertTrue(!ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"workspace\",\"target\":\"a\",\"query\":\"x\"}"), schema, false, out error), "target/scope are disjoint");
            AssertTrue(!ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"scope\":\"vba\",\"directory\":\"src\",\"query\":\"x\"}"), schema, false, out error), "wrong provider selectors refused");
            AssertTrue(ToolSchemaSupport.ValidateArguments(JObject.Parse("{\"type\":\"office\",\"target\":\"Module1\",\"query\":\"x\"}"), schema, false, out error), "bound Office target variant");
            var strict = ToolSchemaSupport.ForStructuredOutput(schema, keepDescriptions: true);
            var strictArgs = new JObject { ["scope"] = "workspace", ["query"] = "needle" };
            foreach (var field in ((JObject)schema["anyOf"][1]["properties"]).Properties())
                if (strictArgs[field.Name] == null) strictArgs[field.Name] = JValue.CreateNull();
            AssertTrue(ToolSchemaSupport.ValidateArguments(strictArgs, strict, false, out error), "strict schema accepts complete nullable optional fields: " + error);
            var parsed = ResourceModelSearchSchema.Parse(strictArgs.ToObject<Dictionary<string, object>>());
            AssertEqual("literal", parsed.Mode, "strict null optional mode keeps runtime default");
            AssertEqual(20, parsed.Limit, "strict null optional limit keeps runtime default");
            AssertEqual("compact", parsed.Detail, "strict null optional detail keeps compact default");
            var projected = ModelResultProjection.ProjectResourceData("core.search", JObject.Parse(
                "{\"scope\":\"workspace\",\"query\":\"x\",\"scanComplete\":false,\"matchesComplete\":false,\"sourceComplete\":true,\"revision\":\"secret\",\"matches\":[{\"target\":\"a.js\",\"startLine\":3,\"startColumn\":2,\"snippet\":\"x\",\"uri\":\"rna://secret\"}],\"continuation\":{\"afterTarget\":\"a.js\",\"afterLine\":3,\"afterColumn\":2,\"revision\":\"secret\"}}"));
            AssertTrue(!projected.ToString().Contains("secret") && (int)projected["matches"][0]["startLine"] == 3, "closed projection keeps coordinates and strips authority");
            AssertTrue(projected.Value<bool>("complete") == false && projected["scanComplete"] == null &&
                projected["matchesComplete"] == null && projected["sourceComplete"] == null,
                "model sees one conservative completeness verdict, not repeated runtime flags");
            AssertTrue(projected.Value<bool>("nextExpired") && projected["next"] == null,
                "a saved cursor without a live owner is never advertised as usable");
            var savedSearch = ContinuityResult("saved-search", "core.search", ToolResult.Ok(
                "Search is incomplete; continue.", "{\"matches\":[],\"scanComplete\":false,\"sourceComplete\":true," +
                "\"matchesComplete\":false,\"totalMatchesExact\":false,\"totalMatches\":7," +
                "\"incompleteReasons\":[\"page_limit\"],\"continuation\":{\"afterTarget\":\"a.js\",\"afterLine\":3,\"afterColumn\":2}}"), "user");
            savedSearch.RunId = "run-old";
            var authority = new ModelAuthoritySnapshot(new ResourceAuthoritySnapshotSet(new ResourceAuthoritySnapshot[0]),
                "pack", new SkillCatalogSnapshot(null), null, 1);
            var restarted = new ModelContextCompiler().Compile(authority, new ChatMessage[0],
                new[] { savedSearch, new ChatMessage { Role = "user", Content = "Continue after restart.", RunId = "run-new" } },
                null, new ToolCatalogEntry[0], new AppSettings { ToolResultRole = "user" }, 20000);
            var restartedResult = restarted.Messages.Single(message => message.Id == savedSearch.Id);
            ToolResultWireReadResult restartedWire; string restartedError;
            AssertTrue(ToolResultHistoryReader.TryRead(restartedResult, out restartedWire, out restartedError),
                "historical search remains a readable Tool Result");
            AssertTrue(!restartedWire.Result.DataJson.Contains("\"next\":true") &&
                restartedWire.Result.DataJson.Contains("\"nextExpired\":true"),
                "a new run receives no promise for a dead handler cursor");
            var owner = new ResourceTextSearch();
            var query = new ResourceTextSearchRequest { Target = "a.js", Query = "hit", Limit = 1 };
            var inputs = new ResourceSearchSources();
            inputs.Items.Add(new ResourceSearchSource { Target = "a.js", Open = token => new ResourceSearchText {
                Reference = new ResourceRef("rna://test/file", "r1"), Reader = new System.IO.StringReader("hit one\nhit two") } });
            var page = owner.SearchModel(query, inputs, CancellationToken.None);
            owner.RecordResult(savedSearch.RunId, savedSearch.ToolCallId, page);
            var sameRun = new ModelContextCompiler(ownsSearch: owner.OwnsResult).Compile(authority, new ChatMessage[0],
                new[] { savedSearch, new ChatMessage { Role = "user", Content = "Continue this run.", RunId = "run-old" } },
                null, new ToolCatalogEntry[0], new AppSettings { ToolResultRole = "user" }, 20000);
            var sameRunResult = sameRun.Messages.Single(message => message.Id == savedSearch.Id);
            ToolResultWireReadResult sameRunWire; string sameRunError;
            AssertTrue(ToolResultHistoryReader.TryRead(sameRunResult, out sameRunWire, out sameRunError) &&
                sameRunWire.Result.DataJson.Contains("\"next\":true"),
                "the latest search in the owning run keeps its live continuation");
            var actualSearch = ContinuityResult(savedSearch.ToolCallId, "core.search",
                ToolResult.Ok("Search has more results.", JsonConvert.SerializeObject(page)), "user");
            actualSearch.RunId = savedSearch.RunId;
            var rejectedRequest = new ResourceTextSearchRequest { Target = "a.js", Query = "" };
            var rejected = RuntimeThrows<ResourceRequestException>(() =>
                owner.SearchModel(rejectedRequest, inputs, CancellationToken.None));
            var failedSearch = ContinuityResult("rejected-search", "core.search",
                ToolResult.Error(rejected.Message, JsonConvert.SerializeObject(new { code = rejected.ErrorCode })), "user");
            failedSearch.RunId = savedSearch.RunId;
            AssertTrue(owner.OwnsResult(savedSearch.RunId, savedSearch.ToolCallId),
                "a refused search does not replace the live cursor");
            var afterRejected = new ModelContextCompiler(ownsSearch: owner.OwnsResult).Compile(authority, new ChatMessage[0],
                new[] { new ChatMessage { Role = "user", Content = "Search then continue.", RunId = savedSearch.RunId },
                    actualSearch, failedSearch }, null, new ToolCatalogEntry[0], new AppSettings { ToolResultRole = "user" }, 20000);
            ToolResultWireReadResult stillLiveWire; string stillLiveError;
            var earlier = afterRejected.Messages.Single(message => message.Id == actualSearch.Id);
            AssertTrue(ToolResultHistoryReader.TryRead(earlier, out stillLiveWire, out stillLiveError),
                "the earlier search is still delivered after a rejected call");
            AssertTrue(stillLiveWire.Result.DataJson.Contains("\"next\":true"),
                "projection must not expire a retained cursor: " + stillLiveWire.Result.DataJson);
            var tracker = new AgentProgressTracker();
            var args = new Dictionary<string, object> { ["target"] = "a.js", ["query"] = "hit", ["limit"] = 1, ["next"] = true };
            var nextCall = new ToolCall("next-id", "core.search", JsonConvert.SerializeObject(args));
            tracker.Observe(nextCall, new ToolExecutionProgress(ToolExecutionOutcome.Error,
                new ToolRecoveryContract(ToolFailureKind.RejectedNoEffect, ToolRetryPolicy.FreshContinuation)), "stale", null, null);
            var policy = new ToolPolicySnapshot("core.search", "r1", false);
            string reason, feedback; int delay;
            AssertTrue(!tracker.CanDispatch(nextCall, out reason, out feedback, out delay, policy), "missing owner blocks next");
            AssertTrue(!new ResourceTextSearch().OwnsResult(savedSearch.RunId, savedSearch.ToolCallId), "replacement owner expires same-run state");
            policy.HasLiveContinuation = owner.CanContinue(args);
            AssertTrue(tracker.CanDispatch(nextCall, out reason, out feedback, out delay, policy), "matching fresh search releases only its next call");
            query.Next = true;
            AssertEqual(2, owner.SearchModel(query, inputs, CancellationToken.None).Matches.Single().StartLine.Value, "admitted next returns the second line");
            var incompleteSummary = ToolResultSummaryProjection.Summarize("core.search", JObject.Parse(
                "{\"matches\":[],\"scanComplete\":false,\"sourceComplete\":true,\"matchesComplete\":false,\"totalMatchesExact\":false,\"incompleteReasons\":[\"page_limit\"]}").ToString());
            AssertTrue(incompleteSummary.Complete == false && incompleteSummary.Partial,
                "incomplete search summary cannot look like a fully searched absence");
            var partialModel = ModelResultProjection.ProjectResourceData("core.search", JObject.Parse(
                "{\"matches\":[],\"scanComplete\":false,\"sourceComplete\":true,\"matchesComplete\":false,\"totalMatchesExact\":false,\"totalMatches\":7,\"incompleteReasons\":[\"page_limit\"],\"continuation\":{\"afterTarget\":\"a.js\",\"afterLine\":3,\"afterColumn\":2}}"), true);
            AssertTrue(partialModel.Value<bool>("complete") == false && (int)partialModel["matchesSeen"] == 7 &&
                partialModel["totalMatches"] == null && partialModel["continuation"] == null && partialModel.Value<bool>("next"),
                "partial totals are an observed lower bound and cursor identity stays internal");
            var longBefore = new string('a', 239) + "😀";
            var contextData = new ResourceTextSearch().Search(new ResourceTextSearchRequest {
                Target = "code.cs", Query = "needle", Detail = "context" }, new ResourceSearchSources {
                    Items = new List<ResourceSearchSource> { new ResourceSearchSource {
                        Target = "code.cs", Open = token => new ResourceSearchText {
                            Reference = new ResourceRef("rna://fixture/code", "r1"),
                            Reader = new StringReader("far\n" + longBefore + "\nprev\nneedle\nnext1\nnext2\nnext3\n") } } } }, CancellationToken.None);
            AssertTrue(contextData.ScanComplete && contextData.Matches.Count == 1,
                "context mode keeps ordinary search completeness");
            AssertEqual(2, contextData.Matches[0].Before.Count, "context is bounded to two preceding lines");
            AssertTrue(contextData.Matches[0].Before[0].EndsWith("…") && !contextData.Matches[0].Before[0].Contains("😀"),
                "context truncation preserves a Unicode scalar and marks the cut");
            AssertEqual("prev", contextData.Matches[0].Before[1], "context keeps the nearest preceding line");
            AssertEqual(2, contextData.Matches[0].After.Count, "context is bounded to two following lines");
            AssertEqual("next1", contextData.Matches[0].After[0], "context keeps the nearest following line");
            AssertEqual("next2", contextData.Matches[0].After[1], "context stops before a third following line");
            var contextModel = ModelResultProjection.ProjectResourceData("core.search", JObject.FromObject(contextData));
            AssertEqual("next1", (string)contextModel["matches"][0]["after"][0], "model projection keeps bounded context");
            AssertTrue(!contextModel.ToString().Contains("rna://"), "context projection does not leak exact references");
            AssertTrue(contextModel.Value<bool>("complete") && contextModel["totalMatches"] != null,
                "completed search reports trustworthy totalMatches");
            var bodyOpens = 0; var revisionChecks = 0;
            var sources = new ResourceSearchSources {
                Items = Enumerable.Range(0, 250).Select(index => new ResourceSearchSource {
                    Target = index.ToString("D4") + ".txt",
                    CurrentReference = token => { revisionChecks++; return new ResourceRef("rna://fixture/" + index, "r1"); },
                    Open = token => { bodyOpens++; return new ResourceSearchText {
                        Reference = new ResourceRef("rna://fixture/" + index, "r1"),
                        Reader = new StringReader(index == 249 ? "needle" : "unrelated") }; }
                }).ToList()
            };
            var autoRequest = new ResourceTextSearchRequest { Scope = "workspace", Query = "needle" };
            var autoPage = new ResourceTextSearch().SearchModel(autoRequest, sources, CancellationToken.None);
            AssertEqual("0249.txt", autoPage.Matches.Single().Target, "runtime skips empty search pages");
            AssertTrue(bodyOpens == 250 && revisionChecks == 250, "each pin is checked once before returning hidden pages");
            sources.Items[0].CurrentReference = token => new ResourceRef("rna://fixture/0", "r3");
            AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() =>
                new ResourceTextSearch().SearchModel(autoRequest, sources, CancellationToken.None)).ErrorCode,
                "a new revision of the same bytes on a hidden page invalidates the total");
            AssertTrue(autoPage.ScanComplete && autoPage.SourceComplete && autoPage.Continuation == null,
                "runtime completed sparse search without additional model turns");
            AssertEqual(250, autoPage.ExactReferences.Count, "hidden pages preserve exact canonical source references");
            AssertTrue(autoRequest.Continuation == null, "internal search paging does not change model request");
            var cursorSources = new ResourceSearchSources { Items = new List<ResourceSearchSource> {
                new ResourceSearchSource { Target = "cursor.xyz", Open = token => new ResourceSearchText {
                    Reference = new ResourceRef("rna://fixture/cursor", "r1"),
                    Reader = new StringReader("needle\nneedle\n") } } } };
            var cursorEngine = new ResourceTextSearch();
            var cursorRequest = new ResourceTextSearchRequest { Target = "cursor.xyz", Query = "needle", Limit = 1 };
            var cursorFirst = cursorEngine.SearchModel(cursorRequest, cursorSources, CancellationToken.None);
            AssertTrue(cursorFirst.Continuation != null && cursorFirst.Matches.Single().StartLine == 1,
                "first page retains an internal exact cursor");
            var publicFirst = ModelResultProjection.ProjectResourceData("core.search", JObject.FromObject(cursorFirst), true);
            AssertTrue(publicFirst["continuation"] == null && publicFirst.Value<bool>("next"),
                "model sees next intent, never cursor coordinates");
            cursorRequest.Next = true;
            var cursorSecond = cursorEngine.SearchModel(cursorRequest, cursorSources, CancellationToken.None);
            AssertEqual(2, cursorSecond.Matches.Single().StartLine.Value, "next resumes the matching second line");
            AssertTrue(cursorRequest.Continuation == null, "runtime never mutates the caller cursor");
            cursorRequest.Query = "different";
            AssertEqual("resource_search_stale", RuntimeThrows<ResourceRequestException>(() =>
                cursorEngine.SearchModel(cursorRequest, cursorSources, CancellationToken.None)).ErrorCode,
                "next cannot resume after a changed query");
            var blocks = new List<ToolResultBlockDto>(); ToolResultPresentationService.AppendContent(blocks, projected.ToString());
            var list = blocks.OfType<ToolListBlockDto>().Single();
            AssertTrue(!list.Complete && list.Items.Single().Detail.Contains("3"), "typed preview shows coordinates and incomplete coverage");
            foreach (var tool in VbaToolCatalog.GetTools().Where(x => x.Id != VbaToolCatalog.RunMacro))
                AssertTrue(ToolDisplayCatalog.Resolve(tool).TargetArguments.Contains("moduleName"), "actual VBA ID has module caption: " + tool.Id);
        }

        private static void TextSearchOfficeParity()
        {
            WithTempExecutor(FakeOfficeAdapter.ForHost("Excel"), (executor, adapter) => {
                adapter.SetVbaModule("SearchOne", "Sub Alpha()\r\n  Call Beta\r\nEnd Sub", "StdModule");
                adapter.SetVbaModule("SearchTwo", "Sub Beta()\nEnd Sub", "StdModule");
                var session = NewSession(adapter);
                var request = new ResourceTextSearchRequest { Scope = "vba", Query = @"Sub (Alpha|Beta)", Mode = "regex" };
                var page = executor.ResourceGateway.SearchText(session, request, new ResourceTextSearch(), CancellationToken.None);
                AssertEqual(2, page.Matches.Count, "VBA project regex finds both definitions");
                AssertTrue(page.ScanComplete && page.Matches.All(x => x.StartLine == 1) && page.ExactReferences.All(x => x.IsExact), "Office coordinates and exact runtime refs");
                var tools = executor.GetControllerTools().Where(x => x.Id == ResourceToolCatalog.SearchToolId).ToArray();
                var runtime = executor.CreateNativeRuntime(session, tools, new AppSettings(), ChatModes.Agent, false, manualRun: true);
                var call = new ToolCall("search-vba", ResourceToolCatalog.SearchToolId, "{\"scope\":\"vba\",\"query\":\"Call Beta\"}");
                var record = ExecuteNative(runtime, call, runtime.Describe(call));
                AssertEqual(ToolExecutionOutcome.Ok, record.Outcome, "native ToolRuntime admits new scoped contract");
                AssertEqual(1, JObject.Parse(record.Result.DataJson)["matches"].Count(), "native result retained");
                var catalog = executor.GetControllerTools().ToList();
                var workspace = CreateHtmlToolWorkspace(executor, session);
                var published = executor.ExecuteManual(Command(ResourceMutationToolCatalog.Write,
                    "target", "HTML file: index.html in " + workspace, "content", "<main>needleHtml</main>"),
                    catalog, new AppSettings { AutoConfirmToolActions = true }, false, true, session);
                AssertTrue(published.Success, "publish HTML fixture: " + published.Message);
                var html = executor.ResourceGateway.SearchText(session, new ResourceTextSearchRequest { Scope = "html", Query = "needleHtml", Mode = "regex" },
                    new ResourceTextSearch(), CancellationToken.None);
                AssertTrue(html.ScanComplete && html.Matches.Count >= 1 && html.Matches.All(x => x.StartLine.HasValue), "HTML scope uses the same matcher and coordinates");
            });
            var missing = new ResourceGatewayService(new IResourceProvider[] { new ChatArtifactResourceProvider() }).SearchText(new ChatSession(),
                new ResourceTextSearchRequest { Scope = "vba", Query = "anything" }, new ResourceTextSearch(), CancellationToken.None);
            AssertTrue(!missing.ScanComplete && missing.UnavailableScopes.Contains("vba"), "missing provider never proves an empty project");
        }

        // Reproducible tool-only experiment. This does not measure model task success.
        private static void TextSearchMixedProjectExperiment()
        {
            var files = Enumerable.Range(0, 500).ToDictionary(i => "noise/" + i.ToString("D4") + ".txt",
                i => new string('x', 1024), StringComparer.Ordinal);
            files.Add("src/report.unknown", "fn BuildReport(value) { return value; }");
            files.Add("src/billing.py", "total -= amount # rare_bug_marker");
            files.Add("web/bridge.js", "onClick = () => BuildReport(window.chrome.webview.postMessage(data));");
            files.Add("src/Bridge.cs", "void HandleMessage(string data) { RunVba(data); }");
            files.Add("vba/Bridge.bas", "Sub RunVba()\nApplication.Run macroName\nEnd Sub");
            foreach (var task in new[] {
                Tuple.Create("named-definition", "fn BuildReport", 1),
                Tuple.Create("behavioral-defect", "total -= amount", 1),
                Tuple.Create("signature-call-sites", @"BuildReport\(", 2),
                Tuple.Create("cross-language-candidates", @"postMessage|HandleMessage|Application\.Run", 3),
                Tuple.Create("dynamic-event-candidates", @"onClick|Application\.Run", 2),
                Tuple.Create("sparse-defect", "rare_bug_marker", 1) })
            {
                var opens = 0;
                var sources = new ResourceSearchSources { Items = files.Select(pair => new ResourceSearchSource {
                    Target = pair.Key, Open = token => { opens++; return new ResourceSearchText {
                        Reader = new StringReader(pair.Value), Reference = new ResourceRef("rna://fixture/" + pair.Key, "r1") }; }
                }).ToList() };
                var request = new ResourceTextSearchRequest { Scope = "workspace", Recursive = true, Query = task.Item2, Mode = "regex" };
                var engine = new ResourceTextSearch();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var calls = 0; var delivered = 0; var hits = new List<ResourceWithinSearchItem>();
                ResourceWithinSearchPage result;
                do
                {
                    result = engine.Search(request, sources, CancellationToken.None); calls++;
                    delivered += System.Text.Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(result));
                    hits.AddRange(result.Matches); request.Continuation = result.Continuation;
                    AssertTrue(calls <= 10, "bounded progress through sparse mixed project");
                } while (request.Continuation != null);
                AssertEqual(task.Item3, hits.Count, task.Item1 + " expected candidates");
                AssertTrue(result.ScanComplete && result.TotalMatchesExact && result.TotalMatches == hits.Count,
                    "final total is cumulative and exact only after complete traversal");
                Console.WriteLine("METRIC text-search task=" + task.Item1 + " calls=" + calls + " sourceOpens=" + opens +
                    " deliveredBytes=" + delivered + " sourceCharacters=" + files.Values.Sum(x => x.Length) +
                    " elapsedMs=" + clock.ElapsedMilliseconds + " hits=" + hits.Count);
            }
        }
    }
}
