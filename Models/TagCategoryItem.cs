using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Wolpope.Models
{
    /// <summary>
    /// Модель категории тегов с поддержкой тристабильного выбора (все / часть / ничего).
    /// </summary>
    public class TagCategoryItem : INotifyPropertyChanged
    {
        private bool? _isAllSelected = false;
        private bool _isUpdating = false;

        public string CategoryName { get; }
        public ObservableCollection<TagItem> Tags { get; }

        public TagCategoryItem(string categoryName, IEnumerable<TagItem> tags)
        {
            CategoryName = categoryName;
            Tags = new ObservableCollection<TagItem>(tags);

            foreach (var tag in Tags)
            {
                tag.PropertyChanged += Tag_PropertyChanged;
            }
            UpdateIsAllSelected();
        }

        public bool? IsAllSelected
        {
            get => _isAllSelected;
            set
            {
                if (_isAllSelected != value)
                {
                    _isAllSelected = value;
                    OnPropertyChanged();

                    if (_isAllSelected.HasValue)
                    {
                        _isUpdating = true;
                        foreach (var tag in Tags)
                        {
                            if (tag.IsSelected != _isAllSelected.Value)
                                tag.IsSelected = _isAllSelected.Value;
                        }
                        _isUpdating = false;
                    }
                }
            }
        }

        private void Tag_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_isUpdating && e.PropertyName == nameof(TagItem.IsSelected))
            {
                UpdateIsAllSelected();
            }
        }

        private void UpdateIsAllSelected()
        {
            if (_isUpdating) return;

            int selectedCount = Tags.Count(t => t.IsSelected);
            bool? newValue = selectedCount == Tags.Count ? true :
                             selectedCount == 0 ? false :
                             (bool?)null;

            if (_isAllSelected != newValue)
            {
                _isAllSelected = newValue;
                OnPropertyChanged(nameof(IsAllSelected));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
