// 深色上下文菜单配色
using System.Drawing;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color MenuItemSelected
        {
            get { return Theme.CardHover; }
        }

        public override Color MenuItemBorder
        {
            get { return Theme.Border; }
        }

        public override Color MenuBorder
        {
            get { return Theme.Border; }
        }

        public override Color ToolStripDropDownBackground
        {
            get { return Theme.Panel; }
        }

        public override Color ImageMarginGradientBegin
        {
            get { return Theme.Panel; }
        }

        public override Color ImageMarginGradientMiddle
        {
            get { return Theme.Panel; }
        }

        public override Color ImageMarginGradientEnd
        {
            get { return Theme.Panel; }
        }

        public override Color MenuItemSelectedGradientBegin
        {
            get { return Theme.CardHover; }
        }

        public override Color MenuItemSelectedGradientEnd
        {
            get { return Theme.CardHover; }
        }

        public override Color MenuItemPressedGradientBegin
        {
            get { return Theme.Card; }
        }

        public override Color MenuItemPressedGradientEnd
        {
            get { return Theme.Card; }
        }
    }
}
