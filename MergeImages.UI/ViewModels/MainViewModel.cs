using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.ComponentModel;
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

    public sealed record MergeDirectionOption(MergeDirection Direction, string Label)
    {
        public override string ToString() => Label;
    }

    public sealed record ScrollStitchConfidenceOption(ScrollStitchConfidence Confidence, string Label)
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
        private readonly LocalizationService _localization;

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

        public LocalizationService Localization => _localization;

        public IReadOnlyList<MergeDirectionOption> AvailableDirections { get; private set; } = Array.Empty<MergeDirectionOption>();

        public IReadOnlyList<MergeModeOption> AvailableModes { get; private set; } = Array.Empty<MergeModeOption>();

        public IReadOnlyList<ScrollStitchConfidenceOption> AvailableConfidenceLevels { get; private set; } = Array.Empty<ScrollStitchConfidenceOption>();

        public IReadOnlyList<LanguageOption> AvailableLanguages => _localization.AvailableLanguages;

        public MergeDirection Direction => Options.Direction;

        public MergeDirectionOption SelectedDirection
        {
            get => AvailableDirections.First(option => option.Direction == Direction);
            set
            {
                if (value is not null && value.Direction != Direction)
                {
                    Options = Options with { Direction = value.Direction };
                    NotifyOptionChanged(nameof(SelectedDirection));
                }
            }
        }

        public MergeMode Mode => Options.Mode;

        public MergeModeOption SelectedMode
        {
            get => AvailableModes.First(option => option.Mode == Mode);
            set
            {
                if (value is not null && value.Mode != Mode)
                {
                    Options = Options with { Mode = value.Mode };
                    OnPropertyChanged(nameof(IsScrollStitch));
                    OnPropertyChanged(nameof(ModeHelpText));
                    NotifyOptionChanged(nameof(SelectedMode));
                }
            }
        }

        public ScrollStitchConfidence ScrollStitchConfidence => Options.ScrollStitchConfidence;

        public ScrollStitchConfidenceOption SelectedConfidence
        {
            get => AvailableConfidenceLevels.First(option => option.Confidence == ScrollStitchConfidence);
            set
            {
                if (value is not null && value.Confidence != ScrollStitchConfidence)
                {
                    Options = Options with { ScrollStitchConfidence = value.Confidence };
                    NotifyOptionChanged(nameof(SelectedConfidence));
                }
            }
        }

        public LanguageOption SelectedLanguage
        {
            get => AvailableLanguages.First(option => option.Language == _localization.Language);
            set
            {
                if (value is not null && value.Language != _localization.Language)
                {
                    _localization.SetLanguage(value.Language);
                }
            }
        }

        public bool IsScrollStitch => Mode == MergeMode.ScrollStitch;

        public bool IsEmpty => ImageCards.Count == 0;

        public bool HasMergeError => MergeError is not null;

        public bool CanMerge => ImageCards.Count > 1 && !IsMerging;

        private bool CanEditImages => !IsMerging;

        private bool CanClearImages => ImageCards.Count > 0 && !IsMerging;

        public string StatusText => _localization.Catalog.StatusText(IsMerging, ImageCards.Count);

        public string MergeButtonText => _localization.Catalog.MergeButtonText(ImageCards.Count);

        public string ModeHelpText => _localization.Catalog.ModeHelpText(IsScrollStitch);

        public MainViewModel(
            IDialogService dialogService,
            IThumbnailService thumbnailService,
            INavigationService navigationService,
            ICoreBridge coreBridge,
            LocalizationService localization)
        {
            _dialogService = dialogService;
            _thumbnailService = thumbnailService;
            _navigationService = navigationService;
            _coreBridge = coreBridge;
            _localization = localization;
            RefreshLocalizedOptions();
            _localization.PropertyChanged += OnLocalizationChanged;
        }

        private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is not nameof(LocalizationService.Catalog) and not nameof(LocalizationService.Language))
            {
                return;
            }
            RefreshLocalizedOptions();
            if (MergeError is not null)
            {
                MergeError = _localization.Catalog.MergeFailure;
            }
            OnPropertyChanged(nameof(SelectedLanguage));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(MergeButtonText));
            OnPropertyChanged(nameof(ModeHelpText));
        }

        private void RefreshLocalizedOptions()
        {
            var catalog = _localization.Catalog;
            AvailableDirections = Enum.GetValues<MergeDirection>()
                .Select(value => new MergeDirectionOption(value, catalog.DirectionName(value)))
                .ToArray();
            AvailableModes = Enum.GetValues<MergeMode>()
                .OrderByDescending(value => value == MergeMode.ScrollStitch)
                .Select(value => new MergeModeOption(value, catalog.ModeName(value)))
                .ToArray();
            AvailableConfidenceLevels = Enum.GetValues<ScrollStitchConfidence>()
                .Select(value => new ScrollStitchConfidenceOption(value, catalog.ConfidenceName(value)))
                .ToArray();
            OnPropertyChanged(nameof(AvailableDirections));
            OnPropertyChanged(nameof(AvailableModes));
            OnPropertyChanged(nameof(AvailableConfidenceLevels));
            OnPropertyChanged(nameof(SelectedDirection));
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(SelectedConfidence));
        }

        private void NotifyOptionChanged(string selectionProperty)
        {
            OnPropertyChanged(nameof(Direction));
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(ScrollStitchConfidence));
            OnPropertyChanged(nameof(Options));
            OnPropertyChanged(selectionProperty);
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
                Title = _localization.Catalog.SelectImagesTitle,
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
            OnPropertyChanged(nameof(SelectedDirection));
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(SelectedConfidence));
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
                MergeError = _localization.Catalog.MergeFailure;
            }
            finally
            {
                IsMerging = false;
            }
        }
    }
}
