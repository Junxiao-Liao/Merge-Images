using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using MergeImages.UI.Models;

namespace MergeImages.UI.Services
{

    public interface ICoreBridge
    {
        Task<Bitmap> MergeAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options);
        Task<byte[]> MergeBytesAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options);
        Task<MergeOutput> MergeDetailedAsync(IReadOnlyList<string> orderedImagePaths, MergeOptionsViewModel options);
        Task<bool> ExportAsync(Bitmap image, ExportFormat format, string outputPath);
    }
}
