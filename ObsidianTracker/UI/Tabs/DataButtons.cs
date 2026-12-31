// Settings tab: the export and import buttons, and the buttons that ask for a second click.
using System;
using Blish_HUD.Controls;

using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>A button that does its work on a second click within 5 seconds, as "Import data" does.</summary>
    internal sealed class ConfirmButton
    {
        private readonly StandardButton _button;
        private readonly string _text;
        private DateTime _armed;

        /// <summary>Adds the button <paramref name="text"/> to <paramref name="parent"/>; the second click runs <paramref name="run"/>.</summary>
        public ConfirmButton(Container parent, string text, string tip, Action run)
        {
            _text = text;
            var confirm = Loc.T("options.reset.confirm");
            _button = new StandardButton { Parent = parent, Text = text, Width = Math.Max(Ui.FitW(text, 200), Ui.FitW(confirm, 200)), BasicTooltipText = Ui.Tip(tip) };
            _button.Click += (s, e) =>
            {
                var now = DateTime.UtcNow;
                if (now < _armed) { _armed = default; _button.Text = _text; run(); return; }
                _armed = now.AddSeconds(5);
                _button.Text = confirm;
            };
        }

        /// <summary>Once a second: a button that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_armed == default || DateTime.UtcNow < _armed) return;
            _armed = default;
            _button.Text = _text;
        }
    }

    /// <summary>The Settings tab's "Export data" and "Import data" buttons with the line that says what happened.</summary>
    internal sealed class DataButtons
    {
        private readonly StandardButton _import;
        private readonly Label _dataNote;
        private DateTime _importArmed;

        /// <summary>
        /// "Export data" saves every armor's progress to one dated file; "Import data" puts the newest export back. Import asks for a
        /// second click within 5 seconds. The line under them says what happened.
        /// </summary>
        public DataButtons(OptionRows rows, Func<string> exportData, Func<string> importData, Func<string> importSource)
        {
            var row = rows.Row();
            var export = new StandardButton { Parent = row, Text = Loc.T("options.export"), Width = 160, BasicTooltipText = Loc.T("options.export.tip") };
            _import = new StandardButton { Parent = row, Text = Loc.T("options.import"), Width = 200, BasicTooltipText = Loc.T("options.import.tip") };
            _dataNote = new Label { Parent = rows.List, Width = rows.W, AutoSizeHeight = true, Text = "", TextColor = Theme.Muted, Font = Theme.BodyFont, WrapText = true };
            void Note(string t) { _dataNote.Text = t ?? ""; rows.List.RecalculateLayout(); }
            export.Click += (s, e) => Note(exportData());
            _import.Click += (s, e) =>
            {
                var now = DateTime.UtcNow;
                if (now < _importArmed) { _importArmed = default; _import.Text = Loc.T("options.import"); Note(importData()); return; }
                var source = importSource();
                if (source == null) { Note(Loc.T("options.import.none")); return; }
                _importArmed = now.AddSeconds(5);
                _import.Text = Loc.T("options.import.confirm");
                Note(Loc.F("options.import.ask", source));
            };
        }

        /// <summary>Once a second: an armed "Import data" that was not clicked again in time goes back to its normal text.</summary>
        public void Tick()
        {
            if (_importArmed == default || DateTime.UtcNow < _importArmed) return;
            _importArmed = default;
            _import.Text = Loc.T("options.import");
            _dataNote.Text = "";
        }
    }
}
