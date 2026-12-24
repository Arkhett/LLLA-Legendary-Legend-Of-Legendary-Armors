// Item presentation for material rows: icon, name, tooltip, TP / Wiki / Guide buttons and chat links.
// Used by every tab that lists materials.
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>
    /// Materials shown like in-game items: icon, rarity colour, a tooltip with the count in each place,
    /// icon click = chat link into chat, "TP" = item name to the clipboard for the trading post search, "Wiki" = wiki search,
    /// "Guide" = the Guides tab at the topic that covers the material (only when one does).
    /// Add-ons cannot open the bank, storage or trading post, or buy anything.
    /// </summary>
    internal static class ItemUi
    {
        /// <summary>Icon size, width of one button and width of the three-button group, in pixels.</summary>
        public const int IconSize = 32, BtnW = 48, ButtonsW = 3 * BtnW + 2 * 6;

        // Gap between the Group pill and the TP / Wiki / Guide buttons (thinner than Ui.ColGap).
        private const int TailGap = 4;

        /// <summary>
        /// The widths of a material row's last cell: the Group pill gets the width of the longest group name so it is never cut,
        /// and the cell holds the pill and the buttons.
        /// </summary>
        public static void TailWidths(out int groupW, out int tailW)
        {
            groupW = MatGroup.Filters.Max(g => (int)Math.Ceiling(Theme.TinyFont.MeasureString(MatGroup.Label(g)).Width) + 14);
            tailW = groupW + TailGap + ButtonsW;
        }

        /// <summary>The last cell of a material row: the Group pill and the <see cref="Buttons"/>; empty without a material.</summary>
        public static void GroupTail(Container row, int groupW, int tailW, MaterialRow m)
        {
            var tail = new FlowPanel
            {
                Parent = row, Width = tailW, HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(TailGap, 0),
            };
            var grp = new FlowPanel { Parent = tail, Width = groupW, HeightSizingMode = SizingMode.AutoSize };
            if (m == null) return;
            new Badge(MatGroup.Label(m.Def.Group), Theme.Group(m.Def.Group)) { Parent = grp };
            Buttons(tail, m);
        }

        /// <summary>Set by the module: does a guide cover this material key, and open it (switches to the Guides tab).</summary>
        public static Func<string, bool> HasGuide = key => false;
        public static Action<string> OpenGuide = key => { };
        /// <summary>True while a tab draws the second armor (<see cref="SetSwap"/>): the guides are the first armor's, so no Guide buttons.</summary>
        public static bool GuidesOff;
        /// <summary>Whether to put a Guide button for <paramref name="key"/>.</summary>
        public static bool ShowGuide(string key) => !GuidesOff && HasGuide(key);

        /// <summary>The API item behind a material; null for wallet currencies and unknown ids.</summary>
        public static ItemInfo ItemOf(TrackerModel M, MaterialRow m)
        {
            if (M?.Cat == null || m.Def.Kind == "wallet") return null;
            if (m.Def.Kind == "name") return M.Cat.Items.Values.FirstOrDefault(i => i.Name == m.Def.Name);
            return M.Cat.Items.Get(m.Def.Id);
        }

        /// <summary>Icon URL of a material: the currency icon for a wallet entry, else the item's icon; null when unknown.</summary>
        public static string IconUrl(TrackerModel M, MaterialRow m) =>
            m.Def.Kind == "wallet" ? M?.Cat?.CurrencyIcons.Get(m.Def.Id) : ItemOf(M, m)?.Icon;

        /// <summary>Colour for an item rarity name.</summary>
        public static Color RarityColor(string rarity) => Theme.Rarity(rarity);

        /// <summary>Tooltip text: name, rarity, have / need, count per place, prices, what it is for and how to get it.
        /// <paramref name="need"/>: what one piece needs (Craft &amp; Forge); left out, the armor's whole need.</summary>
        public static string Tip(TrackerModel M, MaterialRow m, long? need = null)
        {
            var item = ItemOf(M, m);
            var lines = new List<string> { m.Name };
            if (item?.Rarity != null) lines.Add(Words.Rarity(item.Rarity));
            var of = need ?? m.Full;
            var left = need.HasValue ? Math.Max(0, need.Value - m.Got) : m.Left;
            lines.Add(Loc.F("item.have", m.Got.ToString("N0"), of.ToString("N0"), need.HasValue ? Loc.T("item.have.piece") : "", left > 0 ? Loc.F("item.have.left", left.ToString("N0")) : Loc.T("item.have.done")));
            if (m.Def.Kind == "wallet") lines.Add("  " + Loc.T("item.wallet"));
            else if (item != null && M.Acc.Where.TryGetValue(item.Id, out var at))
                lines.AddRange(at.OrderByDescending(p => p.Value).Select(p => "  " + Words.Place(p.Key) + ": " + p.Value.ToString("N0")));
            if (m.Tradable) lines.Add(Loc.F("item.tp", Ui.Coin(m.Buy), Ui.Coin(m.Sell)));
            if (!string.IsNullOrEmpty(m.Def.UsedFor)) lines.Add(Loc.F("item.usedFor", m.Def.UsedFor));
            if (!string.IsNullOrEmpty(m.Def.How)) lines.Add(m.Def.How);
            if (!string.IsNullOrEmpty(m.Check)) lines.Add(m.Check);
            if (item?.ChatLink != null) lines.Add(Loc.T("item.linkTip"));
            return Ui.Tip(string.Join("\n", lines));
        }

        /// <summary>Width of the "$" price mark left of an icon, and of the whole icon cell (mark + icon).</summary>
        public const int MarkW = 14, IconCellW = MarkW + IconSize;

        /// <summary>
        /// The icon cell: the "$" price mark (tradable materials only; green cheap, grey usual or no history yet, red expensive,
        /// with the usual price in its tooltip), then the 32 px icon; a click on the icon puts the item's chat link into chat (items only).
        /// </summary>
        public static void Icon(Container parent, TrackerModel M, MaterialRow m)
        {
            var cell = new Panel { Parent = parent, Size = new Point(IconCellW, IconSize) };
            PriceMark(cell, M, m);
            var url = IconUrl(M, m);
            var img = new Image
            {
                Parent = cell, Location = new Point(MarkW, 0), Size = new Point(IconSize, IconSize), BasicTooltipText = Tip(M, m),
                Texture = string.IsNullOrEmpty(url) ? null : GameService.Content.GetRenderServiceTexture(url),
            };
            var link = ItemOf(M, m)?.ChatLink;
            if (!string.IsNullOrEmpty(link)) img.Click += (s, e) => PasteLink(link, m.Name);
        }

        /// <summary>
        /// The "$" price mark of a tradable material, <see cref="MarkW"/> wide, coloured by <see cref="PriceHistory.Level(IList{long})"/>;
        /// an empty cell of the same width for other materials, so columns stay aligned.
        /// </summary>
        public static void PriceMark(Container parent, TrackerModel M, MaterialRow m, int height = IconSize)
        {
            if (m == null || !m.Tradable) { new Panel { Parent = parent, Size = new Point(MarkW, height) }; return; }
            var series = M?.State == null ? new List<long>() : PriceHistory.Series(M.State.Prices, m.Key);
            var level = PriceHistory.Level(series);
            new Label
            {
                Parent = parent, Size = new Point(MarkW, height), Text = "$", Font = Theme.Font(ContentService.FontSize.Size16, true),
                TextColor = level == PriceLevel.Cheap ? Theme.Good : level == PriceLevel.High ? Theme.Bad : Theme.Muted,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Middle, ShowShadow = true,
                BasicTooltipText = Ui.Tip(m.Name + "\n" + PriceHistory.Explain(series)),
            };
        }

        /// <summary>The item name in its rarity colour (with a shadow, like in game), with the item tooltip.</summary>
        public static Label Name(Container parent, int width, TrackerModel M, MaterialRow m, string text = null)
        {
            var color = RarityColor(ItemOf(M, m)?.Rarity);
            var l = Ui.Cell(parent, width, text ?? m.Name, color, Tip(M, m), big: true);
            l.ShowShadow = true;
            return l;
        }

        /// <summary>"TP" (copy the name for the trading post search), "Wiki" and, when a guide covers the material, "Guide" buttons.</summary>
        public static void Buttons(Container parent, MaterialRow m)
        {
            var box = new FlowPanel { Parent = parent, Width = ButtonsW, HeightSizingMode = SizingMode.AutoSize, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(6, 0) };
            if (m.Tradable)
            {
                var tp = new StandardButton { Parent = box, Text = Loc.T("item.btn.tp"), Width = BtnW, BasicTooltipText = Loc.F("item.btn.tp.tip", m.Name) };
                tp.Click += async (s, e) =>
                {
                    var ok = false;
                    try { ok = await ClipboardUtil.WindowsClipboardService.SetTextAsync(m.Name); }
                    catch (Exception) { /* clipboard held by another program: reported below */ }
                    ScreenNotification.ShowNotification(ok ? Loc.F("item.copied", Short(m.Name)) : Loc.F("item.copyFailed", Short(m.Name)));
                };
            }
            else Ui.Spacer(box, BtnW);
            var wiki = new StandardButton { Parent = box, Text = Loc.T("links.wiki"), Width = BtnW, BasicTooltipText = Loc.T("item.btn.wiki.tip") };
            wiki.Click += (s, e) => TodayView.OpenLink("https://wiki.guildwars2.com/index.php?search=" + Uri.EscapeDataString(m.Def.Name));
            if (!ShowGuide(m.Key)) return;
            var guide = new StandardButton { Parent = box, Text = Loc.T("links.guide"), Width = BtnW, BasicTooltipText = Loc.F("links.guide.tip", m.Name) };
            guide.Click += (s, e) => OpenGuide(m.Key);
        }

        /// <summary>Puts a chat link into the chat box (the user sends it); with the chat closed it only copies it.</summary>
        internal static void PasteLink(string link, string name) => ToChat(link, name);

        /// <summary>
        /// Copies a chat code and pastes it only when the chat box is already open. Blish's paste sends Enter and Ctrl+V
        /// as keystrokes; with the chat closed they reach the game as movement keys (dodge, mount).
        /// </summary>
        internal static async void ToChat(string code, string what)
        {
            what = Short(what);
            var ok = false;
            try { ok = await ClipboardUtil.WindowsClipboardService.SetTextAsync(code); }
            catch (Exception) { /* clipboard held by another program: reported below */ }
            if (!ok) { ScreenNotification.ShowNotification(Loc.F("item.copyFailed", what)); return; }
            if (GameService.GameIntegration.Gw2Instance.IsInGame && GameService.Gw2Mumble.UI.IsTextInputFocused)
            {
                try { GameService.GameIntegration.Chat.Paste(code); }
                catch (Exception) { /* stays on the clipboard */ }
            }
            ScreenNotification.ShowNotification(Loc.F("item.copied", what));
        }

        /// <summary>A name short enough for a one-line screen notice: cut at the first " (" or ";", at most 40 characters.</summary>
        internal static string Short(string what)
        {
            if (string.IsNullOrEmpty(what)) return what;
            var cut = what.IndexOfAny(new[] { '(', ';' });
            if (cut > 0) what = what.Substring(0, cut).TrimEnd(' ', ',', '-');
            return what.Length <= 40 ? what : what.Substring(0, 39).TrimEnd() + "...";
        }
    }
}
