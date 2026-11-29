using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wolpope.Helpers;
using Wolpope.Models;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Storage;
using Wolpope.Services.SystemIntegration;
using Wolpope.Services.Wallhaven;
using Wolpope.Services.Wallpaper;
using Wolpope.Settings;

namespace Wolpope.ViewModels
{
    public class FavoriteRow
    {
        public List<FavoriteItem> Items { get; set; } = new();
    }

    public class WallpaperSnapshot
    {
        public Dictionary<string, string> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public partial class MainViewModel : IDisposable
    {
        private bool _isLoadingSettings;
        private DispatcherTimer? _networkRetryTimer;
        private bool _pendingMissedExactChange;
        private GlobalHotkeyService? _hotkeyService;
        private bool _isRecordingHotkey;
        private readonly SemaphoreSlim _favDecodeSemaphore = new(Math.Max(2, Environment.ProcessorCount - 1));
        private TonePreference _lastObservedScheduledTone = TonePreference.Any;

        // ── История переключений (кнопки Назад и Вперёд) ──────────────
        private readonly List<WallpaperSnapshot> _historySnapshots = new();
        private int _historyIndex = -1;
        public bool CanGoPrevious => !_isBusy && _historyIndex > 0;
        public bool CanGoNextHistory => !_isBusy && _historyIndex >= 0 && _historyIndex < _historySnapshots.Count - 1;

        // ── Надежность, Сеть и Антиповтор ─────────────────────────────
        private bool _waitNetwork = true;
        public bool WaitNetwork
        {
            get => _waitNetwork;
            set
            {
                if (SetField(ref _waitNetwork, value))
                {
                    SaveSettings();
                }
            }
        }

        private bool _avoidRepeats = true;
        public bool AvoidRepeats
        {
            get => _avoidRepeats;
            set
            {
                if (SetField(ref _avoidRepeats, value))
                {
                    SaveSettings();
                }
            }
        }

        // ── Режим расположения обоев ──────────────────────────────────
        public static string[] AvailableWallpaperFitModes { get; } = new[]
        {
            "Fill",
            "Fit",
            "Stretch",
            "Tile",
            "Center",
            "Span"
        };
        public IEnumerable<string> WallpaperFitModes => AvailableWallpaperFitModes;

        private string _wallpaperFitMode = "Fill";
        public string WallpaperFitMode
        {
            get => _wallpaperFitMode;
            set
            {
                var safeVal = string.IsNullOrWhiteSpace(value) ? "Fill" : value;
                if (SetField(ref _wallpaperFitMode, safeVal))
                {
                    if (!_isLoadingSettings)
                    {
                        DesktopWallpaperService.ApplyPosition(safeVal);
                        SaveSettings();
                    }
                }
            }
        }

        // ── Источник обоев и Локальные папки ─────────────────────────
        public static string[] AvailableWallpaperSourceModes { get; } = new[]
        {
            "Wallhaven",
            "Local",
            "Mixed"
        };
        public IEnumerable<string> WallpaperSourceOptions => AvailableWallpaperSourceModes;

        private string _wallpaperSourceMode = "Wallhaven";
        public string WallpaperSourceMode
        {
            get => _wallpaperSourceMode;
            set
            {
                var safeVal = string.IsNullOrWhiteSpace(value) ? "Wallhaven" : value;
                if (SetField(ref _wallpaperSourceMode, safeVal))
                {
                    OnPropertyChanged(nameof(IsLocalSourceVisible));
                    OnPropertyChanged(nameof(IsMixedSourceVisible));
                    SaveSettings();
                }
            }
        }

        public bool IsLocalSourceVisible => !string.Equals(WallpaperSourceMode, "Wallhaven", StringComparison.OrdinalIgnoreCase);
        public bool IsMixedSourceVisible => string.Equals(WallpaperSourceMode, "Mixed", StringComparison.OrdinalIgnoreCase);

        private int _localMixPercentage = 50;
        public int LocalMixPercentage
        {
            get => _localMixPercentage;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (SetField(ref _localMixPercentage, clamped))
                {
                    SaveSettings();
                }
            }
        }

        private bool _includeLocalSubfolders = true;
        public bool IncludeLocalSubfolders
        {
            get => _includeLocalSubfolders;
            set
            {
                if (SetField(ref _includeLocalSubfolders, value))
                {
                    SaveSettings();
                }
            }
        }

        public ObservableCollection<string> LocalFolders { get; } = new();

        // ── Дневной и ночной тон обоев ────────────────────────────────
        public static string[] AvailableToneModes { get; } = new[] { "Manual", "Schedule" };
        public static string[] AvailableToneFilters { get; } = new[] { "Any", "Dark", "Light" };
        public IEnumerable<string> ToneModeOptions => AvailableToneModes;
        public IEnumerable<string> ToneFilterOptions => AvailableToneFilters;

