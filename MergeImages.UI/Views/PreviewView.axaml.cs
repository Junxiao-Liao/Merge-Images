using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using MergeImages.UI.ViewModels;

namespace MergeImages.UI.Views
{
    public partial class PreviewView : UserControl
    {
        private int _dragPairIndex = -1;
        private double _dragStartY;
        private int _dragInitialOffset;
        private double _scale = 1.0;
        private bool _seamEventsHooked;

        public PreviewView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
            PreviewImage.SizeChanged += (_, _) => RenderOverlay();
            SeamOverlay.SizeChanged += (_, _) => RenderOverlay();
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (TopLevel.GetTopLevel(this) is Window window)
            {
                window.Closed += OnWindowClosed;
            }
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            if (DataContext is PreviewViewModel vm)
            {
                vm.DisposeSession();
            }
        }

        private void OnDataContextChanged(object? sender, EventArgs e)
        {
            HookSeamEvents();
            RenderOverlay();
        }

        private void HookSeamEvents()
        {
            if (_seamEventsHooked || DataContext is not PreviewViewModel vm)
            {
                return;
            }
            _seamEventsHooked = true;
            vm.Seams.CollectionChanged += OnSeamsChanged;
            vm.PropertyChanged += OnViewModelPropertyChanged;
        }

        private void OnSeamsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            RenderOverlay();
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PreviewViewModel.ShowSeamOverlay) || e.PropertyName == nameof(PreviewViewModel.MergedImageSource))
            {
                RenderOverlay();
            }
        }

        private static int CurrentOutputWidth(PreviewViewModel vm)
        {
            return vm.SessionOutputWidth;
        }

        private void RenderOverlay()
        {
            SeamOverlay.Children.Clear();
            if (DataContext is not PreviewViewModel vm || !vm.ShowSeamOverlay)
            {
                return;
            }
            HookSeamEvents();
            var outputWidth = CurrentOutputWidth(vm);
            if (outputWidth <= 0)
            {
                return;
            }
            var width = Math.Max(SeamOverlay.Bounds.Width, PreviewImage.Bounds.Width);
            if (width <= 0)
            {
                return;
            }
            _scale = width / outputWidth;
            foreach (var seam in vm.Seams)
            {
                var y = seam.OutputY * _scale;
                var minY = seam.MinOutputY * _scale;
                var maxY = seam.MaxOutputY * _scale;
                if (!seam.IsFallback && maxY - minY > 2)
                {
                    var band = new Rectangle
                    {
                        Width = width,
                        Height = maxY - minY,
                        Fill = new SolidColorBrush(Color.FromArgb(28, 30, 144, 255))
                    };
                    Canvas.SetLeft(band, 0);
                    Canvas.SetTop(band, minY);
                    SeamOverlay.Children.Add(band);
                }

                if (seam.IsFallback)
                {
                    var line = new Polyline
                    {
                        Stroke = new SolidColorBrush(Color.FromRgb(220, 60, 60)),
                        StrokeThickness = 2,
                        StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 6, 4 },
                        Points = { new Avalonia.Point(0, y), new Avalonia.Point(width, y) }
                    };
                    SeamOverlay.Children.Add(line);
                    var fallbackLabel = CreateLabel($"direct fallback - not stitched", 8, y + 4, true);
                    SeamOverlay.Children.Add(fallbackLabel);
                }
                else
                {
                    var rect = new Rectangle
                    {
                        Width = width,
                        Height = 2,
                        Fill = new SolidColorBrush(seam.IsSelected ? Color.FromRgb(255, 200, 40) : Color.FromRgb(255, 110, 30))
                    };
                    Canvas.SetLeft(rect, 0);
                    Canvas.SetTop(rect, y - 1);
                    SeamOverlay.Children.Add(rect);

                    var handle = new Border
                    {
                        Width = 34,
                        Height = 14,
                        CornerRadius = new Avalonia.CornerRadius(7),
                        Background = new SolidColorBrush(Color.FromRgb(255, 110, 30)),
                        Child = new TextBlock
                        {
                            Text = "=",
                            Foreground = Brushes.White,
                            FontSize = 10,
                            FontWeight = FontWeight.Bold,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        }
                    };
                    Canvas.SetLeft(handle, width - 44);
                    Canvas.SetTop(handle, y - 7);
                    SeamOverlay.Children.Add(handle);

                    var text = seam.Offset == 0 ? $"seam {seam.PairIndex + 1}" : $"seam {seam.PairIndex + 1} {(seam.Offset > 0 ? "+" : "")}{seam.Offset}px";
                    SeamOverlay.Children.Add(CreateLabel(text, 8, y + 4, false));
                    var rangeText = $"range [{seam.MinOutputY - seam.OutputY:0}..{seam.MaxOutputY - seam.OutputY:0}]";
                    SeamOverlay.Children.Add(CreateLabel(rangeText, 8, Math.Max(0, y - 20), false));
                }
            }
        }

        private static Border CreateLabel(string text, double x, double y, bool danger)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(200, 20, 20, 20)),
                CornerRadius = new Avalonia.CornerRadius(3),
                Padding = new Avalonia.Thickness(5, 2),
                Child = new TextBlock
                {
                    Text = text,
                    Foreground = danger ? new SolidColorBrush(Color.FromRgb(255, 120, 120)) : new SolidColorBrush(Color.FromRgb(255, 190, 120)),
                    FontSize = 11
                },
                [Canvas.LeftProperty] = x,
                [Canvas.TopProperty] = y
            };
        }

        private void OnOverlayPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (DataContext is not PreviewViewModel vm || !vm.ShowSeamOverlay)
            {
                return;
            }
            var position = e.GetPosition(SeamOverlay);
            var bestIndex = -1;
            var bestDistance = double.MaxValue;
            foreach (var seam in vm.Seams)
            {
                var y = seam.OutputY * _scale;
                var distance = Math.Abs(position.Y - y);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = seam.PairIndex;
                }
            }
            if (bestIndex < 0 || bestDistance > 12)
            {
                return;
            }
            vm.SelectSeam(bestIndex);
            var seamInfo = vm.Seams.FirstOrDefault(s => s.PairIndex == bestIndex);
            if (seamInfo == null || seamInfo.IsFallback)
            {
                RenderOverlay();
                return;
            }
            _dragPairIndex = bestIndex;
            _dragStartY = position.Y;
            _dragInitialOffset = vm.GetSeamOffset(bestIndex);
            e.Pointer.Capture(SeamOverlay);
            e.Handled = true;
            RenderOverlay();
        }

        private void OnOverlayPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_dragPairIndex < 0 || DataContext is not PreviewViewModel vm)
            {
                return;
            }
            var position = e.GetPosition(SeamOverlay);
            var deltaDip = position.Y - _dragStartY;
            var deltaOutput = (int)Math.Round(deltaDip / Math.Max(0.01, _scale));
            vm.TrySetSeamOffset(_dragPairIndex, _dragInitialOffset + deltaOutput);
            e.Handled = true;
        }

        private void OnOverlayPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (_dragPairIndex < 0)
            {
                return;
            }
            _dragPairIndex = -1;
            e.Pointer.Capture(null);
            if (DataContext is PreviewViewModel vm)
            {
                vm.CommitSeamDrag();
            }
            e.Handled = true;
        }

        private void OnOverlayPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            if (_dragPairIndex < 0)
            {
                return;
            }
            _dragPairIndex = -1;
            if (DataContext is PreviewViewModel vm)
            {
                vm.CommitSeamDrag();
            }
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (DataContext is not PreviewViewModel vm || !vm.ShowSeamOverlay)
            {
                return;
            }
            var pairIndex = vm.SelectedSeamIndex;
            if (pairIndex < 0)
            {
                var editable = vm.Seams.Where(s => !s.IsFallback).ToList();
                if (editable.Count == 1)
                {
                    pairIndex = editable[0].PairIndex;
                    vm.SelectSeam(pairIndex);
                }
            }
            if (pairIndex < 0)
            {
                return;
            }
            var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
            if (e.Key == Key.Up)
            {
                if (vm.NudgeSeam(pairIndex, -step) != 0)
                {
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Down)
            {
                if (vm.NudgeSeam(pairIndex, step) != 0)
                {
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Enter)
            {
                vm.CommitSeamDrag();
                e.Handled = true;
            }
        }
    }
}
