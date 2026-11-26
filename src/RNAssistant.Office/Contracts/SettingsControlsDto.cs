using System.Collections.Generic;
using RNAssistant.Core.Models;

namespace RNAssistant.Office.Contracts
{
    // Bridge controls only. Prompt bodies belong to the exact resource transport.
    public sealed class SettingsControlsDto
    {
        public string BaseUrl { get; set; }
        public string ModelsConfigUrl { get; set; }
        public string Model { get; set; }
        public int AgentPromptSchemaVersion { get; set; }
        public string SystemPromptRole { get; set; }
        public string AgentResponseMode { get; set; }
        public string ProtocolMigrationNotice { get; set; }
        public string ReasoningRequestMode { get; set; }
        public string ReasoningCustomJson { get; set; }
        public int MaxTokens { get; set; }
        public int RequestTimeoutSeconds { get; set; }
        public double Temperature { get; set; }
        public double TopP { get; set; }
        public int ContextWindowOverrideTokens { get; set; }
        public double TokenEstimateMultiplier { get; set; }
        public bool AutoCalibrateTokenEstimate { get; set; }
        public bool StreamResponses { get; set; }
        public bool AutoConfirmToolActions { get; set; }
        public bool EnableAgentJavaScript { get; set; }
        public bool SmartChatTitles { get; set; }
        public bool? ChatFollowUpSuggestions { get; set; }
        public int MaxAgentIterations { get; set; }
        public int MaxCollaborationAgents { get; set; } = AppSettings.DefaultMaxCollaborationAgents;
        public int MaxConcurrentAgentSteps { get; set; } = AppSettings.DefaultMaxConcurrentAgentSteps;
        public int MaxAgentFormatRetries { get; set; }
        public int MaxConsecutiveReflections { get; set; } = AppSettings.DefaultMaxConsecutiveReflections;
        public int MaxAgentToolSteps { get; set; }
        public bool AutoCompressContext { get; set; }
        public bool DebugModelTraffic { get; set; }
        public bool PersistModelTraffic { get; set; }
        public string HistoryIntegrityMode { get; set; }
        public string HistoryEncryptionMode { get; set; }
        public string HistoryKeySource { get; set; }
        public bool ScreenCaptureProtectionEnabled { get; set; }
        public double UiFontScale { get; set; }
        public string UiTheme { get; set; }
        public string UiAccent { get; set; }
        public InputDelivery RunningMessageDelivery { get; set; }
        public int DesktopWindowWidth { get; set; }
        public Dictionary<string, string> CustomHeaders { get; set; }
        public Dictionary<string, bool?> ModelImageSupportOverrides { get; set; }
        public Dictionary<string, bool?> ModelAudioSupportOverrides { get; set; }
        public Dictionary<string, ModelCapabilitySettings> ModelCapabilities { get; set; }
        public List<string> AttachmentModelPriority { get; set; }
        public int AttachmentHelperMaxTokens { get; set; }
        public int AttachmentEvidenceMaxTokens { get; set; }
        public Dictionary<string, TokenEstimateCalibrationSettings> TokenEstimateCalibrations { get; set; }

        public static SettingsControlsDto From(AppSettings settings)
        {
            return new SettingsControlsDto
            {
                BaseUrl = settings.BaseUrl,
                ModelsConfigUrl = settings.ModelsConfigUrl,
                Model = settings.Model,
                AgentPromptSchemaVersion = settings.AgentPromptSchemaVersion,
                SystemPromptRole = settings.SystemPromptRole,
                AgentResponseMode = settings.AgentResponseMode,
                ProtocolMigrationNotice = settings.ProtocolMigrationNotice,
                ReasoningRequestMode = settings.ReasoningRequestMode,
                ReasoningCustomJson = settings.ReasoningCustomJson,
                MaxTokens = settings.MaxTokens,
                RequestTimeoutSeconds = settings.RequestTimeoutSeconds,
                Temperature = settings.Temperature,
                TopP = settings.TopP,
                ContextWindowOverrideTokens = settings.ContextWindowOverrideTokens,
                TokenEstimateMultiplier = settings.TokenEstimateMultiplier,
                AutoCalibrateTokenEstimate = settings.AutoCalibrateTokenEstimate,
                StreamResponses = settings.StreamResponses,
                AutoConfirmToolActions = settings.AutoConfirmToolActions,
                EnableAgentJavaScript = settings.EnableAgentJavaScript,
                SmartChatTitles = settings.SmartChatTitles,
                ChatFollowUpSuggestions = settings.ChatFollowUpSuggestions,
                MaxAgentIterations = settings.MaxAgentIterations,
                MaxCollaborationAgents = settings.MaxCollaborationAgents,
                MaxConcurrentAgentSteps = settings.MaxConcurrentAgentSteps,
                MaxAgentFormatRetries = settings.MaxAgentFormatRetries,
                MaxConsecutiveReflections = settings.MaxConsecutiveReflections,
                MaxAgentToolSteps = settings.MaxAgentToolSteps,
                AutoCompressContext = settings.AutoCompressContext,
                DebugModelTraffic = settings.DebugModelTraffic,
                PersistModelTraffic = settings.PersistModelTraffic,
                HistoryIntegrityMode = settings.HistoryIntegrityMode,
                HistoryEncryptionMode = settings.HistoryEncryptionMode,
                HistoryKeySource = settings.HistoryKeySource,
                ScreenCaptureProtectionEnabled = settings.ScreenCaptureProtectionEnabled,
                UiFontScale = settings.UiFontScale,
                UiTheme = settings.UiTheme,
                UiAccent = settings.UiAccent,
                RunningMessageDelivery = settings.RunningMessageDelivery,
                DesktopWindowWidth = settings.DesktopWindowWidth,
                CustomHeaders = settings.CustomHeaders,
                ModelImageSupportOverrides = settings.ModelImageSupportOverrides,
                ModelAudioSupportOverrides = settings.ModelAudioSupportOverrides,
                ModelCapabilities = settings.ModelCapabilities,
                AttachmentModelPriority = settings.AttachmentModelPriority,
                AttachmentHelperMaxTokens = settings.AttachmentHelperMaxTokens,
                AttachmentEvidenceMaxTokens = settings.AttachmentEvidenceMaxTokens,
                TokenEstimateCalibrations = settings.TokenEstimateCalibrations,
            };
        }

