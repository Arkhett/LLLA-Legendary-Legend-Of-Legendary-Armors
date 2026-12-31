// Main window: shows a model or a message on the tabs.
using System.Collections.Generic;
using System.Linq;
using LLLA.Core;
using LLLA.Sets;
using LLLA.UI;

namespace LLLA
{
    public partial class LLLAModule
    {
        /// <summary>Draws the Today tab from <paramref name="model"/>; a saved read is hours or days old, so the tab (dailies, weeklies, ticks) waits for the live one.</summary>
        private void ShowToday(TrackerModel model)
        {
            if (model.Saved) ShowTodayNote(TodayWaitText);
            else _today.Show(model, Today.Rows(model));
        }

        /// <summary>The same for every tracked set at once.</summary>
        private void ShowTodayAll(TrackerModel model)
        {
            if (model.Saved) ShowTodayNote(TodayWaitText);
            else _today.ShowAll(model);
        }

        /// <summary>Shows or hides the Pieces tab in the menu; the Materials tab opens when the hidden one was showing.</summary>
        private void ShowPiecesTab(bool on) => ShowMenuTab(PiecesTab, on, MaterialsTab);

        /// <summary>
        /// Shows in the menu the tabs that have something for the shown sets (<see cref="TabContent"/>: the picked one, or all with
        /// "Unify all tracked legendary tabs") and draws Map Gifts for them. Today opens when the hidden tab was showing.
        /// </summary>
        private void ShowTabs(TrackerModel model)
        {
            var sets = TabContent.Listed(model, _setPick.Key, UnifyAll);
            ShowMenuTab(TimegateTab, TabContent.Timegates(sets), TodayTab);
            ShowMenuTab(RequirementsTab, TabContent.Requirements(sets), TodayTab);
            ShowMenuTab(MaterialsTab, TabContent.Materials(sets), TodayTab);
            ShowMenuTab(CraftTab, TabContent.Craft(sets), TodayTab);
            ShowPiecesTab(TabContent.Pieces(sets));
            // the Map gifts tab counts the gifts of every listed set that has map gifts, also when the first set has none
            var gifts = TabContent.MapGifts(sets);
            ShowMenuTab(MapGiftsTab, gifts.Count > 0, TodayTab);
            if (gifts.Count > 0) _mapGifts.Show(gifts);
            ShowPickedLook();
        }

        /// <summary>Shows or hides tab <paramref name="tab"/> in the menu; tab <paramref name="instead"/> (Today when that one is hidden) opens when the hidden one was showing.</summary>
        private void ShowMenuTab(int tab, bool on, int instead)
        {
            if (_menuItems[tab].Visible == on) return;
            _menuItems[tab].Visible = on;
            _menuItems[tab].Parent?.RecalculateLayout();
            if (on || _tab != tab) return;
            if (!_menuItems[instead].Visible) instead = TodayTab;
            SelectTab(instead);
            _menuItems[instead].Select();
        }

        /// <summary>Hides the account tabs behind one message (no API access, loading, ...); Guides stays as it is.</summary>
        private void ShowMessage(string text)
        {
            ShowNotes(text);
            _menuItems[TodayTab].Text = TabNames[TodayTab];
            _menuItems[TodayTab].TextColor = Theme.Text;
        }

        /// <summary>Puts <paramref name="text"/> in place of every account tab's body.</summary>
        private void ShowNotes(string text)
        {
            for (var i = 0; i < AccountTabs; i++)
            {
                _bodies[i].Visible = false;
                _notes[i].Text = text;
                _notes[i].Visible = true;
            }
            _todayNote = text;
            _notes[TodayTab].Text = ApiHealth.WithWarnings(_todayNote, _todayWarnings);
        }

        // The Today tab's note without the API problems, and those: its rows, which show them, are hidden while the note is.
        private string _todayNote = "";
        private IList<string> _todayWarnings;

        /// <summary>Takes the API problems of the Today tab, so its note names them too.</summary>
        private void SetTodayNoteWarnings(IList<string> warnings)
        {
            _todayWarnings = warnings;
            if (_notes[TodayTab].Visible) _notes[TodayTab].Text = ApiHealth.WithWarnings(_todayNote, warnings);
        }

        private static string TodayWaitText => ApiHealth.ReadingText + "\n" + Loc.T("main.todayWait");

        /// <summary>The Today tab shows <paramref name="text"/> instead of its rows (the other tabs keep theirs).</summary>
        private void ShowTodayNote(string text)
        {
            _bodies[TodayTab].Visible = false;
            _todayNote = text;
            _notes[TodayTab].Text = ApiHealth.WithWarnings(text, _todayWarnings);
            _notes[TodayTab].Visible = true;
        }

        /// <summary>Puts a finished model on every tab (UI thread).</summary>
        private void ShowModel(TrackerModel model)
        {
            model.ShowSuffused = _suffused.Value && model.Req?.Set.HasVariantSkins == true;
            if (model.Req != null)
            {
                model.Omitted.Clear();
                model.Omitted.UnionWith(OmittedFor(model.Req));
            }
            // With the Pieces tab hidden its ticks cannot be seen or changed, so they do not count.
            model.PiecesHidden = model.Req != null && OmitList.HidesPieces(model.Req, model.Omitted, model.More.Count > 0);
            model.FirstPiece = model.PiecesHidden ? null : _firstPiece.Value;
            model.SinglePiece = _singlePiece.Value && !model.PiecesHidden && (model.Req == null || OmitList.OffersSingle(model.Req.Set, _multiSet.Value));
            Tracker.Focus(model, model.SinglePiece ? _onlyPiece.Value : null);
            foreach (var m in model.More)
            {
                m.Omitted.Clear();
                m.Omitted.UnionWith(OmittedFor(m.Req));
                Tracker.Focus(m, null);
                m.ShowSuffused = _suffused.Value && m.Req.Set.HasVariantSkins;
            }
            var pickFirst = model.PiecesHidden && model.Req.Pieces.All(p => model.Omitted.Contains(p.Slot));
            // Not unified, a set picked among several is shown like a single one: without its Pieces tab, Materials shows the picked item on top.
            if (!(UnifyAll && model.More.Count > 0))
                foreach (var m in model.All) m.PiecesHidden = OmitList.HidesPieces(m.Req, m.Omitted, false);
            else
                foreach (var m in model.More) m.PiecesHidden = false;
            for (var i = 0; i < AccountTabs; i++)
            {
                _notes[i].Visible = false;
                _bodies[i].Visible = true;
            }
            SetTags.Track(model.All);
            foreach (var swap in _swaps.Values) swap.Show(model);
            ShowTabs(model);
            if (pickFirst) ShowNotes(Loc.T("main.pickFirst"));
            _tasks = Today.Merged(model);
            _options?.Show(model);
            _modelFacts = model.Saved ? null : Tips.Facts(model);
            // the notices of every tracked set (Obsidian's own come from its tips.json), read again only when the tracked sets change
            var tipSets = string.Join(",", model.All.Select(m => m.Req.Set.Id).Distinct());
            if (tipSets != _tipSets)
            {
                _tipSets = tipSets;
                _tips = SetData.LoadTips(model.All.Select(m => m.Req.Set.Id));
            }
            if (!model.Saved) SeeConvergences(model);
            Announcements(model);
            FillStrip();
        }
    }
}
