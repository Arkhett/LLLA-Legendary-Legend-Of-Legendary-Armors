// Views over the TrackerModel: timegate plan, unlocks, map gifts and the overview.
// Pure computations; the tabs only draw their results.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Rows for the Timegate Plan, Requirements, Pieces and Map Gifts tabs, plus an overall summary.</summary>
    public static partial class Views
    {
        // ------------------------------------------------------------ timegates ----
        /// <summary>
        /// The Timegate Plan. The pace of a material comes from the oldest refresh at most 14 days old and not before the last
        /// "Reset timegate progress" (<see cref="TrackerState.TimegateSince"/>); it is unknown when that refresh is under 0.8 days old.
        /// Only refreshes with the same sets before this one count (<see cref="HistoryEntry.After"/>). A later set waits for the sets before it (<see cref="AfterAhead"/>).
        /// </summary>
        public static TimegatePlan Timegates(TrackerModel M) => PlanOf(M.Ahead.Count == 0 ? TimegateRows(M) : AfterAhead(M), M, M.State?.TimegateSince ?? 0);

        /// <summary>
        /// The timegate rows of a later set in the list: it gets only what the sets before it (<see cref="TrackerModel.Ahead"/>) leave, so an open row
        /// also waits for their need of the same material (joined by kind and id, as in <see cref="Unified"/>), at the highest pace any of them measures:
        /// each sees the whole gain at most, and a later set can see none while the ones before it take it all. The row keeps its own measured pace.
        /// </summary>
        internal static List<TimegateRow> AfterAhead(TrackerModel M)
        {
            var ahead = M.Ahead.Select(A => (A, Rows: TimegateRows(A))).ToList();
            return TimegateRows(M).Select(r =>
            {
                if (r.Mat.Left <= 0) return r;
                var id = Unified.IdOf(r.Mat.Def);
                var before = ahead.Sum(x => x.A.Mats.Where(m => Unified.IdOf(m.Def) == id && x.A.Shows(m.Key)).Sum(m => Math.Max(0, m.Left)));
                if (before == 0) return r;
                var rate = ahead.SelectMany(x => x.Rows).Where(t => Unified.IdOf(t.Mat.Def) == id).Select(t => t.Rate).Concat(new[] { r.Rate }).Max();
                var row = TimegateRow(r.Gate, r.Mat, rate, r.Last, before);
                row.Rate = r.Rate;   // the pace shown stays this set's own; only the days use theirs
                return row;
            }).ToList();
        }

        /// <summary>The timegate rows of one set in data order (see <see cref="Timegates"/>).</summary>
        internal static List<TimegateRow> TimegateRows(TrackerModel M)
        {
            var nowMs = Time.ToUnixMs(M.NowUtc);
            var since = M.State?.TimegateSince ?? 0;
            double? Measured(string key)
            {
                var cur = M.ByKey[key].Got;
                foreach (var h in M.State.History)
                {
                    var age = (nowMs - h.T) / 86400000.0;
                    if (age > 14 || h.T < since || (h.After != null && h.After != M.After)) continue;   // another place in the list counts other amounts
                    if (age < 0.8 || !h.V.ContainsKey(key)) break;
                    return (cur + Core.History.Spent(M, Core.History.CraftedOf(M.State, h, M.Req.Row), M.Crafted).Get(key) - h.V[key]) / age;   // spent on a crafted piece is no loss
                }
                return Shared(key);
            }
            // No own history old enough (a set tracked lately): the plain account counts all sets share. A drop (a gift made) measures nothing.
            double? Shared(string key)
            {
                if (!M.Raw.TryGetValue(key, out var now)) return null;
                var def = M.ByKey[key].Def;
                foreach (var a in M.State.Shared.Amounts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value))
                {
                    var age = (nowMs - a.T) / 86400000.0;
                    if (age > 14 || a.T < since || !SharedState.TryAmount(a, def, out var then)) continue;
                    if (age < 0.8) return null;
                    var pace = (now - then) / age;
                    return pace < 0 ? (double?)null : pace;
                }
                return null;
            }
            var rows = new List<TimegateRow>();
            foreach (var tg in M.Req.Timegates)
            {
                var m = M.ByKey.Get(tg.Key);
                if (m == null || !M.Shows(tg.Key)) continue;
                rows.Add(TimegateRow(tg, m, Measured(tg.Key), M.State?.TimegateLast?.Contains(tg.Key) == true));
            }
            return rows;
        }

        /// <summary>The row of one timegate at a measured pace (null = unknown): days left and urgency; <paramref name="before"/> is what the sets before it still need of the material.</summary>
        internal static TimegateRow TimegateRow(Timegate tg, MaterialRow m, double? rate, bool last, long before = 0)
        {
            var left = m.Left + before;
            var x = new TimegateRow
            {
                Gate = tg, Mat = m, Rate = rate, Last = last,
                DaysYou = rate > 0 && m.Left > 0 ? left / rate : null,
                DaysMax = m.Left <= 0 ? null : tg.PerDay is double pd && pd != 0 ? (BothDays(tg, left) ?? left / pd) : WeeklyDays(tg, left),
            };
            var d = x.DaysYou ?? x.DaysMax;
            x.Urgency = m.Left <= 0 ? Urgency.Done : ((d > 60) || (rate.HasValue && rate <= 0) ? Urgency.Red : (d > 20 ? Urgency.Yellow : (d.HasValue ? Urgency.Green : Urgency.None)));
            return x;
        }

        /// <summary>
        /// The fewest whole days a daily cap and a separate weekly cap on the whole need leave together (say 85 a day from daily
        /// vendors and 189 a week from weekly ones); each is its own limit at its own reset, the weekly one ready on the first day of
        /// each week. Null unless both are set without <see cref="Timegate.WeeklyPart"/>, or with nothing left.
        /// </summary>
        internal static double? BothDays(Timegate tg, long left)
        {
            if (!(tg.PerDay is double pd && pd > 0 && tg.PerWeek is double pw && pw > 0) || tg.WeeklyPart.HasValue || left <= 0) return null;
            var weeks = Math.Floor(left / (7 * pd + pw));
            var rest = left - weeks * (7 * pd + pw);
            return rest <= 0 ? weeks * 7 : weeks * 7 + Math.Max(1, Math.Ceiling((rest - pw) / pd));
        }

        /// <summary>
        /// The fewest days a weekly vendor cap leaves (<see cref="Timegate.PerWeek"/>): whole weeks for what is left of its part; null without a cap or with nothing left.
        /// Trading post buys can beat it, so a measured pace still wins over it.
        /// </summary>
        internal static double? WeeklyDays(Timegate tg, long left) =>
            tg.PerWeek is double pw && pw > 0 && left > 0 ? Math.Ceiling(Math.Min(left, tg.WeeklyPart ?? left) / pw) * 7 : (double?)null;

        /// <summary>Orders <paramref name="rows"/> and adds the headline and the finish; <paramref name="since"/> is the last "Reset timegate progress" (Unix ms, 0 = never).</summary>
        internal static TimegatePlan PlanOf(List<TimegateRow> rows, TrackerModel M, long since)
        {
            var nowMs = Time.ToUnixMs(M.NowUtc);
            var plan = new TimegatePlan();
            plan.Rows = rows.OrderBy(r => r.Last ? 1 : 0).ThenBy(r => r.Mat.Left <= 0 ? 1 : 0).ThenByDescending(r => r.SortDays).ToList();
            var open = plan.Rows.Where(r => r.Mat.Left > 0).ToList();
            plan.FinishDays = open.Max(r => r.DaysYou ?? r.DaysMax);
            plan.Bottleneck = open.FirstOrDefault();
            if ((plan.Bottleneck?.DaysYou ?? plan.Bottleneck?.DaysMax) is double dd)
            {
                plan.BottleneckText = Loc.F("views.bottleneck", plan.Bottleneck.Mat.Name, Text.JsRound(dd), Time.Local(M.NowUtc.AddMilliseconds(dd * 86400000), M.Tz, "dd MMM yyyy"));
            }
            else
            {
                plan.Bottleneck = null;
                plan.BottleneckText = rows.Count == 0 ? Loc.T("views.noGates") : open.Count == 0 ? Loc.T("views.gatesDone") : since > 0 && nowMs - since < 86400000
                    ? Loc.T("views.reset")
                    : Loc.T("views.noHistory");
            }
            return plan;
        }

        /// <summary>Disciplines that can craft the Cube when a set takes any of them (unlock check "craft_any").</summary>
        private static readonly string[] CubeDisciplines = { "Armorsmith", "Artificer", "Huntsman", "Leatherworker", "Tailor", "Weaponsmith" };

        /// <summary>
        /// The discipline the set's crafting unlock counts and its best rating: the weight's discipline (Req.Discipline),
        /// or the highest of the six Cube disciplines when the set's unlock check is "craft_any".
        /// </summary>
        public static (string Discipline, int Rating) Craft(TrackerModel M)
        {
            if (!M.Req.RequiredUnlocks.Any(u => u.Check == "craft_any"))
                return (M.Req.Discipline, M.Acc.Crafting.Get(M.Req.Discipline));
            var best = CubeDisciplines.OrderByDescending(d => M.Acc.Crafting.Get(d)).First();
            return (best, M.Acc.Crafting.Get(best));
        }

        // -------------------------------------------------------------- unlocks ----
        /// <summary>The required unlocks of the tracked pieces with their status; collection checks are left out.</summary>
        public static List<UnlockRow> Unlocks(TrackerModel M)
        {
            var achByName = new Dictionary<string, AchRow>();
            foreach (var a in M.Ach) achByName[Text.Lower(a.Name)] = a;
            (bool?, string) Chk(string kind)
            {
                if (kind == "story")
                {
                    var e = achByName.Get("the eleventh hour");
                    var done = e != null && e.Done;
                    return (done, done ? Loc.T("views.story.done") : Loc.T("views.story.not"));
                }
                if (kind.StartsWith("aw:", StringComparison.Ordinal))
                    return (M.AstralWardTrained >= int.Parse(kind.Substring(3)), Loc.F("views.astral", M.AstralWardTrained));
                if (kind == "hoo:5") return (M.HeartOfObscureTrained >= 5, Loc.F("views.hoo", M.HeartOfObscureTrained));
                if (kind == "craft" || kind == "craft_any") { var (d, t) = Craft(M); return (t >= 500, Words.Craft(d) + " " + t); }
                if (kind.StartsWith("craft:", StringComparison.Ordinal)) // "craft:400:Artificer|Huntsman": any of them at that rating
                {
                    var c = kind.Split(':');
                    var top = c[2].Split('|').OrderByDescending(x => M.Acc.Crafting.Get(x)).First();
                    return (M.Acc.Crafting.Get(top) >= int.Parse(c[1]), Words.Craft(top) + " " + M.Acc.Crafting.Get(top));
                }
                if (kind == "illuminating")
                {
                    var parts = new[] { "skywatch archipelago", "amnytas", "inner nayos" }.Select(n =>
                    {
                        var x = M.GiftAch.Get("illuminating " + n);
                        return (n, ok: x != null && (x.Done || x.Repeated != 0));
                    }).ToList();
                    return (parts.All(p => p.ok), string.Join(", ", parts.Select(p => Loc.Data(p.n) + " " + (p.ok ? Loc.T("views.done") : Loc.T("views.no")))));
                }
                if (kind == "ingifts")
                {
                    var a1 = M.GiftAch.Get("#7800");
                    AchRow a2 = null;
                    foreach (var kv in M.GiftAch) if (kv.Key.Contains("realm of dreams") && kv.Key.Contains("mastery")) a2 = kv.Value;
                    return (a1 != null && a1.Done && a2 != null && a2.Done,
                        Loc.F("views.ingifts", a1 != null ? a1.Progress : "?", a2 != null ? a2.Progress : "?"));
                }
                return (null, Loc.T("views.check"));
            }
            var tracked = new HashSet<string>(M.Req.Pieces.Where(p => M.Tracks(p) && !M.Crafted.Contains(p.Slot)).SelectMany(p => new[] { p.Slot, p.Group }).Where(s => s != null));
            return M.Req.RequiredUnlocks.Where(u => u.Check != "collections" && (u.Pieces == null || u.Pieces.Any(tracked.Contains))).Select(u =>
            {
                var (done, details) = Chk(u.Check);
                return new UnlockRow { Def = u, Done = done, Details = details };
            }).ToList();
        }

        // ------------------------------------------------------------ map gifts ----
        /// <summary>One row per map gift: progress, vendor state, spare currency and the status of each method.</summary>
        public static List<MapGiftRow> MapGifts(TrackerModel M) => MapGifts(new[] { M });

        /// <summary>
        /// <see cref="MapGifts(TrackerModel)"/> for the tracked sets with map gifts, in list order: a gift's have / need adds up over the sets
        /// that need it (<see cref="Unified.Sum"/>), and spare currency is what the last of them leaves, as each is built from what the ones before it leave.
        /// </summary>
        public static List<MapGiftRow> MapGifts(IList<TrackerModel> models)
        {
            var M = models[0];
            List<MaterialRow> Parts(string key) => models.Where(x => x.ByKey.ContainsKey(key)).Select(x => x.ByKey[key]).ToList();
            var ga = M.GiftAch;
            var wayfinder = M.AstralWardTrained >= 6;
            AchRow ByMethod(MapGiftMethod x) => ga.Get("#" + (x.AchId.HasValue ? x.AchId.ToString() : "undefined")) ?? ga.Get(Text.Lower(x.AchName));
            var output = new List<MapGiftRow>();
            foreach (var q in M.Req.MapGifts.Where(q => models.Any(x => x.ByKey.ContainsKey(q.Key) && x.Shows(q.Key))))
            {
                var m = Unified.Sum(models.Where(x => x.ByKey.ContainsKey(q.Key) && x.Shows(q.Key)).Select(x => x.ByKey[q.Key]).ToList());
                var lant = q.Methods.FirstOrDefault(x => !string.IsNullOrEmpty(x.Ach));
                var la = lant != null ? ga.Get(Text.Lower(lant.Ach)) : null;
                var illum = la != null && (la.Done || la.Repeated != 0);
                var ci = Parts(q.CurrencyItem).Last();
                var spareI = Math.Max(0, ci.Have - ci.SetNeed);   // spare beyond the whole set, also with "farm only this piece"
                var wl = Parts(q.CurrencyWallet).Last();
                var spareW = Math.Max(0, wl.Have - wl.SetNeed);   // the Gift of Persistence share; 0 once it is held or not needed
                var vend = q.Methods.First(x => x.Vendor);
                var aff = (int)Math.Floor((spareI + Math.Floor(spareW / 250.0)) / (vend.Price ?? 1));
                var oneTimeDone = q.Methods.Where(x => x.AchId.HasValue || !string.IsNullOrEmpty(x.AchName)).All(x => { var a = ByMethod(x); return a != null && a.Done; });
                var row = new MapGiftRow { Def = q, Mat = m, Affordable = aff };
                row.Next = m.Left <= 0 ? Loc.F("views.gift.done", m.Full) : (!oneTimeDone ? Loc.T("views.gift.oneTime") :
                    (!illum ? Loc.T("views.gift.once") :
                    (wayfinder && aff >= 1 ? Loc.F("views.gift.buy", Math.Min(aff, m.Left)) : Loc.T("views.gift.repeat"))));
                var missing = new List<string>();
                if (!illum) missing.Add(Loc.T("views.gift.illum"));
                if (!wayfinder) missing.Add(Loc.T("views.gift.wayfinder"));
                row.Lanterns = la != null
                    ? Loc.F("views.lanterns", la.Done ? la.Max : la.Current, la.Max, la.Repeated + (la.Done && la.Repeated == 0 ? 1 : 0))
                    : Loc.T("views.lanterns.none");
                row.VendorOpen = missing.Count == 0;
                row.Vendor = missing.Count > 0 ? Loc.F("views.gift.vendorNo", string.Join(" + ", missing)) : Loc.T("views.gift.vendorYes");
                row.Spare = aff == 1 ? Loc.F("views.gift.spare.one", spareI, ci.Name, spareW, wl.Name, aff) : Loc.F("views.gift.spare", spareI, ci.Name, spareW, wl.Name, aff);

                foreach (var x in q.Methods)
                {
                    string st;
                    var ok = false;
                    if (!string.IsNullOrEmpty(x.Ach))
                    {
                        var l = ga.Get(Text.Lower(x.Ach));
                        st = l != null ? Loc.F("views.lit", l.Current, l.Max, l.Repeated) : Loc.T("views.lit.none");
                    }
                    else if (x.AchId.HasValue || !string.IsNullOrEmpty(x.AchName))
                    {
                        var a = ByMethod(x);
                        ok = a != null && a.Done;
                        st = a != null ? (a.Done ? Loc.T("views.gift.received") : Loc.F("views.progress", a.Progress)) : Loc.T("views.check");
                    }
                    else if (x.Vendor)
                    {
                        var miss = new List<string>();
                        if (!illum) miss.Add(Loc.T("views.miss.illum"));
                        if (!wayfinder) miss.Add(Loc.T("views.miss.wayfinder"));
                        ok = miss.Count == 0;
                        st = miss.Count > 0 ? Loc.F("views.locked", string.Join(", ", miss)) : Loc.T("views.unlocked");
                    }
                    else st = Loc.T("views.checkChar");
                    row.Methods.Add(new MapGiftMethodRow { Def = x, Status = st, Ok = ok });
                }
                output.Add(row);
            }
            return output;
        }

        // ------------------------------------------------------------- overview ----
        /// <summary>The overview numbers: crafted pieces, materials share, gold needed and still-open tasks.</summary>
        public static Overview Overview(TrackerModel M)
        {
            var counted = M.Mats.Where(m => !m.Def.InfoOnly).ToList();
            MasteryTotal soto = null;
            foreach (var t in M.Acc.MasteryTotals) if (Text.Lower(t.Region).Contains("obscure") || t.Region == "Sky") soto = t;
            var craft = Craft(M).Rating;
            var o = new Overview
            {
                Crafted = M.Crafted.Count,
                MaterialsPct = counted.Sum(m => m.Pct) / Math.Max(1, counted.Count),
                GoldNeeded = M.Mats.Sum(m => m.GoldLeft),
                WalletGold = Text.Gold(M.Acc.Wallet.Get(1)),
                SotoUnspent = soto != null ? soto.Earned - soto.Spent : (int?)null,
                CraftLevel = craft,
                QuickWins = M.NothingToCraft ? new List<AchRow>() : M.Ach.Where(a => !a.Done).Take(5).ToList()
            };
            return o;
        }
    }
}
