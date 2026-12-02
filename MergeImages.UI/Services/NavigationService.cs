using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using MergeImages.UI.ViewModels;

namespace MergeImages.UI.Services
{
    public class NavigationService : INavigationService
    {
        private readonly LocalizationService _localization;
        private Window? _previewWindow;

        public NavigationService(LocalizationService localization)
        {
            _localization = localization;
        }

        public void NavigateToPreview(Bitmap mergedImage)
        {
            var viewModel = new PreviewViewModel(mergedImage, this, new DialogService(_localization), new CoreBridge(), _localization);
            var previewView = new Views.PreviewView
            {
                DataContext = viewModel
            };

            _previewWindow = new Window
            {
                Title = _localization.Catalog.PreviewTitle,
                Width = 900,
                Height = 700,
                Content = previewView
            };
            _previewWindow.Show();
        }

        public void NavigateToMain()
        {
            _previewWindow?.Close();
            _previewWindow = null;
        }
    }
}
