using System.Collections.Generic;
using Wolpope.Models;

namespace Wolpope.Settings
{
    /// <summary>
    /// Полный набор настроек приложения Wolpope, сериализуемый в settings.json.
    /// </summary>
    public class AppSettings
    {
        public bool WaitNetwork { get; set; } = true;
        public string Interval { get; set; } = "30";
        public int IntervalUnitIndex { get; set; } = 1; // 0 = Seconds, 1 = Minutes, 2 = Hours
        public bool IsExactTimeMode { get; set; } = false;
        public string ExactTime { get; set; } = "12:00";
        public string ExactIntervalValue { get; set; } = "7";
        public int ExactIntervalUnitIndex { get; set; } = 0; // 0 = Days, 1 = Weeks, 2 = Months
        public string? LastExactChangeTimeIso { get; set; }
        public bool WasRunning { get; set; } = true;

        public bool IsPerMonitor { get; set; }
        public bool IsSyncAllMonitors { get; set; }
        public bool RandomPerScreen { get; set; }
        public bool RandomForMonitors { get; set; }
        public bool IsLockScreenSeparate { get; set; }
        public bool RandomForLockScreen { get; set; }
        public bool RandomizeLockScreenSource { get; set; }
        public int LockScreenMonitorIndex { get; set; }
        public string WallpaperFitMode { get; set; } = "Fill"; // Fill, Fit, Stretch, Tile, Center, Span

        public bool PauseOnFullscreen { get; set; }
        public bool StartWithWindows { get; set; }
        public bool AvoidRepeats { get; set; } = true;

        // Источник обоев и локальные папки
        public string WallpaperSourceMode { get; set; } = "Wallhaven"; // "Wallhaven", "Local", "Mixed"
        public int LocalMixPercentage { get; set; } = 50;
        public List<string> LocalFolders { get; set; } = new();
        public bool IncludeLocalSubfolders { get; set; } = true;

        // Дневной / ночной тон обоев
        public string ToneMode { get; set; } = "Manual"; // "Manual", "Schedule"
        public string ManualToneFilter { get; set; } = "Any"; // "Any", "Dark", "Light"
        public string DayStartTime { get; set; } = "07:00";
        public string DayToneFilter { get; set; } = "Light";
        public string NightStartTime { get; set; } = "20:00";
        public string NightToneFilter { get; set; } = "Dark";
        public bool AutoSwitchOnToneChange { get; set; } = true;

        // Глобальные горячие клавиши
        public bool EnableGlobalHotkeys { get; set; } = true;
        public string HotkeyNextWallpaper { get; set; } = "Ctrl+Alt+F9";
        public string HotkeyPreviousWallpaper { get; set; } = "Ctrl+Alt+F8";
        public string HotkeyToggleFavorite { get; set; } = "Ctrl+Alt+F10";
        public string HotkeyDislikeAndSkip { get; set; } = "Ctrl+Alt+F11";
        public string HotkeyTogglePause { get; set; } = "Ctrl+Alt+F12";

        public List<string> SelectedSharedTags { get; set; } = new();
        public string SharedCustomTags { get; set; } = "";
        public List<string> CustomTagsList { get; set; } = new();

        public List<string> SelectedLockScreenTags { get; set; } = new();
        public string LockScreenCustomTags { get; set; } = "";

        public string? LastLockScreenPath { get; set; }
        public string? LastDesktopPath { get; set; }

        public string LockScreenResolution { get; set; } = "Auto";
        public string LockScreenAspectRatio { get; set; } = "Auto";
        public string LockScreenCustomResolution { get; set; } = "";
        public string LockScreenCustomAspectRatio { get; set; } = "";

        public List<MonitorSettings> MonitorTagSettings { get; set; } = new();

        public int FavoritesPercentage { get; set; } = 5;
        public string ThemeMode { get; set; } = "System"; // "System", "Dark", "Light"
        public string DashboardPreviewQuality { get; set; } = "1080p (Full HD)";
        public bool SyncWindowsAccentColor { get; set; } = false;
        public string WindowsAccentMonitorDevicePath { get; set; } = "";
        public int WindowsAccentMonitorIndex { get; set; } = 0;

        // Закреплённые экраны (Pin / Freeze)
        public List<string> PinnedTargets { get; set; } = new();

        // Wallhaven API, Categories и Purity
        public string WallhavenApiKey { get; set; } = "";
        public bool CategoryGeneral { get; set; } = true;
        public bool CategoryAnime { get; set; } = true;
        public bool CategoryPeople { get; set; } = true;
        public bool PuritySfw { get; set; } = true;
        public bool PuritySketchy { get; set; } = false;
        public bool PurityNsfw { get; set; } = false;

        public List<string> FullscreenBlacklist { get; set; } = new();
        public List<string> FullscreenWhitelist { get; set; } = new();

        // Профили настроек
        public string ActiveProfileName { get; set; } = "Default";
        public List<WallpaperProfile> Profiles { get; set; } = new();
    }
}