        private string _toneMode = "Manual";
        public string ToneMode
        {
            get => _toneMode;
            set
            {
                var safeVal = string.Equals(value, "Schedule", StringComparison.OrdinalIgnoreCase) ? "Schedule" : "Manual";
                if (SetField(ref _toneMode, safeVal))
                {
                    OnPropertyChanged(nameof(IsToneScheduleVisible));
                    OnPropertyChanged(nameof(IsToneManualVisible));
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        public bool IsToneScheduleVisible => string.Equals(ToneMode, "Schedule", StringComparison.OrdinalIgnoreCase);
        public bool IsToneManualVisible => !IsToneScheduleVisible;

        private string _manualToneFilter = "Any";
        public string ManualToneFilter
        {
            get => _manualToneFilter;
            set
            {
                var safeVal = string.IsNullOrWhiteSpace(value) ? "Any" : value;
                if (SetField(ref _manualToneFilter, safeVal))
                {
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        private string _dayStartTime = "07:00";
        public string DayStartTime
        {
            get => _dayStartTime;
            set
            {
                var norm = NormalizeExactTime(value);
                if (SetField(ref _dayStartTime, norm))
                {
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        private string _dayToneFilter = "Light";
        public string DayToneFilter
        {
            get => _dayToneFilter;
            set
            {
                var safeVal = string.IsNullOrWhiteSpace(value) ? "Any" : value;
                if (SetField(ref _dayToneFilter, safeVal))
                {
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        private string _nightStartTime = "20:00";
        public string NightStartTime
        {
            get => _nightStartTime;
            set
            {
                var norm = NormalizeExactTime(value);
                if (SetField(ref _nightStartTime, norm))
                {
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        private string _nightToneFilter = "Dark";
        public string NightToneFilter
        {
            get => _nightToneFilter;
            set
            {
                var safeVal = string.IsNullOrWhiteSpace(value) ? "Dark" : value;
                if (SetField(ref _nightToneFilter, safeVal))
                {
                    OnPropertyChanged(nameof(EffectiveToneSummary));
                    _lastObservedScheduledTone = GetEffectiveTonePreference();
                    SaveSettings();
                }
            }
        }

        private bool _autoSwitchOnToneChange = true;
        public bool AutoSwitchOnToneChange
        {
            get => _autoSwitchOnToneChange;
            set
            {
                if (SetField(ref _autoSwitchOnToneChange, value))
                {
                    SaveSettings();
                }
            }
        }

        public string EffectiveToneSummary
        {
            get
            {
                var pref = GetEffectiveTonePreference(out bool isDay);
                if (IsToneScheduleVisible)
                {
                    string phase = isDay ? "Day" : "Night";
                    return $"Active: {pref} ({phase} schedule)";
                }
                return $"Active: {pref} (Manual)";
            }
        }

        public TonePreference GetEffectiveTonePreference() => GetEffectiveTonePreference(out _);

        public TonePreference GetEffectiveTonePreference(out bool isDayPhase)
        {
            isDayPhase = true;
            if (!IsToneScheduleVisible)
            {
                return ImageToneHelper.ParseTone(ManualToneFilter);
            }

            if (!TimeSpan.TryParse(DayStartTime, out var dayStart)) dayStart = new TimeSpan(7, 0, 0);
            if (!TimeSpan.TryParse(NightStartTime, out var nightStart)) nightStart = new TimeSpan(20, 0, 0);

            var now = DateTime.Now.TimeOfDay;
            if (dayStart < nightStart)
            {
                isDayPhase = now >= dayStart && now < nightStart;
            }
            else if (dayStart > nightStart)
            {
                // День пересекает полночь
                isDayPhase = now >= dayStart || now < nightStart;
            }
            else
            {
                isDayPhase = true;
            }

            return ImageToneHelper.ParseTone(isDayPhase ? DayToneFilter : NightToneFilter);
        }

        // ── Глобальные горячие клавиши ─────────────────────────────────
        private bool _enableGlobalHotkeys = true;
        public bool EnableGlobalHotkeys
        {
            get => _enableGlobalHotkeys;
            set
            {
                if (SetField(ref _enableGlobalHotkeys, value))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyNextWallpaper = "Ctrl+Alt+F9";
        public string HotkeyNextWallpaper
        {
            get => _hotkeyNextWallpaper;
            set
            {
                var val = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
                if (SetField(ref _hotkeyNextWallpaper, val))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyPreviousWallpaper = "Ctrl+Alt+F8";
        public string HotkeyPreviousWallpaper
        {
            get => _hotkeyPreviousWallpaper;
            set
            {
                var val = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
                if (SetField(ref _hotkeyPreviousWallpaper, val))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyToggleFavorite = "Ctrl+Alt+F10";
        public string HotkeyToggleFavorite
        {
            get => _hotkeyToggleFavorite;
            set
            {
                var val = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
                if (SetField(ref _hotkeyToggleFavorite, val))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyDislikeAndSkip = "Ctrl+Alt+F11";
        public string HotkeyDislikeAndSkip
        {
            get => _hotkeyDislikeAndSkip;
            set
            {
                var val = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
                if (SetField(ref _hotkeyDislikeAndSkip, val))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyTogglePause = "Ctrl+Alt+F12";
        public string HotkeyTogglePause
        {
            get => _hotkeyTogglePause;
            set
            {
                var val = string.IsNullOrWhiteSpace(value) ? "None" : value.Trim();
                if (SetField(ref _hotkeyTogglePause, val))
                {
                    ApplyHotkeys();
                    SaveSettings();
                }
            }
        }

        private string _hotkeyStatusMessage = "Active";
        public string HotkeyStatusMessage
        {
            get => _hotkeyStatusMessage;
            set => SetField(ref _hotkeyStatusMessage, value);
        }

        // ── Wallhaven API и Purity ─────────────────────────────────────
        private string _wallhavenApiKey = "";
        public string WallhavenApiKey
        {
            get => _wallhavenApiKey;
            set
            {
                var trimmed = value?.Trim() ?? "";
                if (SetField(ref _wallhavenApiKey, trimmed))
                {
                    if (string.IsNullOrWhiteSpace(_wallhavenApiKey) && _purityNsfw && !_puritySfw && !_puritySketchy)
                    {
                        _puritySfw = true;
                        OnPropertyChanged(nameof(PuritySfw));
                    }
                    OnPropertyChanged(nameof(HasWallhavenApiKey));
                    OnPropertyChanged(nameof(PuritySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        public bool HasWallhavenApiKey => !string.IsNullOrWhiteSpace(WallhavenApiKey);

        private bool _puritySfw = true;
        public bool PuritySfw
        {
            get => _puritySfw;
            set
            {
                if (!value && !PuritySketchy && !(PurityNsfw && HasWallhavenApiKey))
                {
                    OnPropertyChanged(nameof(PuritySfw));
                    return;
                }
                if (SetField(ref _puritySfw, value))
                {
                    OnPropertyChanged(nameof(PuritySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        private bool _puritySketchy;
        public bool PuritySketchy
        {
            get => _puritySketchy;
            set
            {
                if (!value && !PuritySfw && !(PurityNsfw && HasWallhavenApiKey))
                {
                    OnPropertyChanged(nameof(PuritySketchy));
                    return;
                }
                if (SetField(ref _puritySketchy, value))
                {
                    OnPropertyChanged(nameof(PuritySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        private bool _purityNsfw;
        public bool PurityNsfw
        {
            get => _purityNsfw;
            set
            {
                if (!value && !PuritySfw && !PuritySketchy)
                {
                    OnPropertyChanged(nameof(PurityNsfw));
                    return;
                }
                if (SetField(ref _purityNsfw, value))
                {
                    OnPropertyChanged(nameof(PuritySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        public string PuritySummary
        {
            get
            {
                var active = new List<string>();
                if (PuritySfw) active.Add("SFW");
                if (PuritySketchy) active.Add("Sketchy");
                if (PurityNsfw && HasWallhavenApiKey) active.Add("NSFW");
                if (active.Count == 0) active.Add("SFW");
                return string.Join(" + ", active);
            }
        }

        private bool _categoryGeneral = true;
        public bool CategoryGeneral
        {
            get => _categoryGeneral;
            set
            {
                if (!value && !CategoryAnime && !CategoryPeople)
                {
                    OnPropertyChanged(nameof(CategoryGeneral));
                    return;
                }
                if (SetField(ref _categoryGeneral, value))
                {
                    OnPropertyChanged(nameof(CategorySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        private bool _categoryAnime = true;
        public bool CategoryAnime
        {
            get => _categoryAnime;
            set
            {
                if (!value && !CategoryGeneral && !CategoryPeople)
                {
                    OnPropertyChanged(nameof(CategoryAnime));
                    return;
                }
                if (SetField(ref _categoryAnime, value))
                {
                    OnPropertyChanged(nameof(CategorySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        private bool _categoryPeople = true;
        public bool CategoryPeople
        {
            get => _categoryPeople;
            set
            {
                if (!value && !CategoryGeneral && !CategoryAnime)
                {
                    OnPropertyChanged(nameof(CategoryPeople));
                    return;
                }
                if (SetField(ref _categoryPeople, value))
                {
                    OnPropertyChanged(nameof(CategorySummary));
                    OnBrowserFilterSettingsChanged();
                    SaveSettings();
                }
            }
        }

        public string CategorySummary
        {
            get
            {
                var active = new List<string>();
                if (CategoryGeneral) active.Add("General");
                if (CategoryAnime) active.Add("Anime");
                if (CategoryPeople) active.Add("People");
                if (active.Count == 0) active.Add("General");
                return string.Join(" + ", active);
            }
        }

        public string GetEffectiveWallhavenPurity()
        {
            bool sfw = PuritySfw;
            bool sketchy = PuritySketchy;
            bool nsfw = PurityNsfw && HasWallhavenApiKey;
            if (!sfw && !sketchy && !nsfw) sfw = true;
            return $"{(sfw ? '1' : '0')}{(sketchy ? '1' : '0')}{(nsfw ? '1' : '0')}";
        }

        public string GetEffectiveWallhavenCategories()
        {
            bool gen = CategoryGeneral;
            bool ani = CategoryAnime;
            bool ppl = CategoryPeople;
            if (!gen && !ani && !ppl) gen = true;
            return $"{(gen ? '1' : '0')}{(ani ? '1' : '0')}{(ppl ? '1' : '0')}";
        }

        // ── Синхронизация акцента Windows и закрепление экранов (Pin) ──
        private bool _isUpdatingAccentFlags;
        private string _windowsAccentMonitorDevicePath = "";
        private int _windowsAccentMonitorIndex;

        private bool _syncWindowsAccentColor;
        public bool SyncWindowsAccentColor
        {
            get => _syncWindowsAccentColor;
            set
            {
                if (SetField(ref _syncWindowsAccentColor, value))
                {
                    SyncMonitorAccentFlags();
                    SaveSettings();
                    if (!_isLoadingSettings)
                    {
                        if (value)
                            SyncWindowsAccentFromCurrentDesktop();
                        else
                            WindowsAccentService.RestoreOriginalAccent();
                    }
                }
            }
        }

        private MonitorInfo? GetAccentSourceMonitor()
        {
            MonitorInfo? mon = null;
            if (!string.IsNullOrWhiteSpace(_windowsAccentMonitorDevicePath))
            {
                mon = Monitors.FirstOrDefault(m =>
                    string.Equals(m.DevicePath, _windowsAccentMonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            }
            if (mon == null && _windowsAccentMonitorIndex >= 0 && _windowsAccentMonitorIndex < Monitors.Count)
            {
                mon = Monitors[_windowsAccentMonitorIndex];
            }
            return mon ?? Monitors.FirstOrDefault();
        }

        private void SyncMonitorAccentFlags()
        {
            _isUpdatingAccentFlags = true;
            try
            {
                var targetMon = SyncWindowsAccentColor ? GetAccentSourceMonitor() : null;
                foreach (var m in Monitors)
                {
                    m.IsAccentSource = targetMon != null && ReferenceEquals(m, targetMon);
                }
                if (LockScreenDisplaySettings != null)
                {
                    LockScreenDisplaySettings.IsAccentSource = false;
                }
            }
            finally
            {
                _isUpdatingAccentFlags = false;
            }
        }

        private void SyncWindowsAccentFromCurrentDesktop()
        {
            if (!SyncWindowsAccentColor) return;

            var accentMon = GetAccentSourceMonitor();
            string? path = null;
            if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
            {
                path = accentMon?.LastWallpaperPath;
            }
            path ??= _lastDesktopPath ?? accentMon?.LastWallpaperPath ?? Monitors.FirstOrDefault()?.LastWallpaperPath;

            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                _ = WindowsAccentService.SyncFromImageAsync(path);
            }
        }

        private readonly HashSet<string> _pinnedTargets = new(StringComparer.OrdinalIgnoreCase);

        public bool IsTargetPinned(string? targetId)
            => !string.IsNullOrWhiteSpace(targetId) && _pinnedTargets.Contains(targetId);

        public bool IsCurrentTargetPinned
            => SelectedPreviewTab != null && IsTargetPinned(SelectedPreviewTab.TargetId);

        public void TogglePinCurrentTarget()
        {
            var targetId = SelectedPreviewTab?.TargetId;
            if (string.IsNullOrWhiteSpace(targetId)) return;

            if (_pinnedTargets.Contains(targetId))
            {
                _pinnedTargets.Remove(targetId);
                StatusText = $"Unpinned {SelectedPreviewTab!.Title}";
            }
            else
            {
                _pinnedTargets.Add(targetId);
                StatusText = $"Pinned {SelectedPreviewTab!.Title}";
            }

            SyncPinnedTabFlags();
            OnPropertyChanged(nameof(IsCurrentTargetPinned));
            SaveSettings();
        }

        private void SyncPinnedTabFlags()
        {
            foreach (var tab in PreviewTabs)
            {
                tab.IsPinned = IsTargetPinned(tab.TargetId);
            }
            OnPropertyChanged(nameof(IsCurrentTargetPinned));
        }

        private bool AreAllActiveTargetsPinned()
        {
            var activeIds = PreviewTabs.Select(t => t.TargetId).ToList();
            return activeIds.Count > 0 && activeIds.All(IsTargetPinned);
        }

        // ── Профили настроек ──────────────────────────────────────────
        private readonly List<WallpaperProfile> _profiles = new();
        public ObservableCollection<string> ProfileNames { get; } = new();

        private string _activeProfileName = "Default";
        public string ActiveProfileName
        {
            get => _activeProfileName;
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    // WPF ComboBox временно сбрасывает SelectedItem в null при изменении ItemsSource;
                    // принудительно восстанавливаем привязку к актуальному активному профилю.
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                        new Action(() => OnPropertyChanged(nameof(ActiveProfileName))),
                        DispatcherPriority.DataBind);
                    return;
                }
                if (_isLoadingSettings)
                {
                    SetField(ref _activeProfileName, value);
                    return;
                }

                if (!string.Equals(_activeProfileName, value, StringComparison.Ordinal))
                {
                    SwitchProfile(value);
                }
            }
        }

        private string _newProfileName = "";
        public string NewProfileName
        {
            get => _newProfileName;
            set => SetField(ref _newProfileName, value);
        }

        // ── Оптимизированная виртуализированная сетка Favorites ─────────
        public ObservableCollection<FavoriteRow> FavoriteRows { get; } = new();
        private int _favoritesColumnCount = 4;

        // ── Новые команды ─────────────────────────────────────────────
        public RelayCommand PreviousCommand { get; private set; } = null!;
        public RelayCommand AddLocalFolderCommand { get; private set; } = null!;
        public RelayCommand<string> RemoveLocalFolderCommand { get; private set; } = null!;
        public RelayCommand ResetHotkeysCommand { get; private set; } = null!;

        public RelayCommand CreateProfileCommand { get; private set; } = null!;
        public RelayCommand SaveProfileCommand { get; private set; } = null!;
        public RelayCommand DeleteProfileCommand { get; private set; } = null!;
        public RelayCommand<string> SwitchProfileCommand { get; private set; } = null!;

        public RelayCommand ExportBackupCommand { get; private set; } = null!;
        public RelayCommand ImportBackupCommand { get; private set; } = null!;

        public RelayCommand<FavoriteItem> ApplyFavoriteToDesktopCommand { get; private set; } = null!;
        public RelayCommand<FavoriteItem> ApplyFavoriteToLockScreenCommand { get; private set; } = null!;
        public RelayCommand<FavoriteItem> OpenFavoriteOnWallhavenCommand { get; private set; } = null!;
        public RelayCommand<FavoriteItem> DeleteFavoriteItemCommand { get; private set; } = null!;
        public RelayCommand ApplySelectedFavoriteCommand { get; private set; } = null!;
        public RelayCommand TogglePinCurrentTargetCommand { get; private set; } = null!;

        private void InitializeExtendedFeatures()
        {
            PreviousCommand = new RelayCommand(() => _ = GoPreviousAsync(), () => CanGoPrevious);
            TogglePinCurrentTargetCommand = new RelayCommand(TogglePinCurrentTarget, () => SelectedPreviewTab != null);
            InitializeBrowserFeatures();
            AddLocalFolderCommand = new RelayCommand(AddLocalFolder);
            RemoveLocalFolderCommand = new RelayCommand<string>(RemoveLocalFolder);
            ResetHotkeysCommand = new RelayCommand(ResetHotkeysToDefault);

            CreateProfileCommand = new RelayCommand(CreateProfile);
            SaveProfileCommand = new RelayCommand(() =>
            {
                SaveCurrentIntoActiveProfile();
                SaveSettings();
                StatusText = $"Profile '{ActiveProfileName}' saved";
            });
            DeleteProfileCommand = new RelayCommand(DeleteActiveProfile);
            SwitchProfileCommand = new RelayCommand<string>(name =>
            {
                if (!string.IsNullOrWhiteSpace(name))
                    ActiveProfileName = name;
            });

            ExportBackupCommand = new RelayCommand(ExportBackup);
            ImportBackupCommand = new RelayCommand(ImportBackup);

            ApplyFavoriteToDesktopCommand = new RelayCommand<FavoriteItem>(item =>
            {
                if (item != null) _ = ApplyFavoriteToTargetAsync(item, "desktop");
            });
            ApplyFavoriteToLockScreenCommand = new RelayCommand<FavoriteItem>(item =>
            {
                if (item != null) _ = ApplyFavoriteToTargetAsync(item, "lockscreen");
            });
            OpenFavoriteOnWallhavenCommand = new RelayCommand<FavoriteItem>(item =>
            {
                if (item != null) OpenWallhavenOrRevealPath(item.FilePath);
            });
            DeleteFavoriteItemCommand = new RelayCommand<FavoriteItem>(item =>
            {
                if (item != null)
                {
                    FavoritesService.RemoveFromFavorites(item.FilePath);
                    LoadFavorites();
                }
            });
            ApplySelectedFavoriteCommand = new RelayCommand(() =>
            {
                var first = FavoritesList.FirstOrDefault(f => f.IsSelected) ?? FavoritesList.FirstOrDefault();
                if (first != null)
                    _ = ApplyFavoriteToTargetAsync(first, "desktop");
            }, () => FavoritesList.Any(f => f.IsSelected));

            _networkRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _networkRetryTimer.Tick += async (_, _) =>
            {
                if (_isBusy) return;
                if (WallhavenService.IsNetworkLikelyAvailable())
                {
                    AppLogger.Info("[NetworkRetry] Internet available again, retrying wallpaper update.");
                    _networkRetryTimer.Stop();
                    await OnTimerTickAsync();
                }
            };

            _hotkeyService = new GlobalHotkeyService();
            _hotkeyService.HotkeyPressed += OnGlobalHotkeyPressed;
        }

        private void OnGlobalHotkeyPressed(HotkeyAction action)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                switch (action)
                {
                    case HotkeyAction.NextWallpaper:
                        if (!_isBusy) Skip();
                        break;
                    case HotkeyAction.PreviousWallpaper:
                        if (CanGoPrevious) _ = GoPreviousAsync();
                        break;
                    case HotkeyAction.ToggleFavorite:
                        ToggleFavoriteDirect();
                        break;
                    case HotkeyAction.DislikeAndSkip:
                        DislikeAndSkipDirect();
                        break;
                    case HotkeyAction.TogglePause:
                        TogglePauseDirect();
                        break;
                }
            }));
        }

        public void ToggleFavoriteDirect()
        {
            if (_currentWallpaperPath == null) return;
            IsCurrentWallpaperFavorite = !IsCurrentWallpaperFavorite;
            ToggleCurrentFavorite();
        }

        public void DislikeAndSkipDirect()
        {
            if (_currentWallpaperPath == null || _isBusy) return;
            IsCurrentWallpaperDisliked = true;
            ToggleCurrentDisliked();
        }

        public void TogglePauseDirect()
        {
            if (IsRunning) Stop();
            else Start();
        }

        public void SetHotkeyRecordingPaused(bool isRecording)
        {
            _isRecordingHotkey = isRecording;
            if (isRecording)
                _hotkeyService?.UnregisterAll();
            else
                ApplyHotkeys();
        }

        public void ApplyHotkeys()
        {
            if (_hotkeyService == null || _isRecordingHotkey || _isLoadingSettings) return;

            var bindings = new Dictionary<HotkeyAction, string>
            {
                [HotkeyAction.NextWallpaper] = HotkeyNextWallpaper,
                [HotkeyAction.PreviousWallpaper] = HotkeyPreviousWallpaper,
                [HotkeyAction.ToggleFavorite] = HotkeyToggleFavorite,
                [HotkeyAction.DislikeAndSkip] = HotkeyDislikeAndSkip,
                [HotkeyAction.TogglePause] = HotkeyTogglePause
            };

            var failed = _hotkeyService.ApplyBindings(EnableGlobalHotkeys, bindings);
            if (!EnableGlobalHotkeys)
            {
                HotkeyStatusMessage = "Disabled";
            }
            else if (failed.Count == 0)
            {
                HotkeyStatusMessage = "Active";
            }
            else
            {
                HotkeyStatusMessage = $"In use by system/app: {string.Join(", ", failed)}";
            }
        }

        private void ResetHotkeysToDefault()
        {
            _hotkeyNextWallpaper = "Ctrl+Alt+F9";
            _hotkeyPreviousWallpaper = "Ctrl+Alt+F8";
            _hotkeyToggleFavorite = "Ctrl+Alt+F10";
            _hotkeyDislikeAndSkip = "Ctrl+Alt+F11";
            _hotkeyTogglePause = "Ctrl+Alt+F12";
            OnPropertyChanged(nameof(HotkeyNextWallpaper));
            OnPropertyChanged(nameof(HotkeyPreviousWallpaper));
            OnPropertyChanged(nameof(HotkeyToggleFavorite));
            OnPropertyChanged(nameof(HotkeyDislikeAndSkip));
            OnPropertyChanged(nameof(HotkeyTogglePause));
            ApplyHotkeys();
            SaveSettings();
        }

        // ── Вспомогательные методы истории ("Назад") ──────────────────
        private WallpaperSnapshot CaptureCurrentSnapshot()
        {
            var snap = new WallpaperSnapshot();
            if (!string.IsNullOrEmpty(_lastDesktopPath) && File.Exists(_lastDesktopPath))
                snap.Paths["desktop"] = _lastDesktopPath;
            if (!string.IsNullOrEmpty(LastLockScreenPath) && File.Exists(LastLockScreenPath))
                snap.Paths["lockscreen"] = LastLockScreenPath;

            for (int i = 0; i < Monitors.Count; i++)
            {
                var p = Monitors[i].LastWallpaperPath;
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                    snap.Paths[$"monitor{i}"] = p;
            }
            return snap;
        }

        private void PushCurrentSnapshotToHistory()
        {
            var snap = CaptureCurrentSnapshot();
            if (snap.Paths.Count == 0) return;

            if (_historyIndex >= 0 && _historyIndex < _historySnapshots.Count - 1)
            {
                _historySnapshots.RemoveRange(_historyIndex + 1, _historySnapshots.Count - _historyIndex - 1);
            }

            if (_historySnapshots.Count > 0)
            {
                var last = _historySnapshots[^1];
                if (last.Paths.Count == snap.Paths.Count &&
                    last.Paths.All(kv => snap.Paths.TryGetValue(kv.Key, out var v) && string.Equals(v, kv.Value, StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }
            }

            _historySnapshots.Add(snap);
            if (_historySnapshots.Count > 30)
            {
                _historySnapshots.RemoveAt(0);
            }
            _historyIndex = _historySnapshots.Count - 1;
            OnPropertyChanged(nameof(CanGoPrevious));
            OnPropertyChanged(nameof(CanGoNextHistory));
            RelayCommand.RaiseCanExecuteChanged();
        }

        private IEnumerable<string> GetAllProtectedHistoryPaths()
        {
            foreach (var snap in _historySnapshots)
            {
                foreach (var p in snap.Paths.Values)
                {
                    if (!string.IsNullOrEmpty(p))
                        yield return p;
                }
            }
            if (!string.IsNullOrEmpty(_lastDesktopPath)) yield return _lastDesktopPath;
            if (!string.IsNullOrEmpty(LastLockScreenPath)) yield return LastLockScreenPath;
            foreach (var mon in Monitors)
            {
                if (!string.IsNullOrEmpty(mon.LastWallpaperPath)) yield return mon.LastWallpaperPath;
            }
        }

        public async Task GoPreviousAsync()
        {
            if (_isBusy || _historyIndex <= 0) return;

            _isBusy = true;
            try
            {
                _historyIndex--;
                await RestoreHistorySnapshotAsync(_historySnapshots[_historyIndex], "Restored previous wallpaper");
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"GoPreviousAsync failed: {ex.Message}");
                StatusText = $"Error restoring previous wallpaper: {ex.Message}";
            }
            finally
            {
                _isBusy = false;
                OnPropertyChanged(nameof(CanGoPrevious));
                OnPropertyChanged(nameof(CanGoNextHistory));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }

        public async Task GoNextHistoryAsync()
        {
            if (_isBusy || _historyIndex < 0 || _historyIndex >= _historySnapshots.Count - 1) return;

            _isBusy = true;
            try
            {
                _historyIndex++;
                await RestoreHistorySnapshotAsync(_historySnapshots[_historyIndex], "Restored next wallpaper");
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"GoNextHistoryAsync failed: {ex.Message}");
                StatusText = $"Error restoring next wallpaper: {ex.Message}";
            }
            finally
            {
                _isBusy = false;
                OnPropertyChanged(nameof(CanGoPrevious));
                OnPropertyChanged(nameof(CanGoNextHistory));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }

        private async Task RestoreHistorySnapshotAsync(WallpaperSnapshot snap, string statusMessage)
        {
            if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
            {
                for (int i = 0; i < Monitors.Count; i++)
                {
                    string key = $"monitor{i}";
                    if (!snap.Paths.TryGetValue(key, out var monPath) || !File.Exists(monPath))
                    {
                        snap.Paths.TryGetValue("desktop", out monPath);
                    }
                    if (!string.IsNullOrEmpty(monPath) && File.Exists(monPath))
                    {
                        DesktopWallpaperService.SetWallpaperForMonitor(Monitors[i].DevicePath, monPath, WallpaperFitMode);
                        Monitors[i].LastWallpaperPath = monPath;
                        SetPreloadedWallpaper(key, monPath);
                    }
                }
            }
            else
            {
                if (!snap.Paths.TryGetValue("desktop", out var deskPath) || !File.Exists(deskPath))
                {
                    snap.Paths.TryGetValue("monitor0", out deskPath);
                }
                if (!string.IsNullOrEmpty(deskPath) && File.Exists(deskPath))
                {
                    DesktopWallpaperService.SetDesktopWallpaper(deskPath, WallpaperFitMode);
                    _lastDesktopPath = deskPath;
                    SetPreloadedWallpaper("desktop", deskPath);
                }
            }

            if (snap.Paths.TryGetValue("lockscreen", out var lockPath) && File.Exists(lockPath))
            {
                await LockScreenService.SetLockScreenWallpaperAsync(lockPath);
                LastLockScreenPath = lockPath;
                SetPreloadedWallpaper("lockscreen", lockPath);
            }

            if (IsRunning && !IsExactTimeMode && _currentTimerDuration > TimeSpan.Zero)
            {
                _timer.Stop();
                _nextTickTime = DateTime.Now + _currentTimerDuration;
                _timer.Start();
            }

            SaveSettings();
            SyncWindowsAccentFromCurrentDesktop();
            UpdateCurrentWallpaperDisplay();
            StatusText = statusMessage;
        }

        // ── Единый конвейер получения обоев (Favorites / Local / Wallhaven) ──
        private async Task<(string? path, bool networkError)> AcquireWallpaperAsync(
            string prefix,
            string? query,
            string? ratio,
            string? resolution,
            List<string> favorites,
            TonePreference tone,
            bool allowFavorites = true)
        {
            // 1. Попытка выбрать из Избранного с учётом анти-повтора и заданного процента
            if (allowFavorites && favorites.Count > 0 && _rng.Next(100) < FavoritesPercentage)
            {
                var pool = favorites;
                if (AvoidRepeats && favorites.Count > 1)
                {
                    var unseen = favorites.Where(f => !RecentHistoryService.IsRecentlyShown(f)).ToList();
                    if (unseen.Count > 0) pool = unseen;
                }

                string chosenFav = pool[_rng.Next(pool.Count)];
                if (tone != TonePreference.Any)
                {
                    var matchingTone = pool.FirstOrDefault(f => ImageToneHelper.IsLocalImageToneMatch(f, tone));
                    if (!string.IsNullOrEmpty(matchingTone))
                        chosenFav = matchingTone;
                }

                var cachedFav = Path.Combine(CacheService.CacheDir, $"{prefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{FavoritesService.ExtractBaseName(chosenFav)}");
                File.Copy(chosenFav, cachedFav, true);
                if (AvoidRepeats) RecentHistoryService.RecordShown(chosenFav);
                return (cachedFav, false);
            }

            // 2. Выбор источника: Local / Mixed / Wallhaven
            bool tryLocalFirst = string.Equals(WallpaperSourceMode, "Local", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(WallpaperSourceMode, "Mixed", StringComparison.OrdinalIgnoreCase) && _rng.Next(100) < LocalMixPercentage);

            if (tryLocalFirst)
            {
                var localImg = LocalWallpaperService.PickRandomImage(LocalFolders, IncludeLocalSubfolders, AvoidRepeats, tone, ratio, resolution);
                if (!string.IsNullOrEmpty(localImg))
                {
                    if (AvoidRepeats) RecentHistoryService.RecordShown(localImg);
                    return (localImg, false);
                }

                // Если выбраны только локальные папки и подходящих нет — дальше в Wallhaven не идём
                if (string.Equals(WallpaperSourceMode, "Local", StringComparison.OrdinalIgnoreCase))
                {
                    return (null, false);
                }
            }

            // 3. Поиск и скачивание с Wallhaven API
            var searchResult = await WallhavenService.SearchRandomImageDetailedAsync(
                query,
                ratio,
                resolution,
                tone,
                AvoidRepeats,
                GetEffectiveWallhavenPurity(),
                GetEffectiveWallhavenCategories(),
                WallhavenApiKey);
            if (searchResult.NetworkError)
            {
                // В смешанном режиме при обрыве сети пробуем подхватить из локальной папки
                if (string.Equals(WallpaperSourceMode, "Mixed", StringComparison.OrdinalIgnoreCase))
                {
                    var fallbackLocal = LocalWallpaperService.PickRandomImage(LocalFolders, IncludeLocalSubfolders, AvoidRepeats, tone, ratio, resolution);
                    if (!string.IsNullOrEmpty(fallbackLocal))
                    {
                        if (AvoidRepeats) RecentHistoryService.RecordShown(fallbackLocal);
                        return (fallbackLocal, false);
                    }
                }
                return (null, true);
            }

            if (!string.IsNullOrEmpty(searchResult.ImageUrl))
            {
                try
                {
                    var path = await WallhavenService.DownloadImageAsync(searchResult.ImageUrl, prefix);
                    if (AvoidRepeats) RecentHistoryService.RecordShown(searchResult.ImageUrl);
                    return (path, false);
                }
                catch (HttpRequestException ex)
                {
                    AppLogger.Warn($"Download HttpRequestException: {ex.Message}");
                    return (null, true);
                }
                catch (TaskCanceledException ex)
                {
                    AppLogger.Warn($"Download timeout: {ex.Message}");
                    return (null, true);
                }
            }

            // Резервный вариант, если Wallhaven вернул 0 картинок, но в Mixed есть локальная папка
            if (string.Equals(WallpaperSourceMode, "Mixed", StringComparison.OrdinalIgnoreCase))
            {
                var fallbackLocal = LocalWallpaperService.PickRandomImage(LocalFolders, IncludeLocalSubfolders, AvoidRepeats, tone, ratio, resolution);
                if (!string.IsNullOrEmpty(fallbackLocal))
                {
                    if (AvoidRepeats) RecentHistoryService.RecordShown(fallbackLocal);
                    return (fallbackLocal, false);
                }
            }

            return (null, false);
        }

        // ── Применение обоев (общий хелпер для Favorites и Browser) ───
        public async Task ApplyFavoriteToTargetAsync(FavoriteItem item, string targetId)
        {
            if (item == null || !File.Exists(item.FilePath)) return;

            try
            {
                var cachedCopy = Path.Combine(
                    CacheService.CacheDir,
                    $"{targetId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{FavoritesService.ExtractBaseName(item.FilePath)}");
                File.Copy(item.FilePath, cachedCopy, true);

                await ApplyCachedFileToTargetAsync(cachedCopy, targetId, "Applied favorite", item.FilePath);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"ApplyFavoriteToTargetAsync error: {ex.Message}");
                StatusText = $"Failed to apply favorite: {ex.Message}";
            }
        }

        internal async Task ApplyCachedFileToTargetAsync(string cachedFilePath, string targetId, string statusPrefix, string? recordHistoryKey = null)
        {
            if (string.IsNullOrEmpty(cachedFilePath) || !File.Exists(cachedFilePath)) return;

            if (targetId.Equals("lockscreen", StringComparison.OrdinalIgnoreCase))
            {
                await LockScreenService.SetLockScreenWallpaperAsync(cachedFilePath);
                LastLockScreenPath = cachedFilePath;
                SetPreloadedWallpaper("lockscreen", cachedFilePath);
                StatusText = $"{statusPrefix} to Lock Screen";
            }
            else if (targetId.StartsWith("monitor", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(targetId.Substring(7), out int monIdx) &&
                     monIdx >= 0 && monIdx < Monitors.Count)
            {
                DesktopWallpaperService.SetWallpaperForMonitor(Monitors[monIdx].DevicePath, cachedFilePath, WallpaperFitMode);
                Monitors[monIdx].LastWallpaperPath = cachedFilePath;
                SetPreloadedWallpaper(targetId, cachedFilePath);
                StatusText = $"{statusPrefix} to {Monitors[monIdx].DisplayName}";
            }
            else
            {
                if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
                {
                    foreach (var (m, idx) in Monitors.Select((m, idx) => (m, idx)))
                    {
                        DesktopWallpaperService.SetWallpaperForMonitor(m.DevicePath, cachedFilePath, WallpaperFitMode);
                        m.LastWallpaperPath = cachedFilePath;
                        SetPreloadedWallpaper($"monitor{idx}", cachedFilePath);
                    }
                }
                else
                {
                    DesktopWallpaperService.SetDesktopWallpaper(cachedFilePath, WallpaperFitMode);
                    _lastDesktopPath = cachedFilePath;
                    SetPreloadedWallpaper("desktop", cachedFilePath);
                }

                if (!IsLockScreenSeparate && !RandomForLockScreen)
                {
                    await LockScreenService.SetLockScreenWallpaperAsync(cachedFilePath);
                    LastLockScreenPath = cachedFilePath;
                    SetPreloadedWallpaper("lockscreen", cachedFilePath);
                }
                StatusText = $"{statusPrefix} wallpaper";
            }

            if (AvoidRepeats)
                RecentHistoryService.RecordShown(recordHistoryKey ?? cachedFilePath);

            PushCurrentSnapshotToHistory();
            SyncWindowsAccentFromCurrentDesktop();
            UpdateCurrentWallpaperDisplay();
            SaveSettings();
        }

        public void AddFavoritesFromPaths(IEnumerable<string> paths)
        {
            int added = 0;
            foreach (var file in paths)
            {
                if (string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !CacheService.IsImageFile(file))
                    continue;
                if (FavoritesService.IsFavorite(file))
                    continue;

                try
                {
                    FavoritesService.AddToFavorites(file);
                    added++;
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"DragDrop AddToFavorites failed for '{file}': {ex.Message}");
                }
            }

            if (added > 0)
            {
                LoadFavorites();
                StatusText = $"Added {added} image(s) to Favorites";
            }
            else
            {
                StatusText = "No new images added (already in Favorites or unsupported format)";
            }
        }

        // ── Оптимизация сетки Favorites (рядковая виртуализация + ленивый 260p декодер) ──
        public void UpdateFavoritesColumnCount(int cols)
        {
            cols = Math.Max(1, cols);
            if (_favoritesColumnCount != cols)
            {
                _favoritesColumnCount = cols;
                RebuildFavoriteRows();
            }
        }

        public void RebuildFavoriteRows()
        {
            FavoriteRows.Clear();

            var items = FavoritesList;
            int cols = Math.Max(1, _favoritesColumnCount);

            for (int i = 0; i < items.Count; i += cols)
            {
                var row = new FavoriteRow();
                int take = Math.Min(cols, items.Count - i);
                for (int j = 0; j < take; j++)
                {
                    row.Items.Add(items[i + j]);
                }
                FavoriteRows.Add(row);
            }

            FavoritesCountText = $"{items.Count} items";
            IsFavoritesEmpty = items.Count == 0;
        }

        public void RequestFavoriteThumbnail(FavoriteItem? item)
        {
            if (item == null || item.Thumbnail != null || item.IsThumbnailRequested) return;
            item.IsThumbnailRequested = true;

            _ = Task.Run(async () =>
            {
                await _favDecodeSemaphore.WaitAsync();
                try
                {
                    var bmp = LoadDashboardPreview(item.FilePath, 260);
                    if (bmp != null)
                    {
                        System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            item.Thumbnail = bmp;
                        }), DispatcherPriority.Background);
                    }
                }
                finally
                {
                    _favDecodeSemaphore.Release();
                }
            });
        }

        // ── Локальные папки ────────────────────────────────────────────
        private void AddLocalFolder()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Select folder containing wallpapers",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            {
                if (!LocalFolders.Any(f => string.Equals(f, dialog.SelectedPath, StringComparison.OrdinalIgnoreCase)))
                {
                    LocalFolders.Add(dialog.SelectedPath);
                    SaveSettings();
                }
            }
        }

        private void RemoveLocalFolder(string? folder)
        {
            if (!string.IsNullOrWhiteSpace(folder) && LocalFolders.Contains(folder))
            {
                LocalFolders.Remove(folder);
                SaveSettings();
            }
        }

        // ── Профили ────────────────────────────────────────────────────
        private WallpaperProfile BuildProfileFromCurrentState(string name)
        {
            var prof = new WallpaperProfile
            {
                Name = name,
                Interval = Interval,
                IntervalUnitIndex = IntervalUnitIndex,
                IsExactTimeMode = IsExactTimeMode,
                ExactTime = ExactTime,
                ExactIntervalValue = ExactIntervalValue,
                ExactIntervalUnitIndex = ExactIntervalUnitIndex,
                IsPerMonitor = IsPerMonitor,
                RandomForMonitors = RandomForMonitors,
                IsLockScreenSeparate = IsLockScreenSeparate,
                RandomForLockScreen = RandomForLockScreen,
                LockScreenMonitorIndex = LockScreenMonitorIndex,
                WallpaperFitMode = WallpaperFitMode,
                WallpaperSourceMode = WallpaperSourceMode,
                LocalMixPercentage = LocalMixPercentage,
                LocalFolders = LocalFolders.ToList(),
                IncludeLocalSubfolders = IncludeLocalSubfolders,
                FavoritesPercentage = FavoritesPercentage,
                SelectedSharedTags = SharedTags.Where(t => t.IsSelected).Select(t => t.Name).ToList(),
                SharedCustomTags = SharedCustomTags,
                SelectedLockScreenTags = LockScreenTags.Where(t => t.IsSelected).Select(t => t.Name).ToList(),
                LockScreenCustomTags = LockScreenCustomTags,
                ToneMode = ToneMode,
                ManualToneFilter = ManualToneFilter,
                DayStartTime = DayStartTime,
                DayToneFilter = DayToneFilter,
                NightStartTime = NightStartTime,
                NightToneFilter = NightToneFilter,
                AutoSwitchOnToneChange = AutoSwitchOnToneChange
            };

            foreach (var mon in Monitors)
            {
                prof.MonitorTagSettings.Add(new MonitorSettings
                {
                    SelectedTags = mon.Tags.Where(t => t.IsSelected).Select(t => t.Name).ToList(),
                    CustomTags = mon.CustomTags,
                    Resolution = mon.SelectedResolution,
                    AspectRatio = mon.SelectedAspectRatio,
                    CustomResolution = mon.CustomResolution,
                    CustomAspectRatio = mon.CustomAspectRatio,
                    LastWallpaperPath = mon.LastWallpaperPath
                });
            }

            return prof;
        }

        private void SaveCurrentIntoActiveProfile()
        {
            if (_profiles.Count == 0)
            {
                _profiles.Add(BuildProfileFromCurrentState("Default"));
                SyncProfileNames();
                return;
            }

            int idx = _profiles.FindIndex(p => string.Equals(p.Name, _activeProfileName, StringComparison.Ordinal));
            var built = BuildProfileFromCurrentState(_activeProfileName);
            if (idx >= 0) _profiles[idx] = built;
            else _profiles.Add(built);
            SyncProfileNames();
        }

        private void ApplyProfileToState(WallpaperProfile p)
        {
            _isLoadingSettings = true;
            try
            {
                Interval = p.Interval;
                IntervalUnitIndex = p.IntervalUnitIndex;
                _isExactTimeMode = p.IsExactTimeMode;
                OnPropertyChanged(nameof(IsExactTimeMode));
                OnPropertyChanged(nameof(IsPeriodicIntervalMode));
                _exactTime = NormalizeExactTime(p.ExactTime);
                OnPropertyChanged(nameof(ExactTime));
                _exactIntervalValue = string.IsNullOrWhiteSpace(p.ExactIntervalValue) ? "7" : p.ExactIntervalValue;
                OnPropertyChanged(nameof(ExactIntervalValue));
                _exactIntervalUnitIndex = p.ExactIntervalUnitIndex;
                OnPropertyChanged(nameof(ExactIntervalUnitIndex));

                IsPerMonitor = p.IsPerMonitor;
                RandomForMonitors = p.RandomForMonitors;
                IsLockScreenSeparate = p.IsLockScreenSeparate;
                RandomForLockScreen = p.RandomForLockScreen;
                LockScreenMonitorIndex = p.LockScreenMonitorIndex;
                WallpaperFitMode = string.IsNullOrWhiteSpace(p.WallpaperFitMode) ? "Fill" : p.WallpaperFitMode;

                WallpaperSourceMode = string.IsNullOrWhiteSpace(p.WallpaperSourceMode) ? "Wallhaven" : p.WallpaperSourceMode;
                LocalMixPercentage = p.LocalMixPercentage;
                IncludeLocalSubfolders = p.IncludeLocalSubfolders;
                LocalFolders.Clear();
                foreach (var f in p.LocalFolders) LocalFolders.Add(f);
                FavoritesPercentage = p.FavoritesPercentage;

                SharedCustomTags = p.SharedCustomTags ?? "";
                LockScreenCustomTags = p.LockScreenCustomTags ?? "";
                ApplySelectedTags(SharedTags, p.SelectedSharedTags);
                ApplySelectedTags(LockScreenTags, p.SelectedLockScreenTags);

                for (int i = 0; i < Monitors.Count && i < p.MonitorTagSettings.Count; i++)
                {
                    ApplySelectedTags(Monitors[i].Tags, p.MonitorTagSettings[i].SelectedTags);
                    Monitors[i].CustomTags = p.MonitorTagSettings[i].CustomTags;
                }

                ToneMode = string.IsNullOrWhiteSpace(p.ToneMode) ? "Manual" : p.ToneMode;
                ManualToneFilter = string.IsNullOrWhiteSpace(p.ManualToneFilter) ? "Any" : p.ManualToneFilter;
                DayStartTime = string.IsNullOrWhiteSpace(p.DayStartTime) ? "07:00" : p.DayStartTime;
                DayToneFilter = string.IsNullOrWhiteSpace(p.DayToneFilter) ? "Light" : p.DayToneFilter;
                NightStartTime = string.IsNullOrWhiteSpace(p.NightStartTime) ? "20:00" : p.NightStartTime;
                NightToneFilter = string.IsNullOrWhiteSpace(p.NightToneFilter) ? "Dark" : p.NightToneFilter;
                AutoSwitchOnToneChange = p.AutoSwitchOnToneChange;
            }
            finally
            {
                _isLoadingSettings = false;
            }

            DesktopWallpaperService.ApplyPosition(WallpaperFitMode);
            UpdateTagScopes();
            UpdateTagEditorBindings();
            OnPropertyChanged(nameof(EffectiveToneSummary));
            RestartTimer();
        }

        private void SwitchProfile(string targetName)
        {
            var target = _profiles.FirstOrDefault(p => string.Equals(p.Name, targetName, StringComparison.Ordinal));
            if (target == null) return;

            SaveCurrentIntoActiveProfile();
            _activeProfileName = target.Name;
            OnPropertyChanged(nameof(ActiveProfileName));

            ApplyProfileToState(target);
            SaveSettings();
            StatusText = $"Switched to profile '{_activeProfileName}'";
        }

        private void CreateProfile()
        {
            SaveCurrentIntoActiveProfile();

            string name = NewProfileName.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                int n = _profiles.Count + 1;
                while (_profiles.Any(p => string.Equals(p.Name, $"Profile {n}", StringComparison.OrdinalIgnoreCase))) n++;
                name = $"Profile {n}";
            }

            if (_profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                StatusText = $"Profile '{name}' already exists";
                return;
            }

            var clone = BuildProfileFromCurrentState(name);
            _profiles.Add(clone);
            _activeProfileName = name;
            NewProfileName = "";
            SyncProfileNames();
            OnPropertyChanged(nameof(ActiveProfileName));
            SaveSettings();
            StatusText = $"Created profile '{name}'";
        }

        private void DeleteActiveProfile()
        {
            if (_profiles.Count <= 1)
            {
                StatusText = "Cannot delete the last profile";
                return;
            }

            _profiles.RemoveAll(p => string.Equals(p.Name, _activeProfileName, StringComparison.Ordinal));
            var fallback = _profiles[0];
            _activeProfileName = fallback.Name;
            SyncProfileNames();
            OnPropertyChanged(nameof(ActiveProfileName));
            ApplyProfileToState(fallback);
            SaveSettings();
            StatusText = $"Deleted profile; active: '{_activeProfileName}'";
        }

        private void SyncProfileNames()
        {
            var desired = _profiles
                .Select(p => p.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (ProfileNames.Count == desired.Count && ProfileNames.SequenceEqual(desired))
                return;

            for (int i = ProfileNames.Count - 1; i >= 0; i--)
            {
                if (!desired.Contains(ProfileNames[i], StringComparer.Ordinal))
                    ProfileNames.RemoveAt(i);
            }

            for (int i = 0; i < desired.Count; i++)
            {
                if (i >= ProfileNames.Count || !string.Equals(ProfileNames[i], desired[i], StringComparison.Ordinal))
                {
                    int existingIdx = ProfileNames.IndexOf(desired[i]);
                    if (existingIdx >= 0)
                        ProfileNames.Move(existingIdx, i);
                    else
                        ProfileNames.Insert(i, desired[i]);
                }
            }

            OnPropertyChanged(nameof(ActiveProfileName));
        }

        // ── Бэкап и Восстановление ─────────────────────────────────────
        private void ExportBackup()
        {
            SaveSettings();
            using var dialog = new SaveFileDialog
            {
                Title = "Export Wolpope Backup",
                Filter = "Wolpope Backup (*.zip)|*.zip",
                FileName = $"Wolpope_Backup_{DateTime.Now:yyyy-MM-dd}.zip"
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                try
                {
                    BackupService.ExportBackup(dialog.FileName);
                    StatusText = $"Backup exported: {Path.GetFileName(dialog.FileName)}";
                }
                catch (Exception ex)
                {
                    StatusText = $"Backup export failed: {ex.Message}";
                    System.Windows.MessageBox.Show($"Failed to export backup:\n{ex.Message}", "Backup Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        private void ImportBackup()
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Import Wolpope Backup",
                Filter = "Wolpope Backup (*.zip)|*.zip"
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                try
                {
                    var res = BackupService.ImportBackup(dialog.FileName);
                    LoadSettings();
                    LoadFavorites();
                    LoadDislikedList();
                    UpdateTagScopes();
                    UpdateTagEditorBindings();
                    ApplyHotkeys();
                    StatusText = $"Backup restored ({res.FavoritesCount} favorites, {res.DislikedCount} disliked)";
                }
                catch (Exception ex)
                {
                    StatusText = $"Backup import failed: {ex.Message}";
                    System.Windows.MessageBox.Show($"Failed to restore backup:\n{ex.Message}", "Restore Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        // ── Вспомогательный метод для открытия Wallhaven или локального файла ──
        private static void OpenWallhavenOrRevealPath(string? path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                var fileName = Path.GetFileName(path);
                var match = Regex.Match(fileName, @"wallhaven-([a-zA-Z0-9]+)", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    var id = match.Groups[1].Value;
                    var url = $"https://wallhaven.cc/w/{id}";
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                    return;
                }

                if (File.Exists(path))
                {
                    Process.Start("explorer.exe", $"/select,\"{Path.GetFullPath(path)}\"");
                    return;
                }
            }

            Process.Start(new ProcessStartInfo("https://wallhaven.cc") { UseShellExecute = true });
        }

        public void Dispose()
        {
            _browserCts?.Cancel();
            _browserCts?.Dispose();
            _networkRetryTimer?.Stop();
            _hotkeyService?.Dispose();
        }
    }
}
