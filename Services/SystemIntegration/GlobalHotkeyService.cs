using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Input;
using Wolpope.Services.Diagnostics;

namespace Wolpope.Services.SystemIntegration
{
    public enum HotkeyAction
    {
        NextWallpaper = 1,
        PreviousWallpaper = 2,
        ToggleFavorite = 3,
        DislikeAndSkip = 4,
        TogglePause = 5
    }

    /// <summary>
    /// Сервис глобальных горячих клавиш Win32 (RegisterHotKey) с выделенным невидимым окном сообщений.
    /// Работает даже при тихом автозапуске (--autorun) в трее без показа главного окна.
    /// </summary>
    public sealed class GlobalHotkeyService : NativeWindow, IDisposable
    {
        private const int WM_HOTKEY = 0x0312;

        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_WIN = 0x0008;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Dictionary<int, HotkeyAction> _registeredIds = new();
        private bool _disposed;

        public event Action<HotkeyAction>? HotkeyPressed;

        public GlobalHotkeyService()
        {
            CreateHandle(new CreateParams());
        }

        public void UnregisterAll()
        {
            if (Handle == IntPtr.Zero) return;

            foreach (var id in _registeredIds.Keys)
            {
                try { UnregisterHotKey(Handle, id); } catch { }
            }
            _registeredIds.Clear();
        }

        public List<string> ApplyBindings(bool enabled, IReadOnlyDictionary<HotkeyAction, string> bindings)
        {
            var failed = new List<string>();
            UnregisterAll();

            if (!enabled || Handle == IntPtr.Zero)
                return failed;

            foreach (var kv in bindings)
            {
                if (string.IsNullOrWhiteSpace(kv.Value) ||
                    kv.Value.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!TryParseShortcut(kv.Value, out uint mods, out uint vk))
                {
                    failed.Add($"{kv.Key} ({kv.Value})");
                    continue;
                }

                int id = (int)kv.Key;
                if (RegisterHotKey(Handle, id, mods | MOD_NOREPEAT, vk))
                {
                    _registeredIds[id] = kv.Key;
                }
                else
                {
                    failed.Add($"{kv.Key} ({kv.Value})");
                    AppLogger.Warn($"[GlobalHotkeyService] Failed to register {kv.Key} -> {kv.Value} (err={Marshal.GetLastWin32Error()})");
                }
            }

            return failed;
        }

        public static bool TryParseShortcut(string? text, out uint modifiers, out uint virtualKey)
        {
            modifiers = 0;
            virtualKey = 0;

            if (string.IsNullOrWhiteSpace(text) || text.Equals("None", StringComparison.OrdinalIgnoreCase))
                return false;

            var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
                return false;

            string? keyPart = null;
            foreach (var p in parts)
            {
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase))
                    modifiers |= MOD_CONTROL;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                    modifiers |= MOD_ALT;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                    modifiers |= MOD_SHIFT;
                else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase) || p.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                    modifiers |= MOD_WIN;
                else
                    keyPart = p;
            }

            if (modifiers == 0 || string.IsNullOrWhiteSpace(keyPart))
                return false;

            if (Enum.TryParse<Key>(keyPart, true, out var wpfKey))
            {
                int vk = KeyInterop.VirtualKeyFromKey(wpfKey);
                if (vk > 0)
                {
                    virtualKey = (uint)vk;
                    return true;
                }
            }

            if (Enum.TryParse<Keys>(keyPart, true, out var winKey) && winKey != Keys.None)
            {
                virtualKey = (uint)winKey;
                return true;
            }

            return false;
        }

        public static string FormatWpfShortcut(ModifierKeys mods, Key key, out int modifierCount)
        {
            var tokens = new List<string>();
            modifierCount = 0;

            if (mods.HasFlag(ModifierKeys.Control)) { tokens.Add("Ctrl"); modifierCount++; }
            if (mods.HasFlag(ModifierKeys.Alt)) { tokens.Add("Alt"); modifierCount++; }
            if (mods.HasFlag(ModifierKeys.Shift)) { tokens.Add("Shift"); modifierCount++; }
            if (mods.HasFlag(ModifierKeys.Windows)) { tokens.Add("Win"); modifierCount++; }

            string keyName = key switch
            {
                >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
                >= Key.NumPad0 and <= Key.NumPad9 => $"NumPad{key - Key.NumPad0}",
                _ => key.ToString()
            };

            tokens.Add(keyName);
            return string.Join("+", tokens);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (_registeredIds.TryGetValue(id, out var action))
                {
                    HotkeyPressed?.Invoke(action);
                }
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnregisterAll();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
