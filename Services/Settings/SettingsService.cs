using System;
using System.IO;
using Newtonsoft.Json;
using Wolpope.Services.Storage;
using Wolpope.Settings;

namespace Wolpope.Services.Settings
{
    /// <summary>
    /// Сохраняет и загружает настройки в %LocalAppData%\Wolpope\settings.json
    /// </summary>
    public static class SettingsService
    {
        private static readonly string _settingsPath =
            Path.Combine(CacheService.AppDataDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    var json = File.ReadAllText(_settingsPath);
                    return JsonConvert.DeserializeObject<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch { }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                var dir = Path.GetDirectoryName(_settingsPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                File.WriteAllText(_settingsPath, json);
            }
            catch { }
        }
    }
}
