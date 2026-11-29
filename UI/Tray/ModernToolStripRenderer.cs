using System.Drawing;
using System.Windows.Forms;

namespace Wolpope.UI.Tray
{
    /// <summary>
    /// Рендерер темы для меню системного трея (NotifyIcon) с поддержкой светлого и темного стилей.
    /// </summary>
    public class ModernToolStripRenderer : ToolStripProfessionalRenderer
    {
        private readonly bool _isDark;

        public ModernToolStripRenderer(bool isDark = true) : base(new ModernColorTable(isDark))
        {
            _isDark = isDark;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = _isDark ? Color.FromArgb(241, 245, 249) : Color.FromArgb(15, 23, 42);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected)
            {
                var selColor = _isDark ? Color.FromArgb(45, 50, 70) : Color.FromArgb(238, 242, 246);
                using var brush = new SolidBrush(selColor);
                e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
            }
            else
            {
                base.OnRenderMenuItemBackground(e);
            }
        }
    }
}
