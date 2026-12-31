// Floating window with the cheapest gear and materials to trade for Provisioner Tokens, opened from the Today tab.
// Reads the trading post on every open, on "Check again" and at a reset. Purchases marked done move to the end of their list.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// What to buy for the provisioners (<see cref="ProvisionerShop"/>): the weekly weapon trades, the gear of the daily vendors
    /// and the materials they rotate, grouped by vendor as <see cref="ProvisionerShop.Result"/> sorts them, at buy order or instant
    /// prices as the shared price switch (<see cref="PriceSwitch"/>) says. Each vendor has one
    /// line with its waypoint; each purchase has buttons to copy the name for the trading post and to mark it done until the reset.
    /// The last section lists every daily vendor's waypoint, for the materials.
    /// </summary>
    internal sealed class ProvisionerWindow
    {
        private const int DoneMinW = 64;
        private const float DoneOpacity = 0.4f;

        private static readonly Logger Logger = Logger.GetLogger(typeof(ProvisionerWindow));
        private readonly Func<Task<ProvisionerShop.Market>> _read;
        private readonly Func<List<ProvisionerShop.DoneDeal>> _done;
        private readonly Action<bool, ProvisionerShop.Deal, bool> _mark;
        private readonly Action _openGuide;
        private readonly Func<(IDictionary<int, long> Items, DateTime Utc)> _held;
        private readonly Action _checkHeld;
        private readonly Func<bool> _checkingHeld;
        private IDictionary<int, long> _heldShown;
        private StandardWindow _win;
        private FlowPanel _list;
        private StandardButton _again, _guide, _inventories;
        private Label _status;
        private Panel _tint;
        private int _w;
        private bool _reading, _disposed;
        private string _period;
        private ProvisionerShop.Result _plan;
        private ProvisionerShop.Market _market;
        private DateTime _readAt;
        private Dictionary<int, ItemInfo> _items;
        private Dictionary<ProvisionerShop.Deal, long> _have = new Dictionary<ProvisionerShop.Deal, long>();

        /// <summary>
        /// A window filled by <paramref name="read"/> and the purchases already <paramref name="done"/>; it is built on the first
        /// <see cref="Show"/>. <paramref name="mark"/> saves a purchase as done or not (weekly tab, purchase, done), and the "Guide"
        /// button runs <paramref name="openGuide"/>. <paramref name="held"/> gives the item counts of the last account read
        /// (null before one) and the time of its data, which the totals take off; "Check inventories" starts a new account read with
        /// <paramref name="checkHeld"/> and stays greyed while <paramref name="checkingHeld"/> says it runs.
        /// </summary>
        public ProvisionerWindow(Func<Task<ProvisionerShop.Market>> read,
            Func<List<ProvisionerShop.DoneDeal>> done, Action<bool, ProvisionerShop.Deal, bool> mark, Action openGuide,
            Func<(IDictionary<int, long> Items, DateTime Utc)> held, Action checkHeld, Func<bool> checkingHeld)
        {
            _read = read;
            _done = done;
            _mark = mark;
            _openGuide = openGuide;
            _held = held;
            _checkHeld = checkHeld;
            _checkingHeld = checkingHeld;
            Prices.Changed += OnPricesChanged;
        }

        // Set by Show when the window was closed: the list of that read starts at the top.
        private bool _top;

        /// <summary>Opens the window, brings it to the front and reads the prices.</summary>
        public void Show()
        {
            if (_win == null) Build();
            _tint.BackgroundColor = Theme.Shade;
            _guide.Visible = ItemUi.ShowGuide("tokens");   // the tracked set may have changed since the window was built
            _top = !_win.Visible;
            _win.Show();
            _win.BringWindowToFront();
            Read();
        }

        /// <summary>
        /// Once a second: an open window draws again after a new account read (the held items change the totals), frees
        /// "Check inventories" once its read is over, and reads again after a daily or weekly reset, which clears the done marks.
        /// </summary>
        public void Tick(DateTime nowUtc)
        {
            if (_win == null || !_win.Visible || _reading) return;
            _inventories.Enabled = !_checkingHeld();   // greyed during any account read, the automatic ones too
            if (_period != PeriodOf(nowUtc)) Read();
            else if (_plan != null && !ReferenceEquals(_held?.Invoke().Items, _heldShown)) Redraw();
        }

        private static string PeriodOf(DateTime utc) => Time.UtcDay(utc) + "|" + Convergences.Week(utc);

        private void Build()
        {
            _win = PopupWindow.Create("ProvisionerShop", new Point(980, 660), new Point(240, 180));
            _win.Title = Loc.T("provisioner.shop.title");
            _tint = PopupWindow.Tint(_win);
            var guideW = Ui.FitW(Loc.T("links.guide"), ItemUi.BtnW);
            var bar = new FlowPanel { Parent = _win, Width = _win.ContentRegion.Width - guideW - 16, Height = 34, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(8, 0), OuterControlPadding = new Vector2(8, 2) };
            _again = new StandardButton { Parent = bar, Text = Loc.T("provisioner.shop.again"), Width = Ui.FitW(Loc.T("provisioner.shop.again"), 110) };
            _again.Click += (s, e) => Read();
            PriceSwitch.Add(bar, 190);
            _inventories = new StandardButton
            {
                Parent = bar, Text = Loc.T("provisioner.shop.check"), Width = Ui.FitW(Loc.T("provisioner.shop.check"), 130),
                BasicTooltipText = Ui.Tip(Loc.T("provisioner.shop.check.tip")),
            };
            _inventories.Click += (s, e) =>
            {
                _inventories.Enabled = false;
                _checkHeld();
            };
            _status = Ui.SummaryLabel(bar, "");
            _guide = new StandardButton
            {
                Parent = _win, Location = new Point(_win.ContentRegion.Width - guideW - 8, 2), Text = Loc.T("links.guide"), Width = guideW,
                BasicTooltipText = Ui.Tip(Loc.F("links.guide.tip", Loc.T("provisioner.shop.tokens"))),
            };
            _guide.Click += (s, e) => _openGuide();
            _list = new FlowPanel
            {
                Parent = _win, Location = new Point(0, 38), Size = new Point(_win.ContentRegion.Width, _win.ContentRegion.Height - 38), CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 4), OuterControlPadding = new Vector2(8, 2),
            };
            _w = _list.Width - Ui.ScrollW - 16;
        }

        /// <summary>Reads on a worker thread and fills the list on the UI thread; one read at a time.</summary>
        private void Read()
        {
            if (_reading) return;
            _reading = true;
            _period = PeriodOf(DateTime.UtcNow);
            _again.Enabled = false;
            _status.Text = Loc.T("provisioner.shop.reading");
            Task.Run(async () =>
            {
                ProvisionerShop.Market market = null;
                try { market = await _read().ConfigureAwait(false); }
                catch (Exception e) { Logger.Warn(e, "Provisioner prices could not be read"); }
                GameService.Overlay.QueueMainThreadUpdate(t => OnRead(market));
            });
        }

        private void OnRead(ProvisionerShop.Market market)
        {
            _reading = false;
            if (_disposed) return;
            _again.Enabled = true;
            _market = market;
            _readAt = DateTime.Now;
            // planned here, not on the worker: a mark set during the read counts
            Replan();
            // A failed read keeps the last list, whose time would be wrong now: clear it. "Check again" and a reset keep the place.
            if (_top) ScrollHold.Top(_list); else ScrollHold.Clear(_list);
            _top = false;
            if (_plan != null) Fill();
        }

        /// <summary>The plan and status line from the last read, at buy order or instant prices as the price switch says.</summary>
        private void Replan()
        {
            var at = Loc.Date(_readAt, "HH:mm");
            _status.Text = _market == null ? Loc.T("provisioner.shop.failed")
                : Prices.Instant ? Loc.F("provisioner.shop.read", at) : Loc.F("provisioner.shop.read.order", at);
            // the done marks carry what each done row used (Spent): a failed read, a new window or a restart keeps it
            _plan = _market == null ? null : ProvisionerShop.Plan(ProvisionerShop.Data, _market.Sells, _done(), Prices.Instant ? null : _market.Orders);
            _items = _market?.Items;
        }

        /// <summary>Price switch pressed (here or in another window): plan the last read again, without a new read and without scrolling.</summary>
        private void OnPricesChanged()
        {
            if (_win == null || _disposed || _reading || _market == null) return;
            Replan();
            Redraw();
        }

        /// <summary>"Done" or "Undo" pressed: save it and move the row, without a new read and without scrolling.</summary>
        private void Mark(ProvisionerShop.Deal deal, bool done)
        {
            // the held items this row used are spent: the next open row of the same item does not get them until a newer read.
            // Set before the save, which keeps them with the mark.
            deal.Spent = done && _have != null && _have.TryGetValue(deal, out var used) ? used : 0;
            if (deal.Spent > 0)
            {
                deal.SpentUtc = DateTime.UtcNow;
                deal.SpentFrom = _heldShown != null && _heldShown.TryGetValue(deal.Offer.Id, out var had) ? had : 0;
            }
            _mark(_plan.Weekly.Contains(deal), deal, done);
            _plan.Mark(deal, done);
            Redraw();
        }

        /// <summary>Draws the list again where it was scrolled to.</summary>
        private void Redraw()
        {
            ScrollHold.Clear(_list);
            Fill();
        }

        private void Fill()
        {
            var plan = _plan;
            var held = _held?.Invoke() ?? default;
            _heldShown = held.Items;
            _have = ProvisionerShop.Held(plan, held.Items, held.Utc);
            Section(Loc.T("provisioner.shop.weekly"), Loc.T("provisioner.shop.weekly.note"), plan.Weekly, Loc.T("provisioner.shop.col.weapon"), Loc.T("provisioner.shop.done.week"));
            Section(Loc.T("provisioner.shop.materials"), Loc.T("provisioner.shop.materials.note"), plan.Materials, Loc.T("shopping.col.material"), Loc.T("provisioner.shop.done.day"));
            Section(Loc.T("provisioner.shop.daily"), Loc.T("provisioner.shop.daily.note"), plan.Daily, Loc.T("provisioner.shop.col.gear"), Loc.T("provisioner.shop.done.day"));
            var plain = ProvisionerShop.Data.Daily.Where(v => v.Offers.Count == 0).ToList();
            if (plain.Count > 0) Ui.Cell(_list, _w, Loc.F("provisioner.shop.plain", string.Join(", ", plain.Select(v => v.NameLabel + " (" + v.MapLabel + ")"))), Theme.Muted);
            Waypoints();
        }

        /// <summary>Every daily vendor with its waypoint, two per row: any of them can take a material.</summary>
        private void Waypoints()
        {
            Ui.SectionLabel(_list, _w, Loc.T("provisioner.shop.where"));
            Ui.Cell(_list, _w, Loc.T("provisioner.shop.where.note"), Theme.Muted);
            var cardW = (_w - Ui.ColGap) / 2;
            FlowPanel row = null;
            for (var i = 0; i < ProvisionerShop.Data.Daily.Count; i++)
            {
                if (i % 2 == 0) row = Ui.Row(_list, _w);
                var v = ProvisionerShop.Data.Daily[i];
                var card = Ui.RowCard(row, cardW);
                Ui.Cell(card, cardW - 16 - Ui.ColGap - LinkButtons.BtnW, v.NameLabel + "\n" + v.MapLabel);
                LinkButtons.AddWp(card, v.Wp, v.NameLabel + ", " + v.MapLabel);
            }
        }

        /// <summary>A heading, its note and one row per purchase; <paramref name="doneTip"/> is the tooltip of "Done".</summary>
        private void Section(string title, string note, List<ProvisionerShop.Deal> deals, string itemTitle, string doneTip)
        {
            Ui.SectionLabel(_list, _w, title);
            Ui.Cell(_list, _w, note, Theme.Muted);
            if (deals.Count == 0)
            {
                Ui.Cell(_list, _w, Loc.T("provisioner.shop.none"), Theme.Muted);
                return;
            }
            var tpW = Ui.FitW(Loc.T("item.btn.tp"), ItemUi.BtnW);
            var doneW = Math.Max(Ui.FitW(Loc.T("status.done"), DoneMinW), Ui.FitW(Loc.T("today.undo"), DoneMinW));
            var tailW = tpW + 6 + doneW;
            var cols = Ui.Columns(_w - 16 - ItemUi.IconCellW - tailW - 2 * Ui.ColGap, 32, 31, 8, 15);   // the fifth column takes the rest
            TableHead.Add(_list, _w, cols, new[] { itemTitle, Loc.T("provisioner.shop.col.vendor"), Loc.T("provisioner.shop.col.tokens"), Loc.T("shopping.col.total"), Loc.T("provisioner.shop.col.perToken") });
            string place = null;
            for (var i = 0; i < deals.Count; i++)
            {
                var d = deals[i];
                // the deals come grouped by vendor, the open ones before the done ones: each run of one vendor gets a line with its waypoint
                if (d.Vendor != null && d.Vendor.Place != place)
                    VendorLine(d.Vendor, deals.Skip(i).TakeWhile(x => x.Vendor?.Place == d.Vendor.Place).All(x => x.Done));
                place = d.Vendor?.Place;
                Row(d, _items.Get(d.Offer.Id), cols, tpW, doneW, tailW, doneTip);
            }
        }

        /// <summary>The vendor's name and map with its waypoint button, above its purchases; dimmed when all of them are done.</summary>
        private void VendorLine(ProvisionerShop.Vendor v, bool allDone)
        {
            var row = Ui.RowCard(_list, _w);
            Ui.Cell(row, _w - 16 - Ui.ColGap - LinkButtons.BtnW, v.NameLabel + " - " + v.MapLabel, allDone ? Theme.Muted : Theme.Text, big: true);
            if (!string.IsNullOrEmpty(v.Wp)) LinkButtons.AddWp(row, v.Wp, v.NameLabel + ", " + v.MapLabel);
        }

        private void Row(ProvisionerShop.Deal d, ItemInfo item, int[] cols, int tpW, int doneW, int tailW, string doneTip)
        {
            var opacity = d.Done ? DoneOpacity : 1f;
            var color = d.Done ? Theme.Muted : Theme.Text;
            var name = item?.Name ?? Names.Item(d.Offer.Id, d.Offer.Name);
            var row = Ui.RowCard(_list, _w);
            var cell = new Panel { Parent = row, Size = new Point(ItemUi.IconCellW, ItemUi.IconSize), Opacity = opacity };
            if (!string.IsNullOrEmpty(item?.Icon))
                new Image { Parent = cell, Location = new Point(ItemUi.MarkW, 0), Size = new Point(ItemUi.IconSize, ItemUi.IconSize), Texture = GameService.Content.GetRenderServiceTexture(item.Icon) };
            Ui.Cell(row, cols[0], d.Count > 1 ? Text.N(d.Count) + " x " + name : name, d.Done ? Theme.Muted : ItemUi.RarityColor(item?.Rarity), big: true).ShowShadow = true;
            var v = d.Vendor;
            Ui.Cell(row, cols[1], v == null ? Loc.T("provisioner.shop.anyDaily") : v.NameLabel + "\n" + v.MapLabel + (v.Tab == null ? "" : " - " + v.TabLabel), color);
            Ui.Cell(row, cols[2], Text.N(d.Tokens), color, big: true);
            // items already held: what is left to buy, a slash, then the total of all units of the trade
            var have = _have.Get(d);
            var total = Ui.CoinCell(row, cols[3], have > 0 ? d.CopperFor(d.Count - have) : d.Copper);
            total.Opacity = opacity;
            if (have > 0)
            {
                new Label { Parent = total, Text = "/", AutoSizeWidth = true, AutoSizeHeight = true, TextColor = Theme.Muted };
                Ui.Coins(total, d.Copper);
                total.BasicTooltipText = Loc.F("provisioner.shop.have", Text.N(have), Text.N(d.Count - have), Text.N(d.Count));
            }
            Ui.CoinCell(row, cols[4], (long)Math.Round(d.PerToken)).Opacity = opacity;
            var tail = new FlowPanel { Parent = row, Width = tailW, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            new StandardButton { Parent = tail, Text = Loc.T("item.btn.tp"), Width = tpW, BasicTooltipText = Loc.F("item.btn.tp.tip", name) }
                .Click += (s, e) => ItemUi.CopyName(name);
            new StandardButton { Parent = tail, Text = Loc.T(d.Done ? "today.undo" : "status.done"), Width = doneW, BasicTooltipText = d.Done ? null : Ui.Tip(doneTip) }
                .Click += (s, e) => Mark(d, !d.Done);
        }

        /// <summary>Disposes the window if it was built; a read still running is dropped.</summary>
        public void Dispose()
        {
            _disposed = true;
            Prices.Changed -= OnPricesChanged;
            _win?.Dispose();
        }
    }
}
