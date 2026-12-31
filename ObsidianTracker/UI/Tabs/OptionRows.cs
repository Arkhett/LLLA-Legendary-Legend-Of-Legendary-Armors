// Rows of the Settings tab: each builds one control bound to a Blish HUD setting.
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
    /// Adds setting rows to the Settings tab's list. Each control writes its <see cref="SettingEntry{T}"/> and follows it back
    /// until <see cref="Dispose"/>.
    /// </summary>
    internal sealed class OptionRows : IDisposable
    {
        /// <summary>Height of a row, in pixels.</summary>
        public const int RowH = 32;
        /// <summary>Width of the setting names; other languages need more than English.</summary>
        public static int LabelW => Loc.Lang == "en" ? 170 : 250;
        private readonly List<Action> _unhook = new List<Action>();

        /// <summary>The list the rows go into.</summary>
        public FlowPanel List { get; }
        /// <summary>Width of a row.</summary>
        public int W { get; }

        /// <summary>Rows of width <paramref name="w"/> added to <paramref name="list"/>.</summary>
        public OptionRows(FlowPanel list, int w)
        {
            List = list;
            W = w;
        }

        /// <summary>An empty row, in the list unless <paramref name="parent"/> is given.</summary>
        public FlowPanel Row(Container parent = null) => new FlowPanel
        {
            Parent = parent ?? List, Width = W, Height = RowH, FlowDirection = ControlFlowDirection.SingleLeftToRight, ControlPadding = new Vector2(12, 0),
        };

        /// <summary>A row that starts with the setting's name.</summary>
        public FlowPanel Labeled(string text, string tip)
        {
            var row = Row();
            tip = tip == null ? null : Ui.Tip(tip);
            row.BasicTooltipText = tip;
            new Label { Parent = row, Text = text, Width = LabelW, Height = RowH, TextColor = Theme.Text, Font = Theme.BodyFont, BasicTooltipText = tip };
            return row;
        }

        /// <summary>A checkbox bound both ways to a bool setting.</summary>
        public void Toggle(SettingEntry<bool> entry, string text, string tip) => Toggle(Row(), entry, text, tip);

        /// <summary>A checkbox bound both ways to a bool setting, added to <paramref name="row"/>.</summary>
        public Checkbox Toggle(Container row, SettingEntry<bool> entry, string text, string tip, int width = 300)
        {
            var box = new Checkbox { Parent = row, Text = text, Width = Ui.FitCheckW(text, width), Checked = entry.Value, BasicTooltipText = tip };
            box.CheckedChanged += (s, e) => { if (entry.Value != e.Checked) entry.Value = e.Checked; };
            Follow(entry, () => box.Checked = entry.Value);
            return box;
        }

        /// <summary>A dropdown bound both ways to a setting, shown as text.</summary>
        public FlowPanel Pick<T>(string text, string tip, SettingEntry<T> entry, string[] items, Func<string, T> parse, Func<T, string> show = null)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var pick = new Dropdown { Parent = row, Width = items.Select(i => Ui.FitW(i, 240, 44)).DefaultIfEmpty(240).Max(), BasicTooltipText = tip };
            foreach (var i in items) pick.Items.Add(i);
            pick.SelectedItem = show(entry.Value);
            pick.ValueChanged += (s, e) => { var v = parse(e.CurrentValue); if (!Equals(v, entry.Value)) entry.Value = v; };
            Follow(entry, () => pick.SelectedItem = show(entry.Value));
            return row;
        }

        /// <summary>A dropdown of strip colours: shows their labels, stores the English name.</summary>
        public void PickColor(string text, string tip, SettingEntry<string> entry, string[] names) =>
            Pick(text, tip, entry, names.Select(Words.Color).ToArray(), s => names.FirstOrDefault(n => Words.Color(n) == s) ?? entry.Value, Words.Color);

        /// <summary>
        /// A slider with its number (or <paramref name="show"/>'s text for it), bound both ways to an int setting. With
        /// <paramref name="onRelease"/> a drag moves only the number and the setting changes once, when the mouse button is
        /// let go: for settings that redraw every tab, too slow to do on each step.
        /// </summary>
        public void Slider(string text, string tip, SettingEntry<int> entry, int min, int max, Func<int, string> show = null, int numW = 60, bool onRelease = false)
        {
            show = show ?? (v => v.ToString());
            var row = Labeled(text, tip);
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = min, MaxValue = max, Value = MathHelper.Clamp(entry.Value, min, max), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = numW, Height = RowH, Text = show(entry.Value), TextColor = Theme.Muted, Font = Theme.BodyFont };
            void Save() { var v = (int)Math.Round(bar.Value); if (v != entry.Value) entry.Value = v; }
            bar.ValueChanged += (s, e) => { num.Text = show((int)Math.Round(e.Value)); if (!onRelease || !bar.Dragging) Save(); };
            if (onRelease) bar.IsDraggingChanged += (s, e) => { if (!e.Value) Save(); };
            Follow(entry, () => { bar.Value = MathHelper.Clamp(entry.Value, min, max); num.Text = show(entry.Value); });
        }

        /// <summary>
        /// Blish HUD's own key box for a key binding setting: it edits the binding in place, and Blish saves it with the other settings.
        /// </summary>
        public void KeyRow(string text, string tip, SettingEntry<KeyBinding> entry)
        {
            var row = Labeled(text, tip);
            new KeybindingAssigner(entry.Value) { Parent = row, Width = 260, NameWidth = 0, KeyBindingName = "", BasicTooltipText = Ui.Tip(tip) };
        }

        /// <summary>
        /// A text size bar: it snaps to the sizes Blish has fonts for (<see cref="Theme.TextSizes"/>, 11 to 36) and saves the
        /// size in points; the number beside it shows the size.
        /// </summary>
        public void SizeSlider(string text, string tip, SettingEntry<int> entry)
        {
            var row = Labeled(text, tip);
            int last = Theme.TextSizes.Length - 1;
            var bar = new TrackBar { Parent = row, Width = 260, MinValue = 0, MaxValue = last, Value = Theme.SizeIndex(entry.Value), SmallStep = true, BasicTooltipText = tip };
            var num = new Label { Parent = row, Width = 60, Height = RowH, TextColor = Theme.Muted, Font = Theme.BodyFont };
            void Shown() => num.Text = Loc.F("unit.pt", Theme.TextSizes[Theme.SizeIndex(entry.Value)]);
            Shown();
            bar.ValueChanged += (s, e) =>
            {
                var pt = Theme.TextSizes[MathHelper.Clamp((int)Math.Round(e.Value), 0, last)];
                if (pt != entry.Value) entry.Value = pt;
                Shown();
            };
            Follow(entry, () => { bar.Value = Theme.SizeIndex(entry.Value); Shown(); });
        }

        /// <summary>Calls <paramref name="update"/> when <paramref name="entry"/> changes from elsewhere; the handler is removed on dispose.</summary>
        public void Follow<T>(SettingEntry<T> entry, Action update)
        {
            EventHandler<Blish_HUD.ValueChangedEventArgs<T>> h = (s, e) => update();
            entry.SettingChanged += h;
            _unhook.Add(() => entry.SettingChanged -= h);
        }

        /// <summary>Unhooks every setting handler; the list itself belongs to the tab.</summary>
        public void Dispose()
        {
            foreach (var u in _unhook) u();
        }
    }
}
