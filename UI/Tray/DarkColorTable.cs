using System.Drawing;
using System.Windows.Forms;

namespace Wolpope.UI.Tray
{
    /// <summary>
    /// Цветовая палитра темной темы для контекстного меню системного трея.
    /// </summary>
    public class DarkColorTable : ProfessionalColorTable
    {
        private static readonly Color _bg = Color.FromArgb(30, 30, 46);
        private static readonly Color _sel = Color.FromArgb(49, 50, 68);
        private static readonly Color _border = Color.FromArgb(69, 71, 90);

        public override Color MenuBorder => _border;
        public override Color MenuItemBorder => _sel;
        public override Color MenuItemSelected => _sel;
        public override Color MenuStripGradientBegin => _bg;
        public override Color MenuStripGradientEnd => _bg;
        public override Color MenuItemSelectedGradientBegin => _sel;
        public override Color MenuItemSelectedGradientEnd => _sel;
        public override Color MenuItemPressedGradientBegin => _sel;
        public override Color MenuItemPressedGradientEnd => _sel;
        public override Color ImageMarginGradientBegin => _bg;
        public override Color ImageMarginGradientMiddle => _bg;
        public override Color ImageMarginGradientEnd => _bg;
        public override Color ToolStripDropDownBackground => _bg;
        public override Color SeparatorDark => _border;
        public override Color SeparatorLight => _bg;
    }
}
