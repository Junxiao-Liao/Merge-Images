using MergeImages.UI.Models;
using MergeImages.UI.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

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

var englishCatalog = new LocalizationCatalog(AppLanguage.English);
var chineseCatalog = new LocalizationCatalog(AppLanguage.ChineseSimplified);
if (englishCatalog.MergeOptionsTitle != "Merge options" || chineseCatalog.MergeOptionsTitle != "合并选项")
{
    throw new InvalidOperationException("Localization catalog static strings are incorrect");
}
if (englishCatalog.MergeButtonText(2) != "Merge 2 Images" || chineseCatalog.MergeButtonText(2) != "合并 2 张图片")
{
    throw new InvalidOperationException("Localization catalog interpolation is incorrect");
}
if (englishCatalog.DirectionName(MergeDirection.Horizontal) != "Horizontal" || chineseCatalog.DirectionName(MergeDirection.Horizontal) != "横向")
{
    throw new InvalidOperationException("Localization catalog enum labels are incorrect");
}
if (!chineseCatalog.SeamFallbackLabel(0, "width_mismatch").Contains("直接回退") || !englishCatalog.DiagnosticsFallbackPair(0, "width_mismatch", 0.1, 0.2).Contains("FALLBACK"))
{
    throw new InvalidOperationException("Localization catalog diagnostics are incorrect");
}
Console.WriteLine("localization catalogs passed");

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

Console.WriteLine("baseline behavior passed");

var chromeFrames = Enumerable.Range(1, 4).Select(index => Path.Combine(fixtureRoot, $"translucent-chrome-frame-{index}.png")).ToArray();
var chromeOutput = await bridge.MergeDetailedAsync(chromeFrames, new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
using (var chromeSession = chromeOutput.Session ?? throw new InvalidOperationException("Missing translucent chrome stitch session"))
{
    var chromePlan = chromeSession.Plan;
    if (PngWidth(chromeOutput.Bytes) != 1290 || PngHeight(chromeOutput.Bytes) != 6634 ||
        !chromePlan.Pairs.All(pair => pair.Accepted) || !chromePlan.Pairs.Select(pair => pair.RefinedScrollShift).SequenceEqual(new[] { 1520, 1560, 1530 }) ||
        chromePlan.Inputs[0].AppliedTopCrop != 323 || chromePlan.Inputs[^1].AppliedBottomCrop != 449)
    {
        throw new InvalidOperationException("Translucent chrome recovery produced the wrong output: " + chromePlan.ToJson());
    }
}
Console.WriteLine("translucent chrome recovery passed");

var detailed = await bridge.MergeDetailedAsync(
    new[] { scrollFirst, scrollSecond },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
var planSession = detailed.Session ?? throw new InvalidOperationException("Scroll Stitch session is missing");
var plan = planSession.Plan;
if (plan.SchemaVersion != StitchPlan.CurrentSchemaVersion)
{
    throw new InvalidOperationException("Stitch plan schema version mismatch");
}
if (plan.ModelArtifactHash.Length != 64 || string.IsNullOrEmpty(plan.PostprocessorVersion) || string.IsNullOrEmpty(plan.ModelInputShape))
{
    throw new InvalidOperationException("Stitch plan diagnostics are incomplete");
}
if (plan.Direction != "vertical" || plan.Inputs.Count != 2 || plan.Pairs.Count != 1)
{
    throw new InvalidOperationException("Stitch plan structure mismatch");
}
if (plan.OutputWidth != PngWidth(detailed.Bytes) || plan.OutputHeight != PngHeight(detailed.Bytes))
{
    throw new InvalidOperationException($"Plan dimensions {plan.OutputWidth}x{plan.OutputHeight} do not match composed output {PngWidth(detailed.Bytes)}x{PngHeight(detailed.Bytes)}");
}
if (plan.Inputs[0].OutputPosition != 0 || plan.Inputs[1].OutputPosition <= 0 || plan.Inputs[0].SourceWidth != 375 || plan.Inputs[0].AnalysisWidth != 375)
{
    throw new InvalidOperationException("Stitch plan input geometry is inconsistent");
}
var forwardPair = plan.Pairs[0];
if (!forwardPair.Accepted || forwardPair.FallbackReason != null)
{
    throw new InvalidOperationException("Forward scroll pair should be accepted");
}
if (forwardPair.RefinedScrollShift <= 0 || forwardPair.PredictedOverlapPixels <= 0 || forwardPair.SeamMinOffset > 0 || forwardPair.SeamMaxOffset < 0)
{
    throw new InvalidOperationException("Forward pair diagnostics are inconsistent");
}
if (forwardPair.OutputBoundary != plan.Inputs[1].OutputPosition)
{
    throw new InvalidOperationException("Pair output boundary does not match input positions");
}
if (string.IsNullOrWhiteSpace(plan.ToJson()))
{
    throw new InvalidOperationException("Stitch plan JSON serialization failed");
}
planSession.Dispose();

var reversedDetailed = await bridge.MergeDetailedAsync(
    new[] { scrollSecond, scrollFirst },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
var reversedPlan = reversedDetailed.Session?.Plan ?? throw new InvalidOperationException("Missing reversed session");
if (reversedPlan.Pairs[0].Accepted || reversedPlan.Pairs[0].FallbackReason == null)
{
    throw new InvalidOperationException("Reversed pair must be marked as fallback with a reason");
}
if (reversedPlan.Inputs.Any(input => input.AppliedTopCrop != 0 || input.AppliedBottomCrop != 0))
{
    throw new InvalidOperationException("Fallback inputs must not be cropped");
}
reversedDetailed.Session?.Dispose();

Console.WriteLine("stitch plan metadata passed");

var directVerticalBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.Direct));
if (!directVerticalBytes.SequenceEqual(fallbackBytes))
{
    throw new InvalidOperationException("Vertical fallback is not byte-exact versus direct merge");
}
var directReversedBytes = await bridge.MergeBytesAsync(
    new[] { scrollSecond, scrollFirst },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.Direct));
