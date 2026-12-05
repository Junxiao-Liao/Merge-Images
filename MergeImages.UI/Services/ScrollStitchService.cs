using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using MergeImages.UI.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace MergeImages.UI.Services
{
    public sealed class ScrollStitchService : IDisposable
    {
        private const int InputWidth = 224;
        private const int InputHeight = 384;
        private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
        private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };
        private readonly object sessionLock = new();
        private InferenceSession? session;
        private string? modelPath;
        private string? modelHash;

        public string ModelInputShape => "first_image:1x3x384x224;second_image:1x3x384x224;geometry:1x8";

        public Task<StitchSession> AnalyzeAsync(IReadOnlyList<string> paths, bool horizontal, ScrollStitchConfidence confidence, BackgroundColorChoice background)
        {
            return Task.Run(() => Analyze(paths, horizontal, confidence, background));
        }

        private StitchSession Analyze(IReadOnlyList<string> paths, bool horizontal, ScrollStitchConfidence confidence, BackgroundColorChoice background)
        {
            var images = new List<Image<Rgba32>>();
            var luminance = new List<FrameLuminance>();
            try
            {
                foreach (var path in paths)
                {
                    var image = Image.Load<Rgba32>(path);
                    if (horizontal)
                    {
                        image.Mutate(context => context.Rotate(RotateMode.Rotate90));
                    }
                    images.Add(image);
                    luminance.Add(new FrameLuminance(image));
                }

                var onnx = CreateSession();
                var threshold = ThresholdFor(confidence);
                var plan = new StitchPlan
                {
                    SchemaVersion = StitchPlan.CurrentSchemaVersion,
                    Direction = horizontal ? "horizontal" : "vertical",
                    ModelArtifactHash = modelHash ?? string.Empty,
                    ModelVersion = modelHash != null ? "scrollstitch-fp16-" + modelHash[..12] : "unknown",
                    ModelInputShape = ModelInputShape,
                    PostprocessorVersion = StitchPostprocessor.Version,
                    PostprocessorConfigHash = StitchPostprocessor.ConfigHash,
                    Confidence = confidence.ToString().ToLowerInvariant()
                };

                var sourceInfos = new List<(int width, int height)>();
                foreach (var path in paths)
                {
                    using var probe = Image.Load<Rgba32>(path);
                    sourceInfos.Add((probe.Width, probe.Height));
                }

                for (var index = 0; index < images.Count; index++)
                {
                    plan.Inputs.Add(new StitchPlanInput
                    {
                        Index = index,
                        SourcePath = paths[index],
                        SourceWidth = sourceInfos[index].width,
                        SourceHeight = sourceInfos[index].height,
                        AnalysisWidth = images[index].Width,
                        AnalysisHeight = images[index].Height
                    });
                }

                var processed = new List<PostprocessedPair>();
                var inferences = new List<PairInference>();
                for (var index = 0; index < images.Count - 1; index++)
                {
                    var inference = Infer(onnx, images[index], images[index + 1]);
                    inferences.Add(inference);
                    var pair = StitchPostprocessor.Process(inference, luminance[index], luminance[index + 1], threshold);
                    processed.Add(pair);
                }

                EnforceSequenceConsistency(processed, inferences, images);
                if (!horizontal && processed.Any(pair => !pair.Accepted) && processed.All(pair => pair.Accepted || pair.FallbackReason is "weak_gradient_correlation" or "weak_alignment_cost" or "no_verifiable_overlap") && StitchPostprocessor.RepeatedTranslucentChrome(luminance) is { } window)
                {
                    var retry = inferences.Select((inference, index) => StitchPostprocessor.Process(inference, luminance[index], luminance[index + 1], threshold, window)).ToList();
                    if (retry.Select((pair, index) => pair.Accepted && (!processed[index].Accepted || Math.Abs(pair.RefinedScrollShift - processed[index].RefinedScrollShift) <= 2)).All(valid => valid) &&
                        luminance.Select((profile, index) =>
                        {
                            var top = index == 0 ? window.Top : retry[index - 1].AutomaticSecondTopCrop;
                            var end = index == retry.Count ? window.End : profile.Height - retry[index].AutomaticFirstBottomCrop;
                            return end - top >= 8;
                        }).All(valid => valid))
                    {
                        processed = retry;
                        plan.TrimmedTop = window.Top;
                        plan.TrimmedBottom = luminance[0].Height - window.End;
                    }
                }

                for (var index = 0; index < processed.Count; index++)
                {
                    var pair = processed[index];
                    var inference = inferences[index];
                    var firstHeight = images[index].Height;
                    var secondHeight = images[index + 1].Height;
                    var planPair = new StitchPlanPair
                    {
                        Index = index,
                        FirstInputIndex = index,
                        SecondInputIndex = index + 1,
                        ForwardProbability = inference.ForwardProbability,
                        ReverseProbability = inference.ReverseProbability,
                        ShiftAlignmentMargin = inference.ShiftAlignmentMargin,
                        PredictedFirstBottomCropNorm = inference.FirstBottomCropNorm,
                        PredictedSecondTopCropNorm = inference.SecondTopCropNorm,
                        PredictedOverlapNorm = inference.OverlapNorm,
                        PredictedScrollShiftNorm = inference.ScrollShiftNorm,
                        FirstTopChromeNorm = inference.FirstTopChromeNorm,
                        FirstBottomChromeNorm = inference.FirstBottomChromeNorm,
                        SecondTopChromeNorm = inference.SecondTopChromeNorm,
                        SecondBottomChromeNorm = inference.SecondBottomChromeNorm,
                        PredictedOverlapPixels = (int)Math.Round(inference.OverlapNorm * secondHeight),
                        PredictedScrollShiftPixels = (int)Math.Round(inference.ScrollShiftNorm * secondHeight),
                        Accepted = pair.Accepted,
                        FallbackReason = pair.FallbackReason,
                        RefinedScrollShift = pair.RefinedScrollShift,
                        SeamRefinementScore = pair.RefinementScore,
                        OverlapPixels = pair.OverlapPixels,
                        AlignmentCost = pair.AlignmentCost,
                        GradientCorrelation = pair.GradientCorrelation,
                        PeakMargin = pair.PeakMargin,
                        FeatureEnergy = pair.FeatureEnergy,
                        ConfidenceValue = pair.ConfidenceValue,
                        ConfidenceLevel = pair.ConfidenceLevel,
                        Warnings = pair.Warnings.ToArray(),
                        CanonicalFirstY = pair.CanonicalFirstY,
                        CanonicalSecondY = pair.CanonicalSecondY,
                        ValidSecondSeamMinY = pair.ValidSecondSeamMinY,
                        ValidSecondSeamMaxY = pair.ValidSecondSeamMaxY,
                        LowEnergyOffset = pair.LowEnergyOffset,
                        FloatingChromeSuspected = pair.FloatingChromeSuspected,
                        UnrecoverableStripPixels = pair.UnrecoverableStripPixels
                    };
                    if (pair.Accepted)
                    {
                        planPair.AutomaticFirstBottomCrop = pair.AutomaticFirstBottomCrop;
                        planPair.AutomaticSecondTopCrop = pair.AutomaticSecondTopCrop;
                        planPair.CurrentFirstBottomCrop = pair.AutomaticFirstBottomCrop;
                        planPair.CurrentSecondTopCrop = pair.AutomaticSecondTopCrop;
                        var seamAutomatic = firstHeight - pair.AutomaticFirstBottomCrop;
                        planPair.SeamOffset = 0;
                        planPair.SeamMinOffset = pair.SeamMin - seamAutomatic;
                        planPair.SeamMaxOffset = pair.SeamMax - seamAutomatic;
                    }
                    plan.Pairs.Add(planPair);
                }

                var sessionResult = new StitchSession(paths, horizontal, confidence, background, images, plan, this);
                sessionResult.RecomputePlanGeometry();
                return sessionResult;
            }
            catch
            {
                foreach (var image in images)
                {
                    image.Dispose();
                }
                throw;
            }
        }

        private static void EnforceSequenceConsistency(List<PostprocessedPair> pairs, List<PairInference> inferences, List<Image<Rgba32>> images)
        {
            for (var index = 0; index < pairs.Count; index++)
            {
                var pair = pairs[index];
                if (!pair.Accepted)
                {
                    continue;
                }
                if (pair.RefinedScrollShift < StitchPostprocessor.MinForwardShiftPixels ||
                    pair.OverlapPixels < StitchPostprocessor.MinOverlapRows ||
                    pair.RefinedScrollShift >= images[index + 1].Height)
                {
                    pairs[index] = RejectForSequence(inferences[index], pair, "sequence shift inconsistency");
                }
            }
            for (var pass = 0; pass < pairs.Count; pass++)
            {
                var violation = false;
                for (var frame = 0; frame < images.Count; frame++)
                {
                    var topCrop = frame > 0 && pairs[frame - 1].Accepted ? pairs[frame - 1].AutomaticSecondTopCrop : 0;
                    var bottomCrop = frame < pairs.Count && pairs[frame].Accepted ? pairs[frame].AutomaticFirstBottomCrop : 0;
                    if (topCrop + bottomCrop < images[frame].Height - 8)
                    {
                        continue;
                    }
                    violation = true;
                    var candidates = new List<int>();
                    if (frame > 0 && pairs[frame - 1].Accepted)
                    {
                        candidates.Add(frame - 1);
                    }
                    if (frame < pairs.Count && pairs[frame].Accepted)
                    {
                        candidates.Add(frame);
                    }
                    if (candidates.Count == 0)
                    {
                        break;
                    }
                    var victim = candidates
                        .OrderBy(index => inferences[index].ForwardProbability)
                        .ThenBy(index => index)
                        .First();
                    pairs[victim] = RejectForSequence(inferences[victim], pairs[victim], "sequence crop inconsistency");
                    break;
                }
                if (!violation)
                {
                    return;
                }
            }
        }

        private static PostprocessedPair RejectForSequence(PairInference inference, PostprocessedPair source, string reason)
        {
            var rejected = StitchPostprocessor.Reject(inference, reason);
            rejected.RefinedScrollShift = source.RefinedScrollShift;
            rejected.RefinementScore = source.RefinementScore;
            rejected.BottomChromeFirst = source.BottomChromeFirst;
            rejected.TopChromeSecond = source.TopChromeSecond;
            rejected.OverlapPixels = source.OverlapPixels;
            rejected.SeamAutomatic = source.SeamAutomatic;
            rejected.SeamMin = source.SeamMin;
            rejected.SeamMax = source.SeamMax;
            rejected.AlignmentCost = source.AlignmentCost;
            rejected.GradientCorrelation = source.GradientCorrelation;
            rejected.PeakMargin = source.PeakMargin;
            rejected.FeatureEnergy = source.FeatureEnergy;
            rejected.ConfidenceValue = source.ConfidenceValue;
            rejected.ConfidenceLevel = source.ConfidenceLevel;
            rejected.Warnings = source.Warnings.ToArray();
            rejected.CanonicalFirstY = source.CanonicalFirstY;
            rejected.CanonicalSecondY = source.CanonicalSecondY;
            rejected.ValidSecondSeamMinY = source.ValidSecondSeamMinY;
            rejected.ValidSecondSeamMaxY = source.ValidSecondSeamMaxY;
            rejected.LowEnergyOffset = source.LowEnergyOffset;
            rejected.FloatingChromeSuspected = source.FloatingChromeSuspected;
            rejected.UnrecoverableStripPixels = source.UnrecoverableStripPixels;
            return rejected;
        }

        public static float ThresholdFor(ScrollStitchConfidence confidence)
        {
            return confidence switch
            {
                ScrollStitchConfidence.Low => 0.85f,
                ScrollStitchConfidence.Medium => 0.55f,
                _ => 0.2f
            };
        }

        private InferenceSession CreateSession()
        {
            lock (sessionLock)
            {
                if (session != null)
                {
                    return session;
                }

                modelPath = Path.Combine(Path.GetTempPath(), "scrollstitch-fp16-" + Guid.NewGuid().ToString("N") + ".onnx");
                using var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("MergeImages.UI.scrollstitch-fp16.onnx")
                    ?? throw new InvalidOperationException("Scroll Stitch model resource is missing");
                using (var memory = new MemoryStream())
                {
                    input.CopyTo(memory);
                    modelHash = Convert.ToHexString(SHA256.HashData(memory.ToArray())).ToLowerInvariant();
                    File.WriteAllBytes(modelPath, memory.ToArray());
                }
                session = new InferenceSession(modelPath);
                return session;
            }
        }

        private static PairInference Infer(InferenceSession session, Image<Rgba32> first, Image<Rgba32> second)
        {
            using var firstInput = CreateTensor(first, out var firstTensor);
            using var secondInput = CreateTensor(second, out var secondTensor);
            using var forwardResults = session.Run(new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("first_image", firstTensor),
                NamedOnnxValue.CreateFromTensor("second_image", secondTensor),
                NamedOnnxValue.CreateFromTensor("geometry", GeometryTensor(first.Width, first.Height, second.Width, second.Height))
            });
            using var reverseResults = session.Run(new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("first_image", secondTensor),
                NamedOnnxValue.CreateFromTensor("second_image", firstTensor),
                NamedOnnxValue.CreateFromTensor("geometry", GeometryTensor(second.Width, second.Height, first.Width, first.Height))
            });
            var forward = forwardResults.ToDictionary(result => result.Name, result => result.AsEnumerable<float>().First());
            var reverse = reverseResults.ToDictionary(result => result.Name, result => result.AsEnumerable<float>().First());
            return new PairInference
            {
                ForwardProbability = forward.GetValueOrDefault("scroll_prob"),
                ReverseProbability = reverse.GetValueOrDefault("scroll_prob"),
                FirstBottomCropNorm = forward.GetValueOrDefault("first_bottom_crop_norm"),
                SecondTopCropNorm = forward.GetValueOrDefault("second_top_crop_norm"),
                OverlapNorm = forward.GetValueOrDefault("overlap_norm"),
                ScrollShiftNorm = forward.GetValueOrDefault("scroll_shift_norm"),
                ShiftAlignmentMargin = forward.GetValueOrDefault("shift_alignment_margin"),
                FirstTopChromeNorm = forward.GetValueOrDefault("first_top_chrome_norm"),
                FirstBottomChromeNorm = forward.GetValueOrDefault("first_bottom_chrome_norm"),
                SecondTopChromeNorm = forward.GetValueOrDefault("second_top_chrome_norm"),
                SecondBottomChromeNorm = forward.GetValueOrDefault("second_bottom_chrome_norm")
            };
        }

        private static Image<Rgba32> CreateTensor(Image<Rgba32> image, out DenseTensor<float> tensor)
        {
            var resized = image.Clone(context => context.Resize(InputWidth, InputHeight, KnownResamplers.Triangle));
            var data = new float[3 * InputHeight * InputWidth];
            resized.ProcessPixelRows(accessor =>
            {
                var plane = InputWidth * InputHeight;
                for (var y = 0; y < InputHeight; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    for (var x = 0; x < InputWidth; x++)
                    {
                        var pixel = row[x];
                        var index = y * InputWidth + x;
                        data[index] = (pixel.R / 255f - Mean[0]) / Std[0];
                        data[plane + index] = (pixel.G / 255f - Mean[1]) / Std[1];
                        data[plane * 2 + index] = (pixel.B / 255f - Mean[2]) / Std[2];
                    }
                }
            });
            tensor = new DenseTensor<float>(data, new[] { 1, 3, InputHeight, InputWidth });
            return resized;
        }

        private static DenseTensor<float> GeometryTensor(int firstWidth, int firstHeight, int secondWidth, int secondHeight)
        {
            var safeSecondWidth = Math.Max(1, secondWidth);
            var safeSecondHeight = Math.Max(1, secondHeight);
            var firstAspect = firstWidth / (float)Math.Max(1, firstHeight);
            var secondAspect = secondWidth / (float)safeSecondHeight;
            var widthRatio = Math.Log(firstWidth / (float)safeSecondWidth);
            var heightRatio = Math.Log(firstHeight / (float)safeSecondHeight);
            return new DenseTensor<float>(
                new[]
                {
                    (float)Math.Log(firstWidth / 800f),
                    (float)Math.Log(firstHeight / 800f),
                    (float)Math.Log(secondWidth / 800f),
                    (float)Math.Log(secondHeight / 800f),
                    (float)widthRatio,
                    (float)heightRatio,
                    (float)Math.Log(firstAspect / secondAspect),
                    (float)(Math.Abs(widthRatio) + Math.Abs(heightRatio))
                },
                new[] { 1, 8 });
        }

        public static byte[] RotateOutputCounterClockwise(byte[] bytes)
        {
            using var image = Image.Load<Rgba32>(bytes);
            image.Mutate(context => context.Rotate(RotateMode.Rotate270));
            using var output = new MemoryStream();
            image.SaveAsPng(output);
            return output.ToArray();
        }

        public void Dispose()
        {
            session?.Dispose();
            if (modelPath != null && File.Exists(modelPath))
            {
                File.Delete(modelPath);
            }
        }
    }
}
