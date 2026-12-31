// Today tab: the info card with the vendor planner lines.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The info card of the Today list: vendor planner lines (Provisioner Tokens, Mystic Clovers).</summary>
    internal sealed class VendorCard
    {
        private readonly FlowPanel _list;
        private readonly int _w;
        private readonly Action<string[]> _onTrade;
        private Card _card;
        private IList<VendorLine> _vendors;
        private string _key;

        /// <summary>A card for <paramref name="list"/>, <paramref name="w"/> wide; a line's button calls <paramref name="onTrade"/> with its keys.</summary>
        public VendorCard(FlowPanel list, int w, Action<string[]> onTrade)
        {
            _list = list;
            _w = w;
            _onTrade = onTrade;
        }

        /// <summary>Adds the card again after the list was cleared.</summary>
        public void Attach()
        {
            _card = MoreInfo.Attach(_list, _w);
            _key = null;
            Draw();
        }

        /// <summary>Shows these lines; null shows that they come with the first update.</summary>
        public void Set(IList<VendorLine> vendors)
        {
            _vendors = vendors;
            Draw();
        }

        // Fills the info card; redraws only when what it shows changed.
        private void Draw()
        {
            if (_card == null) return;
            var key = _vendors == null ? "" : string.Join("|", _vendors.Select(v => v.Signature));
            if (key == _key) return;
            _key = key;
            _card.ClearChildren();
            if (_vendors == null)
            {
                MoreInfo.Lines(_card, Loc.T("today.afterFirst"), Theme.Muted);
                return;
            }
            foreach (var v in _vendors)
            {
                // "Provisioner Tokens: 252 held | ..." -> title "Provisioner Tokens", then one line per piece
                var text = v.Text ?? "";
                int colon = text.IndexOf(':'), paren = text.IndexOf('(');
                if (colon > 0 && colon <= 30 && (paren < 0 || paren > colon))
                {
                    MoreInfo.Title(_card, text.Substring(0, colon), v.Tip);
                    text = text.Substring(colon + 1).Trim();
                }
                MoreInfo.Lines(_card, text, Theme.Text, v.Tip);
                if (v.Button == null && v.Shop == null) continue;
                var row = MoreInfo.Row(_card);
                if (v.Button != null) Button(row, v.Button, v.ButtonTip, v.Keys);
                if (v.Shop != null) Button(row, v.Shop, v.ShopTip, new[] { VendorLine.ShopKey });
            }
        }

        private void Button(Container row, string text, string tip, string[] keys) =>
            new StandardButton { Parent = row, Text = text, Width = Ui.FitW(text, 180), BasicTooltipText = Ui.Tip(tip) }.Click += (s, e) => _onTrade(keys);
    }
}
