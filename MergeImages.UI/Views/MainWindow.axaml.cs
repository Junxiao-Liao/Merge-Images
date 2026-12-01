using System;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using MergeImages.UI.ViewModels;
using MergeImages.UI.Models;

namespace MergeImages.UI.Views
{
    public sealed class FileNameConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return value is string path ? System.IO.Path.GetFileName(path) : value;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public partial class MainWindow : Window
    {
        private int _draggedIndex = -1;
        private Border? _lastHighlightedBorder;
        private Rectangle? _dropZoneOutline;

        public MainWindow()
        {
            InitializeComponent();
            _dropZoneOutline = this.FindControl<Rectangle>("DropZoneOutline");
        }

        private void SetDropZoneHighlighted(bool highlighted)
        {
            if (_dropZoneOutline is null) return;

            if (highlighted)
            {
                if (!_dropZoneOutline.Classes.Contains("dragover"))
                    _dropZoneOutline.Classes.Add("dragover");
            }
            else
            {
                _dropZoneOutline.Classes.Remove("dragover");
            }
        }

        private void OnDragOver(object? sender, DragEventArgs e)
        {

            if (e.DataTransfer?.Contains(DataFormat.File) == true)
            {
                SetDropZoneHighlighted(true);
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }


            if (_draggedIndex >= 0)
            {
                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private void OnWindowDragLeave(object? sender, DragEventArgs e)
        {
            SetDropZoneHighlighted(false);
        }

        private async void OnDrop(object? sender, DragEventArgs e)
        {
            SetDropZoneHighlighted(false);

            if (e.DataTransfer?.Contains(DataFormat.File) != true) return;

            e.Handled = true;

#pragma warning disable CS0618
            var storageItems = e.Data.GetFiles() ?? System.Array.Empty<Avalonia.Platform.Storage.IStorageItem>();
#pragma warning restore CS0618
            var fileArray = storageItems
                .OfType<IStorageFile>()
                .Select(f => f.TryGetLocalPath())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .ToArray();
            if (fileArray.Length == 0) return;

            if (DataContext is IMainViewModel vm)
            {
                await vm.AddImagesAsync(fileArray);
            }
        }

        private async void OnDragHandlePointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (sender is not Border handle) return;
            if (handle.DataContext is not ImageCardViewModel card) return;
            if (DataContext is not MainViewModel vm) return;
            if (vm.IsMerging) return;

            var index = vm.ImageCards.IndexOf(card);
            if (index < 0) return;

            _draggedIndex = index;
            e.Handled = true;

            try
            {
                var data = new DataTransfer();
                await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
            }
            finally
            {
                _draggedIndex = -1;
                ClearCardHighlight();
            }
        }

        private void ClearCardHighlight()
        {
            if (_lastHighlightedBorder is not null)
            {
                _lastHighlightedBorder.Classes.Remove("drop-target");
                _lastHighlightedBorder = null;
            }
        }

        private void OnCardDragEnter(object? sender, DragEventArgs e)
        {
            if (sender is not Border border) return;
            if (_draggedIndex < 0) return;


            if (!border.Classes.Contains("drop-target"))
                border.Classes.Add("drop-target");
            _lastHighlightedBorder = border;

            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }

        private void OnCardDragLeave(object? sender, DragEventArgs e)
        {
            if (sender is not Border border) return;
            if (_draggedIndex < 0) return;


            border.Classes.Remove("drop-target");

            if (_lastHighlightedBorder == border)
                _lastHighlightedBorder = null;

            e.Handled = true;
        }

        private void OnCardDrop(object? sender, DragEventArgs e)
        {
            if (sender is not Border border) return;
            if (_draggedIndex < 0) return;
            if (border.DataContext is not ImageCardViewModel targetCard) return;
            if (DataContext is not MainViewModel vm) return;

            var targetIndex = vm.ImageCards.IndexOf(targetCard);
            if (targetIndex < 0) return;


            vm.ReorderImages(_draggedIndex, targetIndex);


            border.Classes.Remove("drop-target");
            _lastHighlightedBorder = null;
            _draggedIndex = -1;

            e.Handled = true;
        }
    }
}
