// Craft & Forge tab: the recipe tree of one piece.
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
    /// The Craft &amp; Forge tab: the full recipe tree of one piece (piece buttons on top), from the piece down to its materials,
    /// and on the right the recipe of the part clicked: where it is made, its ingredients with the amounts held,
    /// the gold to buy its materials and what making T6 / reagents instead of buying saves on it.
    /// A click on a tree row selects it and opens or closes its branch. "Step by step" opens the cheapest way to make the selected part.
    /// </summary>
    internal sealed partial class CraftingView
    {
        private const int RowH = 30, Indent = 20, Icon = 26, BigIcon = 48, ButtonRows = 3, AllMaxH = 170;

        private readonly Panel _root;
        private readonly FlowPanel _pieces, _tree, _detail;
        private readonly int _treeW, _detailW;
        private readonly HashSet<string> _open = new HashSet<string>();
        private TrackerModel _model;
        // The first set's model while the piece buttons of all tracked sets are shown, else null; _model is then the picked piece's set.
        private TrackerModel _first;
        private string _slot, _selected = "";
        // The part the detail shows; and whether the next redraw starts both lists at the top (another piece was opened).
        private string _detailOf;
        private bool _fromTop = true;
        // The piece buttons of all tracked sets (ShowAll), null before the first.
        private FlowPanel _box;
        private RecipeNode _top;
        private readonly CraftingNeeds _needs = new CraftingNeeds();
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

        /// <summary>Loads the model and redraws; the selected piece falls back to the first tracked one when the set or weight changed or the piece is gone or omitted.</summary>
        public void Show(TrackerModel model)
        {
            _first = null;
            _steps.Update(model.First.All);   // the window may show another tracked set than this tab
            Place(CraftStepsWindow.SwitchesH);
            var tracked = Select(model);
            // The switches and piece buttons are built here, outside Redraw, and Show also runs from their own clicks.
            using (SetSwap.Look(model))
            {
                _pieces.ClearChildren();
                _box = null;
                CraftStepsWindow.Switches(_pieces, _own, _promote);
                // The piece buttons share what the stacked switches leave of the row, 100 wide at most; picked items have longer names and wrap to up to 3 rows.
                var shown = PerItem(model, tracked);
                var group = model.Req.Pieces.FirstOrDefault(p => p.Slot == _slot)?.Group;
                var count = System.Math.Max(1, shown.Count);
                var pieceW = System.Math.Min(100, (_pieces.Width - CraftStepsWindow.SwitchesW - 6 * (count + 1)) / count);
                Container buttons = _pieces;
                if (model.Req.Set.PickPieces)
                {
                    var perRow = System.Math.Max(3, (count + ButtonRows - 1) / ButtonRows);
                    pieceW = System.Math.Min(200, (_pieces.Width - CraftStepsWindow.SwitchesW - 6 * (perRow + 1)) / perRow);
                    buttons = new FlowPanel { Parent = _pieces, Width = perRow * (pieceW + 6), Height = CraftStepsWindow.SwitchesH, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, 2) };
                }
                foreach (var p in shown)
                {
                    var word = Words.Slot(model.Req.Set.PickPieces ? p.Group ?? p.Slot : p.Slot);
                    var on = p.Slot == _slot || (model.Req.Set.PickPieces && p.Group != null && p.Group == group);
                    var b = new StandardButton { Parent = buttons, Text = word, Width = pieceW, Enabled = !on, BasicTooltipText = Loc.F("crafting.tree", model.Req.Set.PickPieces ? word : Loc.Lower(word)) };
                    b.Click += (s, e) => { _slot = p.Slot; ResetOpen(); Show(_model); };
                }
            }
            DrawPiece();
        }

        /// <summary>
        /// The piece buttons of all tracked sets, each with a strip in its set's colour, from the first set's <paramref name="model"/>.
        /// One tree at a time, counted with the picked piece's own model.
        /// </summary>
        public void ShowAll(TrackerModel model)
        {
            _first = model;
            var models = model.All.ToList();
            _steps.Update(models);
            Select(models.FirstOrDefault(m => m.Key == _model?.Key) ?? model);

            // The button box is built anew each time: it takes the old one's scroll place.
            var boxAt = ScrollHold.At(_box);
            _pieces.ClearChildren();
            CraftStepsWindow.Switches(_pieces, _own, _promote);
            const int cellH = 30, gap = 2;
            var buttonW = models.Any(m => m.Req.Set.PickPieces) ? 160 : 100;
            var roomW = _pieces.Width - CraftStepsWindow.SwitchesW - 12;
            var perRow = System.Math.Max(1, (roomW - Ui.ScrollW) / (buttonW + 6));
            var cells = models.SelectMany(m => PerItem(m, Tracked(m)).Select(p => (M: m, Piece: p))).ToList();
            var rows = (cells.Count + perRow - 1) / perRow;
            var h = System.Math.Max(CraftStepsWindow.SwitchesH, System.Math.Min(AllMaxH, rows * (cellH + gap)));
            Place(h);
            var box = _box = new FlowPanel
            {
                Parent = _pieces, Width = roomW, Height = h, FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(6, gap),
                CanScroll = rows * (cellH + gap) > h,
            };
            if (box.CanScroll) ScrollHold.Restore(box, boxAt);
            var group = _model.Req.Pieces.FirstOrDefault(p => p.Slot == _slot)?.Group;
            foreach (var (m, p) in cells)
            {
                var word = Words.Slot(m.Req.Set.PickPieces ? p.Group ?? p.Slot : p.Slot);
                var on = m == _model && (p.Slot == _slot || (m.Req.Set.PickPieces && p.Group != null && p.Group == group));
                var tip = Ui.Tip(Words.WithWeight(Words.SetName(m.Req), m.Req) + "\n" + Loc.F("crafting.tree", m.Req.Set.PickPieces ? word : Loc.Lower(word)));
                var cell = new Panel { Parent = box, Width = buttonW, Height = cellH, BasicTooltipText = tip };
                new Panel { Parent = cell, Location = new Point(2, 27), Size = new Point(buttonW - 4, 3), BackgroundColor = SetTags.Color(m) };
                var b = new StandardButton { Parent = cell, Text = word, Width = buttonW, Enabled = !on, BasicTooltipText = tip };
                b.Click += (s, e) => { _model = m; _slot = p.Slot; ResetOpen(); ShowAll(_first); };
            }
            DrawPiece();
        }

        /// <summary>The tracked pieces of a set in craft order; every piece when none is.</summary>
        private static List<Piece> Tracked(TrackerModel model)
        {
            var tracked = model.Req.Pieces.Where(p => !model.Omitted.Contains(p.Slot)).OrderBy(p => p.Order).ToList();
            return tracked.Count > 0 ? tracked : model.Req.Pieces.OrderBy(p => p.Order).ToList();
        }

        /// <summary>Copies of one picked item share their recipe: one entry per item, for its first copy not yet made.</summary>
        private static List<Piece> PerItem(TrackerModel model, List<Piece> pieces) => !model.Req.Set.PickPieces ? pieces
            : pieces.GroupBy(p => p.Group ?? p.Slot).Select(g => g.FirstOrDefault(p => !model.Crafted.Contains(p.Slot)) ?? g.Last()).ToList();

        /// <summary>Takes the model and keeps the selected piece while it is still there; returns the tracked pieces.</summary>
        private List<Piece> Select(TrackerModel model)
        {
            var armorChanged = _model?.Key != model.Key;
            _model = model;
            var tracked = Tracked(model);
            if (_slot == null || armorChanged || tracked.All(p => p.Slot != _slot))
            {
                _slot = (tracked.FirstOrDefault(p => !model.Crafted.Contains(p.Slot) && model.Req.Set.PickPieces) ?? tracked.FirstOrDefault())?.Slot;
                ResetOpen();
            }
            return tracked;
        }

        /// <summary>Gives the button row its height and the tree and the detail the rest of the tab.</summary>
        private void Place(int buttonsH)
        {
            var top = buttonsH + 8;
            _pieces.Height = buttonsH;
            _tree.Top = _detail.Top = top;
            _tree.Height = _detail.Height = _root.Height - top;
        }

        private void DrawPiece()
        {
            var piece = _model.Req.Pieces.FirstOrDefault(p => p.Slot == _slot);
            _top = piece == null ? null : RecipeTree.For(_model.Req, piece);
            _needs.Count(_top);
            Redraw();
        }

        private void OnOwnChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            if (_first != null) ShowAll(_first);
            else if (_model != null) Show(_model);
        }

        /// <summary>Opens the piece and its direct parts (up to 8), closes the rest and selects the piece.</summary>
        private void ResetOpen()
        {
            _open.Clear();
            _open.Add("");
            for (var i = 0; i < 8; i++) _open.Add("/" + i);
            _selected = "";
            _fromTop = true;
        }

        private void Redraw() { using (_first != null ? SetTags.Guides(new[] { _model }) : SetSwap.Look(_model)) DrawInLook(); }

        // Redraw's body, in the shown armor's look.
        private void DrawInLook()
        {
            // The tree keeps its place unless another piece was opened; the detail keeps it while it shows the same part.
            var sel = _top == null ? null : Find(_top, "", _selected);
            // The recipe has no such part any more: the piece itself is selected, so the rows' paths match the tree.
            if (_top != null && sel == null) { sel = _top; _selected = ""; }
            var fresh = _fromTop;
            _fromTop = false;
            if (fresh) ScrollHold.Top(_tree); else ScrollHold.Clear(_tree);
            if (fresh || _selected != _detailOf) ScrollHold.Top(_detail); else ScrollHold.Clear(_detail);
            _detailOf = _selected;
            if (_top == null) return;
            AddRow(_top, "", 0);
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
                Text = (n.Qty > 1 ? Core.Text.N(n.Qty) + " x " : "") + n.Name,TextColor = n.Alt ? Theme.Info : NameColor(n), VerticalAlignment = VerticalAlignment.Middle,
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

        // ---- helpers ----

        /// <summary>The part's icon; a click copies its name (for the trading post or wiki search) instead of selecting the row.</summary>
        private void CopyIcon(Container parent, RecipeNode n, Point at, int size, string url)
        {
            var img = new Image
            {
                Parent = parent, Location = at, Size = new Point(size, size), BasicTooltipText = Tip(n) + "\n" + Loc.T("crafting.copyTip"),
                Texture = url == null ? null : GameService.Content.GetRenderServiceTexture(url),
            };
            img.Click += (s, e) => ItemUi.CopyName(n.Name);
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

        /// <summary>The amount held: "have 120 / 50" for tracked materials (what this piece needs), "have 2" for parts made along the way.</summary>
        private string HaveText(RecipeNode n)
        {
            if (n.Alt) return "";
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m))
                return Loc.F("crafting.have", Text.N(m.Got), Text.N(_needs.NeedOf(n) ?? m.Full));
            if (n.ItemId == 0) return "";
            var held = _model.Acc.Items.Get(n.ItemId);
            return held > 0 ? Loc.F("crafting.have.held", Text.N(held)) : "";
        }

        private Color HaveColor(RecipeNode n)
        {
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m))
                return (_needs.NeedOf(n) is long need ? m.Got >= need : m.Left <= 0) ? Theme.Good : Theme.Muted;
            return Theme.Good;
        }

        private string Tip(RecipeNode n)
        {
            var lines = new List<string> { (n.Qty > 1 ? Core.Text.N(n.Qty) + " x " : "") + n.Name };
            if (!string.IsNullOrEmpty(n.Where)) lines.Add(Loc.F("crafting.madeAt", Words.Where(n.Where)));
            if (n.Key != null && _model.ByKey.TryGetValue(n.Key, out var m) && !string.IsNullOrEmpty(m.Def.UsedFor)) lines.Add(Loc.F("item.usedFor", m.Def.UsedFor));
            if (n.Parts.Count > 0) lines.Add(Loc.T("crafting.openTip"));
            return Ui.Tip(string.Join("\n", lines));
        }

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
