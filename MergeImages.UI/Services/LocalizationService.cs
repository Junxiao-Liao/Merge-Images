using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using MergeImages.UI.Models;

namespace MergeImages.UI.Services
{
    public enum AppLanguage
    {
        English,
        ChineseSimplified
    }

    public sealed record LanguageOption(AppLanguage Language, string NativeName)
    {
        public override string ToString() => NativeName;
    }

    public sealed class LocalizationCatalog
    {
        private readonly bool _chinese;

        public LocalizationCatalog(AppLanguage language)
        {
            _chinese = language == AppLanguage.ChineseSimplified;
        }

        public string AppTitle => _chinese ? "图片拼接" : "Merge Images";
        public string PreviewTitle => _chinese ? "预览" : "Preview";
        public string MergeOptionsTitle => _chinese ? "合并选项" : "Merge options";
        public string LanguageLabel => _chinese ? "语言" : "Language";
        public string DirectionLabel => _chinese ? "方向" : "Direction";
        public string DirectionTooltip => _chinese ? "纵向将图片从上到下排列。横向将图片并排排列。" : "Vertical stacks images top to bottom. Horizontal places them side by side.";
        public string ModeLabel => _chinese ? "模式" : "Mode";
        public string ModeTooltip => _chinese ? "滚动拼接会去除滚动截图中的重叠内容。直接拼接会原样连接图片。" : "Scroll Stitch removes overlap in scrolling captures. Direct joins images exactly as they are.";
        public string ConfidenceLabel => _chinese ? "滚动拼接置信度" : "Scroll Stitch confidence";
        public string ConfidenceTooltip => _chinese ? "高是默认值，会拼接最多的图片对。较低级别会更早回退为直接拼接。" : "High is the default and stitches the most pairs. Lower levels fall back to direct merging sooner.";
        public string ImagesTitle => _chinese ? "图片" : "Images";
        public string ImagesInstructions => _chinese ? "按显示顺序合并。拖动手柄重新排序，或将更多图片拖入窗口。" : "Merged in the order shown. Drag the grip to reorder, or drop more images anywhere in this window.";
        public string AddImages => _chinese ? "添加图片" : "Add Images";
        public string ClearImages => _chinese ? "清空" : "Clear";
        public string ClearAllImages => _chinese ? "清空所有图片" : "Clear all images";
        public string DropImagesHere => _chinese ? "将图片拖到这里" : "Drop images here";
        public string SupportedFormatsDescription => _chinese ? "支持 PNG、JPEG、WebP、BMP 或 TIFF 格式的滚动截图和普通图片。" : "Scrolling screenshots or ordinary images in PNG, JPEG, WebP, BMP, or TIFF format.";
        public string BrowseImages => _chinese ? "浏览图片" : "Browse Images";
        public string DragToReorder => _chinese ? "拖动以重新排序" : "Drag to reorder";
        public string MergeOrder => _chinese ? "合并顺序" : "Merge order";
        public string RemoveImage => _chinese ? "移除图片" : "Remove this image";
        public string MergeInProgress => _chinese ? "正在合并图片" : "Merge in progress";
        public string SelectImagesTitle => _chinese ? "选择图片" : "Select Images";
        public string ImageFilesName => _chinese ? "图片" : "Images";
        public string ImageFileName => _chinese ? "图片" : "Image";
        public string SaveMergedImageTitle => _chinese ? "保存合并后的图片" : "Save Merged Image";
        public string AdjustSeams => _chinese ? "调整拼接缝" : "Adjust seams";
        public string AdjustSeamsTooltip => _chinese ? "显示并拖动重叠范围内的拼接缝位置" : "Show and drag seam positions within the overlap";
        public string ResetSeam => _chinese ? "重置拼接缝" : "Reset seam";
        public string ResetAll => _chinese ? "全部重置" : "Reset all";
        public string RerunAnalysis => _chinese ? "重新分析" : "Re-run analysis";
        public string Diagnostics => _chinese ? "诊断" : "Diagnostics";
        public string Recomposing => _chinese ? "正在重新合成..." : "Recomposing...";
        public string SaveAs => _chinese ? "另存为" : "Save As";
        public string Back => _chinese ? "返回" : "Back";
        public string Vertical => _chinese ? "纵向" : "Vertical";
        public string Horizontal => _chinese ? "横向" : "Horizontal";
        public string Direct => _chinese ? "直接拼接" : "Direct";
        public string ScrollStitch => _chinese ? "滚动拼接" : "Scroll Stitch";
        public string Low => _chinese ? "低" : "Low";
        public string Medium => _chinese ? "中" : "Medium";
        public string High => _chinese ? "高" : "High";
        public string MergeFailure => _chinese ? "无法完成合并。请检查图片文件是否可读，然后重试。" : "The merge could not be completed. Check that the image files are readable and try again.";
        public string ManualEditsNotSaved => _chinese ? "手动修改尚未保存" : "Manual edits not saved";
        public string HorizontalSeamEditingUnavailable => _chinese ? "横向拼接缝编辑不可用" : "Horizontal seam editing unavailable";
        public string FallbackPairsConcatenated => _chinese ? "回退图片对已直接拼接" : "Fallback pairs concatenated directly";
        public string DirectFallbackNotStitched => _chinese ? "直接回退 - 未拼接" : "direct fallback - not stitched";

