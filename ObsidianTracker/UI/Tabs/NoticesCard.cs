// Today tab: the card with warnings and tips.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The Notices card at the end of the Today list: warnings and tips, redrawn only when they change.</summary>
    internal sealed class NoticesCard
    {
        private readonly FlowPanel _list;
        private readonly int _w;
        private Card _card;
        private List<Tip> _tips = new List<Tip>();
        private string _key;
        private bool _shown;

        /// <summary>A card to go at the end of <paramref name="list"/>, <paramref name="w"/> wide; added by <see cref="Attach"/>.</summary>
        public NoticesCard(FlowPanel list, int w)
        {
            _list = list;
            _w = w;
        }

        /// <summary>Adds the card again after the list was cleared.</summary>
        public void Attach()
        {
            _shown = true;
            _card = null;
            _key = null;
            Draw();
        }

        /// <summary>Shows these warnings and tips; none removes the card.</summary>
        public void Set(List<Tip> tips)
        {
            _tips = tips;
            Draw();
        }

        private void Draw()
        {
            if (!_shown) return;
            var key = string.Join("\n", _tips.Select(t => t.Id + "|" + t.Text + "|" + string.Join(";", t.Rows?.Select(r => r.Character + ":" + string.Join(",", r.Mats.Select(x => x.Mat.Name + x.Count))) ?? new string[0])));
            if (key == _key) return;
            _key = key;
            // a card redrawn on its own (not after the list was cleared) changes the list height, which sends the scrollbar to the top
            var at = _card != null ? ScrollHold.At(_list) : 0;
            _card?.Dispose();
            _card = null;
            if (at > 0) ScrollHold.Restore(_list, at);
            if (_tips.Count == 0) return;
            _card = MoreInfo.Attach(_list, _w);
            MoreInfo.Title(_card, Loc.T("today.notices"), Loc.T("today.notices.tip"));
            var w = MoreInfo.Inner(_card);
            foreach (var t in _tips)
            {
                var row = new FlowPanel
                {
                    Parent = _card, Width = w, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0),
                };
                new Label
                {
                    Parent = row, Width = row.Width - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.BodyFont,
                    Text = t.IsWarning ? Loc.F("today.warning", t.Text) : Loc.F("today.tip", t.Text), TextColor = t.IsWarning ? Theme.Warn : Theme.Info,
                };
                if (t.Rows != null) foreach (var r in t.Rows) BagLine(w, r);
            }
        }

        // One character's line under a bags tip: the name, then each material as its icon and "12 Name" (item tooltip on the icon).
        private void BagLine(int w, BagRow r)
        {
            var line = new FlowPanel
            {
                Parent = _card, Width = w, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(4, 2), OuterControlPadding = new Vector2(16, 0),
            };
            new Label { Parent = line, AutoSizeWidth = true, Height = IconSize, Font = Theme.BodyFont, Text = r.Character + ":", TextColor = Theme.TitleC, VerticalAlignment = VerticalAlignment.Middle };
            foreach (var (M, m, count) in r.Mats)
            {
                var url = ItemUi.IconUrl(M, m);
                new Image
                {
                    Parent = line, Size = new Point(IconSize, IconSize), BasicTooltipText = ItemUi.Tip(M, m),
                    Texture = string.IsNullOrEmpty(url) ? null : GameService.Content.GetRenderServiceTexture(url),
                };
                new Label { Parent = line, AutoSizeWidth = true, Height = IconSize, Font = Theme.BodyFont, Text = Text.N(count) + " " + m.Name, TextColor = Theme.Info, VerticalAlignment = VerticalAlignment.Middle };
            }
        }

        // Icon size of the materials in a bags line.
        private const int IconSize = 20;
    }
}
