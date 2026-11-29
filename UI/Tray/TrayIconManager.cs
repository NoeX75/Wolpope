using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Wolpope.Services.Theme;
using Wolpope.ViewModels;

namespace Wolpope.UI.Tray
{
    /// <summary>
    /// Менеджер системного трея (NotifyIcon) с быстрыми действиями (Next, Previous, Favorite, Dislike, Profiles)
    /// и живым статусом в Tooltip.
    /// </summary>
    public class TrayIconManager : IDisposable
    {
        private readonly MainViewModel _vm;
        private readonly Action _showWindowAction;
        private readonly Action _exitAction;

        private NotifyIcon? _trayIcon;
        private ContextMenuStrip? _contextMenu;
        private ToolStripMenuItem? _startStopMenuItem;
        private ToolStripMenuItem? _nextMenuItem;
        private ToolStripMenuItem? _prevMenuItem;
        private ToolStripMenuItem? _favMenuItem;
        private ToolStripMenuItem? _dislikeMenuItem;
        private ToolStripMenuItem? _profilesMenuItem;

        public TrayIconManager(MainViewModel vm, Action showWindowAction, Action exitAction)
        {
            _vm = vm;
            _showWindowAction = showWindowAction;
            _exitAction = exitAction;

            Initialize();
        }

        private void Initialize()
        {
            Icon icon;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                var stream = asm.GetManifestResourceStream("Wolpope.Assets.logo.ico");
                icon = stream != null ? new Icon(stream) : SystemIcons.Application;
            }
            catch
            {
                icon = SystemIcons.Application;
            }

            _trayIcon = new NotifyIcon
            {
                Icon = icon,
                Visible = true,
                Text = "Wolpope - Wallpaper Manager"
            };

            _trayIcon.DoubleClick += (_, _) => _showWindowAction();

            var showItem = new ToolStripMenuItem("Open Dashboard");
            showItem.Click += (_, _) => _showWindowAction();

            _nextMenuItem = new ToolStripMenuItem("Next Wallpaper") { Enabled = !_vm.IsBusy };
            _nextMenuItem.Click += (_, _) =>
            {
                if (_vm.SkipCommand.CanExecute(null))
                    _vm.SkipCommand.Execute(null);
            };

            _prevMenuItem = new ToolStripMenuItem("Previous Wallpaper") { Enabled = _vm.CanGoPrevious };
            _prevMenuItem.Click += (_, _) =>
            {
                if (_vm.PreviousCommand.CanExecute(null))
                    _vm.PreviousCommand.Execute(null);
            };

            _favMenuItem = new ToolStripMenuItem(_vm.IsCurrentWallpaperFavorite ? "Remove from Favorites" : "Add to Favorites")
            {
                Enabled = _vm.CurrentWallpaperPath != null
            };
            _favMenuItem.Click += (_, _) => _vm.ToggleFavoriteDirect();

            _dislikeMenuItem = new ToolStripMenuItem("Dislike & Skip")
            {
                Enabled = _vm.CurrentWallpaperPath != null && !_vm.IsBusy
            };
            _dislikeMenuItem.Click += (_, _) => _vm.DislikeAndSkipDirect();

            _startStopMenuItem = new ToolStripMenuItem(_vm.IsRunning ? "Pause Slideshow" : "Start Slideshow");
            _startStopMenuItem.Click += (_, _) =>
            {
                if (_vm.IsRunning)
                    _vm.StopCommand.Execute(null);
                else
                    _vm.StartCommand.Execute(null);
            };

            _profilesMenuItem = new ToolStripMenuItem("Profiles");
            RebuildProfilesSubmenu();

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => _exitAction();

            _contextMenu = new ContextMenuStrip();
            _contextMenu.Items.Add(showItem);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(_nextMenuItem);
            _contextMenu.Items.Add(_prevMenuItem);
            _contextMenu.Items.Add(_favMenuItem);
            _contextMenu.Items.Add(_dislikeMenuItem);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(_startStopMenuItem);
            _contextMenu.Items.Add(_profilesMenuItem);
            _contextMenu.Items.Add(new ToolStripSeparator());
            _contextMenu.Items.Add(exitItem);

