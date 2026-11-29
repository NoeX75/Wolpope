using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Wolpope.Services.Storage
{
    /// <summary>
    /// Сервис управления избранными обоями в %LocalAppData%\Wolpope\Favorites.
    /// </summary>
    public static class FavoritesService
    {
        public static string FavoritesDir { get; } =
            Path.Combine(CacheService.AppDataDir, "Favorites");

        static FavoritesService()
        {
            Directory.CreateDirectory(FavoritesDir);
        }

        public static string ExtractBaseName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var name = Path.GetFileName(path);
            var parts = name.Split('_', 4);
            if (parts.Length == 4 && parts[1].Length == 8 && parts[2].Length >= 6 && parts[1].All(char.IsDigit) && parts[2].All(char.IsDigit))
            {
                return parts[3];
            }
            return name;
        }

        public static bool IsFavorite(string imagePath)
        {
            var baseName = ExtractBaseName(imagePath);
            if (string.IsNullOrEmpty(baseName)) return false;

            var favs = GetFavorites();
            return favs.Any(f => f.EndsWith("_" + baseName, StringComparison.OrdinalIgnoreCase));
        }

        public static string? GetFavoritePath(string imagePath)
        {
            var baseName = ExtractBaseName(imagePath);
            if (string.IsNullOrEmpty(baseName)) return null;

            var favs = GetFavorites();
            return favs.FirstOrDefault(f => f.EndsWith("_" + baseName, StringComparison.OrdinalIgnoreCase));
        }

        public static string AddToFavorites(string imagePath)
        {
            var originalName = ExtractBaseName(imagePath);
            var dest = Path.Combine(FavoritesDir, $"fav_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{originalName}");
            File.Copy(imagePath, dest, true);
            return dest;
        }

        public static List<string> GetFavorites()
        {
            if (!Directory.Exists(FavoritesDir)) return new List<string>();

            return Directory.GetFiles(FavoritesDir)
                .Where(f => CacheService.IsImageFile(f))
                .OrderByDescending(f => File.GetCreationTimeUtc(f))
                .ToList();
        }

        public static void RemoveFromFavorites(string filePath)
        {
            try
            {
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            catch { }
        }

        public static void RemoveFromFavoritesBySourcePath(string imagePath)
        {
            var favFile = GetFavoritePath(imagePath);
            if (favFile != null && File.Exists(favFile))
            {
                try { File.Delete(favFile); } catch { }
            }
        }

        public static void ClearAllFavorites()
        {
            try
            {
                if (Directory.Exists(FavoritesDir))
                {
                    foreach (var file in Directory.GetFiles(FavoritesDir))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
            catch { }
        }

        public static void OpenFavoritesFolder()
        {
            try
            {
                if (Directory.Exists(FavoritesDir))
                {
                    Process.Start("explorer.exe", FavoritesDir);
                }
            }
            catch { }
        }
    }
}
