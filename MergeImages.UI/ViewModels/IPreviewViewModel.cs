using System.Threading.Tasks;
using MergeImages.UI.Models;

namespace MergeImages.UI.ViewModels
{
    public interface IPreviewViewModel
    {
        void GoBack();
        void UpdateFormat(ExportFormat format);
        Task SaveAsAsync();
        bool HasStitchSession { get; }
        bool CanAdjustSeams { get; }
        bool HasUnsavedManualEdits { get; }
    }
}
