// Map Gifts tab: one card per map with its gift progress, next step and the ways to get it.
// Drawn from the TrackerModel by the main window part of the module.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Map Gifts tab: one card per map with the gifts have / need bar, spare currency, lantern progress, vendor access,
    /// the next step (highlighted in the accent colour), waypoints and every way to get a gift with a check / cross status.
    /// </summary>
    internal sealed class MapGiftsView
    {
        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly FlowPanel _list;
        private readonly int _w;

        /// <summary>Builds the tab in <paramref name="parent"/>.</summary>
        public MapGiftsView(Container parent)
        {
            _root = TabShell.Create(parent, 40, 8, out _w, out _summary, out _list);
        }

        /// <summary>Rebuilds the summary badges and the map cards from the tracked sets with map gifts, <paramref name="models"/> in list order, in the first one's colours.</summary>
        public void Show(IList<TrackerModel> models)
        {
            using (SetSwap.Look(models[0])) Fill(models);
        }

        /// <summary>The badges and cards of <see cref="Show"/>: each gift counted over all <paramref name="models"/>.</summary>
        private void Fill(IList<TrackerModel> models)
        {
            var M = models[0];
            var rows = Views.MapGifts(models);
            _summary.ClearChildren();
            foreach (var r in rows)
                new Badge(r.Def.Map + "  " + Ui.Count(r.Mat.Got, r.Mat.Full), r.Mat.Left <= 0 ? Theme.Good : Theme.Warn) { Parent = _summary };
            ScrollHold.Clear(_list);

            const int labelW = 130, indent = 24;
            var inner = _w - 20;
            var valueW = inner - labelW - Ui.ColGap;
            foreach (var r in rows)
            {
                var done = r.Mat.Left <= 0;
                var card = new Card
                {
                    Parent = _list, Width = _w, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = done ? Theme.Good : Theme.Accent,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(10, 8), Hover = false,
                };
                var head = Ui.Row(card, inner);
                ItemUi.Icon(head, M, r.Mat);
                var titleW = inner - ItemUi.IconCellW - 2 * 64 - ItemUi.ButtonsW - 180 - 5 * Ui.ColGap;
                var title = Ui.Cell(head, titleW, r.Def.Map, Theme.TitleC, ItemUi.Tip(M, r.Mat), big: true);
                title.Font = Theme.SectionFont;
                title.ShowShadow = true;
                Ui.Bar(head, 180, r.Mat.Pct, done ? Theme.Good : Theme.Warn, r.Mat.Name + "  " + Ui.Count(r.Mat.Got, r.Mat.Full));
                LinkButtons.AddWp(head, r.Def.Wp, r.Def.WpName);
                LinkButtons.AddWp(head, r.Def.Wp2, r.Def.Wp2Name);
                ItemUi.Buttons(head, r.Mat);

                // The next step stands out: accent text on a tinted strip.
                var next = Ui.RowCard(card, inner, done ? Theme.Good : Theme.Accent);
                next.Background = (done ? Theme.Good : Theme.Accent) * 0.12f;
                next.Hover = false;
                Ui.SmallHead(next, labelW - 10, Loc.T("gifts.next"));
                Ui.Cell(next, valueW - 10, r.Next, done ? Theme.Good : Theme.Accent, null, big: true);

                Line(card, labelW, valueW, Loc.T("gifts.spare"), r.Spare, Theme.Text);
                Line(card, labelW, valueW, Loc.T("gifts.lanterns"), r.Lanterns, Theme.Text);
                Line(card, labelW, valueW, Loc.T("gifts.vendor"), r.Vendor, r.VendorOpen ? Theme.Good : Theme.Muted);

                Ui.SmallHead(card, inner, Loc.T("gifts.ways"));
                var mw = (inner - indent - 20 - 4 * Ui.ColGap - 64) / 2;
                foreach (var x in r.Methods)
                {
                    var ok = x.Ok;
                    var row = Ui.Row(card, inner);
                    Ui.Spacer(row, indent);
                    var tip = string.Join("\n", new[] { x.Def.How, Pre(Loc.T("gifts.cost"), x.Def.Cost), Pre(Loc.T("gifts.repeat"), x.Def.Repeat), Pre("", x.Def.Rec) }.Where(s => !string.IsNullOrEmpty(s)));
                    Ui.CheckIcon(row, ok, 20, x.Status, dimNo: true);
                    Ui.Cell(row, mw, x.Def.Name, ok ? Theme.Muted : Theme.Text, tip);
                    Ui.Cell(row, mw, x.Status, ok ? Theme.Good : Theme.Muted, tip);
                    if (!string.IsNullOrEmpty(x.Def.Link))
                    {
                        var link = x.Def.Link;
                        var b = new StandardButton { Parent = row, Text = link.Contains("wiki.guildwars2.com") ? Loc.T("links.wiki") : Loc.T("links.guide"), Width = 64, BasicTooltipText = link };
                        b.Click += (s, e) => LinkButtons.OpenLink(link);
                    }
                }
            }
        }

        /// <summary>One label / value row inside a card.</summary>
        private static void Line(Container card, int labelW, int valueW, string label, string value, Color color)
        {
            var row = Ui.Row(card, labelW + valueW + Ui.ColGap);
            Ui.SmallHead(row, labelW, label);
            Ui.Cell(row, valueW, value, color);
        }

        /// <summary><paramref name="prefix"/> plus <paramref name="s"/>, or null when <paramref name="s"/> is empty.</summary>
        private static string Pre(string prefix, string s) => string.IsNullOrEmpty(s) ? null : prefix + s;

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
