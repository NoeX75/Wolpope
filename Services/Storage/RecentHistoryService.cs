using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.Storage
{
    /// <summary>
    /// Сервис анти-повтора (хранит историю последних ~200 показанных обоев на диске),
    /// чтобы одни и те же обои не попадались по кругу при ротации.
    /// </summary>
    public static class RecentHistoryService
    {
        public const int DefaultMaxItems = 200;
        private static readonly object _lock = new();
        private static readonly string _historyFilePath =
            Path.Combine(CacheService.AppDataDir, "recent_history.json");

        private static List<string>? _recentKeys;

        private static List<string> LoadUnsafe()
        {
            if (_recentKeys != null) return _recentKeys;

            try
            {
                if (File.Exists(_historyFilePath))
                {
                    var json = File.ReadAllText(_historyFilePath);
                    _recentKeys = JsonConvert.DeserializeObject<List<string>>(json) ?? new List<string>();
                    return _recentKeys;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"RecentHistoryService load failed: {ex.Message}");
            }

            _recentKeys = new List<string>();
            return _recentKeys;
        }

        private static void SaveUnsafe(List<string> keys)
        {
            try
            {
                Directory.CreateDirectory(CacheService.AppDataDir);
                File.WriteAllText(_historyFilePath, JsonConvert.SerializeObject(keys, Formatting.Indented));
            }
            catch { }
        }

        public static string ExtractIdentityKey(string? pathOrUrlOrId)
        {
            if (string.IsNullOrWhiteSpace(pathOrUrlOrId)) return "";

            var whId = DislikedService.ExtractWallhavenId(pathOrUrlOrId);
            if (!string.IsNullOrEmpty(whId))
                return $"wh:{whId}";

            var baseName = FavoritesService.ExtractBaseName(pathOrUrlOrId);
            if (!string.IsNullOrEmpty(baseName))
                return $"file:{baseName.ToLowerInvariant()}";

            return pathOrUrlOrId.Trim().ToLowerInvariant();
        }

        public static bool IsRecentlyShown(string? pathOrUrlOrId)
        {
            var key = ExtractIdentityKey(pathOrUrlOrId);
            if (string.IsNullOrEmpty(key)) return false;

            lock (_lock)
            {
                var list = LoadUnsafe();
                return list.Contains(key);
            }
        }

        public static void RecordShown(string? pathOrUrlOrId, int maxItems = DefaultMaxItems)
        {
            var key = ExtractIdentityKey(pathOrUrlOrId);
            if (string.IsNullOrEmpty(key)) return;

            lock (_lock)
            {
                var list = LoadUnsafe();
                list.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
                list.Add(key);

                while (list.Count > maxItems)
                {
                    list.RemoveAt(0);
                }

                SaveUnsafe(list);
            }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                _recentKeys = new List<string>();
                SaveUnsafe(_recentKeys);
            }
        }

        public static int Count
        {
            get
            {
                lock (_lock)
                {
                    return LoadUnsafe().Count;
                }
            }
        }
    }
}
