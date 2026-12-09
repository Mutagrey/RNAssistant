using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using RNAssistant.Core.Models;

namespace RNAssistant.Core.Services
{
    // Disposable exact search receipt, scoped to the current runtime. Restart requires a new search.
    // It authorizes only the identical replacement query, never a whole-source overwrite.
    public sealed class ResourceSearchObservation
    {
        public const string RequiredCode = "replacement_search_required";
        private string _target, _query, _mode, _step;
        private bool _matchCase;
        private int _count;
        private ResourceRef _reference;
        private string _unavailable = "No completed target search is retained in this runtime.";
        public void Record(ResourceTextSearchRequest request, ResourceWithinSearchPage page, string step = null)
        {
            _reference = null;
            _unavailable = string.IsNullOrWhiteSpace(request.Target)
                ? "The last search used a scope; replacement requires a search of one exact target."
                : "The last target search was incomplete; follow its continuation or narrow the target.";
            if (string.IsNullOrWhiteSpace(request.Target) || !page.ScanComplete || !page.SourceComplete ||
                !page.TotalMatchesExact || page.ExactReferences.Count != 1) return;
            _target = request.Target; _query = request.Query; _mode = request.Mode; _matchCase = request.MatchCase;
            _count = page.TotalMatches; _reference = page.ExactReferences.Single().Copy(); _step = step;
        }
        public ResourceRef Require(string target, string query, string mode, bool matchCase, int count, string step = null)
        {
            var mismatch = Mismatch(target, query, mode, matchCase);
            if (mismatch != null) throw SearchRequired(mismatch);
            if (_count != count)
                throw new ResourceRequestException("expectedMatches differs from the last completed search totalMatches=" +
                    _count + ". Check the count before requesting replacement.", RequiredCode, false);
            if (_step != null && _step == step)
                throw new ResourceRequestException("Wait for this search result and request replacement in the next model response.",
                    RequiredCode, false);
            return _reference.Copy();
        }

        // This only reopens a rejected call. Require still checks the step and
        // the mutation owner checks the pinned source before preparing a write.
        public bool MatchesReplacement(JObject arguments)
        {
            return _reference != null && JToken.DeepEquals(arguments["expectedMatches"], new JValue(_count)) &&
                arguments["target"]?.Type == JTokenType.String && arguments["query"]?.Type == JTokenType.String &&
                (arguments["mode"] == null || arguments["mode"].Type == JTokenType.String) &&
                (arguments["matchCase"] == null || arguments["matchCase"].Type == JTokenType.Boolean) &&
                Mismatch((string)arguments["target"], (string)arguments["query"], (string)arguments["mode"],
                    (bool?)arguments["matchCase"] ?? false) == null;
        }

        public void InvalidateTarget(string target)
        {
            if (_reference != null && _target == target) SourceChanged();
        }

        public ResourceRequestException SourceChanged()
        {
            _reference = null;
            _unavailable = "Source changed after search.";
            return SearchRequired(_unavailable);
        }

        private static ResourceRequestException SearchRequired(string reason)
        {
            return new ResourceRequestException(reason + " Complete core.search on this target with identical query/mode/matchCase, then use its exact totalMatches in the next response.",
                RequiredCode, false);
        }

        private string Mismatch(string target, string query, string mode, bool matchCase)
        {
            return _reference == null ? _unavailable :
                _target != target ? "target differs from the last completed search." :
                _query != query ? "query differs from the last completed search." :
                _mode != (mode ?? "literal") ? "mode differs from the last completed search (" + _mode + ")." :
                _matchCase != matchCase ? "matchCase differs from the last completed search (" + _matchCase.ToString().ToLowerInvariant() + ")." : null;
        }
    }
}
