using System;
using System.Windows;
using System.Windows.Input;
using Wolpope.Services.Theme;
using Wolpope.UI.Helpers;

namespace Wolpope.Views
{
    public partial class DislikedWindow : Window
    {
        public DislikedWindow()
        {
            InitializeComponent();
            SourceInitialized += OnSourceInitialized;
            KeyDown += DislikedWindow_KeyDown;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            DwmHelper.SetImmersiveDarkMode(this, ThemeManager.IsCurrentDark);
            ThemeManager.ThemeChanged += OnThemeChanged;
        }

        private void OnThemeChanged(bool isDark)
        {
            Dispatcher.Invoke(() => DwmHelper.SetImmersiveDarkMode(this, isDark));
        }

        protected override void OnClosed(EventArgs e)
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            base.OnClosed(e);
        }

        private void DislikedWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
