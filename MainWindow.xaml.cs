using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using Wolpope.Services.Diagnostics;
using Wolpope.Services.SystemIntegration;
using Wolpope.UI.Helpers;
using Wolpope.UI.Tray;
using Wolpope.ViewModels;

namespace Wolpope
{
    /// <summary>
    /// Главное окно приложения Wolpope.
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _vm;
        private TrayIconManager? _trayManager;
        private bool _isExiting;

        public MainWindow()
        {
            AppLogger.Info("MainWindow: Calling InitializeComponent...");
            InitializeComponent();
            AppLogger.Info("MainWindow: InitializeComponent completed.");

            AppLogger.Info("MainWindow: Instantiating MainViewModel...");
            _vm = new MainViewModel();
            DataContext = _vm;
            AppLogger.Info("MainWindow: MainViewModel instantiated and set as DataContext.");

            AppLogger.Info("MainWindow: Setting up tag grouping...");
            SetupTagGrouping();
            AppLogger.Info("MainWindow: Setting up Tray icon...");
            InitializeTray();

            StateChanged += (_, _) =>
            {
                if (WindowState == WindowState.Minimized)
                {
                    _vm.ReleasePreviewMemory();
                }
                else
                {
                    _ = _vm.PreloadAllPreviewImagesAsync();
                }
            };

            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                {
                    _vm.ReleasePreviewMemory();
                }
                else if (WindowState != WindowState.Minimized)
                {
                    _ = _vm.PreloadAllPreviewImagesAsync();
                }
            };

