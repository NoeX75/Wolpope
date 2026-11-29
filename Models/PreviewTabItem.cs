using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Wolpope.Models
{
    /// <summary>
    /// Элемент вкладки предпросмотра на главной панели (Desktop, Monitor 1, Monitor 2, LockScreen).
    /// </summary>
    public class PreviewTabItem : INotifyPropertyChanged
    {
        public string Title { get; set; } = "";
        public string TargetId { get; set; } = "";

        private string? _imagePath;
        public string? ImagePath
        {
            get => _imagePath;
            set { _imagePath = value; OnPropertyChanged(); }
        }

        private bool _isFavorite;
        public bool IsFavorite
        {
            get => _isFavorite;
            set { _isFavorite = value; OnPropertyChanged(); }
        }

        private bool _isPinned;
        public bool IsPinned
        {
            get => _isPinned;
            set
            {
                if (_isPinned != value)
                {
                    _isPinned = value;
                    OnPropertyChanged();
                }
            }
        }

        public PreviewTabItem() { }

        public PreviewTabItem(string title, string targetId)
        {
            Title = title;
            TargetId = targetId;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
