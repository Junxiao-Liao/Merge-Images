using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MergeImages.UI.Models;
using MergeImages.UI.Services;

namespace MergeImages.UI.ViewModels
{
    public sealed record MergeModeOption(MergeMode Mode, string Label)
    {
        public override string ToString() => Label;
    }

    public partial class MainViewModel : ViewModelBase, IMainViewModel
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tif", ".tiff"
        };

        private readonly IDialogService _dialogService;
        private readonly IThumbnailService _thumbnailService;
        private readonly INavigationService _navigationService;
        private readonly ICoreBridge _coreBridge;

        public ObservableCollection<ImageCardViewModel> ImageCards { get; } = new();

        [ObservableProperty]
        private MergeOptionsViewModel _options = new(
            MergeDirection.Vertical,
            BackgroundColorChoice.Transparent,
            MergeMode.ScrollStitch,
            ScrollStitchConfidence.High);

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(MergeCommand))]
        [NotifyCanExecuteChangedFor(nameof(SelectImagesCommand))]
        [NotifyCanExecuteChangedFor(nameof(RemoveImageCommand))]
        [NotifyCanExecuteChangedFor(nameof(ClearAllImagesCommand))]
        private bool _isMerging;

        [ObservableProperty]
        private string? _mergeError;

        public IReadOnlyList<MergeDirection> AvailableDirections { get; } = Enum.GetValues<MergeDirection>();

        public IReadOnlyList<MergeModeOption> AvailableModes { get; } = new[]
        {
            new MergeModeOption(MergeMode.ScrollStitch, "Scroll Stitch"),
            new MergeModeOption(MergeMode.Direct, "Direct")
        };

        public IReadOnlyList<ScrollStitchConfidence> AvailableConfidenceLevels { get; } = Enum.GetValues<ScrollStitchConfidence>();

        public MergeDirection Direction
        {
            get => Options.Direction;
            set
            {
                if (Options.Direction != value)
                {
                    Options = Options with { Direction = value };
                    OnPropertyChanged(nameof(Direction));
                    OnPropertyChanged(nameof(Options));
                }
            }
        }

        public MergeMode Mode
        {
            get => Options.Mode;
            set
            {
                if (Options.Mode != value)
                {
                    Options = Options with { Mode = value };
                    OnPropertyChanged(nameof(Mode));
                    OnPropertyChanged(nameof(Options));
                    OnPropertyChanged(nameof(IsScrollStitch));
                    OnPropertyChanged(nameof(SelectedMode));
                    OnPropertyChanged(nameof(ModeHelpText));
                }
            }
        }

        public MergeModeOption SelectedMode
        {
            get => AvailableModes.First(option => option.Mode == Mode);
            set
            {
                if (value is not null && value.Mode != Mode)
                {
                    Mode = value.Mode;
                }
            }
        }

        public ScrollStitchConfidence ScrollStitchConfidence
        {
            get => Options.ScrollStitchConfidence;
            set
            {
                if (Options.ScrollStitchConfidence != value)
                {
                    Options = Options with { ScrollStitchConfidence = value };
                    OnPropertyChanged(nameof(ScrollStitchConfidence));
                    OnPropertyChanged(nameof(Options));
                }
            }
        }

        public bool IsScrollStitch => Mode == MergeMode.ScrollStitch;

        public bool IsEmpty => ImageCards.Count == 0;

        public bool HasMergeError => MergeError is not null;

        public bool CanMerge => ImageCards.Count > 1 && !IsMerging;

        private bool CanEditImages => !IsMerging;

        private bool CanClearImages => ImageCards.Count > 0 && !IsMerging;

        public string StatusText
        {
            get
            {
                if (IsMerging) return "Merging images…";
                return ImageCards.Count switch
                {
                    0 => "Add at least two images to merge.",
                    1 => "Add at least one more image to merge.",
                    int count => $"{count} images ready to merge."
                };
            }
        }

        public string MergeButtonText => ImageCards.Count switch
        {
            0 => "Merge Images",
            1 => "Merge 1 Image",
            int count => $"Merge {count} Images"
        };

        public string ModeHelpText => IsScrollStitch
            ? "Scroll Stitch detects overlap in scrolling captures and stitches them. Inputs that do not match are merged directly."
            : "Direct mode joins images in order exactly as they are.";

        public MainViewModel(
            IDialogService dialogService,
            IThumbnailService thumbnailService,
            INavigationService navigationService,
            ICoreBridge coreBridge)
        {
            _dialogService = dialogService;
            _thumbnailService = thumbnailService;
            _navigationService = navigationService;
            _coreBridge = coreBridge;
        }

        partial void OnIsMergingChanged(bool value)
        {
            OnPropertyChanged(nameof(CanMerge));
            OnPropertyChanged(nameof(StatusText));
        }

        partial void OnMergeErrorChanged(string? value)
        {
            OnPropertyChanged(nameof(HasMergeError));
        }

        private void NotifyImageStateChanged()
        {
            OnPropertyChanged(nameof(CanMerge));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(MergeButtonText));
            MergeCommand.NotifyCanExecuteChanged();
            ClearAllImagesCommand.NotifyCanExecuteChanged();
        }

        [RelayCommand(CanExecute = nameof(CanEditImages))]
        public async Task SelectImagesAsync()
        {
            var files = await _dialogService.ShowOpenFileDialogAsync(new Services.FileDialogOptions
            {
                Title = "Select Images",
                AllowMultiple = true,
                Filters = new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff" }
            });

            if (files == null || files.Length == 0) return;

            await AddFilesAsync(files);
        }

        public async Task AddImagesAsync(string[] filePaths)
        {
            if (filePaths == null || filePaths.Length == 0) return;

            await AddFilesAsync(filePaths);
        }

        private async Task AddFilesAsync(IEnumerable<string> files)
        {
            if (IsMerging) return;

            var existing = new HashSet<string>(ImageCards.Select(c => c.FilePath), StringComparer.OrdinalIgnoreCase);

            var filtered = files
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Where(p => AllowedExtensions.Contains(System.IO.Path.GetExtension(p)))
                .Where(p => existing.Add(p))
                .ToArray();

            if (filtered.Length == 0) return;

            int order = ImageCards.Count + 1;
            foreach (var file in filtered)
            {
                Bitmap? thumb = await _thumbnailService.GenerateThumbnailAsync(file, 200, 200);
                ImageCards.Add(new ImageCardViewModel(Guid.NewGuid(), file, thumb, order));
                order++;
            }

            MergeError = null;
            NotifyImageStateChanged();
        }

        [RelayCommand(CanExecute = nameof(CanEditImages))]
        public void RemoveImage(Guid id)
        {
            if (IsMerging) return;

            var item = ImageCards.FirstOrDefault(x => x.Id == id);
            if (item is not null)
            {
                ImageCards.Remove(item);

                for (int i = 0; i < ImageCards.Count; i++)
                {
                    var ic = ImageCards[i];
                    ImageCards[i] = ic with { Order = i + 1 };
                }
                MergeError = null;
                NotifyImageStateChanged();
            }
        }

        [RelayCommand(CanExecute = nameof(CanClearImages))]
        public void ClearAllImages()
        {
            if (!CanClearImages) return;

            ImageCards.Clear();
            MergeError = null;
            NotifyImageStateChanged();
        }

        public void UpdateMergeOptions(MergeOptionsViewModel options)
        {
            Options = options;
            OnPropertyChanged(nameof(Direction));
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(ScrollStitchConfidence));
            OnPropertyChanged(nameof(IsScrollStitch));
            OnPropertyChanged(nameof(ModeHelpText));
        }

        public void ReorderImages(int oldIndex, int newIndex)
        {
            if (IsMerging) return;

            if (oldIndex < 0 || oldIndex >= ImageCards.Count ||
                newIndex < 0 || newIndex >= ImageCards.Count ||
                oldIndex == newIndex)
                return;

            var item = ImageCards[oldIndex];
            ImageCards.RemoveAt(oldIndex);
            ImageCards.Insert(newIndex, item);


            for (int i = 0; i < ImageCards.Count; i++)
            {
                var ic = ImageCards[i];
                ImageCards[i] = ic with { Order = i + 1 };
            }
        }

        [RelayCommand(CanExecute = nameof(CanMerge))]
        public async Task MergeAsync()
        {
            if (!CanMerge) return;

            IsMerging = true;
            MergeError = null;

            try
            {
                var ordered = ImageCards
                    .OrderBy(c => c.Order)
                    .Select(c => c.FilePath)
                    .ToArray();

                var merged = await _coreBridge.MergeAsync(ordered, Options);
                _navigationService.NavigateToPreview(merged);
            }
            catch (Exception)
            {
                MergeError = "The merge could not be completed. Check that the image files are readable and try again.";
            }
            finally
            {
                IsMerging = false;
            }
        }
    }
}
