using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using MergeImages.UI.Models;
using MergeImages.UI.Services;

namespace MergeImages.UI.ViewModels
{
    public partial class SeamLineViewModel : ObservableObject
    {
        [ObservableProperty]
        private int _pairIndex;

        [ObservableProperty]
        private double _outputY;

        [ObservableProperty]
        private double _minOutputY;

        [ObservableProperty]
        private double _maxOutputY;

        [ObservableProperty]
        private bool _isFallback;

        [ObservableProperty]
        private string _label = string.Empty;

        [ObservableProperty]
        private bool _isSelected;

        [ObservableProperty]
        private int _offset;

        [ObservableProperty]
        private double _confidencePercent;
    }

    public partial class PreviewViewModel : ViewModelBase, IPreviewViewModel
    {
        private readonly INavigationService _navigationService;
        private readonly IDialogService _dialogService;
        private readonly ICoreBridge _coreBridge;
        private readonly LocalizationService _localization;
        private readonly DispatcherTimer _debounceTimer;
        private StitchSession? _session;
        private bool _recomposeRunning;
        private bool _recomposePending;
        private bool _editsSaved;
        private bool _disposed;

        [ObservableProperty]
        private Bitmap? _mergedImageSource;

        [ObservableProperty]
        private ExportFormat _selectedFormat = ExportFormat.PNG;

        [ObservableProperty]
        private bool _isAdjustSeamsMode;

        [ObservableProperty]
        private bool _isDiagnosticsVisible;

        [ObservableProperty]
        private string _diagnosticsText = string.Empty;

        [ObservableProperty]
        private string _statusText = string.Empty;

        [ObservableProperty]
        private bool _isRecomposing;

        [ObservableProperty]
        private int _selectedSeamIndex = -1;

        public ObservableCollection<SeamLineViewModel> Seams { get; } = new();

        public bool CanExport => MergedImageSource != null && !IsRecomposing;

        public bool HasStitchSession => _session != null;

        public int SessionOutputWidth => _session?.Plan.OutputWidth ?? 0;

        public int SessionOutputHeight => _session?.Plan.OutputHeight ?? 0;

        public bool CanAdjustSeams => _session?.CanEditSeams == true;

        public bool HasUnsavedManualEdits => _session?.HasManualEdits == true && !_editsSaved;

        public bool ShowSeamOverlay => IsAdjustSeamsMode && CanAdjustSeams;

        public ExportFormat[] AvailableExportFormats { get; } = System.Enum.GetValues<ExportFormat>();

        public LocalizationService Localization => _localization;

        public PreviewViewModel(
            Bitmap mergedImage,
            INavigationService navigationService,
            IDialogService dialogService,
            ICoreBridge coreBridge,
            LocalizationService localization)
            : this(mergedImage, navigationService, dialogService, coreBridge, localization, StitchSessionRegistry.AdoptLatest(TimeSpan.FromSeconds(20)))
        {
        }

        public PreviewViewModel(
            Bitmap mergedImage,
            INavigationService navigationService,
            IDialogService dialogService,
            ICoreBridge coreBridge,
            LocalizationService localization,
            StitchSession? session)
        {
            _mergedImageSource = mergedImage;
            _navigationService = navigationService;
            _dialogService = dialogService;
            _coreBridge = coreBridge;
            _localization = localization;
            _session = session;
            _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _debounceTimer.Tick += (_, _) =>
            {
                _debounceTimer.Stop();
                _ = RunRecomposeAsync();
            };
            RefreshSeams();
            UpdateDiagnostics();
            UpdateStatus();
            _localization.PropertyChanged += OnLocalizationChanged;
        }

