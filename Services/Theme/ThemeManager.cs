using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using Wolpope.Services.Diagnostics;
using Wolpope.UI.Helpers;

namespace Wolpope.Services.Theme
{
    public enum AppTheme
    {
        System,
        Dark,
        Light
    }

    /// <summary>
    /// Сервис управления темами оформления (Dark, Light, System) с динамической подменой ресурсов WPF.
    /// </summary>
    public static class ThemeManager
    {
        private static AppTheme _currentTheme = AppTheme.System;
        private static bool _isSystemListenerRegistered = false;

        public static event Action<bool>? ThemeChanged; // arg is boolean: isDark

        public static AppTheme CurrentTheme => _currentTheme;
        public static bool IsCurrentDark { get; private set; } = true;

        static ThemeManager()
        {
            RegisterSystemThemeListener();
        }

        public static void SetTheme(string? themeName)
        {
            if (Enum.TryParse<AppTheme>(themeName, true, out var theme))
            {
                SetTheme(theme);
            }
            else
            {
                SetTheme(AppTheme.System);
            }
        }

        public static void SetTheme(AppTheme theme)
        {
            _currentTheme = theme;
            ApplyCurrentTheme();
        }

        public static void ApplyCurrentTheme()
        {
            bool isDark = _currentTheme switch
            {
                AppTheme.Dark => true,
                AppTheme.Light => false,
                AppTheme.System => IsWindowsInDarkMode(),
                _ => true
            };

            IsCurrentDark = isDark;
            string dictSource = isDark ? "/Theme/ColorsDark.xaml" : "/Theme/ColorsLight.xaml";

            try
            {
                var app = Application.Current;
                if (app != null)
                {
                    var uri = new Uri(dictSource, UriKind.RelativeOrAbsolute);
                    var newDict = new ResourceDictionary { Source = uri };

                    // 1. Обновляем все кисти и цвета напрямую в словаре app.Resources
                    foreach (var key in newDict.Keys)
                    {
                        app.Resources[key] = newDict[key];
                    }

                    // 2. Также подменяем в MergedDictionaries
                    var merged = app.Resources.MergedDictionaries;
                    ResourceDictionary? existingColorsDict = null;

                    foreach (var d in merged)
                    {
                        var src = d.Source?.OriginalString ?? "";
                        if (src.Contains("Colors", StringComparison.OrdinalIgnoreCase))
                        {
                            existingColorsDict = d;
                            break;
                        }
                    }

                    if (existingColorsDict != null)
                    {
                        merged.Remove(existingColorsDict);
                    }

                    merged.Insert(0, newDict);

                    // 3. Обновляем DWM режим рамки окна
                    foreach (Window window in app.Windows)
                    {
                        DwmHelper.SetImmersiveDarkMode(window, isDark);
                    }
                }

                ThemeChanged?.Invoke(isDark);
                AppLogger.Info($"Theme applied: {_currentTheme} (isDark={isDark})");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to apply theme", ex);
            }
        }

        private static bool IsWindowsInDarkMode()
        {
            try
            {
                const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                using var key = Registry.CurrentUser.OpenSubKey(keyPath);
                var val = key?.GetValue("AppsUseLightTheme");
                if (val is int intVal)
                {
                    return intVal == 0; // 0 = Dark, 1 = Light
                }
            }
            catch { }
            return true;
        }

        private static void RegisterSystemThemeListener()
        {
            if (_isSystemListenerRegistered) return;
            try
            {
                SystemEvents.UserPreferenceChanged += (s, e) =>
                {
                    if (_currentTheme == AppTheme.System)
                    {
                        Application.Current?.Dispatcher.Invoke(ApplyCurrentTheme);
                    }
                };
                _isSystemListenerRegistered = true;
            }
            catch { }
        }
    }
}
