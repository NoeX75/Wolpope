using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Wolpope.Services.Storage
{
    /// <summary>
    /// Сервис управления кэшем скачанных обоев в %LocalAppData%\Wolpope\Cache.
    /// </summary>
    public static class CacheService
    {
        public const int DefaultKeepPerPrefix = 25;

        public static string AppDataDir { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wolpope");

        public static string CacheDir { get; } =
            Path.Combine(AppDataDir, "Cache");

        static CacheService()
        {
            Directory.CreateDirectory(CacheDir);
        }

        public static void OpenCacheFolder()
        {
            try
            {
                if (Directory.Exists(CacheDir))
                {
                    Process.Start("explorer.exe", CacheDir);
                }
            }
            catch { }
        }

        /// <summary>
        /// Очищает старые файлы в кэше, оставляя до keepPerPrefix последних файлов для истории ("Назад")
        /// и никогда не удаляя защищённые пути (текущие или сохранённые в истории).
        /// </summary>
        public static void CleanupCache(int keepPerPrefix = DefaultKeepPerPrefix, IEnumerable<string>? protectedPaths = null)
        {
            try
            {
                var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (protectedPaths != null)
                {
                    foreach (var p in protectedPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(p))
                        {
                            try { protectedSet.Add(Path.GetFullPath(p)); } catch { }
                        }
                    }
                }

                var files = new DirectoryInfo(CacheDir).GetFiles()
                    .Where(f => IsImageFile(f.Name))
                    .ToList();

                var groups = files.GroupBy(f =>
                {
                    var name = f.Name;
                    var idx = name.IndexOf('_');
                    if (idx > 0)
                    {
                        var prefix = name[..idx];
                        if (prefix == "monitor" && name.Length > idx + 1 && char.IsDigit(name[idx + 1]))
                            return name[..(idx + 2)];
                        return prefix;
                    }
                    return "other";
                });

                foreach (var group in groups)
                {
                    var oldFiles = group.OrderByDescending(f => f.CreationTimeUtc).Skip(keepPerPrefix);
                    foreach (var f in oldFiles)
                    {
                        if (protectedSet.Contains(f.FullName))
                            continue;
                        try { f.Delete(); } catch { }
                    }
                }
            }
            catch { }
        }

        public static bool IsImageFile(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp";
        }
    }
}
