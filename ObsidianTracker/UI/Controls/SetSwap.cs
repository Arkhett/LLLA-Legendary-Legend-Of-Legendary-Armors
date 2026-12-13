// The armor swap button of a tab, for "Farm more than one legendary armor".
// Used by the Today, Timegate, Materials, Craft & Forge, Pieces and History tabs.
using System;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// One tab's armor swap: a button at the right end of the tab's title row with the short name of the shown armor; a click
    /// shows the other one. The tab's tint and title take the shown armor's colours. Each tab keeps its own choice through
    /// refreshes. With one armor the button is hidden and the tab shows the first.
    /// </summary>
    internal sealed class SetSwap
    {
        private readonly StandardButton _btn;
        private readonly Action<TrackerModel> _show;
        private readonly Panel _tint;
        private readonly Heading _title;
        private TrackerModel _model;
        private bool _second;

        /// <summary>
        /// Adds the button to <paramref name="page"/> at <paramref name="at"/> (in the title row); <paramref name="tint"/> and
        /// <paramref name="title"/> are the tab's own tint panel and title; <paramref name="show"/> draws the tab.
        /// </summary>
        public SetSwap(Container page, Point at, Panel tint, Heading title, Action<TrackerModel> show)
        {
            _show = show;
            _tint = tint;
            _title = title;
            _btn = new StandardButton { Parent = page, Location = at, Width = TabShell.CornerBtnW, Visible = false };
            _btn.Click += (s, e) =>
            {
                if (_model?.Second == null) return;
                _second = !_second;
                Show(_model);
            };
        }

        /// <summary>Draws the tab from <paramref name="model"/> (the first armor's model), or from its <see cref="TrackerModel.Second"/> when picked.</summary>
        public void Show(TrackerModel model)
        {
            _model = model;
            var other = model.Second;
            if (other == null) _second = false;
            _btn.Visible = other != null;
            var shown = _second ? other : model;
            if (other != null)
            {
                _btn.Text = Name(shown);
                _btn.BasicTooltipText = "This tab shows the " + Name(shown) + " " + shown.Req.Weight.ToString().ToLowerInvariant()
                    + " armor. Click for the " + Name(_second ? model : other) + " " + (_second ? model : other).Req.Weight.ToString().ToLowerInvariant() + " one.";
            }
            using (Look(shown))
            {
                _tint.BackgroundColor = Theme.Shade;
                _title.Color = Theme.TitleC;
                _show(shown);
            }
        }

        private static string Name(TrackerModel m) => m.Req.Set.ShortName;

        /// <summary>The colours of a set (its palette with the user's colour picks); the main window sets it.</summary>
        public static Func<SetDef, System.Collections.Generic.IDictionary<string, int[]>> PaletteOf = set => null;

        /// <summary>
        /// Opened around every build of a tab's controls: for the second armor's model, that armor's colours and no Guide buttons
        /// (the guides cover the first armor's set) until disposed; for the first armor's, nothing.
        /// </summary>
        public static IDisposable Look(TrackerModel m)
        {
            if (m == null || !m.IsSecond || m.Req == null) return new Undo(null);
            var colours = Theme.Scope(PaletteOf(m.Req.Set));
            var guidesOff = ItemUi.GuidesOff;
            ItemUi.GuidesOff = true;
            return new Undo(() => { ItemUi.GuidesOff = guidesOff; colours.Dispose(); });
        }

        private sealed class Undo : IDisposable
        {
            private Action _undo;
            public Undo(Action undo) { _undo = undo; }
            public void Dispose() { _undo?.Invoke(); _undo = null; }
        }
    }
}
