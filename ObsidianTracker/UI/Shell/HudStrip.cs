// HUD strip: the small on-screen box with the next timed tasks, and its settings.
// The module owns the control and reacts to its Clicked and Dropped events.
using LLLA.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;

namespace LLLA.UI
{
    /// <summary>Values of the hidden "Size" strip setting, which only gives <see cref="StripSettings.Size"/> its default.</summary>
    public enum StripSize
    {
        /// <summary>Smallest strip text.</summary>
        Small,
        /// <summary>Medium strip text.</summary>
        Medium,
        /// <summary>Large strip text.</summary>
        Large,
        /// <summary>Largest strip text.</summary>
        Huge
    }

    /// <summary>The HUD strip's settings, kept together for the module and the Settings tab.</summary>
    internal sealed class StripSettings
    {
        /// <summary>Default screen position of the strip.</summary>
        public static readonly Point Home = new Point(20, 200);
        /// <summary>Most upcoming tasks the strip can list.</summary>
        public const int MaxNext = 5;
        /// <summary>Whether the strip is shown.</summary>
        public SettingEntry<bool> Show;
        /// <summary>Saved screen position (X, Y), background opacity in percent, and how many upcoming tasks to list (1 to <see cref="MaxNext"/>).</summary>
        public SettingEntry<int> X, Y, Opacity, Next;
        /// <summary>Keys into <see cref="TextColors"/> and <see cref="Backs"/>.</summary>
        public SettingEntry<string> TextColor, Back;
        /// <summary>Text size in points (Settings slider, one of <see cref="Theme.TextSizes"/>).</summary>
        public SettingEntry<int> Size;
        /// <summary>"What the strip tracks": the Today line (done count and finish date) and the set's overall progress line.</summary>
        public SettingEntry<bool> Today, Progress;
        /// <summary>Same place: slot of the piece the strip follows ("" = none), and the tracked materials per set ("set:key,key;...", see <see cref="Core.StripTrack"/>).</summary>
        public SettingEntry<string> Piece, Items;
        /// <summary>Same place, with several legendaries tracked: keys of those unticked ("key;key", see <see cref="Core.StripTrack.Hidden"/>).</summary>
        public SettingEntry<string> Hidden;

        /// <summary>Text colour of the strip; "Timing" (null) takes the set's text colour. Task lines on now (green) or soon (amber) keep the Today tab's colours with any of them.</summary>
        public static readonly Dictionary<string, Color?> TextColors = new Dictionary<string, Color?>
        {
            ["Timing"] = null, ["White"] = Color.White, ["Gold"] = new Color(255, 204, 102), ["Violet"] = new Color(196, 160, 255),
            ["Green"] = new Color(120, 230, 120), ["Cyan"] = new Color(110, 220, 240),
        };

        /// <summary>Background colours by name.</summary>
        public static readonly Dictionary<string, Color> Backs = new Dictionary<string, Color>
        {
            ["Black"] = Color.Black, ["Obsidian"] = new Color(30, 16, 46), ["Navy"] = new Color(12, 24, 56), ["Wine"] = new Color(56, 12, 24),
        };

        /// <summary>Point size for a Small/Medium/Large/Huge pick, used as the default of <see cref="Size"/>.</summary>
        private static int Pt(StripSize s) =>
            s == StripSize.Small ? 14 : s == StripSize.Medium ? 16 : s == StripSize.Large ? 20 : 24;

        /// <summary>Defines the settings: <c>ShowHudStrip</c> at the top level, the rest in a hidden sub-collection.</summary>
        public void Define(SettingCollection settings, SettingDefaults defaults)
        {
            Show = defaults.Define(settings, "ShowHudStrip", true, () => Loc.T("settings.showHudStrip.name"),
                () => Loc.T("settings.showHudStrip.desc"));
            var hidden = settings.AddSubCollection("HudStrip", false);
            X = defaults.Define(hidden, "X", Home.X);
            Y = defaults.Define(hidden, "Y", Home.Y);
            Opacity = defaults.Define(hidden, "Opacity", 60);
            Next = defaults.Define(hidden, "Next", 1);
            TextColor = defaults.Define(hidden, "TextColor", "Timing");
            Back = defaults.Define(hidden, "Back", "Black");
            Today = defaults.Define(hidden, "TrackToday", true);
            Progress = defaults.Define(hidden, "TrackProgress", false);
            Piece = defaults.Define(hidden, "TrackPiece", "");
            Items = defaults.Define(hidden, "TrackItems", "");
            Hidden = defaults.Define(hidden, "HiddenSets", "");
            // "Size" (Small/Medium/Large/Huge) is defined only so that a saved pick sets the default of "SizePt".
            Size = defaults.DefineAs(hidden, "SizePt", Pt(defaults.Define(hidden, "Size", StripSize.Small).Value), Pt(StripSize.Small));
        }
    }

