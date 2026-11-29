using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wolpope.Helpers;
using Wolpope.Models;
using Wolpope.Services.Storage;
using Wolpope.ViewModels;

namespace Wolpope.Views
{
    public partial class FavoritesView : UserControl
    {
        private DispatcherTimer? _clickTimer;
        private FavoriteItem? _pendingItem;

        public FavoritesView()
        {
            InitializeComponent();
        }

        private MainViewModel? GetVm()
            => (DataContext as MainViewModel) ?? (Application.Current?.MainWindow?.DataContext as MainViewModel);

        private void OnFavoritesContainerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width <= 0) return;
            // Ширина одной карточки: 180 + Margin 8*2 = 196px (+ небольшой запас под скроллбар)
            int cols = Math.Max(1, (int)((e.NewSize.Width - 20) / 196.0));
            GetVm()?.UpdateFavoritesColumnCount(cols);
        }

        private void OnThumbnailLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is FavoriteItem item)
            {
                GetVm()?.RequestFavoriteThumbnail(item);
            }
        }

        private static bool IsInsideButton(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is Button) return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void OnThumbnailMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;

            if (sender is FrameworkElement fe && fe.DataContext is FavoriteItem item)
            {
                if (e.ClickCount >= 2)
                {
                    // Двойной клик: отменяем полноэкранный предпросмотр и переключаем выделение
                    _clickTimer?.Stop();
                    _pendingItem = null;
                    item.IsSelected = !item.IsSelected;
                    RelayCommand.RaiseCanExecuteChanged();
                    e.Handled = true;
                }
                else if (e.ClickCount == 1)
                {
                    // Одиночный клик: взводим короткий таймер (220 мс) для открытия просмотра на всё окно
                    _pendingItem = item;
                    _clickTimer?.Stop();
                    _clickTimer = new DispatcherTimer(DispatcherPriority.Normal)
                    {
                        Interval = TimeSpan.FromMilliseconds(220)
                    };
                    _clickTimer.Tick += (s, args) =>
                    {
                        _clickTimer?.Stop();
                        if (_pendingItem != null)
                        {
                            var target = _pendingItem;
                            _pendingItem = null;
                            GetVm()?.OpenFullWindowPreview(target);
                        }
                    };
                    _clickTimer.Start();
                }
            }
        }

        private void OnFavoritesDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                e.Data.GetData(DataFormats.FileDrop) is string[] dropped &&
                HasAnyDroppableImageOrFolder(dropped))
            {
                e.Effects = DragDropEffects.Copy;
                FavoritesDropOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                FavoritesDropOverlay.Visibility = Visibility.Collapsed;
            }
            e.Handled = true;
        }

        private void OnFavoritesDragLeave(object sender, DragEventArgs e)
        {
            var pos = e.GetPosition(FavoritesRootGrid);
            if (pos.X <= 0 || pos.Y <= 0 || pos.X >= FavoritesRootGrid.ActualWidth || pos.Y >= FavoritesRootGrid.ActualHeight)
            {
                FavoritesDropOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void OnFavoritesDrop(object sender, DragEventArgs e)
        {
            FavoritesDropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop) ||
                e.Data.GetData(DataFormats.FileDrop) is not string[] dropped)
                return;

            var images = new List<string>();
            var dirs = new List<string>();
            foreach (var p in dropped)
            {
                if (File.Exists(p) && CacheService.IsImageFile(p))
                    images.Add(p);
                else if (Directory.Exists(p))
                    dirs.Add(p);
            }

            if (dirs.Count > 0)
            {
                images.AddRange(LocalWallpaperService.CollectAllImages(dirs, includeSubfolders: true));
            }

            if (images.Count > 0)
            {
                GetVm()?.AddFavoritesFromPaths(images.Distinct(StringComparer.OrdinalIgnoreCase));
            }
            e.Handled = true;
        }

        private static bool HasAnyDroppableImageOrFolder(string[] paths)
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) return true;
                if (File.Exists(p) && CacheService.IsImageFile(p)) return true;
            }
            return false;
        }
    }
}