            SourceInitialized += (_, _) =>
            {
                try
                {
                    DwmHelper.SetImmersiveDarkMode(this, Wolpope.Services.Theme.ThemeManager.IsCurrentDark);
                    AppLogger.Info($"MainWindow: DWM titlebar mode set (isDark={Wolpope.Services.Theme.ThemeManager.IsCurrentDark}).");
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"DWM dark mode failed: {ex.Message}");
                }
            };
        }

        // ═══════════════════════════════════════════════════════════════
        //  ГРУППИРОВКА ТЕГОВ (CollectionViewSource)
        // ═══════════════════════════════════════════════════════════════

        private void SetupTagGrouping()
        {
            try
            {
                var sharedView = CollectionViewSource.GetDefaultView(_vm.SharedTags);
                if (sharedView != null && sharedView.GroupDescriptions.Count == 0)
                {
                    sharedView.GroupDescriptions.Add(new PropertyGroupDescription("Category"));
                }

                var lockView = CollectionViewSource.GetDefaultView(_vm.LockScreenTags);
                if (lockView != null && lockView.GroupDescriptions.Count == 0)
                {
                    lockView.GroupDescriptions.Add(new PropertyGroupDescription("Category"));
                }

                foreach (var mon in _vm.Monitors)
                {
                    var monView = CollectionViewSource.GetDefaultView(mon.Tags);
                    if (monView != null && monView.GroupDescriptions.Count == 0)
                    {
                        monView.GroupDescriptions.Add(new PropertyGroupDescription("Category"));
                    }
                }
                AppLogger.Info("Tag grouping initialized successfully.");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Error in SetupTagGrouping", ex);
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  СИСТЕМНЫЙ ТРЕЙ
        // ═══════════════════════════════════════════════════════════════

        private void InitializeTray()
        {
            try
            {
                _trayManager = new TrayIconManager(
                    _vm,
                    showWindowAction: ShowWindow,
                    exitAction: ExitApplication
                );
                AppLogger.Info("Tray manager initialized successfully.");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to initialize Tray Manager", ex);
            }
        }

        private void ShowWindow()
        {
            AppLogger.Info("Showing window from tray / action");
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void ExitApplication()
        {
            AppLogger.Info("ExitApplication called");
            _isExiting = true;
            _vm.SaveSettings();
            _vm.Dispose();
            _trayManager?.Dispose();
            System.Windows.Application.Current.Shutdown();
        }

        // ═══════════════════════════════════════════════════════════════
        //  СВОРАЧИВАНИЕ В ТРЕЙ ПРИ ЗАКРЫТИИ
        // ═══════════════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════════════
        //  ПОЛНОЭКРАННЫЙ ПРОСМОТР: ЗУМ 20% КОЛЁСИКОМ, 200% 2X КЛИК В КУРСОР, ПКМ И ЛКМ
        // ═══════════════════════════════════════════════════════════════

        private Point _dragStartPoint;
        private Point _dragStartTranslate;
        private bool _isDraggingImage;
        private Point _mouseDownPos;

        private void OnPreviewRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // ПКМ немедленно закрывает полноэкранный просмотр
            _vm.CloseFullWindowPreviewCommand.Execute(null);
            ResetPreviewTransform();
            e.Handled = true;
        }

        private void ZoomToPoint(Point mousePos, double targetScale)
        {
            double s1 = PreviewScaleTransform.ScaleX;
            double s2 = Math.Clamp(targetScale, 1.0, 3.0);

            if (s2 <= 1.02)
            {
                ResetPreviewTransform();
                return;
            }

            double cx = PreviewImageContainer.ActualWidth > 0 ? PreviewImageContainer.ActualWidth / 2.0 : ActualWidth / 2.0;
            double cy = PreviewImageContainer.ActualHeight > 0 ? PreviewImageContainer.ActualHeight / 2.0 : ActualHeight / 2.0;

            double deltaX = mousePos.X - cx;
            double deltaY = mousePos.Y - cy;

            double tx1 = PreviewTranslateTransform.X;
            double ty1 = PreviewTranslateTransform.Y;

            double tx2 = deltaX - (deltaX - tx1) * (s2 / s1);
            double ty2 = deltaY - (deltaY - ty1) * (s2 / s1);

            PreviewScaleTransform.ScaleX = s2;
            PreviewScaleTransform.ScaleY = s2;
            PreviewTranslateTransform.X = tx2;
            PreviewTranslateTransform.Y = ty2;
        }

        private void OnPreviewLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _mouseDownPos = e.GetPosition(PreviewImageContainer);

            if (e.ClickCount >= 2)
            {
                // Двойной клик: переключение между 100% и 200% с фокусом в точку курсора
                if (PreviewScaleTransform.ScaleX > 1.05)
                {
                    ResetPreviewTransform();
                }
                else
                {
                    ZoomToPoint(_mouseDownPos, 2.0); // 200% зум в точку курсора
                }
                e.Handled = true;
                return;
            }

            if (PreviewScaleTransform.ScaleX > 1.05)
            {
                _isDraggingImage = true;
                _dragStartPoint = e.GetPosition(PreviewImageContainer);
                _dragStartTranslate = new Point(PreviewTranslateTransform.X, PreviewTranslateTransform.Y);
                FullWindowPreviewOverlay.CaptureMouse();
            }
        }

        private void OnPreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isDraggingImage && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                var cur = e.GetPosition(PreviewImageContainer);
                double dx = cur.X - _dragStartPoint.X;
                double dy = cur.Y - _dragStartPoint.Y;

                PreviewTranslateTransform.X = _dragStartTranslate.X + dx;
                PreviewTranslateTransform.Y = _dragStartTranslate.Y + dy;
            }
        }

        private void OnPreviewLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_isDraggingImage)
            {
                _isDraggingImage = false;
                FullWindowPreviewOverlay.ReleaseMouseCapture();
            }

            // Одиночный клик (смещение мыши менее 4 пикселей) скрывает/показывает подсказку
            var upPos = e.GetPosition(PreviewImageContainer);
            double dist = Math.Sqrt(Math.Pow(upPos.X - _mouseDownPos.X, 2) + Math.Pow(upPos.Y - _mouseDownPos.Y, 2));
            if (dist < 4.0 && e.ClickCount < 2)
            {
                _vm.IsPreviewInfoVisible = !_vm.IsPreviewInfoVisible;
            }
        }

        private void OnPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            var mousePos = e.GetPosition(PreviewImageContainer);
            double cur = PreviewScaleTransform.ScaleX;
            double next = (e.Delta > 0) ? cur + 0.20 : cur - 0.20; // шаг по 20%
            next = Math.Round(next, 2);

            ZoomToPoint(mousePos, next);
            e.Handled = true;
        }

        private void ResetPreviewTransform()
        {
            PreviewScaleTransform.ScaleX = 1.0;
            PreviewScaleTransform.ScaleY = 1.0;
            PreviewTranslateTransform.X = 0;
            PreviewTranslateTransform.Y = 0;
            _isDraggingImage = false;
        }

        protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                if (_vm.IsFullWindowPreviewOpen)
                {
                    _vm.CloseFullWindowPreviewCommand.Execute(null);
                    ResetPreviewTransform();
                    e.Handled = true;
                    return;
                }
                if (_vm.IsWallhavenBrowserOpen)
                {
                    _vm.CloseWallhavenBrowserCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_isExiting)
            {
                base.OnClosing(e);
                return;
            }

            // Если открыт полноэкранный просмотр, закрываем только его, не сворачивая окно в трей
            if (_vm.IsFullWindowPreviewOpen)
            {
                e.Cancel = true;
                _vm.CloseFullWindowPreviewCommand.Execute(null);
                ResetPreviewTransform();
                return;
            }

            AppLogger.Info("Window close requested -> hiding to tray");
            _vm.SaveSettings();
            e.Cancel = true;
            Hide();
            _vm.ReleasePreviewMemory();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _vm.Dispose();
            _trayManager?.Dispose();
            base.OnClosed(e);
        }
    }
}
