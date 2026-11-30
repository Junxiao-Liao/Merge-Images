using System;
using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;

namespace MergeImages.UI.Models
{

    public record ImageCardViewModel(
        Guid Id,
        string FilePath,
        Bitmap? Thumbnail,
        int Order
    );


    public enum MergeDirection
    {
        Vertical,
        Horizontal
    }

    public enum MergeMode
    {
        Direct,
        ScrollStitch
    }


    public enum BackgroundColorChoice
    {
        Transparent,
        White,
        Black
    }


    public record MergeOptionsViewModel(
        MergeDirection Direction,
        BackgroundColorChoice Background,
        MergeMode Mode = MergeMode.Direct,
        int ScrollStitchSensitivity = 35
    );


    public enum ExportFormat
    {
        PNG,
        JPEG,
        WEBP,
        BMP,
        TIFF
    }
}
