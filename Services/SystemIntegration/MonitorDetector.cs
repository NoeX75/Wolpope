using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Wolpope.Services.Wallpaper.Native;

namespace Wolpope.Services.SystemIntegration
{
    public sealed class MonitorDeviceRectInfo
    {
        public string DevicePath { get; }
        public Rectangle Bounds { get; }
        public bool HasValidRect { get; }

        public MonitorDeviceRectInfo(string devicePath, Rectangle bounds, bool hasValidRect)
        {
            DevicePath = devicePath;
            Bounds = bounds;
            HasValidRect = hasValidRect;
        }
    }

    /// <summary>
    /// Сервис обнаружения физических мониторов в системе.
    /// </summary>
    public static class MonitorDetector
    {
        public static List<MonitorDeviceRectInfo> GetMonitorsWithRects()
        {
            var result = new List<MonitorDeviceRectInfo>();
            try
            {
                var wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
                uint count = wallpaper.GetMonitorDevicePathCount();
                for (uint i = 0; i < count; i++)
                {
                    var path = wallpaper.GetMonitorDevicePathAt(i);
                    if (string.IsNullOrEmpty(path)) continue;

                    Rectangle bounds = Rectangle.Empty;
                    bool hasRect = false;
                    try
                    {
                        var rc = wallpaper.GetMonitorRECT(path);
                        int w = rc.Right - rc.Left;
                        int h = rc.Bottom - rc.Top;
                        if (w > 0 && h > 0)
                        {
                            bounds = new Rectangle(rc.Left, rc.Top, w, h);
                            hasRect = true;
                        }
                    }
                    catch
                    {
                        // Отключенный или виртуальный монитор может не иметь активного RECT
                    }

                    result.Add(new MonitorDeviceRectInfo(path, bounds, hasRect));
                }
            }
            catch { }
            return result;
        }

        public static List<string> GetMonitorDevicePaths()
            => GetMonitorsWithRects().Select(m => m.DevicePath).ToList();
    }
}
