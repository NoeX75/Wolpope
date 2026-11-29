using System;
using System.IO;

namespace Wolpope.Services.Diagnostics
{
    /// <summary>
    /// Сервис логирования этапов запуска и критических ошибок.
    /// В релизной версии пишет только в AppData (%LocalAppData%\Wolpope),
    /// не создавая txt/log файлов рядом с exe или на рабочем столе.
    /// </summary>
    public static class AppLogger
    {
        private const long MaxLogBytes = 1024 * 1024; // 1 МБ максимум для активного лога
        private static readonly object _lock = new();
        private static readonly string _appDataLogPath;
        private static readonly string _oldLogPath;

        static AppLogger()
        {
            try
            {
                var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wolpope");
                Directory.CreateDirectory(appDataDir);
                _appDataLogPath = Path.Combine(appDataDir, "app.log");
                _oldLogPath = Path.Combine(appDataDir, "app.old.log");
                RotateIfNeeded();
            }
            catch
            {
                _appDataLogPath = Path.Combine(Path.GetTempPath(), "wolpope_app.log");
                _oldLogPath = Path.Combine(Path.GetTempPath(), "wolpope_app.old.log");
            }
        }

        public static string LogPath => _appDataLogPath;

        private static void RotateIfNeeded()
        {
            try
            {
                var fi = new FileInfo(_appDataLogPath);
                if (fi.Exists && fi.Length > MaxLogBytes)
                {
                    try
                    {
                        if (File.Exists(_oldLogPath))
                            File.Delete(_oldLogPath);
                        File.Move(_appDataLogPath, _oldLogPath);
                    }
                    catch
                    {
                        // Если переименование заблокировано другим процессом, усекаем текущий файл
                        File.WriteAllText(_appDataLogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [INFO] Log truncated after exceeding {MaxLogBytes / 1024} KB{Environment.NewLine}");
                    }
                }
            }
            catch { }
        }

        public static void Info(string message) => Log("INFO", message);
        public static void Warn(string message) => Log("WARN", message);
        public static void Error(string message, Exception? ex = null)
        {
            var text = ex != null ? $"{message}\n[Exception] {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}" : message;
            Log("ERROR", text);
        }

        private static void Log(string level, string message)
        {
            lock (_lock)
            {
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}";
                try
                {
                    RotateIfNeeded();
                    File.AppendAllText(_appDataLogPath, line);
                }
                catch { }
            }
        }
    }
}
