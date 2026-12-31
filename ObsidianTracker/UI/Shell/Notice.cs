// The only place that shows on-screen notices: every text is wrapped, split into pages and shown in turn.
using System;
using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Controls;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>On-screen notices that are never cut and wait for each other. Use this, not Blish HUD's ScreenNotification.</summary>
    internal static class Notice
    {
        private const int DefaultSeconds = 4;
        private static readonly NoticeQueue Queue = new NoticeQueue();

        /// <summary>Shows <paramref name="text"/> after the notices already waiting. A newer notice with the same <paramref name="key"/> replaces the waiting one.</summary>
        public static void Show(string text, int seconds = DefaultSeconds, string key = null) => Queue.Add(Pages(text), seconds, key);

        /// <summary>Shows the answer to a click at once.</summary>
        public static void ShowNow(string text)
        {
            var page = Queue.Now(Pages(text), DefaultSeconds, DateTime.UtcNow);
            if (page != null) Draw(page, DefaultSeconds);
        }

        /// <summary>Every frame: shows the next waiting page once the last one is gone.</summary>
        public static void Update()
        {
            if (Queue.Next(DateTime.UtcNow, out var text, out var seconds)) Draw(text, seconds);
        }

        /// <summary>Module unloaded: nothing more is shown.</summary>
        public static void Clear() => Queue.Clear();

        private static List<string> Pages(string text)
        {
            // The font ScreenNotification draws with.
            var font = GameService.Content.GetFont(ContentService.FontFace.Menomonia, ContentService.FontSize.Size36, ContentService.FontStyle.Regular);
            return NoticePages.Of(text, s => font.MeasureString(s).Width);
        }

        private static void Draw(string text, int seconds) =>
            ScreenNotification.ShowNotification(text, ScreenNotification.NotificationType.Info, null, seconds);
    }
}
