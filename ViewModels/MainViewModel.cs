using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Wolpope.Helpers;
using Wolpope.Models;
using Wolpope.Models.Catalog;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.Settings;
using Wolpope.Services.Storage;
using Wolpope.Services.SystemIntegration;
using Wolpope.Services.Theme;
using Wolpope.Services.Wallhaven;
using Wolpope.Services.Wallpaper;
using Wolpope.Settings;
using Wolpope.ViewModels.Base;

namespace Wolpope.ViewModels
{
    /// <summary>
    /// Главная координационная ViewModel приложения Wolpope 0.9.7.
    /// </summary>
    public partial class MainViewModel : ViewModelBase
    {
        private readonly DispatcherTimer _timer;
        private readonly DispatcherTimer _countdownTimer;
        private readonly Random _rng = new();
        private static readonly Random _queryRng = new();

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (SetField(ref _isBusy, value))
                {
                    System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => RelayCommand.RaiseCanExecuteChanged()));
                }
            }
        }

        private DateTime _nextTickTime;
        private TimeSpan _currentTimerDuration;

        public event EventHandler<string>? ErrorOccurred;

        // ── Навигация (SPA) ───────────────────────────────────────────
        private string _currentView = "Dashboard";
        public string CurrentView
        {
            get => _currentView;
            set
            {
                if (SetField(ref _currentView, value))
                {
                    if (value == "Favorites")
                    {
                        _ = LoadFavoritesAsync(false);
                    }
                }
            }
        }

        // ── Тема оформления ──────────────────────────────────────────
        private string _themeMode = "System";
        public string ThemeMode
        {
            get => _themeMode;
            set
            {
                if (SetField(ref _themeMode, value))
                {
                    ThemeManager.SetTheme(value);
                    SaveSettings();
                }
            }
        }

        // ── Настройки поведения ──────────────────────────────────────
        private bool _pauseOnFullscreen;
        public bool PauseOnFullscreen
        {
            get => _pauseOnFullscreen;
            set
            {
                if (SetField(ref _pauseOnFullscreen, value))
                {
                    UpdateFullscreenMonitoring();
                    SaveSettings();
                }
            }
        }

        private void UpdateFullscreenMonitoring()
        {
            if (PauseOnFullscreen && (IsRunning || _wasAutoPausedByFullscreen))
                FullscreenDetector.StartMonitoring();
            else
                FullscreenDetector.StopMonitoring();
        }

        private bool _wasAutoPausedByFullscreen;

        private bool _isSyncAllMonitors;
        public bool IsSyncAllMonitors
        {
            get => _isSyncAllMonitors;
            set => SetField(ref _isSyncAllMonitors, value);
        }

        private double _timeProgress;
        public double TimeProgress
        {
            get => _timeProgress;
            set => SetField(ref _timeProgress, value);
        }

        private string _interval = "30";
        public string Interval
        {
            get => _interval;
            set => SetField(ref _interval, value);
        }

        private int _intervalUnitIndex = 1;
        public int IntervalUnitIndex
        {
            get => _intervalUnitIndex;
            set => SetField(ref _intervalUnitIndex, value);
        }

        public bool IsPeriodicIntervalMode
        {
            get => !IsExactTimeMode;
            set
            {
                if (value)
                {
                    IsExactTimeMode = false;
                }
            }
        }

        private bool _isExactTimeMode;
        public bool IsExactTimeMode
        {
            get => _isExactTimeMode;
            set
            {
                if (SetField(ref _isExactTimeMode, value))
                {
                    OnPropertyChanged(nameof(IsPeriodicIntervalMode));
                    SaveSettings();
                    RestartTimer();
                }
            }
        }

        private string _exactTime = "12:00";
        public string ExactTime
        {
            get => _exactTime;
            set
            {
                var normalized = NormalizeExactTime(value);
                if (SetField(ref _exactTime, normalized))
                {
                    SaveSettings();
                    RestartTimer();
                }
            }
        }

        private string _exactIntervalValue = "7";
        public string ExactIntervalValue
        {
            get => _exactIntervalValue;
            set
            {
                if (SetField(ref _exactIntervalValue, value))
                {
                    SaveSettings();
                    RestartTimer();
                }
            }
        }

        private int _exactIntervalUnitIndex = 0; // 0 = Days, 1 = Weeks, 2 = Months
        public int ExactIntervalUnitIndex
        {
            get => _exactIntervalUnitIndex;
            set
            {
                if (SetField(ref _exactIntervalUnitIndex, value))
                {
                    SaveSettings();
                    RestartTimer();
                }
            }
        }

        public DateTime? LastExactChangeTime { get; set; }

        private bool _isLockScreenSeparate;
        public bool IsLockScreenSeparate
        {
            get => _isLockScreenSeparate;
            set
            {
                if (SetField(ref _isLockScreenSeparate, value))
                {
                    UpdateTagScopes();
                }
            }
        }

        private bool _isPerMonitor;
        public bool IsPerMonitor
        {
            get => _isPerMonitor;
            set
            {
                if (SetField(ref _isPerMonitor, value))
                {
                    UpdateTagScopes();
                }
            }
        }

        private bool _canUsePerMonitor;
        public bool CanUsePerMonitor
        {
            get => _canUsePerMonitor;
            private set => SetField(ref _canUsePerMonitor, value);
        }

        private int _lockScreenMonitorIndex;
        public int LockScreenMonitorIndex
        {
            get => _lockScreenMonitorIndex;
            set => SetField(ref _lockScreenMonitorIndex, value);
        }

        private bool _randomPerScreen;
        public bool RandomPerScreen
        {
            get => _randomPerScreen;
            set => SetField(ref _randomPerScreen, value);
        }

        private bool _randomForMonitors;
        public bool RandomForMonitors
        {
            get => _randomForMonitors;
            set
            {
                if (SetField(ref _randomForMonitors, value))
                {
                    UpdatePreviewTabs();
                }
            }
        }

        private bool _randomForLockScreen;
        public bool RandomForLockScreen
        {
            get => _randomForLockScreen;
            set
            {
                if (SetField(ref _randomForLockScreen, value))
                {
                    UpdatePreviewTabs();
                }
            }
        }

        private bool _randomizeLockScreenSource;
        public bool RandomizeLockScreenSource
        {
            get => _randomizeLockScreenSource;
            set => SetField(ref _randomizeLockScreenSource, value);
        }

        // ── Теги ─────────────────────────────────────────────────────
        public ObservableCollection<TagScopeItem> TagScopes { get; } = new();

        private TagScopeItem? _selectedTagScopeItem;
        public TagScopeItem? SelectedTagScopeItem
        {
            get => _selectedTagScopeItem;
            set
            {
                if (SetField(ref _selectedTagScopeItem, value))
                {
                    UpdateTagEditorBindings();
                }
            }
        }

        public ObservableCollection<TagItem> SharedTags { get; }
        public ObservableCollection<TagItem> LockScreenTags { get; }
        public ObservableCollection<MonitorInfo> Monitors { get; } = new();

        private int _favoritesPercentage = 5;
        public int FavoritesPercentage
        {
            get => _favoritesPercentage;
            set => SetField(ref _favoritesPercentage, value);
        }

        public ObservableCollection<string> PreviewQualityOptions { get; } = new()
        {
            "Auto (by screen)",
            "720p (HD)",
            "1080p (Full HD)",
            "1440p (2K)",
            "2160p (4K)"
        };

        private string _selectedPreviewQuality = "1080p (Full HD)";
        public string SelectedPreviewQuality
        {
            get => _selectedPreviewQuality;
            set
            {
                if (SetField(ref _selectedPreviewQuality, value))
                {
                    SaveSettings();
                    _preloadedImages.Clear();
                    _preloadedPaths.Clear();
                    _ = PreloadAllPreviewImagesAsync();
                }
            }
        }

        private string _sharedCustomTags = "";
        public string SharedCustomTags
        {
            get => _sharedCustomTags;
            set => SetField(ref _sharedCustomTags, value);
        }

        public ObservableCollection<string> CustomTagsList { get; } = new();

        private string _lockScreenCustomTags = "";
        public string LockScreenCustomTags
        {
            get => _lockScreenCustomTags;
            set => SetField(ref _lockScreenCustomTags, value);
        }

        public ObservableCollection<TagCategoryItem> CategoriesTree { get; } = new();

        // ── Статус и обои ────────────────────────────────────────────
        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                if (SetField(ref _isRunning, value))
                {
                    RelayCommand.RaiseCanExecuteChanged();
                    SaveSettings();
                }
            }
        }

        private string _statusText = "Stopped";
        public string StatusText
        {
            get => _statusText;
            set => SetField(ref _statusText, value);
        }

        private string _countdownText = "-- min.";
        public string CountdownText
        {
            get => _countdownText;
            set => SetField(ref _countdownText, value);
        }

        private bool _startWithWindows;
        public bool StartWithWindows
        {
            get => _startWithWindows;
            set
            {
                if (SetField(ref _startWithWindows, value))
                {
                    StartupService.SetStartup(value);
                }
            }
        }

        private string? _currentWallpaperPath;
        public string? CurrentWallpaperPath
        {
            get => _currentWallpaperPath;
            set
            {
                if (SetField(ref _currentWallpaperPath, value))
                {
                    RelayCommand.RaiseCanExecuteChanged();
                    IsCurrentWallpaperFavorite = value != null && FavoritesService.IsFavorite(value);
                    IsCurrentWallpaperDisliked = value != null && DislikedService.IsDisliked(value);
                }
            }
        }

        // Кэш превью-изображений в оперативной памяти для мгновенного (0 мс) переключения вкладок без лагов и зависаний
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, BitmapImage> _preloadedImages = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _preloadedPaths = new();

        private BitmapImage? _currentWallpaperImage;
        public BitmapImage? CurrentWallpaperImage
        {
            get => _currentWallpaperImage;
            set => SetField(ref _currentWallpaperImage, value);
        }

        /// <summary>
        /// Безопасная загрузка изображения с диска в максимальном разрешении (для полноэкранного просмотра).
        /// </summary>
        public static BitmapImage? LoadBitmapFromPath(string? path, int maxDecodeWidth = 0)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (maxDecodeWidth > 0)
                {
                    bitmap.DecodePixelWidth = maxDecodeWidth;
                }
                bitmap.StreamSource = fs;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to load bitmap into RAM ({path}): {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Определение высоты декодирования превью дашборда на основе диагонали монитора (или разрешения):
        /// - Меньше 27" -> 720p (720px)
        /// - 27" -> 1080p (1080px)
        /// - Больше 27" (вплоть до 2K) -> 1440p (1440px)
        /// </summary>
        public int GetPreviewDecodeHeightForTarget(string targetId)
        {
            try
            {
                // Если пользователь выбрал фиксированное разрешение в настройках
                if (!string.IsNullOrEmpty(SelectedPreviewQuality) && !SelectedPreviewQuality.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
                {
                    if (SelectedPreviewQuality.StartsWith("720p", StringComparison.OrdinalIgnoreCase)) return 720;
                    if (SelectedPreviewQuality.StartsWith("1080p", StringComparison.OrdinalIgnoreCase)) return 1080;
                    if (SelectedPreviewQuality.StartsWith("1440p", StringComparison.OrdinalIgnoreCase)) return 1440;
                    if (SelectedPreviewQuality.StartsWith("2160p", StringComparison.OrdinalIgnoreCase)) return 2160;
                }

                int monitorIdx = 0;
                if (targetId.StartsWith("monitor") && int.TryParse(targetId.Substring(7), out int idx) && idx >= 0 && idx < Monitors.Count)
                {
                    monitorIdx = idx;
                }

                double diagonal = DisplayInfoHelper.GetMonitorDiagonal(monitorIdx);
                if (diagonal > 0)
                {
                    if (diagonal < 26.5) return 720;       // Меньше 27" -> 720p
                    if (diagonal <= 30.5) return 1080;     // 27" -> 1080p
                    return 1440;                           // Больше 27" (32", 34", 43"...) -> 2K (1440p)
                }

                if (monitorIdx < Monitors.Count)
                {
                    var mon = Monitors[monitorIdx];
                    if (mon.PhysicalHeight > 0 && mon.PhysicalHeight < 1080) return 720;
                    if (mon.PhysicalHeight >= 1440 || mon.PhysicalWidth >= 2560) return 1440;
                    return 1080;
                }
            }
            catch { }
            return 1080;
        }

        /// <summary>
        /// Адаптивная загрузка превью для дешборда в зависимости от диагонали/разрешения монитора.
        /// </summary>
        public static BitmapImage? LoadDashboardPreview(string? path, int decodeHeight = 1080)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.DecodePixelHeight = decodeHeight;
                bitmap.StreamSource = fs;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to load dashboard preview ({path}, {decodeHeight}p): {ex.Message}");
                return null;
            }
        }

        public static BitmapImage? LoadDashboardPreview720p(string? path) => LoadDashboardPreview(path, 720);

        /// <summary>
        /// Высвобождает временные полноразмерные изображения из памяти при сворачивании приложения.
        /// Превью-кэш дашборда и избранного сохраняются в памяти для мгновенного разворачивания без нагрузки на CPU.
        /// </summary>
        public void ReleasePreviewMemory()
        {
            FullWindowPreviewImage = null;
            IsFullWindowPreviewOpen = false;
            GC.Collect(1, GCCollectionMode.Optimized);
        }

        /// <summary>
        /// Фоновое сохранение нового изображения в кэш оперативной памяти с адаптивным разрешением и обновление активного превью
        /// </summary>
        public void SetPreloadedWallpaper(string targetId, string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            int decodeH = GetPreviewDecodeHeightForTarget(targetId);
            _ = Task.Run(() =>
            {
                var bmp = LoadDashboardPreview(path, decodeH);
                if (bmp != null)
                {
                    _preloadedImages[targetId] = bmp;
                    _preloadedPaths[targetId] = path;
                    System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                    {
                        if (SelectedPreviewTab?.TargetId == targetId)
                        {
                            CurrentWallpaperImage = bmp;
                        }
                    });
                }
            });
        }

        private bool _isCurrentWallpaperFavorite;
        public bool IsCurrentWallpaperFavorite
        {
            get => _isCurrentWallpaperFavorite;
            set => SetField(ref _isCurrentWallpaperFavorite, value);
        }

        private bool _isCurrentWallpaperDisliked;
        public bool IsCurrentWallpaperDisliked
        {
            get => _isCurrentWallpaperDisliked;
            set => SetField(ref _isCurrentWallpaperDisliked, value);
        }

        public string? LastLockScreenPath { get; set; }
        private string? _lastDesktopPath;

        public ObservableCollection<PreviewTabItem> PreviewTabs { get; } = new();
        public bool IsPreviewSwitcherVisible => PreviewTabs.Count > 1;

        private PreviewTabItem? _selectedPreviewTab;
        public PreviewTabItem? SelectedPreviewTab
        {
            get => _selectedPreviewTab;
            set
            {
                if (SetField(ref _selectedPreviewTab, value))
                {
                    OnPropertyChanged(nameof(IsCurrentTargetPinned));
                    UpdateCurrentWallpaperDisplay();
                }
            }
        }

        // ── Full-Window Image Preview (Lightbox) ────────────────────
        private bool _isFullWindowPreviewOpen;
        public bool IsFullWindowPreviewOpen
        {
            get => _isFullWindowPreviewOpen;
            set => SetField(ref _isFullWindowPreviewOpen, value);
        }

        private BitmapImage? _fullWindowPreviewImage;
        public BitmapImage? FullWindowPreviewImage
        {
            get => _fullWindowPreviewImage;
            set => SetField(ref _fullWindowPreviewImage, value);
        }

        private string? _fullWindowPreviewTitle;
        public string? FullWindowPreviewTitle
        {
            get => _fullWindowPreviewTitle;
            set => SetField(ref _fullWindowPreviewTitle, value);
        }

        private bool _isPreviewInfoVisible = true;
        public bool IsPreviewInfoVisible
        {
            get => _isPreviewInfoVisible;
            set => SetField(ref _isPreviewInfoVisible, value);
        }

        // ── Настройки экранов и мониторов (Разрешение и Соотношение сторон) ─────
        public ObservableCollection<MonitorInfo> SettingsDisplays { get; } = new();
        public MonitorInfo LockScreenDisplaySettings { get; }

        private MonitorInfo? _selectedSettingsMonitor;
        public MonitorInfo? SelectedSettingsMonitor
        {
            get => _selectedSettingsMonitor;
            set => SetField(ref _selectedSettingsMonitor, value);
        }

        public static string[] AvailableResolutionTiers { get; } = new[]
        {
            "Auto",
            "Any",
            "Full HD (1080p)",
            "2K (1440p)",
            "4K (2160p)",
            "Custom"
        };

        public static string[] AvailableAspectRatios { get; } = new[]
        {
            "Auto",
            "Any",
            "16:9",
            "16:10",
            "21:9",
            "32:9",
            "4:3",
            "5:4",
            "9:16",
            "Custom"
        };

        public IEnumerable<string> ResolutionTiers => AvailableResolutionTiers;
        public IEnumerable<string> AspectRatios => AvailableAspectRatios;

        // ── Избранное ────────────────────────────────────────────────
        public ObservableCollection<FavoriteItem> FavoritesList { get; } = new();

        private string _favoritesCountText = "0 items";
        public string FavoritesCountText
        {
            get => _favoritesCountText;
            set => SetField(ref _favoritesCountText, value);
        }

        private bool _isFavoritesEmpty = true;
        public bool IsFavoritesEmpty
        {
            get => _isFavoritesEmpty;
            set => SetField(ref _isFavoritesEmpty, value);
        }

        // ── Исключенные (Disliked) ──────────────────────────────────
        public ObservableCollection<DislikedItem> DislikedList { get; } = new();

        // ── Черный и белый списки полноэкранных приложений ───────────
        public ObservableCollection<string> FullscreenBlacklist { get; } = new();
        public ObservableCollection<string> FullscreenWhitelist { get; } = new();

        private string _newBlacklistProcess = "";
        public string NewBlacklistProcess
        {
            get => _newBlacklistProcess;
            set => SetField(ref _newBlacklistProcess, value);
        }

        private string _newWhitelistProcess = "";
        public string NewWhitelistProcess
        {
            get => _newWhitelistProcess;
            set => SetField(ref _newWhitelistProcess, value);
        }

        // ── Команды ──────────────────────────────────────────────────
        public RelayCommand StartCommand { get; }
        public RelayCommand StopCommand { get; }
        public RelayCommand SkipCommand { get; }
        public RelayCommand AddToFavoritesCommand { get; }
        public RelayCommand ToggleDislikedWallpaperCommand { get; }
        public RelayCommand OpenCacheFolderCommand { get; }

        public RelayCommand<string> NavigateCommand { get; }
        public RelayCommand<string> SetThemeCommand { get; }
        public RelayCommand<string> RemoveCustomTagCommand { get; }

        public RelayCommand<FavoriteItem> SelectFavoriteCommand { get; }
        public RelayCommand<FavoriteItem> OpenFullWindowPreviewCommand { get; }
        public RelayCommand OpenCurrentFullPreviewCommand { get; }
        public RelayCommand CloseFullWindowPreviewCommand { get; }
        public RelayCommand AddFromFileCommand { get; }
        public RelayCommand DeleteSelectedFavoritesCommand { get; }
        public RelayCommand ClearFavoritesCommand { get; }
        public RelayCommand OpenFavoritesFolderCommand { get; }
        public RelayCommand OpenDislikedWindowCommand { get; }
        public RelayCommand<DislikedItem> RemoveDislikedItemCommand { get; }
        public RelayCommand OpenDislikedFolderCommand { get; }

        public RelayCommand AddBlacklistProcessCommand { get; }
        public RelayCommand BrowseBlacklistProcessCommand { get; }
        public RelayCommand<string> RemoveBlacklistProcessCommand { get; }
        public RelayCommand AddWhitelistProcessCommand { get; }
        public RelayCommand BrowseWhitelistProcessCommand { get; }
        public RelayCommand<string> RemoveWhitelistProcessCommand { get; }
        public RelayCommand ResetMonitorSettingsCommand { get; }
        public RelayCommand OpenCurrentOnWallhavenCommand { get; }

        // ═══════════════════════════════════════════════════════════════
        //  КОНСТРУКТОР
        // ═══════════════════════════════════════════════════════════════

        public MainViewModel()
        {
            _timer = new DispatcherTimer();
            _timer.Tick += async (_, _) =>
            {
                if (_isBusy) return;
                await OnTimerTickAsync();
            };

            _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdownTimer.Tick += (_, _) =>
            {
                if (_isBusy)
                {
                    TimeProgress = 100;
                    CountdownText = "Downloading...";
                    return;
                }

                var remaining = _nextTickTime - DateTime.Now;
                var total = _currentTimerDuration.TotalSeconds;

                    if (remaining.TotalSeconds <= 0)
                    {
                        TimeProgress = 100;
                        CountdownText = "0 min.";
                    }
                    else
                    {
                        if (total > 0)
                        {
                            var progress = ((total - remaining.TotalSeconds) / total) * 100.0;
                            TimeProgress = Math.Clamp(progress, 0, 100);
                        }
                        if (remaining.TotalHours >= 24)
                            CountdownText = $"{(int)remaining.TotalDays} d. {remaining.Hours} hr.";
                        else if (remaining.TotalHours >= 1)
                            CountdownText = $"{(int)remaining.TotalHours} hr. {remaining.Minutes} min.";
                        else
                            CountdownText = $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))} min.";
                    }

                    // Проверяем переход День / Ночь по расписанию
                    if (IsToneScheduleVisible)
                    {
                        var nowTone = GetEffectiveTonePreference();
                        if (nowTone != _lastObservedScheduledTone)
                        {
                            _lastObservedScheduledTone = nowTone;
                            OnPropertyChanged(nameof(EffectiveToneSummary));
                            if (AutoSwitchOnToneChange && IsRunning && !_isBusy)
                            {
                                AppLogger.Info($"[ToneSchedule] Transition detected -> {nowTone}. Triggering wallpaper update.");
                                _ = OnTimerTickAsync();
                            }
                        }
                    }
                };

            var primaryScreen = Screen.PrimaryScreen;
            LockScreenDisplaySettings = new MonitorInfo("lockscreen", "Lock Screen")
            {
                PhysicalWidth = primaryScreen?.Bounds.Width ?? 1920,
                PhysicalHeight = primaryScreen?.Bounds.Height ?? 1080
            };
            LockScreenDisplaySettings.ResetToDetected();
            LockScreenDisplaySettings.PropertyChanged += OnMonitorPropertyChanged;

            StartCommand = new RelayCommand(Start, () => !IsRunning);
            StopCommand = new RelayCommand(Stop, () => IsRunning);
            SkipCommand = new RelayCommand(Skip, () => !_isBusy);
            AddToFavoritesCommand = new RelayCommand(ToggleCurrentFavorite, () => _currentWallpaperPath != null);
            ToggleDislikedWallpaperCommand = new RelayCommand(ToggleCurrentDisliked, () => _currentWallpaperPath != null);
            OpenCacheFolderCommand = new RelayCommand(CacheService.OpenCacheFolder);

            NavigateCommand = new RelayCommand<string>(v =>
            {
                IsWallhavenBrowserOpen = false;
                CurrentView = v;
            });
            SetThemeCommand = new RelayCommand<string>(m => ThemeMode = m);
            RemoveCustomTagCommand = new RelayCommand<string>(RemoveCustomTag);

            SelectFavoriteCommand = new RelayCommand<FavoriteItem>(SelectFavorite);
            OpenFullWindowPreviewCommand = new RelayCommand<FavoriteItem>(OpenFullWindowPreview);
            OpenCurrentFullPreviewCommand = new RelayCommand(OpenCurrentFullPreview);
            OpenCurrentOnWallhavenCommand = new RelayCommand(OpenCurrentOnWallhaven);
            CloseFullWindowPreviewCommand = new RelayCommand(CloseFullWindowPreview);
            AddFromFileCommand = new RelayCommand(AddFromFile);
            DeleteSelectedFavoritesCommand = new RelayCommand(DeleteSelectedFavorites);
            ClearFavoritesCommand = new RelayCommand(ClearAllFavorites);
            OpenFavoritesFolderCommand = new RelayCommand(FavoritesService.OpenFavoritesFolder);
            OpenDislikedWindowCommand = new RelayCommand(OpenDislikedWindow);
            RemoveDislikedItemCommand = new RelayCommand<DislikedItem>(RemoveDislikedItem);
            OpenDislikedFolderCommand = new RelayCommand(DislikedService.OpenDislikedFolder);

            AddBlacklistProcessCommand = new RelayCommand(AddBlacklistProcess);
            BrowseBlacklistProcessCommand = new RelayCommand(BrowseBlacklistProcess);
            RemoveBlacklistProcessCommand = new RelayCommand<string>(RemoveBlacklistProcess);
            AddWhitelistProcessCommand = new RelayCommand(AddWhitelistProcess);
            BrowseWhitelistProcessCommand = new RelayCommand(BrowseWhitelistProcess);
            RemoveWhitelistProcessCommand = new RelayCommand<string>(RemoveWhitelistProcess);
            ResetMonitorSettingsCommand = new RelayCommand(ResetSelectedMonitorSettings);
            InitializeExtendedFeatures();

            SharedTags = new ObservableCollection<TagItem>(WallhavenCatalog.CreateDefaultTags());
            LockScreenTags = new ObservableCollection<TagItem>(WallhavenCatalog.CreateDefaultTags());

            DetectMonitors();
            LoadSettings();
            StartupService.SyncStartupIfEnabled(StartWithWindows);
            UpdateTagScopes();
            // LoadFavorites() is lazy-loaded on navigating to Favorites view to save RAM
            LoadDislikedList();

            // Инициализация актуального превью обоев с каждого монитора и экрана блокировки
            _lastDesktopPath ??= DesktopWallpaperService.GetWallpaperForMonitor(null);
            LastLockScreenPath ??= LockScreenService.GetCurrentLockScreenWallpaperPath();
            PushCurrentSnapshotToHistory();
            SyncWindowsAccentFromCurrentDesktop();
            UpdateCurrentWallpaperDisplay();
            _ = PreloadAllPreviewImagesAsync();
            ApplyHotkeys();

            FullscreenDetector.FullscreenAppStarted += () =>
            {
                System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (PauseOnFullscreen && IsRunning)
                    {
                        _wasAutoPausedByFullscreen = true;
                        _timer.Stop();
                        _countdownTimer.Stop();
                        IsRunning = false;
                        CountdownText = "Paused";
                        StatusText = "Paused (Game / App running)";
                    }
                });
            };

            FullscreenDetector.FullscreenAppClosed += () =>
            {
                System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                {
                    if (PauseOnFullscreen && _wasAutoPausedByFullscreen)
                    {
                        _wasAutoPausedByFullscreen = false;
                        StatusText = "Resuming slideshow…";
                        Start();
                    }
                });
            };

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) =>
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    DetectMonitors();
                    UpdateTagScopes();
                });
            };
        }

        // ═══════════════════════════════════════════════════════════════
        //  МЕТОДЫ УПРАВЛЕНИЯ ТАЙМЕРОМ
        // ═══════════════════════════════════════════════════════════════

        private void Start()
        {
            if (PauseOnFullscreen && FullscreenDetector.IsFullscreenAppRunning())
            {
                _wasAutoPausedByFullscreen = true;
                UpdateFullscreenMonitoring();
                _timer.Stop();
                _countdownTimer.Stop();
                IsRunning = false;
                CountdownText = "Paused";
                StatusText = "Paused (Game / App running)";
                return;
            }

            _wasAutoPausedByFullscreen = false;
            UpdateFullscreenMonitoring();

            bool hasTags;
            if (IsPerMonitor && CanUsePerMonitor)
            {
                hasTags = Monitors.Any(m => !string.IsNullOrWhiteSpace(m.SelectedTagsQuery));
            }
            else
            {
                hasTags = !string.IsNullOrWhiteSpace(BuildQuery(SharedTags, SharedCustomTags));
            }

            TimeSpan span;

            if (IsExactTimeMode)
            {
                if (!TimeSpan.TryParse(ExactTime, out var exactTimeOfDay))
                {
                    StatusText = "Invalid time format. Please use HH:MM format";
                    return;
                }

                int intVal = int.TryParse(ExactIntervalValue, out int iv) ? Math.Max(1, iv) : 1;
                var (nextTime, missed) = CalculateNextExactTime(DateTime.Now, LastExactChangeTime, exactTimeOfDay, intVal, ExactIntervalUnitIndex);

                span = nextTime - DateTime.Now;
                if (span < TimeSpan.FromSeconds(1)) span = TimeSpan.FromSeconds(1);

                string unitStr = ExactIntervalUnitIndex switch { 1 => "week", 2 => "month", _ => "day" };
                if (intVal > 1) unitStr += "s";

                if (!hasTags)
                    StatusText = $"Running (Random) · Every {intVal} {unitStr} at {ExactTime}";
                else
                    StatusText = $"Running · Every {intVal} {unitStr} at {ExactTime}";

                _currentTimerDuration = span;
                IsRunning = true;
                _nextTickTime = nextTime;
                _countdownTimer.Start();
                SaveSettings();

                if (missed)
                {
                    _pendingMissedExactChange = true;
                    _ = OnTimerTickAsync();
                }

                _timer.Interval = span;
                _timer.Start();
                return;
            }
            else
            {
                if (!int.TryParse(Interval, out var value) || value <= 0)
                {
                    StatusText = "Enter a valid interval (integer > 0)";
                    return;
                }

                span = IntervalUnitIndex switch
                {
                    0 => TimeSpan.FromSeconds(value),
                    1 => TimeSpan.FromMinutes(value),
                    2 => TimeSpan.FromHours(value),
                    _ => TimeSpan.FromMinutes(value)
                };

                _timer.Interval = span;

                if (!hasTags)
                    StatusText = $"Running (Random) · Interval: {value} {UnitLabel(IntervalUnitIndex)}";
                else
                    StatusText = $"Running · Interval: {value} {UnitLabel(IntervalUnitIndex)}";
            }

            _currentTimerDuration = span;
            IsRunning = true;

            _nextTickTime = DateTime.Now + span;
            _countdownTimer.Start();

            SaveSettings();

            if (!IsExactTimeMode)
            {
                _ = OnTimerTickAsync();
            }

            _timer.Start();
        }

        private void Stop()
        {
            _wasAutoPausedByFullscreen = false;
            _networkRetryTimer?.Stop();
            _timer.Stop();
            _countdownTimer.Stop();
            CountdownText = "-- min.";
            IsRunning = false;
            StatusText = "Stopped";
            UpdateFullscreenMonitoring();
            SaveSettings();
        }

        private void RestartTimer()
        {
            if (IsRunning)
            {
                _timer.Stop();
                _countdownTimer.Stop();
                Start();
            }
        }

        public static (DateTime nextTime, bool missed) CalculateNextExactTime(
            DateTime now,
            DateTime? lastChange,
            TimeSpan timeOfDay,
            int intervalVal,
            int intervalUnit)
        {
            if (intervalVal < 1) intervalVal = 1;

            DateTime todayTarget = now.Date + timeOfDay;

            if (lastChange == null)
            {
                DateTime next = (now < todayTarget) ? todayTarget : AddExactInterval(todayTarget, intervalVal, intervalUnit);
                return (next, false);
            }

            DateTime target = lastChange.Value.Date + timeOfDay;
            if (lastChange.Value >= target)
            {
                target = AddExactInterval(target, intervalVal, intervalUnit);
            }

            if (now >= target)
            {
                DateTime nextAfterNow = target;
                while (nextAfterNow <= now)
                {
                    nextAfterNow = AddExactInterval(nextAfterNow, intervalVal, intervalUnit);
                }
                return (nextAfterNow, true);
            }
            else
            {
                return (target, false);
            }
        }

        private static DateTime AddExactInterval(DateTime baseTime, int val, int unit) => unit switch
        {
            0 => baseTime.AddDays(val),
            1 => baseTime.AddDays(val * 7),
            2 => baseTime.AddMonths(val),
            _ => baseTime.AddDays(val)
        };

        public static string NormalizeExactTime(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "12:00";
            input = input.Trim();
            if (input.Length > 5) input = input.Substring(0, 5);

            var separators = new[] { ' ', '.', ',', '-', ';', ':', '/', '\\', '_' };
            var parts = input.Split(separators, StringSplitOptions.RemoveEmptyEntries);

            int hours = 12;
            int minutes = 0;

            if (parts.Length == 1)
            {
                string p = parts[0];
                if (p.Length <= 2)
                {
                    if (int.TryParse(p, out int val))
                    {
                        hours = val;
                        minutes = 0;
                    }
                }
                else if (p.Length == 3)
                {
                    if (int.TryParse(p.Substring(0, 1), out int h) && int.TryParse(p.Substring(1, 2), out int m))
                    {
                        hours = h;
                        minutes = m;
                    }
                }
                else if (p.Length >= 4)
                {
                    // Для "1420" или "14201": первые 2 цифры — часы, следующие 2 цифры — минуты (5-я игнорируется) -> 14:20
                    if (int.TryParse(p.Substring(0, 2), out int h) && int.TryParse(p.Substring(2, 2), out int m))
                    {
                        hours = h;
                        minutes = m;
                    }
                }
            }
            else if (parts.Length >= 2)
            {
                string hStr = parts[0];
                string mStr = parts[1];
                if (mStr.Length > 2) mStr = mStr.Substring(0, 2);

                if (int.TryParse(hStr, out int h) && int.TryParse(mStr, out int m))
                {
                    hours = h;
                    minutes = m;
                }
            }

            hours = Math.Clamp(hours, 0, 23);
            minutes = Math.Clamp(minutes, 0, 59);

            return $"{hours:D2}:{minutes:D2}";
        }

        private void Skip()
        {
            if (_isBusy) return;

            if (_historyIndex >= 0 && _historyIndex < _historySnapshots.Count - 1)
            {
                _ = GoNextHistoryAsync();
                return;
            }

            _timer.Stop();
            _ = OnTimerTickAsync();
            RelayCommand.RaiseCanExecuteChanged();
        }

        // ═══════════════════════════════════════════════════════════════
        //  ОБНАРУЖЕНИЕ МОНИТОРОВ И ПРЕДПРОСМОТР
        // ═══════════════════════════════════════════════════════════════

        public void ResetSelectedMonitorSettings()
        {
            if (SelectedSettingsMonitor != null)
            {
                if (SelectedSettingsMonitor.DevicePath == "lockscreen")
                {
                    var primary = Screen.PrimaryScreen;
                    SelectedSettingsMonitor.PhysicalWidth = primary?.Bounds.Width ?? 1920;
                    SelectedSettingsMonitor.PhysicalHeight = primary?.Bounds.Height ?? 1080;
                }
                SelectedSettingsMonitor.ResetToDetected();
                SaveSettings();
                StatusText = $"{SelectedSettingsMonitor.DisplayName}: reset to {SelectedSettingsMonitor.DetectedResolutionString} ({SelectedSettingsMonitor.DetectedAspectRatioString})";
            }
        }

        private void OnMonitorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MonitorInfo.SelectedResolution)
                or nameof(MonitorInfo.SelectedAspectRatio)
                or nameof(MonitorInfo.CustomResolution)
                or nameof(MonitorInfo.CustomAspectRatio))
            {
                SaveSettings();
                return;
            }

            if (e.PropertyName == nameof(MonitorInfo.IsAccentSource) && !_isUpdatingAccentFlags && !_isLoadingSettings)
            {
                if (sender is MonitorInfo mon && !mon.IsLockScreen)
                {
                    if (mon.IsAccentSource)
                    {
                        int idx = Monitors.IndexOf(mon);
                        _windowsAccentMonitorIndex = idx >= 0 ? idx : 0;
                        _windowsAccentMonitorDevicePath = mon.DevicePath ?? "";
                        _syncWindowsAccentColor = true;
                        OnPropertyChanged(nameof(SyncWindowsAccentColor));
                        SyncMonitorAccentFlags();
                        SaveSettings();
                        SyncWindowsAccentFromCurrentDesktop();
                    }
                    else
                    {
                        // Если сняли галочку у активного монитора — выключаем синхронизацию и возвращаем прежний акцент
                        _syncWindowsAccentColor = false;
                        OnPropertyChanged(nameof(SyncWindowsAccentColor));
                        SyncMonitorAccentFlags();
                        WindowsAccentService.RestoreOriginalAccent();
                        SaveSettings();
                    }
                }
            }
        }

        private string _lastMonitorCoordSummary = "";

        private static MonitorDeviceRectInfo? MatchComMonitorByCoordinates(
            System.Drawing.Rectangle screenBounds,
            int screenIndex,
            List<MonitorDeviceRectInfo> comMonitors,
            HashSet<string> usedPaths)
        {
            // 1. Точное совпадение координат и размера прямоугольника монитора
            var exact = comMonitors.FirstOrDefault(c =>
                !usedPaths.Contains(c.DevicePath) &&
                c.HasValidRect &&
                c.Bounds == screenBounds);
            if (exact != null) return exact;

            // 2. Совпадение по левому верхнему углу (при расхождении DPI)
            var originMatch = comMonitors.FirstOrDefault(c =>
                !usedPaths.Contains(c.DevicePath) &&
                c.HasValidRect &&
                c.Bounds.Left == screenBounds.Left &&
                c.Bounds.Top == screenBounds.Top);
            if (originMatch != null) return originMatch;

            // 3. Наибольшая площадь пересечения прямоугольников
            MonitorDeviceRectInfo? bestIntersect = null;
            long bestArea = 0;
            foreach (var c in comMonitors)
            {
                if (usedPaths.Contains(c.DevicePath) || !c.HasValidRect) continue;
                var inter = System.Drawing.Rectangle.Intersect(screenBounds, c.Bounds);
                if (!inter.IsEmpty)
                {
                    long area = (long)inter.Width * inter.Height;
                    if (area > bestArea)
                    {
                        bestArea = area;
                        bestIntersect = c;
                    }
                }
            }
            if (bestIntersect != null) return bestIntersect;

            // 4. Резервное сопоставление по индексу (если у COM нет RECT)
            if (screenIndex >= 0 && screenIndex < comMonitors.Count && !usedPaths.Contains(comMonitors[screenIndex].DevicePath))
                return comMonitors[screenIndex];

            return comMonitors.FirstOrDefault(c => !usedPaths.Contains(c.DevicePath));
        }

        public void DetectMonitors()
        {
            var comMonitors = MonitorDetector.GetMonitorsWithRects();
            var screens = Screen.AllScreens;
            var activeScreenCount = screens.Length;

            // Сохраняем состояние существующих мониторов перед обновлением списка
            var existingMonitors = Monitors.ToList();
            var oldSelectedSettingsPath = SelectedSettingsMonitor?.DevicePath;
            var usedComPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var coordSummaryParts = new List<string>(activeScreenCount);

            Monitors.Clear();

            for (int i = 0; i < activeScreenCount; i++)
            {
                var screen = screens[i];
                var matchedCom = MatchComMonitorByCoordinates(screen.Bounds, i, comMonitors, usedComPaths);
                string path = matchedCom?.DevicePath ?? "";
                if (!string.IsNullOrEmpty(path))
                {
                    usedComPaths.Add(path);
                }

                coordSummaryParts.Add($"D{i + 1}:({screen.Bounds.Left},{screen.Bounds.Top} {screen.Bounds.Width}x{screen.Bounds.Height})->'{path}'");

                var mon = new MonitorInfo(path, $"Desktop {i + 1}")
                {
                    PhysicalWidth = screen.Bounds.Width,
                    PhysicalHeight = screen.Bounds.Height
                };

                // Восстанавливаем выбранные теги и историю по DevicePath (или резервно по индексу)
                var old = !string.IsNullOrEmpty(path)
                    ? existingMonitors.FirstOrDefault(m => string.Equals(m.DevicePath, path, StringComparison.OrdinalIgnoreCase))
                    : null;
                old ??= (i < existingMonitors.Count) ? existingMonitors[i] : null;

                if (old != null)
                {
                    foreach (var oldTag in old.Tags)
                    {
                        var match = mon.Tags.FirstOrDefault(t => t.Name == oldTag.Name);
                        if (match != null) match.IsSelected = oldTag.IsSelected;
                    }
                    mon.CustomTags = old.CustomTags;
                    mon.LastWallpaperPath = old.LastWallpaperPath ?? DesktopWallpaperService.GetWallpaperForMonitor(path, i);
                    mon.SelectedResolution = old.SelectedResolution;
                    mon.SelectedAspectRatio = old.SelectedAspectRatio;
                    mon.CustomResolution = old.CustomResolution;
                    mon.CustomAspectRatio = old.CustomAspectRatio;
                }
                else
                {
                    mon.ResetToDetected();
                    mon.LastWallpaperPath = DesktopWallpaperService.GetWallpaperForMonitor(path, i);
                }

                mon.PropertyChanged += OnMonitorPropertyChanged;
                Monitors.Add(mon);
            }

            var coordSummary = string.Join(" | ", coordSummaryParts);
            if (!string.Equals(_lastMonitorCoordSummary, coordSummary, StringComparison.Ordinal))
            {
                _lastMonitorCoordSummary = coordSummary;
                AppLogger.Info($"[DetectMonitors] Coordinate match: {coordSummary}");
            }

            if (Monitors.Count == 0)
            {
                var primary = Screen.PrimaryScreen;
                var mon = new MonitorInfo("", "Primary Desktop")
                {
                    PhysicalWidth = primary?.Bounds.Width ?? 1920,
                    PhysicalHeight = primary?.Bounds.Height ?? 1080,
                    LastWallpaperPath = DesktopWallpaperService.GetWallpaperForMonitor("", 0)
                };
                mon.ResetToDetected();
                mon.PropertyChanged += OnMonitorPropertyChanged;
                Monitors.Add(mon);
            }

            var primaryScreen = Screen.PrimaryScreen;
            if (primaryScreen != null && LockScreenDisplaySettings != null)
            {
                LockScreenDisplaySettings.PhysicalWidth = primaryScreen.Bounds.Width;
                LockScreenDisplaySettings.PhysicalHeight = primaryScreen.Bounds.Height;
            }

            SettingsDisplays.Clear();
            foreach (var m in Monitors)
            {
                SettingsDisplays.Add(m);
            }
            if (LockScreenDisplaySettings != null)
            {
                SettingsDisplays.Add(LockScreenDisplaySettings);
            }

            SelectedSettingsMonitor = SettingsDisplays.FirstOrDefault(m => m.DevicePath == oldSelectedSettingsPath) ?? SettingsDisplays.FirstOrDefault();
            CanUsePerMonitor = Monitors.Count > 1;
            SyncMonitorAccentFlags();
        }

        private bool _isPreloading;

        public async Task PreloadAllPreviewImagesAsync()
        {
            if (_isPreloading) return;
            _isPreloading = true;

            await Task.Run(() =>
            {
                try
                {
                    // 1. Desktop
                    var deskPath = _lastDesktopPath;
                    if (string.IsNullOrEmpty(deskPath) || !File.Exists(deskPath))
                        deskPath = DesktopWallpaperService.GetWallpaperForMonitor(null, 0);

                    if (!string.IsNullOrEmpty(deskPath) && File.Exists(deskPath))
                    {
                        _lastDesktopPath = deskPath;
                        if (!_preloadedPaths.TryGetValue("desktop", out var existing) || existing != deskPath || !_preloadedImages.ContainsKey("desktop"))
                        {
                            var bmp = LoadDashboardPreview(deskPath, GetPreviewDecodeHeightForTarget("desktop"));
                            if (bmp != null)
                            {
                                _preloadedImages["desktop"] = bmp;
                                _preloadedPaths["desktop"] = deskPath;
                            }
                        }
                    }

                    // 2. Lock screen
                    var lockPath = LastLockScreenPath;
                    if (string.IsNullOrEmpty(lockPath) || !File.Exists(lockPath))
                        lockPath = LockScreenService.GetCurrentLockScreenWallpaperPath();

                    if (!string.IsNullOrEmpty(lockPath) && File.Exists(lockPath))
                    {
                        LastLockScreenPath = lockPath;
                        if (!_preloadedPaths.TryGetValue("lockscreen", out var existingLock) || existingLock != lockPath || !_preloadedImages.ContainsKey("lockscreen"))
                        {
                            var bmp = LoadDashboardPreview(lockPath, GetPreviewDecodeHeightForTarget("lockscreen"));
                            if (bmp != null)
                            {
                                _preloadedImages["lockscreen"] = bmp;
                                _preloadedPaths["lockscreen"] = lockPath;
                            }
                        }
                    }

                    // 3. Monitors
                    for (int i = 0; i < Monitors.Count; i++)
                    {
                        string targetId = $"monitor{i}";
                        var monPath = Monitors[i].LastWallpaperPath;
                        if (string.IsNullOrEmpty(monPath) || !File.Exists(monPath))
                            monPath = DesktopWallpaperService.GetWallpaperForMonitor(Monitors[i].DevicePath, i);

                        if (!string.IsNullOrEmpty(monPath) && File.Exists(monPath))
                        {
                            Monitors[i].LastWallpaperPath = monPath;
                            if (!_preloadedPaths.TryGetValue(targetId, out var existingMon) || existingMon != monPath || !_preloadedImages.ContainsKey(targetId))
                            {
                                var bmp = LoadDashboardPreview(monPath, GetPreviewDecodeHeightForTarget(targetId));
                                if (bmp != null)
                                {
                                    _preloadedImages[targetId] = bmp;
                                    _preloadedPaths[targetId] = monPath;
                                }
                            }
                        }
                    }

                    // Моментально обновляем UI текущим изображением из RAM
                    System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                    {
                        if (SelectedPreviewTab != null && _preloadedImages.TryGetValue(SelectedPreviewTab.TargetId, out var bmp))
                        {
                            CurrentWallpaperImage = bmp;
                        }
                    });
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"PreloadAllPreviewImagesAsync error: {ex.Message}");
                }
                finally
                {
                    _isPreloading = false;
                }
            });
        }

        private void UpdateCurrentWallpaperDisplay()
        {
            if (SelectedPreviewTab == null) return;
            string targetId = SelectedPreviewTab.TargetId;

            // 1. Определение пути к файлу для выбранного экрана
            string? path = null;
            if (targetId == "desktop")
            {
                path = _lastDesktopPath ?? DesktopWallpaperService.GetWallpaperForMonitor(null, 0);
            }
            else if (targetId == "lockscreen")
            {
                path = LastLockScreenPath ?? LockScreenService.GetCurrentLockScreenWallpaperPath();
            }
            else if (targetId.StartsWith("monitor"))
            {
                if (int.TryParse(targetId.Replace("monitor", ""), out int idx) && idx >= 0 && idx < Monitors.Count)
                {
                    path = Monitors[idx].LastWallpaperPath ?? DesktopWallpaperService.GetWallpaperForMonitor(Monitors[idx].DevicePath, idx);
                }
            }

            CurrentWallpaperPath = path;

            // 2. МГНОВЕННОЕ отображение из оперативной памяти (0 мс), если кэшированный путь совпадает с актуальным
            if (_preloadedPaths.TryGetValue(targetId, out var cachedPath) && cachedPath == path &&
                _preloadedImages.TryGetValue(targetId, out var cachedImg))
            {
                CurrentWallpaperImage = cachedImg;
                return;
            }

            // Если путь не зафиксирован в кэше, но картинка уже есть в RAM
            if (_preloadedImages.TryGetValue(targetId, out var fallbackImg) && string.IsNullOrEmpty(path))
            {
                CurrentWallpaperImage = fallbackImg;
                return;
            }

            // Если картинки в RAM ещё нет или путь сменился — фоновая подгрузка без заморозки UI
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                int decodeH = GetPreviewDecodeHeightForTarget(targetId);
                _ = Task.Run(() =>
                {
                    var bmp = LoadDashboardPreview(path, decodeH);
                    if (bmp != null)
                    {
                        _preloadedImages[targetId] = bmp;
                        _preloadedPaths[targetId] = path;
                        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
                        {
                            if (SelectedPreviewTab?.TargetId == targetId)
                            {
                                CurrentWallpaperImage = bmp;
                            }
                        });
                    }
                });
            }
            else
            {
                CurrentWallpaperImage = null;
            }
        }

        private void UpdatePreviewTabs()
        {
            var oldSelection = SelectedPreviewTab?.TargetId;
            PreviewTabs.Clear();

            if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
            {
                for (int i = 0; i < Monitors.Count; i++)
                {
                    PreviewTabs.Add(new PreviewTabItem { Title = Monitors[i].DisplayName, TargetId = $"monitor{i}" });
                }
            }
            else
            {
                PreviewTabs.Add(new PreviewTabItem { Title = "Desktop", TargetId = "desktop" });
            }

            if (IsLockScreenSeparate || RandomForLockScreen)
            {
                PreviewTabs.Add(new PreviewTabItem { Title = "Lock Screen", TargetId = "lockscreen" });
            }

            if (oldSelection != null)
            {
                SelectedPreviewTab = PreviewTabs.FirstOrDefault(t => t.TargetId == oldSelection) ?? PreviewTabs.FirstOrDefault();
            }
            else
            {
                SelectedPreviewTab = PreviewTabs.FirstOrDefault();
            }

            OnPropertyChanged(nameof(IsPreviewSwitcherVisible));
            SyncPinnedTabFlags();
            SyncBrowserTargets();
        }

        /// <summary>
        /// Подбор разрешения и соотношения сторон по высшему критерию (наивысшему разрешению / количеству пикселей)
        /// среди всех дисплеев (и экрана блокировки если он не вынесен отдельно).
        /// </summary>
        public (string? aspectRatio, string? resolution) GetHighestCriteriaDisplayFilter(bool includeLockScreen = true)
        {
            var candidates = new List<MonitorInfo>(Monitors);
            if (includeLockScreen && LockScreenDisplaySettings != null)
            {
                candidates.Add(LockScreenDisplaySettings);
            }

            if (candidates.Count == 0) return (null, null);

            MonitorInfo best = candidates[0];
            long bestPixels = GetResolutionPixels(best);

            for (int i = 1; i < candidates.Count; i++)
            {
                long px = GetResolutionPixels(candidates[i]);
                if (px > bestPixels)
                {
                    bestPixels = px;
                    best = candidates[i];
                }
            }

            return (best.EffectiveAspectRatio, best.EffectiveResolution);
        }

        private static long GetResolutionPixels(MonitorInfo mon)
        {
            var effRes = mon.EffectiveResolution;
            if (!string.IsNullOrEmpty(effRes))
            {
                var parts = effRes.Split('x');
                if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h))
                {
                    return (long)w * h;
                }
                if (effRes.Contains("4K", StringComparison.OrdinalIgnoreCase) || effRes.Contains("2160", StringComparison.OrdinalIgnoreCase)) return 3840L * 2160L;
                if (effRes.Contains("2K", StringComparison.OrdinalIgnoreCase) || effRes.Contains("1440", StringComparison.OrdinalIgnoreCase)) return 2560L * 1440L;
                if (effRes.Contains("Full HD", StringComparison.OrdinalIgnoreCase) || effRes.Contains("1080", StringComparison.OrdinalIgnoreCase)) return 1920L * 1080L;
                if (effRes.Contains("720", StringComparison.OrdinalIgnoreCase)) return 1280L * 720L;
            }
            if (mon.PhysicalWidth > 0 && mon.PhysicalHeight > 0)
            {
                return (long)mon.PhysicalWidth * mon.PhysicalHeight;
            }
            return 1920L * 1080L;
        }

        // ═══════════════════════════════════════════════════════════════
        //  ОСНОВНОЙ ЦИКЛ СМЕНЫ ОБОЕВ
        // ═══════════════════════════════════════════════════════════════

        private async Task OnTimerTickAsync()
        {
            if (_isBusy) return;
            _isBusy = true;

            // Проверка конфигурации дисплеев перед каждой сменой обоев
            DetectMonitors();
            UpdateTagScopes();

            if (PauseOnFullscreen && FullscreenDetector.IsFullscreenAppRunning())
            {
                _wasAutoPausedByFullscreen = true;
                UpdateFullscreenMonitoring();
                _timer.Stop();
                _countdownTimer.Stop();
                IsRunning = false;
                CountdownText = "Paused";
                StatusText = "Paused (Game / App running)";
                IsBusy = false;
                return;
            }

            _wasAutoPausedByFullscreen = false;
            int updatedCount = 0;
            bool anyNetworkError = false;
            var tone = GetEffectiveTonePreference();

            try
            {
                var favorites = FavoritesService.GetFavorites().Where(f => !DislikedService.IsDisliked(f)).ToList();

                // ── Рабочий стол ──────────────────────────────────────
                if ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor)
                {
                    var sharedQuery = RandomForMonitors ? BuildQuery(SharedTags, SharedCustomTags) : null;

                    for (int i = 0; i < Monitors.Count; i++)
                    {
                        var mon = Monitors[i];
                        string monTargetId = $"monitor{i}";
                        if (IsTargetPinned(monTargetId))
                        {
                            AppLogger.Info($"[Pin] Skipping pinned {mon.DisplayName} ({monTargetId})");
                            continue;
                        }

                        var query = RandomForMonitors ? sharedQuery : mon.SelectedTagsQuery;
                        StatusText = $"{mon.DisplayName}: updating wallpaper…";

                        var (path, netErr) = await AcquireWallpaperAsync(
                            monTargetId, query, mon.EffectiveAspectRatio, mon.EffectiveResolution, favorites, tone);

                        if (netErr) anyNetworkError = true;
                        if (path != null)
                        {
                            DesktopWallpaperService.SetWallpaperForMonitor(mon.DevicePath, path, WallpaperFitMode);
                            mon.LastWallpaperPath = path;
                            SetPreloadedWallpaper(monTargetId, path);
                            UpdateCurrentWallpaperDisplay();
                            updatedCount++;
                        }
                    }
                }
                else
                {
                    if (IsTargetPinned("desktop"))
                    {
                        AppLogger.Info("[Pin] Skipping pinned Desktop");
                    }
                    else
                    {
                        var query = BuildQuery(SharedTags, SharedCustomTags);
                        StatusText = "Updating desktop wallpaper…";
                        bool includeLock = !(IsLockScreenSeparate || RandomForLockScreen);
                        var (highestRatio, highestRes) = GetHighestCriteriaDisplayFilter(includeLock);

                        var (path, netErr) = await AcquireWallpaperAsync(
                            "desktop", query, highestRatio, highestRes, favorites, tone);

                        if (netErr) anyNetworkError = true;
                        if (path != null)
                        {
                            DesktopWallpaperService.SetDesktopWallpaper(path, WallpaperFitMode);
                            _lastDesktopPath = path;
                            SetPreloadedWallpaper("desktop", path);
                            UpdateCurrentWallpaperDisplay();
                            updatedCount++;
                        }
                    }
                }

                // ── Экран блокировки ──────────────────────────────────
                if (IsTargetPinned("lockscreen"))
                {
                    AppLogger.Info("[Pin] Skipping pinned Lock Screen");
                }
                else if (IsLockScreenSeparate)
                {
                    var lockQuery = BuildQuery(LockScreenTags, LockScreenCustomTags);
                    StatusText = "Updating lock screen wallpaper…";
                    var lockRatio = LockScreenDisplaySettings?.EffectiveAspectRatio;
                    var lockRes = LockScreenDisplaySettings?.EffectiveResolution;

                    var (path2, netErr) = await AcquireWallpaperAsync(
                        "lockscreen", lockQuery, lockRatio, lockRes, favorites, tone);

                    if (netErr) anyNetworkError = true;
                    if (path2 != null)
                    {
                        await LockScreenService.SetLockScreenWallpaperAsync(path2);
                        LastLockScreenPath = path2;
                        SetPreloadedWallpaper("lockscreen", path2);
                        UpdateCurrentWallpaperDisplay();
                        updatedCount++;
                    }
                }
                else if (IsPerMonitor && CanUsePerMonitor)
                {
                    var idx = LockScreenMonitorIndex;
                    if (idx >= 0 && idx < Monitors.Count)
                    {
                        var mon = Monitors[idx];

                        if (RandomForLockScreen)
                        {
                            StatusText = $"Lock Screen (Random from {mon.DisplayName})…";
                            var (path, netErr) = await AcquireWallpaperAsync(
                                "lockscreen_random", mon.SelectedTagsQuery, mon.EffectiveAspectRatio, mon.EffectiveResolution, favorites, tone);

                            if (netErr) anyNetworkError = true;
                            if (path != null)
                            {
                                await LockScreenService.SetLockScreenWallpaperAsync(path);
                                LastLockScreenPath = path;
                                SetPreloadedWallpaper("lockscreen", path);
                                UpdateCurrentWallpaperDisplay();
                                updatedCount++;
                            }
                        }
                        else
                        {
                            var reusePath = mon.LastWallpaperPath;
                            if (reusePath != null && !IsTargetPinned($"monitor{idx}"))
                            {
                                StatusText = $"Lock screen <- {mon.DisplayName}…";
                                await LockScreenService.SetLockScreenWallpaperAsync(reusePath);
                                LastLockScreenPath = reusePath;
                                SetPreloadedWallpaper("lockscreen", reusePath);
                                UpdateCurrentWallpaperDisplay();
                            }
                        }
                    }
                }
                else if (RandomForLockScreen)
                {
                    var lockQuery = BuildQuery(SharedTags, SharedCustomTags);
                    StatusText = "Updating lock screen wallpaper…";
                    var lockRatio = LockScreenDisplaySettings?.EffectiveAspectRatio;
                    var lockRes = LockScreenDisplaySettings?.EffectiveResolution;

                    var (path2, netErr) = await AcquireWallpaperAsync(
                        "lockscreen", lockQuery, lockRatio, lockRes, favorites, tone);

                    if (netErr) anyNetworkError = true;
                    if (path2 != null)
                    {
                        await LockScreenService.SetLockScreenWallpaperAsync(path2);
                        LastLockScreenPath = path2;
                        SetPreloadedWallpaper("lockscreen", path2);
                        UpdateCurrentWallpaperDisplay();
                        updatedCount++;
                    }
                }
                else if (updatedCount > 0)
                {
                    string? fallbackPath = _lastDesktopPath ?? Monitors.FirstOrDefault()?.LastWallpaperPath;
                    if (fallbackPath != null)
                    {
                        StatusText = "Lock screen…";
                        await LockScreenService.SetLockScreenWallpaperAsync(fallbackPath);
                        LastLockScreenPath = fallbackPath;
                        SetPreloadedWallpaper("lockscreen", fallbackPath);
                        UpdateCurrentWallpaperDisplay();
                    }
                }

                if (anyNetworkError && updatedCount == 0 && WaitNetwork)
                {
                    StatusText = "Waiting for internet connection…";
                    _networkRetryTimer?.Start();
                    AppLogger.Warn("[OnTimerTickAsync] Deferred due to offline state; LastExactChangeTime protected.");
                }
                else
                {
                    _networkRetryTimer?.Stop();
                    if (updatedCount > 0)
                    {
                        PushCurrentSnapshotToHistory();
                        SyncWindowsAccentFromCurrentDesktop();
                        CacheService.CleanupCache(CacheService.DefaultKeepPerPrefix, GetAllProtectedHistoryPaths());
                        LastExactChangeTime = DateTime.Now;
                        _pendingMissedExactChange = false;
                        StatusText = "Wallpaper updated";
                        SaveSettings();
                    }
                    else if (!anyNetworkError && AreAllActiveTargetsPinned())
                    {
                        StatusText = "All displays are pinned";
                    }
                    else
                    {
                        StatusText = anyNetworkError ? "No internet connection" : "No matching wallpapers found";
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("OnTimerTickAsync failed", ex);
                StatusText = $"Error: {ex.Message}";
                ErrorOccurred?.Invoke(this, ex.Message);
                if (WaitNetwork && !WallhavenService.IsNetworkLikelyAvailable())
                {
                    _networkRetryTimer?.Start();
                }
            }
            finally
            {
                if (_pendingMissedExactChange && anyNetworkError && WaitNetwork)
                {
                    _currentTimerDuration = TimeSpan.FromSeconds(30);
                    _timer.Interval = _currentTimerDuration;
                    _nextTickTime = DateTime.Now + _currentTimerDuration;
                }
                else if (IsExactTimeMode && TimeSpan.TryParse(ExactTime, out var exactTimeOfDay))
                {
                    int intVal = int.TryParse(ExactIntervalValue, out int iv) ? Math.Max(1, iv) : 1;
                    var (nextTime, _) = CalculateNextExactTime(DateTime.Now, LastExactChangeTime, exactTimeOfDay, intVal, ExactIntervalUnitIndex);
                    _currentTimerDuration = nextTime - DateTime.Now;
                    if (_currentTimerDuration < TimeSpan.FromSeconds(1)) _currentTimerDuration = TimeSpan.FromSeconds(1);
                    _timer.Interval = _currentTimerDuration;
                    _nextTickTime = nextTime;
                }
                else
                {
                    _currentTimerDuration = _timer.Interval;
                    _nextTickTime = DateTime.Now + _currentTimerDuration;
                }
                _timer.Stop();

                if (IsRunning)
                {
                    _timer.Start();
                }

                IsBusy = false;
                System.Windows.Application.Current.Dispatcher.Invoke(RelayCommand.RaiseCanExecuteChanged);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  ИЗБРАННОЕ
        // ═══════════════════════════════════════════════════════════════

        private void ToggleCurrentFavorite()
        {
            if (_currentWallpaperPath == null) return;
            try
            {
                if (IsCurrentWallpaperFavorite)
                {
                    FavoritesService.AddToFavorites(_currentWallpaperPath);
                    StatusText = "Added to favorites";
                }
                else
                {
                    FavoritesService.RemoveFromFavoritesBySourcePath(_currentWallpaperPath);
                    StatusText = "Removed from favorites";
                }
                LoadFavorites();
            }
            catch (Exception ex)
            {
                StatusText = $"Error: {ex.Message}";
            }
        }

        private void SelectFavorite(FavoriteItem item)
        {
            if (item != null)
            {
                item.IsSelected = !item.IsSelected;
                RelayCommand.RaiseCanExecuteChanged();
            }
        }

        /// <summary>
        /// Энергоэффективная и легковесная загрузка миниатюр обоев без утечек памяти и без удержания файлов.
        /// Декодирует строго в размер миниатюры (240px по ширине), предотвращая чрезмерный расход RAM.
        /// </summary>
        /// <summary>
        /// Энергоэффективная и плавная загрузка превью для избранного в разрешении 480p (DecodePixelHeight = 480).
        /// </summary>
        public static BitmapImage? LoadThumbnail480p(string? path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;

            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.DecodePixelHeight = 480;
                bmp.StreamSource = fs;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to load 480p thumbnail ({path}): {ex.Message}");
                return null;
            }
        }

        public static BitmapImage? LoadThumbnail(string? path, int decodeWidth = 240) => LoadThumbnail480p(path);

        public void OpenFullWindowPreview(FavoriteItem? item)
        {
            if (item == null || !File.Exists(item.FilePath)) return;
            try
            {
                FullWindowPreviewTitle = Path.GetFileName(item.FilePath);
                FullWindowPreviewImage = LoadBitmapFromPath(item.FilePath, 0); // Максимальное разрешение
                IsPreviewInfoVisible = true;
                IsFullWindowPreviewOpen = true;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to open full window preview: {ex.Message}");
            }
        }

        public void OpenCurrentFullPreview()
        {
            string? path = null;
            if (SelectedPreviewTab != null)
            {
                if (SelectedPreviewTab.TargetId == "desktop") path = _lastDesktopPath;
                else if (SelectedPreviewTab.TargetId == "lockscreen") path = LastLockScreenPath;
                else if (SelectedPreviewTab.TargetId.StartsWith("monitor"))
                {
                    if (int.TryParse(SelectedPreviewTab.TargetId.Substring(7), out int idx) && idx < Monitors.Count)
                    {
                        path = Monitors[idx].LastWallpaperPath;
                    }
                }
            }
            path ??= _currentWallpaperPath ?? _lastDesktopPath;

            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                FullWindowPreviewTitle = Path.GetFileName(path);
                FullWindowPreviewImage = LoadBitmapFromPath(path, 0); // Максимальное разрешение
                IsPreviewInfoVisible = true;
                IsFullWindowPreviewOpen = true;
            }
        }

        public void CloseFullWindowPreview()
        {
            IsFullWindowPreviewOpen = false;
            FullWindowPreviewImage = null; // Немедленно освобождаем память из-под полноразмерного изображения!
            GC.Collect(1, GCCollectionMode.Optimized);
        }

        public void OpenCurrentOnWallhaven()
        {
            try
            {
                string? path = _currentWallpaperPath;
                if (SelectedPreviewTab != null)
                {
                    if (SelectedPreviewTab.TargetId == "desktop") path = _lastDesktopPath ?? path;
                    else if (SelectedPreviewTab.TargetId == "lockscreen") path = LastLockScreenPath ?? path;
                    else if (SelectedPreviewTab.TargetId.StartsWith("monitor"))
                    {
                        if (int.TryParse(SelectedPreviewTab.TargetId.Substring(7), out int idx) && idx >= 0 && idx < Monitors.Count)
                        {
                            path = Monitors[idx].LastWallpaperPath ?? path;
                        }
                    }
                }

                OpenWallhavenOrRevealPath(path);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to open Wallhaven page: {ex.Message}");
            }
        }

        private List<string> _loadedFavoritePaths = new();
        private bool _isLoadingFavorites;

        public Task LoadFavoritesAsync(bool forceReload = false)
        {
            if (_isLoadingFavorites) return Task.CompletedTask;
            var files = FavoritesService.GetFavorites();

            if (!forceReload && _loadedFavoritePaths.SequenceEqual(files) && FavoritesList.Count == files.Count)
            {
                if (_currentWallpaperPath != null)
                {
                    IsCurrentWallpaperFavorite = FavoritesService.IsFavorite(_currentWallpaperPath);
                }
                return Task.CompletedTask;
            }

            _isLoadingFavorites = true;
            try
            {
                FavoritesList.Clear();
                foreach (var filePath in files)
                {
                    FavoritesList.Add(new FavoriteItem
                    {
                        FilePath = filePath,
                        Thumbnail = null,
                        IsSelected = false
                    });
                }
                _loadedFavoritePaths = files;

                RebuildFavoriteRows();

                if (_currentWallpaperPath != null)
                {
                    IsCurrentWallpaperFavorite = FavoritesService.IsFavorite(_currentWallpaperPath);
                }
                RelayCommand.RaiseCanExecuteChanged();
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"LoadFavoritesAsync error: {ex.Message}");
            }
            finally
            {
                _isLoadingFavorites = false;
            }

            return Task.CompletedTask;
        }

        public void LoadFavorites()
        {
            _ = LoadFavoritesAsync(true);
        }

        private void DeleteSelectedFavorites()
        {
            var selected = FavoritesList.Where(f => f.IsSelected).ToList();
            if (selected.Count == 0) return;

            foreach (var item in selected)
            {
                FavoritesService.RemoveFromFavorites(item.FilePath);
            }

            LoadFavorites();
        }

        private void ClearAllFavorites()
        {
            int count = FavoritesList.Count > 0 ? FavoritesList.Count : FavoritesService.GetFavorites().Count;
            if (count == 0) return;

            var confirm = System.Windows.MessageBox.Show(
                $"Delete all {count} wallpaper(s) from Favorites permanently? This action cannot be undone.",
                "Clear All Favorites",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);

            if (confirm != System.Windows.MessageBoxResult.Yes)
                return;

            FavoritesService.ClearAllFavorites();
            LoadFavorites();
            StatusText = "All favorites cleared";
        }

        private void AddFromFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Image Files|*.jpg;*.jpeg;*.png;*.bmp",
                Multiselect = true,
                Title = "Select wallpapers to add to favorites"
            };

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                foreach (var file in dialog.FileNames)
                {
                    FavoritesService.AddToFavorites(file);
                }
                LoadFavorites();
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  ИСКЛЮЧЕННЫЕ ОБОИ (DISLIKED)
        // ═══════════════════════════════════════════════════════════════

        private void ToggleCurrentDisliked()
        {
            if (_currentWallpaperPath == null) return;
            try
            {
                if (IsCurrentWallpaperDisliked)
                {
                    DislikedService.AddToDisliked(_currentWallpaperPath);
                    StatusText = "Saved to Disliked list";

                    // Определяем целевой экран для изолированной смены только этих обоев
                    string? targetId = SelectedPreviewTab?.TargetId;
                    if (string.IsNullOrEmpty(targetId))
                    {
                        for (int i = 0; i < Monitors.Count; i++)
                        {
                            if (Monitors[i].LastWallpaperPath == _currentWallpaperPath)
                            {
                                targetId = $"monitor{i}";
                                break;
                            }
                        }
                        if (targetId == null && _lastDesktopPath == _currentWallpaperPath)
                            targetId = "desktop";
                        if (targetId == null && LastLockScreenPath == _currentWallpaperPath)
                            targetId = "lockscreen";
                    }

                    if (string.IsNullOrEmpty(targetId))
                    {
                        targetId = ((IsPerMonitor || RandomForMonitors) && CanUsePerMonitor) ? "monitor0" : "desktop";
                    }

                    // Запускаем асинхронную смену обоев только для указанного экрана
                    _ = ChangeWallpaperForTargetAsync(targetId);
                }
                else
                {
                    DislikedService.RemoveFromDisliked(_currentWallpaperPath);
                    StatusText = "Removed from Disliked list";
                }
                LoadDislikedList();
            }
            catch (Exception ex)
            {
                StatusText = $"Error: {ex.Message}";
            }
        }

        public async Task ChangeWallpaperForTargetAsync(string targetId)
        {
            // Ждем завершения общего таймера, если он как раз менял обои
            for (int i = 0; i < 20 && _isBusy; i++)
            {
                await Task.Delay(100);
            }

            _isBusy = true;
            var tone = GetEffectiveTonePreference();
            bool updated = false;
            bool networkErr = false;

            try
            {
                var favorites = FavoritesService.GetFavorites().Where(f => !DislikedService.IsDisliked(f)).ToList();

                if (targetId.StartsWith("monitor", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(targetId.Substring("monitor".Length), out int idx) && idx >= 0 && idx < Monitors.Count)
                    {
                        var mon = Monitors[idx];
                        var query = RandomForMonitors ? BuildQuery(SharedTags, SharedCustomTags) : mon.SelectedTagsQuery;
                        StatusText = $"{mon.DisplayName}: searching for new wallpaper…";

                        var (path, netErr) = await AcquireWallpaperAsync(
                            $"monitor{idx}", query, mon.EffectiveAspectRatio, mon.EffectiveResolution, favorites, tone);

                        networkErr = netErr;
                        if (path != null)
                        {
                            DesktopWallpaperService.SetWallpaperForMonitor(mon.DevicePath, path, WallpaperFitMode);
                            mon.LastWallpaperPath = path;
                            SetPreloadedWallpaper($"monitor{idx}", path);
                            UpdateCurrentWallpaperDisplay();
                            StatusText = $"{mon.DisplayName}: wallpaper updated";
                            updated = true;
                        }
                        else
                        {
                            StatusText = netErr ? "No internet connection" : $"{mon.DisplayName}: no matching wallpapers found";
                        }
                    }
                }
                else if (targetId.Equals("desktop", StringComparison.OrdinalIgnoreCase))
                {
                    var query = BuildQuery(SharedTags, SharedCustomTags);
                    StatusText = "Searching for new desktop wallpaper…";
                    bool includeLock = !(IsLockScreenSeparate || RandomForLockScreen);
                    var (highestRatio, highestRes) = GetHighestCriteriaDisplayFilter(includeLock);

                    var (path, netErr) = await AcquireWallpaperAsync(
                        "desktop", query, highestRatio, highestRes, favorites, tone);

                    networkErr = netErr;
                    if (path != null)
                    {
                        DesktopWallpaperService.SetDesktopWallpaper(path, WallpaperFitMode);
                        _lastDesktopPath = path;
                        SetPreloadedWallpaper("desktop", path);
                        UpdateCurrentWallpaperDisplay();
                        StatusText = "Desktop wallpaper updated";
                        updated = true;
                    }
                    else
                    {
                        StatusText = netErr ? "No internet connection" : "No matching desktop wallpapers found";
                    }
                }
                else if (targetId.Equals("lockscreen", StringComparison.OrdinalIgnoreCase))
                {
                    var query = IsLockScreenSeparate
                        ? BuildQuery(LockScreenTags, LockScreenCustomTags)
                        : BuildQuery(SharedTags, SharedCustomTags);

                    StatusText = "Searching for new lock screen wallpaper…";
                    var lockRatio = LockScreenDisplaySettings?.EffectiveAspectRatio;
                    var lockRes = LockScreenDisplaySettings?.EffectiveResolution;

                    var (path, netErr) = await AcquireWallpaperAsync(
                        "lockscreen", query, lockRatio, lockRes, favorites, tone);

                    networkErr = netErr;
                    if (path != null)
                    {
                        await LockScreenService.SetLockScreenWallpaperAsync(path);
                        LastLockScreenPath = path;
                        SetPreloadedWallpaper("lockscreen", path);
                        UpdateCurrentWallpaperDisplay();
                        StatusText = "Lock screen wallpaper updated";
                        updated = true;
                    }
                    else
                    {
                        StatusText = netErr ? "No internet connection" : "No matching lock screen wallpapers found";
                    }
                }

                if (updated)
                {
                    PushCurrentSnapshotToHistory();
                    SyncWindowsAccentFromCurrentDesktop();
                    CacheService.CleanupCache(CacheService.DefaultKeepPerPrefix, GetAllProtectedHistoryPaths());
                    SaveSettings();
                }
                else if (networkErr && WaitNetwork)
                {
                    _networkRetryTimer?.Start();
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("[MainViewModel] Error changing wallpaper for target: " + targetId, ex);
                StatusText = $"Error: {ex.Message}";
            }
            finally
            {
                _isBusy = false;
            }
        }

        public void LoadDislikedList()
        {
            DislikedList.Clear();
            var items = DislikedService.GetDislikedItems();
            foreach (var item in items)
            {
                DislikedList.Add(item);
            }

            if (_currentWallpaperPath != null)
            {
                IsCurrentWallpaperDisliked = DislikedService.IsDisliked(_currentWallpaperPath);
            }
        }

        private void RemoveDislikedItem(DislikedItem? item)
        {
            if (item != null)
            {
                DislikedService.RemoveDislikedItem(item);
                LoadDislikedList();
            }
        }

        private void OpenDislikedWindow()
        {
            LoadDislikedList();
            var win = new Views.DislikedWindow
            {
                Owner = System.Windows.Application.Current.MainWindow,
                DataContext = this
            };
            win.ShowDialog();
        }

        // ═══════════════════════════════════════════════════════════════
        //  РЕДАКТИРОВАНИЕ ТЕГОВ
        // ═══════════════════════════════════════════════════════════════

        private void UpdateTagScopes()
        {
            var oldTarget = SelectedTagScopeItem?.TargetIndex ?? 0;
            var desiredScopes = new List<TagScopeItem>();

            if (!IsPerMonitor || !CanUsePerMonitor)
            {
                desiredScopes.Add(new TagScopeItem("Shared Tags", 0));
            }

            if (IsLockScreenSeparate)
                desiredScopes.Add(new TagScopeItem("Lock Screen", 1));

            if (IsPerMonitor && CanUsePerMonitor)
            {
                for (int i = 0; i < Monitors.Count; i++)
                    desiredScopes.Add(new TagScopeItem(Monitors[i].DisplayName, 2 + i));
            }

            bool unchanged = TagScopes.Count == desiredScopes.Count;
            if (unchanged)
            {
                for (int i = 0; i < desiredScopes.Count; i++)
                {
                    if (TagScopes[i].TargetIndex != desiredScopes[i].TargetIndex ||
                        !string.Equals(TagScopes[i].DisplayName, desiredScopes[i].DisplayName, StringComparison.Ordinal))
                    {
                        unchanged = false;
                        break;
                    }
                }
            }

            if (!unchanged)
            {
                TagScopes.Clear();
                foreach (var scope in desiredScopes)
                    TagScopes.Add(scope);

                var next = TagScopes.FirstOrDefault(s => s.TargetIndex == oldTarget) ?? TagScopes[0];
                SelectedTagScopeItem = next;
            }
            else if (SelectedTagScopeItem == null && TagScopes.Count > 0)
            {
                SelectedTagScopeItem = TagScopes.FirstOrDefault(s => s.TargetIndex == oldTarget) ?? TagScopes[0];
            }

            UpdatePreviewTabs();
        }

        private void UpdateTagEditorBindings()
        {
            if (SelectedTagScopeItem == null) return;
            int targetIdx = SelectedTagScopeItem.TargetIndex;

            ObservableCollection<TagItem> targetTags;
            string targetCustomTags;

            if (targetIdx == 0)
            {
                targetTags = SharedTags;
                targetCustomTags = SharedCustomTags;
            }
            else if (targetIdx == 1)
            {
                targetTags = LockScreenTags;
                targetCustomTags = LockScreenCustomTags;
            }
            else
            {
                int monIdx = targetIdx - 2;
                if (monIdx >= 0 && monIdx < Monitors.Count)
                {
                    targetTags = Monitors[monIdx].Tags;
                    targetCustomTags = Monitors[monIdx].CustomTags;
                }
                else return;
            }

            CategoriesTree.Clear();
            var grouped = targetTags.GroupBy(t => t.Category).OrderBy(g => g.Key);

            foreach (var group in grouped)
            {
                CategoriesTree.Add(new TagCategoryItem(group.Key, group.ToList()));
            }

            CustomTagsList.Clear();
            var tags = (targetCustomTags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var tag in tags)
            {
                if (tag.Length > 0) CustomTagsList.Add(tag);
            }
        }

        private void RemoveCustomTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return;

            if (CustomTagsList.Contains(tag))
            {
                CustomTagsList.Remove(tag);
                SyncCustomTagsString();
            }
        }

        private void SyncCustomTagsString()
        {
            if (SelectedTagScopeItem == null) return;

            var str = string.Join(", ", CustomTagsList);
            int targetIdx = SelectedTagScopeItem.TargetIndex;

            if (targetIdx == 0)
                SharedCustomTags = str;
            else if (targetIdx == 1)
                LockScreenCustomTags = str;
            else
            {
                int monIdx = targetIdx - 2;
                if (monIdx >= 0 && monIdx < Monitors.Count)
                    Monitors[monIdx].CustomTags = str;
            }
            SaveSettings();
        }

        // ═══════════════════════════════════════════════════════════════
        //  ПРАВИЛА ПОЛНОЭКРАННОГО РЕЖИМА (ЧЕРНЫЙ / БЕЛЫЙ СПИСКИ)
        // ═══════════════════════════════════════════════════════════════

        private void AddBlacklistProcess()
        {
            var name = FullscreenDetector.NormalizeProcessName(NewBlacklistProcess);
            if (!string.IsNullOrWhiteSpace(name) && !FullscreenBlacklist.Contains(name))
            {
                FullscreenBlacklist.Add(name);
                NewBlacklistProcess = "";
                SyncFullscreenRules();
                SaveSettings();
                CheckFullscreenStateImmediate();
            }
        }

        private void BrowseBlacklistProcess()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
                Title = "Select Application / Game (.exe)"
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                var procName = FullscreenDetector.NormalizeProcessName(dialog.FileName);
                if (!string.IsNullOrWhiteSpace(procName) && !FullscreenBlacklist.Contains(procName))
                {
                    FullscreenBlacklist.Add(procName);
                    SyncFullscreenRules();
                    SaveSettings();
                    CheckFullscreenStateImmediate();
                }
            }
        }

        private void RemoveBlacklistProcess(string? item)
        {
            if (!string.IsNullOrWhiteSpace(item) && FullscreenBlacklist.Contains(item))
            {
                FullscreenBlacklist.Remove(item);
                SyncFullscreenRules();
                SaveSettings();
                CheckFullscreenStateImmediate();
            }
        }

        private void AddWhitelistProcess()
        {
            var name = FullscreenDetector.NormalizeProcessName(NewWhitelistProcess);
            if (!string.IsNullOrWhiteSpace(name) && !FullscreenWhitelist.Contains(name))
            {
                FullscreenWhitelist.Add(name);
                NewWhitelistProcess = "";
                SyncFullscreenRules();
                SaveSettings();
                CheckFullscreenStateImmediate();
            }
        }

        private void BrowseWhitelistProcess()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
                Title = "Select Application (.exe)"
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                var procName = FullscreenDetector.NormalizeProcessName(dialog.FileName);
                if (!string.IsNullOrWhiteSpace(procName) && !FullscreenWhitelist.Contains(procName))
                {
                    FullscreenWhitelist.Add(procName);
                    SyncFullscreenRules();
                    SaveSettings();
                    CheckFullscreenStateImmediate();
                }
            }
        }

        private void RemoveWhitelistProcess(string? item)
        {
            if (!string.IsNullOrWhiteSpace(item) && FullscreenWhitelist.Contains(item))
            {
                FullscreenWhitelist.Remove(item);
                SyncFullscreenRules();
                SaveSettings();
                CheckFullscreenStateImmediate();
            }
        }

        private void CheckFullscreenStateImmediate()
        {
            if (!PauseOnFullscreen) return;

            bool isAppRunning = FullscreenDetector.IsFullscreenAppRunning();
            if (isAppRunning)
            {
                if (IsRunning)
                {
                    _wasAutoPausedByFullscreen = true;
                    _timer.Stop();
                    _countdownTimer.Stop();
                    IsRunning = false;
                    CountdownText = "Paused";
                    StatusText = "Paused (Game / App running)";
                }
            }
            else
            {
                if (_wasAutoPausedByFullscreen)
                {
                    _wasAutoPausedByFullscreen = false;
                    StatusText = "Resuming slideshow…";
                    Start();
                }
            }
        }

        private void SyncFullscreenRules()
        {
            FullscreenDetector.SetRules(FullscreenBlacklist, FullscreenWhitelist);
        }

        // ═══════════════════════════════════════════════════════════════
        //  СОХРАНЕНИЕ / ЗАГРУЗКА НАСТРОЕК
        // ═══════════════════════════════════════════════════════════════

        public void SaveSettings()
        {
            if (_isLoadingSettings) return;

            SaveCurrentIntoActiveProfile();

            var s = new AppSettings
            {
                WaitNetwork = WaitNetwork,
                AvoidRepeats = AvoidRepeats,
                Interval = Interval,
                IntervalUnitIndex = IntervalUnitIndex,
                IsExactTimeMode = IsExactTimeMode,
                ExactTime = ExactTime,
                ExactIntervalValue = ExactIntervalValue,
                ExactIntervalUnitIndex = ExactIntervalUnitIndex,
                LastExactChangeTimeIso = LastExactChangeTime?.ToString("o"),

                IsPerMonitor = IsPerMonitor,
                IsSyncAllMonitors = IsSyncAllMonitors,
                PauseOnFullscreen = PauseOnFullscreen,
                IsLockScreenSeparate = IsLockScreenSeparate,
                LockScreenMonitorIndex = LockScreenMonitorIndex,
                StartWithWindows = StartWithWindows,
                RandomPerScreen = RandomPerScreen,
                RandomForMonitors = RandomForMonitors,
                RandomForLockScreen = RandomForLockScreen,
                RandomizeLockScreenSource = RandomizeLockScreenSource,
                WallpaperFitMode = WallpaperFitMode,
                WasRunning = IsRunning,
                ThemeMode = ThemeMode,
                LastLockScreenPath = LastLockScreenPath,
                LastDesktopPath = _lastDesktopPath,

                WallpaperSourceMode = WallpaperSourceMode,
                LocalMixPercentage = LocalMixPercentage,
                LocalFolders = LocalFolders.ToList(),
                IncludeLocalSubfolders = IncludeLocalSubfolders,

                ToneMode = ToneMode,
                ManualToneFilter = ManualToneFilter,
                DayStartTime = DayStartTime,
                DayToneFilter = DayToneFilter,
                NightStartTime = NightStartTime,
                NightToneFilter = NightToneFilter,
                AutoSwitchOnToneChange = AutoSwitchOnToneChange,

                EnableGlobalHotkeys = EnableGlobalHotkeys,
                HotkeyNextWallpaper = HotkeyNextWallpaper,
                HotkeyPreviousWallpaper = HotkeyPreviousWallpaper,
                HotkeyToggleFavorite = HotkeyToggleFavorite,
                HotkeyDislikeAndSkip = HotkeyDislikeAndSkip,
                HotkeyTogglePause = HotkeyTogglePause,

                LockScreenResolution = LockScreenDisplaySettings?.SelectedResolution ?? "Auto",
                LockScreenAspectRatio = LockScreenDisplaySettings?.SelectedAspectRatio ?? "Auto",
                LockScreenCustomResolution = LockScreenDisplaySettings?.CustomResolution ?? "",
                LockScreenCustomAspectRatio = LockScreenDisplaySettings?.CustomAspectRatio ?? "",

                SelectedSharedTags = SharedTags.Where(t => t.IsSelected).Select(t => t.Name).ToList(),
                SharedCustomTags = SharedCustomTags,
                CustomTagsList = CustomTagsList.ToList(),
                SelectedLockScreenTags = LockScreenTags.Where(t => t.IsSelected).Select(t => t.Name).ToList(),
                LockScreenCustomTags = LockScreenCustomTags,

                FullscreenBlacklist = FullscreenBlacklist.ToList(),
                FullscreenWhitelist = FullscreenWhitelist.ToList(),

                ActiveProfileName = ActiveProfileName,
                Profiles = _profiles.ToList(),
            };

            foreach (var mon in Monitors)
            {
                s.MonitorTagSettings.Add(new MonitorSettings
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

            s.FavoritesPercentage = FavoritesPercentage;
            s.DashboardPreviewQuality = SelectedPreviewQuality;
            s.SyncWindowsAccentColor = SyncWindowsAccentColor;
            s.WindowsAccentMonitorDevicePath = _windowsAccentMonitorDevicePath;
            s.WindowsAccentMonitorIndex = _windowsAccentMonitorIndex;
            s.PinnedTargets = _pinnedTargets.ToList();
            s.WallhavenApiKey = WallhavenApiKey;
            s.CategoryGeneral = CategoryGeneral;
            s.CategoryAnime = CategoryAnime;
            s.CategoryPeople = CategoryPeople;
            s.PuritySfw = PuritySfw;
            s.PuritySketchy = PuritySketchy;
            s.PurityNsfw = PurityNsfw;

            SettingsService.Save(s);
        }

        private void LoadSettings()
        {
            var s = SettingsService.Load();

            _isLoadingSettings = true;
            try
            {
                WaitNetwork = s.WaitNetwork;
                AvoidRepeats = s.AvoidRepeats;
                Interval = s.Interval;
                IntervalUnitIndex = s.IntervalUnitIndex;
                _isExactTimeMode = s.IsExactTimeMode;
                OnPropertyChanged(nameof(IsExactTimeMode));
                OnPropertyChanged(nameof(IsPeriodicIntervalMode));
                _exactTime = string.IsNullOrWhiteSpace(s.ExactTime) ? "12:00" : NormalizeExactTime(s.ExactTime);
                OnPropertyChanged(nameof(ExactTime));
                _exactIntervalValue = string.IsNullOrWhiteSpace(s.ExactIntervalValue) ? "7" : s.ExactIntervalValue;
                OnPropertyChanged(nameof(ExactIntervalValue));
                _exactIntervalUnitIndex = s.ExactIntervalUnitIndex;
                OnPropertyChanged(nameof(ExactIntervalUnitIndex));

                if (!string.IsNullOrWhiteSpace(s.LastExactChangeTimeIso) && DateTime.TryParse(s.LastExactChangeTimeIso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                {
                    LastExactChangeTime = dt.ToLocalTime();
                }

                if (LockScreenDisplaySettings != null)
                {
                    if (!string.IsNullOrEmpty(s.LockScreenResolution))
                        LockScreenDisplaySettings.SelectedResolution = s.LockScreenResolution;
                    if (!string.IsNullOrEmpty(s.LockScreenAspectRatio))
                        LockScreenDisplaySettings.SelectedAspectRatio = s.LockScreenAspectRatio;
                    if (!string.IsNullOrEmpty(s.LockScreenCustomResolution))
                        LockScreenDisplaySettings.CustomResolution = s.LockScreenCustomResolution;
                    if (!string.IsNullOrEmpty(s.LockScreenCustomAspectRatio))
                        LockScreenDisplaySettings.CustomAspectRatio = s.LockScreenCustomAspectRatio;
                }

                IsPerMonitor = s.IsPerMonitor;
                IsSyncAllMonitors = s.IsSyncAllMonitors;
                PauseOnFullscreen = s.PauseOnFullscreen;
                IsLockScreenSeparate = s.IsLockScreenSeparate;
                LockScreenMonitorIndex = s.LockScreenMonitorIndex;
                StartWithWindows = s.StartWithWindows;
                WallpaperFitMode = string.IsNullOrWhiteSpace(s.WallpaperFitMode) ? "Fill" : s.WallpaperFitMode;

                RandomPerScreen = s.RandomPerScreen;
                RandomForMonitors = s.RandomForMonitors;
                RandomForLockScreen = s.RandomForLockScreen;
                RandomizeLockScreenSource = s.RandomizeLockScreenSource;

                WallpaperSourceMode = string.IsNullOrWhiteSpace(s.WallpaperSourceMode) ? "Wallhaven" : s.WallpaperSourceMode;
                LocalMixPercentage = s.LocalMixPercentage;
                IncludeLocalSubfolders = s.IncludeLocalSubfolders;
                LocalFolders.Clear();
                if (s.LocalFolders != null)
                {
                    foreach (var folder in s.LocalFolders)
                        LocalFolders.Add(folder);
                }

                ToneMode = string.IsNullOrWhiteSpace(s.ToneMode) ? "Manual" : s.ToneMode;
                ManualToneFilter = string.IsNullOrWhiteSpace(s.ManualToneFilter) ? "Any" : s.ManualToneFilter;
                DayStartTime = string.IsNullOrWhiteSpace(s.DayStartTime) ? "07:00" : s.DayStartTime;
                DayToneFilter = string.IsNullOrWhiteSpace(s.DayToneFilter) ? "Light" : s.DayToneFilter;
                NightStartTime = string.IsNullOrWhiteSpace(s.NightStartTime) ? "20:00" : s.NightStartTime;
                NightToneFilter = string.IsNullOrWhiteSpace(s.NightToneFilter) ? "Dark" : s.NightToneFilter;
                AutoSwitchOnToneChange = s.AutoSwitchOnToneChange;
                _lastObservedScheduledTone = GetEffectiveTonePreference();

                EnableGlobalHotkeys = s.EnableGlobalHotkeys;
                _hotkeyNextWallpaper = string.IsNullOrWhiteSpace(s.HotkeyNextWallpaper) ? "Ctrl+Alt+F9" : s.HotkeyNextWallpaper;
                _hotkeyPreviousWallpaper = string.IsNullOrWhiteSpace(s.HotkeyPreviousWallpaper) ? "Ctrl+Alt+F8" : s.HotkeyPreviousWallpaper;
                _hotkeyToggleFavorite = string.IsNullOrWhiteSpace(s.HotkeyToggleFavorite) ? "Ctrl+Alt+F10" : s.HotkeyToggleFavorite;
                _hotkeyDislikeAndSkip = string.IsNullOrWhiteSpace(s.HotkeyDislikeAndSkip) ? "Ctrl+Alt+F11" : s.HotkeyDislikeAndSkip;
                _hotkeyTogglePause = string.IsNullOrWhiteSpace(s.HotkeyTogglePause) ? "Ctrl+Alt+F12" : s.HotkeyTogglePause;
                OnPropertyChanged(nameof(HotkeyNextWallpaper));
                OnPropertyChanged(nameof(HotkeyPreviousWallpaper));
                OnPropertyChanged(nameof(HotkeyToggleFavorite));
                OnPropertyChanged(nameof(HotkeyDislikeAndSkip));
                OnPropertyChanged(nameof(HotkeyTogglePause));

                FavoritesPercentage = s.FavoritesPercentage;
                _selectedPreviewQuality = string.IsNullOrWhiteSpace(s.DashboardPreviewQuality) ? "1080p (Full HD)" : s.DashboardPreviewQuality;
                OnPropertyChanged(nameof(SelectedPreviewQuality));
                _windowsAccentMonitorDevicePath = s.WindowsAccentMonitorDevicePath ?? "";
                _windowsAccentMonitorIndex = Math.Max(0, s.WindowsAccentMonitorIndex);
                _syncWindowsAccentColor = s.SyncWindowsAccentColor;
                OnPropertyChanged(nameof(SyncWindowsAccentColor));
                SyncMonitorAccentFlags();

                _pinnedTargets.Clear();
                if (s.PinnedTargets != null)
                {
                    foreach (var p in s.PinnedTargets)
                    {
                        if (!string.IsNullOrWhiteSpace(p))
                            _pinnedTargets.Add(p);
                    }
                }
                SyncPinnedTabFlags();

                _wallhavenApiKey = s.WallhavenApiKey?.Trim() ?? "";
                _categoryGeneral = s.CategoryGeneral;
                _categoryAnime = s.CategoryAnime;
                _categoryPeople = s.CategoryPeople;
                if (!_categoryGeneral && !_categoryAnime && !_categoryPeople)
                    _categoryGeneral = true;
                OnPropertyChanged(nameof(CategoryGeneral));
                OnPropertyChanged(nameof(CategoryAnime));
                OnPropertyChanged(nameof(CategoryPeople));
                OnPropertyChanged(nameof(CategorySummary));

                _puritySfw = s.PuritySfw;
                _puritySketchy = s.PuritySketchy;
                _purityNsfw = s.PurityNsfw;
                if (!_puritySfw && !_puritySketchy && !(_purityNsfw && !string.IsNullOrWhiteSpace(_wallhavenApiKey)))
                    _puritySfw = true;
                OnPropertyChanged(nameof(WallhavenApiKey));
                OnPropertyChanged(nameof(HasWallhavenApiKey));
                OnPropertyChanged(nameof(PuritySfw));
                OnPropertyChanged(nameof(PuritySketchy));
                OnPropertyChanged(nameof(PurityNsfw));
                OnPropertyChanged(nameof(PuritySummary));
                ThemeMode = string.IsNullOrWhiteSpace(s.ThemeMode) ? "System" : s.ThemeMode;
                ThemeManager.SetTheme(ThemeMode);

                SharedCustomTags = s.SharedCustomTags;
                LockScreenCustomTags = s.LockScreenCustomTags;

                if (!string.IsNullOrEmpty(s.LastLockScreenPath) && File.Exists(s.LastLockScreenPath))
                {
                    LastLockScreenPath = s.LastLockScreenPath;
                }

                if (!string.IsNullOrEmpty(s.LastDesktopPath) && File.Exists(s.LastDesktopPath))
                {
                    _lastDesktopPath = s.LastDesktopPath;
                }

                CustomTagsList.Clear();
                foreach (var tag in s.CustomTagsList)
                    CustomTagsList.Add(tag);

                FullscreenBlacklist.Clear();
                foreach (var proc in s.FullscreenBlacklist)
                    FullscreenBlacklist.Add(proc);

                FullscreenWhitelist.Clear();
                foreach (var proc in s.FullscreenWhitelist)
                    FullscreenWhitelist.Add(proc);

                SyncFullscreenRules();

                ApplySelectedTags(SharedTags, s.SelectedSharedTags);
                ApplySelectedTags(LockScreenTags, s.SelectedLockScreenTags);

                for (int i = 0; i < Monitors.Count && i < s.MonitorTagSettings.Count; i++)
                {
                    ApplySelectedTags(Monitors[i].Tags, s.MonitorTagSettings[i].SelectedTags);
                    Monitors[i].CustomTags = s.MonitorTagSettings[i].CustomTags;

                    var ms = s.MonitorTagSettings[i];
                    if (!string.IsNullOrEmpty(ms.Resolution))
                        Monitors[i].SelectedResolution = ms.Resolution;
                    if (!string.IsNullOrEmpty(ms.AspectRatio))
                        Monitors[i].SelectedAspectRatio = ms.AspectRatio;
                    if (!string.IsNullOrEmpty(ms.CustomResolution))
                        Monitors[i].CustomResolution = ms.CustomResolution;
                    if (!string.IsNullOrEmpty(ms.CustomAspectRatio))
                        Monitors[i].CustomAspectRatio = ms.CustomAspectRatio;
                    if (!string.IsNullOrEmpty(ms.LastWallpaperPath) && File.Exists(ms.LastWallpaperPath))
                        Monitors[i].LastWallpaperPath = ms.LastWallpaperPath;
                }

                _profiles.Clear();
                if (s.Profiles != null && s.Profiles.Count > 0)
                {
                    _profiles.AddRange(s.Profiles);
                }
                else
                {
                    _profiles.Add(BuildProfileFromCurrentState("Default"));
                }

                _activeProfileName = !string.IsNullOrWhiteSpace(s.ActiveProfileName) &&
                                     _profiles.Any(p => string.Equals(p.Name, s.ActiveProfileName, StringComparison.Ordinal))
                    ? s.ActiveProfileName
                    : _profiles[0].Name;
                SyncProfileNames();
                OnPropertyChanged(nameof(ActiveProfileName));
                OnPropertyChanged(nameof(EffectiveToneSummary));
            }
            finally
            {
                _isLoadingSettings = false;
            }

            DesktopWallpaperService.ApplyPosition(WallpaperFitMode);

            if (s.WasRunning)
            {
                if (PauseOnFullscreen && FullscreenDetector.IsFullscreenAppRunning())
                {
                    _wasAutoPausedByFullscreen = true;
                    UpdateFullscreenMonitoring();
                    IsRunning = false;
                    CountdownText = "Paused";
                    StatusText = "Paused (Game / App running)";
                }
                else
                {
                    Start();
                }
            }
            else
            {
                UpdateFullscreenMonitoring();
            }
        }

        private static void ApplySelectedTags(ObservableCollection<TagItem> tags, List<string> selectedNames)
        {
            foreach (var tag in tags)
                tag.IsSelected = selectedNames.Contains(tag.Name);
        }

        private static string BuildQuery(ObservableCollection<TagItem> chips, string? customTags)
        {
            var selected = chips.Where(t => t.IsSelected).Select(t => t.Name);
            var custom = (customTags ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length > 0);
            var all = selected.Concat(custom).ToList();
            if (all.Count == 0) return "";
            var chosen = all[_queryRng.Next(all.Count)];
            return chosen;
        }

        private static string UnitLabel(int idx) => idx switch
        {
            0 => "sec.",
            1 => "min.",
            2 => "hr.",
            _ => ""
        };
    }
}
