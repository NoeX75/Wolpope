using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.Storage
{
    public record BackupRestoreResult(int FavoritesCount, int DislikedCount);

    /// <summary>
    /// Экспорт и импорт полного бэкапа настроек, избранного и исключённых обоев (.zip).
    /// </summary>
    public static class BackupService
    {
        public static void ExportBackup(string destinationZipPath)
        {
            if (string.IsNullOrWhiteSpace(destinationZipPath))
                throw new ArgumentException("Invalid backup path.");

            var stagingDir = Path.Combine(Path.GetTempPath(), $"wolpope_export_{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDir);

            try
            {
                var settingsFile = Path.Combine(CacheService.AppDataDir, "settings.json");
                if (File.Exists(settingsFile))
                    File.Copy(settingsFile, Path.Combine(stagingDir, "settings.json"), true);

                var historyFile = Path.Combine(CacheService.AppDataDir, "recent_history.json");
                if (File.Exists(historyFile))
                    File.Copy(historyFile, Path.Combine(stagingDir, "recent_history.json"), true);

                CopyDirectoryIfExists(FavoritesService.FavoritesDir, Path.Combine(stagingDir, "Favorites"));
                CopyDirectoryIfExists(DislikedService.DislikedDir, Path.Combine(stagingDir, "Disliked"));

                if (File.Exists(destinationZipPath))
                    File.Delete(destinationZipPath);

                ZipFile.CreateFromDirectory(stagingDir, destinationZipPath, CompressionLevel.Optimal, false);
                AppLogger.Info($"[BackupService] Exported backup to: {destinationZipPath}");
            }
            finally
            {
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
            }
        }

        public static BackupRestoreResult ImportBackup(string sourceZipPath)
        {
            if (!File.Exists(sourceZipPath))
                throw new FileNotFoundException("Backup archive not found.", sourceZipPath);

            var stagingDir = Path.Combine(Path.GetTempPath(), $"wolpope_import_{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDir);

            try
            {
                ZipFile.ExtractToDirectory(sourceZipPath, stagingDir, true);

                var importedSettings = Path.Combine(stagingDir, "settings.json");
                if (!File.Exists(importedSettings))
                    throw new InvalidDataException("Invalid Wolpope backup archive: settings.json is missing.");

                Directory.CreateDirectory(CacheService.AppDataDir);
                File.Copy(importedSettings, Path.Combine(CacheService.AppDataDir, "settings.json"), true);

                var importedHistory = Path.Combine(stagingDir, "recent_history.json");
                if (File.Exists(importedHistory))
                    File.Copy(importedHistory, Path.Combine(CacheService.AppDataDir, "recent_history.json"), true);

                int favCount = 0;
                var favStage = Path.Combine(stagingDir, "Favorites");
                if (Directory.Exists(favStage))
                {
                    Directory.CreateDirectory(FavoritesService.FavoritesDir);
                    foreach (var file in Directory.GetFiles(favStage))
                    {
                        var dest = Path.Combine(FavoritesService.FavoritesDir, Path.GetFileName(file));
                        File.Copy(file, dest, true);
                        favCount++;
                    }
                }

                int dislikedCount = 0;
                var disStage = Path.Combine(stagingDir, "Disliked");
                if (Directory.Exists(disStage))
                {
                    Directory.CreateDirectory(DislikedService.DislikedDir);
                    foreach (var file in Directory.GetFiles(disStage))
                    {
                        var dest = Path.Combine(DislikedService.DislikedDir, Path.GetFileName(file));
                        File.Copy(file, dest, true);
                        dislikedCount++;
                    }
                }

                AppLogger.Info($"[BackupService] Imported backup from {sourceZipPath}: {favCount} favorites, {dislikedCount} disliked.");
                return new BackupRestoreResult(favCount, dislikedCount);
            }
            finally
            {
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
            }
        }

        private static void CopyDirectoryIfExists(string sourceDir, string targetDir)
        {
            if (!Directory.Exists(sourceDir)) return;
            Directory.CreateDirectory(targetDir);
            foreach (var file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
            }
        }
    }
}
