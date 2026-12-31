// Keeps the scroll position of a list that is rebuilt while the player reads it.
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Blish_HUD.Controls;

namespace LLLA.UI
{
    /// <summary>
    /// Puts a CanScroll panel back to an offset after its content was rebuilt. The new content has no height until it lays out, and
    /// every later height change sends the scrollbar to the top, so <see cref="Update"/> scrolls a few frames later and holds the
    /// place for half a second (only from the top, so a wheel scroll by the player is left alone).
    /// </summary>
    internal sealed class ScrollHold
    {
        private const int SettleFrames = 3, HoldFrames = 30;

        // The holds of the lists emptied by Clear, one per panel, and those still putting a position back.
        private static readonly ConditionalWeakTable<Container, ScrollHold> Of = new ConditionalWeakTable<Container, ScrollHold>();
        private static readonly List<ScrollHold> Active = new List<ScrollHold>();

        private readonly Container _panel;
        private int _offset, _settle, _hold;

        // Set while a tab is drawn for another set than before: its lists start at the top.
        private static int _fromTop;

        /// <summary>Until disposed, <see cref="Clear"/> works as <see cref="Top"/>: for a tab drawn for another set (the place in the old list means nothing there).</summary>
        public static System.IDisposable FromTop()
        {
            _fromTop++;
            return new SetSwap.Undo(() => _fromTop--);
        }

        /// <summary>True inside <see cref="FromTop"/>: a list that keeps its own place (Today) starts at the top too.</summary>
        public static bool StartsAtTop => _fromTop > 0;

        /// <summary>Empties <paramref name="panel"/> for a rebuild; its scroll position comes back once the new content has laid out.</summary>
        public static void Clear(Container panel)
        {
            if (_fromTop > 0) { Top(panel); return; }
            var offset = At(panel);
            panel.ClearChildren();
            Restore(panel, offset);
        }

        /// <summary>Empties <paramref name="panel"/> for new content that starts at the top: a place still being put back is dropped.</summary>
        public static void Top(Container panel)
        {
            if (Of.TryGetValue(panel, out var hold)) hold.Keep(0);
            panel.ClearChildren();
            Ui.ScrollTo(panel, 0);
        }

        /// <summary>The scroll offset of <paramref name="panel"/>, or the one still being put back; 0 for no panel.</summary>
        public static int At(Container panel) => panel == null ? 0 : Of.GetValue(panel, p => new ScrollHold(p)).Offset;

        /// <summary>Puts <paramref name="panel"/> at <paramref name="offset"/> once its new content has laid out; also for a list rebuilt as a new panel.</summary>
        public static void Restore(Container panel, int offset)
        {
            var hold = Of.GetValue(panel, p => new ScrollHold(p));
            hold.Keep(offset);
            lock (Active)
                if (offset > 0 && !Active.Contains(hold)) Active.Add(hold);
        }

        /// <summary>Called every frame by the module: moves on every list emptied by <see cref="Clear"/> that is still putting its place back.</summary>
        public static void UpdateAll()
        {
            lock (Active)
                for (var i = Active.Count - 1; i >= 0; i--)
                {
                    Active[i].Update();
                    if (Active[i]._settle == 0 && Active[i]._hold == 0) Active.RemoveAt(i);
                }
        }

        /// <summary>Drops the pending holds (module unload).</summary>
        public static void Release()
        {
            lock (Active) Active.Clear();
        }

        /// <summary>Holds nothing until <see cref="Keep"/>.</summary>
        public ScrollHold(Container panel) => _panel = panel;

        /// <summary>The panel's scroll offset, or the one still being put back.</summary>
        public int Offset => _settle > 0 || (_hold > 0 && _panel.VerticalScrollOffset == 0) ? _offset : _panel.VerticalScrollOffset;

        /// <summary>Puts the panel back to <paramref name="offset"/> once its new content has laid out; 0 leaves it at the top.</summary>
        public void Keep(int offset)
        {
            _offset = offset;
            _settle = offset > 0 ? SettleFrames : 0;
            _hold = 0;
        }

        /// <summary>Called every frame by the module; waits while the panel is hidden, because hidden content does not lay out.</summary>
        public void Update()
        {
            if ((_settle == 0 && _hold == 0) || !Shown()) return;
            if (_settle > 0)
            {
                if (--_settle > 0) return;
                _hold = HoldFrames;
                Ui.ScrollTo(_panel, _offset);
                return;
            }
            _hold--;
            if (_panel.VerticalScrollOffset == 0) Ui.ScrollTo(_panel, _offset);
        }

        private bool Shown()
        {
            for (Control c = _panel; c != null; c = c.Parent)
                if (!c.Visible) return false;
            return true;
        }
    }
}
