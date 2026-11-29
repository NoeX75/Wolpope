using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wolpope.UI.Helpers
{
    /// <summary>
    /// Помощник создания динамического эффекта подсветки (Cursor Follow Glow).
    /// При наведении мыши круговой радиальный градиент строго следует за курсором мыши,
    /// обрезаясь границами скругленной кнопки (CornerRadius).
    /// </summary>
    public static class CursorGlowHelper
    {
        public static readonly DependencyProperty AttachGlowProperty =
            DependencyProperty.RegisterAttached(
                "AttachGlow",
                typeof(bool),
                typeof(CursorGlowHelper),
                new PropertyMetadata(false, OnAttachGlowChanged));

        public static bool GetAttachGlow(DependencyObject obj) => (bool)obj.GetValue(AttachGlowProperty);
        public static void SetAttachGlow(DependencyObject obj, bool value) => obj.SetValue(AttachGlowProperty, value);

        public static readonly DependencyProperty GlowRadiusProperty =
            DependencyProperty.RegisterAttached(
                "GlowRadius",
                typeof(double),
                typeof(CursorGlowHelper),
                new PropertyMetadata(70.0));

        public static double GetGlowRadius(DependencyObject obj) => (double)obj.GetValue(GlowRadiusProperty);
        public static void SetGlowRadius(DependencyObject obj, double value) => obj.SetValue(GlowRadiusProperty, value);

        public static readonly DependencyProperty TargetGlowOverlayNameProperty =
            DependencyProperty.RegisterAttached(
                "TargetGlowOverlayName",
                typeof(string),
                typeof(CursorGlowHelper),
                new PropertyMetadata("GlowOverlay"));

        public static string GetTargetGlowOverlayName(DependencyObject obj) => (string)obj.GetValue(TargetGlowOverlayNameProperty);
        public static void SetTargetGlowOverlayName(DependencyObject obj, string value) => obj.SetValue(TargetGlowOverlayNameProperty, value);

        private static void OnAttachGlowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FrameworkElement element)
            {
                if ((bool)e.NewValue)
                {
                    element.MouseMove += Element_MouseMove;
                    element.MouseEnter += Element_MouseEnter;
                }
                else
                {
                    element.MouseMove -= Element_MouseMove;
                    element.MouseEnter -= Element_MouseEnter;
                }
            }
        }

        private static void Element_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement element)
            {
                UpdateGlowPosition(element, e);
            }
        }

        private static void Element_MouseMove(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement element)
            {
                UpdateGlowPosition(element, e);
            }
        }

        private static void UpdateGlowPosition(FrameworkElement container, MouseEventArgs e)
        {
            var overlayName = GetTargetGlowOverlayName(container);
            Border? overlay = container.FindName(overlayName) as Border;
            if (overlay == null && container is Border b && b.Name == overlayName)
            {
                overlay = b;
            }

            if (overlay == null)
            {
                overlay = FindChildBorder(container, overlayName);
            }

            if (overlay == null) return;

            // Координаты мыши строго относительно самого оверлея (точно по центру острия курсора)
            Point pos = e.GetPosition(overlay);
            var glowPoint = pos;

            double radius = GetGlowRadius(container);
            if (radius <= 0) radius = 70.0;

            if (overlay.Background is not RadialGradientBrush brush || brush.IsFrozen || brush.MappingMode != BrushMappingMode.Absolute)
            {
                brush = new RadialGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute,
                    RadiusX = radius,
                    RadiusY = radius,
                    Center = glowPoint,
                    GradientOrigin = glowPoint
                };

                Color peak = GetResourceColor("GlowPeakColor", Color.FromArgb(0x75, 0xFF, 0xFF, 0xFF));
                Color mid = GetResourceColor("GlowMidColor", Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF));
                Color edge = Color.FromArgb(0x00, 0x00, 0x00, 0x00);

                brush.GradientStops.Add(new GradientStop(peak, 0.0));
                brush.GradientStops.Add(new GradientStop(mid, 0.45));
                brush.GradientStops.Add(new GradientStop(edge, 1.0));

                overlay.Background = brush;
            }
            else
            {
                brush.Center = glowPoint;
                brush.GradientOrigin = glowPoint;
                brush.RadiusX = radius;
                brush.RadiusY = radius;
            }
        }

        private static Color GetResourceColor(string key, Color fallback)
        {
            try
            {
                if (Application.Current != null && Application.Current.TryFindResource(key) is Color c)
                {
                    return c;
                }
            }
            catch { }
            return fallback;
        }

        private static Border? FindChildBorder(DependencyObject parent, string targetName)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Border b && (b.Name == targetName || string.IsNullOrEmpty(targetName)))
                {
                    return b;
                }
                var nested = FindChildBorder(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
