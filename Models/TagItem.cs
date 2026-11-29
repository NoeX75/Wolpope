using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Wolpope.Models
{
    /// <summary>
    /// Модель отдельного тега Wallhaven с флагом выбора.
    /// </summary>
    public class TagItem : INotifyPropertyChanged
    {
        public string Name { get; }
        public string Category { get; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public TagItem(string name, string category)
        {
            Name = name;
            Category = category;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
