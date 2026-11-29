using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Wolpope.Models.Catalog;

namespace Wolpope.Models
{
    /// <summary>
    /// Модель подключенного монитора с тегами, генератором поискового запроса
    /// и индивидуальными настройками разрешения и соотношения сторон.
    /// </summary>
    public class MonitorInfo : INotifyPropertyChanged
    {
        public string DevicePath { get; }
        public string DisplayName { get; }
        public bool IsLockScreen => DevicePath == "lockscreen";
        public ObservableCollection<TagItem> Tags { get; }

        private int _physicalWidth;
        public int PhysicalWidth
        {
            get => _physicalWidth;
            set
            {
                if (_physicalWidth != value)
                {
                    _physicalWidth = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DetectedResolutionString));
                    OnPropertyChanged(nameof(DetectedAspectRatioString));
                    OnPropertyChanged(nameof(DetectedResolutionTier));
                    OnPropertyChanged(nameof(DetectedSummary));
                    OnPropertyChanged(nameof(DisplayNameWithResolution));
                }
            }
        }

        private int _physicalHeight;
        public int PhysicalHeight
        {
            get => _physicalHeight;
            set
            {
                if (_physicalHeight != value)
                {
                    _physicalHeight = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DetectedResolutionString));
                    OnPropertyChanged(nameof(DetectedAspectRatioString));
                    OnPropertyChanged(nameof(DetectedResolutionTier));
                    OnPropertyChanged(nameof(DetectedSummary));
                    OnPropertyChanged(nameof(DisplayNameWithResolution));
                }
            }
        }

        public string DetectedResolutionString
        {
            get => (PhysicalWidth > 0 && PhysicalHeight > 0) ? $"{PhysicalWidth}x{PhysicalHeight}" : "1920x1080";
            set { }
        }

        public string DetectedAspectRatioString
        {
            get => DetectStandardAspectRatio(PhysicalWidth, PhysicalHeight);
            set { }
        }

        public string DetectedResolutionTier
        {
            get => DetectStandardResolutionTier(PhysicalWidth, PhysicalHeight);
            set { }
        }

        public string DetectedSummary
        {
            get => $"Detected: {DetectedResolutionString} ({DetectedAspectRatioString})";
            set { }
        }

        public string DisplayNameWithResolution
        {
            get => (PhysicalWidth > 0 && PhysicalHeight > 0)
                ? $"{DisplayName} ({DetectedResolutionString})"
                : DisplayName;
            set { }
        }

        private string _selectedResolution = "Auto";
        /// <summary>"Auto", "Any", "Full HD (1080p)", "2K (1440p)", "4K (2160p)", "Custom"</summary>
        public string SelectedResolution
        {
            get => _selectedResolution;
            set
            {
                if (_selectedResolution != value)
                {
                    _selectedResolution = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsCustomResolutionVisible));
                    OnPropertyChanged(nameof(EffectiveResolution));
                }
            }
        }

        private string _selectedAspectRatio = "Auto";
        /// <summary>"Auto", "Any", "16:9", "16:10", "21:9", "32:9", "4:3", "5:4", "9:16", "Custom"</summary>
        public string SelectedAspectRatio
        {
            get => _selectedAspectRatio;
            set
            {
                if (_selectedAspectRatio != value)
                {
                    _selectedAspectRatio = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsCustomAspectRatioVisible));
                    OnPropertyChanged(nameof(EffectiveAspectRatio));
                }
            }
        }

        private string _customResolution = "";
        public string CustomResolution
        {
            get => _customResolution;
            set
            {
                if (_customResolution != value)
                {
                    _customResolution = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EffectiveResolution));
                }
            }
        }

        private string _customAspectRatio = "";
        public string CustomAspectRatio
        {
            get => _customAspectRatio;
            set
            {
                if (_customAspectRatio != value)
                {
                    _customAspectRatio = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(EffectiveAspectRatio));
                }
            }
        }

        public bool IsCustomResolutionVisible
        {
            get => SelectedResolution == "Custom";
            set { }
        }

        public bool IsCustomAspectRatioVisible
        {
            get => SelectedAspectRatio == "Custom";
            set { }
        }

        private bool _isAccentSource;
        public bool IsAccentSource
        {
            get => _isAccentSource;
            set
            {
                if (_isAccentSource != value)
                {
                    _isAccentSource = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Фактическое соотношение сторон, отправляемое в поисковый сервис</summary>
        public string EffectiveAspectRatio
        {
            get
            {
                if (SelectedAspectRatio == "Auto" || SelectedAspectRatio.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
                    return DetectedAspectRatioString;
                if (SelectedAspectRatio == "Custom")
                    return string.IsNullOrWhiteSpace(CustomAspectRatio) ? DetectedAspectRatioString : CustomAspectRatio.Trim();
                return SelectedAspectRatio;
            }
            set { }
        }

        /// <summary>Фактическое разрешение или градация, отправляемая в поисковый сервис</summary>
        public string EffectiveResolution
        {
            get
            {
                if (SelectedResolution == "Auto" || SelectedResolution.StartsWith("Auto", StringComparison.OrdinalIgnoreCase))
                    return DetectedResolutionTier;
                if (SelectedResolution == "Custom")
                    return string.IsNullOrWhiteSpace(CustomResolution) ? DetectedResolutionString : CustomResolution.Trim();
                return SelectedResolution;
            }
            set { }
        }

        public void ResetToDetected()
        {
            SelectedResolution = "Auto";
            SelectedAspectRatio = "Auto";
            CustomResolution = DetectedResolutionString;
            CustomAspectRatio = DetectedAspectRatioString;
        }

        public static string DetectStandardAspectRatio(int width, int height)
        {
            if (width <= 0 || height <= 0) return "16:9";

            double ratio = (double)width / height;

            var targets = new (string Name, double Ratio)[]
            {
                ("16:9", 16.0 / 9.0),      // ~1.7778
                ("16:10", 16.0 / 10.0),    // 1.6
                ("21:9", 64.0 / 27.0),     // ~2.3703 / ~2.3888 (UWQHD 3440/1440, WFHD 2560/1080)
                ("32:9", 32.0 / 9.0),      // ~3.5556
                ("4:3", 4.0 / 3.0),        // ~1.3333
                ("5:4", 5.0 / 4.0),        // 1.25
                ("9:16", 9.0 / 16.0),      // ~0.5625 (Portrait)
                ("10:16", 10.0 / 16.0),    // 0.625 (Portrait)
                ("1:1", 1.0)               // Square
            };

            string closest = "16:9";
            double minDiff = double.MaxValue;

            foreach (var target in targets)
            {
                double diff = Math.Abs(ratio - target.Ratio);
                if (diff < minDiff)
                {
                    minDiff = diff;
                    closest = target.Name;
                }
            }

            return closest;
        }

        public static string DetectStandardResolutionTier(int width, int height)
        {
            if (width <= 0 || height <= 0) return "Full HD (1080p)";

            int minDim = Math.Min(width, height);
            int maxDim = Math.Max(width, height);

            if (minDim >= 2000 || maxDim >= 3800)
                return "4K (2160p)";
            if (minDim >= 1350 || maxDim >= 2500)
                return "2K (1440p)";
            return "Full HD (1080p)";
        }

        private string _customTags = "";
        /// <summary>Пользовательские теги, введённые вручную (через запятую)</summary>
        public string CustomTags
        {
            get => _customTags;
            set
            {
                if (_customTags != value)
                {
                    _customTags = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(SelectedTagsQuery));
                }
            }
        }

        /// <summary>Путь к последнему скачанному файлу обоев (для lock screen reuse)</summary>
        public string? LastWallpaperPath { get; set; }

        private static readonly Random _queryRng = new();

        /// <summary>Собираем выбранные чипы + кастомные теги и выбираем один случайный</summary>
        public string SelectedTagsQuery
        {
            get
            {
                var chips = Tags.Where(t => t.IsSelected).Select(t => t.Name);
                var custom = (CustomTags ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(s => s.Length > 0);
                var all = chips.Concat(custom).ToList();
                if (all.Count == 0) return "";
                var chosen = all[_queryRng.Next(all.Count)];
                return chosen;
            }
        }

        public MonitorInfo(string devicePath, string displayName)
        {
            DevicePath = devicePath;
            DisplayName = displayName;
            Tags = new ObservableCollection<TagItem>(WallhavenCatalog.CreateDefaultTags());

            foreach (var tag in Tags)
            {
                tag.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SelectedTagsQuery));
            }
        }

        public override string ToString() => DisplayName;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
