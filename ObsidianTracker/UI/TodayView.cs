// Today tab: Daily and Weekly task cards with live countdowns, notification toggles, waypoint buttons and Done / Skip ticks.
// Built from a finished TrackerModel on the UI thread; Tick only rewrites the countdowns and summary pills.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Today tab: Daily and Weekly tasks as cards with a status pill, live next-start countdown coloured by how close it is
    /// (green = on now, amber = within 30 min), a Notification ON/OFF toggle on timed tasks, waypoint to chat and Done/Skip ticks.
    /// Built on the UI thread from a finished <see cref="TrackerModel"/>; <see cref="Tick"/> only rewrites the countdowns.
    /// Each cell shows the short form; the long text (full status, reward, where/how) is in the tooltips.
    /// </summary>
    internal sealed class TodayView
    {
        /// <summary>Width of a card button (WP, Wiki, Done, Skip), in pixels.</summary>
        internal static int BtnW => new[] { "today.track", "today.untrack", "today.undo", "status.done" }.Max(k => Ui.FitW(Loc.T(k), 62));
        private const int BtnGap = 6, ColGap = 14, ScrollW = 24, Inner = 8, StatusW = 86, GridRowH = 22;

        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly Label _message;
        // API problems in red above everything (PvP and WvW sets); hidden while there are none.
        private readonly Label _warn;
        private string _warnKey;
        private readonly FlowPanel _list;
        // Notices card at the end of the list: warnings and tips from Data/tips.json; kept to refill it after a redraw, rebuilt only when they change.
        private Card _notices;
        private List<Tip> _tips = new List<Tip>();
        private string _noticesKey = "";
        // Vendor planner lines (Provisioner Tokens, Mystic Clovers) in the info card at the bottom of the list; kept to refill it after a redraw.
        private Card _conv;
        private IList<VendorLine> _vendors;
        private readonly Action<string[]> _onTrade;
        private string _convKey = "";
        private readonly Action<string, string> _onTick;
        private readonly Func<string, bool> _notifyOn;
        private readonly Action<string, bool> _onNotify;
        // One per timed task: a key | time | countdown line per run, refilled by Tick.
        private readonly List<(TodayTask Task, List<(Label Key, Label Time, Label In)> Lines)> _countdowns = new List<(TodayTask, List<(Label, Label, Label)>)>();
        private readonly int _rowW, _statusW, _taskW, _nextW, _btnPanelW, _timeW;
        // Width of the time grid's key column ("Starts", "Takes", run names); the same on every card so the values line up.
        private int _keyW;
        private readonly List<(TodayTask Task, Badge Here)> _here = new List<(TodayTask, Badge)>();
        private Badge _daily, _weekly, _nowBadge, _hereBadge;
        private int _mapId;
        private TrackerModel _model;
        private List<TodayRow> _rows = new List<TodayRow>();

        /// <summary>Builds the tab in <paramref name="parent"/>; the callbacks report tick, notification and vendor trade actions to the owner.</summary>
        /// <param name="parent">The container the tab fills.</param>
        /// <param name="onTick">Called with (task id, "Done" / "Skip" / null to clear) when a tick button is pressed.</param>
        /// <param name="notifyOn">Whether a task's notifications are on.</param>
        /// <param name="onNotify">Called with (task id, new value) when a Notification toggle is pressed.</param>
        /// <param name="onTrade">Called with the vendor trade action chosen in a card.</param>
        public TodayView(Container parent, Action<string, string> onTick, Func<string, bool> notifyOn, Action<string, bool> onNotify,
                         Action<string[]> onTrade)
        {
            _onTrade = onTrade;
            _onTick = onTick;
            _notifyOn = notifyOn;
            _onNotify = onNotify;
            _root = new FlowPanel
            {
                Parent = parent,
                Size = parent.ContentRegion.Size,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 8),
            };
            _warn = new Label
            {
                Parent = _root, Width = _root.Width - ScrollW, AutoSizeHeight = true, WrapText = true, Text = "", Visible = false,
                Font = Theme.BodyFont, TextColor = Theme.Bad,
            };
            _summary = Ui.Summary(_root, _root.Width - ScrollW);
            _message = new Label
            {
                Parent = _root, Width = _root.Width - ScrollW, AutoSizeHeight = true, WrapText = true, Text = "",
                Font = Theme.BodyFont, TextColor = Theme.Text,
            };
            _list = new FlowPanel
            {
                Parent = _root,
                Size = new Point(_root.Width, _root.Height - 40),
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, Theme.RowGap),
                CanScroll = true,
            };

            // Columns inside a card: status | task + reward | time grid | buttons (three per line, so WP, Wiki, Done wrap to Skip below).
            // Status is a fixed narrow column; what is left goes 40/60 to the task and the time grid.
            _rowW = _list.Width - ScrollW;
            _btnPanelW = 3 * BtnW + 2 * BtnGap;
            int free = _rowW - 2 * Inner - _btnPanelW - 3 * ColGap;
            _statusW = StatusW;
            _taskW = (free - _statusW) * 40 / 100;
            _nextW = free - _statusW - _taskW;
            _timeW = (int)Math.Ceiling(Theme.BodyFont.MeasureString("00:00").Width) + 12;
        }

        /// <summary>API problems in red above everything (PvP and WvW sets: their tasks need the API); none hides the line.</summary>
        public void SetWarnings(IList<string> warnings)
        {
            var key = ApiHealth.Key(warnings);
            if (key == _warnKey) return;
            _warnKey = key;
            var on = warnings != null && warnings.Count > 0;
            _warn.Text = on ? string.Join("\n", warnings.Select(w => Theme.Wrap(Theme.BodyFont, w, _warn.Width - 2))) : "";
            _warn.Visible = on;
            var h = on ? (int)Math.Ceiling(Theme.BodyFont.MeasureString(_warn.Text).Height) + 4 : 0;
            _list.Height = _root.Height - 40 - (on ? h + 8 : 0);
            _root.RecalculateLayout();
        }

        /// <summary>Shows a message instead of the task list (no API access yet, first refresh running, ...).</summary>
        public void ShowMessage(string text)
        {
            if (_model == null) _message.Text = text;
        }

        /// <summary>Rebuilds the summary pills, the Daily and Weekly cards, the vendor card and the notices from <paramref name="model"/> and <paramref name="rows"/>.</summary>
        public void Show(TrackerModel model, List<TodayRow> rows)
        {
            _model = model;
            _rows = rows;
            _message.Visible = false;
            _countdowns.Clear();
            _here.Clear();
            _list.ClearChildren();
            _summary.ClearChildren();
            _daily = new Badge("", Theme.Warn) { Parent = _summary };
            _weekly = new Badge("", Theme.Warn) { Parent = _summary };
            _nowBadge = new Badge("", Theme.Good) { Parent = _summary };
            _hereBadge = new Badge("", Theme.Accent) { Parent = _summary, Visible = false, BasicTooltipText = Loc.T("today.here.tip") };
            var keys = new List<string> { Loc.T("today.starts"), Loc.T("today.takes"), Loc.T("today.when"), Loc.T("today.notify") };
            keys.AddRange(rows.SelectMany(r => Today.Runs(r.Task, DateTime.UtcNow)).Select(x => x.Name).Where(n => !string.IsNullOrEmpty(n)));
            _keyW = Math.Min(keys.Max(k => (int)Math.Ceiling(Theme.SmallFont.MeasureString(k).Width)) + 10, _nextW * 40 / 100);
            foreach (var period in new[] { "Daily", "Weekly" })
            {
                var group = Today.Sorted(rows, period).ToList();
                if (group.Count == 0) continue;
                new Heading(period == "Daily" ? Loc.T("today.daily") : Loc.T("today.weekly"), _rowW) { Parent = _list };
                foreach (var r in group) AddRow(r);
            }
            _conv = MoreInfo.Attach(_list, _rowW);
            _convKey = null;
            DrawConv();
            _notices = null;
            _noticesKey = null;
            DrawTips();
            Tick(DateTime.UtcNow);
            SetMap(_mapId);
        }

        /// <summary>Marks the tasks done on this map (Mumble map id; 0 = not in game) with a "You are here" pill.</summary>
        public void SetMap(int mapId)
        {
            _mapId = mapId;
            foreach (var (task, badge) in _here) badge.Visible = task.IsOn(mapId);
            if (_hereBadge == null) return;
            int n = PendingOn(mapId).Count;
            SetPill(_hereBadge, Loc.F("today.here", n), Theme.Accent);
            ShowPill(_hereBadge, n > 0);
        }

        /// <summary>Shows these warnings and tips in the Notices card at the end of the list (none = no card).</summary>
        public void SetTips(List<Tip> tips)
        {
            _tips = tips;
            DrawTips();
        }

        private void DrawTips()
        {
            if (_model == null) return;
            var key = string.Join("\n", _tips.Select(t => t.Id + "|" + t.Text));
            if (key == _noticesKey) return;
            _noticesKey = key;
            _notices?.Dispose();
            _notices = null;
            if (_tips.Count == 0) return;
            _notices = MoreInfo.Attach(_list, _rowW);
            MoreInfo.Title(_notices, Loc.T("today.notices"), Loc.T("today.notices.tip"));
            var w = MoreInfo.Inner(_notices);
            foreach (var t in _tips)
            {
                var row = new FlowPanel
                {
                    Parent = _notices, Width = w, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0),
                };
                new Label
                {
                    Parent = row, Width = row.Width - 16, AutoSizeHeight = true, WrapText = true, Font = Theme.BodyFont,
                    Text = t.IsWarning ? Loc.F("today.warning", t.Text) : Loc.F("today.tip", t.Text), TextColor = t.IsWarning ? Theme.Warn : Theme.Info,
                };
            }
        }

        /// <summary>The vendor planner lines (Provisioner Tokens, Mystic Clovers), each with a button to count a trade when it has one; null hides them.</summary>
        public void SetVendors(IList<VendorLine> vendors)
        {
            _vendors = vendors;
            DrawConv();
        }

        // Fills the info card; redraws only when what it shows changed.
        private void DrawConv()
        {
            if (_conv == null) return;
            var key = _vendors == null ? "" : string.Join("|", _vendors.Select(v => v.Signature));
            if (key == _convKey) return;
            _convKey = key;
            _conv.ClearChildren();
            if (_vendors == null)
            {
                MoreInfo.Lines(_conv, Loc.T("today.afterFirst"), Theme.Muted);
                return;
            }
            foreach (var v in _vendors)
            {
                // "Provisioner Tokens: 252 held | ..." -> title "Provisioner Tokens", then one line per piece
                var text = v.Text ?? "";
                int colon = text.IndexOf(':'), paren = text.IndexOf('(');
                if (colon > 0 && colon <= 30 && (paren < 0 || paren > colon))
                {
                    MoreInfo.Title(_conv, text.Substring(0, colon), v.Tip);
                    text = text.Substring(colon + 1).Trim();
                }
                MoreInfo.Lines(_conv, text, Theme.Text, v.Tip);
                if (v.Button == null) continue;
                var keys = v.Keys;
                new StandardButton { Parent = MoreInfo.Row(_conv), Text = v.Button, Width = Ui.FitW(v.Button, 180), BasicTooltipText = Ui.Tip(v.ButtonTip) }
                    .Click += (s, e) => _onTrade(keys);
            }
        }

        /// <summary>The shown rows (for the HUD strip).</summary>
        public IList<TodayRow> Rows => _rows;

        /// <summary>Tasks still to do on this map, in list order.</summary>
        public List<TodayTask> PendingOn(int mapId) =>
            _rows.Where(r => r.Status == TaskStatus.Pending && r.Task.IsOn(mapId)).Select(r => r.Task).ToList();

        /// <summary>Pending tasks, and how many of those are on right now (for the menu badge).</summary>
        public (int Pending, int Now) Counts(DateTime nowUtc)
        {
            var pending = _rows.Where(r => r.Status == TaskStatus.Pending).ToList();
            return (pending.Count, pending.Count(r => Look.TimingOf(Today.Runs(r.Task, nowUtc)) == Timing.Now));
        }

        /// <summary>Once a second: countdowns, their colours and the summary pills from the cached model, no API calls.</summary>
        public void Tick(DateTime nowUtc)
        {
            if (_model == null) return;
            foreach (var (task, lines) in _countdowns)
            {
                var runs = Today.Runs(task, nowUtc).ToList();
                for (int i = 0; i < lines.Count && i < runs.Count; i++)
                {
                    var r = runs[i];
                    var (key, time, inText) = lines[i];
                    var c = Theme.Of(Look.TimingOf(new[] { r }));
                    key.Text = string.IsNullOrEmpty(r.Name) ? Loc.T("today.starts") : r.Name;
                    key.BasicTooltipText = key.Text;
                    time.Text = r.IsNow ? Loc.T("today.now") : Time.Local(r.NextStartUtc, _model.Tz, "HH:mm");
                    inText.Text = r.IsNow ? Loc.F("today.started", r.MinutesSinceStart) : Loc.F("today.in", Text.InMinutes(r.MinutesToNext));
                    time.TextColor = c;
                    inText.TextColor = c;
                }
            }
            int pd = _rows.Count(r => r.Task.Period == "Daily" && r.Status == TaskStatus.Pending);
            int pw = _rows.Count(r => r.Task.Period == "Weekly" && r.Status == TaskStatus.Pending);
            SetPill(_daily, pd == 0 ? Loc.T("today.daily.done") : Loc.F("today.daily.todo", pd), pd == 0 ? Theme.Good : Theme.Warn);
            SetPill(_weekly, pw == 0 ? Loc.T("today.weekly.done") : Loc.F("today.weekly.todo", pw), pw == 0 ? Theme.Good : Theme.Warn);
            var now = Counts(nowUtc).Now;
            SetPill(_nowBadge, Loc.F("today.onNow", now), Theme.Good);
            ShowPill(_nowBadge, now > 0);
        }

        // The summary row places its pills when it lays out; a pill that changes width or shows up later must
        // make it lay out again, or it keeps its old spot and draws over its neighbours.
        private void SetPill(Badge b, string text, Color c)
        {
            if (b.Text != text) { b.Text = text; _summary.Invalidate(); }
            b.Color = c;
        }

        private void ShowPill(Badge b, bool show)
        {
            if (b.Visible == show) return;
            b.Visible = show;
            _summary.Invalidate();
        }

        private static Color ColorOf(TaskStatus s)
        {
            switch (s)
            {
                case TaskStatus.Done: return Theme.Good;
                case TaskStatus.Pending: return Theme.Warn;
                case TaskStatus.NotNeeded: return Theme.Muted;
                default: return new Color(255, 150, 80);
            }
        }

        private void AddRow(TodayRow r)
        {
            var t = r.Task;
            var color = ColorOf(r.Status);
            var done = r.Status == TaskStatus.Done || r.Status == TaskStatus.NotNeeded;
            var card = new Card
            {
                Parent = _list, Width = _rowW, HeightSizingMode = SizingMode.AutoSize, Stripe = color,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(Inner, 6),
            };
            var line = new FlowPanel
            {
                Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(ColGap, 0),
            };

            var status = Column(line, _statusW);
            new Badge(r.StatusLabel, color) { Parent = status, BasicTooltipText = r.Detail != "" ? Ui.Tip(r.Detail) : null };
            var d = ShortDetail(r);
            if (d != "") new Label { Parent = status, Width = _statusW, AutoSizeHeight = true, WrapText = true, Text = d, Font = Theme.TinyFont, TextColor = Theme.Muted, BasicTooltipText = r.Detail != "" ? Ui.Tip(r.Detail) : null };

            var task = Column(line, _taskW);
            _here.Add((t, new Badge(Loc.T("today.youAreHere"), Theme.Accent) { Parent = task, Visible = t.IsOn(_mapId), BasicTooltipText = Loc.T("today.youAreHere.tip") }));
            var tip = Join(t.Get, t.Where, t.How, t.Takes != null ? Loc.F("today.takes.tip", t.Takes) : null);
            ItemText.Block(task, _taskW, t.Task, Theme.BodyFont, done ? Theme.Muted : Theme.TitleC, tip);
            var reward = RewardText(t);
            if (reward != "")
                ItemText.Block(task, _taskW, reward, Theme.SmallFont, done ? Theme.Muted : Theme.Accent, tip);

            AddTimeGrid(Column(line, _nextW), t);

            // Two or more waypoints (one per run, in run order): WPs down the left, Wiki / Done / Skip down the right,
            // each line as tall as a time grid line so every WP sits level with its run's name.
            var wps = new[] { (t.Wp, t.WpName), (t.Wp2, t.Wp2Name), (t.Wp3, t.Wp3Name) }.Where(w => !string.IsNullOrEmpty(w.Item1)).ToList();
            bool paired = wps.Count >= 2;
            var buttons = new FlowPanel
            {
                Parent = line, Width = _btnPanelW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = paired ? ControlFlowDirection.SingleLeftToRight : ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(BtnGap, 4),
            };
            var tick = _model.Ticks != null && _model.Ticks.TryGetValue(t.Id, out var v) ? v : null;
            var right = new List<Action<Container>>();
            if (!string.IsNullOrEmpty(t.Link)) right.Add(p => Button(p, Loc.T("links.wiki"), t.Link, () => OpenLink(t.Link)));
            right.Add(p => Button(p, tick == TrackerState.TickDone ? Loc.T("today.undo") : Loc.T("status.done"), Loc.T("today.markDone"), () => _onTick(t.Id, tick == TrackerState.TickDone ? null : TrackerState.TickDone), tick == TrackerState.TickDone ? null : Theme.CheckIcon));
            right.Add(p => Button(p, tick == TrackerState.TickSkip ? Loc.T("today.track") : Loc.T("today.untrack"), tick == TrackerState.TickSkip ? Loc.T("today.track.tip") : Loc.T("today.untrack.tip"), () => _onTick(t.Id, tick == TrackerState.TickSkip ? null : TrackerState.TickSkip)));
            if (paired)
            {
                // Two stacked columns side by side, with the time grid's line pitch (GridRowH + the 3 px Column gap).
                FlowPanel Stack() => new FlowPanel
                {
                    Parent = buttons, Width = BtnW, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
                };
                var left = Stack();
                var rightCol = Stack();
                foreach (var w in wps) AddWp(left, w.Item1, w.Item2);
                foreach (var add in right) add(rightCol);
                foreach (var b in left.Children.Concat(rightCol.Children)) b.Height = GridRowH;
            }
            else
            {
                foreach (var w in wps) AddWp(buttons, w.Item1, w.Item2);
                foreach (var add in right) add(buttons);
            }

            foreach (var s in r.Subs)
            {
                var sub = new FlowPanel
                {
                    Parent = card, Width = _rowW - 2 * Inner, HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0),
                };
                Ui.Spacer(sub, _statusW + ColGap - 6 - 22);
                Ui.CheckIcon(sub, s.Done, 16, dimNo: true);
                new Label
                {
                    Parent = sub, Width = _taskW + _nextW, AutoSizeHeight = true, WrapText = true, Font = Theme.SmallFont,
                    Text = s.Title + (string.IsNullOrEmpty(s.Progress) ? "" : "   " + s.Progress),
                    TextColor = s.Done ? Theme.Muted : Theme.Text,
                };
            }
        }

        /// <summary>
        /// The time cell as a small grid with a muted key column of the same width on every card:
        /// one "Starts" (or run name) line per run with the start time and the countdown in their own columns,
        /// or a "When" line with the time note; then "Takes", then "Notify" with the ON/OFF toggle on timed tasks.
        /// ON shows an on-screen notice 5 min before each start and at the start.
        /// </summary>
        private void AddTimeGrid(Container parent, TodayTask t)
        {
            int valueW = _nextW - _keyW;
            var runs = Today.Runs(t, DateTime.UtcNow).ToList();
            if (runs.Count > 0)
            {
                var lines = new List<(Label, Label, Label)>();
                foreach (var _ in runs)
                {
                    var (row, key) = GridRow(parent, Loc.T("today.starts"));
                    var time = new Label { Parent = row, Width = _timeW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.BodyFont };
                    var inText = new Label { Parent = row, Width = valueW - _timeW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.SmallFont };
                    lines.Add((key, time, inText));
                }
                _countdowns.Add((t, lines));
            }
            else if (!string.IsNullOrEmpty(t.TimeNote))
                GridValue(GridRow(parent, Loc.T("today.when")).Row, valueW, t.TimeNote, Theme.Muted);
            if (!string.IsNullOrEmpty(t.Takes))
                GridValue(GridRow(parent, Loc.T("today.takes")).Row, valueW, t.Takes, Theme.Text);
            if (t.Schedule == null || t.Schedule.Count == 0) return;
            var on = _notifyOn(t.Id);
            var b = new StandardButton
            {
                Parent = GridRow(parent, Loc.T("today.notify")).Row, Text = on ? Loc.T("switch.on") : Loc.T("switch.off"), Width = 56,
                BasicTooltipText = Ui.Tip(Loc.F("today.notify.tip", t.Task)),
            };
            b.Click += (s, e) => _onNotify(t.Id, !on);
        }

        private (FlowPanel Row, Label Key) GridRow(Container parent, string key)
        {
            var row = new FlowPanel
            {
                Parent = parent, Width = _nextW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight,
            };
            var k = new Label { Parent = row, Text = key, Width = _keyW, Height = GridRowH, VerticalAlignment = VerticalAlignment.Middle, Font = Theme.SmallFont, TextColor = Theme.Muted };
            return (row, k);
        }

        // A wrapping value; the small top pad puts its first line level with the key, which is centred in a GridRowH line.
        private static void GridValue(Container row, int width, string text, Color color)
        {
            var box = new FlowPanel { Parent = row, Width = width, HeightSizingMode = SizingMode.AutoSize, OuterControlPadding = new Vector2(0, 2) };
            new Label { Parent = box, Width = width, AutoSizeHeight = true, WrapText = true, Text = text, Font = Theme.SmallFont, TextColor = color };
        }

        private static FlowPanel Column(Container parent, int width) => new FlowPanel
        {
            Parent = parent, Width = width, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 3),
        };

        /// <summary>What to take from the reward: the Hero's Choice pick when there is one, else the short reward line.</summary>
        private static string RewardText(TodayTask t)
        {
            if (!string.IsNullOrEmpty(t.Auto?.Pick)) return Loc.F("today.pick", Names.Of(t.Auto.Pick));
            return t.Reward ?? t.Get ?? "";
        }

        /// <summary>The status detail cut to a few words; the full text stays in the tooltip.</summary>
        private static string ShortDetail(TodayRow r)
        {
            if (r.Detail == Today.NotPicked(r.Task.Auto)) return Loc.T("today.notPicked");
            return r.Detail.Length <= 40 ? r.Detail : r.Detail.Substring(0, 37) + "...";
        }

        /// <summary>
        /// WP: copies the chat code and pastes it when the chat box is already open (see <see cref="ItemUi.ToChat"/>).
        /// GW2 only opens the map on a waypoint when its link is clicked in a sent message, so the user sends it with Enter.
        /// </summary>
        internal static void AddWp(Container parent, string code, string name)
        {
            if (string.IsNullOrEmpty(code)) return;
            Button(parent, Loc.T("today.wp"), (name ?? Loc.T("today.waypoint")) + "\n" + code + "\n" + Loc.T("today.wp.tip"),
                () => ItemUi.ToChat(code, WpLabel(name)));
        }

        /// <summary>"Waypoint NAME" for the copy notice; GW2 names already ending in "Waypoint" stay as they are.</summary>
        internal static string WpLabel(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return Loc.T("today.waypoint");
            return name.IndexOf("Waypoint", StringComparison.OrdinalIgnoreCase) >= 0 ? name : Loc.F("today.waypoint.named", name);
        }

        private static void Button(Container parent, string text, string tooltip, Action onClick, Blish_HUD.Content.AsyncTexture2D icon = null)
        {
            var b = new StandardButton { Parent = parent, Text = text, Width = BtnW, BasicTooltipText = string.IsNullOrEmpty(tooltip) ? null : Ui.Tip(tooltip) };
            if (icon != null) { b.Icon = icon; b.ResizeIcon = true; }
            b.Click += (s, e) => onClick();
        }

        /// <summary>Opens an http(s) <paramref name="url"/> in the browser; other text is ignored, and a failure shows a screen notification.</summary>
        internal static void OpenLink(string url)
        {
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            try { Process.Start(url); } catch (Exception) { ScreenNotification.ShowNotification(Loc.T("today.openFailed")); }
        }

        private static string Join(params string[] parts) => string.Join("\n", parts.Where(p => !string.IsNullOrEmpty(p)));

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