        private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is not nameof(LocalizationService.Catalog) and not nameof(LocalizationService.Language))
            {
                return;
            }
            RefreshSeams();
            UpdateDiagnostics();
            UpdateStatus();
        }

        partial void OnIsAdjustSeamsModeChanged(bool value)
        {
            if (value && !CanAdjustSeams)
            {
                IsAdjustSeamsMode = false;
                return;
            }
            OnPropertyChanged(nameof(ShowSeamOverlay));
            RefreshSeams();
            UpdateStatus();
        }

        public int GetSeamOffset(int pairIndex)
        {
            if (_session == null || pairIndex < 0 || pairIndex >= _session.Plan.Pairs.Count)
            {
                return 0;
            }
            return _session.Plan.Pairs[pairIndex].SeamOffset;
        }

        public bool TrySetSeamOffset(int pairIndex, int offset)
        {
            if (_session == null)
            {
                return false;
            }
            var changed = _session.TryAdjustSeam(pairIndex, offset);
            if (changed)
            {
                _editsSaved = false;
                RefreshSeams();
                UpdateStatus();
                ScheduleRecompose();
            }
            return changed;
        }

        public int NudgeSeam(int pairIndex, int delta)
        {
            if (_session == null)
            {
                return 0;
            }
            var applied = _session.AdjustSeamBy(pairIndex, delta);
            if (applied != 0)
            {
                _editsSaved = false;
                RefreshSeams();
                UpdateStatus();
                ScheduleRecompose();
            }
            return applied;
        }

        public void CommitSeamDrag()
        {
            _debounceTimer.Stop();
            _ = RunRecomposeAsync();
        }

        private void ScheduleRecompose()
        {
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }

        private async Task RunRecomposeAsync()
        {
            if (_session == null || _disposed)
            {
                return;
            }
            if (_recomposeRunning)
            {
                _recomposePending = true;
                return;
            }
            _recomposeRunning = true;
            IsRecomposing = true;
            OnPropertyChanged(nameof(CanExport));
            try
            {
                do
                {
                    _recomposePending = false;
                    var bytes = await _session.ComposeAsync();
                    if (_disposed)
                    {
                        return;
                    }
                    var bitmap = new Bitmap(new MemoryStream(bytes));
                    var previous = MergedImageSource;
                    MergedImageSource = bitmap;
                    previous?.Dispose();
                }
                while (_recomposePending);
            }
            finally
            {
                _recomposeRunning = false;
                IsRecomposing = false;
                OnPropertyChanged(nameof(CanExport));
                RefreshSeams();
                UpdateStatus();
            }
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void ResetSelectedSeam()
        {
            if (SelectedSeamIndex < 0 || _session == null)
            {
                return;
            }
            _session.ResetSeam(SelectedSeamIndex);
            _editsSaved = false;
            RefreshSeams();
            UpdateStatus();
            _ = RunRecomposeAsync();
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void ResetAllSeams()
        {
            if (_session == null)
            {
                return;
            }
            _session.ResetAll();
            _editsSaved = false;
            RefreshSeams();
            UpdateStatus();
            _ = RunRecomposeAsync();
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public async Task RerunAnalysisAsync()
        {
            if (_session == null)
            {
                return;
            }
            var paths = _session.SourcePaths;
            var direction = _session.Horizontal ? MergeDirection.Horizontal : MergeDirection.Vertical;
            var options = new MergeOptionsViewModel(direction, _session.Background, MergeMode.ScrollStitch, _session.Confidence);
            IsRecomposing = true;
            OnPropertyChanged(nameof(CanExport));
            try
            {
                var output = await _coreBridge.MergeDetailedAsync(paths, options);
                if (output.Session != null)
                {
                    StitchSessionRegistry.AdoptLatest(TimeSpan.FromSeconds(5));
                    var old = _session;
                    _session = output.Session;
                    old.Dispose();
                    _editsSaved = false;
                    var bytes = output.Bytes;
                    var bitmap = new Bitmap(new MemoryStream(bytes));
                    var previous = MergedImageSource;
                    MergedImageSource = bitmap;
                    previous?.Dispose();
                }
            }
            finally
            {
                IsRecomposing = false;
                OnPropertyChanged(nameof(CanExport));
                OnPropertyChanged(nameof(CanAdjustSeams));
                OnPropertyChanged(nameof(HasStitchSession));
                RefreshSeams();
                UpdateDiagnostics();
                UpdateStatus();
            }
        }

        public void SelectSeam(int pairIndex)
        {
            SelectedSeamIndex = pairIndex;
            foreach (var seam in Seams)
            {
                seam.IsSelected = seam.PairIndex == pairIndex;
            }
        }

        private void RefreshSeams()
        {
            Seams.Clear();
            if (_session == null)
            {
                return;
            }
            UpdateDiagnostics();
            foreach (var pair in _session.Plan.Pairs)
            {
                var baseBoundary = pair.OutputBoundary - pair.SeamOffset;
                Seams.Add(new SeamLineViewModel
                {
                    PairIndex = pair.Index,
                    OutputY = pair.OutputBoundary,
                    MinOutputY = baseBoundary + pair.SeamMinOffset,
                    MaxOutputY = baseBoundary + pair.SeamMaxOffset,
                    IsFallback = pair.IsFallback,
                    Offset = pair.SeamOffset,
                    IsSelected = pair.Index == SelectedSeamIndex,
                    ConfidencePercent = pair.ForwardProbability * 100.0,
                    Label = pair.IsFallback
                        ? _localization.Catalog.SeamFallbackLabel(pair.Index, pair.FallbackReason)
                        : _localization.Catalog.SeamLabel(pair.Index, pair.SeamOffset)
                });
            }
            OnPropertyChanged(nameof(ShowSeamOverlay));
        }

        private void UpdateDiagnostics()
        {
            if (_session == null)
            {
                DiagnosticsText = string.Empty;
                return;
            }
            var plan = _session.Plan;
            var builder = new StringBuilder();
            builder.AppendLine(_localization.Catalog.DiagnosticsSchema(plan.SchemaVersion, plan.Direction, plan.OutputWidth, plan.OutputHeight));
            builder.AppendLine(_localization.Catalog.DiagnosticsModel(plan.ModelVersion, plan.PostprocessorVersion, plan.Confidence));
            builder.AppendLine(_localization.Catalog.DiagnosticsModelHash(plan.ModelArtifactHash));
            foreach (var input in plan.Inputs)
            {
                builder.AppendLine(_localization.Catalog.DiagnosticsInput(input.Index, input.SourceWidth, input.SourceHeight, input.AnalysisWidth, input.AnalysisHeight, input.AppliedTopCrop, input.AppliedBottomCrop, input.OutputPosition, input.OutputHeight));
            }
            foreach (var pair in plan.Pairs)
            {
                if (pair.Accepted)
                {
                    builder.AppendLine(_localization.Catalog.DiagnosticsAcceptedPair(pair.Index, pair.ForwardProbability, pair.ReverseProbability, pair.RefinedScrollShift, pair.PredictedScrollShiftPixels, pair.OverlapPixels, pair.SeamRefinementScore, pair.CurrentFirstBottomCrop, pair.CurrentSecondTopCrop, pair.SeamMinOffset, pair.SeamMaxOffset, pair.SeamOffset));
                }
                else
                {
                    builder.AppendLine(_localization.Catalog.DiagnosticsFallbackPair(pair.Index, pair.FallbackReason, pair.ForwardProbability, pair.ReverseProbability));
                }
            }
            DiagnosticsText = builder.ToString();
        }

        private void UpdateStatus()
        {
            if (_session == null)
            {
                StatusText = string.Empty;
                return;
            }
            var parts = new System.Collections.Generic.List<string>();
            if (IsRecomposing)
            {
                parts.Add(_localization.Catalog.Recomposing);
            }
            if (HasUnsavedManualEdits)
            {
                parts.Add(_localization.Catalog.ManualEditsNotSaved);
            }
            if (_session.Horizontal)
            {
                parts.Add(_localization.Catalog.HorizontalSeamEditingUnavailable);
            }
            if (_session.Plan.Pairs.Any(pair => pair.IsFallback))
            {
                parts.Add(_localization.Catalog.FallbackPairsConcatenated);
            }
            StatusText = string.Join(" | ", parts);
            OnPropertyChanged(nameof(HasUnsavedManualEdits));
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void GoBack()
        {
            DisposeSession();
            _navigationService.NavigateToMain();
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void UpdateFormat(ExportFormat format)
        {
            SelectedFormat = format;
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public async Task SaveAsAsync()
        {
            if (!CanExport) return;

            var path = await _dialogService.ShowSaveFileDialogAsync(new Services.FileDialogOptions
            {
                Title = _localization.Catalog.SaveMergedImageTitle,
                SuggestedFileName = "merged",
                Filters = new[] { SelectedFormat.ToString().ToLowerInvariant() }
            });

            if (string.IsNullOrWhiteSpace(path)) return;

            var saved = await _coreBridge.ExportAsync(MergedImageSource!, SelectedFormat, path);
            if (saved)
            {
                _editsSaved = true;
                UpdateStatus();
            }
        }

        public void DisposeSession()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _debounceTimer.Stop();
            _session?.Dispose();
            _session = null;
        }
    }
}
