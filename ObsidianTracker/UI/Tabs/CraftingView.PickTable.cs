// Craft & Forge tab: the table that compares buying and making per material.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class CraftingView
    {
        private const int PickIcon = 22, PickGap = 6;
        // Other languages have longer column heads ("Schmiede/Händler").
        private static int PickColW => Loc.Lang == "en" ? 74 : 100;

        /// <summary>
        /// The per-material split, one group per cheaper way (forge, vendor, forge as a suggestion only, buy), rows by biggest saving. Each group has a title,
        /// column heads, then one row per material: icon, amount and name, price of one the cheap way,
        /// price of one the other way, saving on the whole amount.
        /// </summary>
        private void PickTable(int w, List<(BuyVsCraft.Pick Pick, long Qty)> picks)
        {
            string Way(BuyVsCraft.Pick p) => !p.MakeIt ? "buy" : p.Suggest ? "suggest" : p.Forge ? "forge" : "vendor";
            var groups = new[]
            {
                ("forge", Loc.T("crafting.group.forge")), ("vendor", Loc.T("crafting.group.vendor")),
                ("suggest", Loc.F("crafting.group.suggest", CraftStepsWindow.Pct(BuyVsCraft.SureMargin))), ("buy", Loc.T("crafting.group.buy")),
            };
            foreach (var (way, title) in groups)
            {
                var rows = picks.Where(x => Way(x.Pick) == way).OrderByDescending(x => x.Qty * System.Math.Abs(x.Pick.Buy - x.Pick.Make)).ToList();
                if (rows.Count == 0) continue;
                Ui.SectionLabel(_detail, w, title);

                // Column heads: the cheap way first, then the way it beats.
                var others = rows.Select(x => x.Pick.MakeIt ? "buy" : (x.Pick.Forge ? "forge" : "vendor")).Distinct().ToList();
                var other = others.Count == 1 ? others[0] : "forge/vendor";
                var cols = new FlowPanel { Parent = _detail, Width = w, Height = 18, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(PickGap, 0), OuterControlPadding = new Vector2(4, 0) };
                var nameW = w - 8 - ItemUi.MarkW - PickIcon - 5 * PickGap - 3 * PickColW;
                ColHead(cols, ItemUi.MarkW + PickGap + PickIcon + PickGap + nameW, Loc.T("crafting.col.material"));
                ColHead(cols, PickColW, Loc.F("crafting.col.one", way == "suggest" ? Loc.T("crafting.way.forge") : WayCap(way)));
                ColHead(cols, PickColW, Loc.F("crafting.col.one", WayCap(other)));
                ColHead(cols, PickColW, way == "forge" || way == "suggest" ? Loc.T("crafting.col.avg") : Loc.T("crafting.col.save"));

                for (var i = 0; i < rows.Count; i++)
                {
                    var (p, qty) = rows[i];
                    var row = new Card
                    {
                        Parent = _detail, Width = w, HeightSizingMode = SizingMode.AutoSize, Background = i % 2 == 0 ? Theme.Card : Theme.RowAlt,
                        FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(PickGap, 0), OuterControlPadding = new Vector2(4, 3),
                        BasicTooltipText = ItemUi.Tip(_model, p.Mat, _needs.InPiece(p.Mat.Key)),
                    };
                    var url = ItemUi.IconUrl(_model, p.Mat);
                    ItemUi.PriceMark(row, _model, p.Mat, PickIcon);
                    new Image { Parent = row, Size = new Point(PickIcon, PickIcon), Texture = url == null ? null : GameService.Content.GetRenderServiceTexture(url), BasicTooltipText = row.BasicTooltipText };
                    new Label
                    {
                        Parent = row, Width = nameW, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, BasicTooltipText = row.BasicTooltipText,
                        Text = Theme.Wrap(Theme.SmallFont, Core.Text.N(qty) + " x " + p.Mat.Name, nameW - 2),
                        TextColor = ItemUi.RarityColor(ItemUi.ItemOf(_model, p.Mat)?.Rarity),
                    };
                    Ui.CoinCell(row, PickColW, (long)System.Math.Round(p.MakeIt ? p.Make : p.Buy));
                    Ui.CoinCell(row, PickColW, (long)System.Math.Round(p.MakeIt ? p.Buy : p.Make));
                    Ui.CoinCell(row, PickColW, (long)System.Math.Round(qty * System.Math.Abs(p.Buy - p.Make)));
                }
            }
        }

        private static string WayCap(string s) =>
            s == "forge" ? Loc.T("crafting.way.forge") : s == "vendor" ? Loc.T("crafting.way.vendor") : s == "buy" ? Loc.T("crafting.way.buy") : Loc.T("crafting.way.either");

        private static void ColHead(Container parent, int width, string text) =>
            new Label { Parent = parent, Width = width, Height = 18, Text = text, Font = Theme.TinyFont, TextColor = Theme.Head, VerticalAlignment = VerticalAlignment.Bottom };
    }
}
