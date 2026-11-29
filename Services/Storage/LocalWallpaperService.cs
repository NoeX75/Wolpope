using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;
using Wolpope.Helpers;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Wallhaven;

namespace Wolpope.Services.Storage
{
    /// <summary>
    /// Подбор обоев из пользовательских локальных папок
    /// (с учётом Disliked, разрешения/ориентации/соотношения сторон, анти-повтора и яркости День/Ночь).
    /// </summary>
    public static class LocalWallpaperService
    {
        private static readonly Random _rng = new();
        private static readonly ConcurrentDictionary<string, (long Length, DateTime LastWriteUtc, int Width, int Height)> _dimensionCache = new(StringComparer.OrdinalIgnoreCase);

        public static List<string> CollectAllImages(IEnumerable<string>? folders, bool includeSubfolders)
        {
            var results = new List<string>();
            if (folders == null) return results;

            var searchOption = includeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            foreach (var folder in folders)
            {
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                    continue;

                try
                {
                    var files = Directory.EnumerateFiles(folder, "*.*", searchOption)
                        .Where(f => CacheService.IsImageFile(f));
                    results.AddRange(files);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"LocalWallpaperService: failed scanning '{folder}': {ex.Message}");
                }
            }

            return results.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string? PickRandomImage(
            IEnumerable<string>? folders,
            bool includeSubfolders,
            bool avoidRepeats,
            TonePreference toneFilter,
            string? aspectRatio = null,
            string? resolution = null)
        {
            var all = CollectAllImages(folders, includeSubfolders)
                .Where(f => !DislikedService.IsDisliked(f))
                .ToList();

            if (all.Count == 0) return null;

            var (ratioParam, atleastParam) = WallhavenService.BuildRatioAndResolutionParams(aspectRatio, resolution);
            double? targetRatio = ParseRatioValue(ratioParam);
            (int MinW, int MinH)? minDims = ParseMinDimensions(atleastParam);

            List<string> eligible;
            if (targetRatio.HasValue || minDims.HasValue)
            {
                eligible = all.Where(f => MatchesDisplayCriteria(f, targetRatio, minDims)).ToList();
                if (eligible.Count == 0)
                {
                    AppLogger.Warn($"[LocalWallpaperService] No local images matched display filter (ratio={ratioParam ?? "Any"}, minRes={atleastParam ?? "Any"}) out of {all.Count} file(s).");
                    return null;
                }
            }
            else
            {
                eligible = all;
            }

            List<string> pool = eligible;
            if (avoidRepeats)
            {
                var fresh = eligible.Where(f => !RecentHistoryService.IsRecentlyShown(f)).ToList();
                if (fresh.Count > 0)
                    pool = fresh;
            }

            // Перемешиваем пул алгоритмом Фишера-Йетса
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int k = _rng.Next(i + 1);
                (pool[i], pool[k]) = (pool[k], pool[i]);
            }

            if (toneFilter == TonePreference.Any)
            {
                return pool[0];
            }

            // Для локальных папок проверяем светлоту (лимит до 16 случайных кандидатов, чтобы не тормозить)
            int checks = Math.Min(pool.Count, 16);
            for (int i = 0; i < checks; i++)
            {
                if (ImageToneHelper.IsLocalImageToneMatch(pool[i], toneFilter))
                {
                    return pool[i];
                }
            }

            // Если в папке нет подходящей светлоты среди проверенных — возвращаем первый свежий подходящий вариант
            return pool[0];
        }

        private static double? ParseRatioValue(string? ratioParam)
        {
            if (string.IsNullOrWhiteSpace(ratioParam)) return null;
            var parts = ratioParam.Split(new[] { 'x', 'X', ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 &&
                double.TryParse(parts[0], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double rw) &&
                double.TryParse(parts[1], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double rh) &&
                rw > 0 && rh > 0)
            {
                return rw / rh;
            }
            return null;
        }

        private static (int MinW, int MinH)? ParseMinDimensions(string? atleastParam)
        {
            if (string.IsNullOrWhiteSpace(atleastParam)) return null;
            var parts = atleastParam.Split(new[] { 'x', 'X' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 &&
                int.TryParse(parts[0], out int w) &&
                int.TryParse(parts[1], out int h) &&
                w > 0 && h > 0)
            {
                return (w, h);
            }
            return null;
        }

        private static bool MatchesDisplayCriteria(string filePath, double? targetRatio, (int MinW, int MinH)? minDims)
        {
            if (!TryGetImageDimensions(filePath, out int w, out int h))
                return false;

            if (minDims.HasValue && (w < minDims.Value.MinW || h < minDims.Value.MinH))
                return false;

            if (targetRatio.HasValue)
            {
                double tr = targetRatio.Value;
                double imgRatio = (double)w / h;

                // Проверка ориентации (альбомная / портретная)
                if (tr > 1.05 && imgRatio <= 1.0)
                    return false;
                if (tr < 0.95 && imgRatio >= 1.0)
                    return false;

                // Допуск по соотношению сторон (~8.5% чётко отличает 16:9 от 16:10, 4:3 и 21:9,
                // при этом пропускает стандартные вариации 21:9 вроде 2560x1080 и 3440x1440)
                if (Math.Abs(imgRatio - tr) / tr > 0.085)
                    return false;
            }

            return true;
        }

        public static bool TryGetImageDimensions(string filePath, out int width, out int height)
        {
            width = 0;
            height = 0;

            try
            {
                var fi = new FileInfo(filePath);
                if (!fi.Exists) return false;

                if (_dimensionCache.TryGetValue(filePath, out var cached) &&
                    cached.Length == fi.Length &&
                    cached.LastWriteUtc == fi.LastWriteTimeUtc)
                {
                    width = cached.Width;
                    height = cached.Height;
                    return width > 0 && height > 0;
                }

                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var decoder = BitmapDecoder.Create(
                    fs,
                    BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                    BitmapCacheOption.None);

                if (decoder.Frames.Count == 0) return false;

                var frame = decoder.Frames[0];
                width = frame.PixelWidth;
                height = frame.PixelHeight;

                // Учитываем EXIF-ориентацию (поворот на 90/270 градусов меняет ширину и высоту местами)
                if (frame.Metadata is BitmapMetadata meta)
                {
                    try
                    {
                        if (meta.GetQuery("/app1/ifd/{ushort=274}") is ushort orientation && orientation is 5 or 6 or 7 or 8)
                        {
                            (width, height) = (height, width);
                        }
                    }
                    catch { }
                }

                if (width > 0 && height > 0)
                {
                    _dimensionCache[filePath] = (fi.Length, fi.LastWriteTimeUtc, width, height);
                    return true;
                }
            }
            catch { }

            return false;
        }
    }
}