        public string StatusText(bool merging, int imageCount)
        {
            if (merging) return _chinese ? "正在合并图片…" : "Merging images…";
            return imageCount switch
            {
                0 => _chinese ? "请至少添加两张图片。" : "Add at least two images to merge.",
                1 => _chinese ? "请再添加至少一张图片。" : "Add at least one more image to merge.",
                _ => _chinese ? $"{imageCount} 张图片可以合并。" : $"{imageCount} images ready to merge."
            };
        }

        public string MergeButtonText(int imageCount)
        {
            return imageCount switch
            {
                0 => _chinese ? "合并图片" : "Merge Images",
                1 => _chinese ? "合并 1 张图片" : "Merge 1 Image",
                _ => _chinese ? $"合并 {imageCount} 张图片" : $"Merge {imageCount} Images"
            };
        }

        public string ModeHelpText(bool scrollStitch)
        {
            if (scrollStitch)
            {
                return _chinese
                    ? "滚动拼接会检测滚动截图中的重叠部分并进行拼接。不匹配的输入会直接拼接。"
                    : "Scroll Stitch detects overlap in scrolling captures and stitches them. Inputs that do not match are merged directly.";
            }
            return _chinese ? "直接拼接模式按顺序原样连接图片。" : "Direct mode joins images in order exactly as they are.";
        }

        public string DirectionName(MergeDirection direction)
        {
            return direction == MergeDirection.Vertical ? Vertical : Horizontal;
        }

        public string ModeName(MergeMode mode)
        {
            return mode == MergeMode.ScrollStitch ? ScrollStitch : Direct;
        }

        public string ConfidenceName(ScrollStitchConfidence confidence)
        {
            return confidence switch
            {
                ScrollStitchConfidence.Low => Low,
                ScrollStitchConfidence.Medium => Medium,
                _ => High
            };
        }

        public string SeamFallbackLabel(int pairIndex, string? reason)
        {
            return _chinese
                ? $"图片对 {pairIndex + 1}：直接回退（{reason ?? "unknown"}）"
                : $"pair {pairIndex + 1}: direct fallback ({reason ?? "unknown"})";
        }

        public string SeamLabel(int pairIndex, int offset)
        {
            return _chinese
                ? $"图片对 {pairIndex + 1}：拼接缝偏移 {offset}px"
                : $"pair {pairIndex + 1}: seam offset {offset}px";
        }

        public string OverlaySeamLabel(int pairIndex, int offset)
        {
            var suffix = offset == 0 ? string.Empty : $" {(offset > 0 ? "+" : string.Empty)}{offset}px";
            return (_chinese ? $"拼接缝 {pairIndex + 1}" : $"seam {pairIndex + 1}") + suffix;
        }

        public string OverlayRangeLabel(double min, double max)
        {
            return _chinese ? $"范围 [{min:0}..{max:0}]" : $"range [{min:0}..{max:0}]";
        }

        public string DiagnosticsSchema(int schemaVersion, string direction, int width, int height)
        {
            return _chinese
                ? $"架构 v{schemaVersion} | 方向 {direction} | 输出 {width}x{height}"
                : $"schema v{schemaVersion} | direction {direction} | output {width}x{height}";
        }

