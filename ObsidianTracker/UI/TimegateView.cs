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
            Ui.Cell(_root, _w, Loc.T("tab.waiting"), Theme.Muted, big: true);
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

            Ui.Title(_root, Loc.T("timegate.title"), _w);
            // icon | Resource | Have / need | Your pace/day | Max/day | Days (you) | Days (max) | Limit
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - Ui.ColGap, 22, 16, 12, 8, 10, 10);
            TableHead.Add(_root, _w, cols, new[] { Loc.T("timegate.col.resource"), Loc.T("timegate.col.have"), Loc.T("timegate.col.pace"), Loc.T("timegate.col.max"), Loc.T("timegate.col.daysYou"), Loc.T("timegate.col.daysMax"), Loc.T("timegate.col.limit") });
            foreach (var r in plan.Rows)
            {
                var color = r.Mat.Left <= 0 ? Theme.Good : Theme.Of(r.Urgency);
                var row = Ui.RowCard(_root, _w, color);
                var tip = string.Join("\n", new[] { r.Gate.Gate, r.Gate.Extra, r.Gate.Competes, r.Mat.Def.How }.Where(s => !string.IsNullOrEmpty(s)));
                ItemUi.Icon(row, M, r.Mat);
                ItemUi.Name(row, cols[0], M, r.Mat).BasicTooltipText = ItemUi.Tip(M, r.Mat) + "\n\n" + tip;
                Ui.Bar(row, cols[1] - 10, r.Mat.Pct, color, Ui.Count(r.Mat.Got, r.Mat.Full));
                Ui.Cell(row, cols[2], r.PaceText);
                Ui.Cell(row, cols[3], r.Gate.PerDay.HasValue ? r.Gate.PerDay.Value.ToString("0.#") : "-", Theme.Muted);
                var days = new FlowPanel { Parent = row, Width = cols[4], HeightSizingMode = SizingMode.AutoSize };
                new Badge(r.DaysYouText, color) { Parent = days };
                Ui.Cell(row, cols[5], r.DaysMaxText, Theme.Muted);
                Ui.Cell(row, cols[6], r.Gate.Gate, Theme.Muted, tip);
            }

            // Required unlocks first, then the recommended ones under their own title (left out when the set has none).
            // A missing recommended unlock is marked in warning colour, not as an error.
            var uc = Ui.Columns(_w - 16 - 20 - Ui.ColGap - LinksW - Ui.ColGap, 45);
            var unlocks = Views.Unlocks(M);
            var required = unlocks.Where(u => !u.Def.Recommended).ToList();
            var recommended = unlocks.Where(u => u.Def.Recommended).ToList();
            Ui.Title(_root, Loc.T("timegate.unlocks"), _w);
            foreach (var u in required.Concat(recommended))
            {
                if (recommended.Count > 0 && u == recommended[0])
                {
                    Ui.Title(_root, Loc.T("timegate.recommended"), _w);
                    Ui.Cell(_root, _w, Loc.T("timegate.recommended.tip"), Theme.Muted);
                }
                var c = u.Def.Info ? Theme.Muted : (u.Done == true ? Theme.Good : (u.Done == false && !u.Def.Recommended ? Theme.Bad : Theme.Warn));
                var row = Ui.RowCard(_root, _w, c);
                if (u.Def.Info) new Badge("i", Theme.Muted) { Parent = row, Width = 20, BasicTooltipText = Loc.T("timegate.note") };
                else StatusIcon(row, u.Done, u.StatusLabel);
                Ui.Cell(row, uc[0], Loc.Data(u.Def.What), u.Done == true || u.Def.Info ? Theme.Muted : Theme.TitleC);
                Ui.Cell(row, uc[1], u.Def.Info ? "" : u.Details, Theme.Muted);
                Links(row, u.Def.Wiki ?? WikiName(u.Def.What), "unlock:" + u.Def.Check, Loc.T("timegate.what.unlock"));
            }

            var arcana = Views.Arcanum(M);
            if (arcana.Count > 0) Ui.Title(_root, Loc.T("timegate.arcanum"), _w);
            foreach (var a in arcana)
            {
                var row = Ui.RowCard(_root, _w, a.Done ? Theme.Good : Theme.Bad);
                StatusIcon(row, a.Done, a.Done ? Loc.T("status.done") : Loc.T("status.todo"));
                Ui.Cell(row, uc[0], Words.Slot(a.Piece.Slot) + ": " + Names.Of(a.Slot.Collection), a.Done ? Theme.Muted : Theme.TitleC,
                    string.Join("\n", new[] { a.Slot.Boss, a.Slot.Where }.Where(s => !string.IsNullOrEmpty(s))));
                Ui.Cell(row, uc[1], a.Progress, Theme.Muted);
                Links(row, a.Slot.Collection, "topic:arcanum", Loc.T("timegate.what.arcanum"));
            }
        }

        private StandardButton _reset;

        /// <summary>Once a second: an armed reset button that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_reset == null || _armedUntil == default || System.DateTime.UtcNow < _armedUntil) return;
            _armedUntil = default;
            _reset.Text = ResetText;
        }

        private static string ResetText => Loc.T("timegate.reset");
        private static string ConfirmText => Loc.T("timegate.reset.confirm");

        /// <summary>
        /// "Reset timegate progress": the first click asks for a second within 5 seconds; the second makes the pace and days count
        /// only refreshes from now on, for the current set.
        /// </summary>
        private void ResetButton()
        {
            var b = _reset = new StandardButton
            {
                Parent = _root, Text = ResetText, Width = 220,
                BasicTooltipText = Loc.T("timegate.reset.tip"),
            };
            b.Click += (s, e) =>
            {
                var now = System.DateTime.UtcNow;
                if (now < _armedUntil) { _armedUntil = default; b.Text = ResetText; _onReset?.Invoke(); return; }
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
            var w = new StandardButton { Parent = box, Text = Loc.T("links.wiki"), Width = ItemUi.BtnW, BasicTooltipText = Loc.F("timegate.wiki.tip", wiki) };
            w.Click += (s, e) => TodayView.OpenLink("https://wiki.guildwars2.com/index.php?search=" + System.Uri.EscapeDataString(wiki));
            if (!ItemUi.ShowGuide(guideKey)) return;
            var g = new StandardButton { Parent = box, Text = Loc.T("links.guide"), Width = ItemUi.BtnW, BasicTooltipText = Loc.F("links.guide.tip", what) };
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
