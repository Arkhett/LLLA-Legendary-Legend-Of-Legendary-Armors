// Guides tab: topic menu on the left, the picked topic on the right, with folding sections.
// The content comes from the guide book given at construction, or later through SetBook.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Guides tab: grouped topic list on the left, the picked topic on the right: title, buttons to the
    /// original guides, sub-tab buttons, then the tab's sections (folding titles, steps, item icons, map
    /// images with numbered markers, vendor rows with WP buttons). A click on an image shows it full size.
    /// Item names in the texts get a small icon in front (RichText).
    /// Content is static (guides.json of the sets and the shared one), so it needs no account data and no refresh; it changes with the picked set.
    /// With several legendaries in one book the topic list has a header per legendary, and its topics take its colour.
    /// </summary>
    internal partial class GuidesView
    {
        private const int ListW = 210, Gap = 14, LinkW = 110, TabW = 96, FoldW = 32, ImageMaxW = 640;
        private const int WpBtnW = 58;   // width of the WP button

        private readonly Panel _root;
        private GuideBook _book;
        /// <summary>The "Pop up window with WP" window (Provisioner Tokens), made on first use.</summary>
        private readonly WpPopup _wpPopup = new WpPopup();
        /// <summary>Finds item names in the texts, for the small icons (null when the guides did not load).</summary>
        private ItemMentions _mentions;
        private readonly Func<string, Texture2D> _texture;
        /// <summary>The colour of a tracked row, for the topics of a legendary in the merged guides.</summary>
        private readonly Func<string, Color> _colorOf;
        private readonly Panel _list;
        private readonly Action _openShop;
        /// <summary>Guide images by path, loaded once (null for a file that did not load): each redraw reuses them, <see cref="Dispose"/> frees them.</summary>
        private readonly Dictionary<string, Texture2D> _images = new Dictionary<string, Texture2D>();
        private readonly FlowPanel _content;
        private readonly Dictionary<MenuItem, int> _topicOf = new Dictionary<MenuItem, int>();
        private readonly List<MenuItem> _topicItems = new List<MenuItem>();
        private bool _selecting;
        /// <summary>Fold state per section, starting from its "collapsed" flag; kept while the module runs.</summary>
        private readonly Dictionary<GuideSection, bool> _folded = new Dictionary<GuideSection, bool>();
        private readonly int _textW;
        private int _topic, _tab;
        private readonly GuideLightbox _lightbox;
        /// <summary>ShowTopic or fold target: the section being built, then its title card, scrolled to after a few frames of layout.</summary>
        private GuideSection _scrollTo;
        private Control _scrollTarget;
        private int _scrollFrames;
        /// <summary>Where the scroll target ends up, in pixels below the top of the view (a folded section keeps its title where it was).</summary>
        private int _scrollShift = 4;
        /// <summary>The offset just scrolled to, and how many more frames Update puts it back if the scrollbar resets it.</summary>
        private int _holdOffset, _holdFrames;
        /// <summary>Settings "Guides text size": scales every Guides text but the titles (body, summaries, grey notes, notice).</summary>
        private int _size = 16;
        /// <summary>Font <paramref name="step"/> sizes along <see cref="Theme.TextSizes"/> above the body text. One pixel between letters for easier reading.</summary>
        private BitmapFont Font(int step = 0) => Theme.Spaced(Theme.Font(Theme.SizeOf(_size, step)));

        /// <summary>
        /// Builds the tab in <paramref name="root"/> from <paramref name="book"/> (null or empty shows a load-failed line); <paramref name="texture"/> loads a guide image by path;
        /// <paramref name="openShop"/> opens the "Efficient trading" window from the Provisioner Tokens guide, <paramref name="colorOf"/>
        /// gives the colour of a tracked row.
        /// </summary>
        public GuidesView(Panel root, GuideBook book, Func<string, Texture2D> texture, Action openShop, Func<string, Color> colorOf)
        {
            _openShop = openShop;
            _colorOf = colorOf;
            _root = root;
            _lightbox = new GuideLightbox(root);
            _texture = texture;

            _list = new Panel
            {
                Parent = root, Location = new Point(0, 0), Size = new Point(ListW, root.Height),
                ShowBorder = true, Title = Loc.T("guides.topics"), CanScroll = true,
            };
            _content = new FlowPanel
            {
                Parent = root, Location = new Point(ListW + Gap, 0), Size = new Point(root.Width - ListW - Gap, root.Height),
                FlowDirection = ControlFlowDirection.SingleTopToBottom, ControlPadding = new Vector2(0, 8), CanScroll = true,
            };
            _textW = _content.Width - Ui.ScrollW - 10;
            SetBook(book);
        }

        /// <summary>Opened around every build of the tab's controls (the colours of the legendary whose guides are shown); the main window sets it.</summary>
        public Func<IDisposable> Look = () => null;
        /// <summary>A <see cref="Look"/> held to the legendary picked now, for a window that refills later (the WP popup); the main window sets it.</summary>
        public Func<Func<IDisposable>> PinLook = () => () => null;

        /// <summary>
        /// Shows <paramref name="book"/> from its first topic; the book already shown stays as it is unless <paramref name="redraw"/>,
        /// and then keeps its open topic, sub-tab and scroll position (only the colours change).
        /// </summary>
        public void SetBook(GuideBook book, bool redraw = false)
        {
            var same = book != null && book == _book;
            if (same && !redraw) return;
            same &= _topic < book?.Topics.Count;
            var scroll = _content.VerticalScrollOffset;
            using (Look()) SetBookInLook(book, same ? _topic : 0, same ? _tab : 0);
            if (!same || scroll == 0) return;
            // the rebuilt topic has no height until it lays out: Update puts the scroll back over the next frames
            _holdOffset = scroll;
            _holdFrames = 30;
            Ui.ScrollTo(_content, scroll);
        }

        private void SetBookInLook(GuideBook book, int topic, int tab)
        {
            _book = book;
            _mentions = book == null ? null : new ItemMentions(book.Mentions);
            _list.ClearChildren();
            _content.ClearChildren();
            _topicOf.Clear();
            _topicItems.Clear();
            _holdFrames = _scrollFrames = 0;

            if (book == null || book.Topics.Count == 0)
            {
                Text(_content, _textW, Loc.T("guides.failed"), Theme.Bad);
                return;
            }

            // A menu like the main one: groups in the order they first appear (open), topics in file order under them.
            // In the merged guides the groups sit under a header per legendary.
            var menu = new Menu { Parent = _list, Size = _list.ContentRegion.Size, MenuItemHeight = 32, CanSelect = true };
            for (var i = 0; i < book.Topics.Count; i++) _topicItems.Add(null);
            foreach (var section in book.Topics.Select(t => t.Section).Distinct().ToList())
            {
                Container top = menu;
                var indent = MenuIndent;
                if (section != null)
                {
                    var owner = book.Topics.Find(t => t.Section == section).Owner;
                    indent += SectionIndent;
                    var head = Theme.Wrap(GameService.Content.DefaultFont16, section, _list.ContentRegion.Width - MenuIndent);
                    var header = new MenuItem(head) { Parent = menu, TextColor = owner == null ? Theme.Accent : _colorOf(owner) };
                    Fit(header, head);
                    top = header;
                }
                foreach (var group in book.Topics.Where(t => t.Section == section).Select(t => t.Group ?? "").Distinct().ToList())
                {
                    var parent = top;
                    if (group != "") parent = new MenuItem(group) { Parent = top, TextColor = Theme.Accent };
                    for (var i = 0; i < book.Topics.Count; i++)
                    {
                        var t = book.Topics[i];
                        if (t.Section != section || (t.Group ?? "") != group) continue;
                        var name = Theme.Wrap(GameService.Content.DefaultFont16, t.MenuTitle, _list.ContentRegion.Width - indent);
                        var tip = t.MenuTitle == t.Title ? t.Summary : t.Title + (string.IsNullOrEmpty(t.Summary) ? "" : "\n" + t.Summary);
                        var item = new MenuItem(name) { Parent = parent, BasicTooltipText = tip };
                        if (t.Owner != null) item.TextColor = _colorOf(t.Owner);
                        Fit(item, name);
                        _topicOf[item] = i;
                        _topicItems[i] = item;
                    }
                    if (group != "") ((MenuItem)parent).Expand();
                }
                if (section != null) ((MenuItem)top).Expand();
            }
            menu.ItemSelected += (s, e) =>
            {
                if (_selecting || !(e.ActivatedControl is MenuItem mi)) return;
                if (_topicOf.TryGetValue(mi, out var index)) Show(index, 0);
            };
            Select(topic, tab);
        }

        /// <summary>Rows have a fixed height, so a wrapped name gets a taller row instead of overlapping the next one.</summary>
        private static void Fit(MenuItem item, string name)
        {
            var lines = name.Split('\n').Length;
            if (lines > 1) item.MenuItemHeight = 32 + (lines - 1) * LineH;
        }

        /// <summary>Opens the first topic of a group, or of a legendary in the merged guides (main menu sub-items).</summary>
        public void ShowGroup(string group)
        {
            if (_book == null) return;
            var i = _book.Topics.FindIndex(t => t.Head == group);
            if (i >= 0) Select(i);
        }

        /// <summary>
        /// Opens topic <paramref name="id"/> (<see cref="GuideTopic.Uid"/>) ("Guide" buttons); <paramref name="anchor"/> names a sub-tab or a section,
        /// which is unfolded and scrolled to. False when no such topic exists.
        /// </summary>
        public bool ShowTopic(string id, string anchor = null)
        {
            var i = _book?.Topics.FindIndex(t => t.Uid == id) ?? -1;
            if (i < 0) return false;
            var tab = _book.Topics[i].FindAnchor(anchor, out var section);
            if (section != null) _folded[section] = false;
            _scrollTo = section;
            _scrollTarget = null;
            _scrollShift = 4;
            try { Select(i, tab); }
            finally { _scrollTo = null; }
            _scrollFrames = _scrollTarget == null ? 0 : 3;
            return true;
        }

        /// <summary>Called every frame by the module: scrolls to the ShowTopic or folded section once the flow layout has settled.</summary>
        public void Update()
        {
            if (_scrollFrames == 0 || --_scrollFrames > 0)
            {
                // Pictures that finish loading change the content height, which sends the scrollbar back to the top:
                // for half a second after a scroll, put it back (only from the top, so a wheel scroll by the player is left alone).
                if (_scrollFrames > 0 || _holdFrames == 0) return;
                _holdFrames--;
                if (_holdOffset > 0 && _content.VerticalScrollOffset == 0) Ui.ScrollTo(_content, _holdOffset);
                return;
            }
            var c = _scrollTarget;
            _scrollTarget = null;
            if (c == null || c.Parent != _content) return;
            _content.RecalculateLayout();
            _holdOffset = Math.Max(0, c.Location.Y - _scrollShift);
            _holdFrames = 30;
            Ui.ScrollTo(_content, _holdOffset);
        }

        /// <summary>
        /// Folds or unfolds <paramref name="s"/> and rebuilds the topic with its title card <paramref name="row"/> left where it was on screen.
        /// The rebuilt list has no height until it lays out, so the scroll is set a few frames later (see Update).
        /// </summary>
        private void Fold(GuideSection s, Control row, bool folded)
        {
            _folded[s] = !folded;
            _scrollShift = row.Location.Y - _content.VerticalScrollOffset;
            _scrollTo = s;
            _scrollTarget = null;
            _holdFrames = 0;
            try { Show(_topic, _tab, keepScroll: true); }
            finally { _scrollTo = null; }
            _scrollFrames = _scrollTarget == null ? 0 : 3;
        }

        /// <summary>Shows a topic and marks it in the topic menu without re-entering the menu handler.</summary>
        private void Select(int topic, int tab = 0)
        {
            _selecting = true;
            try { _topicItems[topic]?.Select(); }
            finally { _selecting = false; }
            Show(topic, tab);
        }

        /// <summary>Disposes the waypoint popup, clears the tab and frees the guide images.</summary>
        public void Dispose()
        {
            _wpPopup.Dispose();
            _root.ClearChildren();
            // Blish's shared error texture (what a failed load may return) is not ours to free
            foreach (var tex in _images.Values.Where(t => t != null && t != ContentService.Textures.Error).Distinct()) tex.Dispose();
            _images.Clear();
        }

        /// <summary>Builds topic <paramref name="topic"/>, sub-tab <paramref name="tab"/>; keeps the scroll position when only a fold changed.</summary>
        private void Show(int topic, int tab, bool keepScroll = false)
        {
            using (Look()) ShowInLook(topic, tab, keepScroll);
        }

        private void ShowInLook(int topic, int tab, bool keepScroll)
        {
            var scroll = _content.VerticalScrollOffset;
            _lightbox.Close();
            _topic = topic;
            _tab = tab;
            _content.ClearChildren();
            var t = _book.Topics[topic];

            if (t.Id == "tokens")
            {
                // Provisioner Tokens: "Efficient trading" and the waypoint pop-up button sit at the right end of the title row.
                const int PopW = 230, ShopW = 170;
                var bar = new Panel { Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize };
                new Heading(t.Title, _textW - PopW - ShopW - 16, Theme.Font(ContentService.FontSize.Size22)) { Parent = bar, Color = Theme.TitleC };
                var shop = new StandardButton
                {
                    Parent = bar, Text = Loc.T("provisioner.shop"), Width = ShopW, Location = new Point(_textW - PopW - ShopW - 8, 0),
                    BasicTooltipText = Ui.Tip(Loc.T("provisioner.shop.tip")),
                };
                shop.Click += (s, e) => _openShop?.Invoke();
                var pop = new StandardButton
                {
                    Parent = bar, Text = Loc.T("guides.wp"), Width = PopW, Location = new Point(_textW - PopW, 0),
                    BasicTooltipText = Ui.Tip(Loc.T("guides.wp.tip")),
                };
                pop.Click += (s, e) => { var look = PinLook(); using (look()) _wpPopup.Show(t, look); };
            }
            else new Heading(t.Title, _textW, Theme.Font(ContentService.FontSize.Size22)) { Parent = _content, Color = Theme.TitleC };
            AddLinks(t.Links);
            // The first "Start here" topic says once, on its own, what these guides are.
            if (topic == _book.Topics.FindIndex(x => x.Group == GuideBook.StartGroup))
            {
                Text(_content, _textW, MiniGuideNote, Theme.Head, step: 0);
                Ui.Separator(_content, _textW);
            }
            // Every guide opens with the same reminder: durations are rough, they depend on the player and the map.
            new Label { Parent = _content, Width = _textW, AutoSizeHeight = true, Text = Theme.Wrap(Font(-1), Loc.T("guides.approx"), _textW - 2), Font = Font(-1), TextColor = Theme.Muted };
            if (!string.IsNullOrEmpty(t.Summary)) Text(_content, _textW, t.Summary, Theme.Accent, step: 1);
            AddItems(t.Items);

            var tabs = t.Tabs;
            if (tabs.Count > 1) AddTabButtons(tabs);
            if (tab < tabs.Count)
                foreach (var s in tabs[tab].Sections) AddSection(s);

            if (!string.IsNullOrEmpty(_book.Notice))
            {
                Ui.Separator(_content, _textW);
                new Label { Parent = _content, Width = _textW, AutoSizeHeight = true, Text = Theme.Wrap(Font(-1), _book.Notice, _textW - 2), Font = Font(-1), TextColor = Theme.Muted };
            }
            if (!keepScroll) _holdFrames = 0; // a new topic or tab starts at the top; no old position comes back
            _content.VerticalScrollOffset = keepScroll ? scroll : 0;
        }

        /// <summary>Room a nested menu item loses to its indent, arrow and scrollbar (kept generous so Blish does not wrap a line).</summary>
        private const int MenuIndent = 56, SectionIndent = 16;

        /// <summary>Settings "Guide text size": rebuilds the open topic at the new size, keeping its scroll position.</summary>
        public void SetTextSize(int size)
        {
            if (size == _size) return;
            _size = size;
            if (_book != null && _book.Topics.Count > 0) Show(_topic, _tab, keepScroll: true);
        }
    }
}
