using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MergeImages.UI.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using CoreMergeDirection = MergeImages.Core.Types.MergeDirection;

namespace MergeImages.UI.Services
{
    public sealed class StitchSession : IDisposable
    {
        private readonly object sync = new();
        private readonly List<Image<Rgba32>> images;
        private readonly string tempDirectory;
        private bool disposed;

        public StitchSession(
            IReadOnlyList<string> sourcePaths,
            bool horizontal,
            ScrollStitchConfidence confidence,
            BackgroundColorChoice background,
            List<Image<Rgba32>> analysisImages,
            StitchPlan plan,
            ScrollStitchService service)
        {
            SourcePaths = sourcePaths;
            Horizontal = horizontal;
            Confidence = confidence;
            Background = background;
            images = analysisImages;
            Plan = plan;
            Service = service;
            tempDirectory = Path.Combine(Path.GetTempPath(), "merge-images-stitch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
        }

        public IReadOnlyList<string> SourcePaths { get; }
        public bool Horizontal { get; }
        public ScrollStitchConfidence Confidence { get; }
        public BackgroundColorChoice Background { get; }
        public StitchPlan Plan { get; private set; }
        public ScrollStitchService Service { get; }
        public int ImageCount => images.Count;

        public bool HasManualEdits
        {
            get
            {
                lock (sync)
                {
                    return Plan.Pairs.Any(pair => pair.Accepted && pair.SeamOffset != 0);
                }
            }
        }

        public bool CanEditSeams => !Horizontal && Plan.Pairs.Any(pair => pair.Accepted);

        public void RecomputePlanGeometry()
        {
            lock (sync)
            {
                var plan = Plan;
                for (var index = 0; index < images.Count; index++)
                {
                    var input = plan.Inputs[index];
                    var height = images[index].Height;
                    var topCrop = index == 0 ? plan.TrimmedTop : 0;
                    var bottomCrop = index == images.Count - 1 ? plan.TrimmedBottom : 0;
                    if (index > 0 && plan.Pairs[index - 1].Accepted)
                    {
                        topCrop = plan.Pairs[index - 1].CurrentSecondTopCrop;
                    }
                    if (index < plan.Pairs.Count && plan.Pairs[index].Accepted)
                    {
                        bottomCrop = plan.Pairs[index].CurrentFirstBottomCrop;
                    }
                    topCrop = Math.Clamp(topCrop, 0, height - 1);
                    bottomCrop = Math.Clamp(bottomCrop, 0, height - topCrop - 1);
                    input.AppliedTopCrop = topCrop;
                    input.AppliedBottomCrop = bottomCrop;
                    if (input.AutomaticTopCrop == 0 && input.AutomaticBottomCrop == 0)
                    {
                        input.AutomaticTopCrop = topCrop;
                        input.AutomaticBottomCrop = bottomCrop;
                    }
                }

                var anyCrop = plan.Inputs.Any(input => input.AppliedTopCrop > 0 || input.AppliedBottomCrop > 0);
                var maxWidth = images.Max(image => image.Width);
                var position = 0;
                for (var index = 0; index < images.Count; index++)
                {
                    var input = plan.Inputs[index];
                    var croppedHeight = images[index].Height - input.AppliedTopCrop - input.AppliedBottomCrop;
                    var scaledHeight = images[index].Width == maxWidth
                        ? croppedHeight
                        : (int)(croppedHeight * (double)maxWidth / images[index].Width);
                    input.OutputPosition = position;
                    input.OutputHeight = scaledHeight;
                    position += scaledHeight;
                }

                var analysisHeight = position;
                if (!anyCrop && Horizontal)
                {
                    var directWidth = 0;
                    foreach (var image in images)
                    {
                        directWidth += image.Width == maxWidth
                            ? image.Height
                            : (int)(image.Height * (double)maxWidth / image.Width);
                    }
                    plan.OutputWidth = directWidth;
                    plan.OutputHeight = maxWidth;
                }
                else if (Horizontal)
                {
                    plan.OutputWidth = analysisHeight;
                    plan.OutputHeight = maxWidth;
                }
                else
                {
                    plan.OutputWidth = maxWidth;
                    plan.OutputHeight = analysisHeight;
                }

                for (var pairIndex = 0; pairIndex < plan.Pairs.Count; pairIndex++)
                {
                    plan.Pairs[pairIndex].OutputBoundary = plan.Inputs[pairIndex + 1].OutputPosition;
                }
            }
        }

        public bool TryAdjustSeam(int pairIndex, int offset)
        {
            lock (sync)
            {
                if (pairIndex < 0 || pairIndex >= Plan.Pairs.Count)
                {
                    return false;
                }
                var pair = Plan.Pairs[pairIndex];
                if (!pair.Accepted)
                {
                    return false;
                }
                var clamped = Math.Clamp(offset, pair.SeamMinOffset, pair.SeamMaxOffset);
                if (clamped == pair.SeamOffset)
                {
                    return false;
                }
                pair.SeamOffset = clamped;
                pair.CurrentFirstBottomCrop = pair.AutomaticFirstBottomCrop - clamped;
                pair.CurrentSecondTopCrop = pair.AutomaticSecondTopCrop + clamped;
            }
            RecomputePlanGeometry();
            return true;
        }

        public int AdjustSeamBy(int pairIndex, int delta)
        {
            lock (sync)
            {
                if (pairIndex < 0 || pairIndex >= Plan.Pairs.Count)
                {
                    return 0;
                }
                var pair = Plan.Pairs[pairIndex];
                if (!pair.Accepted)
                {
                    return 0;
                }
                var target = pair.SeamOffset + delta;
                var clamped = Math.Clamp(target, pair.SeamMinOffset, pair.SeamMaxOffset);
                var applied = clamped - pair.SeamOffset;
                if (applied != 0)
                {
                    pair.SeamOffset = clamped;
                    pair.CurrentFirstBottomCrop = pair.AutomaticFirstBottomCrop - clamped;
                    pair.CurrentSecondTopCrop = pair.AutomaticSecondTopCrop + clamped;
                }
                if (applied != 0)
                {
                    RecomputePlanGeometry();
                }
                return applied;
            }
        }

        public void ResetSeam(int pairIndex)
        {
            lock (sync)
            {
                if (pairIndex < 0 || pairIndex >= Plan.Pairs.Count)
                {
                    return;
                }
                var pair = Plan.Pairs[pairIndex];
                if (!pair.Accepted || pair.SeamOffset == 0)
                {
                    return;
                }
                pair.SeamOffset = 0;
                pair.CurrentFirstBottomCrop = pair.AutomaticFirstBottomCrop;
                pair.CurrentSecondTopCrop = pair.AutomaticSecondTopCrop;
            }
            RecomputePlanGeometry();
        }

        public void ResetAll()
        {
            lock (sync)
            {
                foreach (var pair in Plan.Pairs)
                {
                    if (!pair.Accepted)
                    {
                        continue;
                    }
                    pair.SeamOffset = 0;
                    pair.CurrentFirstBottomCrop = pair.AutomaticFirstBottomCrop;
                    pair.CurrentSecondTopCrop = pair.AutomaticSecondTopCrop;
                }
            }
            RecomputePlanGeometry();
        }

        public Task<byte[]> ComposeAsync()
        {
            return Task.Run(Compose);
        }

        public byte[] Compose()
        {
            lock (sync)
            {
                if (disposed)
                {
                    throw new ObjectDisposedException(nameof(StitchSession));
                }
                var anyCrop = Plan.Inputs.Any(input => input.AppliedTopCrop > 0 || input.AppliedBottomCrop > 0);
                if (!anyCrop)
                {
                    var direction = Horizontal ? CoreMergeDirection.Horizontal : CoreMergeDirection.Vertical;
                    return CoreMergeInvoker.Invoke(SourcePaths, direction, CoreMergeInvoker.ConvertBackground(Background));
                }

                var uniformWidth = images.Select(image => image.Width).Distinct().Count() == 1;
                byte[] merged;
                if (uniformWidth)
                {
                    merged = ComposeUniformWidthVertical();
                }
                else
                {
                    var cropPaths = new List<string>();
                    for (var index = 0; index < images.Count; index++)
                    {
                        var input = Plan.Inputs[index];
                        var image = images[index];
                        var top = Math.Clamp(input.AppliedTopCrop, 0, image.Height - 1);
                        var bottom = Math.Clamp(input.AppliedBottomCrop, 0, image.Height - top - 1);
                        using var cropped = image.Clone(context =>
                        {
                            if (top > 0 || bottom > 0)
                            {
                                context.Crop(new Rectangle(0, top, image.Width, image.Height - top - bottom));
                            }
                        });
                        var cropPath = Path.Combine(tempDirectory, index.ToString("D4") + ".png");
                        cropped.SaveAsPng(cropPath);
                        cropPaths.Add(cropPath);
                    }

                    merged = CoreMergeInvoker.Invoke(cropPaths, CoreMergeDirection.Vertical, CoreMergeInvoker.ConvertBackground(Background));
                    foreach (var cropPath in cropPaths)
                    {
                        if (File.Exists(cropPath))
                        {
                            File.Delete(cropPath);
                        }
                    }
                }
                return Horizontal ? ScrollStitchService.RotateOutputCounterClockwise(merged) : merged;
            }
        }

        private byte[] ComposeUniformWidthVertical()
        {
            var width = images[0].Width;
            var crops = new (int top, int bottom)[images.Count];
            var totalHeight = 0;
            for (var index = 0; index < images.Count; index++)
            {
                var input = Plan.Inputs[index];
                var height = images[index].Height;
                var top = Math.Clamp(input.AppliedTopCrop, 0, height - 1);
                var bottom = Math.Clamp(input.AppliedBottomCrop, 0, height - top - 1);
                crops[index] = (top, bottom);
                totalHeight += height - top - bottom;
            }

            var bytesPerRow = width * 4;
            var outputBytes = new byte[totalHeight * bytesPerRow];
            var outputRow = 0;
            for (var index = 0; index < images.Count; index++)
            {
                var image = images[index];
                var (top, bottom) = crops[index];
                var keptRows = image.Height - top - bottom;
                var sourceBytes = new byte[image.Height * bytesPerRow];
                image.CopyPixelDataTo(sourceBytes);
                System.Buffer.BlockCopy(
                    sourceBytes,
                    top * bytesPerRow,
                    outputBytes,
                    outputRow * bytesPerRow,
                    keptRows * bytesPerRow);
                outputRow += keptRows;
            }

            using var output = Image.LoadPixelData<Rgba32>(outputBytes, width, totalHeight);
            using var stream = new MemoryStream();
            output.SaveAsPng(stream, new SixLabors.ImageSharp.Formats.Png.PngEncoder
            {
                CompressionLevel = SixLabors.ImageSharp.Formats.Png.PngCompressionLevel.BestSpeed
            });
            return stream.ToArray();
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed)
                {
                    return;
                }
                disposed = true;
                foreach (var image in images)
                {
                    image.Dispose();
                }
                images.Clear();
            }
            try
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, true);
                }
            }
            catch
            {
            }
        }
    }
}
