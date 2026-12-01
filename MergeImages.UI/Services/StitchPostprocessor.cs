using System;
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
            Gray = new byte[Width * Height];
            RowEnergy = new float[Height];
            image.ProcessPixelRows(accessor =>
            {
                for (var y = 0; y < Height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    var offset = y * Width;
                    for (var x = 0; x < Width; x++)
                    {
                        var pixel = row[x];
                        Gray[offset + x] = (byte)((299 * pixel.R + 587 * pixel.G + 114 * pixel.B) / 1000);
                    }
                }
            });
            for (var y = 0; y < Height; y++)
            {
                var offset = y * Width;
                long energy = 0;
                for (var x = 0; x < Width - 1; x++)
                {
                    energy += Math.Abs(Gray[offset + x + 1] - Gray[offset + x]);
                }
                RowEnergy[y] = Width > 1 ? energy / (float)(Width - 1) : 0f;
            }
        }

        public int Width { get; }
        public int Height { get; }
        public byte[] Gray { get; }
        public float[] RowEnergy { get; }

        public double RowDifference(FrameLuminance other, int rowA, int rowB, int xStep)
        {
            if (rowA < 0 || rowA >= Height || rowB < 0 || rowB >= other.Height)
            {
                return 1.0;
            }
            var width = Math.Min(Width, other.Width);
            if (width < 8)
            {
                return 1.0;
            }
            var offsetA = rowA * Width;
            var offsetB = rowB * other.Width;
            double sum = 0;
            double gradientSum = 0;
            var count = 0;
            const double deadzone = 12.0;
            for (var x = 0; x < width; x += xStep)
            {
                var diff = Math.Abs(Gray[offsetA + x] - other.Gray[offsetB + x]);
                sum += Math.Max(0, diff - deadzone) / (255.0 - deadzone);
                if (x + xStep < width)
                {
                    var gradientA = Gray[offsetA + x + xStep] - Gray[offsetA + x];
                    var gradientB = other.Gray[offsetB + x + xStep] - other.Gray[offsetB + x];
                    var gradientDiff = Math.Abs(gradientA - gradientB);
                    gradientSum += Math.Max(0, gradientDiff - deadzone) / (255.0 - deadzone);
                }
                count++;
            }
            if (count == 0)
            {
                return 1.0;
            }
            return 0.75 * (sum / count) + 0.25 * (gradientSum / count);
        }

        public bool RowsMatch(FrameLuminance other, int rowA, int rowB, double tolerance)
        {
            if (rowA < 0 || rowA >= Height || rowB < 0 || rowB >= other.Height)
            {
                return false;
            }
            var width = Math.Min(Width, other.Width);
            if (width < 8)
            {
                return false;
            }
            var offsetA = rowA * Width;
            var offsetB = rowB * other.Width;
            var mismatches = 0;
            var count = 0;
            for (var x = 0; x < width; x++)
            {
                if (Math.Abs(Gray[offsetA + x] - other.Gray[offsetB + x]) > 10)
                {
                    mismatches++;
                }
                count++;
            }
            return count > 0 && mismatches / (double)count <= tolerance;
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
    }

    public static class StitchPostprocessor
    {
        public const string Version = "1.0.0";

        private const int RefinementWindow = 16;
        private const int MinOverlapPixels = 8;
        private const int MinScrollShift = 4;
        private const double RefinementRejectScore = 0.22;
        private const int MaxChromeBandFraction = 5;

        public static PostprocessedPair Reject(PairInference inference, string reason)
        {
            return new PostprocessedPair
            {
                Accepted = false,
                FallbackReason = reason,
                RefinedScrollShift = 0,
                RefinementScore = 1.0
            };
        }

        public static PostprocessedPair Process(PairInference inference, FrameLuminance first, FrameLuminance second, double probabilityThreshold)
        {
            var h1 = first.Height;
            var h2 = second.Height;
            if (inference.ForwardProbability < probabilityThreshold)
            {
                return Reject(inference, "low-confidence");
            }
            if (inference.ForwardProbability < inference.ReverseProbability + 0.05)
            {
                return Reject(inference, "reverse-competitive");
            }
            if (first.Width != second.Width)
            {
                return Reject(inference, "width-mismatch");
            }

            var bottomChrome1 = (int)Math.Round(inference.FirstBottomChromeNorm * h1);
            var topChrome2 = (int)Math.Round(inference.SecondTopChromeNorm * h2);
            if (bottomChrome1 <= 0)
            {
                bottomChrome1 = (int)Math.Round(inference.FirstBottomCropNorm * h1);
            }
            if (topChrome2 <= 0)
            {
                topChrome2 = Math.Max(0, (int)Math.Round(inference.SecondTopCropNorm * h2 - inference.OverlapNorm * h2));
            }
            bottomChrome1 = Math.Clamp(bottomChrome1, 0, h1 / 2);
            topChrome2 = Math.Clamp(topChrome2, 0, h2 / 2);

            var neuralShift = (int)Math.Round(inference.ScrollShiftNorm * h2);
            if (neuralShift >= h1 - bottomChrome1 || neuralShift >= h2)
            {
                return Reject(inference, "impossible-shift");
            }

            var guardedBottomChrome = DetectBottomChrome(first, second, bottomChrome1);
            var guardedTopChrome = DetectTopChrome(first, second, topChrome2);
            bottomChrome1 = Math.Max(bottomChrome1, guardedBottomChrome);
            topChrome2 = Math.Max(topChrome2, guardedTopChrome);
            var bottomChrome2 = Math.Clamp((int)Math.Round(inference.SecondBottomChromeNorm * h2), 0, h2 / 2);
            bottomChrome2 = Math.Max(bottomChrome2, guardedBottomChrome);

            var refined = RefineShift(first, second, neuralShift, topChrome2, bottomChrome1, bottomChrome2, out var bestScore);
            if (bestScore > RefinementRejectScore)
            {
                var rejection = Reject(inference, "overlap-mismatch");
                rejection.RefinedScrollShift = refined;
                rejection.RefinementScore = bestScore;
                return rejection;
            }
            if (refined < MinScrollShift)
            {
                var rejection = Reject(inference, "zero-shift");
                rejection.RefinedScrollShift = refined;
                rejection.RefinementScore = bestScore;
                return rejection;
            }

            var seamMax = h1 - bottomChrome1;
            var seamMin = refined + topChrome2;
            seamMax = Math.Min(seamMax, h1);
            var overlap = seamMax - seamMin;
            if (overlap < MinOverlapPixels)
            {
                var rejection = Reject(inference, "insufficient-overlap");
                rejection.RefinedScrollShift = refined;
                rejection.RefinementScore = bestScore;
                return rejection;
            }

            var seam = PlaceLowEnergyCut(first, second, refined, seamMin, seamMax);
            return new PostprocessedPair
            {
                Accepted = true,
                RefinedScrollShift = refined,
                RefinementScore = bestScore,
                BottomChromeFirst = bottomChrome1,
                TopChromeSecond = topChrome2,
                OverlapPixels = overlap,
                SeamAutomatic = seam,
                SeamMin = seamMin,
                SeamMax = seamMax,
                AutomaticFirstBottomCrop = h1 - seam,
                AutomaticSecondTopCrop = seam - refined
            };
        }

        private static int DetectBottomChrome(FrameLuminance first, FrameLuminance second, int modelEstimate)
        {
            if (first.Height != second.Height)
            {
                return 0;
            }
            var height = first.Height;
            var bandLimit = Math.Max(height / MaxChromeBandFraction, modelEstimate + 8);
            var run = 0;
            for (var y = height - 1; y >= height - bandLimit && y >= 0; y--)
            {
                if (first.RowsMatch(second, y, y, 0.005))
                {
                    run++;
                }
                else
                {
                    break;
                }
            }
            return run >= 10 ? run : 0;
        }

        private static int DetectTopChrome(FrameLuminance first, FrameLuminance second, int modelEstimate)
        {
            if (first.Height != second.Height)
            {
                return 0;
            }
            var height = first.Height;
            var bandLimit = Math.Max(height / MaxChromeBandFraction, modelEstimate + 8);
            var run = 0;
            for (var y = 0; y < bandLimit && y < height; y++)
            {
                if (first.RowsMatch(second, y, y, 0.005))
                {
                    run++;
                }
                else
                {
                    break;
                }
            }
            return run >= 10 ? run : 0;
        }

        private static int RefineShift(FrameLuminance first, FrameLuminance second, int neuralShift, int topChrome2, int bottomChrome1, int bottomChrome2, out double bestScore)
        {
            var bestShift = neuralShift;
            bestScore = double.MaxValue;
            var start = Math.Max(0, neuralShift - RefinementWindow);
            var end = neuralShift + RefinementWindow;
            for (var shift = start; shift <= end; shift++)
            {
                var score = ScoreShift(first, second, shift, topChrome2, bottomChrome1, bottomChrome2);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestShift = shift;
                }
            }
            return bestShift;
        }

        private static double ScoreShift(FrameLuminance first, FrameLuminance second, int shift, int topChrome2, int bottomChrome1, int bottomChrome2)
        {
            var h1 = first.Height;
            var h2 = second.Height;
            var rowStart = Math.Max(shift + topChrome2, shift + 2);
            var rowEnd = Math.Min(h1 - bottomChrome1, shift + h2 - bottomChrome2 - 2);
            var span = rowEnd - rowStart;
            if (span < 16)
            {
                return double.MaxValue;
            }
            var step = Math.Max(1, span / 64);
            var xStep = Math.Max(2, first.Width / 320);
            double total = 0;
            var count = 0;
            for (var y1 = rowStart; y1 < rowEnd; y1 += step)
            {
                total += first.RowDifference(second, y1, y1 - shift, xStep);
                count++;
            }
            return count == 0 ? double.MaxValue : total / count;
        }

        private static int PlaceLowEnergyCut(FrameLuminance first, FrameLuminance second, int shift, int seamMin, int seamMax)
        {
            var bestRow = seamMax;
            var bestEnergy = double.MaxValue;
            for (var c1 = seamMin; c1 <= seamMax; c1++)
            {
                var c2 = c1 - shift;
                var energy = CutEnergy(first, c1) + CutEnergy(second, c2);
                if (energy < bestEnergy - 0.0001 || (Math.Abs(energy - bestEnergy) <= 0.0001 && c1 > bestRow))
                {
                    bestEnergy = energy;
                    bestRow = c1;
                }
            }
            return bestRow;
        }

        private static double CutEnergy(FrameLuminance frame, int row)
        {
            double total = 0;
            var count = 0;
            for (var y = row - 2; y <= row + 1; y++)
            {
                if (y >= 0 && y < frame.Height)
                {
                    total += frame.RowEnergy[y];
                    count++;
                }
            }
            return count == 0 ? 0 : total / count;
        }
    }
}
