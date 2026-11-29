using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Wallpaper.Native;

namespace Wolpope.Services.Wallpaper
{
    /// <summary>
    /// Сервис установки обоев рабочего стола Windows (как на все мониторы, так и по отдельности).
    /// </summary>
    public static class DesktopWallpaperService
    {
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(
            int uAction, int uParam, string lpvParam, int fuWinIni);

        public static DesktopWallpaperPosition ParsePosition(string? fitMode)
        {
            if (string.Equals(fitMode, "Fit", StringComparison.OrdinalIgnoreCase))
                return DesktopWallpaperPosition.Fit;
            if (string.Equals(fitMode, "Stretch", StringComparison.OrdinalIgnoreCase))
                return DesktopWallpaperPosition.Stretch;
            if (string.Equals(fitMode, "Tile", StringComparison.OrdinalIgnoreCase))
                return DesktopWallpaperPosition.Tile;
            if (string.Equals(fitMode, "Center", StringComparison.OrdinalIgnoreCase))
                return DesktopWallpaperPosition.Center;
            if (string.Equals(fitMode, "Span", StringComparison.OrdinalIgnoreCase))
                return DesktopWallpaperPosition.Span;
            return DesktopWallpaperPosition.Fill;
        }

        public static void ApplyPosition(string? fitMode)
        {
            ApplyPosition(ParsePosition(fitMode));
        }

        public static void ApplyPosition(DesktopWallpaperPosition position)
        {
            try
            {
                var wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
                wallpaper.SetPosition(position);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"[DesktopWallpaperService] COM SetPosition failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Устанавливает обои сразу на все мониторы с заданным режимом расположения (Fill, Fit, Span и др.).
        /// </summary>
        public static void SetDesktopWallpaper(string imagePath, string? fitMode = null)
        {
            var fullPath = Path.GetFullPath(imagePath);
            var pos = ParsePosition(fitMode);
            AppLogger.Info($"[DesktopWallpaperService] Setting desktop wallpaper ({pos}): {fullPath}");

            try
            {
                ApplyPosition(pos);
            }
            catch { }

            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, fullPath,
                                 SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);

            try
            {
                // Повторно применяем позицию после SPI, чтобы гарантировать Fill/Fit/Span/Center
                ApplyPosition(pos);
            }
            catch { }
        }

        /// <summary>
        /// Устанавливает обои для конкретного монитора по его DevicePath через COM интерфейс IDesktopWallpaper.
        /// </summary>
        public static void SetWallpaperForMonitor(string monitorDevicePath, string imagePath, string? fitMode = null)
        {
            var pos = ParsePosition(fitMode);
            try
            {
                var fullPath = Path.GetFullPath(imagePath);
                AppLogger.Info($"[DesktopWallpaperService] Setting wallpaper for monitor {monitorDevicePath} ({pos}): {fullPath}");
                var wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
                wallpaper.SetPosition(pos);
                wallpaper.SetWallpaper(monitorDevicePath, fullPath);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"[DesktopWallpaperService] COM SetWallpaper failed ({ex.Message}), fallback to SPI");
                SetDesktopWallpaper(imagePath, fitMode);
            }
        }

        /// <summary>
        /// Возвращает путь к текущим обоям Windows для указанного монитора (или общим обоям).
        /// Считывает актуальный файл, даже если обои были установлены не через Wolpope.
        /// </summary>
        public static string? GetWallpaperForMonitor(string? monitorDevicePath, int monitorIndex = -1)
        {
            // 1. Попытка через официальный COM-интерфейс Windows IDesktopWallpaper
            try
            {
                var wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
                if (!string.IsNullOrEmpty(monitorDevicePath))
                {
                    var path = wallpaper.GetWallpaper(monitorDevicePath);
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        return path;
                }

                if (monitorIndex >= 0)
                {
                    uint count = wallpaper.GetMonitorDevicePathCount();
                    if ((uint)monitorIndex < count)
                    {
                        var dev = wallpaper.GetMonitorDevicePathAt((uint)monitorIndex);
                        if (!string.IsNullOrEmpty(dev))
                        {
                            var path = wallpaper.GetWallpaper(dev);
                            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                                return path;
                        }
                    }
                }
                else
                {
                    uint count = wallpaper.GetMonitorDevicePathCount();
                    if (count > 0)
                    {
                        var firstMon = wallpaper.GetMonitorDevicePathAt(0);
                        if (!string.IsNullOrEmpty(firstMon))
                        {
                            var path = wallpaper.GetWallpaper(firstMon);
                            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                                return path;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"[DesktopWallpaperService] COM GetWallpaper failed: {ex.Message}");
            }

            // 2. Попытка считывания файлов обоев Windows в AppData (Transcoded_000, Transcoded_001, TranscodedWallpaper)
            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var themesDir = Path.Combine(appData, @"Microsoft\Windows\Themes");

                if (monitorIndex >= 0)
                {
                    var perMonFile = Path.Combine(themesDir, $"Transcoded_{monitorIndex:D3}");
                    if (File.Exists(perMonFile))
                        return perMonFile;
                }

                var transcoded = Path.Combine(themesDir, "TranscodedWallpaper");
                if (File.Exists(transcoded))
                    return transcoded;
            }
            catch { }

            // 3. Fallback: реестр Windows (WallPaper)
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                var val = key?.GetValue("WallPaper") as string;
                if (!string.IsNullOrEmpty(val) && File.Exists(val))
                    return val;
            }
            catch { }

            return null;
        }
    }
}
