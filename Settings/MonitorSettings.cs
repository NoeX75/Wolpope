using System.Collections.Generic;

namespace Wolpope.Settings
{
    /// <summary>
    /// Сохранённые настройки тегов для конкретного монитора.
    /// </summary>
    public class MonitorSettings
    {
        public List<string> SelectedTags { get; set; } = new();
        public string CustomTags { get; set; } = "";
        public string Resolution { get; set; } = "Auto";
        public string AspectRatio { get; set; } = "Auto";
        public string CustomResolution { get; set; } = "";
        public string CustomAspectRatio { get; set; } = "";
        public string? LastWallpaperPath { get; set; }
    }
}
