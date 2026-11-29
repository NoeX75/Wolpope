using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Wolpope.Services.SystemIntegration;
using Wolpope.ViewModels;

namespace Wolpope.Views
{
    public partial class SettingsView : UserControl
    {
        private string? _previousHotkeyText;

        public SettingsView()
        {
            InitializeComponent();
        }

        private void BlacklistTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                e.Handled = true;
                if (DataContext is MainViewModel vm && vm.AddBlacklistProcessCommand.CanExecute(null))
                {
                    vm.AddBlacklistProcessCommand.Execute(null);
                }
            }
        }

        private void WhitelistTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                e.Handled = true;
                if (DataContext is MainViewModel vm && vm.AddWhitelistProcessCommand.CanExecute(null))
                {
                    vm.AddWhitelistProcessCommand.Execute(null);
                }
            }
        }

        private void ExactTimeTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (sender is TextBox tb)
                {
                    var binding = tb.GetBindingExpression(TextBox.TextProperty);
                    binding?.UpdateSource();
                    Keyboard.ClearFocus();
                }
            }
        }

        private void HotkeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                _previousHotkeyText = tb.Text;
                tb.Text = "Press shortcut...";
                HotkeyRecorderHint.Visibility = Visibility.Collapsed;
                if (DataContext is MainViewModel vm)
                {
                    vm.SetHotkeyRecordingPaused(true);
                }
            }
        }

        private void HotkeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                if (tb.Text == "Press shortcut..." && _previousHotkeyText != null)
                {
                    tb.Text = _previousHotkeyText;
                }
                _previousHotkeyText = null;
                HotkeyRecorderHint.Visibility = Visibility.Collapsed;

                if (DataContext is MainViewModel vm)
                {
                    vm.SetHotkeyRecordingPaused(false);
                }
            }
        }

        private void HotkeyBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBox tb && !tb.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                tb.Focus();
            }
        }

        private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox tb) return;

            e.Handled = true;
            Key key = (e.Key == Key.System) ? e.SystemKey : e.Key;

            if (key == Key.Escape)
            {
                if (_previousHotkeyText != null)
                    tb.Text = _previousHotkeyText;
                Keyboard.ClearFocus();
                return;
            }

            if (key == Key.Back || key == Key.Delete)
            {
                ApplyRecordedHotkey(tb, "None");
                Keyboard.ClearFocus();
                return;
            }

            // Игнорируем одиночные нажатия модификаторов
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                return;

            string combo = GlobalHotkeyService.FormatWpfShortcut(Keyboard.Modifiers, key, out int modCount);
            if (modCount < 2)
            {
                HotkeyRecorderHint.Text = "Requires at least 2 modifier keys (e.g. Ctrl+Alt+F9 or Ctrl+Shift+N).";
                HotkeyRecorderHint.Visibility = Visibility.Visible;
                return;
            }

            if (!GlobalHotkeyService.TryParseShortcut(combo, out _, out _))
            {
                HotkeyRecorderHint.Text = $"Key '{key}' is not supported for global hotkeys.";
                HotkeyRecorderHint.Visibility = Visibility.Visible;
                return;
            }

            HotkeyRecorderHint.Visibility = Visibility.Collapsed;
            ApplyRecordedHotkey(tb, combo);
            Keyboard.ClearFocus();
        }

        private void ApplyRecordedHotkey(TextBox tb, string value)
        {
            _previousHotkeyText = value;
            tb.Text = value;

            if (DataContext is not MainViewModel vm) return;

            switch (tb.Tag as string)
            {
                case nameof(MainViewModel.HotkeyNextWallpaper):
                    vm.HotkeyNextWallpaper = value;
                    break;
                case nameof(MainViewModel.HotkeyPreviousWallpaper):
                    vm.HotkeyPreviousWallpaper = value;
                    break;
                case nameof(MainViewModel.HotkeyToggleFavorite):
                    vm.HotkeyToggleFavorite = value;
                    break;
                case nameof(MainViewModel.HotkeyDislikeAndSkip):
                    vm.HotkeyDislikeAndSkip = value;
                    break;
                case nameof(MainViewModel.HotkeyTogglePause):
                    vm.HotkeyTogglePause = value;
                    break;
            }
        }
    }
}
