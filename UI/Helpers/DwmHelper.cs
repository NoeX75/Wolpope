using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Wolpope.UI.Helpers
{
    /// <summary>
    /// Вспомогательный класс для управления DWM (Desktop Window Manager) в Windows 10/11.
    /// </summary>
    public static class DwmHelper
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        /// <summary>
        /// Включает или выключает тёмный заголовок окна для WPF Window.
        /// </summary>
        public static void SetImmersiveDarkMode(Window? window, bool isDark)
        {
            if (window == null) return;
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int value = isDark ? 1 : 0;
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
                }
            }
            catch { }
        }

        public static void EnableImmersiveDarkMode(Window window)
        {
            SetImmersiveDarkMode(window, true);
        }
    }
}
