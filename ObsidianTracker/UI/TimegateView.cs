// Timegate Plan tab: the bottleneck headline, time-gated resources, required unlocks and Arcanum collections.
// Drawn from Views.Timegates, Views.Unlocks and Views.Arcanum by the main window part of the module.
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Timegate Plan tab: a headline card with the bottleneck, each time-gated resource as a row card
    /// (progress bar, the player's pace, days left in a coloured pill), then the unlocks and Arcanum collections the set needs (only the ticked piece's collection with "farm only this piece").
    /// </summary>
    internal sealed class TimegateView
    {
        private readonly FlowPanel _root;
        private readonly int _w;
        private readonly System.Action _onReset;
        // The reset button's first click arms it until this time; a second click before then resets.
        private System.DateTime _armedUntil;

        /// <summary>Builds the tab in <paramref name="parent"/> with a waiting note until the first model arrives; <paramref name="onReset"/> runs on a confirmed "Reset timegate progress".</summary>
        public TimegateView(Container parent, System.Action onReset)
        {
            _onReset = onReset;
            _root = new FlowPanel
            {
                Parent = parent, Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, Theme.RowGap), CanScroll = true,
            };
            _w = _root.Width - Ui.ScrollW;
            Ui.Cell(_root, _w, "Waiting for the first refresh...", Theme.Muted, big: true);
        }

        /// <summary>Rebuilds the headline and every row from <paramref name="M"/>.</summary>
        public void Show(TrackerModel M)
        {
            _root.ClearChildren();
            var plan = Views.Timegates(M);

            // Headline card: bottleneck icon + text in the urgency colour.
            var urg = Theme.Of(plan.Bottleneck?.Urgency ?? Urgency.None);
            var hero = Ui.RowCard(_root, _w, urg);
            hero.Background = Theme.Card;
            hero.OuterControlPadding = new Vector2(12, 10);
            if (plan.Bottleneck != null) ItemUi.Icon(hero, M, plan.Bottleneck.Mat);
            var txt = Ui.Cell(hero, _w - 80, plan.BottleneckText, urg, big: true);
            txt.Font = Theme.SectionFont;
            txt.ShowShadow = true;
            ResetButton();

            Ui.Title(_root, "Time-gated materials", _w);
            // icon | Resource | Have / need | Your pace/day | Max/day | Days (you) | Days (max) | Limit
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - Ui.ColGap, 22, 16, 12, 8, 10, 10);
            TableHead.Add(_root, _w, cols, new[] { "Resource", "Have / need", "Your pace / day", "Max / day", "Days (you)", "Days (max)", "Limit" });
            foreach (var r in plan.Rows)
            {
                var color = r.Mat.Left <= 0 ? Theme.Good : Theme.Of(r.Urgency);
                var row = Ui.RowCard(_root, _w, color);
                var tip = string.Join("\n", new[] { r.Gate.Gate, r.Gate.Extra, r.Gate.Competes, r.Mat.Def.How }.Where(s => !string.IsNullOrEmpty(s)));
                ItemUi.Icon(row, M, r.Mat);
                ItemUi.Name(row, cols[0], M, r.Mat).BasicTooltipText = ItemUi.Tip(M, r.Mat) + "\n\n" + tip;
                Ui.Bar(row, cols[1] - 10, r.Mat.Pct, color, Ui.Count(r.Mat.Have, r.Mat.Need));
                Ui.Cell(row, cols[2], r.PaceText);
                Ui.Cell(row, cols[3], r.Gate.PerDay.HasValue ? r.Gate.PerDay.Value.ToString("0.#") : "-", Theme.Muted);
                var days = new FlowPanel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                new Badge(r.DaysYouText, color) { Parent = days };
                Ui.Cell(row, cols[5], r.DaysMaxText, Theme.Muted);
                Ui.Cell(row, cols[6], r.Gate.Gate, Theme.Muted, tip);
            }

            Ui.Title(_root, "Required unlocks", _w);
            var uc = Ui.Columns(_w - 16 - 20 - Ui.ColGap - LinksW - Ui.ColGap, 45);
            foreach (var u in Views.Unlocks(M))
            {
                var c = u.Def.Info ? Theme.Muted : (u.Done == true ? Theme.Good : (u.Done == false ? Theme.Bad : Theme.Warn));
                var row = Ui.RowCard(_root, _w, c);
                if (u.Def.Info) new Badge("i", Theme.Muted) { Parent = row, Width = 20, BasicTooltipText = "Note: nothing to tick" };
                else StatusIcon(row, u.Done, u.StatusLabel);
                Ui.Cell(row, uc[0], u.Def.What, u.Done == true || u.Def.Info ? Theme.Muted : Theme.TitleC);
                Ui.Cell(row, uc[1], u.Def.Info ? "" : u.Details, Theme.Muted);
                Links(row, u.Def.Wiki ?? WikiName(u.Def.What), "unlock:" + u.Def.Check, "this unlock");
            }

            var arcana = Views.Arcanum(M);
            if (arcana.Count > 0) Ui.Title(_root, "Arcanum collections", _w);
            foreach (var a in arcana)
            {
                var row = Ui.RowCard(_root, _w, a.Done ? Theme.Good : Theme.Bad);
                StatusIcon(row, a.Done, a.Done ? "Done" : "To do");
                Ui.Cell(row, uc[0], a.Piece.Slot + ": " + a.Slot.Collection, a.Done ? Theme.Muted : Theme.TitleC,
                    string.Join("\n", new[] { a.Slot.Boss, a.Slot.Where }.Where(s => !string.IsNullOrEmpty(s))));
                Ui.Cell(row, uc[1], a.Progress, Theme.Muted);
                Links(row, a.Slot.Collection, "topic:arcanum", "the Arcanum collections");
            }
        }

        private StandardButton _reset;

        /// <summary>Once a second: an armed reset button that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_reset != null && _reset.Text == ConfirmText && System.DateTime.UtcNow >= _armedUntil) _reset.Text = ResetText;
        }

        private const string ResetText = "Reset timegate progress";
        private const string ConfirmText = "Click again to reset";

        /// <summary>
        /// "Reset timegate progress": the first click asks for a second within 5 seconds; the second makes the pace and days count
        /// only refreshes from now on, for the current set.
        /// </summary>
        private void ResetButton()
        {
            var b = _reset = new StandardButton
            {
                Parent = _root, Text = ResetText, Width = 220,
                BasicTooltipText = "Starts the pace and days estimates over from now, for this set. Your items are not touched.\nUseful after a break or a big trade-in.",
            };
            b.Click += (s, e) =>
            {
                var now = System.DateTime.UtcNow;
                if (now < _armedUntil) { _armedUntil = default; _onReset?.Invoke(); return; }
                _armedUntil = now.AddSeconds(5);
                b.Text = ConfirmText;
            };
        }

        /// <summary>Width of the Wiki and Guide button box.</summary>
        private const int LinksW = 2 * ItemUi.BtnW + 6;

        /// <summary>"Wiki" (search for <paramref name="wiki"/>) and, when a guide covers <paramref name="guideKey"/>, "Guide" buttons.</summary>
        private static void Links(Container parent, string wiki, string guideKey, string what)
        {
            var box = new FlowPanel { Parent = parent, Width = LinksW, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            if (string.IsNullOrEmpty(wiki)) return;
            var w = new StandardButton { Parent = box, Text = "Wiki", Width = ItemUi.BtnW, BasicTooltipText = "Searches the wiki for \"" + wiki + "\" in your browser" };
            w.Click += (s, e) => TodayView.OpenLink("https://wiki.guildwars2.com/index.php?search=" + System.Uri.EscapeDataString(wiki));
            if (!ItemUi.ShowGuide(guideKey)) return;
            var g = new StandardButton { Parent = box, Text = "Guide", Width = ItemUi.BtnW, BasicTooltipText = "Opens the guide for " + what + " in the Guides tab" };
            g.Click += (s, e) => ItemUi.OpenGuide(guideKey);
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
