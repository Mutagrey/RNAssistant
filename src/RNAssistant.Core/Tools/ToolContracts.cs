using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RNAssistant.Core.Tools
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum EvidenceEligibility { None, Eligible }
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ToolExposure { Direct, Skill }
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ToolEffect { Read, Write, External, Unclassified }
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ToolVerification { None, Tool, ObservedInput }
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ToolExecutionClass { ReadOnly, ManagedMutation, OpaqueAction }

    public sealed class ToolDescriptor
    {
        public string Id { get; private set; }
        public string Description { get; private set; }
        public string ParametersJson { get; private set; }
        public ToolExposure Exposure { get; private set; }
        public string ContractVersion { get; private set; }

        public ToolDescriptor(string id, string description, string parametersJson,
            ToolExposure exposure = ToolExposure.Direct, string contractVersion = "1")
        {
            if (string.IsNullOrWhiteSpace(id) || id.Any(char.IsWhiteSpace))
                throw new ArgumentException("An exact tool id is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(parametersJson))
                throw new ArgumentException("An argument schema is required.", nameof(parametersJson));
            Id = id;
            Description = description ?? string.Empty;
            ParametersJson = parametersJson;
            Exposure = exposure;
            ContractVersion = contractVersion;
        }
    }

    // Local execution authority, never model-authored schema metadata.
    public sealed class ToolPolicy
    {
        [JsonProperty(Required = Required.Always)]
        public ToolEffect Effect { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public ToolVerification Verification { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public bool RequiresConfirmation { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public bool IndependentLocalRead { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Populate)]
        public bool IndependentAgentMessage { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
        public bool AllowSequentialBatch { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public IReadOnlyList<string> AllowedModes { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public int RiskLevel { get; private set; }
        [JsonProperty(Required = Required.Always)]
        public ToolExecutionClass ExecutionClass { get; private set; }
        public bool ExecutesCode { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ManualVerificationAfterUnknown { get; private set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Populate)]
        public EvidenceEligibility EvidenceEligibility { get; private set; }
        [JsonIgnore]
        public bool MayHaveSideEffects { get { return Effect != ToolEffect.Read; } }
        [JsonIgnore]
        public bool AllowsSequentialBatch { get { return !ExecutesCode &&
            (IndependentLocalRead || AllowSequentialBatch || ExecutionClass == ToolExecutionClass.ManagedMutation); } }

        [JsonConstructor]
        public ToolPolicy(ToolEffect effect, ToolVerification verification, bool requiresConfirmation,
            bool independentLocalRead, IEnumerable<string> allowedModes, int riskLevel = 0, bool executesCode = false,
            EvidenceEligibility evidenceEligibility = EvidenceEligibility.Eligible, bool independentAgentMessage = false,
            bool allowSequentialBatch = false, bool manualVerificationAfterUnknown = false)
        {
            if (!Enum.IsDefined(typeof(ToolEffect), effect)) throw new ArgumentOutOfRangeException(nameof(effect));
            if (!Enum.IsDefined(typeof(ToolVerification), verification)) throw new ArgumentOutOfRangeException(nameof(verification));
            if (riskLevel < 0) throw new ArgumentOutOfRangeException(nameof(riskLevel));
            if (independentLocalRead && (effect != ToolEffect.Read || requiresConfirmation))
                throw new ArgumentException("Only an unconfirmed read can be an independent local read.");
            if (verification == ToolVerification.ObservedInput && (effect != ToolEffect.Write || executesCode))
                throw new ArgumentException("Observed input requires a managed local write without code execution.");
            if (allowSequentialBatch && (executesCode || Classify(effect, verification) == ToolExecutionClass.OpaqueAction ||
                effect == ToolEffect.Read && requiresConfirmation))
                throw new ArgumentException("Sequential batches require local reads or verified managed mutations.");
            if (independentAgentMessage && (effect != ToolEffect.Write || verification != ToolVerification.Tool ||
                requiresConfirmation || executesCode))
                throw new ArgumentException("An independent agent message requires a verified local write without confirmation or code execution.");
            var modes = (allowedModes ?? throw new ArgumentNullException(nameof(allowedModes))).ToArray();
            if (modes.Length == 0 || modes.Any(mode => mode != "agent" && mode != "plan" && mode != "chat"))
                throw new ArgumentException("Explicit supported conversation modes are required.", nameof(allowedModes));
            if (!Enum.IsDefined(typeof(EvidenceEligibility), evidenceEligibility)) throw new ArgumentOutOfRangeException(nameof(evidenceEligibility));
            if (manualVerificationAfterUnknown && effect == ToolEffect.Read) throw new ArgumentException("Manual verification requires a mutation.");
            ManualVerificationAfterUnknown = manualVerificationAfterUnknown;
            EvidenceEligibility = evidenceEligibility;
            Effect = effect;
            Verification = verification;
            RequiresConfirmation = requiresConfirmation;
            IndependentLocalRead = independentLocalRead;
            IndependentAgentMessage = independentAgentMessage;
            AllowSequentialBatch = allowSequentialBatch;
            AllowedModes = Array.AsReadOnly(modes.Distinct(StringComparer.Ordinal).OrderBy(mode => mode, StringComparer.Ordinal).ToArray());
            RiskLevel = riskLevel;
            ExecutesCode = executesCode;
            ExecutionClass = Classify(effect, verification);
        }

        private static ToolExecutionClass Classify(ToolEffect effect, ToolVerification verification)
        {
            if (effect == ToolEffect.Read) return ToolExecutionClass.ReadOnly;
            if (effect == ToolEffect.Write && verification != ToolVerification.None)
                return ToolExecutionClass.ManagedMutation;
            return ToolExecutionClass.OpaqueAction;
        }

        public bool Matches(ToolPolicy other)
        {
            return other != null && Effect == other.Effect && Verification == other.Verification &&
                RequiresConfirmation == other.RequiresConfirmation && IndependentLocalRead == other.IndependentLocalRead &&
                IndependentAgentMessage == other.IndependentAgentMessage && AllowSequentialBatch == other.AllowSequentialBatch &&
                ManualVerificationAfterUnknown == other.ManualVerificationAfterUnknown && EvidenceEligibility == other.EvidenceEligibility && RiskLevel == other.RiskLevel && ExecutesCode == other.ExecutesCode && ExecutionClass == other.ExecutionClass &&
                AllowedModes.SequenceEqual(other.AllowedModes, StringComparer.Ordinal);
        }
    }

    public sealed class ToolBinding
    {
        public string HandlerId { get; private set; }
        public string EntryPoint { get; private set; }
        public string Scope { get; private set; }
        public string Host { get; private set; }

        public ToolBinding(string handlerId, string entryPoint = null, string scope = null, string host = null)
        {
            if (string.IsNullOrWhiteSpace(handlerId)) throw new ArgumentException("Handler identity is required.", nameof(handlerId));
            HandlerId = handlerId;
            EntryPoint = entryPoint;
            Scope = scope;
            Host = host;
        }

        public bool Matches(ToolBinding other)
        {
            return other != null &&
                string.Equals(HandlerId, other.HandlerId, StringComparison.Ordinal) &&
                string.Equals(EntryPoint, other.EntryPoint, StringComparison.Ordinal) &&
                string.Equals(Scope, other.Scope, StringComparison.Ordinal) &&
                string.Equals(Host, other.Host, StringComparison.Ordinal);
        }
    }

    // Opaque package data remains separate from the descriptor and runtime state.
    public sealed class ToolPackageMetadata
    {
        public string Version { get; private set; }
        public string StoragePath { get; private set; }
        public string Source { get; private set; }
        public string ComponentsJson { get; private set; }
        public string InstallationStatus { get; private set; }
        public string Readme { get; private set; }

        public ToolPackageMetadata(string version = null, string storagePath = null, string source = null,
            string componentsJson = null, string installationStatus = null,
            string readme = null)
        {
            Version = version;
            StoragePath = storagePath;
            Source = source;
            ComponentsJson = componentsJson;
            InstallationStatus = installationStatus;
            Readme = readme;
        }
    }

    public sealed class ToolRegistration
    {
        public ToolDescriptor Descriptor { get; private set; }
        public ToolPolicy Policy { get; private set; }
        public ToolBinding Binding { get; private set; }
        public string Revision { get; private set; }
        public ToolPackageMetadata PackageMetadata { get; private set; }

        public ToolRegistration(ToolDescriptor descriptor, ToolPolicy policy, ToolBinding binding,
            string revision, ToolPackageMetadata packageMetadata = null)
        {
            Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            Binding = binding ?? throw new ArgumentNullException(nameof(binding));
            if (string.IsNullOrWhiteSpace(revision)) throw new ArgumentException("A captured contract revision is required.", nameof(revision));
            Revision = revision;
            PackageMetadata = packageMetadata;
        }
    }
}
