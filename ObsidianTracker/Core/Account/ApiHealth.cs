// Turns what the last update saw into plain-language API warnings.
// Shown on the Settings tab and, for sets with the "api_today" feature, on the Today tab.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// API problems in plain words, shown in red at the top of the Settings tab (all of them) and, on sets with the
    /// "api_today" feature, at the top of the Today tab. Built from what the last update saw.
    /// </summary>
    public static class ApiHealth
    {
        /// <summary>How the last update failed.</summary>
        public enum Fail
        {
            /// <summary>No failure.</summary>
            None,
            /// <summary>The API is busy.</summary>
            Busy,
            /// <summary>The API refused the key.</summary>
            KeyRejected,
            /// <summary>Any other failure.</summary>
            Other
        }

        /// <summary>What the last update saw: key and permissions, the PvP read, and how the read failed.</summary>
        public class Facts
        {
            /// <summary>True when Blish HUD has no API key for the account.</summary>
            public bool NoKey;
            /// <summary>Required permissions the key or the module lacks, by name (account, wallet, ...).</summary>
            public List<string> Missing = new List<string>();
            /// <summary>ReadsPvp: the set reads PvP standings. PvpAllowed: the optional pvp permission is granted. PvpFailed: the standings request failed.</summary>
            public bool ReadsPvp, PvpAllowed, PvpFailed;
            /// <summary>When the shown prices were read, if the last update kept older ones; else null.</summary>
            public DateTime? OldPricesUtc;
            /// <summary>How the last update failed; None when it did not.</summary>
            public Fail LastFail;
        }

        /// <summary>Warning text for a key the API refused.</summary>
        public static string KeyRejectedText => Loc.T("api.rejected");

        /// <summary>What the account tabs show until the first read of a set arrives: a please-wait row, then what to check if it never does.</summary>
        public static string ReadingText => Loc.T("refresh.reading") + "\n" + Loc.T("refresh.reading.key");

        /// <summary>How long after the module starts a missing key gives no warning: Blish HUD hands the key over a little later.</summary>
        public static readonly TimeSpan KeyGrace = TimeSpan.FromSeconds(60);

        /// <summary>True while a missing key can still be Blish HUD not having handed it over yet.</summary>
        public static bool KeyMayCome(Facts f, DateTime startedUtc, DateTime nowUtc) => f?.NoKey == true && nowUtc - startedUtc < KeyGrace;

        /// <summary>The warnings to show, one per problem; empty when there are none or <paramref name="f"/> is null.</summary>
        public static List<string> Warnings(Facts f)
        {
            var list = new List<string>();
            if (f == null) return list;
            if (f.NoKey)
                list.Add(Loc.T("api.noKey"));
            if (f.LastFail == Fail.KeyRejected) list.Add(KeyRejectedText);
            if (!f.NoKey && f.Missing.Count > 0)
                list.Add(Loc.F("api.missing", string.Join(", ", f.Missing)));
            if (f.LastFail == Fail.Busy) list.Add(Loc.T("api.busy"));
            if (f.LastFail == Fail.Other) list.Add(Loc.T("api.other"));
            if (f.OldPricesUtc is DateTime old && f.LastFail == Fail.None)
                list.Add(Loc.F("api.prices.old", Time.Local(old, TimeZoneInfo.Local, "yyyy-MM-dd HH:mm")));
            if (f.ReadsPvp && !f.NoKey && f.Missing.Count == 0 && f.LastFail == Fail.None)
            {
                if (!f.PvpAllowed)
                    list.Add(Loc.T("api.pvp.perm"));
                else if (f.PvpFailed)
                    list.Add(Loc.T("api.pvp.failed"));
            }
            return list;
        }

        /// <summary><paramref name="note"/> with the warnings it does not already say, each on a line of its own.</summary>
        public static string WithWarnings(string note, IEnumerable<string> warnings) =>
            string.Join("\n", new[] { note }.Concat((warnings ?? Enumerable.Empty<string>()).Where(w => !(note ?? "").Contains(w))));

        /// <summary>A key list for change checks: views redraw only when it changes.</summary>
        public static string Key(IEnumerable<string> warnings) => string.Join("\n", warnings ?? Enumerable.Empty<string>());
    }
}
