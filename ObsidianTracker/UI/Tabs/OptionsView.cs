// Settings tab: the module's options on one page, each control bound to a Blish HUD setting.
// Built by the main window part of the module and disposed with it.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Settings tab: the module's options on one page (armor set and weight, HUD strip, guides, crafting, notices, window key, data, colours and the reset of all settings).
    /// Each option explains itself in a hover tooltip. Each control writes its <see cref="SettingEntry{T}"/> and follows it back,
    /// so a change made elsewhere shows here too.
    /// </summary>
    internal sealed class OptionsView : IDisposable
    {
        private readonly OptionRows _rows;
        private readonly PiecePickers _pieces;
        private readonly TrackingSection _tracking;
        private readonly DataButtons _data;
        private readonly ColorSection _colorSection;
        private readonly ConfirmButton _resetAll;
        private readonly FlowPanel _list, _warn;
        private string _warnKey;
        /// <summary>Scroll offset of the list at dispose; restored by the next instance.</summary>
        private static int _scroll;
        private readonly ScrollHold _hold;

        /// <summary>Builds the Settings tab in <paramref name="parent"/>; each argument is the setting its control edits.</summary>
        public OptionsView(Panel parent, SettingEntry<string> set, IList<SetDef> sets, SettingEntry<ArmorWeight> weight, SettingEntry<bool> suffused, SettingEntry<bool> singlePiece, StripSettings strip,
                           SettingEntry<bool> banner, SettingEntry<int> bannerSeconds, SettingEntry<bool> reminders, SettingEntry<bool> weeklyNotices, SettingEntry<bool> readyNotices, SettingEntry<int> priceDip, SettingEntry<int> priceDipRate, SettingEntry<bool> showTips,
                           SettingEntry<int> guideSize, SettingEntry<string> colors, SettingEntry<int> shardSilver, SettingEntry<int> priceGreen, SettingEntry<int> priceRed, SettingEntry<bool> priceFill,
                           SettingEntry<bool> multiSet, SettingEntry<bool> unify, SettingEntry<bool> unifyPicked, SettingEntry<string> rowColors, Action resetColors, Action resetAll, IList<TrackedSet> tracked, Action<List<TrackedSet>> onTracked, SettingEntry<KeyBinding> toggleKey,
                           Func<string> exportData, Func<string> importData, Func<string> importSource,
                           Req req, IReadOnlyList<Req> more, Func<Req, string, int> picked, Action<Req, string, int> onPick)
        {
            _list = new FlowPanel
            {
                Parent = parent, Size = parent.Size, CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 6), OuterControlPadding = new Vector2(10, 6),
            };
            _rows = new OptionRows(_list, parent.Width - 30);
            // a pick can leave "Farm a single piece" or "Unify" with nothing to choose between
            Action picksChanged = null;
            _pieces = new PiecePickers(_rows, picked, (r, group, want) => { onPick(r, group, want); picksChanged?.Invoke(); });

            // API problems in red on top (hidden while there are none); filled by SetWarnings.
            _warn = new FlowPanel
            {
                Parent = _list, Width = _rows.W, HeightSizingMode = SizingMode.AutoSize, Visible = false,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4),
            };

            // Where to report a wrong translation, after the names left in English; not shown in English. A click opens the page.
            if (Loc.Translated)
            {
                new Label { Parent = _list, Width = _rows.W, AutoSizeHeight = true, Font = Theme.BodyFont, TextColor = Theme.Muted, Text = Theme.Wrap(Theme.BodyFont, Loc.T("options.names"), _rows.W - 2) };
                var note = new Label
                {
                    Parent = _list, Width = _rows.W, AutoSizeHeight = true, Font = Theme.BodyFont, TextColor = Theme.Muted,
                    Text = Theme.Wrap(Theme.BodyFont, Loc.F("options.translation", ModuleIds.RepoUrl), _rows.W - 2), BasicTooltipText = Ui.Tip(Loc.T("options.translation.tip")),
                };
                note.Click += (s, e) => LinkButtons.OpenLink(ModuleIds.RepoUrl);
            }

            new Heading(Loc.T("options.track"), _rows.W) { Parent = _list };
            _rows.Toggle(multiSet, Loc.T("options.multi"), Loc.T("options.multi.tip"));
            if (multiSet.Value) _rows.Toggle(unify, Loc.T("options.unify"), Loc.T("options.unify.tip"));
            var current = sets.FirstOrDefault(d => d.Id == set.Value) ?? SetDef.Obsidian();
            // one set whose pieces are picked: the tick list works on the whole set, also while each pick has a row of its own
            var whole = current.PickPieces && !multiSet.Value ? req?.For(null) : null;
            int Picks() => whole == null ? 0 : OmitList.Items(whole).Count(g => picked(whole, g) > 0);
            FlowPanel unifyRow = null;
            if (multiSet.Value) TrackedRows.Add(_rows, tracked, sets, onTracked,
                (row, t) => _pieces.AddCopies(row, new[] { req }.Concat(more).FirstOrDefault(r => r != null && r.Set.Id == t.Set && r.Only == t.Piece)));
            else
            {
                if (whole != null)
                {
                    unifyRow = _rows.Row();
                    _rows.Toggle(unifyRow, unifyPicked, Loc.T("options.unify"), Loc.T("options.unify.picked.tip"));
                    unifyRow.Visible = Picks() > 1;
                }
                _rows.Pick(Loc.T("options.set"), Loc.T("options.set.tip"),
                     set, sets.Select(d => d.Label).ToArray(), n => sets.FirstOrDefault(d => d.Label == n)?.Id ?? set.Value,
                     id => sets.FirstOrDefault(d => d.Id == id)?.Label ?? id);
            }

            new Heading(current.Weightless ? current.Label : Loc.T("options.armor"), _rows.W) { Parent = _list };
            var weights = Enum.GetNames(typeof(ArmorWeight));
            // with the list on, the weight is picked in the set's own row
            var offersSingle = OmitList.OffersSingle(current, multiSet.Value);
            var weightRow = current.Weightless || multiSet.Value ? offersSingle ? _rows.Row() : null : _rows.Pick(Loc.T("options.weight"), Loc.T("options.weight.tip"),
                 weight, weights.Select(Words.Weight).ToArray(), s => ParseWeight(weights, s), v => Words.Weight(v.ToString()));
            // the one tier 2 / variants switch serves every tracked set: offered when any of them has it
            var shownSets = multiSet.Value ? new[] { req }.Concat(more).Where(r => r != null).Select(r => r.Set).DefaultIfEmpty(current).ToList() : new List<SetDef> { current };
            var variantsOf = shownSets.FirstOrDefault(d => d.Has("variants"));
            if (shownSets.Any(d => d.Has("suffused")))
                _rows.Toggle(weightRow, suffused, Loc.T("options.suffused"), Loc.T("options.suffused.tip"), 230);
            else if (variantsOf != null)
                _rows.Toggle(weightRow, suffused, variantsOf.VariantsText, variantsOf.VariantsTip, 230);
            var single = offersSingle ? _rows.Toggle(weightRow, singlePiece, Loc.T("options.single"), Loc.T("options.single.tip"), 170) : null;
            picksChanged = () =>
            {
                if (unifyRow != null) { unifyRow.Visible = Picks() > 1; _list.RecalculateLayout(); }
                if (single == null) return;
                // with 0 or 1 item picked there is no other piece to leave out, and the Pieces tab with its tick is hidden
                var off = current.PickPieces && req != null && more.Count == 0 && OmitList.Items(req).Count(g => picked(req, g) > 0) <= 1;
                single.Enabled = !off;
                single.BasicTooltipText = off ? Loc.T("options.single.off") : Loc.T("options.single.tip");
            };
            picksChanged();
            // with the list on, each item has a row of its own there
            _pieces.Add(whole);

            new Heading(Loc.T("options.strip"), _rows.W) { Parent = _list };
            _rows.Toggle(strip.Show, Loc.T("settings.showHudStrip.name"), Loc.T("options.strip.tip"));
            _rows.SizeSlider(Loc.T("options.textSize"), Loc.T("options.strip.size.tip"), strip.Size);
            _rows.PickColor(Loc.T("options.strip.color"), Loc.T("options.strip.color.tip"), strip.TextColor, StripSettings.TextColors.Keys.ToArray());
            _rows.PickColor(Loc.T("options.strip.back"), Loc.T("options.strip.back.tip"), strip.Back, StripSettings.Backs.Keys.ToArray());
            _rows.Slider(Loc.T("options.strip.opacity"), Loc.T("options.strip.opacity.tip"), strip.Opacity, 0, 100);
            _tracking = new TrackingSection(_rows, strip, set, multiSet.Value || more.Count > 0 ? new[] { req }.Concat(more).Where(r => r != null).ToList() : new List<Req>(),
                new[] { req }.Concat(more).Where(r => r != null).ToList());

            new Heading(Loc.T("options.guides"), _rows.W) { Parent = _list };
            _rows.SizeSlider(Loc.T("options.textSize"), Loc.T("options.guides.size.tip"), guideSize);

            new Heading(Loc.T("options.craft"), _rows.W) { Parent = _list };
            _rows.Slider(Loc.T("options.shard"), Loc.T("options.shard.tip"), shardSilver, 0, 100, onRelease: true);
            _rows.Slider(Loc.T("options.priceGreen"), Loc.T("options.priceGreen.tip"), priceGreen, 1, PriceHistory.MaxPercent, v => v + "%", onRelease: true);
            _rows.Slider(Loc.T("options.priceRed"), Loc.T("options.priceRed.tip"), priceRed, 1, PriceHistory.MaxPercent, v => v + "%", onRelease: true);
            _rows.Toggle(priceFill, Loc.T("options.priceFill"), Loc.T("options.priceFill.tip"));

            new Heading(Loc.T("options.notices"), _rows.W) { Parent = _list };
            _rows.Toggle(banner, Loc.T("settings.mapBanner.name"), Loc.T("options.banner.tip"));
            _rows.Slider(Loc.T("options.bannerSeconds"), Loc.T("options.bannerSeconds.tip"), bannerSeconds, 1, 10);
            _rows.Toggle(reminders, Loc.T("options.reminders"), Loc.T("options.reminders.tip"));
            _rows.Toggle(weeklyNotices, Loc.T("options.weekly"), Loc.T("options.weekly.tip"));
            _rows.Toggle(readyNotices, Loc.T("options.ready"), Loc.T("options.ready.tip"));
            _rows.Slider(Loc.T("options.priceDip"), Loc.T("options.priceDip.tip"), priceDip, 0, Announce.MaxPercent,
                   v => v == 0 ? Loc.T("options.off") : v + "%");
            _rows.Slider(Loc.T("options.priceRate"), Loc.T("options.priceRate.tip"), priceDipRate, 0, Announce.Rates.Length - 1, Announce.RateLabel, 140);
            _rows.Toggle(showTips, Loc.T("options.tips"), Loc.T("options.tips.tip"));

            new Heading(Loc.T("options.window"), _rows.W) { Parent = _list };
            _rows.KeyRow(Loc.T("options.key"), Loc.T("options.key.tip"), toggleKey);

            new Heading(Loc.T("options.data"), _rows.W) { Parent = _list };
            _data = new DataButtons(_rows, exportData, importData, importSource);

            _colorSection = new ColorSection(_rows, sets, colors, rowColors, resetColors);
            _resetAll = new ConfirmButton(_rows.Row(), Loc.T("options.resetAll"), Loc.T("options.resetAll.tip"), resetAll);
            _list.RecalculateLayout();
            _hold = new ScrollHold(_list);
            _hold.Keep(_scroll);
        }

        /// <summary>The weight whose label is <paramref name="label"/>.</summary>
        private static ArmorWeight ParseWeight(string[] names, string label) =>
            (ArmorWeight)Enum.Parse(typeof(ArmorWeight), names.First(n => Words.Weight(n) == label));

        /// <summary>Takes the shown model: the copies owned in the tick lists, and the pieces and materials the strip can track.</summary>
        public void Show(TrackerModel model)
        {
            _pieces.Show(model);
            _tracking.Show(model);
        }

        /// <summary>The API problems at the top of the tab in red, with a heading; none hides the block.</summary>
        public void SetWarnings(IList<string> warnings)
        {
            var key = ApiHealth.Key(warnings);
            if (key == _warnKey) return;
            _warnKey = key;
            _warn.ClearChildren();
            _warn.Visible = warnings != null && warnings.Count > 0;
            if (_warn.Visible)
            {
                new Heading(Loc.T("options.api"), _rows.W) { Parent = _warn, Color = Theme.Bad };
                foreach (var w in warnings)
                    new Label { Parent = _warn, Width = _rows.W, AutoSizeHeight = true, Text = Theme.Wrap(Theme.BodyFont, w, _rows.W - 2), Font = Theme.BodyFont, TextColor = Theme.Bad };
            }
            _list.RecalculateLayout();
        }

        /// <summary>Once a second: lets an unanswered import or reset question time out.</summary>
        public void Tick()
        {
            _data.Tick();
            _colorSection.Tick();
            _resetAll.Tick();
        }

        /// <summary>Called every frame by the module: puts the list back where it was after a rebuild.</summary>
        public void Update() => _hold.Update();

        /// <summary>Unhooks every setting handler, remembers the scroll offset and disposes the list.</summary>
        public void Dispose()
        {
            _rows.Dispose();
            _scroll = _hold.Offset; // the colour picker stays open: a colour change rebuilds this view under it
            _list.Dispose();
        }
    }
}
