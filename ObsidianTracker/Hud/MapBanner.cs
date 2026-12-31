// Map banner and HUD strip: the arrival banner on a map change and the strip's text and drag handling.
// Part of the module class.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Microsoft.Xna.Framework;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
        // Map arrival banner time on screen: the user picks 1 to 10 seconds in Settings.
        private const int BannerMinSeconds = 1, BannerMaxSeconds = 10;
        /// <summary>HUD strip settings: whether it shows, its text, colours, size and position.</summary>
        private readonly StripSettings _stripCfg = new StripSettings();
        /// <summary>The on-screen strip; null before load.</summary>
        private HudStrip _strip;
        // Timegate finish estimate of the strip's legendaries (FinishOf), for the HUD strip; null without enough history.
        private DateTime? _finishUtc;
        // Today tasks of every tracked set (Today.Merged), for the banner and the weekly notices; made again with each
        // shown model and after a tick.
        private List<TodayRow> _tasks = new List<TodayRow>();
        // The legendaries ticked for the strip that have a piece picked, with their piece rows, and the Today tasks of those; made by FillStrip.
        private List<(TrackerModel M, List<PieceRow> Pieces)> _stripSets = new List<(TrackerModel M, List<PieceRow> Pieces)>();
        private List<TodayRow> _stripTasks = new List<TodayRow>();

        /// <summary>
        /// Takes the legendaries ticked in Settings from the shown model: their tasks, piece rows and finish date. One with every piece
        /// omitted (no gear item picked) is left out, so with nothing picked the strip does not show.
        /// </summary>
        private void FillStrip()
        {
            _stripSets = StripTrack.OnStrip(_model, _stripCfg.Hidden.Value);
            FillStripTasks();
            _finishUtc = FinishOf(_stripSets.Select(s => s.M).ToList());
        }

        /// <summary>The strip's tasks again, after a tick.</summary>
        private void FillStripTasks() => _stripTasks = Today.MergedOf(_stripSets.Select(s => s.M).ToList());

        /// <summary>A legendary ticked or unticked for the strip.</summary>
        private void OnStripHiddenChanged(object sender, ValueChangedEventArgs<string> e)
        {
            if (_model != null) FillStrip();
        }

        /// <summary>Once a second: the HUD strip's text, shown in game with the world map closed, with a live model and while the setting is on and a legendary is ticked.</summary>
        private void TickStrip(DateTime now)
        {
            if (_strip == null) return;
            var c = _stripCfg;
            _strip.Visible = c.Show.Value && _model != null && !_model.Saved && _stripSets.Count > 0 && GameService.GameIntegration.Gw2Instance.IsInGame
                && !GameService.Gw2Mumble.UI.IsMapOpen;
            if (!_strip.Visible) return;
            StripSettings.TextColors.TryGetValue(c.TextColor.Value, out var fixedColor);
            var back = (StripSettings.Backs.TryGetValue(c.Back.Value, out var b) ? b : Microsoft.Xna.Framework.Color.Black) * (MathHelper.Clamp(c.Opacity.Value, 0, 100) / 100f);
            var count = MathHelper.Clamp(c.Next.Value, 1, StripSettings.MaxNext);
            // Task lines on now or soon take the Today tab's colours whatever the text colour; later tasks and the other lines take the text colour.
            var baseColor = fixedColor ?? Theme.Text;
            var lineColors = Today.StripTimings(_stripTasks, now, count)
                .Select(t => t == Timing.Now || t == Timing.Soon ? Theme.Of(t) : baseColor).ToList();
            var text = Today.StripText(_stripTasks, now, _finishUtc, _model.Tz, count, c.Today.Value, _weeklyNotices.Value);
            var extra = StripTrack.Lines(_stripSets, c.Progress.Value, c.Piece.Value, StripTrack.Keys(c.Items.Value, _stripSets[0].M.Req.Set.Id));
            if (extra.Count > 0) text += "\n" + string.Join("\n", extra);
            _strip.SetText(text, baseColor, back, Theme.Font(Theme.SizeOf(c.Size.Value)), lineColors);
        }

        /// <summary>Strip clicked: opens the window.</summary>
        private void OnStripClicked(object sender, EventArgs e) => _window.Show();

        /// <summary>Strip drag ended: save the new spot.</summary>
        private void OnStripMoved(object sender, EventArgs e)
        {
            _stripCfg.X.Value = _strip.Location.X;
            _stripCfg.Y.Value = _strip.Location.Y;
        }

        /// <summary>Marks the Today tasks of the new map and, when some are still to do, names them in an on-screen banner.</summary>
        private void OnMapChanged(object sender, ValueEventArgs<int> e)
        {
            if (_unloaded || _today == null) return;
            _today.SetMap(e.Value);
            var here = Today.PendingOn(_tasks, e.Value);
            if (here.Count == 0 || !_showBanner.Value) return;
            // named by the sets the tasks come from, not always the first one
            var sets = Today.SetsWith(_model, here);
            var label = sets.Count > 0 ? string.Join(" / ", sets.Select(d => d.WordLabel).Distinct()) : (_session.Req?.Set ?? SetData.LoadSet(_session.Id)).WordLabel;
            Notice.Show(Loc.F("banner.map", label, here.Count == 1 ? Loc.T("banner.task.one") : Loc.F("banner.task.many", here.Count)) + "\n"
                + string.Join(", ", here.Select(t => t.Task)),
                MathHelper.Clamp(_bannerSeconds.Value, BannerMinSeconds, BannerMaxSeconds), "map");
        }
    }
}
