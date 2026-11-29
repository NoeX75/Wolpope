using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Wolpope.Models;

namespace Wolpope.Services.Storage
{
    /// <summary>
    /// Сервис управления списком исключенных (не понравившихся) обоев в %LocalAppData%\Wolpope\Disliked.
    /// Сохраняет метаинформацию о файле без хранения самого тяжелого изображения.
    /// Поддерживает сопоставление по имени, Wallhaven ID, URL и MD5 хэшу.
    /// </summary>
    public static class DislikedService
    {
        public static string DislikedDir { get; } =
            Path.Combine(CacheService.AppDataDir, "Disliked");

        private static readonly object _lock = new();
        private static HashSet<string>? _dislikedKeysCache;

        static DislikedService()
        {
            try
            {
                Directory.CreateDirectory(DislikedDir);
            }
            catch { }
        }

        private static void InvalidateCache()
        {
            lock (_lock)
            {
                _dislikedKeysCache = null;
            }
        }

        private static HashSet<string> GetCachedKeys()
        {
            lock (_lock)
            {
                if (_dislikedKeysCache != null)
                    return _dislikedKeysCache;

                var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (Directory.Exists(DislikedDir))
                {
                    var files = Directory.GetFiles(DislikedDir, "*.txt");
                    foreach (var f in files)
                    {
                        try
                        {
                            var fName = Path.GetFileNameWithoutExtension(f);
                            // Формат имени: dislike_timestamp_originalName
                            var parts = fName.Split('_', 3);
                            if (parts.Length == 3)
                            {
                                keys.Add(parts[2]);
                                var withoutExt = Path.GetFileNameWithoutExtension(parts[2]);
                                keys.Add(withoutExt);
                                var whId = ExtractWallhavenId(parts[2]);
                                if (!string.IsNullOrEmpty(whId)) keys.Add(whId);
                            }

                            var lines = File.ReadAllLines(f);
                            if (lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[0]))
                            {
                                var orig = lines[0].Trim();
                                keys.Add(orig);
                                keys.Add(Path.GetFileNameWithoutExtension(orig));
                                var whId = ExtractWallhavenId(orig);
                                if (!string.IsNullOrEmpty(whId)) keys.Add(whId);
                            }

                            for (int i = 2; i < lines.Length; i++)
                            {
                                var line = lines[i].Trim();
                                if (line.StartsWith("MD5:", StringComparison.OrdinalIgnoreCase))
                                {
                                    keys.Add(line.ToLowerInvariant());
                                }
                                else if (line.StartsWith("ID:", StringComparison.OrdinalIgnoreCase))
                                {
                                    keys.Add(line.Substring(3).Trim().ToLowerInvariant());
                                }
                                else if (!string.IsNullOrWhiteSpace(line))
                                {
                                    var fn = Path.GetFileName(line);
                                    if (!string.IsNullOrEmpty(fn)) keys.Add(fn);
                                }
                            }
                        }
                        catch { }
                    }
                }

                _dislikedKeysCache = keys;
                return _dislikedKeysCache;
            }
        }

        public static string? ExtractWallhavenId(string? str)
        {
            if (string.IsNullOrWhiteSpace(str)) return null;

            try
            {
                if (Uri.TryCreate(str, UriKind.Absolute, out var uri))
                {
                    str = Path.GetFileName(uri.AbsolutePath);
                }
                else
                {
                    str = Path.GetFileName(str);
                }

                var withoutExt = Path.GetFileNameWithoutExtension(str);
                if (withoutExt.StartsWith("wallhaven-", StringComparison.OrdinalIgnoreCase))
                {
                    return withoutExt.Substring("wallhaven-".Length).ToLowerInvariant();
                }

                if (withoutExt.Length == 6 && withoutExt.All(char.IsLetterOrDigit))
                {
                    return withoutExt.ToLowerInvariant();
                }
            }
            catch { }

            return null;
        }

