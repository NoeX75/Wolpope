using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Newtonsoft.Json.Linq;
using Wolpope.Helpers;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Storage;

namespace Wolpope.Services.Wallhaven
{
    public record WallhavenSearchResult(string? ImageUrl, bool NetworkError);
    public record WallhavenBrowseEntry(string Id, string ImageUrl, string ThumbUrl, string PageUrl, string Resolution, string Category, string Purity);
    public record WallhavenBrowseResult(List<WallhavenBrowseEntry> Items, int CurrentPage, int LastPage, bool NetworkError);

    /// <summary>
    /// Сервис для работы с Wallhaven.cc API (поиск и загрузка картинок).
    /// Поддерживает анти-повтор, фильтрацию светлоты День/Ночь (сначала через запрос colors и JSON палитру),
    /// проверку доступности сети и передачу seed.
    /// </summary>
    public static class WallhavenService
    {
        private static readonly HttpClient _http;
        private static readonly Random _pageRng = new();

        static WallhavenService()
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            _http.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36 Wolpope/0.9.7");
        }

        public static bool IsNetworkLikelyAvailable()
        {
            try
            {
                return NetworkInterface.GetIsNetworkAvailable();
            }
            catch
            {
                return true;
            }
        }

        private static string GenerateSeed()
        {
            const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            Span<char> buf = stackalloc char[6];
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = chars[_pageRng.Next(chars.Length)];
            }
            return new string(buf);
        }

        /// <summary>
        /// Вычисляет параметры ratios и atleast для запроса к Wallhaven API с учетом эквивалентов.
        /// </summary>
        public static (string? ratioParam, string? atleastParam) BuildRatioAndResolutionParams(string? ratio, string? resolution)
        {
            string? ratioParam = null;
            string? atleastParam = null;

            if (!string.IsNullOrWhiteSpace(ratio) &&
                !ratio.Equals("Any", StringComparison.OrdinalIgnoreCase) &&
                !ratio.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                // Формат Wallhaven: 16x9, 16x10, 21x9, 32x9, 4x3, 5x4, 9x16
                ratioParam = ratio.Trim().Replace(":", "x").ToLowerInvariant();
            }

            if (!string.IsNullOrWhiteSpace(resolution) &&
                !resolution.Equals("Any", StringComparison.OrdinalIgnoreCase) &&
                !resolution.Equals("Auto", StringComparison.OrdinalIgnoreCase))
            {
                var res = resolution.Trim();

                if (res.Contains("x") || res.Contains("X"))
                {
                    atleastParam = res.Replace("X", "x");
                }
                else
                {
                    var r = ratioParam ?? "16x9";
                    bool is21x9 = r == "21x9";
                    bool is32x9 = r == "32x9";
                    bool is16x10 = r == "16x10";
                    bool is4x3 = r == "4x3";
                    bool is5x4 = r == "5x4";
                    bool is9x16 = r == "9x16";

                    if (res.IndexOf("4K", StringComparison.OrdinalIgnoreCase) >= 0 || res.IndexOf("2160", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (is21x9) atleastParam = "5120x2160";
                        else if (is32x9) atleastParam = "7680x2160";
                        else if (is16x10) atleastParam = "3840x2400";
                        else if (is9x16) atleastParam = "2160x3840";
                        else atleastParam = "3840x2160";
                    }
                    else if (res.IndexOf("2K", StringComparison.OrdinalIgnoreCase) >= 0 || res.IndexOf("1440", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (is21x9) atleastParam = "3440x1440";
                        else if (is32x9) atleastParam = "5120x1440";
                        else if (is16x10) atleastParam = "2560x1600";
                        else if (is4x3) atleastParam = "1920x1440";
                        else if (is9x16) atleastParam = "1440x2560";
                        else atleastParam = "2560x1440";
                    }
                    else if (res.IndexOf("1080", StringComparison.OrdinalIgnoreCase) >= 0 || res.IndexOf("Full", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (is21x9) atleastParam = "2560x1080";
                        else if (is32x9) atleastParam = "3840x1080";
                        else if (is16x10) atleastParam = "1920x1200";
                        else if (is4x3) atleastParam = "1440x1080";
                        else if (is9x16) atleastParam = "1080x1920";
                        else atleastParam = "1920x1080";
                    }
                }
            }

            return (ratioParam, atleastParam);
        }

        private static string NormalizeBitmask3(string? mask, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(mask) && mask.Length == 3 && mask.All(c => c is '0' or '1') && mask != "000")
                return mask;
            return fallback;
        }

        private static bool IsItemMaskMatch(string? value, string mask, string opt0, string opt1, string opt2)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            if (value.Equals(opt0, StringComparison.OrdinalIgnoreCase)) return mask[0] == '1';
            if (value.Equals(opt1, StringComparison.OrdinalIgnoreCase)) return mask[1] == '1';
            if (value.Equals(opt2, StringComparison.OrdinalIgnoreCase)) return mask[2] == '1';
            return true;
        }

        private static bool IsEntryAllowed(JToken? item, string safePurity, string safeCategories)
        {
            var pur = item?["purity"]?.ToString();
            var cat = item?["category"]?.ToString();
            if (safePurity[2] != '1' && string.Equals(pur, "nsfw", StringComparison.OrdinalIgnoreCase))
                return false;
            return IsItemMaskMatch(pur, safePurity, "sfw", "sketchy", "nsfw")
                && IsItemMaskMatch(cat, safeCategories, "general", "anime", "people");
        }

        public static Task<string?> SearchRandomImageUrlAsync(string? tags, string? ratio = null, string? resolution = null)
            => SearchRandomImageDetailedAsync(tags, ratio, resolution, TonePreference.Any, true, "100", "111", null).ContinueWith(t => t.Result.ImageUrl);

        /// <summary>
        /// Ищет случайное изображение на Wallhaven с поддержкой:
        /// - выбора чистоты контента (purity) и категорий (General / Anime / People),
        /// - опционального персонального API Key,
        /// - фильтрации светлоты День/Ночь (запрос &colors= + взвешенный анализ палитры JSON),
        /// - анти-повтора и определения сетевых сбоев.
        /// </summary>
        public static async Task<WallhavenSearchResult> SearchRandomImageDetailedAsync(
            string? tags,
            string? ratio = null,
            string? resolution = null,
            TonePreference toneFilter = TonePreference.Any,
            bool avoidRepeats = true,
            string purity = "100",
            string categories = "111",
            string? apiKey = null)
        {
            if (!IsNetworkLikelyAvailable())
            {
                return new WallhavenSearchResult(null, true);
            }

            var query = tags?.Trim();
            var (ratioParam, atleastParam) = BuildRatioAndResolutionParams(ratio, resolution);
            var queryPart = !string.IsNullOrWhiteSpace(query) ? $"&q={Uri.EscapeDataString(query)}" : "";
            string safePurity = NormalizeBitmask3(purity, "100");
            string safeCategories = NormalizeBitmask3(categories, "111");
            string trimmedKey = apiKey?.Trim() ?? "";
            string apiKeyPart = trimmedKey.Length > 0 ? $"&apikey={Uri.EscapeDataString(trimmedKey)}" : "";
            var seed = GenerateSeed();

            string? fallbackRecentMatch = null;
            string? fallbackWrongToneMatch = null;
            bool hadNetworkFailure = false;
            bool hadValidResponse = false;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                var page = _pageRng.Next(1, 5);

                var extraParams = $"&seed={seed}";
                if (!string.IsNullOrEmpty(ratioParam))
                    extraParams += $"&ratios={Uri.EscapeDataString(ratioParam)}";

                // На первых попытках ищем со строгим разрешением; далее ослабляем atleast
                if (!string.IsNullOrEmpty(atleastParam) && attempt < 2)
                    extraParams += $"&atleast={Uri.EscapeDataString(atleastParam)}";

                // На первых двух попытках передаём фильтр цвета прямо в запрос Wallhaven API
                if (toneFilter != TonePreference.Any && attempt < 2)
                {
                    var swatch = ImageToneHelper.GetWallhavenColorQueryParam(toneFilter, _pageRng);
                    if (!string.IsNullOrEmpty(swatch))
                        extraParams += $"&colors={swatch}";
                }

                var url = $"https://wallhaven.cc/api/v1/search?sorting=random&purity={safePurity}&categories={safeCategories}{queryPart}{extraParams}{apiKeyPart}&page={page}";

                try
                {
                    var response = await _http.GetStringAsync(url);
                    hadValidResponse = true;
                    var json = JObject.Parse(response);
                    var data = json["data"] as JArray;

                    if (data == null || data.Count == 0)
                    {
                        url = $"https://wallhaven.cc/api/v1/search?sorting=random&purity={safePurity}&categories={safeCategories}{queryPart}{extraParams}{apiKeyPart}";
                        response = await _http.GetStringAsync(url);
                        json = JObject.Parse(response);
                        data = json["data"] as JArray;

                        if (data == null || data.Count == 0) continue;
                    }

                    // Перемешиваем кандидатов для равномерного случайного выбора
                    var candidates = data.ToList();
                    for (int i = candidates.Count - 1; i > 0; i--)
                    {
                        int k = _pageRng.Next(i + 1);
                        (candidates[i], candidates[k]) = (candidates[k], candidates[i]);
                    }

                    foreach (var item in candidates)
                    {
                        var imgPath = item?["path"]?.ToString();
                        var imgId = item?["id"]?.ToString();
                        if (string.IsNullOrWhiteSpace(imgPath)) continue;
                        if (!IsEntryAllowed(item, safePurity, safeCategories)) continue;

                        if (DislikedService.IsDisliked(imgPath) || (!string.IsNullOrEmpty(imgId) && DislikedService.IsDisliked(imgId)))
                        {
                            AppLogger.Info($"[WallhavenService] Skipped disliked candidate: ID={imgId} Path={imgPath}");
                            continue;
                        }

                        // Дополнительная валидация пропорций на стороне клиента
                        if (!string.IsNullOrEmpty(ratioParam))
                        {
                            var rStr = item?["ratio"]?.ToString();
                            if (double.TryParse(rStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double candRatio))
                            {
                                if (ratioParam == "16x9" && (candRatio < 1.65 || candRatio > 1.88)) continue;
                                if (ratioParam == "16x10" && (candRatio < 1.50 || candRatio > 1.68)) continue;
                                if (ratioParam == "21x9" && candRatio < 2.10) continue;
                                if (ratioParam == "9x16" && candRatio > 0.70) continue;
                            }
                        }

                        bool isRecent = avoidRepeats && (RecentHistoryService.IsRecentlyShown(imgPath) || (!string.IsNullOrEmpty(imgId) && RecentHistoryService.IsRecentlyShown(imgId)));
                        bool toneOk = ImageToneHelper.IsWallhavenPaletteMatch(item?["colors"], toneFilter);

                        if (!toneOk)
                        {
                            if (!isRecent) fallbackWrongToneMatch ??= imgPath;
                            continue;
                        }

                        if (isRecent)
                        {
                            fallbackRecentMatch ??= imgPath;
                            continue;
                        }

                        AppLogger.Info($"[WallhavenService] Selected wallpaper: {imgPath} (tags: {query ?? "<random>"}, tone: {toneFilter})");
                        return new WallhavenSearchResult(imgPath, false);
                    }
                }
                catch (HttpRequestException ex)
                {
                    hadNetworkFailure = true;
                    AppLogger.Warn($"[WallhavenService] Network failure (attempt {attempt + 1}): {ex.Message}");
                }
                catch (TaskCanceledException ex)
                {
                    hadNetworkFailure = true;
                    AppLogger.Warn($"[WallhavenService] Request timeout (attempt {attempt + 1}): {ex.Message}");
                }
                catch (Exception ex)
                {
                    var safeUrl = apiKeyPart.Length > 0 ? url.Replace(apiKeyPart, "&apikey=***") : url;
                    AppLogger.Warn($"[WallhavenService] Search request failed (attempt {attempt + 1}, url: {safeUrl}): {ex.Message}");
                }
            }

            if (fallbackRecentMatch != null)
            {
                AppLogger.Info($"[WallhavenService] Reusing recent match (fresh pool exhausted): {fallbackRecentMatch}");
                return new WallhavenSearchResult(fallbackRecentMatch, false);
            }

            if (fallbackWrongToneMatch != null)
            {
                AppLogger.Info($"[WallhavenService] Relaxing tone filter to avoid empty search: {fallbackWrongToneMatch}");
                return new WallhavenSearchResult(fallbackWrongToneMatch, false);
            }

            return new WallhavenSearchResult(null, hadNetworkFailure && !hadValidResponse);
        }

        /// <summary>
        /// Скачивает изображение потоком с указанным префиксом ("desktop", "monitor0", "lockscreen").
        /// Сохраняет оригинальное имя файла Wallhaven для точного распознавания дубликатов и дизлайков.
        /// </summary>
        public static async Task<string> DownloadImageAsync(string imageUrl, string prefix = "desktop")
        {
            AppLogger.Info($"[WallhavenService] Downloading image: {imageUrl} (prefix={prefix})");
            if (DislikedService.IsDisliked(imageUrl))
            {
                throw new InvalidOperationException($"Aborting download: image is in Disliked list ({imageUrl})");
            }

            var ext = Path.GetExtension(new Uri(imageUrl).AbsolutePath);
            if (string.IsNullOrEmpty(ext)) ext = ".jpg";

            var uriFileName = Path.GetFileName(new Uri(imageUrl).AbsolutePath);
            if (string.IsNullOrWhiteSpace(uriFileName) || uriFileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                uriFileName = $"{Guid.NewGuid():N}{ext}";
            }

            var fileName = $"{prefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{uriFileName}";
            var filePath = Path.Combine(CacheService.CacheDir, fileName);

            using var response = await _http.GetAsync(imageUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            await response.Content.CopyToAsync(fs);

            AppLogger.Info($"[WallhavenService] Download complete: {filePath}");
            return filePath;
        }

        /// <summary>
        /// Загружает страницу результатов поиска для встроенного мини-браузера Wallhaven.
        /// </summary>
        public static async Task<WallhavenBrowseResult> BrowseWallpapersAsync(
            string? query,
            string sorting,
            string? ratio,
            string? resolution,
            string purity,
            string categories,
            string? apiKey,
            int page = 1,
            string? randomSeed = null,
            CancellationToken token = default)
        {
            if (!IsNetworkLikelyAvailable())
                return new WallhavenBrowseResult(new List<WallhavenBrowseEntry>(), page, page, true);

            page = Math.Max(1, page);
            string safeSort = sorting?.Trim().ToLowerInvariant() switch
            {
                "popular (all)" or "favorites" => "favorites",
                "toplist (1y)" or "toplist" => "toplist",
                "random" => "random",
                "views" => "views",
                "latest" or "date_added" => "date_added",
                _ => "favorites"
            };

            string safePurity = NormalizeBitmask3(purity, "100");
            string safeCategories = NormalizeBitmask3(categories, "111");
            string trimmedKey = apiKey?.Trim() ?? "";
            string apiKeyPart = trimmedKey.Length > 0 ? $"&apikey={Uri.EscapeDataString(trimmedKey)}" : "";
            string queryPart = !string.IsNullOrWhiteSpace(query) ? $"&q={Uri.EscapeDataString(query.Trim())}" : "";
            var (ratioParam, atleastParam) = BuildRatioAndResolutionParams(ratio, resolution);

            string extra = "";
            if (!string.IsNullOrEmpty(ratioParam))
                extra += $"&ratios={Uri.EscapeDataString(ratioParam)}";
            if (!string.IsNullOrEmpty(atleastParam))
                extra += $"&atleast={Uri.EscapeDataString(atleastParam)}";
            if (safeSort == "toplist")
                extra += "&topRange=1y";
            if (safeSort == "random" && !string.IsNullOrWhiteSpace(randomSeed))
                extra += $"&seed={Uri.EscapeDataString(randomSeed)}";

            string url = $"https://wallhaven.cc/api/v1/search?sorting={safeSort}&purity={safePurity}&categories={safeCategories}{queryPart}{extra}{apiKeyPart}&page={page}";

            try
            {
                var response = await _http.GetStringAsync(url, token);
                var json = JObject.Parse(response);
                var data = json["data"] as JArray;
                int curPage = json["meta"]?["current_page"]?.Value<int>() ?? page;
                int lastPage = Math.Max(1, json["meta"]?["last_page"]?.Value<int>() ?? page);

                var entries = new List<WallhavenBrowseEntry>();
                if (data != null)
                {
                    foreach (var item in data)
                    {
                        var id = item?["id"]?.ToString() ?? "";
                        var path = item?["path"]?.ToString() ?? "";
                        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(path))
                            continue;
                        if (!IsEntryAllowed(item, safePurity, safeCategories))
                            continue;
                        if (DislikedService.IsDisliked(path) || DislikedService.IsDisliked(id))
                            continue;

                        var thumb = item?["thumbs"]?["large"]?.ToString()
                                 ?? item?["thumbs"]?["original"]?.ToString()
                                 ?? path;
                        var pageUrl = item?["url"]?.ToString() ?? $"https://wallhaven.cc/w/{id}";
                        var res = item?["resolution"]?.ToString() ?? "";
                        var cat = item?["category"]?.ToString() ?? "";
                        var pur = item?["purity"]?.ToString() ?? "";
                        entries.Add(new WallhavenBrowseEntry(id, path, thumb, pageUrl, res, cat, pur));
                    }
                }

                return new WallhavenBrowseResult(entries, curPage, lastPage, false);
            }
            catch (OperationCanceledException)
            {
                return new WallhavenBrowseResult(new List<WallhavenBrowseEntry>(), page, page, false);
            }
            catch (Exception ex)
            {
                var safeUrl = apiKeyPart.Length > 0 ? url.Replace(apiKeyPart, "&apikey=***") : url;
                AppLogger.Warn($"[WallhavenService] Browse failed ({safeUrl}): {ex.Message}");
                return new WallhavenBrowseResult(new List<WallhavenBrowseEntry>(), page, page, ex is HttpRequestException);
            }
        }

        public static async Task<BitmapImage?> LoadRemoteThumbnailAsync(string thumbUrl, int decodeWidth = 320, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(thumbUrl)) return null;
            try
            {
                var bytes = await _http.GetByteArrayAsync(thumbUrl, token);
                using var ms = new MemoryStream(bytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }
    }
}
