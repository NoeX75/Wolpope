using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wolpope.UI.Helpers
{
    /// <summary>
    /// Контейнер (Decorator), который динамически подгоняет размеры дочерней карточки со скруглениями
    /// под точные пропорции (Aspect Ratio) отображаемых обоев и центрирует её в доступном пространстве,
    /// полностью устраняя пустые полосы вокруг обоев.
    /// </summary>
    public class AspectCard : Decorator
    {
        public static readonly DependencyProperty SourceImageProperty =
            DependencyProperty.Register(
                nameof(SourceImage),
                typeof(ImageSource),
                typeof(AspectCard),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public ImageSource? SourceImage
        {
            get => (ImageSource?)GetValue(SourceImageProperty);
            set => SetValue(SourceImageProperty, value);
        }

        public static readonly DependencyProperty DefaultAspectRatioProperty =
            DependencyProperty.Register(
                nameof(DefaultAspectRatio),
                typeof(double),
                typeof(AspectCard),
                new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double DefaultAspectRatio
        {
            get => (double)GetValue(DefaultAspectRatioProperty);
            set => SetValue(DefaultAspectRatioProperty, value);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            if (Child == null)
                return new Size(0, 0);

            double targetRatio = DefaultAspectRatio;
            if (SourceImage is BitmapSource bmp && bmp.PixelWidth > 0 && bmp.PixelHeight > 0)
            {
                targetRatio = (double)bmp.PixelWidth / bmp.PixelHeight;
            }

            if (targetRatio <= 0.05 || double.IsNaN(targetRatio) || double.IsInfinity(targetRatio))
            {
                targetRatio = 16.0 / 9.0;
            }

            double availW = constraint.Width;
            double availH = constraint.Height;

            if (double.IsInfinity(availW) && double.IsInfinity(availH))
            {
                availW = 640;
                availH = 360;
            }
            else if (double.IsInfinity(availW))
            {
                availW = availH * targetRatio;
            }
            else if (double.IsInfinity(availH))
            {
                availH = availW / targetRatio;
            }
            else
            {
                // Вписываем пропорцию targetRatio в доступную область availW x availH
                double candidateH = availW / targetRatio;
                if (candidateH <= availH)
                {
                    availH = candidateH;
                }
                else
                {
                    availW = availH * targetRatio;
                }
            }

            availW = Math.Max(60.0, availW);
            availH = Math.Max(60.0, availH);

            var fittedSize = new Size(Math.Floor(availW), Math.Floor(availH));
            Child.Measure(fittedSize);
            return fittedSize;
        }

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            if (Child != null)
            {
                Child.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
            }
            return arrangeSize;
        }
    }
}
