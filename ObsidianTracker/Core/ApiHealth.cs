// Turns what the last update saw into plain-language API warnings.
// Shown on the Settings tab and, for sets with the "api_today" feature, on the Today tab.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// API problems in plain words, shown in red at the top of the Settings tab (all of them) and, on sets with the
    /// "api_today" feature (PvP and WvW sets), at the top of the Today tab. Built from what the last update saw.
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
            /// <summary>How the last update failed; None when it did not.</summary>
            public Fail LastFail;
        }

        /// <summary>Warning text for a key the API refused.</summary>
        public static string KeyRejectedText => Loc.T("api.rejected");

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
            if (f.ReadsPvp && !f.NoKey && f.Missing.Count == 0 && f.LastFail == Fail.None)
            {
                if (!f.PvpAllowed)
                    list.Add(Loc.T("api.pvp.perm"));
                else if (f.PvpFailed)
                    list.Add(Loc.T("api.pvp.failed"));
            }
            return list;
        }

        /// <summary>A key list for change checks: views redraw only when it changes.</summary>
        public static string Key(IEnumerable<string> warnings) => string.Join("\n", warnings ?? Enumerable.Empty<string>());
    }
}
