using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using MergeImages.UI.Models;
using CoreMergeDirection = MergeImages.Core.Types.MergeDirection;

namespace MergeImages.UI.Services
{
    public sealed class MergeOutput
    {
        public required byte[] Bytes { get; init; }
        public StitchSession? Session { get; init; }
    }

    public static class StitchSessionRegistry
    {
        private static readonly object Sync = new();
        private static StitchSession? latest;
        private static DateTime latestTimestamp;

        public static void Publish(StitchSession session)
        {
            StitchSession? orphan = null;
            lock (Sync)
            {
                orphan = latest;
                latest = session;
                latestTimestamp = DateTime.UtcNow;
            }
            orphan?.Dispose();
        }

        public static StitchSession? AdoptLatest(TimeSpan maxAge)
        {
            lock (Sync)
            {
                if (latest != null && DateTime.UtcNow - latestTimestamp <= maxAge)
                {
                    var adopted = latest;
                    latest = null;
                    return adopted;
                }
                return null;
            }
        }
    }

    public class CoreBridge : ICoreBridge
    {
        private readonly ScrollStitchService scrollStitchService = new();

        public async Task<Bitmap> MergeAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            var output = await MergeDetailedAsync(orderedImagePaths, options);
            using var ms = new MemoryStream(output.Bytes);
            return new Bitmap(ms);
        }

        public async Task<byte[]> MergeBytesAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            var output = await MergeDetailedAsync(orderedImagePaths, options);
            return output.Bytes;
        }

        public Task<MergeOutput> MergeDetailedAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            return Task.Run(async () =>
            {
                if (orderedImagePaths == null || orderedImagePaths.Count == 0)
                {
                    return new MergeOutput { Bytes = Array.Empty<byte>() };
                }

                if (options.Mode == MergeMode.ScrollStitch)
                {
                    var horizontal = options.Direction == MergeDirection.Horizontal;
                    var session = await scrollStitchService.AnalyzeAsync(
                        orderedImagePaths,
                        horizontal,
                        options.ScrollStitchConfidence,
                        options.Background);
                    byte[] bytes;
                    try
                    {
                        bytes = session.Compose();
                    }
                    catch
                    {
                        session.Dispose();
                        throw;
                    }
                    StitchSessionRegistry.Publish(session);
                    return new MergeOutput { Bytes = bytes, Session = session };
                }

                var directBytes = ComposeDirect(orderedImagePaths, options);
                return new MergeOutput { Bytes = directBytes };
            });
        }

        public static byte[] ComposeDirect(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options)
        {
            var direction = options.Direction == MergeDirection.Vertical
                ? CoreMergeDirection.Vertical
                : CoreMergeDirection.Horizontal;
            return CoreMergeInvoker.Invoke(orderedImagePaths, direction, CoreMergeInvoker.ConvertBackground(options.Background));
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
