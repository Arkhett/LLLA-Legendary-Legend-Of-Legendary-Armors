// Map banner and HUD strip: the arrival banner on a map change and the strip's text and drag handling.
// Part of the module class.
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using LLLA.Api;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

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
        // Timegate finish estimate of the shown model, for the HUD strip; null without enough history.
        private DateTime? _finishUtc;
        // Piece rows of the shown model, for the strip's progress and piece lines; set with each shown model.
        private List<PieceRow> _stripPieces;

        /// <summary>Once a second: the HUD strip's text, shown in game with the world map closed, with a model and while the setting is on.</summary>
        private void TickStrip(DateTime now)
        {
            if (_strip == null) return;
            var c = _stripCfg;
            _strip.Visible = c.Show.Value && _model != null && !_model.Saved && GameService.GameIntegration.Gw2Instance.IsInGame
                && !GameService.Gw2Mumble.UI.IsMapOpen;
            if (!_strip.Visible) return;
            StripSettings.TextColors.TryGetValue(c.TextColor.Value, out var fixedColor);
            var back = (StripSettings.Backs.TryGetValue(c.Back.Value, out var b) ? b : Microsoft.Xna.Framework.Color.Black) * (MathHelper.Clamp(c.Opacity.Value, 0, 100) / 100f);
            var count = MathHelper.Clamp(c.Next.Value, 1, StripSettings.MaxNext);
            // Task lines on now or soon take the Today tab's colours whatever the text colour; later tasks and the other lines take the text colour.
            var baseColor = fixedColor ?? Theme.Text;
            var lineColors = Today.StripTimings(_today.Rows, now, count)
                .Select(t => t == Timing.Now || t == Timing.Soon ? Theme.Of(t) : baseColor).ToList();
            var text = Today.StripText(_today.Rows, now, _finishUtc, _model.Tz, count, c.Today.Value, _weeklyNotices.Value);
            var extra = StripTrack.Lines(_model, _stripPieces, c.Progress.Value, c.Piece.Value, StripTrack.Keys(c.Items.Value, _model.Req.Set.Id));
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
            var here = _today.PendingOn(e.Value);
            if (here.Count == 0 || !_showBanner.Value) return;
            // The banner is one fixed-width line: long task lists wrap instead of running off its edges.
            ScreenNotification.ShowNotification(Loc.F("banner.map", (_session.Req?.Set ?? SetData.LoadSet(_session.Id)).WordLabel, here.Count == 1 ? Loc.T("banner.task.one") : Loc.F("banner.task.many", here.Count)) + "\n"
                + Text.Wrap(string.Join(", ", here.Select(t => t.Task)), 50, 3), ScreenNotification.NotificationType.Info, null,
                MathHelper.Clamp(_bannerSeconds.Value, BannerMinSeconds, BannerMaxSeconds));
        }
    }
}