        internal AppSettings ApplyTo(AppSettings source)
        {
            var result = source.Clone();
            result.BaseUrl = BaseUrl;
            result.ModelsConfigUrl = ModelsConfigUrl;
            result.Model = Model;
            result.AgentPromptSchemaVersion = AgentPromptSchemaVersion;
            result.SystemPromptRole = SystemPromptRole;
            result.AgentResponseMode = AgentResponseMode;
            result.ProtocolMigrationNotice = null;
            result.ReasoningRequestMode = ReasoningRequestMode;
            result.ReasoningCustomJson = ReasoningCustomJson;
            result.MaxTokens = MaxTokens;
            result.RequestTimeoutSeconds = RequestTimeoutSeconds;
            result.Temperature = Temperature;
            result.TopP = TopP;
            result.ContextWindowOverrideTokens = ContextWindowOverrideTokens;
            result.TokenEstimateMultiplier = TokenEstimateMultiplier;
            result.AutoCalibrateTokenEstimate = AutoCalibrateTokenEstimate;
            result.StreamResponses = StreamResponses;
            result.AutoConfirmToolActions = AutoConfirmToolActions;
            result.EnableAgentJavaScript = EnableAgentJavaScript;
            result.SmartChatTitles = SmartChatTitles;
            result.ChatFollowUpSuggestions = ChatFollowUpSuggestions ?? source.ChatFollowUpSuggestions;
            result.MaxAgentIterations = MaxAgentIterations;
            if (MaxCollaborationAgents < 0 || MaxCollaborationAgents > 64) throw new System.ArgumentOutOfRangeException(nameof(MaxCollaborationAgents));
            result.MaxCollaborationAgents = MaxCollaborationAgents;
            if (MaxConcurrentAgentSteps < 0 || MaxConcurrentAgentSteps > 64) throw new System.ArgumentOutOfRangeException(nameof(MaxConcurrentAgentSteps));
            result.MaxConcurrentAgentSteps = MaxConcurrentAgentSteps;
            result.MaxAgentFormatRetries = MaxAgentFormatRetries;
            if (MaxConsecutiveReflections < 0 || MaxConsecutiveReflections > AppSettings.MaximumConsecutiveReflections)
                throw new System.ArgumentOutOfRangeException(nameof(MaxConsecutiveReflections));
            result.MaxConsecutiveReflections = MaxConsecutiveReflections;
            result.MaxAgentToolSteps = MaxAgentToolSteps;
            result.AutoCompressContext = AutoCompressContext;
            result.DebugModelTraffic = DebugModelTraffic;
            result.PersistModelTraffic = DebugModelTraffic && PersistModelTraffic;
            result.HistoryIntegrityMode = HistoryIntegrityMode;
            result.HistoryEncryptionMode = HistoryEncryptionMode;
            result.HistoryKeySource = HistoryKeySource;
            result.ScreenCaptureProtectionEnabled = ScreenCaptureProtectionEnabled;
            result.UiFontScale = UiFontScale;
            result.UiTheme = UiTheme;
            result.UiAccent = UiAccent;
            result.RunningMessageDelivery = RunningMessageDelivery;
            result.DesktopWindowWidth = DesktopWindowWidth;
            result.CustomHeaders = CustomHeaders;
            result.ModelImageSupportOverrides = ModelImageSupportOverrides;
            result.ModelAudioSupportOverrides = ModelAudioSupportOverrides;
            result.ModelCapabilities = ModelCapabilities;
            result.AttachmentModelPriority = AttachmentModelPriority;
            result.AttachmentHelperMaxTokens = AttachmentHelperMaxTokens;
            result.AttachmentEvidenceMaxTokens = AttachmentEvidenceMaxTokens;
            result.TokenEstimateCalibrations = TokenEstimateCalibrations;
            return result;
        }
    }
}
