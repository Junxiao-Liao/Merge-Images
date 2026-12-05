using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MergeImages.UI.Services
{
    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(StitchPlan))]
    public partial class StitchPlanJsonContext : JsonSerializerContext
    {
    }

    public sealed class StitchPlanInput
    {
        public int Index { get; set; }
        public string SourcePath { get; set; } = string.Empty;
        public int SourceWidth { get; set; }
        public int SourceHeight { get; set; }
        public int AnalysisWidth { get; set; }
        public int AnalysisHeight { get; set; }
        public int AppliedTopCrop { get; set; }
        public int AppliedBottomCrop { get; set; }
        public int AutomaticTopCrop { get; set; }
        public int AutomaticBottomCrop { get; set; }
        public int OutputPosition { get; set; }
        public int OutputHeight { get; set; }
    }

    public sealed class StitchPlanPair
    {
        public int Index { get; set; }
        public int FirstInputIndex { get; set; }
        public int SecondInputIndex { get; set; }
        public double ForwardProbability { get; set; }
        public double ReverseProbability { get; set; }
        public double ShiftAlignmentMargin { get; set; }
        public double PredictedFirstBottomCropNorm { get; set; }
        public double PredictedSecondTopCropNorm { get; set; }
        public double PredictedOverlapNorm { get; set; }
        public double PredictedScrollShiftNorm { get; set; }
        public double FirstTopChromeNorm { get; set; }
        public double FirstBottomChromeNorm { get; set; }
        public double SecondTopChromeNorm { get; set; }
        public double SecondBottomChromeNorm { get; set; }
        public bool Accepted { get; set; }
        public string? FallbackReason { get; set; }
        public int PredictedOverlapPixels { get; set; }
        public int PredictedScrollShiftPixels { get; set; }
        public int RefinedScrollShift { get; set; }
        public double SeamRefinementScore { get; set; }
        public int OverlapPixels { get; set; }
        public int AutomaticFirstBottomCrop { get; set; }
        public int AutomaticSecondTopCrop { get; set; }
        public int CurrentFirstBottomCrop { get; set; }
        public int CurrentSecondTopCrop { get; set; }
        public int SeamOffset { get; set; }
        public int SeamMinOffset { get; set; }
        public int SeamMaxOffset { get; set; }
        public int OutputBoundary { get; set; }
        public double AlignmentCost { get; set; }
        public double GradientCorrelation { get; set; }
        public double PeakMargin { get; set; }
        public double FeatureEnergy { get; set; }
        public double ConfidenceValue { get; set; }
        public string? ConfidenceLevel { get; set; }
        public string[] Warnings { get; set; } = Array.Empty<string>();
        public int CanonicalFirstY { get; set; }
        public int CanonicalSecondY { get; set; }
        public int ValidSecondSeamMinY { get; set; }
        public int ValidSecondSeamMaxY { get; set; }
        public int LowEnergyOffset { get; set; }
        public bool FloatingChromeSuspected { get; set; }
        public int UnrecoverableStripPixels { get; set; }

        public bool IsFallback => !Accepted;
    }

    public sealed class StitchPlan
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string Direction { get; set; } = "vertical";
        public int OutputWidth { get; set; }
        public int OutputHeight { get; set; }
        public string ModelArtifactHash { get; set; } = string.Empty;
        public string ModelVersion { get; set; } = string.Empty;
        public string ModelInputShape { get; set; } = string.Empty;
        public string PostprocessorVersion { get; set; } = string.Empty;
        public string PostprocessorConfigHash { get; set; } = string.Empty;
        public string Confidence { get; set; } = string.Empty;
        public int TrimmedTop { get; set; }
        public int TrimmedBottom { get; set; }
        public List<StitchPlanInput> Inputs { get; set; } = new();
        public List<StitchPlanPair> Pairs { get; set; } = new();

        public bool HasAcceptedPairs => Pairs.Any(pair => pair.Accepted);
        public bool HasManualEdits => Pairs.Any(pair => pair.SeamOffset != 0);

        public string ToJson()
        {
            return JsonSerializer.Serialize(this, StitchPlanJsonContext.Default.StitchPlan);
        }
    }
}
