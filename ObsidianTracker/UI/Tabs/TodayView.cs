// Today tab: summary pills, the Daily and Weekly task lists, the daily step sections and their live countdowns.
// Built from a finished TrackerModel on the UI thread; Tick only rewrites the countdowns and summary pills.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// The Today tab: Daily and Weekly tasks as cards with a status pill, live next-start countdown coloured by how close it is
    /// (green = on now, amber = within 30 min), a Notification ON/OFF toggle on timed tasks, waypoint to chat and Done / Untrack buttons.
    /// Built on the UI thread from a finished <see cref="TrackerModel"/>; <see cref="Tick"/> only rewrites the countdowns.
    /// Each cell shows the short form; the long text (full status, reward, where/how) is in the tooltips.
    /// </summary>
    internal sealed partial class TodayView
    {
        private const int BtnGap = 6, ColGap = 14, ScrollW = 24, Inner = 8, StatusW = 86, GridRowH = 22;

        private readonly FlowPanel _root;
        private readonly FlowPanel _summary;
        private readonly Label _message;
        // API problems in red above everything (PvP and WvW sets); hidden while there are none.
        private readonly Label _warn;
        private string _warnKey;
        private readonly FlowPanel _list;
        private readonly ScrollHold _scroll;
        private readonly NoticesCard _notices;
        private readonly VendorCard _vendors;
        private readonly Action<IList<TrackerModel>, string, string> _onTick;
        private readonly Func<IList<TrackerModel>, string, bool> _notifyOn;
        private readonly Action<IList<TrackerModel>, string, bool> _onNotify;
        private readonly Action<string[]> _onTrade;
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
        // The sets behind each row of _rows; a row's buttons write to all of them.
        private Dictionary<TodayRow, List<TrackerModel>> _of = new Dictionary<TodayRow, List<TrackerModel>>();

        /// <summary>Builds the tab in <paramref name="parent"/>; the callbacks report tick, notification and vendor trade actions to the owner.</summary>
        /// <param name="parent">The container the tab fills.</param>
        /// <param name="onTick">Called with (the sets of the row, task id, "Done" / "Skip" / null to clear) when a tick button is pressed.</param>
        /// <param name="notifyOn">Whether a task's notifications are on for the sets of its row.</param>
        /// <param name="onNotify">Called with (the sets of the row, task id, new value) when a Notification toggle is pressed.</param>
        /// <param name="onTrade">Called with the keys of a vendor button: a trade to count, or <see cref="VendorLine.ShopKey"/>.</param>
        public TodayView(Container parent, Action<IList<TrackerModel>, string, string> onTick, Func<IList<TrackerModel>, string, bool> notifyOn, Action<IList<TrackerModel>, string, bool> onNotify,
                         Action<string[]> onTrade)
        {
            _onTick = onTick;
            _notifyOn = notifyOn;
            _onNotify = onNotify;
            _onTrade = onTrade;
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
            _scroll = new ScrollHold(_list);

            // Columns inside a card: status | task + reward | time grid | buttons (three per line, so WP, Wiki, Done wrap to Untrack below).
            // Status is a narrow column as wide as its widest badge; what is left goes 40/60 to the task and the time grid.
            _rowW = _list.Width - ScrollW;
            _notices = new NoticesCard(_list, _rowW);
            _vendors = new VendorCard(_list, _rowW, onTrade);
            _btnPanelW = 3 * LinkButtons.BtnW + 2 * BtnGap;
            int free = _rowW - 2 * Inner - _btnPanelW - 3 * ColGap;
            // at least the widest status badge (a badge is its text + 14), so a long translation is not cut
            _statusW = Math.Max(StatusW, Today.Labels().Max(l => (int)Math.Ceiling(Theme.TinyFont.MeasureString(l).Width) + 14));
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

        /// <summary>Rebuilds the summary pills, the Daily and Weekly cards, the vendor card and the notices from <paramref name="model"/> and <paramref name="rows"/>; the list keeps its scroll position.</summary>
        public void Show(TrackerModel model, List<TodayRow> rows) => Show(model, rows.Select(r => new SharedRow<TodayRow> { Row = r, Of = { model } }).ToList(), false);

        /// <summary>
        /// The same for every tracked set at once, from the first one's model: the tasks several sets have, then a section per set with
        /// only its own. Each task is in <see cref="Rows"/> once.
        /// </summary>
        public void ShowAll(TrackerModel model) => Show(model, Unified.Today(model.All), true);

        private void Show(TrackerModel model, List<SharedRow<TodayRow>> shared, bool unified)
        {
            var rows = shared.Select(r => r.Row).ToList();
            _model = model;
            _rows = rows;
            _of = shared.ToDictionary(r => r.Row, r => r.Of);
            _message.Visible = false;
            _countdowns.Clear();
            _here.Clear();
            // drawn for another set than before (SetSwap): the place in the old list means nothing here
            var offset = ScrollHold.StartsAtTop ? 0 : _scroll.Offset;
            _list.ClearChildren();
            if (offset == 0) Ui.ScrollTo(_list, 0);
            _summary.ClearChildren();
            // a period with no row to count has no pill
            _daily = new Badge("", Theme.Warn) { Parent = _summary, Visible = Today.HasIn(rows, "Daily") };
            _weekly = new Badge("", Theme.Warn) { Parent = _summary, Visible = Today.HasIn(rows, "Weekly") };
            _nowBadge = new Badge("", Theme.Good) { Parent = _summary };
            _hereBadge = new Badge("", Theme.Accent) { Parent = _summary, Visible = false, BasicTooltipText = Loc.T("today.here.tip") };
            var keys = new List<string> { Loc.T("today.starts"), Loc.T("today.takes"), Loc.T("today.when"), Loc.T("today.notify"), Loc.T("today.steps.daily"), Loc.T("today.steps.map") };
            keys.AddRange(rows.SelectMany(r => Today.Runs(r.Task, DateTime.UtcNow)).Select(x => x.Name).Where(n => !string.IsNullOrEmpty(n)));
            _keyW = Math.Min(keys.Max(k => (int)Math.Ceiling(Theme.SmallFont.MeasureString(k).Width)) + 10, _nextW * 40 / 100);
            if (!unified) AddSections(rows);
            else
                foreach (var only in new TrackerModel[] { null }.Concat(model.All))
                {
                    var section = Unified.Section(shared, only).Select(r => r.Row).ToList();
                    if (section.Count == 0) continue;
                    SetTags.Band(_list, _rowW, only);
                    AddSections(section);
                }
            if (rows.Count == 0) Ui.Cell(_list, _rowW, Loc.T("today.noTasks"), Theme.Muted, big: true);
            _vendors.Attach();
            _notices.Attach();
            Tick(DateTime.UtcNow);
            SetMap(_mapId);
            _scroll.Keep(offset);
        }

        /// <summary>Every period of <paramref name="rows"/>.</summary>
        private void AddSections(List<TodayRow> rows)
        {
            AddSection(rows, "Daily", Loc.T("today.daily"));
            AddSection(rows, DailySteps.Events, Loc.T("today.steps.events"), Loc.T("today.steps.events.tip"));
            AddSection(rows, "Weekly", Loc.T("today.weekly"));
            AddSection(rows, "Repeatable", Loc.T("today.repeatable"));
            AddSection(rows, DailySteps.MapEvents, Loc.T("today.steps.maps"), Loc.T("today.steps.maps.tip"));
        }

        /// <summary>The heading and cards of one period, daily steps under a small heading per kind; nothing when it has no rows.</summary>
        private void AddSection(List<TodayRow> rows, string period, string title, string tip = null)
        {
            var group = Today.Sorted(rows, period).ToList();
            if (group.Count == 0) return;
            new Heading(title, _rowW) { Parent = _list, BasicTooltipText = tip };
            foreach (var r in group.Where(r => !DailySteps.Is(r.Task))) AddRow(r);
            foreach (var kind in DailySteps.Kinds)
            {
                var steps = group.Where(r => (r.Task as StepTask)?.Kind == kind).ToList();
                if (steps.Count > 0) Ui.SmallHead(_list, _rowW, Loc.T("today.kind." + kind));
                foreach (var r in steps) AddRow(r);
            }
        }

        /// <summary>Marks the tasks done on this map (Mumble map id; 0 = not in game) with a "You are here" pill, in the shown set's colours.</summary>
        public void SetMap(int mapId)
        {
            using (SetSwap.Look(_model))
            {
                _mapId = mapId;
                foreach (var (task, badge) in _here) badge.Visible = task.IsOn(mapId);
                if (_hereBadge == null) return;
                int n = PendingOn(mapId).Count;
                SetPill(_hereBadge, Loc.F("today.here", n), Theme.Accent);
                ShowPill(_hereBadge, n > 0);
            }
        }

        /// <summary>Shows these warnings and tips in the Notices card at the end of the list (none = no card).</summary>
        public void SetTips(List<Tip> tips) { using (SetSwap.Look(_model)) _notices.Set(tips); }

        /// <summary>The vendor planner lines (Provisioner Tokens, Mystic Clovers), each with a button to count a trade when it has one; null shows that they come with the first update.</summary>
        public void SetVendors(IList<VendorLine> vendors) { using (SetSwap.Look(_model)) _vendors.Set(vendors); }

        /// <summary>The shown rows (for the notice about tasks to tick by hand).</summary>
        public IList<TodayRow> Rows => _rows;

        /// <summary>Tasks still to do on this map, in list order.</summary>
        public List<TodayTask> PendingOn(int mapId) => Today.PendingOn(_rows, mapId);

        /// <summary>Once a second: countdowns, their colours and the summary pills from the cached model, no API calls.</summary>
        public void Tick(DateTime nowUtc)
        {
            if (_model == null) return;
            // the colours of the set the rows were drawn for, as SetMap/SetTips/SetVendors do
            using (SetSwap.Look(_model))
                TickIn(nowUtc);
        }

        private void TickIn(DateTime nowUtc)
        {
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
            int pd = Today.OpenIn(_rows, "Daily"), pw = Today.OpenIn(_rows, "Weekly");
            SetPill(_daily, pd == 0 ? Loc.T("today.daily.done") : Loc.F("today.daily.todo", pd), pd == 0 ? Theme.Good : Theme.Warn);
            SetPill(_weekly, pw == 0 ? Loc.T("today.weekly.done") : Loc.F("today.weekly.todo", pw), pw == 0 ? Theme.Good : Theme.Warn);
            // the rows this tab shows (the menu badge counts every tracked set: Today.Badge)
            var now = _rows.Count(r => r.Status == TaskStatus.Pending && Today.Counts(r) && Look.TimingOf(Today.Runs(r.Task, nowUtc)) == Timing.Now);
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

        /// <summary>Called every frame by the module: puts the list back where it was after a rebuild.</summary>
        public void Update() => _scroll.Update();

        /// <summary>Disposes the tab's controls.</summary>
        public void Dispose() => _root.Dispose();
    }
}