        public static string? ComputeMd5(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    using var md5 = MD5.Create();
                    using var stream = File.OpenRead(filePath);
                    var hashBytes = md5.ComputeHash(stream);
                    return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                }
            }
            catch { }
            return null;
        }

        public static bool IsDisliked(string? pathOrUrlOrId)
        {
            if (string.IsNullOrWhiteSpace(pathOrUrlOrId)) return false;

            var keys = GetCachedKeys();
            if (keys.Count == 0) return false;

            // 1. Прямая проверка переданного значения
            if (keys.Contains(pathOrUrlOrId)) return true;

            // 2. Проверка по базовому имени (с префиксом или без)
            var baseName = FavoritesService.ExtractBaseName(pathOrUrlOrId);
            if (!string.IsNullOrEmpty(baseName))
            {
                if (keys.Contains(baseName)) return true;
                var baseWithoutExt = Path.GetFileNameWithoutExtension(baseName);
                if (keys.Contains(baseWithoutExt)) return true;
            }

            // 3. Проверка по URL или чистому имени файла
            string fileName = pathOrUrlOrId;
            if (Uri.TryCreate(pathOrUrlOrId, UriKind.Absolute, out var uri))
            {
                fileName = Path.GetFileName(uri.AbsolutePath);
            }
            else
            {
                fileName = Path.GetFileName(pathOrUrlOrId);
            }

            if (!string.IsNullOrEmpty(fileName))
            {
                if (keys.Contains(fileName)) return true;
                var fnWithoutExt = Path.GetFileNameWithoutExtension(fileName);
                if (keys.Contains(fnWithoutExt)) return true;
            }

            // 4. Проверка по Wallhaven ID
            var whId = ExtractWallhavenId(pathOrUrlOrId);
            if (!string.IsNullOrEmpty(whId) && keys.Contains(whId)) return true;

            // 5. Проверка по хэшу файла, если файл существует на диске
            if (File.Exists(pathOrUrlOrId))
            {
                var hash = ComputeMd5(pathOrUrlOrId);
                if (!string.IsNullOrEmpty(hash) && keys.Contains($"md5:{hash}"))
                    return true;
            }

            return false;
        }

        public static string AddToDisliked(string imagePath)
        {
            var originalName = FavoritesService.ExtractBaseName(imagePath);
            if (string.IsNullOrEmpty(originalName))
            {
                originalName = Path.GetFileName(imagePath);
            }
            if (string.IsNullOrEmpty(originalName)) return "";

            // Если файл уже был в списке, удаляем старую запись
            RemoveFromDisliked(imagePath);

            var fileName = $"dislike_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{originalName}.txt";
            var dest = Path.Combine(DislikedDir, fileName);

            var lines = new List<string>
            {
                originalName,
                DateTime.Now.ToString("O"),
                imagePath
            };

            var hash = ComputeMd5(imagePath);
            if (!string.IsNullOrEmpty(hash))
            {
                lines.Add($"MD5:{hash}");
            }

            var whId = ExtractWallhavenId(originalName);
            if (!string.IsNullOrEmpty(whId))
            {
                lines.Add($"ID:{whId}");
            }

            File.WriteAllLines(dest, lines);
            InvalidateCache();
            return dest;
        }

        public static void RemoveFromDisliked(string imagePath)
        {
            var baseName = FavoritesService.ExtractBaseName(imagePath);
            if (string.IsNullOrEmpty(baseName))
            {
                baseName = Path.GetFileName(imagePath);
            }
            if (string.IsNullOrEmpty(baseName)) return;

            if (!Directory.Exists(DislikedDir)) return;

            var baseWithoutExt = Path.GetFileNameWithoutExtension(baseName);
            var whId = ExtractWallhavenId(baseName);

            var files = Directory.GetFiles(DislikedDir, "*.txt");
            foreach (var f in files)
            {
                bool shouldDelete = false;
                var fn = Path.GetFileName(f);
                if (fn.EndsWith("_" + baseName + ".txt", StringComparison.OrdinalIgnoreCase))
                {
                    shouldDelete = true;
                }
                else
                {
                    try
                    {
                        var lines = File.ReadAllLines(f);
                        if (lines.Length > 0 && lines[0].Trim().Equals(baseName, StringComparison.OrdinalIgnoreCase))
                            shouldDelete = true;
                        else if (lines.Length > 2 && lines[2].Trim().Equals(imagePath, StringComparison.OrdinalIgnoreCase))
                            shouldDelete = true;
                        else if (!string.IsNullOrEmpty(whId) && lines.Any(l => l.Trim().Equals($"ID:{whId}", StringComparison.OrdinalIgnoreCase)))
                            shouldDelete = true;
                    }
                    catch { }
                }

                if (shouldDelete)
                {
                    try { File.Delete(f); } catch { }
                }
            }

            InvalidateCache();
        }

        public static void RemoveDislikedItem(DislikedItem item)
        {
            if (item != null && !string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath))
            {
                try
                {
                    File.Delete(item.FilePath);
                    InvalidateCache();
                }
                catch { }
            }
        }

        public static List<DislikedItem> GetDislikedItems()
        {
            var list = new List<DislikedItem>();
            if (!Directory.Exists(DislikedDir)) return list;

            var files = Directory.GetFiles(DislikedDir, "*.txt");
            foreach (var f in files)
            {
                try
                {
                    var lines = File.ReadAllLines(f);
                    string name = lines.Length > 0 && !string.IsNullOrWhiteSpace(lines[0])
                        ? lines[0].Trim()
                        : Path.GetFileNameWithoutExtension(f);

                    DateTime date = File.GetCreationTime(f);
                    if (lines.Length > 1 && DateTime.TryParse(lines[1], out var parsedDate))
                    {
                        date = parsedDate.ToLocalTime();
                    }

                    list.Add(new DislikedItem
                    {
                        FileName = name,
                        DateAdded = date,
                        FilePath = f
                    });
                }
                catch { }
            }

            return list.OrderByDescending(x => x.DateAdded).ToList();
        }

        public static void OpenDislikedFolder()
        {
            try
            {
                if (Directory.Exists(DislikedDir))
                {
                    Process.Start("explorer.exe", DislikedDir);
                }
            }
            catch { }
        }
    }
}
