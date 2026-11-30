using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using MergeImages.UI.Models;
using Microsoft.FSharp.Collections;
using MergeImages.Core;
using BgFill = MergeImages.Core.Types.BackgroundFill;
using CoreColor = MergeImages.Core.Types.Color;
using CoreMergeDirection = MergeImages.Core.Types.MergeDirection;
using CoreImageSource = MergeImages.Core.Types.ImageSource;
using CoreMergeOptions = MergeImages.Core.Types.MergeOptions;
using CoreMergeRequest = MergeImages.Core.Types.MergeRequest;

namespace MergeImages.UI.Services
{
    public class CoreBridge : ICoreBridge
    {
        private readonly ScrollStitchService scrollStitchService = new();

        public async Task<Bitmap> MergeAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            var imageBytes = await MergeBytesAsync(orderedImagePaths, options);
            using var ms = new MemoryStream(imageBytes);
            return new Bitmap(ms);
        }

        public Task<byte[]> MergeBytesAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            return Task.Run(async () =>
            {
                if (orderedImagePaths == null || orderedImagePaths.Count == 0)
                {
                    return Array.Empty<byte>();
                }

                if (options.Mode == MergeMode.ScrollStitch)
                {
                    using var prepared = await scrollStitchService.PrepareAsync(
                        orderedImagePaths,
                        options.Direction == MergeDirection.Horizontal,
                        options.ScrollStitchSensitivity);
                    var stitchedBytes = MergeBytes(prepared.Paths, options, true);
                    return prepared.Horizontal
                        ? ScrollStitchService.RotateOutputCounterClockwise(stitchedBytes)
                        : stitchedBytes;
                }

                return MergeBytes(orderedImagePaths, options, false);
            });
        }

        private static byte[] MergeBytes(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options, bool forceVertical)
        {
            var direction = forceVertical || options.Direction == MergeDirection.Vertical
                ? CoreMergeDirection.Vertical
                : CoreMergeDirection.Horizontal;

            BgFill bg = options.Background switch
            {
                BackgroundColorChoice.Transparent => BgFill.Transparent,
                BackgroundColorChoice.White => BgFill.NewSolid(new CoreColor(255, 255, 255, 255)),
                BackgroundColorChoice.Black => BgFill.NewSolid(new CoreColor(0, 0, 0, 255)),
                _ => BgFill.Transparent
            };

            var mergeOptions = new CoreMergeOptions(direction, bg);
            var images = orderedImagePaths.Select((path, index) => new CoreImageSource(Guid.NewGuid(), path, index));
            var imagesList = ListModule.OfSeq(images);
            var request = new CoreMergeRequest(imagesList, mergeOptions);
            return MergeEngine.mergeImagesBytes(request);
        }

        public Task<bool> ExportAsync(Bitmap image, ExportFormat format, string outputPath)
        {
            try
            {
                using var fs = File.OpenWrite(outputPath);
                image.Save(fs);
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }
    }
}
