using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Newtonsoft.Json.Linq;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Helpers
{
    public enum TonePreference
    {
        Any,
        Dark,
        Light
    }

    /// <summary>
    /// Вспомогательный класс для фильтрации обоев по светлоте/темноте:
    /// 1) Подбор параметра colors= для запроса к Wallhaven API.
    /// 2) Взвешенная оценка палитры JSON "colors" до скачивания картинки.
    /// 3) Быстрый попиксельный расчёт средней светлоты (64px) для локальных папок.
    /// </summary>
    public static class ImageToneHelper
    {
        private static readonly string[] DarkWallhavenSwatches = { "000000", "424153" };
        private static readonly string[] LightWallhavenSwatches = { "ffffff", "cccccc", "999999" };

        public static TonePreference ParseTone(string? value)
        {
            if (string.Equals(value, "Dark", StringComparison.OrdinalIgnoreCase))
                return TonePreference.Dark;
            if (string.Equals(value, "Light", StringComparison.OrdinalIgnoreCase))
                return TonePreference.Light;
            return TonePreference.Any;
        }

        public static string? GetWallhavenColorQueryParam(TonePreference tone, Random rng)
        {
            return tone switch
            {
                TonePreference.Dark => DarkWallhavenSwatches[rng.Next(DarkWallhavenSwatches.Length)],
                TonePreference.Light => LightWallhavenSwatches[rng.Next(LightWallhavenSwatches.Length)],
                _ => null
            };
        }

        /// <summary>
        /// Вычисляет взвешенную яркость доминирующей палитры Wallhaven (от 0.0 до 1.0) без скачивания изображения.
        /// Цвета в JSON упорядочены от основного фона к акцентам.
        /// </summary>
        public static double? EstimatePaletteLuminance(JToken? colorsToken)
        {
            if (colorsToken is not JArray arr || arr.Count == 0)
                return null;

            double[] weights = { 0.42, 0.28, 0.15, 0.10, 0.05 };
            double totalWeight = 0;
            double weightedSum = 0;

            for (int i = 0; i < arr.Count && i < weights.Length; i++)
            {
                var hex = arr[i]?.ToString()?.Trim().TrimStart('#');
                if (string.IsNullOrEmpty(hex) || hex.Length != 6)
                    continue;

                if (byte.TryParse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
                    byte.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
                    byte.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
                {
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                    weightedSum += lum * weights[i];
                    totalWeight += weights[i];
                }
            }

            if (totalWeight <= 0) return null;
            return weightedSum / totalWeight;
        }

        public static bool IsWallhavenPaletteMatch(JToken? colorsToken, TonePreference tone)
        {
            if (tone == TonePreference.Any) return true;
            var lum = EstimatePaletteLuminance(colorsToken);
            if (!lum.HasValue) return true;

            return tone switch
            {
                TonePreference.Dark => lum.Value <= 0.42,
                TonePreference.Light => lum.Value >= 0.52,
                _ => true
            };
        }

        /// <summary>
        /// Быстрый расчёт средней яркости локального изображения (декодирует в 64px по ширине).
        /// </summary>
        public static double ComputeImageLuminance(string filePath)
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
            if (width <= 0 || height <= 0) return 0.5;

            int stride = width * 3;
            byte[] pixels = new byte[stride * height];
            src.CopyPixels(pixels, stride, 0);

            double sum = 0;
            int count = width * height;
            for (int i = 0; i <= pixels.Length - 3; i += 3)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                sum += (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            }

            return count > 0 ? sum / count : 0.5;
        }

        public static bool IsLocalImageToneMatch(string filePath, TonePreference tone)
        {
            if (tone == TonePreference.Any) return true;
            try
            {
                double lum = ComputeImageLuminance(filePath);
                return tone switch
                {
                    TonePreference.Dark => lum <= 0.44,
                    TonePreference.Light => lum >= 0.50,
                    _ => true
                };
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"ImageToneHelper failed for {filePath}: {ex.Message}");
                return true;
            }
        }
    }
}
