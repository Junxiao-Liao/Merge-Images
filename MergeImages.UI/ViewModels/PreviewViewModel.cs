using System;
using System.Collections.ObjectModel;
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

        public PreviewViewModel(
            Bitmap mergedImage,
            INavigationService navigationService,
            IDialogService dialogService,
            ICoreBridge coreBridge)
            : this(mergedImage, navigationService, dialogService, coreBridge, StitchSessionRegistry.AdoptLatest(TimeSpan.FromSeconds(20)))
        {
        }

        public PreviewViewModel(
            Bitmap mergedImage,
            INavigationService navigationService,
            IDialogService dialogService,
            ICoreBridge coreBridge,
            StitchSession? session)
        {
            _mergedImageSource = mergedImage;
            _navigationService = navigationService;
            _dialogService = dialogService;
            _coreBridge = coreBridge;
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
                        ? $"pair {pair.Index + 1}: direct fallback ({pair.FallbackReason ?? "unknown"})"
                        : $"pair {pair.Index + 1}: seam offset {pair.SeamOffset}px"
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
            builder.AppendLine($"schema v{plan.SchemaVersion} | direction {plan.Direction} | output {plan.OutputWidth}x{plan.OutputHeight}");
            builder.AppendLine($"model {plan.ModelVersion} | postprocessor v{plan.PostprocessorVersion} | confidence {plan.Confidence}");
            builder.AppendLine($"model sha256 {plan.ModelArtifactHash}");
            foreach (var input in plan.Inputs)
            {
                builder.AppendLine($"input {input.Index}: source {input.SourceWidth}x{input.SourceHeight} analysis {input.AnalysisWidth}x{input.AnalysisHeight} crop top {input.AppliedTopCrop} bottom {input.AppliedBottomCrop} output y {input.OutputPosition} h {input.OutputHeight}");
            }
            foreach (var pair in plan.Pairs)
            {
                if (pair.Accepted)
                {
                    builder.AppendLine($"pair {pair.Index}: accepted fwd {pair.ForwardProbability:F3} rev {pair.ReverseProbability:E1} shift {pair.RefinedScrollShift}px (neural {pair.PredictedScrollShiftPixels}px) overlap {pair.OverlapPixels}px score {pair.SeamRefinementScore:F4} crops {pair.CurrentFirstBottomCrop}/{pair.CurrentSecondTopCrop} seam [{pair.SeamMinOffset},{pair.SeamMaxOffset}] offset {pair.SeamOffset}");
                }
                else
                {
                    builder.AppendLine($"pair {pair.Index}: FALLBACK ({pair.FallbackReason}) fwd {pair.ForwardProbability:F3} rev {pair.ReverseProbability:E1}");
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
                parts.Add("Recomposing...");
            }
            if (HasUnsavedManualEdits)
            {
                parts.Add("Manual edits not saved");
            }
            if (_session.Horizontal)
            {
                parts.Add("Horizontal seam editing unavailable");
            }
            if (_session.Plan.Pairs.Any(pair => pair.IsFallback))
            {
                parts.Add("Fallback pairs concatenated directly");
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
                Title = "Save Merged Image",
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
