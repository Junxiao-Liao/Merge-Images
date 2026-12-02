using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using MergeImages.UI.ViewModels;
using MergeImages.UI.Views;
using MergeImages.UI.Services;

namespace MergeImages.UI
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {


                DisableAvaloniaDataAnnotationValidation();

                var localization = new LocalizationService();
                var dialogService = new DialogService(localization);
                var thumbnailService = new ThumbnailService();
                var navigationService = new NavigationService(localization);
                var coreBridge = new CoreBridge();

                var mainVm = new MainViewModel(dialogService, thumbnailService, navigationService, coreBridge, localization);

                desktop.MainWindow = new MainWindow
                {
                    DataContext = mainVm,
                };
            }

            base.OnFrameworkInitializationCompleted();
        }

        [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "DataValidators plugin access is safe in this context")]
        private void DisableAvaloniaDataAnnotationValidation()
        {

            var dataValidationPluginsToRemove =
                BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();


            foreach (var plugin in dataValidationPluginsToRemove)
            {
                BindingPlugins.DataValidators.Remove(plugin);
            }
        }
    }
}
