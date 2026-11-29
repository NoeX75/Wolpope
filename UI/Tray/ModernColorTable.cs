using System.Drawing;
using System.Windows.Forms;

namespace Wolpope.UI.Tray
{
    /// <summary>
    /// Цветовая палитра контекстного меню трея с поддержкой темного и светлого режимов.
    /// </summary>
    public class ModernColorTable : ProfessionalColorTable
    {
        private readonly bool _isDark;

        public ModernColorTable(bool isDark = true)
        {
            _isDark = isDark;
        }

        private Color Bg => _isDark ? Color.FromArgb(22, 25, 34) : Color.FromArgb(255, 255, 255);
        private Color Selected => _isDark ? Color.FromArgb(45, 50, 70) : Color.FromArgb(238, 242, 246);
        private Color Border => _isDark ? Color.FromArgb(51, 56, 76) : Color.FromArgb(226, 232, 240);

        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Selected;
        public override Color MenuItemSelected => Selected;
        public override Color MenuStripGradientBegin => Bg;
        public override Color MenuStripGradientEnd => Bg;
        public override Color MenuItemSelectedGradientBegin => Selected;
        public override Color MenuItemSelectedGradientEnd => Selected;
        public override Color MenuItemPressedGradientBegin => Selected;
        public override Color MenuItemPressedGradientEnd => Selected;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color ToolStripDropDownBackground => Bg;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Bg;
    }
}
