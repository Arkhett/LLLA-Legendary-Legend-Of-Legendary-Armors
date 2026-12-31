// Guides tab: draws the sections, links, items, images and waypoints of a topic.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using LLLA.Core;

namespace LLLA.UI
{
    internal partial class GuidesView
    {
        private static string MiniGuideNote => Loc.T("guides.mini");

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
                b.Click += (o, e) => LinkButtons.OpenLink(src.Url);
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
                img.Click += (o, e) => { using (Look()) _lightbox.Open(tex, Font(-1)); };
            }
            if (!string.IsNullOrEmpty(s.ImageNote)) Text(_content, _textW, s.ImageNote, Theme.Muted);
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
            LinkButtons.AddWp(buttons, wp.Code, wp.Name);

            var hasNpc = !string.IsNullOrEmpty(wp.Npc);
            var head = string.Join(" - ", new[] { hasNpc ? wp.Npc : wp.Name, wp.Cost, wp.Limit }.Where(x => !string.IsNullOrEmpty(x)));
            var sub = string.Join(" - ", new[] { hasNpc ? wp.Name : null, wp.Note }.Where(x => !string.IsNullOrEmpty(x)));

            var w = _textW - WpBtnW - Ui.ColGap - 16;
            var cell = new FlowPanel { Parent = row, Width = w, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleTopToBottom };
            Text(cell, w, (wp.N > 0 ? wp.N + ". " : "") + head, Theme.TitleC, wp.Code);
            if (sub != "") Text(cell, w, sub, Theme.Muted);
        }

        /// <summary>A numbered step: the number in a pill of the accent colour, then the text.</summary>
        private void Step(int n, string text)
        {
            var row = Ui.Row(_content, _textW);
            row.ControlPadding = new Vector2(8, 0);
            var pill = new Badge(n.ToString(), Theme.Accent) { Parent = row };
            pill.Width = Math.Max(pill.Width, 26);
            Text(row, _textW - pill.Width - 8, text);
        }

        /// <summary>The guide image at <paramref name="path"/>, loaded on first use and then reused; null when it does not load.</summary>
        private Texture2D Load(string path)
        {
            if (_images.TryGetValue(path, out var known)) return known;
            Texture2D tex;
            try { tex = _texture(path); }
            catch (Exception) { tex = null; }   // missing file: show the note only
            return _images[path] = tex != null && tex.Width > 0 ? tex : null;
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

        /// <summary>A wrapping left-to-right row for buttons and icons.</summary>
        private FlowPanel Wrap() => new FlowPanel
        {
            Parent = _content, Width = _textW, HeightSizingMode = SizingMode.AutoSize,
            FlowDirection = ControlFlowDirection.LeftToRight, ControlPadding = new Vector2(8, 4),
        };
    }
}
