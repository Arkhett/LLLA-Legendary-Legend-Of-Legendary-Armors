// The line shape of a vendor planner entry on the Today tab, shared by the vendor and farming lines.
namespace LLLA.Core
{
    /// <summary>
    /// One vendor planner line on the Today tab (Provisioner Tokens, Mystic Clovers): text, tooltip, and an optional button
    /// that counts one trade by adding 1 to each of <see cref="Keys"/> (see <see cref="TrackerState.Trade"/>).
    /// The farming session line uses the same shape; its button key is <see cref="FarmKey"/>.
    /// </summary>
    public class VendorLine
    {
        /// <summary>Line text, its tooltip, the button label and the button tooltip; a null button means none.</summary>
        public string Text, Tip, Button, ButtonTip;
        /// <summary>Label and tooltip of the button that opens the "Efficient trading" window; null means none.</summary>
        public string Shop, ShopTip;
        /// <summary>Counter keys the button adds 1 to.</summary>
        public string[] Keys = new string[0];
        /// <summary>Button key of the farming session line.</summary>
        public const string FarmKey = "farm:toggle";
        /// <summary>Button key of <see cref="Shop"/>.</summary>
        public const string ShopKey = "prov:shop";

        /// <summary>Redraw key: the line changes when this does.</summary>
        public string Signature => Text + "|" + Button + "|" + ButtonTip + "|" + Shop;
    }
}
