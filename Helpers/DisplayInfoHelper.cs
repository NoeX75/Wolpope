using System;
using System.Collections.Generic;
using System.Management;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Helpers
{
    /// <summary>
    /// Сервис определения физических характеристик мониторов (диагональ в дюймах из EDID через WMI).
    /// </summary>
    public static class DisplayInfoHelper
    {
        private static readonly Dictionary<int, double> _monitorDiagonals = new();
        private static bool _initialized;

        public static double GetMonitorDiagonal(int monitorIndex)
        {
            EnsureInitialized();
            if (_monitorDiagonals.TryGetValue(monitorIndex, out var diag))
                return diag;
            return 0;
        }

        private static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams");
                int idx = 0;
                foreach (ManagementObject mo in searcher.Get())
                {
                    var h = Convert.ToDouble(mo["MaxHorizontalImageSize"]);
                    var v = Convert.ToDouble(mo["MaxVerticalImageSize"]);
                    if (h > 0 && v > 0)
                    {
                        double diagCm = Math.Sqrt(h * h + v * v);
                        double diagInches = diagCm / 2.54;
                        _monitorDiagonals[idx] = Math.Round(diagInches, 1);
                        AppLogger.Info($"[DisplayInfoHelper] Monitor {idx}: {h}x{v} cm -> {diagInches:F1} inches");
                    }
                    idx++;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"[DisplayInfoHelper] Failed to read monitor EDID: {ex.Message}");
            }
        }
    }
}
