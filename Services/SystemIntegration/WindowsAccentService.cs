using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.SystemIntegration
{
    /// <summary>
    /// Извлекает доминирующий акцентный цвет обоев и синхронизирует его с системным акцентом Windows 10/11.
    /// </summary>
    public static class WindowsAccentService
    {
        private const int HWND_BROADCAST = 0xFFFF;
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        private const string DwmKeyPath = @"Software\Microsoft\Windows\DWM";
        private const string ExplorerAccentKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint msg,
            UIntPtr wParam,
            string lParam,
            uint fuFlags,
            uint uTimeout,
            out IntPtr lpdwResult);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto, EntryPoint = "SendMessageTimeout")]
        private static extern IntPtr SendMessageTimeoutRaw(
            IntPtr hWnd,
            uint msg,
            UIntPtr wParam,
            IntPtr lParam,
            uint fuFlags,
            uint uTimeout,
            out IntPtr lpdwResult);

        [DllImport("dwmapi.dll", PreserveSig = false)]
        private static extern void DwmFlush();

        private sealed class RegistryAccentSnapshot
        {
            public object? DwmAccentColor;
            public object? DwmColorizationColor;
            public object? DwmColorizationAfterglow;
            public object? ExpAccentColorMenu;
            public object? ExpStartColorMenu;
            public byte[]? ExpAccentPalette;
        }

        private static readonly object _syncGate = new();
        private static RegistryAccentSnapshot? _backupSnapshot;
        private static string? _lastSyncedPath;
        private static System.Drawing.Color? _lastSyncedColor;

        public static Task SyncFromImageAsync(string? imagePath, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
                return Task.CompletedTask;

            return Task.Run(() =>
            {
                if (token.IsCancellationRequested) return;

                lock (_syncGate)
                {
                    if (string.Equals(_lastSyncedPath, imagePath, StringComparison.OrdinalIgnoreCase))
                        return;

                    try
                    {
                        var color = ExtractDominantAccentColor(imagePath);
                        if (color == null) return;

                        EnsureBackupCaptured();

                        if (_lastSyncedColor.HasValue &&
                            Math.Abs(_lastSyncedColor.Value.R - color.Value.R) < 4 &&
                            Math.Abs(_lastSyncedColor.Value.G - color.Value.G) < 4 &&
                            Math.Abs(_lastSyncedColor.Value.B - color.Value.B) < 4)
                        {
                            _lastSyncedPath = imagePath;
                            return;
                        }

                        ApplyAccentColor(color.Value);
                        _lastSyncedPath = imagePath;
                        _lastSyncedColor = color.Value;
                        AppLogger.Info($"[WindowsAccentService] Synced accent RGB({color.Value.R},{color.Value.G},{color.Value.B}) from {Path.GetFileName(imagePath)}");
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Warn($"[WindowsAccentService] Failed to sync accent: {ex.Message}");
                    }
                }
            }, token);
        }

        public static void RestoreOriginalAccent()
        {
            lock (_syncGate)
            {
                _lastSyncedPath = null;
                _lastSyncedColor = null;

                if (_backupSnapshot == null) return;

                try
                {
                    using (var dwm = Registry.CurrentUser.CreateSubKey(DwmKeyPath))
                    {
                        RestoreDword(dwm, "AccentColor", _backupSnapshot.DwmAccentColor);
                        RestoreDword(dwm, "ColorizationColor", _backupSnapshot.DwmColorizationColor);
                        RestoreDword(dwm, "ColorizationAfterglow", _backupSnapshot.DwmColorizationAfterglow);
                    }

                    using (var exp = Registry.CurrentUser.CreateSubKey(ExplorerAccentKeyPath))
                    {
                        RestoreDword(exp, "AccentColorMenu", _backupSnapshot.ExpAccentColorMenu);
                        RestoreDword(exp, "StartColorMenu", _backupSnapshot.ExpStartColorMenu);
                        if (_backupSnapshot.ExpAccentPalette != null)
                        {
                            exp?.SetValue("AccentPalette", _backupSnapshot.ExpAccentPalette, RegistryValueKind.Binary);
                        }
                    }

                    uint colArgb = _backupSnapshot.DwmColorizationColor != null
                        ? unchecked((uint)Convert.ToInt64(_backupSnapshot.DwmColorizationColor))
                        : 0xC4503A25u;
                    BroadcastThemeChange(colArgb);
                    _backupSnapshot = null;
                    AppLogger.Info("[WindowsAccentService] Restored original Windows accent color.");
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"[WindowsAccentService] RestoreOriginalAccent failed: {ex.Message}");
                }
            }
        }

        private static void EnsureBackupCaptured()
        {
            if (_backupSnapshot != null) return;

            var snap = new RegistryAccentSnapshot();
            try
            {
                using var dwm = Registry.CurrentUser.OpenSubKey(DwmKeyPath, false);
                if (dwm != null)
                {
                    snap.DwmAccentColor = dwm.GetValue("AccentColor");
                    snap.DwmColorizationColor = dwm.GetValue("ColorizationColor");
                    snap.DwmColorizationAfterglow = dwm.GetValue("ColorizationAfterglow");
                }

                using var exp = Registry.CurrentUser.OpenSubKey(ExplorerAccentKeyPath, false);
                if (exp != null)
                {
                    snap.ExpAccentColorMenu = exp.GetValue("AccentColorMenu");
                    snap.ExpStartColorMenu = exp.GetValue("StartColorMenu");
                    snap.ExpAccentPalette = exp.GetValue("AccentPalette") as byte[];
                }
            }
            catch { }

            _backupSnapshot = snap;
        }

        private static void RestoreDword(RegistryKey? key, string name, object? val)
        {
            if (key == null || val == null) return;
            key.SetValue(name, unchecked((int)Convert.ToInt64(val)), RegistryValueKind.DWord);
        }

        private static void ApplyAccentColor(System.Drawing.Color color)
        {
            // Форматы проверены в системном реестре Windows 10/11:
            // DWM\AccentColor и Explorer\AccentColorMenu: 0xAABBGGRR
            // DWM\ColorizationColor и ColorizationAfterglow: 0xAARRGGBB
            uint accentAbgr = (0xFFu << 24) | ((uint)color.B << 16) | ((uint)color.G << 8) | color.R;
            var darker = AdjustBrightness(color, 0.72);
            uint startAbgr = (0xFFu << 24) | ((uint)darker.B << 16) | ((uint)darker.G << 8) | darker.R;
            uint colorizationArgb = (0xC4u << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;

            byte[] palette = BuildAccentPalette(color);

            using (var exp = Registry.CurrentUser.CreateSubKey(ExplorerAccentKeyPath))
            {
                if (exp != null)
                {
                    exp.SetValue("AccentColorMenu", unchecked((int)accentAbgr), RegistryValueKind.DWord);
                    exp.SetValue("StartColorMenu", unchecked((int)startAbgr), RegistryValueKind.DWord);
                    exp.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
                }
            }

            using (var dwm = Registry.CurrentUser.CreateSubKey(DwmKeyPath))
            {
                if (dwm != null)
                {
                    dwm.SetValue("AccentColor", unchecked((int)accentAbgr), RegistryValueKind.DWord);
                    dwm.SetValue("ColorizationColor", unchecked((int)colorizationArgb), RegistryValueKind.DWord);
                    dwm.SetValue("ColorizationAfterglow", unchecked((int)colorizationArgb), RegistryValueKind.DWord);
                }
            }

            BroadcastThemeChange(colorizationArgb);
        }

        private static byte[] BuildAccentPalette(System.Drawing.Color baseColor)
        {
            // 8 оттенков по 4 байта (R, G, B, 0x00) от светлого к тёмному
            double[] factors = { 1.65, 1.42, 1.22, 1.0, 0.80, 0.62, 0.44, 0.28 };
            byte[] palette = new byte[32];

            for (int i = 0; i < 8; i++)
            {
                var c = i < 3
                    ? BlendTowardWhite(baseColor, (factors[i] - 1.0) * 0.85)
                    : AdjustBrightness(baseColor, factors[i]);
                palette[i * 4 + 0] = c.R;
                palette[i * 4 + 1] = c.G;
                palette[i * 4 + 2] = c.B;
                palette[i * 4 + 3] = 0x00;
            }

            return palette;
        }

        private static System.Drawing.Color BlendTowardWhite(System.Drawing.Color c, double amount)
        {
            amount = Math.Clamp(amount, 0.0, 0.9);
            byte r = (byte)Math.Clamp((int)Math.Round(c.R + (255 - c.R) * amount), 0, 255);
            byte g = (byte)Math.Clamp((int)Math.Round(c.G + (255 - c.G) * amount), 0, 255);
            byte b = (byte)Math.Clamp((int)Math.Round(c.B + (255 - c.B) * amount), 0, 255);
            return System.Drawing.Color.FromArgb(r, g, b);
        }

        private static System.Drawing.Color AdjustBrightness(System.Drawing.Color c, double factor)
        {
            byte r = (byte)Math.Clamp((int)Math.Round(c.R * factor), 0, 255);
            byte g = (byte)Math.Clamp((int)Math.Round(c.G * factor), 0, 255);
            byte b = (byte)Math.Clamp((int)Math.Round(c.B * factor), 0, 255);
            return System.Drawing.Color.FromArgb(r, g, b);
        }

        private static void BroadcastThemeChange(uint colorizationArgb)
        {
            SendMessageTimeout(
                (IntPtr)HWND_BROADCAST,
                WM_SETTINGCHANGE,
                UIntPtr.Zero,
                "ImmersiveColorSet",
                SMTO_ABORTIFHUNG,
                400,
                out _);

            SendMessageTimeoutRaw(
                (IntPtr)HWND_BROADCAST,
                WM_DWMCOLORIZATIONCOLORCHANGED,
                (UIntPtr)1,
                (IntPtr)unchecked((int)colorizationArgb),
                SMTO_ABORTIFHUNG,
                400,
                out _);

            try { DwmFlush(); } catch { }
        }

        /// <summary>
        /// Выделяет приятный, насыщенный доминирующий акцентный цвет из изображения (декодируя миниатюру 64px).
        /// </summary>
        public static System.Drawing.Color? ExtractDominantAccentColor(string filePath)
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = 64;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();

            BitmapSource src = bmp;
            if (src.Format != PixelFormats.Bgr24)
            {
                var conv = new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0);
                conv.Freeze();
                src = conv;
            }

            int width = src.PixelWidth;
            int height = src.PixelHeight;
            if (width <= 0 || height <= 0) return null;

            int stride = width * 3;
            byte[] pixels = new byte[stride * height];
            src.CopyPixels(pixels, stride, 0);

            var buckets = new Dictionary<int, (double weight, double rSum, double gSum, double bSum)>();
            double fallbackR = 0, fallbackG = 0, fallbackB = 0;
            int fallbackCount = 0;

            for (int i = 0; i <= pixels.Length - 3; i += 3)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];

                fallbackR += r;
                fallbackG += g;
                fallbackB += b;
                fallbackCount++;

                int max = Math.Max(r, Math.Max(g, b));
                int min = Math.Min(r, Math.Min(g, b));
                double v = max / 255.0;
                double s = max == 0 ? 0.0 : (max - min) / (double)max;

                // Отсеиваем слишком тёмные и выцветшие белые пиксели для красивого акцента
                if (v < 0.14 || (s < 0.08 && v > 0.90))
                    continue;

                double weight = (0.30 + s * 1.9) * (1.0 - Math.Abs(v - 0.56) * 0.7);
                int key = ((r >> 5) << 6) | ((g >> 5) << 3) | (b >> 5);

                if (buckets.TryGetValue(key, out var cur))
                {
                    buckets[key] = (cur.weight + weight, cur.rSum + r * weight, cur.gSum + g * weight, cur.bSum + b * weight);
                }
                else
                {
                    buckets[key] = (weight, r * weight, g * weight, b * weight);
                }
            }

            double finalR, finalG, finalB;
            if (buckets.Count > 0)
            {
                double bestW = -1;
                double bestRSum = 0, bestGSum = 0, bestBSum = 0;
                foreach (var entry in buckets.Values)
                {
                    if (entry.weight > bestW)
                    {
                        bestW = entry.weight;
                        bestRSum = entry.rSum;
                        bestGSum = entry.gSum;
                        bestBSum = entry.bSum;
                    }
                }
                finalR = bestRSum / bestW;
                finalG = bestGSum / bestW;
                finalB = bestBSum / bestW;
            }
            else if (fallbackCount > 0)
            {
                finalR = fallbackR / fallbackCount;
                finalG = fallbackG / fallbackCount;
                finalB = fallbackB / fallbackCount;
            }
            else
            {
                return null;
            }

            // Мягко нормализуем яркость, чтобы акцент Windows всегда оставался читаемым
            double lum = (0.299 * finalR + 0.587 * finalG + 0.114 * finalB) / 255.0;
            if (lum < 0.28 && lum > 0.01)
            {
                double boost = Math.Min(2.4, 0.34 / lum);
                finalR *= boost;
                finalG *= boost;
                finalB *= boost;
            }
            else if (lum > 0.76)
            {
                double scale = 0.70 / lum;
                finalR *= scale;
                finalG *= scale;
                finalB *= scale;
            }
            else if (lum <= 0.01)
            {
                // Чисто чёрные обои -> нейтральный глубокий стальной акцент
                return System.Drawing.Color.FromArgb(64, 92, 128);
            }

            return System.Drawing.Color.FromArgb(
                Math.Clamp((int)Math.Round(finalR), 0, 255),
                Math.Clamp((int)Math.Round(finalG), 0, 255),
                Math.Clamp((int)Math.Round(finalB), 0, 255));
        }
    }
}
