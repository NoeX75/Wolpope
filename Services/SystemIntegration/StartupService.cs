using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace Wolpope.Services.SystemIntegration
{
    /// <summary>
    /// Сервис управления автозапуском приложения вместе с Windows через HKCU Run.
    /// </summary>
    public static class StartupService
    {
        private const string AppName = "Wolpope";
        private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsStartupEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
                return key?.GetValue(AppName) != null;
            }
            catch
            {
                return false;
            }
        }

        public static void SetStartup(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (key == null) return;

                if (enable)
                {
                    var exePath = Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue(AppName, $"\"{exePath}\" --autorun");
                    }
                }
                else
                {
                    key.DeleteValue(AppName, false);
                }
            }
            catch { }
        }

        /// <summary>
        /// Гарантирует, что существующая запись автозапуска актуальна (указывает на текущий exe и содержит --autorun).
        /// </summary>
        public static void SyncStartupIfEnabled(bool shouldBeEnabled)
        {
            if (shouldBeEnabled)
            {
                SetStartup(true);
            }
            else if (IsStartupEnabled())
            {
                SetStartup(false);
            }
        }
    }
}
