using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using MergeImages.UI.Models;
using MergeImages.UI.Services;

namespace MergeImages.UI.ViewModels
{
    public partial class MainViewModel : ViewModelBase, IMainViewModel
    {
        private readonly IDialogService _dialogService;
        private readonly IThumbnailService _thumbnailService;
        private readonly INavigationService _navigationService;
        private readonly ICoreBridge _coreBridge;

        public ObservableCollection<ImageCardViewModel> ImageCards { get; } = new();

        [ObservableProperty]
        private MergeOptionsViewModel _options = new(MergeDirection.Vertical, BackgroundColorChoice.Transparent);


        public IReadOnlyList<MergeDirection> AvailableDirections { get; } = Enum.GetValues<MergeDirection>();
        public IReadOnlyList<MergeMode> AvailableModes { get; } = Enum.GetValues<MergeMode>();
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

        public bool CanMerge => ImageCards.Count > 1;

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

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    public async Task SelectImagesAsync()
        {
            var files = await _dialogService.ShowOpenFileDialogAsync(new Services.FileDialogOptions
            {
                Title = "Select Images",
                AllowMultiple = true,
                Filters = new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff" }
            });

            if (files == null || files.Length == 0) return;

            int baseOrder = ImageCards.Count;
            int index = 0;
            foreach (var file in files)
            {
                Bitmap? thumb = await _thumbnailService.GenerateThumbnailAsync(file, 200, 200);
                ImageCards.Add(new ImageCardViewModel(Guid.NewGuid(), file, thumb, baseOrder + index));
                index++;
            }

            OnPropertyChanged(nameof(CanMerge));
        }

        public async Task AddImagesAsync(string[] filePaths)
        {
            if (filePaths == null || filePaths.Length == 0) return;

            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tif", ".tiff"
            };


            var existing = new HashSet<string>(ImageCards.Select(c => c.FilePath), StringComparer.OrdinalIgnoreCase);

            var filtered = filePaths
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Where(p => allowed.Contains(System.IO.Path.GetExtension(p)))
                .Where(p => !existing.Contains(p))
                .ToArray();

            if (filtered.Length == 0) return;

            int baseOrder = ImageCards.Count;
            int index = 0;
            foreach (var file in filtered)
            {
                Bitmap? thumb = await _thumbnailService.GenerateThumbnailAsync(file, 200, 200);
                ImageCards.Add(new ImageCardViewModel(Guid.NewGuid(), file, thumb, baseOrder + index));
                index++;
            }

            OnPropertyChanged(nameof(CanMerge));
        }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    public void RemoveImage(Guid id)
        {
            var item = ImageCards.FirstOrDefault(x => x.Id == id);
            if (item is not null)
            {
                ImageCards.Remove(item);

                for (int i = 0; i < ImageCards.Count; i++)
                {
                    var ic = ImageCards[i];
                    ImageCards[i] = ic with { Order = i };
                }
                OnPropertyChanged(nameof(CanMerge));
            }
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void ClearAllImages()
        {
            ImageCards.Clear();
            OnPropertyChanged(nameof(CanMerge));
        }

        public void UpdateMergeOptions(MergeOptionsViewModel options)
        {
            Options = options;
            OnPropertyChanged(nameof(Direction));
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(ScrollStitchConfidence));
            OnPropertyChanged(nameof(IsScrollStitch));
        }

        public void ReorderImages(int oldIndex, int newIndex)
        {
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
                ImageCards[i] = ic with { Order = i };
            }
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public async Task MergeAsync()
        {
            if (!CanMerge) return;

            var ordered = ImageCards
                .OrderBy(c => c.Order)
                .Select(c => c.FilePath)
                .ToArray();

            var merged = await _coreBridge.MergeAsync(ordered, Options);
            _navigationService.NavigateToPreview(merged);
        }
    }
}
