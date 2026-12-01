using MergeImages.UI.Models;
using MergeImages.UI.Services;

CodingStandards.Run();

var fixtureRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Fixtures"));
var red = Path.Combine(fixtureRoot, "red.png");
var blue = Path.Combine(fixtureRoot, "blue.png");
var scrollFirst = Path.Combine(fixtureRoot, "scroll-first.png");
var scrollSecond = Path.Combine(fixtureRoot, "scroll-second.png");
var horizontalScrollFirst = Path.Combine(fixtureRoot, "horizontal-scroll-first.png");
var horizontalScrollSecond = Path.Combine(fixtureRoot, "horizontal-scroll-second.png");
if (!File.Exists(red) || !File.Exists(blue) || !File.Exists(scrollFirst) || !File.Exists(scrollSecond) || !File.Exists(horizontalScrollFirst) || !File.Exists(horizontalScrollSecond))
{
    throw new FileNotFoundException("E2E fixtures are missing");
}

var bridge = new CoreBridge();
var verticalBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.Direct));
if (PngWidth(verticalBytes) != 10 || PngHeight(verticalBytes) != 20)
{
    throw new InvalidOperationException("Unexpected vertical output size");
}

var horizontalBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Horizontal, BackgroundColorChoice.Transparent, MergeMode.Direct));
if (PngWidth(horizontalBytes) != 20 || PngHeight(horizontalBytes) != 10)
{
    throw new InvalidOperationException("Unexpected horizontal output size");
}

var scrollBytes = await bridge.MergeBytesAsync(
    new[] { scrollFirst, scrollSecond },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
if (PngWidth(scrollBytes) != 375 || Math.Abs(PngHeight(scrollBytes) - 1291) > 100)
{
    throw new InvalidOperationException($"Unexpected Scroll Stitch dimensions: {PngWidth(scrollBytes)}x{PngHeight(scrollBytes)}");
}

var horizontalScrollBytes = await bridge.MergeBytesAsync(
    new[] { horizontalScrollFirst, horizontalScrollSecond },
    new MergeOptionsViewModel(MergeDirection.Horizontal, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
if (Math.Abs(PngWidth(horizontalScrollBytes) - 1291) > 100 || PngHeight(horizontalScrollBytes) != 375)
{
    throw new InvalidOperationException($"Unexpected horizontal Scroll Stitch dimensions: {PngWidth(horizontalScrollBytes)}x{PngHeight(horizontalScrollBytes)}");
}

var reversedScrollBytes = await bridge.MergeBytesAsync(
    new[] { scrollSecond, scrollFirst },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
if (PngWidth(reversedScrollBytes) != 375 || PngHeight(reversedScrollBytes) != 1596)
{
    throw new InvalidOperationException($"Reversed scroll inputs were not preserved by direct fallback: {PngWidth(reversedScrollBytes)}x{PngHeight(reversedScrollBytes)}");
}

var fallbackBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
if (PngWidth(fallbackBytes) != 10 || PngHeight(fallbackBytes) != 20)
{
    throw new InvalidOperationException("Unrelated inputs were not preserved by direct fallback");
}

static int PngWidth(byte[] bytes) => ReadBigEndian(bytes, 16);

static int PngHeight(byte[] bytes) => ReadBigEndian(bytes, 20);

static int ReadBigEndian(byte[] bytes, int offset) =>
    (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

Console.WriteLine("desktop E2E passed");
