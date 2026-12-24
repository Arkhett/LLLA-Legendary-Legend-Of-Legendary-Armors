// Views over the TrackerModel: timegate plan, unlocks, pieces, map gifts and the overview.
// Pure computations; the tabs only draw their results.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Colour class of a timegate row.</summary>
    public enum Urgency
    {
        /// <summary>No estimate.</summary>
        None,
        /// <summary>Finished.</summary>
        Done,
        /// <summary>20 days or less.</summary>
        Green,
        /// <summary>Over 20 days.</summary>
        Yellow,
        /// <summary>Over 60 days, or no progress.</summary>
        Red
    }

    /// <summary>A time-gated or slow resource with the player's pace.</summary>
    public class TimegateRow
    {
        /// <summary>The timegate definition.</summary>
        public Timegate Gate;
        /// <summary>The material this row tracks.</summary>
        public MaterialRow Mat;
        /// <summary>Net gain per day from the refresh history; null while there is too little history.</summary>
        public double? Rate;
        /// <summary>Days left at the player's pace / at the hard daily cap.</summary>
        public double? DaysYou, DaysMax;
        /// <summary>Days used for ordering: at the player's pace, else at the daily cap, else 0.</summary>
        public double SortDays => DaysYou ?? DaysMax ?? 0;
        /// <summary>Colour class of the row.</summary>
        public Urgency Urgency;

        /// <summary>The pace as text.</summary>
        public string PaceText => Rate.HasValue ? Fmt1(Rate.Value) : (Mat.Left > 0 ? Loc.T("views.collecting") : "-");
        /// <summary>Days at the player's pace as text.</summary>
        public string DaysYouText => Mat.Left <= 0 ? Loc.T("views.done") : (DaysYou.HasValue ? Text.JsRound(DaysYou.Value).ToString() : (Rate.HasValue ? Loc.T("views.noProgress") : "-"));
        /// <summary>Days at the daily cap as text.</summary>
        public string DaysMaxText => DaysMax.HasValue ? Text.JsRound(DaysMax.Value).ToString() : "-";

        private static string Fmt1(double x) => (Text.JsRound(x * 10) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The timegate rows with the resource that decides the finish date.</summary>
    public class TimegatePlan
    {
        /// <summary>Slowest open resources first, finished ones last.</summary>
        public List<TimegateRow> Rows = new List<TimegateRow>();
        /// <summary>The open row with the most days left; null when there is no estimate.</summary>
        public TimegateRow Bottleneck;
        /// <summary>Days until the bottleneck is done; null when there is no estimate.</summary>
        public double? BottleneckDays;
        /// <summary>Sentence about the bottleneck and the finish date, or why there is no estimate.</summary>
        public string BottleneckText;
    }

    /// <summary>One required unlock with its status.</summary>
    public class UnlockRow
    {
        /// <summary>The requirement.</summary>
        public RequiredUnlock Def;
        /// <summary>True / false, or null when it cannot be read from the API.</summary>
        public bool? Done;
        /// <summary>Text describing what the check found.</summary>
        public string Details;
        /// <summary>Status as an upper-case label.</summary>
        public string StatusLabel => Done == true ? Loc.T("status.badge.done") : (Done == false ? Loc.T("status.badge.todo") : Loc.T("status.badge.check"));
    }

    /// <summary>The collection unlock of one piece.</summary>
    public class ArcanumRow
    {
        /// <summary>The armor piece.</summary>
        public Piece Piece;
        /// <summary>The slot data of the unlock.</summary>
        public ArcanumSlot Slot;
        /// <summary>True when the unlock is done.</summary>
        public bool Done;
        /// <summary>The progress text.</summary>
        public string Progress;
    }

    /// <summary>One material of a piece: the amount needed and held, and its gold value.</summary>
    public class PiecePart
    {
        /// <summary>Material key, the gift it goes into, display name, and the made part it passes through.</summary>
        public string Key, Gift, Name, Via;
        /// <summary>Amount the piece needs and amount of it assigned from the held stock.</summary>
        public long Need, Have;
        /// <summary>Share of the need held, 0 to 1.</summary>
        public double Pct;
        /// <summary>True when the trading post has a price for the item.</summary>
        public bool Tradable;
        /// <summary>Gold to buy the whole need and what is still missing; null when unpriced.</summary>
        public double? FullGold, LeftGold;
    }

    /// <summary>One line of the shopping list: a tradable material, how many to buy, the price of one (current price mode) and the gold for all.</summary>
    public class ShopRow
    {
        /// <summary>The material row.</summary>
        public MaterialRow Mat;
        /// <summary>Amount still to buy.</summary>
        public long Count;
        /// <summary>Price of one in copper; null when unpriced.</summary>
        public long? Unit;
        /// <summary>Gold to buy them all.</summary>
        public double Gold;
    }

    /// <summary>One piece with its parts and progress.</summary>
    public class PieceRow
    {
        /// <summary>The piece definition.</summary>
        public Piece Piece;
        /// <summary>True when the piece is already crafted (<see cref="TrackerModel.Crafted"/>).</summary>
        public bool Crafted;
        /// <summary>Ticked "Omit this piece": takes materials only after every other piece and counts nowhere.</summary>
        public bool Omitted;
        /// <summary>The materials the piece takes, in recipe order.</summary>
        public List<PiecePart> Parts = new List<PiecePart>();
        /// <summary>Average share of the parts held (0 to 1); gold to buy every part; gold still missing.</summary>
        public double Pct, FullGold, LeftGold;
        /// <summary>Parts not complete that the trading post does not sell.</summary>
        public int FarmLeft;
        /// <summary>Number of complete parts.</summary>
        public int PartsDone => Parts.Count(x => x.Pct >= 1);
        /// <summary>Status as a label.</summary>
        public string StatusLabel => Crafted ? Loc.T("views.crafted") : (Omitted ? Loc.T("views.omitted") : (Pct >= 1 ? Loc.T("views.ready") : Loc.T("views.inProgress")));
    }

    /// <summary>A way to obtain a map gift with its status text.</summary>
    public class MapGiftMethodRow
    {
        /// <summary>The method definition.</summary>
        public MapGiftMethod Def;
        /// <summary>The status text.</summary>
        public string Status;
        /// <summary>True when the gift was received this way, or the vendor is open.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool Ok;
    }

    /// <summary>One map gift with its progress, vendor state and methods.</summary>
    public class MapGiftRow
    {
        /// <summary>The map gift definition.</summary>
        public MapGift Def;
        /// <summary>The material of the gift.</summary>
        public MaterialRow Mat;
        /// <summary>Texts for the lantern progress, the vendor state, the spare currency and the next step.</summary>
        public string Lanterns, Vendor, Spare, Next;
        /// <summary>True when the vendor sells the gift to this account.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool VendorOpen;
        /// <summary>Gifts the spare currency can buy from the vendor.</summary>
        public int Affordable;
        /// <summary>The ways to obtain the gift.</summary>
        public List<MapGiftMethodRow> Methods = new List<MapGiftMethodRow>();
    }

    /// <summary>Summary numbers of the overview.</summary>
    public class Overview
    {
        /// <summary>Pieces already crafted.</summary>
        public int Crafted;
        /// <summary>Average share of the materials held (0 to 1); gold to buy what is left; gold in the wallet.</summary>
        public double MaterialsPct, GoldNeeded, WalletGold;
        /// <summary>Unspent mastery points of the region whose name contains "obscure" (or is "Sky"); null when none matches.</summary>
        public int? SotoUnspent;
        /// <summary>Best rating in the discipline that crafts the tracked weight (Req.Discipline).</summary>
        public int CraftLevel;
        /// <summary>Texts of the one-time tasks still open.</summary>
        public List<string> OneTimeOpen = new List<string>();
        /// <summary>The first open mastery achievements.</summary>
        public List<AchRow> QuickWins = new List<AchRow>();
    }

    /// <summary>Rows for the Timegate Plan, Pieces and Map Gifts tabs, plus an overall summary.</summary>
    public static class Views
    {
        // ------------------------------------------------------------ timegates ----
        /// <summary>
        /// The Timegate Plan. The pace of a material comes from the oldest refresh at most 14 days old and not before the last
        /// "Reset timegate progress" (<see cref="TrackerState.TimegateSince"/>); it is unknown when that refresh is under 0.8 days old.
        /// </summary>
        public static TimegatePlan Timegates(TrackerModel M)
        {
            var nowMs = Time.ToUnixMs(M.NowUtc);
            var since = M.State?.TimegateSince ?? 0;
            double? Measured(string key)
            {
                var cur = M.ByKey[key].Got;
                foreach (var h in M.State.History)
                {
                    var age = (nowMs - h.T) / 86400000.0;
                    if (age > 14 || h.T < since) continue;
                    if (age < 0.8 || !h.V.ContainsKey(key)) return null;
                    return (cur + Core.History.Spent(M, Core.History.CraftedOf(M.State, h, M.Req.Weight), M.Crafted).Get(key) - h.V[key]) / age;   // spent on a crafted piece is no loss
                }
                return null;
            }
            var rows = new List<TimegateRow>();
            foreach (var tg in M.Req.Timegates)
            {
                var m = M.ByKey.Get(tg.Key);
                if (m == null) continue;
                var rate = Measured(tg.Key);
                var x = new TimegateRow
                {
                    Gate = tg, Mat = m, Rate = rate,
                    DaysYou = rate > 0 && m.Left > 0 ? m.Left / rate : null,
                    DaysMax = tg.PerDay is double pd && pd != 0 && m.Left > 0 ? m.Left / pd : (double?)null,
                };
                var d = x.DaysYou ?? x.DaysMax;
                x.Urgency = m.Left <= 0 ? Urgency.Done : ((d > 60) || (rate.HasValue && rate <= 0) ? Urgency.Red : (d > 20 ? Urgency.Yellow : (d.HasValue ? Urgency.Green : Urgency.None)));
                rows.Add(x);
            }
            var plan = new TimegatePlan();
            foreach (var x in rows.Where(r => r.Mat.Left > 0))
                if (plan.Bottleneck == null || x.SortDays > plan.Bottleneck.SortDays) plan.Bottleneck = x;
            if (plan.Bottleneck != null && (plan.Bottleneck.DaysYou ?? plan.Bottleneck.DaysMax).HasValue)
            {
                var dd = (plan.Bottleneck.DaysYou ?? plan.Bottleneck.DaysMax).Value;
                plan.BottleneckDays = dd;
                plan.BottleneckText = Loc.F("views.bottleneck", plan.Bottleneck.Mat.Name, Text.JsRound(dd), Time.Local(M.NowUtc.AddMilliseconds(dd * 86400000), M.Tz, "dd MMM yyyy"));
            }
            else
            {
                plan.Bottleneck = null;
                plan.BottleneckText = since > 0 && nowMs - since < 86400000
                    ? Loc.T("views.reset")
                    : Loc.T("views.noHistory");
            }
            plan.Rows = rows.OrderBy(r => r.Mat.Left <= 0 ? 1 : 0).ThenByDescending(r => r.SortDays).ToList();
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
        /// <summary>The required unlocks with their status; collection checks are left out.</summary>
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
            return M.Req.RequiredUnlocks.Where(u => u.Check != "collections").Select(u =>
            {
                var (done, details) = Chk(u.Check);
                return new UnlockRow { Def = u, Done = done, Details = details };
            }).ToList();
        }

        /// <summary>
        /// One row per piece's Arcanum collection; with "farm only this piece" (<see cref="TrackerModel.OnlyPiece"/>) that piece's alone.
        /// Crafted and omitted pieces and pieces with no Arcanum slot (sets without Arcanum collections) get no row.
        /// </summary>
        public static List<ArcanumRow> Arcanum(TrackerModel M) => M.Req.Pieces
            .Where(p => (M.OnlyPiece == null || p.Slot == M.OnlyPiece) && !M.Crafted.Contains(p.Slot ?? "") && !M.Omitted.Contains(p.Slot ?? "") && M.Req.ArcanumSlots.ContainsKey(p.Slot ?? "")).Select(p =>
        {
            var s = M.Req.ArcanumSlots[p.Slot];
            var a = M.GiftAch.Get(Text.Lower(s.Collection));
            return new ArcanumRow { Piece = p, Slot = s, Done = a != null && a.Done, Progress = a != null ? a.Progress : Loc.T("views.notStarted") };
        }).ToList();

        // --------------------------------------------------------------- pieces ----
        /// <summary>
        /// Materials are assigned to pieces in craft order, with the "farm first" piece (<see cref="TrackerModel.FirstPiece"/>)
        /// moved to the front: it takes from the pool first, made gifts held included (<see cref="Tracker.PieceParts"/>). With "Farm a single piece" (<see cref="TrackerModel.SinglePiece"/>)
        /// the "farm only this piece" piece (<see cref="TrackerModel.OnlyPiece"/>) goes first instead. Omitted pieces take what is left
        /// after every other piece. Rows come back in craft order. A part a made gift held already holds keeps its full amount, the
        /// units inside the gift counted as held.
        /// </summary>
        public static List<PieceRow> Pieces(TrackerModel M)
        {
            var pool = M.Mats.ToDictionary(m => m.Key, m => m.Have);
            var gifts = Tracker.Held(M.Acc);
            var first = M.SinglePiece ? M.OnlyPiece : M.FirstPiece;
            return M.Req.Pieces.OrderBy(p => M.Omitted.Contains(p.Slot) ? 1 : 0).ThenBy(p => p.Slot == first ? 0 : 1).ThenBy(p => p.Order).Select(p =>
            {
                var o = new PieceRow { Piece = p, Crafted = M.Crafted.Contains(p.Slot), Omitted = M.Omitted.Contains(p.Slot) };
                var net = o.Crafted ? null : Tracker.PieceParts(M.Req, p, M.CollectionDone, gifts);
                foreach (var part in Tracker.PieceParts(M.Req, p, M.CollectionDone))
                {
                    var m = M.ByKey[part.Key];
                    var q = part.Qty;
                    long have;
                    if (o.Crafted) have = q;
                    else
                    {
                        // what is still to make takes from the pool; the rest is inside made gifts held
                        var make = net.Where(x => x.Gift == part.Gift && x.Key == part.Key && x.Via == part.Via).Sum(x => x.Qty);
                        var got = Math.Min(make, Math.Max(0, pool.Get(part.Key)));
                        pool[part.Key] = pool.Get(part.Key) - got;
                        have = q - make + got;
                    }
                    var price = m.Buy ?? 0;
                    o.Parts.Add(new PiecePart
                    {
                        Key = part.Key, Gift = part.Gift, Name = m.Name, Via = part.Via, Need = q, Have = have, Pct = q != 0 ? (double)have / q : 1, Tradable = m.Tradable,
                        FullGold = price != 0 ? Text.Gold(q * price) : (double?)null,
                        LeftGold = price != 0 ? (q > have ? Text.Gold((q - have) * price) : 0) : (double?)null
                    });
                }
                o.Pct = o.Parts.Count > 0 ? o.Parts.Sum(x => x.Pct) / o.Parts.Count : 1;
                o.FullGold = o.Parts.Sum(x => x.FullGold ?? 0);
                o.LeftGold = o.Parts.Sum(x => x.LeftGold ?? 0);
                o.FarmLeft = o.Parts.Count(x => x.Pct < 1 && !x.Tradable);
                return o;
            }).OrderBy(o => o.Piece.Order).ToList();
        }

        /// <summary>
        /// The Pieces tab's shopping list: every tradable material the counted pieces still lack (omitted pieces left out; with
        /// "Farm only this piece", that piece alone), one row per material, dearest first. The totals add up to the tab's "Gold still to buy".
        /// </summary>
        public static List<ShopRow> Shopping(TrackerModel M)
        {
            var pieces = Pieces(M).Where(p => !p.Omitted && !p.Crafted).ToList();
            var only = pieces.FirstOrDefault(p => p.Piece.Slot == M.OnlyPiece);
            if (only != null) pieces = new List<PieceRow> { only };
            return pieces.SelectMany(p => p.Parts).Where(x => x.Tradable && x.Need > x.Have).GroupBy(x => x.Key)
                .Select(g =>
                {
                    var m = M.ByKey[g.Key];
                    return new ShopRow { Mat = m, Count = g.Sum(x => x.Need - x.Have), Unit = m.Buy, Gold = g.Sum(x => x.LeftGold ?? 0) };
                })
                .OrderByDescending(r => r.Gold).ThenBy(r => r.Mat.Name).ToList();
        }

        // ------------------------------------------------------------ map gifts ----
        /// <summary>One row per map gift: progress, vendor state, spare currency and the status of each method.</summary>
        public static List<MapGiftRow> MapGifts(TrackerModel M)
        {
            var ga = M.GiftAch;
            var wayfinder = M.AstralWardTrained >= 6;
            AchRow ByMethod(MapGiftMethod x) => ga.Get("#" + (x.AchId.HasValue ? x.AchId.ToString() : "undefined")) ?? ga.Get(Text.Lower(x.AchName));
            var output = new List<MapGiftRow>();
            foreach (var q in M.Req.MapGifts)
            {
                var m = M.ByKey[q.Key];
                var lant = q.Methods.FirstOrDefault(x => !string.IsNullOrEmpty(x.Ach));
                var la = lant != null ? ga.Get(Text.Lower(lant.Ach)) : null;
                var illum = la != null && (la.Done || la.Repeated != 0);
                var ci = M.ByKey[q.CurrencyItem];
                var spareI = Math.Max(0, ci.Have - ci.SetNeed);   // spare beyond the whole set, also with "farm only this piece"
                var wl = M.ByKey[q.CurrencyWallet];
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
            foreach (var x in M.Req.OneTime)
            {
                if (M.NothingToCraft) break;
                if (x.Auto == "astral" && M.AstralWardTrained >= 5) continue;
                if (x.Auto == "craft" && craft >= 500) continue;
                o.OneTimeOpen.Add(x.Task);
            }
            return o;
        }
    }
}
