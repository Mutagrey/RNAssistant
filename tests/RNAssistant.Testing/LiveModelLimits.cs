using System;
using RNAssistant.Core.Llm;

namespace RNAssistant.Harness
{
    internal sealed class LiveModelLimits
    {
        public int Context { get; }
        public int Output { get; }

        public LiveModelLimits(string model)
        {
            var deepSeek = string.Equals(model, "deepseek-v4.1-flash:cloud", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(model, "deepseek-v4.1-flash", StringComparison.OrdinalIgnoreCase);
            Context = Limit("RNA_CONTEXT_TOKENS", deepSeek ? 262144 : 32768, 4096, 1048576);
            var maximum = Context - ModelContextBudget.SafetyReserveTokens(Context) - ModelContextBudget.MinimumInputTokens;
            Output = Limit("RNA_MAX_OUTPUT_TOKENS", deepSeek ? Math.Min(32768, Context / 8) : 4096, 1, maximum);
        }

        private static int Limit(string name, int fallback, int minimum, int maximum)
        {
            var text = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(text)) return Math.Min(fallback, maximum);
            if (!int.TryParse(text, out var value) || value < minimum || value > maximum)
                throw new ArgumentException(name + " must be in " + minimum + ".." + maximum + ".");
            return value;
        }
    }
}
