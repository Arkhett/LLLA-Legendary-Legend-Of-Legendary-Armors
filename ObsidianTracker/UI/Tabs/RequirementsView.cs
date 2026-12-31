// Requirements tab: the unlocks and collections the tracked pieces need.
// Drawn from Views.Unlocks, Views.Arcanum and Views.Collections by the main window part of the module.
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Requirements tab: required unlocks, recommended unlocks, Arcanum collections and item collections, one row each with its
    /// status and links (only the ticked piece's collection with "farm only this piece").
    /// </summary>
    internal sealed class RequirementsView
    {
        private readonly FlowPanel _root;
        private readonly int _w;

        /// <summary>Builds the tab in <paramref name="parent"/> with a waiting note until the first model arrives.</summary>
        public RequirementsView(Container parent)
        {
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _root.Width - Ui.ScrollW;
            Ui.Cell(_root, _w, Loc.T("tab.waiting"), Theme.Muted, big: true);
        }

        /// <summary>Rebuilds every row from <paramref name="M"/>.</summary>
        public void Show(TrackerModel M)
        {
            ScrollHold.Clear(_root);
            var of = new List<TrackerModel> { M };
            if (!Draw(Unified.Unlocks(of), Unified.Arcanum(of), Unified.Collections(of), false) && M.NothingToCraft) Ui.Cell(_root, _w, M.NothingText, Theme.Muted);
        }

        /// <summary>Every tracked set at once, from the first one's model: what several sets need, then a section per set with only its own.</summary>
        public void ShowAll(TrackerModel model)
        {
            ScrollHold.Clear(_root);
            var models = model.All.ToList();
            var unlocks = Unified.Unlocks(models);
            var arcana = Unified.Arcanum(models);
            var collections = Unified.Collections(models);
            foreach (var only in new TrackerModel[] { null }.Concat(models))
            {
                var u = Unified.Section(unlocks, only);
                var a = Unified.Section(arcana, only);
                var c = Unified.Section(collections, only);
                var empty = u.Count + a.Count + c.Count == 0;
                if (empty && only?.NothingToCraft != true) continue;
                SetTags.Band(_root, _w, only);
                if (empty) Ui.Cell(_root, _w, only.NothingText, Theme.Muted);
                else Draw(u, a, c, true);
            }
        }

        /// <summary>The first cell of a row; with <paramref name="unified"/> the row is tinted, or tagged with the sets that share it.</summary>
        private static void What<T>(Card row, int width, SharedRow<T> r, bool unified, string text, Color color, string tip = null)
        {
            if (unified) SetTags.Tint(row, r.Of);
            if (!r.Shared) { Ui.Cell(row, width, text, color, tip); return; }
            var cell = SetTags.Cell(row, width);
            Ui.Cell(cell, width, text, color, tip);
            SetTags.Add(cell, width, r.Of);
        }

        /// <summary>Adds the rows of each kind under its title; false when there are none.</summary>
        private bool Draw(List<SharedRow<UnlockRow>> unlocks, List<SharedRow<ArcanumRow>> arcana, List<SharedRow<CollectionRow>> collections, bool unified)
        {
            // Required unlocks first, then the recommended ones under their own title (left out when the set has none).
            // A missing recommended unlock is marked in warning colour, not as an error.
            var uc = Ui.Columns(_w - 16 - 20 - Ui.ColGap - LinksW - Ui.ColGap, 45);
            var required = unlocks.Where(x => !x.Row.Def.Recommended).ToList();
            var recommended = unlocks.Where(x => x.Row.Def.Recommended).ToList();
            if (required.Count > 0) Ui.Title(_root, Loc.T("timegate.unlocks"), _w);
            foreach (var shared in required.Concat(recommended))
            {
                var u = shared.Row;
                if (recommended.Count > 0 && shared == recommended[0])
                {
                    Ui.Title(_root, Loc.T("timegate.recommended"), _w);
                    Ui.Cell(_root, _w, Loc.T("timegate.recommended.tip"), Theme.Muted);
                }
                var c = u.Def.Info ? Theme.Muted : (u.Done == true ? Theme.Good : (u.Done == false && !u.Def.Recommended ? Theme.Bad : Theme.Warn));
                var row = Ui.RowCard(_root, _w, c);
                if (u.Def.Info) new Badge("i", Theme.Muted) { Parent = row, Width = 20, BasicTooltipText = Loc.T("timegate.note") };
                else StatusIcon(row, u.Done, u.StatusLabel);
                What(row, uc[0], shared, unified, Loc.Data(u.Def.What), u.Done == true || u.Def.Info ? Theme.Muted : Theme.TitleC);
                Ui.Cell(row, uc[1], u.Def.Info ? "" : u.Details, Theme.Muted);
                using (unified ? SetTags.Guides(shared.Of) : null) Links(row, u.Def.Wiki ?? WikiName(u.Def.What), "unlock:" + u.Def.Check, Loc.T("timegate.what.unlock"));
            }

            if (arcana.Count > 0) Ui.Title(_root, Loc.T("timegate.arcanum"), _w);
            foreach (var shared in arcana)
            {
                var a = shared.Row;
                var row = Ui.RowCard(_root, _w, a.Done ? Theme.Good : Theme.Bad);
                StatusIcon(row, a.Done, a.Done ? Loc.T("status.done") : Loc.T("status.todo"));
                What(row, uc[0], shared, unified, Words.Slot(a.Piece.Slot) + ": " + Names.Of(a.Slot.Collection), a.Done ? Theme.Muted : Theme.TitleC,
                    string.Join("\n", new[] { a.Slot.Boss, a.Slot.Where }.Where(s => !string.IsNullOrEmpty(s))));
                Ui.Cell(row, uc[1], a.Progress, Theme.Muted);
                using (unified ? SetTags.Guides(shared.Of) : null) Links(row, a.Slot.Collection, "topic:arcanum", Loc.T("timegate.what.arcanum"));
            }

            if (collections.Count > 0) Ui.Title(_root, Loc.T("timegate.collections"), _w);
            foreach (var shared in collections)
            {
                var c = shared.Row;
                var row = Ui.RowCard(_root, _w, c.Done ? Theme.Good : Theme.Bad);
                StatusIcon(row, c.Done, c.Done ? Loc.T("status.done") : Loc.T("status.todo"));
                What(row, uc[0], shared, unified, Names.Item(c.Piece.ItemId, c.Piece.Name ?? c.Piece.Slot) + ": " + Names.Achievement(c.Collection.Id, c.Collection.Name),
                    c.Done ? Theme.Muted : Theme.TitleC, c.Collection.Where ?? "");
                Ui.Cell(row, uc[1], c.Progress, Theme.Muted);
                using (unified ? SetTags.Guides(shared.Of) : null) Links(row, c.Collection.Name, "topic:" + c.Collection.Topic, Loc.T("timegate.what.collection"));
            }
            return unlocks.Count + arcana.Count + collections.Count > 0;
        }

        /// <summary>Width of the Wiki and Guide button box.</summary>
        private const int LinksW = 2 * ItemUi.BtnW + 6;

        /// <summary>"Wiki" (search for <paramref name="wiki"/>) and, when a guide covers <paramref name="guideKey"/>, "Guide" buttons.</summary>
        internal static void Links(Container parent, string wiki, string guideKey, string what)
        {
            var box = new FlowPanel { Parent = parent, Width = LinksW, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            if (string.IsNullOrEmpty(wiki)) return;
            var w = new StandardButton { Parent = box, Text = Loc.T("links.wiki"), Width = ItemUi.BtnW, BasicTooltipText = Loc.F("timegate.wiki.tip", wiki) };
            w.Click += (s, e) => LinkButtons.OpenLink("https://wiki.guildwars2.com/index.php?search=" + System.Uri.EscapeDataString(wiki));
            if (!ItemUi.ShowGuide(guideKey)) return;
            var g = new StandardButton { Parent = box, Text = Loc.T("links.guide"), Width = ItemUi.BtnW, BasicTooltipText = Loc.F("links.guide.tip", what) };
            var row = ItemUi.GuideRow;
            g.Click += (s, e) => ItemUi.OpenGuide(guideKey, row);
        }

        /// <summary>Wiki search text for an unlock: "Mastery: Astral Craft (Astral Ward 2)" -> "Astral Craft", "Tailor 500 (...)" -> "Tailor".</summary>
        internal static string WikiName(string what)
        {
            var s = what ?? "";
            var p = s.IndexOf(" (", System.StringComparison.Ordinal);
            if (p > 0) s = s.Substring(0, p);
            if (s.StartsWith("Mastery: ", System.StringComparison.Ordinal)) s = s.Substring(9);
            s = s.Trim();
            if (s.EndsWith(" 500", System.StringComparison.Ordinal)) s = s.Substring(0, s.Length - 4);
            return s;
        }

        /// <summary>Green check when done, red cross when not, amber pill when unknown.</summary>
        internal static void StatusIcon(Container parent, bool? done, string tip)
        {
            if (done == null) { new Badge("?", Theme.Warn) { Parent = parent, Width = 20, BasicTooltipText = tip }; return; }
            Ui.CheckIcon(parent, done.Value, 20, tip);
        }

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
