using System;
using System.Collections.Generic;
using System.Linq;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MergeImages.UI.Services
{
    public sealed class FrameLuminance
    {
        public FrameLuminance(Image<Rgba32> image)
        {
            Width = image.Width;
            Height = image.Height;
            Rgb = new byte[Width * Height * 3];
            var margin = 0;
            var stride = 1;
            if (Width >= 160)
            {
                margin = Math.Min(16, Math.Max(0, (Width - 32) / 2));
                stride = 4;
            }
            var end = margin != 0 ? Width - margin : Width;
            if (end <= margin)
            {
                margin = 0;
                stride = 1;
                end = Width;
            }
            FingerprintWidth = Math.Max(1, (int)Math.Ceiling((end - margin) / (double)stride));
            Fingerprint = new float[FingerprintWidth * Height];
            EdgeColumns = new float[Height * 64];
            var rowGray = new float[Width];
            image.ProcessPixelRows(accessor =>
            {
                for (var y = 0; y < Height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    var pixelOffset = y * Width;
                    for (var x = 0; x < Width; x++)
                    {
                        var pixel = row[x];
                        var rgbIndex = (pixelOffset + x) * 3;
                        Rgb[rgbIndex] = pixel.R;
                        Rgb[rgbIndex + 1] = pixel.G;
                        Rgb[rgbIndex + 2] = pixel.B;
                        rowGray[x] = (float)(pixel.R * 0.299 + pixel.G * 0.587 + pixel.B * 0.114);
                    }
                    var fingerprintOffset = y * FingerprintWidth;
                    for (var outX = 0; outX < FingerprintWidth; outX++)
                    {
                        var sourceX = margin + outX * stride;
                        Fingerprint[fingerprintOffset + outX] = rowGray[sourceX];
                    }
                    var edgeOffset = y * 64;
                    for (var edgeIndex = 0; edgeIndex < 64; edgeIndex++)
                    {
                        var sourceX = edgeIndex < 32
                            ? Math.Min(edgeIndex, Width - 1)
                            : Math.Max(0, Width - 32 + edgeIndex - 32);
                        EdgeColumns[edgeOffset + edgeIndex] = rowGray[sourceX];
                    }
                }
            });
            RowEnergy = ComputeRowTextureEnergy();
        }

        public int Width { get; }
        public int Height { get; }
        public int FingerprintWidth { get; }
        public byte[] Rgb { get; }
        public float[] Fingerprint { get; }
        public float[] RowEnergy { get; }
        public float[] EdgeColumns { get; }

        private float[] ComputeRowTextureEnergy()
        {
            var result = new float[Height];
            for (var y = 0; y < Height; y++)
            {
                var offset = y * FingerprintWidth;
                var gradient = 0.0;
                var sum = 0.0;
                var squareSum = 0.0;
                for (var x = 0; x < FingerprintWidth; x++)
                {
                    var value = Fingerprint[offset + x];
                    sum += value;
                    squareSum += value * value;
                    if (x > 0)
                    {
                        gradient += Math.Abs(value - Fingerprint[offset + x - 1]);
                    }
                }
                var mean = sum / FingerprintWidth;
                var variance = Math.Max(0.0, squareSum / FingerprintWidth - mean * mean);
                var averageGradient = FingerprintWidth > 1 ? gradient / (FingerprintWidth - 1) : 0.0;
                result[y] = (float)(0.75 * averageGradient + 0.25 * Math.Sqrt(variance));
            }
            return result;
        }
    }

    public sealed class PairInference
    {
        public double ForwardProbability { get; set; }
        public double ReverseProbability { get; set; }
        public double ShiftAlignmentMargin { get; set; }
        public double FirstBottomCropNorm { get; set; }
        public double SecondTopCropNorm { get; set; }
        public double OverlapNorm { get; set; }
        public double ScrollShiftNorm { get; set; }
        public double FirstTopChromeNorm { get; set; }
        public double FirstBottomChromeNorm { get; set; }
        public double SecondTopChromeNorm { get; set; }
        public double SecondBottomChromeNorm { get; set; }
    }

    public sealed class PostprocessedPair
    {
        public bool Accepted { get; set; }
        public string? FallbackReason { get; set; }
        public int RefinedScrollShift { get; set; }
        public double RefinementScore { get; set; }
        public int BottomChromeFirst { get; set; }
        public int TopChromeSecond { get; set; }
        public int OverlapPixels { get; set; }
        public int SeamAutomatic { get; set; }
        public int SeamMin { get; set; }
        public int SeamMax { get; set; }
        public int AutomaticFirstBottomCrop { get; set; }
        public int AutomaticSecondTopCrop { get; set; }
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
    }

    public static class StitchPostprocessor
    {
        public const string Version = "0.2.0";
        public const string ConfigHash = "81807c8e4c5c0d4f305b0cfeb3d6383cfeea35230bbaecdaee88d950c6a0beda";

        private const int MinWidthPixels = 64;
        private const int MinHeightPixels = 128;
        private const double ReverseProbabilityMargin = 0.05;
        internal const int MinForwardShiftPixels = 8;
        internal const int MinOverlapRows = 32;
        private const double MaxAlignmentCost = 0.55;
        private const double MinGradientCorrelation = 0.65;
        private const double MinPeakMargin = 0.30;
        private const double MinOverlapFeatureEnergy = 0.20;
        private const double IdenticalMeanAbsThreshold = 0.5;
        private const double IdenticalWithinTwoFraction = 0.998;
        private const double IntensityDeadzone = 2.0;
        private const double IntensityNormalizer = 16.0;
        private const double GradientDeadzone = 1.0;
        private const double GradientNormalizer = 16.0;
        private const double RowTrimFraction = 0.10;
        private const double IntensityWeight = 0.30;
        private const double GradientWeight = 0.30;
        private const double CorrelationWeight = 0.40;
        private const double ProbeHeightFraction = 0.22;
        private const int MinProbeRows = 48;
        private const int MaxProbeRows = 768;
        private const double ChromeRowErrorThreshold = 0.20;
        private const int ChromeGapCloseRows = 48;
        private const int ChromeMinRunRows = 16;
        private const int CoarseSearchRadiusPixels = 256;
        private const int CoarseShiftStepPixels = 4;
        private const int CoarseRowStride = 4;
        private const int CoarseHypothesisCount = 3;
        private const int CoarseHypothesisSeparationPixels = 8;
        private const int NativeRefinementRadiusPixels = 8;
        private const int PeakExclusionRadiusPixels = 2;
        private const double PeakMarginAbsoluteScale = 0.15;
        private const double ShiftPriorPenaltyWeight = 0.10;
        private const int ShiftPriorPenaltyScalePixels = 64;
        private const int SeamContextRadiusRows = 1;
        private const double EnergyNormalizationScale = 8.0;
        private const double SeamPositionPenaltyWeight = 0.05;
        private const double WarningAlignmentCost = 0.45;
        private const double WarningGradientCorrelation = 0.75;
        private const double WarningPeakMargin = 0.40;
        private const int WarningShiftPriorDistancePixels = 64;
        private const double FloatingMaxBandHeightFraction = 0.16;
        private const int FloatingEdgeMarginPixels = 32;
        private const double FloatingEdgeChangeThreshold = 2.0;
        private const double UnrecoverableConfidenceCap = 0.39;

        private sealed class ChromeGuard
        {
            public int TopRepeatedEndY { get; set; }
            public int BottomRepeatedStartY { get; set; }
            public int TopRepeatedRows { get; set; }
            public int BottomRepeatedRows { get; set; }
        }

        private class AlignmentScore
        {
            public double Cost { get; set; }
            public double IntensityError { get; set; }
            public double GradientError { get; set; }
            public double GradientCorrelation { get; set; }
            public int OverlapRows { get; set; }
            public int SampledRows { get; set; }
            public double FeatureEnergy { get; set; }
            public int ValidSecondSeamMinY { get; set; }
            public int ValidSecondSeamMaxY { get; set; }
        }

        private sealed class ShiftCandidate
        {
            public int Shift { get; set; }
            public double Penalty { get; set; }
            public double TotalCost { get; set; }
            public double Cost { get; set; }
            public double IntensityError { get; set; }
            public double GradientError { get; set; }
            public double GradientCorrelation { get; set; }
            public int OverlapRows { get; set; }
            public int SampledRows { get; set; }
            public double FeatureEnergy { get; set; }
            public int ValidSecondSeamMinY { get; set; }
            public int ValidSecondSeamMaxY { get; set; }
        }

        private sealed class ShiftRefinement
        {
            public required ShiftCandidate Best { get; set; }
            public int? SecondBestShiftPixels { get; set; }
            public double? SecondBestCost { get; set; }
            public double PeakMargin { get; set; }
            public int CoarseShiftPixels { get; set; }
            public int CoarseCandidateCount { get; set; }
            public int NativeCandidateCount { get; set; }
            public required int[] PriorCentersPixels { get; set; }
            public required string PeakMarginSource { get; set; }
        }

        private sealed class SeamChoice
        {
            public int SecondY { get; set; }
            public int FirstY { get; set; }
            public double CutEnergy { get; set; }
            public double RawCutEnergy { get; set; }
            public double PositionPenalty { get; set; }
            public double TotalCutCost { get; set; }
            public int CanonicalSecondY { get; set; }
            public int CanonicalFirstY { get; set; }
        }

        public static PostprocessedPair Reject(PairInference inference, string reason)
        {
            return new PostprocessedPair
            {
                Accepted = false,
                FallbackReason = reason,
                RefinedScrollShift = 0,
                RefinementScore = 0.0
            };
        }

        public static PostprocessedPair Process(PairInference inference, FrameLuminance first, FrameLuminance second, double probabilityThreshold, (int Top, int End)? contentWindow = null)
        {
            if (MinWidthPixels > Math.Min(first.Width, second.Width) || MinHeightPixels > Math.Min(first.Height, second.Height))
            {
                return Reject(inference, "input_too_small");
            }
            if (first.Width != second.Width)
            {
                return Reject(inference, "width_mismatch");
            }
            if (first.Height != second.Height)
            {
                return Reject(inference, "height_mismatch");
            }

            var identity = MeasureIdentity(first, second);
            if (identity.meanAbsRgb <= IdenticalMeanAbsThreshold || identity.withinTwoFraction >= IdenticalWithinTwoFraction)
            {
                return Reject(inference, "identical_or_static_input");
            }

            var forwardProbability = FiniteScalar(inference.ForwardProbability);
            var reverseProbability = FiniteScalar(inference.ReverseProbability);
            if (forwardProbability < probabilityThreshold)
            {
                return Reject(inference, "neural_probability_below_threshold");
            }
            if (forwardProbability < reverseProbability + ReverseProbabilityMargin)
            {
                return Reject(inference, "reverse_direction_preferred_or_uncertain");
            }

            var firstHeight = first.Height;
            var secondHeight = second.Height;
            var guard = DetectZeroShiftChrome(first, second);
            var neuralFirstBottomCrop = NormToPixels(inference.FirstBottomCropNorm, firstHeight);
            var neuralFirstBottomChrome = NormToPixels(inference.FirstBottomChromeNorm, firstHeight);
            var neuralSecondTopCrop = NormToPixels(inference.SecondTopCropNorm, secondHeight);
            var neuralSecondTopChrome = NormToPixels(inference.SecondTopChromeNorm, secondHeight);
            var neuralSecondBottomChrome = NormToPixels(inference.SecondBottomChromeNorm, secondHeight);
            var guardBottomCrop = guard.BottomRepeatedRows != 0 ? Math.Max(0, firstHeight - guard.BottomRepeatedStartY) : 0;
            var firstBottomCrop = Math.Max(neuralFirstBottomCrop, Math.Max(neuralFirstBottomChrome, guardBottomCrop));
            var secondBottomCrop = Math.Max(neuralSecondBottomChrome, guardBottomCrop);
            var secondTopCropGuard = Math.Max(neuralSecondTopChrome, guard.TopRepeatedEndY);
            firstBottomCrop = Math.Min(firstBottomCrop, Math.Max(0, firstHeight - MinOverlapRows - 1));
            secondBottomCrop = Math.Min(secondBottomCrop, Math.Max(0, secondHeight - MinOverlapRows - 1));
            var secondTopY = contentWindow?.Top ?? Math.Min(secondTopCropGuard, Math.Max(0, secondHeight - MinOverlapRows - 1));
            var firstBottomEnd = contentWindow?.End ?? firstHeight - firstBottomCrop;
            var secondBottomEnd = contentWindow?.End ?? secondHeight - secondBottomCrop;
            if (contentWindow.HasValue) firstBottomCrop = firstHeight - firstBottomEnd;
            var scrollPrior = PythonRound(FiniteScalar(inference.ScrollShiftNorm) * secondHeight);
            var cropPrior = firstHeight - neuralFirstBottomCrop - neuralSecondTopCrop;
            var refinement = RefineShift(
                first,
                second,
                secondTopY,
                firstBottomEnd,
                secondBottomEnd,
                new[] { scrollPrior, cropPrior });
            if (refinement == null)
            {
                return Reject(inference, "no_verifiable_overlap");
            }

            var best = refinement.Best;
            if (best.Shift < MinForwardShiftPixels)
            {
                return RejectWithRefinement(inference, "non_forward_or_zero_shift", refinement);
            }
            if (best.FeatureEnergy < MinOverlapFeatureEnergy)
            {
                return RejectWithRefinement(inference, "low_information_overlap", refinement);
            }
            if (best.Cost > MaxAlignmentCost)
            {
                return RejectWithRefinement(inference, "weak_alignment_cost", refinement);
            }
            if (best.GradientCorrelation < MinGradientCorrelation)
            {
                return RejectWithRefinement(inference, "weak_gradient_correlation", refinement);
            }
            if (refinement.PeakMargin < MinPeakMargin)
            {
                return RejectWithRefinement(inference, "ambiguous_shift_peak", refinement);
            }
            if (contentWindow.HasValue && (best.Cost > 0.12 || best.GradientCorrelation < 0.9 || refinement.PeakMargin < 0.65 || best.OverlapRows < Math.Max(64, PythonRound(secondHeight * 0.1))))
            {
                return RejectWithRefinement(inference, "weak_translucent_chrome_retry", refinement);
            }

            var seam = ChooseLowEnergySeam(
                first,
                second,
                best.ValidSecondSeamMinY,
                best.ValidSecondSeamMaxY,
                best.Shift);
            var firstY = seam.FirstY;
            var secondY = seam.SecondY;
            var seamFirstBottomCrop = firstHeight - firstY;
            var seamSecondTopCrop = secondY;
            var floatingSuspected = FloatingBottomSuspected(first, firstBottomEnd);
            var unrecoverable = floatingSuspected ? Math.Max(0, firstBottomCrop - best.OverlapRows) : 0;
            var warnings = new List<string>();
            if (contentWindow.HasValue) warnings.Add("fixed_translucent_chrome_trimmed");
            if (unrecoverable != 0)
            {
                warnings.Add("possible_unrecoverable_bottom_occlusion");
            }
            if (best.Cost > WarningAlignmentCost)
            {
                warnings.Add("alignment_cost_near_limit");
            }
            if (best.GradientCorrelation < WarningGradientCorrelation)
            {
                warnings.Add("gradient_correlation_near_limit");
            }
            if (refinement.PeakMargin < WarningPeakMargin)
            {
                warnings.Add("peak_margin_near_limit");
            }
            if (Math.Abs(best.Shift - scrollPrior) > WarningShiftPriorDistancePixels)
            {
                warnings.Add("refined_shift_far_from_neural_prior");
            }

            var costComponent = Math.Min(1.0, Math.Max(0.0, 1.0 - best.Cost / MaxAlignmentCost));
            var correlationComponent = Math.Min(1.0, Math.Max(0.0, (best.GradientCorrelation - MinGradientCorrelation) / Math.Max(1e-6, 1.0 - MinGradientCorrelation)));
            var marginComponent = Math.Min(1.0, Math.Max(0.0, refinement.PeakMargin / MinPeakMargin));
            var featureComponent = Math.Min(1.0, Math.Max(0.0, best.FeatureEnergy / Math.Max(1e-6, 4.0 * MinOverlapFeatureEnergy)));
            var confidenceValue = Math.Min(forwardProbability, Math.Min(Math.Min(costComponent, correlationComponent), Math.Min(marginComponent, featureComponent)));
            if (unrecoverable != 0)
            {
                confidenceValue = Math.Min(confidenceValue, UnrecoverableConfidenceCap);
            }
            var confidenceLevel = confidenceValue >= 0.75 ? "high" : confidenceValue >= 0.40 ? "medium" : "low";
            return new PostprocessedPair
            {
                Accepted = true,
                FallbackReason = null,
                RefinedScrollShift = best.Shift,
                RefinementScore = 1.0 - Math.Min(1.0, best.Cost),
                BottomChromeFirst = firstBottomCrop,
                TopChromeSecond = secondTopY,
                OverlapPixels = best.OverlapRows,
                SeamAutomatic = firstY,
                SeamMin = best.ValidSecondSeamMinY + best.Shift,
                SeamMax = best.ValidSecondSeamMaxY + best.Shift,
                AutomaticFirstBottomCrop = seamFirstBottomCrop,
                AutomaticSecondTopCrop = seamSecondTopCrop,
                AlignmentCost = best.Cost,
                GradientCorrelation = best.GradientCorrelation,
                PeakMargin = refinement.PeakMargin,
                FeatureEnergy = best.FeatureEnergy,
                ConfidenceValue = confidenceValue,
                ConfidenceLevel = confidenceLevel,
                Warnings = warnings.ToArray(),
                CanonicalFirstY = seam.CanonicalFirstY,
                CanonicalSecondY = seam.CanonicalSecondY,
                ValidSecondSeamMinY = best.ValidSecondSeamMinY,
                ValidSecondSeamMaxY = best.ValidSecondSeamMaxY,
                LowEnergyOffset = seam.CanonicalSecondY - seam.SecondY,
                FloatingChromeSuspected = floatingSuspected,
                UnrecoverableStripPixels = unrecoverable
            };
        }

        private static PostprocessedPair RejectWithRefinement(PairInference inference, string reason, ShiftRefinement refinement)
        {
            var result = Reject(inference, reason);
            ApplyRefinementDiagnostics(result, refinement);
            return result;
        }

        private static void ApplyRefinementDiagnostics(PostprocessedPair result, ShiftRefinement refinement)
        {
            var best = refinement.Best;
            result.RefinedScrollShift = best.Shift;
            result.RefinementScore = 1.0 - Math.Min(1.0, best.Cost);
            result.OverlapPixels = best.OverlapRows;
            result.AlignmentCost = best.Cost;
            result.GradientCorrelation = best.GradientCorrelation;
            result.PeakMargin = refinement.PeakMargin;
            result.FeatureEnergy = best.FeatureEnergy;
            result.ValidSecondSeamMinY = best.ValidSecondSeamMinY;
            result.ValidSecondSeamMaxY = best.ValidSecondSeamMaxY;
        }

        private static double FiniteScalar(double value, double defaultValue = 0.0)
        {
            return double.IsFinite(value) ? value : defaultValue;
        }

        private static int PythonRound(double value)
        {
            if (!double.IsFinite(value))
            {
                return 0;
            }
            var lower = Math.Floor(value);
            var fraction = value - lower;
            if (fraction > 0.5)
            {
                return (int)lower + 1;
            }
            if (fraction < 0.5)
            {
                return (int)lower;
            }
            var lowerInteger = (long)lower;
            return (int)(lowerInteger % 2 == 0 ? lowerInteger : lowerInteger + 1);
        }

        private static int NormToPixels(double value, int height)
        {
            var scalar = FiniteScalar(value);
            scalar = Math.Min(1.0, Math.Max(0.0, scalar));
            return PythonRound(scalar * height);
        }

        private static (double meanAbsRgb, double withinTwoFraction) MeasureIdentity(FrameLuminance first, FrameLuminance second)
        {
            if (first.Width != second.Width || first.Height != second.Height)
            {
                return (double.PositiveInfinity, 0.0);
            }
            long differenceSum = 0;
            long withinTwo = 0;
            for (var index = 0; index < first.Rgb.Length; index++)
            {
                var difference = Math.Abs(first.Rgb[index] - second.Rgb[index]);
                differenceSum += difference;
                if (difference <= 2)
                {
                    withinTwo++;
                }
            }
            var count = (long)first.Rgb.Length;
            return (differenceSum / (double)count, withinTwo / (double)count);
        }

        private static bool[] CloseFalseGaps(bool[] mask, int maxGap)
        {
            var result = (bool[])mask.Clone();
            var index = 0;
            while (index < result.Length)
            {
                if (result[index])
                {
                    index++;
                    continue;
                }
                var end = index;
                while (end < result.Length && !result[end])
                {
                    end++;
                }
                if (index > 0 && end < result.Length && end - index <= maxGap)
                {
                    for (var fill = index; fill < end; fill++)
                    {
                        result[fill] = true;
                    }
                }
                index = end;
            }
            return result;
        }

        private static ChromeGuard DetectZeroShiftChrome(FrameLuminance first, FrameLuminance second)
        {
            var height = Math.Min(first.Height, second.Height);
            var width = Math.Min(first.FingerprintWidth, second.FingerprintWidth);
            if (height <= 0 || width <= 0)
            {
                return new ChromeGuard
                {
                    TopRepeatedEndY = 0,
                    BottomRepeatedStartY = height,
                    TopRepeatedRows = 0,
                    BottomRepeatedRows = 0
                };
            }
            var rowError = new double[height];
            for (var y = 0; y < height; y++)
            {
                var firstOffset = y * first.FingerprintWidth;
                var secondOffset = y * second.FingerprintWidth;
                var sum = 0.0;
                for (var x = 0; x < width; x++)
                {
                    sum += Math.Max(0.0, Math.Abs(first.Fingerprint[firstOffset + x] - second.Fingerprint[secondOffset + x]) - IntensityDeadzone);
                }
                rowError[y] = sum / width / IntensityNormalizer;
            }
            var probe = Math.Min(
                Math.Min(Math.Max(MinProbeRows, PythonRound(height * ProbeHeightFraction)), MaxProbeRows),
                Math.Max(1, height / 2));
            var match = new bool[height];
            for (var y = 0; y < height; y++)
            {
                match[y] = rowError[y] <= ChromeRowErrorThreshold;
            }
            var topMask = CloseFalseGaps(match.Take(probe).ToArray(), ChromeGapCloseRows);
            var topEnd = 0;
            if (topMask.Length != 0 && topMask[0])
            {
                while (topEnd < topMask.Length && topMask[topEnd])
                {
                    topEnd++;
                }
                if (topEnd < ChromeMinRunRows)
                {
                    topEnd = 0;
                }
            }
            var bottomMask = CloseFalseGaps(match.Skip(height - probe).ToArray(), ChromeGapCloseRows);
            var bottomStart = height;
            if (bottomMask.Length != 0 && bottomMask[bottomMask.Length - 1])
            {
                var index = bottomMask.Length;
                while (index > 0 && bottomMask[index - 1])
                {
                    index--;
                }
                var candidate = height - probe + index;
                if (height - candidate >= ChromeMinRunRows)
                {
                    bottomStart = candidate;
                }
            }
            return new ChromeGuard
            {
                TopRepeatedEndY = topEnd,
                BottomRepeatedStartY = bottomStart,
                TopRepeatedRows = topEnd,
                BottomRepeatedRows = height - bottomStart
            };
        }

        internal static (int Top, int End)? RepeatedTranslucentChrome(IReadOnlyList<FrameLuminance> profiles)
        {
            var height = profiles[0].Height;
            var width = profiles[0].FingerprintWidth;
            var sourceWidth = profiles[0].Width;
            if (profiles.Count < 3 || sourceWidth < 160 || height < 1.6 * sourceWidth || profiles.Any(profile => profile.Height != height || profile.Width != sourceWidth))
            {
                return null;
            }
            var block = Math.Max(4, PythonRound(height / 256.0));
            var probe = PythonRound(height * 0.2);
            var minimumMatches = Math.Max(4, PythonRound(width * 0.012));
            bool MatchedRow(int y)
            {
                var matches = 0;
                var offset = y * width;
                for (var x = offset + 1; x < offset + width; x++)
                {
                    var low = double.PositiveInfinity;
                    var high = double.NegativeInfinity;
                    foreach (var profile in profiles)
                    {
                        var gradient = (double)profile.Fingerprint[x] - profile.Fingerprint[x - 1];
                        low = Math.Min(low, gradient);
                        high = Math.Max(high, gradient);
                    }
                    var minMagnitude = Math.Min(Math.Abs(low), Math.Abs(high));
                    var maxMagnitude = Math.Max(Math.Abs(low), Math.Abs(high));
                    if (minMagnitude >= 8 && high - low <= Math.Max(5, 0.35 * maxMagnitude) && ++matches >= minimumMatches)
                    {
                        return true;
                    }
                }
                return false;
            }
            bool MatchedBlock(int start)
            {
                var rows = 0;
                for (var y = start; y < start + block; y++)
                {
                    if (MatchedRow(y)) rows++;
                }
                return rows * 2 >= block;
            }
            var top = 0;
            var end = height;
            var topBlocks = 0;
            var bottomBlocks = 0;
            for (var offset = 0; offset + block <= probe; offset += block)
            {
                if (MatchedBlock(offset))
                {
                    top = offset + block;
                    topBlocks++;
                }
                if (MatchedBlock(height - offset - block))
                {
                    end = height - offset - block;
                    bottomBlocks++;
                }
            }
            if (topBlocks < 3 || bottomBlocks < 3) return null;
            return (top + PythonRound(height * 0.017), end - PythonRound(height * 0.015));
        }

        private static double TrimmedMean(double[] values, double fraction)
        {
            if (values.Length == 0)
            {
                return 0.0;
            }
            var sorted = (double[])values.Clone();
            Array.Sort(sorted);
            var trim = (int)(sorted.Length * fraction);
            if (sorted.Length - 2 * trim <= 0)
            {
                return sorted.Average();
            }
            var sum = 0.0;
            for (var index = trim; index < sorted.Length - trim; index++)
            {
                sum += sorted[index];
            }
            return sum / (sorted.Length - 2 * trim);
        }

        private static AlignmentScore? AlignmentCost(
            FrameLuminance first,
            FrameLuminance second,
            int secondTopY,
            int firstBottomEndY,
            int secondBottomEndY,
            int shift,
            int rowStride)
        {
            var start = secondTopY;
            var end = Math.Min(firstBottomEndY - shift, secondBottomEndY);
            var overlapRows = end - start;
            if (overlapRows < MinOverlapRows)
            {
                return null;
            }
            var firstStart = start + shift;
            var firstEnd = end + shift;
            if (firstStart < 0 || firstEnd > first.Height || end > second.Height)
            {
                return null;
            }
            var stride = Math.Max(1, rowStride);
            var width = Math.Min(first.FingerprintWidth, second.FingerprintWidth);
            var sampledRows = (overlapRows - 1) / stride + 1;
            if (sampledRows < 4 || width < 4)
            {
                return null;
            }
            var rowIntensity = new double[sampledRows];
            var rowGradient = new double[sampledRows];
            var gradientCount = sampledRows * (width - 1);
            var firstGradientSum = 0.0;
            var secondGradientSum = 0.0;
            var firstGradientAbsSum = 0.0;
            var secondGradientAbsSum = 0.0;
            for (var sample = 0; sample < sampledRows; sample++)
            {
                var firstRow = firstStart + sample * stride;
                var secondRow = start + sample * stride;
                var firstOffset = firstRow * first.FingerprintWidth;
                var secondOffset = secondRow * second.FingerprintWidth;
                var intensityDeadenedSum = 0.0;
                var gradientDeadenedSum = 0.0;
                for (var x = 0; x < width; x++)
                {
                    var firstValue = first.Fingerprint[firstOffset + x];
                    var secondValue = second.Fingerprint[secondOffset + x];
                    intensityDeadenedSum += Math.Max(0.0, Math.Abs(firstValue - secondValue) - IntensityDeadzone);
                    if (x < width - 1)
                    {
                        var firstGradient = first.Fingerprint[firstOffset + x + 1] - firstValue;
                        var secondGradient = second.Fingerprint[secondOffset + x + 1] - secondValue;
                        gradientDeadenedSum += Math.Max(0.0, Math.Abs(firstGradient - secondGradient) - GradientDeadzone);
                        firstGradientSum += firstGradient;
                        secondGradientSum += secondGradient;
                        firstGradientAbsSum += Math.Abs(firstGradient);
                        secondGradientAbsSum += Math.Abs(secondGradient);
                    }
                }
                rowIntensity[sample] = intensityDeadenedSum / width / IntensityNormalizer;
                rowGradient[sample] = gradientDeadenedSum / (width - 1) / GradientNormalizer;
            }
            var intensityError = TrimmedMean(rowIntensity, RowTrimFraction);
            var gradientError = TrimmedMean(rowGradient, RowTrimFraction);
            var firstMean = firstGradientSum / gradientCount;
            var secondMean = secondGradientSum / gradientCount;
            var covarianceSum = 0.0;
            var firstVarianceSum = 0.0;
            var secondVarianceSum = 0.0;
            for (var sample = 0; sample < sampledRows; sample++)
            {
                var firstRow = firstStart + sample * stride;
                var secondRow = start + sample * stride;
                var firstOffset = firstRow * first.FingerprintWidth;
                var secondOffset = secondRow * second.FingerprintWidth;
                for (var x = 0; x < width - 1; x++)
                {
                    var firstCentered = first.Fingerprint[firstOffset + x + 1] - first.Fingerprint[firstOffset + x] - firstMean;
                    var secondCentered = second.Fingerprint[secondOffset + x + 1] - second.Fingerprint[secondOffset + x] - secondMean;
                    covarianceSum += firstCentered * secondCentered;
                    firstVarianceSum += firstCentered * firstCentered;
                    secondVarianceSum += secondCentered * secondCentered;
                }
            }
            var denominator = Math.Sqrt((firstVarianceSum / gradientCount) * (secondVarianceSum / gradientCount) + 1e-6);
            var correlation = covarianceSum / gradientCount / denominator;
            correlation = Math.Max(-1.0, Math.Min(1.0, correlation));
            var cost =
                IntensityWeight * Math.Min(1.0, intensityError) +
                GradientWeight * Math.Min(1.0, gradientError) +
                CorrelationWeight * (1.0 - Math.Max(0.0, correlation));
            var featureEnergy = (firstGradientAbsSum / gradientCount + secondGradientAbsSum / gradientCount) * 0.5;
            return new AlignmentScore
            {
                Cost = cost,
                IntensityError = intensityError,
                GradientError = gradientError,
                GradientCorrelation = correlation,
                OverlapRows = overlapRows,
                SampledRows = sampledRows,
                FeatureEnergy = featureEnergy,
                ValidSecondSeamMinY = start,
                ValidSecondSeamMaxY = end
            };
        }

        private static double PriorPenalty(int shift, IReadOnlyList<int> centers)
        {
            if (centers.Count == 0)
            {
                return 0.0;
            }
            var distance = centers.Min(center => Math.Abs(shift - center));
            var scale = Math.Max(1, ShiftPriorPenaltyScalePixels);
            return ShiftPriorPenaltyWeight * Math.Min(1.0, distance / (double)scale);
        }

        private static ShiftCandidate CandidateFromScore(AlignmentScore score, int shift, double penalty)
        {
            return new ShiftCandidate
            {
                Shift = shift,
                Penalty = penalty,
                TotalCost = score.Cost + penalty,
                Cost = score.Cost,
                IntensityError = score.IntensityError,
                GradientError = score.GradientError,
                GradientCorrelation = score.GradientCorrelation,
                OverlapRows = score.OverlapRows,
                SampledRows = score.SampledRows,
                FeatureEnergy = score.FeatureEnergy,
                ValidSecondSeamMinY = score.ValidSecondSeamMinY,
                ValidSecondSeamMaxY = score.ValidSecondSeamMaxY
            };
        }

        private static ShiftRefinement? RefineShift(
            FrameLuminance first,
            FrameLuminance second,
            int secondTopY,
            int firstBottomEndY,
            int secondBottomEndY,
            IReadOnlyList<int> priorCenters)
        {
            var centers = priorCenters.Distinct().OrderBy(value => value).ToArray();
            if (centers.Length == 0)
            {
                return null;
            }
            var coarse = new Dictionary<int, ShiftCandidate>();
            foreach (var center in centers)
            {
                for (var shift = center - CoarseSearchRadiusPixels; shift <= center + CoarseSearchRadiusPixels; shift += CoarseShiftStepPixels)
                {
                    if (shift < MinForwardShiftPixels || coarse.ContainsKey(shift))
                    {
                        continue;
                    }
                    var score = AlignmentCost(first, second, secondTopY, firstBottomEndY, secondBottomEndY, shift, CoarseRowStride);
                    if (score == null)
                    {
                        continue;
                    }
                    var penalty = PriorPenalty(shift, centers);
                    coarse[shift] = CandidateFromScore(score, shift, penalty);
                }
            }
            if (coarse.Count == 0)
            {
                return null;
            }
            var ordered = coarse.Values.OrderBy(candidate => candidate.TotalCost).ThenBy(candidate => candidate.Shift).ToArray();
            var hypotheses = new List<ShiftCandidate>();
            foreach (var candidate in ordered)
            {
                if (hypotheses.All(other => Math.Abs(candidate.Shift - other.Shift) >= CoarseHypothesisSeparationPixels))
                {
                    hypotheses.Add(candidate);
                }
                if (hypotheses.Count >= CoarseHypothesisCount)
                {
                    break;
                }
            }
            if (hypotheses.Count == 0)
            {
                hypotheses.Add(ordered[0]);
            }
            var native = new Dictionary<int, ShiftCandidate>();
            foreach (var hypothesis in hypotheses)
            {
                for (var shift = hypothesis.Shift - NativeRefinementRadiusPixels; shift <= hypothesis.Shift + NativeRefinementRadiusPixels; shift++)
                {
                    if (shift < MinForwardShiftPixels || native.ContainsKey(shift))
                    {
                        continue;
                    }
                    var score = AlignmentCost(first, second, secondTopY, firstBottomEndY, secondBottomEndY, shift, 1);
                    if (score == null)
                    {
                        continue;
                    }
                    var penalty = PriorPenalty(shift, centers);
                    native[shift] = CandidateFromScore(score, shift, penalty);
                }
            }
            if (native.Count == 0)
            {
                return null;
            }
            var best = native.Values.OrderBy(candidate => candidate.TotalCost).ThenBy(candidate => candidate.Shift).First();
            var alternatives = native.Values
                .Where(candidate => Math.Abs(candidate.Shift - best.Shift) > PeakExclusionRadiusPixels)
                .ToArray();
            var alternativeSource = "native";
            if (alternatives.Length == 0)
            {
                alternatives = coarse.Values
                    .Where(candidate => Math.Abs(candidate.Shift - best.Shift) > PeakExclusionRadiusPixels)
                    .ToArray();
                alternativeSource = "coarse";
            }
            var secondBest = alternatives.Length == 0
                ? null
                : alternatives.OrderBy(candidate => candidate.TotalCost).ThenBy(candidate => candidate.Shift).First();
            var peakMargin = 0.0;
            int? secondBestShift = null;
            double? secondBestCost = null;
            if (secondBest != null)
            {
                secondBestCost = secondBest.TotalCost;
                var costGap = Math.Max(0.0, secondBest.TotalCost - best.TotalCost);
                var relativeMargin = costGap / Math.Max(secondBest.TotalCost, 1e-6);
                var absoluteMargin = Math.Min(1.0, costGap / PeakMarginAbsoluteScale);
                peakMargin = Math.Max(relativeMargin, absoluteMargin);
                secondBestShift = secondBest.Shift;
            }
            return new ShiftRefinement
            {
                Best = best,
                SecondBestShiftPixels = secondBestShift,
                SecondBestCost = secondBestCost,
                PeakMargin = peakMargin,
                CoarseShiftPixels = hypotheses[0].Shift,
                CoarseCandidateCount = coarse.Count,
                NativeCandidateCount = native.Count,
                PriorCentersPixels = centers,
                PeakMarginSource = alternativeSource
            };
        }

        private static SeamChoice ChooseLowEnergySeam(
            FrameLuminance first,
            FrameLuminance second,
            int validSecondMinY,
            int validSecondMaxY,
            int shift)
        {
            var overlapSpan = Math.Max(1, validSecondMaxY - validSecondMinY);
            SeamChoice? best = null;
            for (var secondY = validSecondMinY; secondY <= validSecondMaxY; secondY++)
            {
                var firstY = secondY + shift;
                var energy = 0.0;
                var count = 0;
                for (var delta = -SeamContextRadiusRows; delta <= SeamContextRadiusRows; delta++)
                {
                    var firstIndex = Math.Min(Math.Max(0, firstY + delta), first.Height - 1);
                    var secondIndex = Math.Min(Math.Max(0, secondY + delta), second.Height - 1);
                    energy += Math.Max(first.RowEnergy[firstIndex], second.RowEnergy[secondIndex]);
                    count++;
                }
                var rawEnergy = energy / Math.Max(1, count);
                var normalizedEnergy = rawEnergy / (rawEnergy + EnergyNormalizationScale);
                var positionPenalty = SeamPositionPenaltyWeight * (validSecondMaxY - secondY) / overlapSpan;
                var totalCutCost = normalizedEnergy + positionPenalty;
                var candidate = new SeamChoice
                {
                    SecondY = secondY,
                    FirstY = firstY,
                    CutEnergy = normalizedEnergy,
                    RawCutEnergy = rawEnergy,
                    PositionPenalty = positionPenalty,
                    TotalCutCost = totalCutCost,
                    CanonicalSecondY = validSecondMaxY,
                    CanonicalFirstY = validSecondMaxY + shift
                };
                if (best == null || candidate.TotalCutCost < best.TotalCutCost - 1e-12)
                {
                    best = candidate;
                }
            }
            if (best == null)
            {
                throw new InvalidOperationException("empty valid overlap range");
            }
            return best;
        }

        private static bool FloatingBottomSuspected(FrameLuminance profile, int startY)
        {
            var height = profile.Height;
            var width = profile.Width;
            var start = startY;
            if (start <= 1 || start >= height - 1)
            {
                return false;
            }
            var bandRows = height - start;
            if (bandRows > PythonRound(height * FloatingMaxBandHeightFraction))
            {
                return false;
            }
            var margin = Math.Min(FloatingEdgeMarginPixels, Math.Max(1, width / 4));
            var beforeRows = Math.Max(0, Math.Min(2, start));
            var afterRows = Math.Max(0, Math.Min(height, start + 4) - start);
            var rows = Math.Min(beforeRows, afterRows);
            if (rows <= 0)
            {
                return false;
            }
            var difference = 0.0;
            var count = 0;
            for (var row = 0; row < rows; row++)
            {
                var beforeY = start - beforeRows + row;
                var afterY = start + row;
                for (var x = 0; x < margin; x++)
                {
                    var leftIndex = x;
                    var rightIndex = 64 - margin + x;
                    difference += Math.Abs(profile.EdgeColumns[afterY * 64 + leftIndex] - profile.EdgeColumns[beforeY * 64 + leftIndex]);
                    difference += Math.Abs(profile.EdgeColumns[afterY * 64 + rightIndex] - profile.EdgeColumns[beforeY * 64 + rightIndex]);
                    count += 2;
                }
            }
            return count > 0 && difference / count < FloatingEdgeChangeThreshold;
        }
    }
}
