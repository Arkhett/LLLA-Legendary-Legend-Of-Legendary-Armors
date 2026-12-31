// Craft & Forge tab: the detail of the selected part, with its recipe and gold figures.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    internal sealed partial class CraftingView
    {
        private void Detail(RecipeNode n)
        {
            var w = _detailW - Ui.ScrollW - 8;
            DetailHead(w, n);

            var path = _selected;
            if (n.Parts.Count > 0)
            {
                Section(w, n.Parts.All(p => p.Alt) ? Loc.T("crafting.another") : Loc.T("crafting.recipe"));
                for (var i = 0; i < n.Parts.Count; i++) PartRow(w, n.Parts[i], path + "/" + i);
            }

            // Money: what buying every tradable material takes, and what the cheaper way per material saves.
            var mats = RecipeTree.WithLowTiers(_model.Mats, _model.Cat);
            var own = _own.Value;
            var scratch = RecipeTree.Cost(n, mats);
            var cost = own ? RecipeTree.Cost(n, mats, useOwn: true, held: Tracker.Held(_model.Acc)) : scratch;
            if (scratch.Buy > 0 || scratch.Unpriced.Count > 0)
            {
                Section(w, Loc.T("crafting.gold"));
                if (own) Line(w, Loc.T("crafting.ownOn"), Theme.Muted);
                var picks = Picks(n, mats, own).ToList();
                if (own && cost.Buy <= 0 && cost.Unpriced.Count == 0)
                    Line(w, Loc.T("crafting.holdAll"), Theme.Good);
                else if (!n.Made.Any() && picks.Count == 1)
                    OneMaterial(w, picks[0].Pick);
                else if (cost.Buy > 0)
                    WholeRecipe(w, n, mats, own, scratch, picks);
                if (cost.Unpriced.Count > 0)
                    Line(w, Loc.F("crafting.unpriced", string.Join(", ", cost.Unpriced.OrderBy(s => s))), Theme.Muted);
                if (path == "" && !own && !_model.Req.Set.Weightless) Line(w, _model.Req.ArcanumSlots.Count > 0 ? Loc.T("crafting.set.arcanum") : Loc.T("crafting.set"), Theme.Muted);
            }
            else if (n.Craftsman) Line(w, Loc.T("crafting.master"), Theme.Text);
        }

        /// <summary>Icon, name, "Step by step" button, amount held and notes of the selected part.</summary>
        private void DetailHead(int w, RecipeNode n)
        {
            var M = _model;
            var head = new Panel { Parent = _detail, Width = w, Height = BigIcon + 4 };
            // A recipe (promotion, forge or crafting) shows the icon of the item it makes.
            var shown = n.Alt && n.For != null ? n.For : n;
            var url = IconUrl(shown);
            if (url != null) CopyIcon(head, shown, Point.Zero, BigIcon, url);
            var tx = url != null ? BigIcon + 10 : 0;
            // A piece without a recipe (Prismatic Champion's Regalia) has no steps to plan.
            var stepsW = n.HasPlan ? Ui.FitW(Loc.T("craftsteps.title"), 120) : 0;
            if (n.HasPlan)
            {
                var steps = new StandardButton
                {
                    Parent = head, Text = Loc.T("craftsteps.title"), Width = stepsW, Location = new Point(w - stepsW, 0),
                    BasicTooltipText = Ui.Tip(Loc.T("crafting.steps.tip")),
                };
                steps.Click += (s, e) => _steps.Show(n, url, RecipeTree.WithLowTiers(M.Mats, M.Cat), NameColor(shown), M);
            }
            new Label { Parent = head, Location = new Point(tx, 0), Size = new Point(w - tx - stepsW - 8, 26), Text = n.Name, Font = Theme.SectionFont, TextColor = n.Alt ? Theme.Info : NameColor(n), ShowShadow = true };
            var have = HaveText(n);
            if (have != "") new Label { Parent = head, Location = new Point(tx, 28), Size = new Point(w - tx, 20), Text = have, Font = Theme.SmallFont, TextColor = HaveColor(n) };

            if (!string.IsNullOrEmpty(n.Where)) Line(w, Loc.F("crafting.madeAt", Words.Where(n.Where)), Theme.Accent);
            if (!string.IsNullOrEmpty(n.Note)) Line(w, n.Note, Theme.Muted);
            if (n.Key != null && M.ByKey.TryGetValue(n.Key, out var mat) && !string.IsNullOrEmpty(mat.Def.How)) Line(w, mat.Def.How, Theme.Muted);
        }

        /// <summary>Gold section of a single material: its two prices and the saving on one.</summary>
        private void OneMaterial(int w, BuyVsCraft.Pick p)
        {
            var forge = p.Forge;
            var way = forge ? Loc.F("crafting.forgeOne", p.FromTier) : Loc.T("crafting.vendorOne");
            SubHead(w, forge ? Loc.T("crafting.only.forge") : Loc.T("crafting.only.vendor"));
            CoinLine(w, Loc.F("crafting.buyOne", Prices.Word), p.Buy, p.MakeIt ? Theme.Text : Theme.Good);
            CoinLine(w, way, p.Make, p.MakeIt ? Theme.Good : Theme.Text);
            CoinLine(w, p.MakeIt ? (forge ? Loc.T("crafting.saves.forge") : Loc.T("crafting.saves.vendor")) : Loc.T("crafting.saves.buy"),
                     System.Math.Abs(p.Buy - p.Make), Theme.Good, big: true);
            if (p.Suggest)
                Line(w, Loc.F("crafting.under", CraftStepsWindow.Pct(BuyVsCraft.SureMargin)), Theme.Muted);
            if (forge)
            {
                var tier = CraftSteps.TierOf(p.Mat.Key);
                Line(w, (BuyVsCraft.Stones(tier) == 1 ? Loc.F("crafting.stones.one", BuyVsCraft.Stones(tier), CraftStepsWindow.ShardTail()) : Loc.F("crafting.stones", BuyVsCraft.Stones(tier), CraftStepsWindow.ShardTail())), Theme.Muted);
                if (p.MakeIt) Line(w, CraftStepsWindow.GoldVsMaterials, Theme.Muted);
            }
        }

        /// <summary>
        /// Gold section of a recipe: making one against buying it, then all materials bought against the cheapest way for each.
        /// <paramref name="scratch"/> is the cost with nothing held.
        /// </summary>
        private void WholeRecipe(int w, RecipeNode n, List<MaterialRow> mats, bool own, (double Buy, double Best, HashSet<string> Unpriced) scratch, List<(BuyVsCraft.Pick Pick, long Qty)> picks)
        {
            // A recipe with a fixed output: what one made costs against buying it ready-made. Only this item, not its materials.
            var item = n.Alt && n.For?.Key != null ? mats.FirstOrDefault(m => m.Key == n.For.Key) : null;
            // Make or buy compares one made from scratch, whatever is held.
            if (item?.Buy != null && n.Makes > 0 && n.Upper == 0 && scratch.Unpriced.Count == 0)
            {
                var one = scratch.Buy / (n.Makes * n.Chance);
                var makeIt = one < item.Buy.Value;
                SubHead(w, Loc.T("crafting.only.make"));
                CoinLine(w, Loc.T("crafting.makeOne"), one, makeIt ? Theme.Good : Theme.Text);
                CoinLine(w, Loc.F("crafting.buyReady", Prices.Word), item.Buy.Value, makeIt ? Theme.Text : Theme.Good);
                CoinLine(w, makeIt ? Loc.T("crafting.saves.make") : Loc.T("crafting.saves.buyIt"), System.Math.Abs(item.Buy.Value - one), Theme.Good, big: true);
            }

            // The whole recipe: every sub material bought, against the cheapest way for each one.
            var recipe = n.Made.Any() || n.Makes > 0;
            SubHead(w, recipe
                ? Loc.F("crafting.sub.all", own ? Loc.T("crafting.sub.own") : Loc.T("crafting.sub.scratch"), n.Makes > 1 ? Loc.F("crafting.sub.makes", Core.Text.N(n.Makes)) : "")
                : Loc.T("crafting.sub.item"));
            // Totals from the same plan as "Step by step", so both windows agree: forge inputs that are held are used
            // (with the switch ON), promotions chain down the tiers and run in whole forges.
            var plan = CraftSteps.For(n, mats, own, _promote.Value, Tracker.Held(_model.Acc));
            CoinLine(w, recipe ? (own ? Loc.F("crafting.buySubLack", Prices.Words) : Loc.F("crafting.buySubAll", Prices.Words))
                               : (own ? Loc.F("crafting.buyLack", Prices.Word) : Loc.F("crafting.buyOne", Prices.Word)), plan.BuyAll, Theme.Text);
            // The saving counts held materials that are forged with at their gold price, so spending less gold but more held material is no gain.
            if (plan.FullCost < plan.BuyAll - 0.5)
            {
                CoinLine(w, Loc.T("crafting.cheapest"), plan.Cheapest, Theme.Good);
                if (plan.HeldInputs > 0.5) CoinLine(w, Loc.T("craftsteps.plusHeld"), plan.HeldInputs, Theme.Text);
                if (plan.ShardCost > 0.5) CoinLine(w, Loc.T("craftsteps.plusShards"), plan.ShardCost, Theme.Text);
                CoinLine(w, Loc.T("craftsteps.saves"), plan.BuyAll - plan.FullCost, Theme.Good, big: true);
            }
            if (plan.Shards > 0) Line(w, CraftStepsWindow.ShardText(plan.Shards), Theme.Muted);
            if (plan.Steps.Any(s => s.Kind == CraftStep.Promote) || plan.Suggestions.Count > 0) Line(w, CraftStepsWindow.GoldVsMaterials, Theme.Muted);
            else if (HasMakeOption(n)) Line(w, Loc.T("crafting.buyIsCheapest"), Theme.Muted);
            if (plan.Suggestions.Count > 0)
                Line(w, plan.Suggestions.Count == 1 ? Loc.F("crafting.gain.one", plan.Suggestions.Count, CraftStepsWindow.Pct(BuyVsCraft.SureMargin))
                    : Loc.F("crafting.gain", plan.Suggestions.Count, CraftStepsWindow.Pct(BuyVsCraft.SureMargin)), Theme.Muted);

            // The per-material split only adds something when several materials share the saving.
            if (picks.Count > 1)
            {
                Section(w, Loc.T("crafting.sub"));
                Line(w, Loc.T("crafting.sub.tip"), Theme.Muted);
                PickTable(w, picks);
            }
        }

        /// <summary>
        /// T6 / reagent leaves under <paramref name="n"/> (or <paramref name="n"/> itself) where buying and making differ, with their amount;
        /// with <paramref name="useOwn"/> only the missing amount (made parts held cover their own parts), and leaves with enough held are left out.
        /// </summary>
        private IEnumerable<(BuyVsCraft.Pick Pick, long Qty)> Picks(RecipeNode n, IList<MaterialRow> mats, bool useOwn)
        {
            var leaves = n.Parts.Any(p => !p.Alt) ? RecipeTree.Leaves(n, useOwn ? Tracker.Held(_model.Acc) : null) : (n.Key != null ? new Dictionary<string, long> { [n.Key] = 1 } : new Dictionary<string, long>());
            foreach (var kv in leaves.OrderBy(k => k.Key))
            {
                var p = BuyVsCraft.PickFor(mats, kv.Key);
                if (p == null || (!_promote.Value && p.Forge)) continue;
                var qty = useOwn ? System.Math.Max(0, kv.Value - System.Math.Max(0, p.Mat.Have)) : kv.Value;
                if (qty > 0) yield return (p, qty);
            }
        }

        private static bool HasMakeOption(RecipeNode n) => Makeable(n.Key) || RecipeTree.Leaves(n).Keys.Any(Makeable);

        /// <summary>Has a priced other way: the reagent vendor, or a T2-T6 promotion (not dust).</summary>
        private static bool Makeable(string k) => k == "thermo" || (k != null && k.Length > 3 && k[0] == 't' && k[2] == '_' && k[1] >= '2' && k[1] <= '6' && !k.EndsWith("_dust"));

        private void PartRow(int w, RecipeNode p, string path)
        {
            var row = new Panel { Parent = _detail, Width = w, Height = RowH, BackgroundColor = Theme.Card, BasicTooltipText = Tip(p) + "\n" + Loc.T("crafting.recipeTip") };
            var controls = new List<Control> { row };
            var url = IconUrl(p);
            if (p.Alt) controls.Add(new Label { Parent = row, Location = new Point(4, 0), Size = new Point(Icon, RowH), Text = Loc.T("crafting.or"), Font = Theme.SmallFont, TextColor = Theme.Info, VerticalAlignment = VerticalAlignment.Middle });
            else CopyIcon(row, p, new Point(4, (RowH - Icon) / 2), Icon, url);
            var have = HaveText(p);
            var haveW = have == "" ? 0 : 110;
            controls.Add(new Label
            {
                Parent = row, Location = new Point(Icon + 10, 0), Size = new Point(w - Icon - 14 - haveW, RowH), Font = Theme.BodyFont, ShowShadow = true,
                Text = (p.Qty > 1 ? Core.Text.N(p.Qty) + " x " : "") + p.Name,TextColor = p.Alt ? Theme.Info : NameColor(p), VerticalAlignment = VerticalAlignment.Middle,
            });
            if (haveW > 0)
                controls.Add(new Label { Parent = row, Location = new Point(w - haveW - 4, 0), Size = new Point(haveW, RowH), Text = have, Font = Theme.SmallFont, TextColor = HaveColor(p), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Middle });
            foreach (var c in controls)
            {
                c.BasicTooltipText = row.BasicTooltipText;
                c.Click += (s, e) => Pick(path, toggle: false);
            }
        }

        private void Section(int w, string text) =>
            Ui.SectionLabel(_detail, w, text, 26);

        /// <summary>A small heading inside a section, e.g. "This item only" under "Gold".</summary>
        private void SubHead(int w, string text) =>
            new Label { Parent = _detail, Width = w, Height = 24, Text = text, Font = Theme.BodyFont, TextColor = Theme.TitleC, VerticalAlignment = VerticalAlignment.Bottom, ShowShadow = true };

        /// <summary>A wrapping note line; item names in it get their icon and rarity colour.</summary>
        private void Line(int w, string text, Color color) => ItemText.Block(_detail, w, text, Theme.SmallFont, color);

        private void CoinLine(int w, string text, double copper, Color color, bool big = false) => Ui.CoinLine(_detail, w, text, copper, color, big);
    }
}
