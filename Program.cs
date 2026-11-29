using System;
using System.IO;
using System.Windows;
using Wolpope.Services.Diagnostics;

namespace Wolpope
{
    /// <summary>
    /// Явная точка входа приложения с логированием с первой миллисекунды.
    /// </summary>
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                AppLogger.Info("==================================================");
                AppLogger.Info("            WOLPOPE MAIN LAUNCHED                ");
                AppLogger.Info("==================================================");
                AppLogger.Info($"Process ID: {Environment.ProcessId}");
                AppLogger.Info($"BaseDirectory: {AppDomain.CurrentDomain.BaseDirectory}");
                AppLogger.Info($"CurrentDirectory: {Environment.CurrentDirectory}");
                AppLogger.Info($"Args: [{string.Join(", ", args)}]");

                AppLogger.Info("Constructing App instance...");
                var app = new App();

                AppLogger.Info("Calling app.InitializeComponent()...");
                app.InitializeComponent();
                AppLogger.Info("app.InitializeComponent() finished.");

                AppLogger.Info("Calling app.Run()...");
                app.Run();
                AppLogger.Info("app.Run() finished.");
            }
            catch (Exception ex)
            {
                AppLogger.Error("CRITICAL FATAL EXCEPTION IN Program.Main", ex);
                MessageBox.Show(
                    $"Critical startup error in Wolpope:\n\n{ex.GetType().Name}: {ex.Message}\n\nDetails saved to log:\n{AppLogger.LogPath}",
                    "Wolpope - Critical Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