            UpdateTheme(ThemeManager.IsCurrentDark);
            UpdateTooltip();

            _trayIcon.ContextMenuStrip = _contextMenu;

            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.ProfileNames.CollectionChanged += OnProfileNamesChanged;
            ThemeManager.ThemeChanged += OnThemeChanged;
        }

        private void RebuildProfilesSubmenu()
        {
            if (_profilesMenuItem == null) return;
            _profilesMenuItem.DropDownItems.Clear();

            foreach (var name in _vm.ProfileNames)
            {
                var item = new ToolStripMenuItem(name)
                {
                    Checked = string.Equals(name, _vm.ActiveProfileName, StringComparison.Ordinal)
                };
                string captured = name;
                item.Click += (_, _) => _vm.SwitchProfileCommand.Execute(captured);
                _profilesMenuItem.DropDownItems.Add(item);
            }
        }

        private void OnProfileNamesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            RebuildProfilesSubmenu();
        }

        private void UpdateTooltip()
        {
            if (_trayIcon == null) return;

            string text = _vm.IsRunning
                ? $"Wolpope · {_vm.CountdownText} · {_vm.ActiveProfileName}"
                : $"Wolpope · {_vm.StatusText}";

            if (text.Length > 63)
                text = text[..60] + "...";

            try { _trayIcon.Text = text; } catch { }
        }

        private void UpdateTheme(bool isDark)
        {
            if (_contextMenu == null) return;
            _contextMenu.BackColor = isDark ? Color.FromArgb(22, 25, 34) : Color.FromArgb(255, 255, 255);
            _contextMenu.ForeColor = isDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            _contextMenu.Renderer = new ModernToolStripRenderer(isDark);
        }

        private void OnThemeChanged(bool isDark) => UpdateTheme(isDark);

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.IsRunning):
                    if (_startStopMenuItem != null)
                        _startStopMenuItem.Text = _vm.IsRunning ? "Pause Slideshow" : "Start Slideshow";
                    UpdateTooltip();
                    break;
                case nameof(MainViewModel.IsBusy):
                    if (_nextMenuItem != null)
                        _nextMenuItem.Enabled = !_vm.IsBusy;
                    if (_prevMenuItem != null)
                        _prevMenuItem.Enabled = _vm.CanGoPrevious;
                    if (_dislikeMenuItem != null)
                        _dislikeMenuItem.Enabled = _vm.CurrentWallpaperPath != null && !_vm.IsBusy;
                    break;
                case nameof(MainViewModel.CanGoPrevious):
                    if (_prevMenuItem != null)
                        _prevMenuItem.Enabled = _vm.CanGoPrevious;
                    break;
                case nameof(MainViewModel.CurrentWallpaperPath):
                case nameof(MainViewModel.IsCurrentWallpaperFavorite):
                    if (_favMenuItem != null)
                    {
                        _favMenuItem.Enabled = _vm.CurrentWallpaperPath != null;
                        _favMenuItem.Text = _vm.IsCurrentWallpaperFavorite ? "Remove from Favorites" : "Add to Favorites";
                    }
                    if (_dislikeMenuItem != null)
                        _dislikeMenuItem.Enabled = _vm.CurrentWallpaperPath != null && !_vm.IsBusy;
                    break;
                case nameof(MainViewModel.CountdownText):
                case nameof(MainViewModel.StatusText):
                    UpdateTooltip();
                    break;
                case nameof(MainViewModel.ActiveProfileName):
                    RebuildProfilesSubmenu();
                    UpdateTooltip();
                    break;
            }
        }

        public void Dispose()
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ProfileNames.CollectionChanged -= OnProfileNamesChanged;
            ThemeManager.ThemeChanged -= OnThemeChanged;

            if (_contextMenu != null)
            {
                _contextMenu.Dispose();
                _contextMenu = null;
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
    }
}
