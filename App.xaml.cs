using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Wolpope.Services.Diagnostics;

namespace Wolpope
{
    /// <summary>
    /// Точка входа приложения Wolpope с полным логированием и защитой от падений.
    /// </summary>
    public partial class App : Application
    {
        private static Mutex? _mutex;
        private static bool _hasHandle;

        public App()
        {
            AppLogger.Info("=== Wolpope Application Initializing ===");

            // Перехват глобальных необработанных исключений
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                AppLogger.Error("CRITICAL: AppDomain UnhandledException", ex);
                MessageBox.Show(
                    $"Critical startup error:\n{ex?.Message}\n\nDetails in log:\n{AppLogger.LogPath}",
                    "Wolpope Crash",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            };

            DispatcherUnhandledException += (s, e) =>
            {
                AppLogger.Error("CRITICAL: DispatcherUnhandledException", e.Exception);
                MessageBox.Show(
                    $"Interface error:\n{e.Exception.Message}\n\nDetails in log:\n{AppLogger.LogPath}",
                    "Wolpope Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                e.Handled = true;
            };
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            AppLogger.Info("OnStartup started");
            const string mutexName = "Wolpope_App_SingleInstance_Mutex";

            try
            {
                _mutex = new Mutex(true, mutexName, out bool createdNew);
                _hasHandle = createdNew;

                if (!createdNew)
                {
                    try
                    {
                        _hasHandle = _mutex.WaitOne(TimeSpan.Zero, true);
                    }
                    catch (AbandonedMutexException)
                    {
                        AppLogger.Info("Previous instance was killed; mutex ownership acquired.");
                        _hasHandle = true;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Mutex initialization warning: {ex.Message}");
                _hasHandle = true;
            }

            if (!_hasHandle)
            {
                AppLogger.Info("Another instance is already running. Shutting down this instance.");
                MessageBox.Show(
                    "Wolpope is already running!",
                    "Wolpope",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            try
            {
                AppLogger.Info("Creating MainWindow instance...");
                var mainWindow = new MainWindow();
                AppLogger.Info("MainWindow created successfully.");

                bool isAutorun = false;
                foreach (var arg in e.Args)
                {
                    if (arg.Equals("--autorun", StringComparison.OrdinalIgnoreCase))
                    {
                        isAutorun = true;
                        break;
                    }
                }

                if (!isAutorun)
                {
                    AppLogger.Info("Showing MainWindow...");
                    mainWindow.Show();
                    mainWindow.Activate();
                    AppLogger.Info("MainWindow shown and activated.");
                }
                else
                {
                    AppLogger.Info("Started in --autorun background mode.");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to initialize or show MainWindow", ex);
                MessageBox.Show(
                    $"Failed to open application window:\n{ex.Message}\n\nLog saved to:\n{AppLogger.LogPath}",
                    "Wolpope Launch Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                Shutdown();
                return;
            }

            base.OnStartup(e);
            AppLogger.Info("OnStartup finished successfully.");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLogger.Info($"Application exiting with code {e.ApplicationExitCode}");
            try
            {
                if (_hasHandle && _mutex != null)
                {
                    _mutex.ReleaseMutex();
                }
                _mutex?.Dispose();
            }
            catch { }

            base.OnExit(e);
        }
    }
}
