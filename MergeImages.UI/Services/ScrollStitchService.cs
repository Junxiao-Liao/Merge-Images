using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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

        public Task<PreparedScrollImages> PrepareAsync(IReadOnlyList<string> paths, bool horizontal, ScrollStitchConfidence confidence)
        {
            return Task.Run(() => Prepare(paths, horizontal, confidence));
        }

        private PreparedScrollImages Prepare(IReadOnlyList<string> paths, bool horizontal, ScrollStitchConfidence confidence)
        {
            var tempDirectory = Path.Combine(Path.GetTempPath(), "merge-images-scrollstitch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            var images = new List<Image<Rgba32>>();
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
                }

                var topCrops = new int[images.Count];
                var bottomCrops = new int[images.Count];
                var threshold = ThresholdFor(confidence);
                var onnx = CreateSession();
                for (var index = 0; index < images.Count - 1; index++)
                {
                    var first = images[index];
                    var second = images[index + 1];
                    var prediction = Infer(onnx, first, second);
                    if (prediction.Probability >= threshold && prediction.Probability >= prediction.OppositeProbability + 0.05f)
                    {
                        bottomCrops[index] = Math.Max(
                            bottomCrops[index],
                            (int)Math.Round(prediction.FirstBottomCropNorm * first.Height));
                        topCrops[index + 1] = Math.Max(
                            topCrops[index + 1],
                            (int)Math.Round(prediction.SecondTopCropNorm * second.Height));
                    }
                }

                var outputPaths = new List<string>();
                var anyCrop = topCrops.Any(value => value > 0) || bottomCrops.Any(value => value > 0);
                for (var index = 0; index < images.Count; index++)
                {
                    if (!horizontal && !anyCrop)
                    {
                        outputPaths.Add(paths[index]);
                        continue;
                    }

                    var image = images[index];
                    var top = Math.Clamp(topCrops[index], 0, image.Height - 1);
                    var bottom = Math.Clamp(bottomCrops[index], 0, image.Height - top - 1);
                    using var cropped = image.Clone(context =>
                    {
                        if (top > 0 || bottom > 0)
                        {
                            context.Crop(new Rectangle(0, top, image.Width, image.Height - top - bottom));
                        }
                    });
                    var outputPath = Path.Combine(tempDirectory, index.ToString("D4") + ".png");
                    cropped.SaveAsPng(outputPath);
                    outputPaths.Add(outputPath);
                }

                return new PreparedScrollImages(outputPaths, tempDirectory, horizontal, images);
            }
            catch
            {
                foreach (var image in images)
                {
                    image.Dispose();
                }
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, true);
                }
                throw;
            }
        }


        private static float ThresholdFor(ScrollStitchConfidence confidence)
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
                using (var output = File.Create(modelPath))
                {
                    input.CopyTo(output);
                }
                session = new InferenceSession(modelPath);
                return session;
            }
        }

        private static Prediction Infer(InferenceSession session, Image<Rgba32> first, Image<Rgba32> second)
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
            return new Prediction(
                forward.GetValueOrDefault("scroll_prob"),
                reverse.GetValueOrDefault("scroll_prob"),
                forward.GetValueOrDefault("first_bottom_crop_norm"),
                forward.GetValueOrDefault("second_top_crop_norm"));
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

        private readonly record struct Prediction(float Probability, float OppositeProbability, float FirstBottomCropNorm, float SecondTopCropNorm);
    }

    public sealed class PreparedScrollImages : IDisposable
    {
        public PreparedScrollImages(IReadOnlyList<string> paths, string tempDirectory, bool horizontal, List<Image<Rgba32>> images)
        {
            Paths = paths;
            TempDirectory = tempDirectory;
            Horizontal = horizontal;
            Images = images;
        }

        public IReadOnlyList<string> Paths { get; }
        public string TempDirectory { get; }
        public bool Horizontal { get; }
        private List<Image<Rgba32>> Images { get; }

        public void Dispose()
        {
            foreach (var image in Images)
            {
                image.Dispose();
            }
            if (Directory.Exists(TempDirectory))
            {
                Directory.Delete(TempDirectory, true);
            }
        }
    }
}
