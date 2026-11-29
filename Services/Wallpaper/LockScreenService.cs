using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System.UserProfile;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.Wallpaper
{
    /// <summary>
    /// Сервис установки обоев экрана блокировки через WinRT Windows.System.UserProfile.LockScreen.
    /// </summary>
    public static class LockScreenService
    {
        public static async Task SetLockScreenWallpaperAsync(string imagePath)
        {
            try
            {
                var full = Path.GetFullPath(imagePath);
                AppLogger.Info($"[LockScreenService] Setting lock screen wallpaper: {full}");
                var file = await StorageFile.GetFileFromPathAsync(full);
                await LockScreen.SetImageFileAsync(file);
                AppLogger.Info("[LockScreenService] Lock screen wallpaper set successfully");
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"[LockScreenService] Failed to set lock screen wallpaper: {ex.Message}");
            }
        }

        /// <summary>
        /// Возвращает путь к текущим обоям экрана блокировки Windows.
        /// </summary>
        public static string? GetCurrentLockScreenWallpaperPath()
        {
            // 1. Проверяем ветку Creative Lock Screen (Spotlight / Custom)
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lock Screen\Creative");
                if (key != null)
                {
                    var path = key.GetValue("LandscapeAssetPath") as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        return path;

                    path = key.GetValue("LandscapeAssetPathFallback") as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        return path;
                }
            }
            catch { }

            // 2. Проверяем PersonalizationCSP
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\PersonalizationCSP");
                if (key != null)
                {
                    var path = key.GetValue("LockScreenImagePath") as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        return path;
                }
            }
            catch { }

            // 3. Проверяем кэш приложения Wolpope (последний скачанный и установленный локскрин)
            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var cacheDir = Path.Combine(appData, "Wolpope", "Cache");
                if (Directory.Exists(cacheDir))
                {
                    var latestLock = Directory.GetFiles(cacheDir, "lockscreen_*")
                        .OrderByDescending(f => File.GetLastWriteTime(f))
                        .FirstOrDefault();
                    if (!string.IsNullOrEmpty(latestLock) && File.Exists(latestLock))
                        return latestLock;
                }
            }
            catch { }

            return null;
        }
    }
}
