// The set dropdown of a tab, for "Farm more than one legendary set".
// Used by the Today, Timegate, Requirements, Materials, Craft & Forge, Pieces and History tabs.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>The tracked set picked in the dropdowns, shared by every tab.</summary>
    internal sealed class SetPick
    {
        /// <summary>The picked set (<see cref="TrackerModel.Key"/>); null = the first.</summary>
        public string Key;
        /// <summary>Called after a dropdown changed <see cref="Key"/>; the main window sets it.</summary>
        public Action Changed;
    }

    /// <summary>
    /// One tab's dropdown of the tracked sets at the right end of the tab's title row. A pick shows that set here at once and on every
    /// other tab when it opens (<see cref="CatchUp"/>). The tab's tint and title take the shown set's colours. With one set the dropdown is
    /// hidden and the tab shows it; with "Unify all tracked legendary tabs" it is hidden too and the tab shows all of them.
    /// </summary>
    internal sealed class SetSwap
    {
        private readonly SetPick _pick;
        private readonly Dropdown _box;
        private readonly Action<TrackerModel> _show, _showAll;
        private readonly Panel _tint;
        private readonly Heading _title;
        private TrackerModel _model;
        private readonly int _right;
        // Texts in the dropdown, one per tracked set in list order.
        private List<string> _names = new List<string>();
        // The set the tab was last drawn for.
        private string _drawn;
        private bool _filling;

        /// <summary>
        /// Adds the dropdown to <paramref name="page"/> at <paramref name="at"/> (in the title row); <paramref name="tint"/> and
        /// <paramref name="title"/> are the tab's own tint panel and title; <paramref name="show"/> draws the tab, <paramref name="showAll"/> draws all sets at once
        /// from the first set's model.
        /// </summary>
        public SetSwap(SetPick pick, Container page, Point at, Panel tint, Heading title, Action<TrackerModel> show, Action<TrackerModel> showAll)
        {
            _pick = pick;
            _show = show;
            _showAll = showAll;
            _tint = tint;
            _title = title;
            _right = at.X + TabShell.CornerBtnW;
            _box = new Dropdown { Parent = page, Location = at, Width = TabShell.CornerBtnW, Visible = false };
            _box.ValueChanged += (s, e) =>
            {
                if (_filling || _model == null) return;
                var set = _model.All.ElementAtOrDefault(_names.IndexOf(e.CurrentValue));
                if (set == null || set == Shown) return;
                _pick.Key = set.Key;
                Show(_model);
                _pick.Changed?.Invoke();
            };
        }

        /// <summary>The model the tab shows: the picked set's, or the first set's when none is picked or the picked one is gone; null before the first <see cref="Show"/>.</summary>
        public TrackerModel Shown => _model?.More.FirstOrDefault(m => m.Key == _pick.Key) ?? _model;

        /// <summary>Draws the tab again when another tab picked a different set since.</summary>
        public void CatchUp()
        {
            if (_model != null && _model.More.Count > 0 && !Unify() && Shown.Key != _drawn) Show(_model);
        }

        /// <summary>Draws the tab from <paramref name="model"/> (the first set's model), or from the picked one of its <see cref="TrackerModel.More"/>.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            if (Unify() && model.More.Count > 0)
            {
                // the window keeps the first set's colours
                _box.Visible = false;
                _tint.BackgroundColor = Theme.Shade;
                _title.Color = Theme.TitleC;
                _showAll(model);
                return;
            }
            var shown = Shown;
            var before = _drawn;
            _drawn = model.More.Count > 0 ? shown.Key : null;
            _box.Visible = model.More.Count > 0;
            if (_box.Visible) Fill(shown);
            // another set than the one drawn last: its lists start at the top
            using (before != null && _drawn != null && before != _drawn ? ScrollHold.FromTop() : null)
            using (Look(shown))
            {
                _tint.BackgroundColor = Theme.Shade;
                _title.Color = Theme.TitleC;
                _show(shown);
            }
        }

        /// <summary>Puts the tracked sets in the dropdown, with <paramref name="shown"/> selected. The items stay as they are while the names do, as the list can be open.</summary>
        private void Fill(TrackerModel shown)
        {
            var names = _model.All.Select(SetTags.Name).ToList();
            // the dropdown only knows its texts: equal ones get their place in the list
            names = names.Select((n, i) => names.Count(x => x == n) > 1 ? n + " " + (i + 1) : n).ToList();
            _filling = true;
            if (!names.SequenceEqual(_names))
            {
                _names = names;
                _box.Items.Clear();
                foreach (var n in names) _box.Items.Add(n);
                // long names grow it to the left, into the free part of the title row
                _box.Width = names.Select(n => (int)Math.Ceiling(Blish_HUD.GameService.Content.DefaultFont14.MeasureString(n).Width) + 44).Max(w => Math.Max(w, TabShell.CornerBtnW));
                _box.Left = _right - _box.Width;
            }
            _box.SelectedItem = names[shown.Place];
            _filling = false;
            _box.BasicTooltipText = Ui.Tip(Loc.F("setswap.tip.pick", Words.WithWeight(Words.SetName(shown.Req), shown.Req)));
        }

        /// <summary>"Unify all tracked legendary tabs" is ticked; the main window sets it.</summary>
        public static Func<bool> Unify = () => false;

        /// <summary>The colours of a tracked legendary (its set's palette with the user's colour picks); the main window sets it.</summary>
        public static Func<Req, IDictionary<string, int[]>> PaletteOf = req => null;

        /// <summary>
        /// Opened around every build of a tab's controls: its Guide buttons open that set's guides, and each set has its own
        /// colours, until disposed.
        /// </summary>
        public static IDisposable Look(TrackerModel m)
        {
            if (m == null || m.Req == null) return new Undo(null);
            // The first set's colours too: nested inside a later set's Look, a window of the first set keeps its own.
            var palette = PaletteOf(m.Req);
            var colours = palette == null ? null : Theme.Scope(palette);
            var guideRow = ItemUi.GuideRow;
            ItemUi.GuideRow = m.Key;
            return new Undo(() => { ItemUi.GuideRow = guideRow; colours?.Dispose(); });
        }

        /// <summary>Runs an action once, when disposed.</summary>
        internal sealed class Undo : IDisposable
        {
            private Action _undo;
            public Undo(Action undo) { _undo = undo; }
            public void Dispose() { _undo?.Invoke(); _undo = null; }
        }
    }
}
