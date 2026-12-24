// Crafting tab: the recipe tree of one piece, with the detail and gold figures of the selected part.
// Shares the "Use own materials" and "Allow promotion" switches with CraftStepsWindow.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Crafting tab: the full recipe tree of one piece (piece buttons on top), from the piece down to the T3-T6 materials,
    /// and on the right the recipe of the part clicked: where it is made, its ingredients with the amounts held,
    /// the gold to buy its materials and what making T6 / reagents instead of buying saves on it.
    /// A click on a tree row selects it and opens or closes its branch. "Step by step" opens the cheapest way to make the selected part.
    /// </summary>
    internal sealed class CraftingView
    {
        private const int RowH = 30, Indent = 20, Icon = 26, BigIcon = 48;

        private readonly Panel _root;
        private readonly FlowPanel _pieces, _tree, _detail;
        private readonly int _treeW, _detailW;
        private readonly HashSet<string> _open = new HashSet<string>();
        private TrackerModel _model;
        private string _slot, _selected = "";
        private RecipeNode _top;
        private readonly CraftStepsWindow _steps;
        /// <summary>"Use own materials" switch, shared with the step-by-step window: the Gold prices count what is held first.</summary>
        private readonly SettingEntry<bool> _own;
        /// <summary>"Allow promotion" switch, also shared: off leaves Mystic Forge promotions out of every price.</summary>
        private readonly SettingEntry<bool> _promote;

        /// <summary>Builds the tab inside <paramref name="parent"/>; <paramref name="own"/> and <paramref name="promote"/> are the shared switches.</summary>
        public CraftingView(Container parent, SettingEntry<bool> own, SettingEntry<bool> promote)
        {
            _own = own;
            _promote = promote;
            _steps = new CraftStepsWindow(own, promote);
            _own.SettingChanged += OnOwnChanged;
            _promote.SettingChanged += OnOwnChanged;
            var size = parent.ContentRegion.Size;
            _root = new Panel { Parent = parent, Size = size };
            _pieces = new FlowPanel { Parent = _root, Width = size.X - Ui.ScrollW, Height = CraftStepsWindow.SwitchesH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            _treeW = (size.X - 16) * 52 / 100;
            _detailW = size.X - 16 - _treeW;
            var top = CraftStepsWindow.SwitchesH + 8;
            _tree = new FlowPanel
            {
                Parent = _root, Location = new Point(0, top), Size = new Point(_treeW, size.Y - top),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 2), CanScroll = true,
            };
            _detail = new FlowPanel
            {
                Parent = _root, Location = new Point(_treeW + 16, top), Size = new Point(_detailW, size.Y - top),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8), CanScroll = true,
                OuterControlPadding = new Vector2(4, 0),
            };
        }

        /// <summary>Loads the model and redraws; the selected piece falls back to the first one when the weight changed or the piece is gone.</summary>
        public void Show(TrackerModel model)
        {
            var weightChanged = _model?.Req?.Weight != model.Req?.Weight;
            _model = model;
            if (_slot == null || weightChanged || model.Req.Pieces.All(p => p.Slot != _slot))
            {
                _slot = model.Req.Pieces.OrderBy(p => p.Order).FirstOrDefault()?.Slot;
                ResetOpen();
            }
            // The switches and piece buttons are built here, outside Redraw, and Show also runs from their own clicks.
            using (SetSwap.Look(model))
            {
                _pieces.ClearChildren();
                CraftStepsWindow.Switches(_pieces, _own, _promote);
                // The piece buttons share what the stacked switches leave of the row, 100 wide at most.
                var count = System.Math.Max(1, model.Req.Pieces.Count);
                var pieceW = System.Math.Min(100, (_pieces.Width - CraftStepsWindow.SwitchesW - 6 * (count + 1)) / count);
                foreach (var p in model.Req.Pieces.OrderBy(p => p.Order))
                {
                    var b = new StandardButton { Parent = _pieces, Text = Words.Slot(p.Slot), Width = pieceW, Enabled = p.Slot != _slot, BasicTooltipText = Loc.F("crafting.tree", Loc.Lower(Words.Slot(p.Slot))) };
                    b.Click += (s, e) => { _slot = p.Slot; ResetOpen(); Show(_model); };
                }
            }
            var piece = model.Req.Pieces.FirstOrDefault(p => p.Slot == _slot);
            _top = piece == null ? null : RecipeTree.For(model.Req, piece);
            _pieceNeed.Clear();
            _rowNeed.Clear();
            _orRows.Clear();
            if (_top != null) SumNeed(_top, 1);
            Redraw();
        }

        private void OnOwnChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_model != null) Show(_model);
        }

        /// <summary>Piece and its direct parts open (every set has four to six); the rest closed; the piece selected.</summary>
        private void ResetOpen()
        {
            _open.Clear();
            _open.Add("");
            for (var i = 0; i < 8; i++) _open.Add("/" + i);
            _selected = "";
        }

        private void Redraw() { using (SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            _tree.ClearChildren();
            _detail.ClearChildren();
            if (_top == null) return;
            AddRow(_top, "", 0);
            var sel = Find(_top, "", _selected) ?? _top;
            Detail(sel);
        }

        private static RecipeNode Find(RecipeNode n, string path, string want)
        {
            if (path == want) return n;
            for (var i = 0; i < n.Parts.Count; i++)
            {
                var hit = Find(n.Parts[i], path + "/" + i, want);
                if (hit != null) return hit;
            }
            return null;
        }

        // ---- tree ----

        private void AddRow(RecipeNode n, string path, int depth)
        {
            var w = _treeW - Ui.ScrollW;
            var row = new Panel
            {
                Parent = _tree, Width = w, Height = RowH,
                BackgroundColor = path == _selected ? Theme.Edge : (depth % 2 == 0 ? Theme.Card : Theme.RowAlt),
                BasicTooltipText = Tip(n),
            };
            var x = 4 + depth * Indent;
            var open = _open.Contains(path);
            var controls = new List<Control> { row };
            if (n.Parts.Count > 0)
                controls.Add(new Label { Parent = row, Location = new Point(x, 0), Size = new Point(14, RowH), Text = open ? "-" : "+", Font = Theme.BodyFont, TextColor = Theme.Accent, VerticalAlignment = VerticalAlignment.Middle });
            x += 16;
            var url = IconUrl(n);
            if (n.Alt)
                controls.Add(new Label { Parent = row, Location = new Point(x, 0), Size = new Point(Icon, RowH), Text = Loc.T("crafting.or"), Font = Theme.SmallFont, TextColor = Theme.Info, VerticalAlignment = VerticalAlignment.Middle });
            else
                CopyIcon(row, n, new Point(x, (RowH - Icon) / 2), Icon, url);
            x += Icon + 6;
            var have = HaveText(n);
            var haveW = have == "" ? 0 : 110;
            controls.Add(new Label
            {
                Parent = row, Location = new Point(x, 0), Size = new Point(w - x - haveW - 4, RowH), Font = Theme.BodyFont, ShowShadow = true,
                Text = (n.Qty > 1 ? n.Qty.ToString("N0") + " x " : "") + n.Name, TextColor = n.Alt ? Theme.Info : NameColor(n), VerticalAlignment = VerticalAlignment.Middle,
            });
            if (haveW > 0)
                controls.Add(new Label { Parent = row, Location = new Point(w - haveW - 4, 0), Size = new Point(haveW, RowH), Text = have, Font = Theme.SmallFont, TextColor = HaveColor(n), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Middle });
            foreach (var c in controls) c.Click += (s, e) => Pick(path, toggle: true);
            foreach (var c in controls.Skip(1)) c.BasicTooltipText = row.BasicTooltipText;

            if (!open) return;
            for (var i = 0; i < n.Parts.Count; i++) AddRow(n.Parts[i], path + "/" + i, depth + 1);
        }

        /// <summary>Selects a part; a click on the selected row (or <paramref name="toggle"/>) opens or closes its branch.</summary>
        private void Pick(string path, bool toggle)
        {
            if (toggle && !_open.Remove(path)) _open.Add(path);
            // Opening a part from the detail list: open every branch above it, so it shows in the tree.
            for (var i = path.LastIndexOf('/'); i > 0; i = path.LastIndexOf('/', i - 1)) _open.Add(path.Substring(0, i));
            _open.Add("");
            _selected = path;
            Redraw();
        }

        // ---- detail ----

        private void Detail(RecipeNode n)
        {
            var w = _detailW - Ui.ScrollW - 8;
            var M = _model;

            var head = new Panel { Parent = _detail, Width = w, Height = BigIcon + 4 };
            // A recipe (promotion, forge or crafting) shows the icon of the item it makes.
            var shown = n.Alt && n.For != null ? n.For : n;
            var url = IconUrl(shown);
            if (url != null) CopyIcon(head, shown, Point.Zero, BigIcon, url);
            var tx = url != null ? BigIcon + 10 : 0;
            var stepsW = Ui.FitW(Loc.T("craftsteps.title"), 120);
            var steps = new StandardButton
            {
                Parent = head, Text = Loc.T("craftsteps.title"), Width = stepsW, Location = new Point(w - stepsW, 0),
                BasicTooltipText = Ui.Tip(Loc.T("crafting.steps.tip")),
            };
            steps.Click += (s, e) => _steps.Show(n, url, RecipeTree.WithLowTiers(M.Mats, M.Cat), NameColor(shown), M);
            new Label { Parent = head, Location = new Point(tx, 0), Size = new Point(w - tx - stepsW - 8, 26), Text = n.Name, Font = Theme.SectionFont, TextColor = n.Alt ? Theme.Info : NameColor(n), ShowShadow = true };
            var have = HaveText(n);
            if (have != "") new Label { Parent = head, Location = new Point(tx, 28), Size = new Point(w - tx, 20), Text = have, Font = Theme.SmallFont, TextColor = HaveColor(n) };

            if (!string.IsNullOrEmpty(n.Where)) Line(w, Loc.F("crafting.madeAt", Words.Where(n.Where)), Theme.Accent);
            if (!string.IsNullOrEmpty(n.Note)) Line(w, n.Note, Theme.Muted);
            if (n.Key != null && M.ByKey.TryGetValue(n.Key, out var mat) && !string.IsNullOrEmpty(mat.Def.How)) Line(w, mat.Def.How, Theme.Muted);

            var path = _selected;
            if (n.Parts.Count > 0)
            {
                Section(w, n.Parts.All(p => p.Alt) ? Loc.T("crafting.another") : Loc.T("crafting.recipe"));
                for (var i = 0; i < n.Parts.Count; i++) PartRow(w, n.Parts[i], path + "/" + i);
            }

            // Money: what buying every tradable material takes, and what the cheaper way per material saves.
            var mats = RecipeTree.WithLowTiers(M.Mats, M.Cat);
            var own = _own.Value;
            var scratch = RecipeTree.Cost(n, mats);
            var cost = own ? RecipeTree.Cost(n, mats, useOwn: true, held: Tracker.Held(M.Acc)) : scratch;
            if (scratch.Buy > 0 || scratch.Unpriced.Count > 0)
            {
                Section(w, Loc.T("crafting.gold"));
                if (own) Line(w, Loc.T("crafting.ownOn"), Theme.Muted);
                var picks = Picks(n, mats, own).ToList();
                if (own && cost.Buy <= 0 && cost.Unpriced.Count == 0)
                    Line(w, Loc.T("crafting.holdAll"), Theme.Good);
                else if (!n.Made.Any() && picks.Count == 1)
                {
                    // One material: its two prices and the saving on one, nothing more.
                    var p = picks[0].Pick;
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
                        Line(w, (BuyVsCraft.Stones(tier) == 1 ? Loc.F("crafting.stones.one", BuyVsCraft.Stones(tier), ShardTail()) : Loc.F("crafting.stones", BuyVsCraft.Stones(tier), ShardTail())), Theme.Muted);
                        if (p.MakeIt) Line(w, CraftStepsWindow.GoldVsMaterials, Theme.Muted);
                    }
                }
                else if (cost.Buy > 0)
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
                        ? Loc.F("crafting.sub.all", own ? Loc.T("crafting.sub.own") : Loc.T("crafting.sub.scratch"), n.Makes > 1 ? Loc.F("crafting.sub.makes", n.Makes.ToString("N0")) : "")
                        : Loc.T("crafting.sub.item"));
                    // Totals from the same plan as "Step by step", so both windows agree: forge inputs that are held are used
                    // (with the switch ON), promotions chain down the tiers and run in whole forges.
                    var plan = CraftSteps.For(n, mats, own, _promote.Value, Tracker.Held(M.Acc));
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
                if (cost.Unpriced.Count > 0)
                    Line(w, Loc.F("crafting.unpriced", string.Join(", ", cost.Unpriced.OrderBy(s => s))), Theme.Muted);
                if (path == "" && !own) Line(w, _model.Req.ArcanumSlots.Count > 0 ? Loc.T("crafting.set.arcanum") : Loc.T("crafting.set"), Theme.Muted);
            }
            else if (n.Craftsman) Line(w, Loc.T("crafting.master"), Theme.Text);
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

        private const int PickIcon = 22, PickGap = 6;
        // Other languages have longer column heads ("Schmiede/Händler").
        private static int PickColW => Loc.Lang == "en" ? 74 : 100;

        /// <summary>
        /// The per-material split, one group per cheaper way (forge, vendor, buy), biggest saving first. Each group has a title,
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
                        BasicTooltipText = ItemUi.Tip(_model, p.Mat, p.Mat.Key != null && _pieceNeed.TryGetValue(p.Mat.Key, out var pn) ? pn : (long?)null),
                    };
                    var url = ItemUi.IconUrl(_model, p.Mat);
                    ItemUi.PriceMark(row, _model, p.Mat, PickIcon);
                    new Image { Parent = row, Size = new Point(PickIcon, PickIcon), Texture = url == null ? null : GameService.Content.GetRenderServiceTexture(url), BasicTooltipText = row.BasicTooltipText };
                    new Label
                    {
                        Parent = row, Width = nameW, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont, BasicTooltipText = row.BasicTooltipText,
                        Text = Theme.Wrap(Theme.SmallFont, qty.ToString("N0") + " x " + p.Mat.Name, nameW - 2),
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

        private static string ShardTail() => Prices.Shard > 0 ? Loc.T("craftsteps.shards.counted") : Loc.T("craftsteps.shards.notCounted");

        private static void ColHead(Container parent, int width, string text) =>
            new Label { Parent = parent, Width = width, Height = 18, Text = text, Font = Theme.TinyFont, TextColor = Theme.Head, VerticalAlignment = VerticalAlignment.Bottom };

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
                Text = (p.Qty > 1 ? p.Qty.ToString("N0") + " x " : "") + p.Name, TextColor = p.Alt ? Theme.Info : NameColor(p), VerticalAlignment = VerticalAlignment.Middle,
            });
            if (haveW > 0)
                controls.Add(new Label { Parent = row, Location = new Point(w - haveW - 4, 0), Size = new Point(haveW, RowH), Text = have, Font = Theme.SmallFont, TextColor = HaveColor(p), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Middle });
            foreach (var c in controls)
            {
                c.BasicTooltipText = row.BasicTooltipText;
                c.Click += (s, e) => Pick(path, toggle: false);
            }
        }

        // ---- helpers ----

        /// <summary>The part's icon; a click copies its name (for the trading post or wiki search) instead of selecting the row.</summary>
        private void CopyIcon(Container parent, RecipeNode n, Point at, int size, string url)
        {
            var img = new Image
            {
                Parent = parent, Location = at, Size = new Point(size, size), BasicTooltipText = Tip(n) + "\n" + Loc.T("crafting.copyTip"),
                Texture = url == null ? null : GameService.Content.GetRenderServiceTexture(url),
            };
            img.Click += async (s, e) =>
            {
                var ok = false;
                try { ok = await ClipboardUtil.WindowsClipboardService.SetTextAsync(n.Name); }
                catch (System.Exception) { /* clipboard held by another program: reported below */ }
                ScreenNotification.ShowNotification(ok ? Loc.F("item.copied", ItemUi.Short(n.Name)) : Loc.F("item.copyFailed", ItemUi.Short(n.Name)));
            };
        }

        private ItemInfo Item(RecipeNode n) => n.ItemId == 0 || _model?.Cat == null ? null : _model.Cat.Items.Get(n.ItemId);

        private string IconUrl(RecipeNode n)
        {
            if (n.Alt) return null;
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m)) return ItemUi.IconUrl(_model, m);
            return Item(n)?.Icon;
        }

        private Color NameColor(RecipeNode n)
        {
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m)) return ItemUi.RarityColor(ItemUi.ItemOf(_model, m)?.Rarity);
            return ItemUi.RarityColor(Item(n)?.Rarity);
        }

        /// <summary>What the shown piece needs of each tracked material, all through its tree ("or" recipes left out).</summary>
        private readonly Dictionary<string, long> _pieceNeed = new Dictionary<string, long>();
        /// <summary>Each row's own amount in the piece's tree (its quantity times those above it); rows under an "or" are in <see cref="_orRows"/>.</summary>
        private readonly Dictionary<RecipeNode, long> _rowNeed = new Dictionary<RecipeNode, long>();
        private readonly HashSet<RecipeNode> _orRows = new HashSet<RecipeNode>();

        private void SumNeed(RecipeNode n, long mult, bool or = false)
        {
            if (n.Alt) or = true;
            var qty = mult * n.Qty;
            _rowNeed[n] = qty;
            if (or) _orRows.Add(n);
            else if (n.Key != null) _pieceNeed[n.Key] = _pieceNeed.Get(n.Key) + qty;
            // a tracked material is a leaf: its forge promotion under it is a way to get it, not more of the piece's need
            // (the amalgamated gemstone is made from its parts, as in CraftSteps)
            if (n.Key != null && n.Key != "amalg") return;
            foreach (var p in n.Parts) SumNeed(p, qty, or);
        }

        /// <summary>
        /// What a row's material needs for this piece: the piece's total on the main recipe; under an "or" (collection unlock,
        /// forge promotion) that branch's own amount, as the "or" is not counted in the piece's total.
        /// </summary>
        private long? NeedOf(RecipeNode n)
        {
            if (!_orRows.Contains(n) && _pieceNeed.TryGetValue(n.Key, out var need)) return need;
            return _rowNeed.TryGetValue(n, out var own) ? own : (long?)null;
        }

        /// <summary>The amount held: "have 120 / 50" for tracked materials (what this piece needs), "have 2" for parts made along the way.</summary>
        private string HaveText(RecipeNode n)
        {
            if (n.Alt) return "";
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m))
                return Loc.F("crafting.have", Text.N(m.Got), Text.N(NeedOf(n) ?? m.Full));
            if (n.ItemId == 0) return "";
            var held = _model.Acc.Items.Get(n.ItemId);
            return held > 0 ? Loc.F("crafting.have.held", Text.N(held)) : "";
        }

        private Color HaveColor(RecipeNode n)
        {
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m))
                return (NeedOf(n) is long need ? m.Got >= need : m.Left <= 0) ? Theme.Good : Theme.Muted;
            return Theme.Good;
        }

        private string Tip(RecipeNode n)
        {
            var lines = new List<string> { (n.Qty > 1 ? n.Qty.ToString("N0") + " x " : "") + n.Name };
            if (!string.IsNullOrEmpty(n.Where)) lines.Add(Loc.F("crafting.madeAt", Words.Where(n.Where)));
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m) && !string.IsNullOrEmpty(m.Def.UsedFor)) lines.Add(Loc.F("item.usedFor", m.Def.UsedFor));
            if (n.Parts.Count > 0) lines.Add(Loc.T("crafting.openTip"));
            return Ui.Tip(string.Join("\n", lines));
        }

        private void Section(int w, string text) =>
            Ui.SectionLabel(_detail, w, text, 26);

        /// <summary>A small heading inside a section, e.g. "This item only" under "Gold".</summary>
        private void SubHead(int w, string text) =>
            new Label { Parent = _detail, Width = w, Height = 24, Text = text, Font = Theme.BodyFont, TextColor = Theme.TitleC, VerticalAlignment = VerticalAlignment.Bottom, ShowShadow = true };

        /// <summary>A wrapping note line; item names in it get their icon and rarity colour.</summary>
        private void Line(int w, string text, Color color) => ItemText.Block(_detail, w, text, Theme.SmallFont, color);

        private void CoinLine(int w, string text, double copper, Color color, bool big = false) => Ui.CoinLine(_detail, w, text, copper, color, big);

        /// <summary>Unsubscribes from the switches and disposes the step window and the tab.</summary>
        public void Dispose()
        {
            _own.SettingChanged -= OnOwnChanged;
            _promote.SettingChanged -= OnOwnChanged;
            _steps.Dispose();
            _root.Dispose();
        }
    }
}
