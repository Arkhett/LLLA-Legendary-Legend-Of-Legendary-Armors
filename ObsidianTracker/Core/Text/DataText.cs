// Puts the set data and the tips into the language in use, right after they are read (Data/strings/<lang>-data.json).
using System;
using System.Collections.Generic;

namespace LLLA.Core
{
    /// <summary>
    /// Translates the texts of req.json, set.json and tips.json that are only shown. Texts the code also compares or searches for
    /// (<see cref="Compared(Req)"/>) stay English in the data and are translated where they are drawn, by <see cref="Names.Of"/>,
    /// <see cref="Words.Where"/> or <see cref="Loc.Data"/>.
    /// </summary>
    public static class DataText
    {
        /// <summary>Translates the shown texts of <paramref name="r"/> in place.</summary>
        public static Req Translate(Req r) { Shown(r, Loc.Data); return r; }

        /// <summary>Translates the shown texts of the set's variant skins in place.</summary>
        public static SetDef Translate(SetDef d) { Shown(d, Loc.Data); return d; }

        /// <summary>Translates the tip texts in place.</summary>
        public static List<Tip> Translate(List<Tip> tips)
        {
            foreach (var t in tips) t.Text = Loc.Data(t.Text);
            return tips;
        }

        /// <summary>Replaces every shown text of <paramref name="r"/> with what <paramref name="f"/> gives for it.</summary>
        public static void Shown(Req r, Func<string, string> f)
        {
            foreach (var m in r.Materials) { m.UsedFor = f(m.UsedFor); m.How = f(m.How); }
            foreach (var t in r.Today)
            {
                t.Task = f(t.Task); t.Get = f(t.Get); t.Reward = f(t.Reward); t.Where = f(t.Where); t.How = f(t.How);
                t.Takes = f(t.Takes); t.TimeNote = f(t.TimeNote); t.NeedAll = f(t.NeedAll);
                t.WpName = f(t.WpName); t.Wp2Name = f(t.Wp2Name); t.Wp3Name = f(t.Wp3Name);
                foreach (var s in t.Schedule ?? new List<ScheduleEntry>()) s.Name = f(s.Name);
            }
            foreach (var t in r.Timegates) { t.Gate = f(t.Gate); t.Extra = f(t.Extra); t.Competes = f(t.Competes); }
            foreach (var a in r.ArcanumSlots.Values) { a.Boss = f(a.Boss); a.Where = f(a.Where); }
            foreach (var c in r.Collections) c.Where = f(c.Where);
            foreach (var s in r.DailySteps) { s.Name = f(s.Name); s.How = f(s.How); s.Where = f(s.Where); s.WpName = f(s.WpName); }
            foreach (var g in r.MapGifts)
            {
                g.Map = f(g.Map); g.WpName = f(g.WpName); g.Wp2Name = f(g.Wp2Name);
                foreach (var x in g.Methods) { x.Name = f(x.Name); x.Cost = f(x.Cost); x.Repeat = f(x.Repeat); x.Rec = f(x.Rec); x.How = f(x.How); }
            }
        }

        /// <summary>Replaces every shown text of the set's variant skins with what <paramref name="f"/> gives for it.</summary>
        public static void Shown(SetDef d, Func<string, string> f)
        {
            foreach (var v in d.Variants) { v.Name = f(v.Name); v.How = f(v.How); v.ExtraLabel = f(v.ExtraLabel); }
        }

        /// <summary>The shown texts of <paramref name="r"/> that stay English in the data, item names by id left out.</summary>
        public static IEnumerable<string> Compared(Req r)
        {
            foreach (var u in r.RequiredUnlocks) yield return u.What;
            foreach (var p in r.Pieces) { yield return p.Where; yield return p.Note; }
            foreach (var p in r.UnlockCommon) { yield return p.Gift; yield return p.Via; }
            foreach (var a in r.ArcanumSlots.Values)
                foreach (var p in a.Parts) { yield return p.Gift; yield return p.Via; }
            foreach (var t in Compared(r.Forge)) yield return t;
        }

        private static IEnumerable<string> Compared(IEnumerable<ForgeNode> nodes)
        {
            foreach (var n in nodes)
            {
                yield return n.Where;
                yield return n.Note;
                if (n.ItemId == 0) yield return n.Name;
                foreach (var t in Compared(n.Parts)) yield return t;
            }
        }
    }
}
