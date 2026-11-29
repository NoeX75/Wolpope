using System.Collections.Generic;
using Wolpope.Settings;

namespace Wolpope.Models
{
    /// <summary>
    /// Профиль настроек обоев (теги, источник, интервал, тон день/ночь и режим подгонки).
    /// </summary>
    public class WallpaperProfile
    {
        public string Name { get; set; } = "Default";

        // Таймер и расписание
        public string Interval { get; set; } = "30";
        public int IntervalUnitIndex { get; set; } = 1;
        public bool IsExactTimeMode { get; set; } = false;
        public string ExactTime { get; set; } = "12:00";
        public string ExactIntervalValue { get; set; } = "7";
        public int ExactIntervalUnitIndex { get; set; } = 0;

        // Режимы дисплеев
        public bool IsPerMonitor { get; set; }
        public bool RandomForMonitors { get; set; }
        public bool IsLockScreenSeparate { get; set; }
        public bool RandomForLockScreen { get; set; }
        public int LockScreenMonitorIndex { get; set; }
        public string WallpaperFitMode { get; set; } = "Fill";

        // Источник обоев и локальные папки
        public string WallpaperSourceMode { get; set; } = "Wallhaven"; // "Wallhaven", "Local", "Mixed"
        public int LocalMixPercentage { get; set; } = 50;
        public List<string> LocalFolders { get; set; } = new();
        public bool IncludeLocalSubfolders { get; set; } = true;
        public int FavoritesPercentage { get; set; } = 5;

        // Теги
        public List<string> SelectedSharedTags { get; set; } = new();
        public string SharedCustomTags { get; set; } = "";
        public List<string> SelectedLockScreenTags { get; set; } = new();
        public string LockScreenCustomTags { get; set; } = "";
        public List<MonitorSettings> MonitorTagSettings { get; set; } = new();

        // Дневной / ночной тон обоев
        public string ToneMode { get; set; } = "Manual"; // "Manual", "Schedule"
        public string ManualToneFilter { get; set; } = "Any"; // "Any", "Dark", "Light"
        public string DayStartTime { get; set; } = "07:00";
        public string DayToneFilter { get; set; } = "Light"; // "Any", "Dark", "Light"
        public string NightStartTime { get; set; } = "20:00";
        public string NightToneFilter { get; set; } = "Dark"; // "Any", "Dark", "Light"
        public bool AutoSwitchOnToneChange { get; set; } = true;
    }
}