    /// <summary>
    /// A small box on the game screen: next timed Today tasks with their countdowns, today's done count, the timegate finish date and tracked progress.
    /// Drag it to move it (the dropped spot is reported through <see cref="Dropped"/>); a click without a drag raises <see cref="Clicked"/>.
    /// </summary>
    internal sealed class HudStrip : Control
    {
        private const int PadX = 10, PadY = 6, DragSlop = 4;
        private string[] _lines = new string[0];
        private Color[] _colors = new Color[0];
        private Color _back = Color.Black * 0.6f;
        private BitmapFont _font = Theme.SmallFont;
        private bool _down;
        private Point _grab, _start;

        /// <summary>Raised when the strip is released without a drag.</summary>
        public event EventHandler Clicked;
        /// <summary>Raised when the strip is released after a drag; <c>Location</c> then holds the final spot.</summary>
        public event EventHandler Dropped;

        /// <summary>True while the mouse holds the strip (the module then leaves its position alone).</summary>
        public bool Held => _down;

        /// <summary>Creates the strip at <paramref name="location"/> and listens to the global mouse release until disposed.</summary>
        public HudStrip(Point location)
        {
            Location = location;
            Size = new Point(200, 40);
            BasicTooltipText = Loc.T("hudstrip.tip");
            GameService.Input.Mouse.LeftMouseButtonReleased += OnMouseReleased;
        }

        /// <summary>
        /// Sets the lines, colours and font; the box resizes to fit. Line i takes <paramref name="lineColors"/>[i] when given,
        /// otherwise <paramref name="color"/>.
        /// </summary>
        public void SetText(string text, Color color, Color back, BitmapFont font, IList<Color> lineColors = null)
        {
            var lines = (text ?? "").Split('\n');
            var colors = new Color[lines.Length];
            for (var i = 0; i < lines.Length; i++) colors[i] = lineColors != null && i < lineColors.Count ? lineColors[i] : color;
            if (back == _back && font == _font && lines.SequenceEqual(_lines) && colors.SequenceEqual(_colors)) return;
            _lines = lines;
            _colors = colors;
            _back = back;
            _font = font;
            var w = lines.Select(l => font.MeasureString(l).Width).DefaultIfEmpty(0).Max();
            Size = new Point((int)Math.Ceiling(w) + 2 * PadX, lines.Length * font.LineHeight + 2 * PadY);
        }

        protected override void OnLeftMouseButtonPressed(MouseEventArgs e)
        {
            base.OnLeftMouseButtonPressed(e);
            _down = true;
            _start = GameService.Input.Mouse.Position;
            _grab = _start - Location;
        }

        /// <summary>Every frame: follows the mouse while held.</summary>
        public void Follow()
        {
            if (_down && Dragged()) Location = GameService.Input.Mouse.Position - _grab;
        }

        private bool Dragged()
        {
            var mouse = GameService.Input.Mouse.Position;
            return Math.Abs(mouse.X - _start.X) + Math.Abs(mouse.Y - _start.Y) > DragSlop;
        }

        // Blish's global release event, not the XNA mouse state: the overlay never has focus, so that state reads "released" mid-drag.
        // On release a short press is a click, a longer move saves the spot.
        private void OnMouseReleased(object sender, MouseEventArgs e)
        {
            if (!_down) return;
            _down = false;
            if (Dragged()) { Location = GameService.Input.Mouse.Position - _grab; Dropped?.Invoke(this, EventArgs.Empty); }
            else Clicked?.Invoke(this, EventArgs.Empty);
        }

        protected override void DisposeControl()
        {
            GameService.Input.Mouse.LeftMouseButtonReleased -= OnMouseReleased;
            base.DisposeControl();
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, bounds, _back);
            for (var i = 0; i < _lines.Length; i++)
                spriteBatch.DrawStringOnCtrl(this, _lines[i], _font, new Rectangle(PadX, PadY + i * _font.LineHeight, bounds.Width - 2 * PadX, _font.LineHeight), _colors[i]);
        }
    }
}