if (!directReversedBytes.SequenceEqual(reversedScrollBytes))
{
    throw new InvalidOperationException("Reversed fallback is not byte-exact versus direct merge");
}
var directHorizontalBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Horizontal, BackgroundColorChoice.Transparent, MergeMode.Direct));
var horizontalFallbackBytes = await bridge.MergeBytesAsync(
    new[] { red, blue },
    new MergeOptionsViewModel(MergeDirection.Horizontal, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
if (!directHorizontalBytes.SequenceEqual(horizontalFallbackBytes))
{
    throw new InvalidOperationException("Horizontal fallback is not byte-exact versus direct merge");
}

Console.WriteLine("exact direct fallback passed");

var horizontalDetailed = await bridge.MergeDetailedAsync(
    new[] { horizontalScrollFirst, horizontalScrollSecond },
    new MergeOptionsViewModel(MergeDirection.Horizontal, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
var horizontalSession = horizontalDetailed.Session ?? throw new InvalidOperationException("Horizontal session missing");
if (horizontalSession.CanEditSeams)
{
    throw new InvalidOperationException("Horizontal seam editing must remain disabled");
}
if (horizontalSession.Plan.Direction != "horizontal" || horizontalSession.Plan.Inputs[0].AnalysisWidth == horizontalSession.Plan.Inputs[0].SourceWidth)
{
    throw new InvalidOperationException("Horizontal analysis-space rotation metadata is wrong");
}
horizontalSession.Dispose();

var mixedDetailed = await bridge.MergeDetailedAsync(
    new[] { scrollFirst, scrollSecond, blue },
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
var mixedSession = mixedDetailed.Session ?? throw new InvalidOperationException("Mixed session missing");
if (!mixedSession.Plan.Pairs[0].Accepted || mixedSession.Plan.Pairs[1].Accepted)
{
    throw new InvalidOperationException("Mixed sequence pair acceptance is wrong");
}
if (mixedSession.Plan.Inputs[1].AppliedBottomCrop != 0 || mixedSession.Plan.Inputs[2].AppliedTopCrop != 0)
{
    throw new InvalidOperationException("Fallback boundary must not crop either neighbor");
}
mixedSession.Dispose();

Console.WriteLine("horizontal and mixed-sequence invariants passed");

var synthDir = Path.Combine(Path.GetTempPath(), "merge-images-e2e-synth");
SyntheticScrollFixture.Generate(synthDir, 390, 800, 2400, 500, 3, 48, 96);
var synthPaths = new[] { 1, 2, 3 }.Select(index => Path.Combine(synthDir, $"frame-{index}.png")).ToArray();
var synthDetailed = await bridge.MergeDetailedAsync(
    synthPaths,
    new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
var synthSession = synthDetailed.Session ?? throw new InvalidOperationException("Synthetic session is missing");
var synthPlan = synthSession.Plan;
if (synthPlan.Pairs.Count != 2 || synthPlan.Pairs.Any(pair => !pair.Accepted))
{
    throw new InvalidOperationException($"Synthetic three-frame sequence should produce two accepted pairs: {string.Join('|', synthPlan.Pairs.Select(pair => $"{pair.Index}:{pair.FallbackReason}:rs{pair.RefinedScrollShift}:ps{pair.PredictedScrollShiftPixels}:po{pair.PredictedOverlapPixels}:bc{pair.PredictedFirstBottomCropNorm:F3},{pair.FirstBottomChromeNorm:F3}:tc{pair.PredictedSecondTopCropNorm:F3},{pair.SecondTopChromeNorm:F3}:ac{pair.AlignmentCost:F3}:gc{pair.GradientCorrelation:F3}:pm{pair.PeakMargin:F3}:fe{pair.FeatureEnergy:F3}:fp{pair.ForwardProbability:F3}"))}");
}
if (PngWidth(synthDetailed.Bytes) != 390 || PngHeight(synthDetailed.Bytes) != 1800)
{
    throw new InvalidOperationException($"Synthetic sequence dimensions wrong: {PngWidth(synthDetailed.Bytes)}x{PngHeight(synthDetailed.Bytes)}");
}
if (synthPlan.OutputHeight != 1800 || synthPlan.Pairs[0].RefinedScrollShift != 500 || synthPlan.Pairs[1].RefinedScrollShift != 500)
{
    throw new InvalidOperationException("Synthetic plan geometry is inaccurate");
}

Console.WriteLine("synthetic three-frame automatic case passed");

var automaticBytes = synthDetailed.Bytes;
var initialMarkers = CountMarkers(automaticBytes);
if (initialMarkers.red != 420 || initialMarkers.green != 420 || initialMarkers.blue != 0)
{
    throw new InvalidOperationException($"Unexpected initial watermark distribution {initialMarkers}");
}

var editablePair = synthPlan.Pairs[0];
var targetOffset = editablePair.SeamMinOffset;
if (!synthSession.TryAdjustSeam(0, targetOffset - 1000))
{
    throw new InvalidOperationException("Seam adjustment was not applied");
}
if (editablePair.SeamOffset != editablePair.SeamMinOffset)
{
    throw new InvalidOperationException("Seam offset was not clamped to the valid range");
}
var firstCropBefore = editablePair.AutomaticFirstBottomCrop - editablePair.SeamMinOffset;
var secondCropBefore = editablePair.AutomaticSecondTopCrop + editablePair.SeamMinOffset;
if (editablePair.CurrentFirstBottomCrop != firstCropBefore || editablePair.CurrentSecondTopCrop != secondCropBefore)
{
    throw new InvalidOperationException("Coupled crop adjustment is inconsistent");
}
var adjustedBytes = await synthSession.ComposeAsync();
if (PngWidth(adjustedBytes) != 390 || PngHeight(adjustedBytes) != 1800)
{
    throw new InvalidOperationException("Seam adjustment must not change output dimensions");
}
var minMarkers = CountMarkers(adjustedBytes);
if (minMarkers.red != 0 || minMarkers.green != 840 || minMarkers.blue != 0)
{
    throw new InvalidOperationException($"Seam adjustment did not reattribute overlap content deterministically {minMarkers}");
}
if (adjustedBytes.SequenceEqual(automaticBytes))
{
    throw new InvalidOperationException("Adjusted composition should differ from automatic composition");
}
if (!synthSession.HasManualEdits)
{
    throw new InvalidOperationException("Manual edit state was not tracked");
}

synthSession.TryAdjustSeam(0, editablePair.SeamMaxOffset + 1000);
if (editablePair.SeamOffset != editablePair.SeamMaxOffset)
{
    throw new InvalidOperationException("Seam offset was not clamped to maximum");
}
var maxBytes = await synthSession.ComposeAsync();
var maxMarkers = CountMarkers(maxBytes);
if (maxMarkers.red != 420 || maxMarkers.green != 420 || maxMarkers.blue != 0)
{
    throw new InvalidOperationException($"Max-seam watermark distribution wrong {maxMarkers}");
}

synthSession.ResetSeam(0);
var resetBytes = await synthSession.ComposeAsync();
if (!resetBytes.SequenceEqual(automaticBytes))
{
    throw new InvalidOperationException("Reset seam did not restore the automatic composition byte-exactly");
}

synthSession.TryAdjustSeam(0, editablePair.SeamMaxOffset);
synthSession.TryAdjustSeam(1, synthPlan.Pairs[1].SeamMinOffset);
synthSession.ResetAll();
var resetAllBytes = await synthSession.ComposeAsync();
if (!resetAllBytes.SequenceEqual(automaticBytes))
{
    throw new InvalidOperationException("Reset all did not restore the automatic composition byte-exactly");
}
if (synthSession.HasManualEdits)
{
    throw new InvalidOperationException("Manual edit state was not cleared after reset");
}
synthSession.Dispose();

Console.WriteLine("seam adjustment determinism passed");

var mobileFrames = new[] { 1, 2, 3 }.Select(index => Path.Combine(fixtureRoot, $"mobile-comment-frame-{index}.png")).ToArray();
var mobileReference = Path.Combine(fixtureRoot, "mobile-comment-reference.png");
var mobileJson = Path.Combine(fixtureRoot, "mobile-comment-fixture.json");
if (mobileFrames.All(File.Exists) && File.Exists(mobileReference))
{
    var mobileDetailed = await bridge.MergeDetailedAsync(
        mobileFrames,
        new MergeOptionsViewModel(MergeDirection.Vertical, BackgroundColorChoice.Transparent, MergeMode.ScrollStitch));
    var mobileSession = mobileDetailed.Session ?? throw new InvalidOperationException("Mobile session is missing");
    using var referenceImage = Image.Load<Rgba32>(mobileReference);
    var heightError = Math.Abs(PngHeight(mobileDetailed.Bytes) - referenceImage.Height);
    if (PngWidth(mobileDetailed.Bytes) != referenceImage.Width || heightError > 12)
    {
        throw new InvalidOperationException($"Mobile reference mismatch: output {PngWidth(mobileDetailed.Bytes)}x{PngHeight(mobileDetailed.Bytes)} versus reference {referenceImage.Width}x{referenceImage.Height}");
    }
    if (PngHeight(mobileDetailed.Bytes) == referenceImage.Height)
    {
        using var composedImage = Image.Load<Rgba32>(mobileDetailed.Bytes);
        var stride = referenceImage.Width * 4;
        var composedBytes = new byte[referenceImage.Height * stride];
        var referenceBytes = new byte[referenceImage.Height * stride];
        composedImage.CopyPixelDataTo(composedBytes);
        referenceImage.CopyPixelDataTo(referenceBytes);
        long differentPixels = 0;
        for (var index = 0; index < referenceBytes.Length; index += 4)
        {
            if (composedBytes[index] != referenceBytes[index] || composedBytes[index + 1] != referenceBytes[index + 1] || composedBytes[index + 2] != referenceBytes[index + 2])
            {
                differentPixels++;
            }
        }
        var totalPixels = (long)referenceImage.Width * referenceImage.Height;
        if (differentPixels * 1000 > totalPixels)
        {
            throw new InvalidOperationException($"Mobile reference pixel divergence too high: {differentPixels}/{totalPixels}");
        }
        Console.WriteLine($"mobile reference pixel parity: {differentPixels}/{totalPixels} differing");
    }
    if (mobileSession.Plan.Pairs.Any(pair => !pair.Accepted))
    {
        throw new InvalidOperationException("Mobile fixture pairs should all be accepted");
    }
    var minBoundary = mobileSession.Plan.Pairs.Min(pair => pair.OutputBoundary);
    var maxBoundary = mobileSession.Plan.Pairs.Max(pair => pair.OutputBoundary);
    if (minBoundary <= 0 || maxBoundary >= PngHeight(mobileDetailed.Bytes))
    {
        throw new InvalidOperationException("Mobile seam boundaries are outside the output");
    }
    if (File.Exists(mobileJson))
    {
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(mobileJson));
        var capture = document.RootElement.GetProperty("capture_model");
        var scrollOffsets = capture.GetProperty("scroll_offsets_px").EnumerateArray().Select(element => element.GetInt32()).ToArray();
        var topChromes = capture.GetProperty("top_chrome_px").EnumerateArray().Select(element => element.GetInt32()).ToArray();
        for (var pairIndex = 0; pairIndex < scrollOffsets.Length - 1; pairIndex++)
        {
            var expectedShift = (scrollOffsets[pairIndex + 1] - scrollOffsets[pairIndex]) + (topChromes[pairIndex] - topChromes[pairIndex + 1]);
            var refined = mobileSession.Plan.Pairs[pairIndex].RefinedScrollShift;
            if (Math.Abs(refined - expectedShift) > 8)
            {
                throw new InvalidOperationException($"Mobile pair {pairIndex} refined shift {refined} deviates from ground truth {expectedShift}");
            }
        }
        Console.WriteLine("mobile ground-truth shift accuracy passed");
    }
    mobileSession.Dispose();
    Console.WriteLine("mobile-comment three-frame case passed");
}
else
{
    Console.WriteLine("mobile-comment fixtures absent; skipped (synthetic coverage active)");
}

Console.WriteLine("desktop E2E passed");

static int PngWidth(byte[] bytes) => ReadBigEndian(bytes, 16);

static int PngHeight(byte[] bytes) => ReadBigEndian(bytes, 20);

static int ReadBigEndian(byte[] bytes, int offset) =>
    (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

static (int red, int green, int blue) CountMarkers(byte[] bytes)
{
    using var image = Image.Load<Rgba32>(bytes);
    var red = 0;
    var green = 0;
    var blue = 0;
    image.ProcessPixelRows(accessor =>
    {
        for (var y = 0; y < image.Height; y++)
        {
            var span = accessor.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++)
            {
                var pixel = span[x];
                if (pixel.R > 200 && pixel.G < 90 && pixel.B < 90)
                {
                    red++;
                }
                else if (pixel.G > 180 && pixel.R < 90 && pixel.B < 90)
                {
                    green++;
                }
                else if (pixel.B > 200 && pixel.R < 110 && pixel.G < 110)
                {
                    blue++;
                }
            }
        }
    });
    return (red, green, blue);
}

public static class SyntheticScrollFixture
{
    public static void Generate(string directory, int width, int viewportHeight, int contentHeight, int shift, int frameCount, int topChrome, int bottomChrome)
    {
        Directory.CreateDirectory(directory);
        var random = new Random(12345);
        var rows = new List<(int y, int x, int w, int h, byte shade)>();
        var y = 20;
        while (y < contentHeight - 30)
        {
            var barHeight = random.Next(8, 20);
            var barWidth = random.Next(width / 3, width - 60);
            var x = random.Next(10, 50);
            rows.Add((y, x, barWidth, barHeight, (byte)random.Next(150, 230)));
            if (random.NextDouble() < 0.3)
            {
                rows.Add((y + barHeight + 4, x, random.Next(width / 4, width - 80), barHeight, (byte)random.Next(150, 230)));
                y += barHeight + 4;
            }
            y += barHeight + random.Next(10, 34);
        }

        var watermarkRows = new[] { shift + 30, 2 * shift + 30 };
        for (var frame = 0; frame < frameCount; frame++)
        {
            using var image = new Image<Rgba32>(width, viewportHeight, new Rgba32(18, 18, 20));
            var offset = frame * shift;
            image.ProcessPixelRows(accessor =>
            {
                for (var row = 0; row < viewportHeight; row++)
                {
                    var span = accessor.GetRowSpan(row);
                    if (row < topChrome)
                    {
                        for (var x = 0; x < width; x++)
                        {
                            span[x] = new Rgba32(30, 30, 34);
                        }
                        if (row >= topChrome - 6 && row < topChrome - 2)
                        {
                            for (var x = 20; x < width - 20; x++)
                            {
                                span[x] = new Rgba32(200, 200, 210);
                            }
                        }
                        continue;
                    }
                    if (row >= viewportHeight - bottomChrome)
                    {
                        for (var x = 0; x < width; x++)
                        {
                            span[x] = new Rgba32(38, 36, 40);
                        }
                        if (row < viewportHeight - bottomChrome + 22 && row >= viewportHeight - bottomChrome + 6)
                        {
                            for (var x = 30; x < width - 90; x++)
                            {
                                span[x] = new Rgba32(90, 88, 96);
                            }
                        }
                        continue;
                    }
                    var contentY = offset + (row - topChrome);
                    foreach (var bar in rows)
                    {
                        if (contentY >= bar.y && contentY < bar.y + bar.h)
                        {
                            for (var x = bar.x; x < Math.Min(width, bar.x + bar.w); x++)
                            {
                                span[x] = new Rgba32(bar.shade, bar.shade, (byte)(bar.shade + 6));
                            }
                        }
                    }
                    foreach (var watermarkY in watermarkRows)
                    {
                        if (contentY >= watermarkY && contentY < watermarkY + 14)
                        {
                            for (var x = width - 90; x < width - 60; x++)
                            {
                                span[x] = frame switch
                                {
                                    0 => new Rgba32(240, 40, 40),
                                    1 => new Rgba32(40, 220, 40),
                                    _ => new Rgba32(60, 60, 240)
                                };
                            }
                        }
                    }
                    for (var x = 0; x < width; x++)
                    {
                        var noise = ContentNoise(x, contentY);
                        var pixel = span[x];
                        span[x] = new Rgba32(
                            (byte)Math.Clamp(pixel.R + noise, 0, 255),
                            (byte)Math.Clamp(pixel.G + noise, 0, 255),
                            (byte)Math.Clamp(pixel.B + noise, 0, 255),
                            pixel.A);
                    }
                }
            });
            image.SaveAsPng(Path.Combine(directory, $"frame-{frame + 1}.png"));
        }
    }

    private static int ContentNoise(int x, int contentY)
    {
        unchecked
        {
            var ux = (uint)x;
            var uy = (uint)contentY;
            var value = (ux * 374761393u + uy * 668265263u) ^ (ux * uy * 2246822519u);
            value = (value ^ (value >> 13)) * 1274126177u;
            value ^= value >> 16;
            return (int)(value % 33u) - 16;
        }
    }
}
