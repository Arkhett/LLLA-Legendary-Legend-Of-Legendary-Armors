// Guides tab: topic menu on the left, the picked topic's text, steps, items, images and vendor rows on the right.
// The content comes from the guide book given at construction.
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
    /// <summary>Guides text size, picked in the Settings tab: body text 14, 16, 18 or 20.</summary>
    public enum GuideTextSize
    {
        /// <summary>Body text 14.</summary>
        Small,
        /// <summary>Body text 16.</summary>
        Medium,
        /// <summary>Body text 18.</summary>
        Large,
        /// <summary>Body text 20.</summary>
        Huge
    }

    /// <summary>
    /// Guides tab: grouped topic list on the left, the picked topic on the right: title, buttons to the
    /// original guides, sub-tab buttons, then the tab's sections (folding titles, steps, item icons, map
    /// images with numbered markers, vendor rows with WP buttons). A click on an image shows it full size.
    /// Item names in the texts get a small icon in front (RichText).
    /// Content is static (Data/guides.json), so it needs no account data and no refresh.
    /// </summary>
    internal class GuidesView
    {
        private const int ListW = 210, Gap = 14, LinkW = 110, TabW = 96, FoldW = 32, ImageMaxW = 640;
        private const int WpBtnW = 58;   // TodayView's button width

        private readonly Panel _root;
        private readonly GuideBook _book;
        /// <summary>The "Pop up window with WP" window (Provisioner Tokens), made on first use.</summary>
        private readonly WpPopup _wpPopup = new WpPopup();
        /// <summary>Finds item names in the texts, for the small icons (null when the guides did not load).</summary>
        private readonly ItemMentions _mentions;
        private readonly Func<string, Texture2D> _texture;
        private readonly FlowPanel _content;
        private readonly Dictionary<MenuItem, int> _topicOf = new Dictionary<MenuItem, int>();
        private readonly List<MenuItem> _topicItems = new List<MenuItem>();
        private bool _selecting;
        /// <summary>Fold state per section, starting from its "collapsed" flag; kept while the module runs.</summary>
        private readonly Dictionary<GuideSection, bool> _folded = new Dictionary<GuideSection, bool>();
        private readonly int _textW;
        private int _topic, _tab;
        private Panel _lightbox;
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

        /// <summary>Builds the tab in <paramref name="root"/> from <paramref name="book"/> (null or empty shows a load-failed line); <paramref name="texture"/> loads a guide image by path.</summary>
        public GuidesView(Panel root, GuideBook book, Func<string, Texture2D> texture)
        {
            _root = root;
            _book = book;
            _mentions = book == null ? null : new ItemMentions(book.Mentions);
            _texture = texture;

            var list = new Panel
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

            if (book == null || book.Topics.Count == 0)
            {
                Text(_content, _textW, Loc.T("guides.failed"), Theme.Bad);
                return;
            }

            // A menu like the main one: groups in the order they first appear (open), topics in file order under them.
            var menu = new Menu { Parent = list, Size = list.ContentRegion.Size, MenuItemHeight = 32, CanSelect = true };
            for (var i = 0; i < book.Topics.Count; i++) _topicItems.Add(null);
            foreach (var group in book.Topics.Select(t => t.Group ?? "").Distinct().ToList())
            {
                Container parent = menu;
                if (group != "") parent = new MenuItem(group) { Parent = menu, TextColor = Theme.Accent };
                for (var i = 0; i < book.Topics.Count; i++)
                {
                    if ((book.Topics[i].Group ?? "") != group) continue;
                    var t = book.Topics[i];
                    var name = Theme.Wrap(GameService.Content.DefaultFont16, t.MenuTitle, list.ContentRegion.Width - MenuIndent);
                    var tip = t.MenuTitle == t.Title ? t.Summary : t.Title + (string.IsNullOrEmpty(t.Summary) ? "" : "\n" + t.Summary);
                    var item = new MenuItem(name) { Parent = parent, BasicTooltipText = tip };
                    // Rows have a fixed height, so a wrapped name gets a taller row instead of overlapping the next one.
                    var lines = name.Split('\n').Length;
                    if (lines > 1) item.MenuItemHeight = 32 + (lines - 1) * LineH;
                    _topicOf[item] = i;
                    _topicItems[i] = item;
                }
                if (parent is MenuItem g) g.Expand();
            }
            menu.ItemSelected += (s, e) =>
            {
                if (_selecting || !(e.ActivatedControl is MenuItem mi)) return;
                if (_topicOf.TryGetValue(mi, out var index)) Show(index, 0);
            };
            Select(0);
        }

        /// <summary>Opens the first topic of a group (main menu sub-items).</summary>
        public void ShowGroup(string group)
        {
            if (_book == null) return;
            var i = _book.Topics.FindIndex(t => t.Group == group);
            if (i >= 0) Select(i);
        }

        /// <summary>
        /// Opens topic <paramref name="id"/> ("Guide" buttons); <paramref name="anchor"/> names a sub-tab or a section,
        /// which is unfolded and scrolled to. False when no such topic exists.
        /// </summary>
        public bool ShowTopic(string id, string anchor = null)
        {
            var i = _book?.Topics.FindIndex(t => t.Id == id) ?? -1;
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

        /// <summary>Disposes the waypoint popup and clears the tab.</summary>
        public void Dispose()
        {
            _wpPopup.Dispose();
            _root.ClearChildren();
        }

        /// <summary>Builds topic <paramref name="topic"/>, sub-tab <paramref name="tab"/>; keeps the scroll position when only a fold changed.</summary>
        private void Show(int topic, int tab, bool keepScroll = false)
        {
            var scroll = _content.VerticalScrollOffset;
            CloseLightbox();
            _topic = topic;
            _tab = tab;
            _content.ClearChildren();
            var t = _book.Topics[topic];

            if (t.Id == "tokens")
            {
                // Provisioner Tokens: the waypoint pop-up button sits at the right end of the title row.
                const int PopW = 230;
                var bar = new Panel { Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize };
                new Heading(t.Title, _textW - PopW - 8, Theme.Font(ContentService.FontSize.Size22)) { Parent = bar, Color = Theme.TitleC };
                var pop = new StandardButton
                {
                    Parent = bar, Text = Loc.T("guides.wp"), Width = PopW, Location = new Point(_textW - PopW, 0),
                    BasicTooltipText = Ui.Tip(Loc.T("guides.wp.tip")),
                };
                pop.Click += (s, e) => _wpPopup.Show(t);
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

        private static string MiniGuideNote => Loc.T("guides.mini");

        /// <summary>Room a nested menu item loses to its indent, arrow and scrollbar (kept generous so Blish does not wrap a line).</summary>
        private const int MenuIndent = 56;
        /// <summary>Extra row height per wrapped line of a menu name (DefaultFont16).</summary>
        private const int LineH = 18;

        /// <summary>A button wide enough for its text (at least <paramref name="min"/>), so long tab names are not cut.</summary>
        private static int FitW(string text, int min) =>
            Math.Max(min, (int)Math.Ceiling(GameService.Content.DefaultFont14.MeasureString(text ?? "").Width) + 24);

        /// <summary>One button per original guide (site name); the tooltip names the page, author and date.</summary>
        private void AddLinks(List<GuideSource> links)
        {
            if (links == null || links.Count == 0) return;
            var row = Wrap();
            new Label { Parent = row, Text = Loc.T("guides.label"), Font = Font(), TextColor = Theme.Head, AutoSizeWidth = true, Height = 26, VerticalAlignment = VerticalAlignment.Middle };
            foreach (var src in links)
            {
                var by = string.Join(", ", new[] { src.Author == null ? null : Loc.F("guides.by", src.Author), src.Updated == null ? null : Loc.F("guides.updated", src.Updated) }
                    .Where(x => !string.IsNullOrEmpty(x)));
                var b = new StandardButton
                {
                    Parent = row, Text = src.Site ?? Loc.T("guides.link"), Width = FitW(src.Site ?? Loc.T("guides.link"), LinkW),
                    BasicTooltipText = Ui.Tip((src.Title ?? "") + (by == "" ? "" : "\n" + by) + "\n" + Loc.T("guides.opens") + "\n" + src.Url),
                };
                b.Click += (o, e) => TodayView.OpenLink(src.Url);
            }
        }

        private void AddTabButtons(List<GuideTab> tabs)
        {
            var row = Wrap();
            for (var i = 0; i < tabs.Count; i++)
            {
                var index = i;
                var b = new StandardButton { Parent = row, Text = tabs[i].Title, Width = FitW(tabs[i].Title, TabW), Enabled = i != _tab };
                b.Click += (o, e) => Show(_topic, index);
            }
        }

        /// <summary>Folding title row ("-" / "+"), then text, steps, icons, image and vendor rows unless folded.</summary>
        private void AddSection(GuideSection s)
        {
            if (!_folded.TryGetValue(s, out var folded)) folded = s.Collapsed;
            if (!string.IsNullOrEmpty(s.Title))
            {
                var row = new Card { Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize, Background = Theme.Card, Stripe = Theme.Accent,
                    FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(Ui.ColGap, 0), OuterControlPadding = new Vector2(8, 4) };
                var fold = new StandardButton { Parent = row, Text = folded ? "+" : "-", Width = FoldW, BasicTooltipText = folded ? Loc.T("guides.show") : Loc.T("guides.hide") };
                fold.Click += (o, e) => Fold(s, row, folded);
                if (s == _scrollTo) _scrollTarget = row;
                new Label { Parent = row, Text = s.Title, Font = Theme.SectionFont, TextColor = Theme.Accent, Width = _textW - FoldW - Ui.ColGap - 16, AutoSizeHeight = true, WrapText = true, ShowShadow = true };
            }
            else folded = false;
            if (folded) return;

            if (!string.IsNullOrEmpty(s.Text)) Text(_content, _textW, s.Text);
            for (var i = 0; i < s.Steps.Count; i++) Step(i + 1, s.Steps[i]);
            AddItems(s.Items);
            AddImage(s);
            foreach (var wp in s.Wps) AddWpRow(wp);
        }

        /// <summary>A row of 32 px icons; each has the item name (and note) as tooltip, a click puts its chat link into chat.</summary>
        private void AddItems(List<GuideItem> items)
        {
            if (items == null || items.Count == 0) return;
            var row = Wrap();
            foreach (var it in items)
            {
                var tip = it.Name + (string.IsNullOrEmpty(it.Note) ? "" : "\n" + it.Note) + (string.IsNullOrEmpty(it.ChatLink) ? "" : "\n" + Loc.T("richtext.linkTip"));
                var img = new Image
                {
                    Parent = row, Size = new Point(ItemUi.IconSize, ItemUi.IconSize), BasicTooltipText = tip,
                    Texture = string.IsNullOrEmpty(it.Icon) ? null : GameService.Content.GetRenderServiceTexture(it.Icon),
                };
                if (!string.IsNullOrEmpty(it.ChatLink)) img.Click += (o, e) => ItemUi.PasteLink(it.ChatLink, it.Name);
            }
        }

        private void AddImage(GuideSection s)
        {
            if (string.IsNullOrEmpty(s.Image)) return;
            var tex = Load(s.Image);
            if (tex != null)
            {
                var w = Math.Min(Math.Min(ImageMaxW, _textW), tex.Width);
                var img = new Image
                {
                    Parent = _content, Texture = tex, Size = new Point(w, w * tex.Height / tex.Width),
                    BasicTooltipText = (string.IsNullOrEmpty(s.ImageNote) ? "" : s.ImageNote + "\n") + Loc.T("guides.enlarge"),
                };
                img.Click += (o, e) => OpenLightbox(tex);
            }
            if (!string.IsNullOrEmpty(s.ImageNote)) Text(_content, _textW, s.ImageNote, Theme.Muted);
        }

        /// <summary>A numbered step: the number in a gold pill, then the text.</summary>
        private void Step(int n, string text)
        {
            var row = Ui.Row(_content, _textW);
            row.ControlPadding = new Vector2(8, 0);
            var pill = new Badge(n.ToString(), Theme.Accent) { Parent = row };
            pill.Width = Math.Max(pill.Width, 26);
            Text(row, _textW - pill.Width - 8, text);
        }

        private Texture2D Load(string path)
        {
            try
            {
                var tex = _texture(path);
                return tex != null && tex.Width > 0 ? tex : null;
            }
            catch (Exception) { return null; }   // missing file: show the note only
        }

        /// <summary>The image over the whole Guides tab, scaled to fit (up to 2x); a click anywhere closes it.</summary>
        private void OpenLightbox(Texture2D tex)
        {
            CloseLightbox();
            _lightbox = new Panel
            {
                Parent = _root, Location = Point.Zero, Size = _root.Size, ZIndex = 100,
                BackgroundColor = new Color(0, 0, 0, 230), BasicTooltipText = Loc.T("guides.close"),
            };
            var scale = Math.Min(2.0, Math.Min((double)_root.Width / tex.Width, (double)_root.Height / tex.Height));
            var size = new Point((int)(tex.Width * scale), (int)(tex.Height * scale));
            var at = new Point((_root.Width - size.X) / 2, (_root.Height - size.Y) / 2);
            // a thin gold frame around the picture
            new Panel { Parent = _lightbox, Location = at - new Point(2, 2), Size = size + new Point(4, 4), BackgroundColor = Theme.Accent * 0.7f };
            var img = new Image { Parent = _lightbox, Texture = tex, Size = size, BasicTooltipText = Loc.T("guides.close"), Location = at };
            new Label { Parent = _lightbox, Text = Loc.T("guides.closeAny"), Font = Font(-1), TextColor = Theme.Muted, AutoSizeWidth = true, AutoSizeHeight = true, Location = new Point(8, 4) };
            _lightbox.Click += (o, e) => CloseLightbox();
            img.Click += (o, e) => CloseLightbox();
        }

        private void CloseLightbox()
        {
            _lightbox?.Dispose();
            _lightbox = null;
        }

        /// <summary>
        /// Vendor or place: WP button, then "n. NPC - cost - limit" and a grey line with the waypoint and note.
        /// Without an NPC the waypoint name leads the first line.
        /// </summary>
        private void AddWpRow(GuideWp wp)
        {
            var row = new Card { Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(Ui.ColGap, 0), OuterControlPadding = new Vector2(6, 4) };
            var buttons = new FlowPanel { Parent = row, Width = WpBtnW, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.LeftToRight };
            TodayView.AddWp(buttons, wp.Code, wp.Name);

            var hasNpc = !string.IsNullOrEmpty(wp.Npc);
            var head = string.Join(" - ", new[] { hasNpc ? wp.Npc : wp.Name, wp.Cost, wp.Limit }.Where(x => !string.IsNullOrEmpty(x)));
            var sub = string.Join(" - ", new[] { hasNpc ? wp.Name : null, wp.Note }.Where(x => !string.IsNullOrEmpty(x)));

            var w = _textW - WpBtnW - Ui.ColGap - 16;
            var cell = new FlowPanel { Parent = row, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom };
            Text(cell, w, (wp.N > 0 ? wp.N + ". " : "") + head, Theme.TitleC, wp.Code);
            if (sub != "") Text(cell, w, sub, Theme.Muted);
        }

        /// <summary>A guide text cell at the picked size, <paramref name="step"/> sizes up; item names in it get a small icon.</summary>
        private Control Text(Container parent, int width, string text, Color? color = null, string tip = null, int step = 0)
        {
            var runs = _mentions?.Split(text);
            if (runs != null && runs.Exists(r => r.Item != null))
                return new RichText(runs, Font(step), color ?? Theme.Text, tip, width) { Parent = parent };
            var l = Ui.Cell(parent, width, text, color, tip);
            l.Font = Font(step);
            l.WrapText = false;
            l.Text = Theme.Wrap(l.Font, text, width - 2);
            return l;
        }

        /// <summary>Settings "Guide text size": rebuilds the open topic at the new size, keeping its scroll position.</summary>
        public void SetTextSize(int size)
        {
            if (size == _size) return;
            _size = size;
            if (_book != null && _book.Topics.Count > 0) Show(_topic, _tab, keepScroll: true);
        }

        /// <summary>A wrapping left-to-right row for buttons and icons.</summary>
        private FlowPanel Wrap() => new FlowPanel
        {
            Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
        };
    }
}