        public string DiagnosticsModel(string modelVersion, string postprocessorVersion, string confidence)
        {
            return _chinese
                ? $"模型 {modelVersion} | 后处理器 v{postprocessorVersion} | 置信度 {confidence}"
                : $"model {modelVersion} | postprocessor v{postprocessorVersion} | confidence {confidence}";
        }

        public string DiagnosticsModelHash(string hash)
        {
            return _chinese ? $"模型 sha256 {hash}" : $"model sha256 {hash}";
        }

        public string DiagnosticsInput(int index, int sourceWidth, int sourceHeight, int analysisWidth, int analysisHeight, int topCrop, int bottomCrop, int outputY, int outputHeight)
        {
            return _chinese
                ? $"输入 {index}：源 {sourceWidth}x{sourceHeight} 分析 {analysisWidth}x{analysisHeight} 裁剪 上 {topCrop} 下 {bottomCrop} 输出 y {outputY} 高 {outputHeight}"
                : $"input {index}: source {sourceWidth}x{sourceHeight} analysis {analysisWidth}x{analysisHeight} crop top {topCrop} bottom {bottomCrop} output y {outputY} h {outputHeight}";
        }

        public string DiagnosticsAcceptedPair(int index, double forward, double reverse, int shift, int neuralShift, int overlap, double score, int firstCrop, int secondCrop, int minOffset, int maxOffset, int offset)
        {
            return _chinese
                ? $"图片对 {index}：已接受 正向 {forward:F3} 反向 {reverse:E1} 位移 {shift}px（神经 {neuralShift}px）重叠 {overlap}px 分数 {score:F4} 裁剪 {firstCrop}/{secondCrop} 拼接缝 [{minOffset},{maxOffset}] 偏移 {offset}"
                : $"pair {index}: accepted fwd {forward:F3} rev {reverse:E1} shift {shift}px (neural {neuralShift}px) overlap {overlap}px score {score:F4} crops {firstCrop}/{secondCrop} seam [{minOffset},{maxOffset}] offset {offset}";
        }

        public string DiagnosticsFallbackPair(int index, string? reason, double forward, double reverse)
        {
            return _chinese
                ? $"图片对 {index}：回退（{reason}）正向 {forward:F3} 反向 {reverse:E1}"
                : $"pair {index}: FALLBACK ({reason}) fwd {forward:F3} rev {reverse:E1}";
        }
    }

    public sealed class LocalizationService : ObservableObject
    {
        private static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MergeImages",
            "language.txt");

        private AppLanguage _language;
        private LocalizationCatalog _catalog;

        public LocalizationService()
            : this(LoadLanguage())
        {
        }

        public LocalizationService(AppLanguage language)
        {
            _language = language;
            _catalog = new LocalizationCatalog(language);
        }

        public IReadOnlyList<LanguageOption> AvailableLanguages { get; } = new[]
        {
            new LanguageOption(AppLanguage.English, "English"),
            new LanguageOption(AppLanguage.ChineseSimplified, "简体中文")
        };

        public AppLanguage Language
        {
            get => _language;
            private set
            {
                if (SetProperty(ref _language, value))
                {
                    Catalog = new LocalizationCatalog(value);
                }
            }
        }

        public LocalizationCatalog Catalog
        {
            get => _catalog;
            private set => SetProperty(ref _catalog, value);
        }

        public void SetLanguage(AppLanguage language)
        {
            if (Language == language) return;
            Language = language;
            SaveLanguage(language);
        }

        private static AppLanguage LoadLanguage()
        {
            try
            {
                if (File.Exists(SettingsFile))
                {
                    var stored = File.ReadAllText(SettingsFile).Trim();
                    if (stored == "zh-CN") return AppLanguage.ChineseSimplified;
                    if (stored == "en") return AppLanguage.English;
                }
            }
            catch
            {
            }
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
                ? AppLanguage.ChineseSimplified
                : AppLanguage.English;
        }

        private static void SaveLanguage(AppLanguage language)
        {
            try
            {
                var directory = Path.GetDirectoryName(SettingsFile);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(SettingsFile, language == AppLanguage.ChineseSimplified ? "zh-CN" : "en");
            }
            catch
            {
            }
        }
    }
}
