using System.ComponentModel;
using System.IO;
using System.Windows.Media.Imaging;
using Wolpope.Services.Storage;

namespace Wolpope.Models
{
    public class FavoriteItem : INotifyPropertyChanged
    {
        public string FilePath { get; set; } = "";
        public string FileName => Path.GetFileName(FilePath);
        public bool IsWallhaven => !string.IsNullOrEmpty(DislikedService.ExtractWallhavenId(FilePath));

        private BitmapImage? _thumbnail;
        public BitmapImage? Thumbnail
        {
            get => _thumbnail;
            set
            {
                if (!ReferenceEquals(_thumbnail, value))
                {
                    _thumbnail = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
                }
            }
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }
        }

        public bool IsThumbnailRequested { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
