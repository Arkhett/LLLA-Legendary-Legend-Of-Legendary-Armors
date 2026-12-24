// Recipe tree of one piece: nodes, the recipe book, Mystic Forge promotions, and cost and leaf counts.
// Used by the Crafting tab, the tracker's materials list and the buy-or-craft logic.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One node of the recipe tree of a piece, top down: the piece, its parts and gifts, down to the T3-T6 materials
    /// and currencies. Item ids (for icons and counts) are from the GW2 wiki; where each step is made is from the wiki and /v2/recipes.
    /// Leaves with a <see cref="RecipeNode.Key"/> are tracked materials (prices, have / need); the rest are made along the way.
    /// </summary>
    public class RecipeNode
    {
        /// <summary>Display name; key of the tracked material (null for a made part); where it is made or bought; note text.</summary>
        public string Name, Key, Where, Note;
        /// <summary>Item id for icon and counts; 0 when unknown.</summary>
        public int ItemId;
        /// <summary>How many the parent takes.</summary>
        public long Qty = 1;
        /// <summary>Another way to get this part (T6 promotion, a vendor): shown, but never counted in the parent's cost.</summary>
        public bool Alt;
        /// <summary>Made in the Mystic Forge (or bought from its vendor), not at a crafting station.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool Forge;
        /// <summary>An "or" way that buys from a master craftsman.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool Craftsman;
        /// <summary>On a recipe (<see cref="Alt"/>) node: the item it makes, and how many one craft gives (<see cref="Upper"/> &gt; 0: a random amount up to it).</summary>
        public RecipeNode For;
        /// <summary>On a recipe node: how many one craft gives, and the upper bound when random (0 when fixed).</summary>
        public long Makes, Upper;
        /// <summary>Chance that one craft gives anything (Mystic Clover: about 0.31); 1 for a sure recipe.</summary>
        public double Chance = 1;
        /// <summary>What this node is made from, including the "or" ways (<see cref="Alt"/>).</summary>
        public List<RecipeNode> Parts = new List<RecipeNode>();

        /// <summary>The parts that count toward the cost: <see cref="Parts"/> without the alternative ways.</summary>
        public IEnumerable<RecipeNode> Made => Parts.Where(p => !p.Alt);
    }

    /// <summary>Data/recipes.json: item names by id and their recipes (from the GW2 wiki).</summary>
    public class RecipeBook
    {
        /// <summary>Item names by item id.</summary>
        public Dictionary<int, string> Items = new Dictionary<int, string>();
        /// <summary>All recipes of the book.</summary>
        public List<BookRecipe> Recipes = new List<BookRecipe>();

        /// <summary>Reads a book from JSON text; an empty book when the text is empty. A "chance" of 0 or less counts as a sure recipe (1).</summary>
        public static RecipeBook Parse(string json)
        {
            var b = Newtonsoft.Json.JsonConvert.DeserializeObject<RecipeBook>(json, Req.JsonSettings) ?? new RecipeBook();
            foreach (var r in b.Recipes) if (r.Chance <= 0) r.Chance = 1;
            return b;
        }

        /// <summary>The recipes that make item <paramref name="id"/>.</summary>
        public IEnumerable<BookRecipe> For(int id) => Recipes.Where(r => r.Out == id);

        /// <summary>Adds another book's names and recipes; an item this book already has recipes for keeps its own.</summary>
        public void Merge(RecipeBook other)
        {
            if (other == null) return;
            foreach (var kv in other.Items)
                if (!Items.ContainsKey(kv.Key)) Items[kv.Key] = kv.Value;
            var own = new HashSet<int>(Recipes.Select(r => r.Out));
            Recipes.AddRange(other.Recipes.Where(r => !own.Contains(r.Out)));
        }
    }

    /// <summary>One recipe: "Mystic Forge" or "Crafting" (disciplines, rating), output amount (Upper &gt; 0: random up to it), ingredients as [item id, count].</summary>
    public class BookRecipe
    {
        /// <summary>Item id the recipe makes; crafting rating needed (0 when none).</summary>
        public int Out, Rating;
        /// <summary>Amount one craft makes; the upper bound when random (0 when fixed).</summary>
        public long Qty = 1, Upper;
        /// <summary>Chance that one craft gives the output ("chance" in recipes.json; Mystic Clover about 0.31); 1 when missing.</summary>
        public double Chance = 1;
        /// <summary>Where it is made ("Mystic Forge" or "Crafting"); crafting disciplines; the recipe sheet it needs, if any.</summary>
        public string Source, Disciplines, Sheet;
        /// <summary>Ingredients as [item id, count].</summary>
        public List<long[]> Ings = new List<long[]>();
    }

    /// <summary>Builds the recipe tree of a piece from the data and the recipe book, and prices and counts its leaves.</summary>
    public static class RecipeTree
    {
        /// <summary>The "where" text of a Mystic Forge step, as the set data writes it (shown through <see cref="Words.Where"/>).</summary>
        public const string ForgeOnly = "Mystic Forge";

        /// <summary>Mystic Forge promotion ingredients that are not materials, with item ids (GW2 wiki).</summary>
        private static readonly Dictionary<string, int> PromotionIds = new Dictionary<string, int>
        {
            ["Philosopher's Stone"] = 20796, ["Mystic Crystal"] = 20799,
        };

        /// <summary>Crafting and Mystic Forge recipes of the tracked set (its recipes.json plus the shared one); process-wide, replaced on every set switch.</summary>
        public static RecipeBook Book = new RecipeBook();

        /// <summary>Items the tree shows that are not tracked materials and may have a trading post price: T1/T2 and everything in <see cref="Book"/>.</summary>
        public static IEnumerable<int> PricedIds() => LowTiers.Values.Select(l => l.Id).Concat(Book.Items.Keys);

        /// <summary>Every item id the tree shows that is not a material (icons, names, counts held).</summary>
        public static IEnumerable<int> ItemIds(Req req) =>
            PromotionIds.Values.Concat(PricedIds())
                .Concat(req?.Pieces.SelectMany(p => new[] { p.ItemId, p.PrecursorId }).Where(id => id != 0) ?? Enumerable.Empty<int>())
                .Concat(req?.Forge.SelectMany(ForgeIds) ?? Enumerable.Empty<int>());

        /// <summary>Item ids of a forge set's gifts and their made parts (Records, Star, Jar ...), for icons and names.</summary>
        private static IEnumerable<int> ForgeIds(ForgeNode f) =>
            (f.ItemId != 0 ? new[] { f.ItemId } : Enumerable.Empty<int>()).Concat(f.Parts.SelectMany(ForgeIds));

        /// <summary>A node for a Mystic Forge ingredient that is not a tracked material (Philosopher's Stone, Mystic Crystal).</summary>
        private static RecipeNode Gift(string name, long qty, string where) =>
            new RecipeNode { Name = name, ItemId = PromotionIds.TryGetValue(name, out var id) ? id : 0, Qty = qty, Where = where };

        /// <summary>A tracked material leaf (name and id from the data), with its promotion when <paramref name="ways"/> is set.</summary>
        private static RecipeNode Mat(Req req, string key, long qty, bool ways = true, params RecipeNode[] alts)
        {
            var n = Raw(req, key, qty);
            n.Parts.AddRange(alts);
            var promo = ways ? Promotion(req, key) : null;
            if (promo != null) { promo.For = n; n.Parts.Add(promo); }
            return n;
        }

        /// <summary>A material leaf without its Mystic Forge promotion (the "1 of the same" a promotion takes back).</summary>
        private static RecipeNode Raw(Req req, string key, long qty)
        {
            var m = req.Materials.FirstOrDefault(x => x.Key == key);
            if (m == null && LowTiers.TryGetValue(key, out var low)) return new RecipeNode { Name = low.Name, Key = key, ItemId = low.Id, Qty = qty };
            return new RecipeNode { Name = m?.Name ?? key, Key = key, ItemId = m != null && m.Kind == "item" ? m.Id : 0, Qty = qty };
        }

        /// <summary>T1 and T2 fine materials (not tracked; only for promotions), key "t2_fang" style, with item ids (GW2 wiki).</summary>
        public static readonly Dictionary<string, (string Name, int Id)> LowTiers = new Dictionary<string, (string, int)>
        {
            ["t2_blood"] = ("Vial of Thin Blood", 24291), ["t1_blood"] = ("Vial of Weak Blood", 24290),
            ["t2_venom"] = ("Small Venom Sac", 24279), ["t1_venom"] = ("Tiny Venom Sac", 24278),
            ["t2_totem"] = ("Small Totem", 24297), ["t1_totem"] = ("Tiny Totem", 24296),
            ["t2_dust"] = ("Pile of Shimmering Dust", 24273), ["t1_dust"] = ("Pile of Glittering Dust", 24272),
            ["t2_fang"] = ("Small Fang", 24353), ["t1_fang"] = ("Tiny Fang", 24352),
            ["t2_scale"] = ("Small Scale", 24285), ["t1_scale"] = ("Tiny Scale", 24284),
            ["t2_claw"] = ("Small Claw", 24347), ["t1_claw"] = ("Tiny Claw", 24346),
            ["t2_bone"] = ("Bone Shard", 24343), ["t1_bone"] = ("Bone Chip", 24342),
        };

        /// <summary>
        /// <paramref name="mats"/> plus a priced row per T1/T2 material (from <paramref name="cat"/>), so promotions down to T1 have prices.
        /// The extra rows have no need or count: the tree only reads their price.
        /// </summary>
        public static List<MaterialRow> WithLowTiers(IList<MaterialRow> mats, Catalog cat)
        {
            var all = mats.ToList();
            void Add(string key, string name, int id)
            {
                var price = cat?.Prices.Get(id);
                all.Add(new MaterialRow
                {
                    Def = new Material { Key = key, Name = name, Kind = "item", Id = id, Group = MatGroup.Buy }, Shown = Names.Find("item:" + id),
                    Tradable = price?.Buy != null, Order = price?.Buy, Sell = price?.Sell, Buy = Prices.Pick(price?.Buy, price?.Sell),
                });
            }
            foreach (var kv in LowTiers) Add(kv.Key, kv.Value.Name, kv.Value.Id);
            var tracked = new HashSet<int>(mats.Where(m => m.Def.Kind == "item").Select(m => m.Def.Id));
            foreach (var kv in Book.Items)
                if (!tracked.Contains(kv.Key) && LowTiers.Values.All(l => l.Id != kv.Key)) Add(IdKey(kv.Key), kv.Value, kv.Key);
            return all;
        }

        /// <summary>Key of an untracked item from <see cref="Book"/> ("id:1234").</summary>
        public static string IdKey(int id) => "id:" + id;

        /// <summary>The node for <paramref name="qty"/> of item <paramref name="id"/>: the tracked material (with its promotion) when there is one.</summary>
        private static RecipeNode ItemNode(Req req, int id, long qty, bool ways = true)
        {
            var m = req.Materials.FirstOrDefault(x => x.Kind == "item" && x.Id == id)
                    ?? (Book.Items.TryGetValue(id, out var nm) ? req.Materials.FirstOrDefault(x => x.Kind == "name" && x.Name == nm) : null);
            if (m != null) return Mat(req, m.Key, qty, ways);
            var low = LowTiers.FirstOrDefault(l => l.Value.Id == id);
            if (low.Key != null) return Mat(req, low.Key, qty, ways);
            return new RecipeNode { Name = Book.Items.TryGetValue(id, out var n) ? n : Loc.F("recipe.item", id), ItemId = id, Key = IdKey(id), Qty = qty };
        }

        /// <summary>Item id of a node, also for tracked materials matched by name (Lesser Vision Crystal).</summary>
        private static int IdOf(Req req, RecipeNode n)
        {
            if (n.ItemId != 0) return n.ItemId;
            var m = n.Key == null ? null : req.Materials.FirstOrDefault(x => x.Key == n.Key && x.Kind == "name");
            return m == null ? 0 : Book.Items.FirstOrDefault(kv => kv.Value == m.Name).Key;
        }

        /// <summary>"Crafting station (Tailor 400)": the disciplines and rating of a crafting recipe.</summary>
        private static string Station(BookRecipe r) =>
            string.IsNullOrEmpty(r.Disciplines) ? Loc.T("recipe.station")
                : Loc.F("recipe.station.for", Words.Crafts(r.Disciplines) + (r.Rating > 0 ? " " + r.Rating : ""));

        /// <summary>"Mystic Forge: makes 6-40": what one run of a recipe gives, with its chance when it is not sure.</summary>
        private static string MakesText(BookRecipe r)
        {
            var qty = r.Upper > 0 ? r.Qty + "-" + r.Upper : r.Qty.ToString();
            var forge = r.Source == "Mystic Forge";
            if (r.Chance >= 1) return forge ? Loc.F("recipe.makes.forge", qty) : Loc.F("recipe.makes.craft", qty);
            var pct = System.Math.Round(r.Chance * 100);
            return forge ? Loc.F("recipe.makes.forge.chance", qty, pct) : Loc.F("recipe.makes.craft.chance", qty, pct);
        }

        /// <summary>
        /// Adds every <see cref="Book"/> recipe as another way ("or") under each item that is bought or farmed (no parts of its own yet),
        /// and again under their ingredients, all the way down. An item already on the path above is not opened again (no loops).
        /// </summary>
        private static void Expand(Req req, RecipeNode n, HashSet<int> path)
        {
            var id = IdOf(req, n);
            var added = !n.Alt && id != 0 && path.Add(id);
            if (added && !n.Made.Any())
                foreach (var r in Book.For(id))
                {
                    var alt = new RecipeNode
                    {
                        Alt = true, For = n, Makes = r.Qty, Upper = r.Upper, Chance = r.Chance,
                        Forge = r.Source == "Mystic Forge",
                        Where = r.Source == "Mystic Forge" ? ForgeOnly : Station(r),
                        Name = MakesText(r),
                        Note = string.Join(" ", new[] {
                            r.Chance < 1 ? Loc.F("recipe.random", (r.Qty * r.Chance).ToString("0.##")) : null,
                            string.IsNullOrEmpty(r.Sheet) ? null : Loc.F("recipe.sheet", Loc.Data(r.Sheet)) }.Where(x => x != null)) is var note && note.Length > 0 ? note : null,
                    };
                    foreach (var ing in r.Ings) alt.Parts.Add(ItemNode(req, (int)ing[0], ing[1]));
                    n.Parts.Add(alt);
                }
            foreach (var p in n.Parts) Expand(req, p, path);
            if (added) path.Remove(id);
        }

        /// <summary>
        /// One piece of <paramref name="req"/>'s weight, from the top: the precursor (when the set has one), then the parts in
        /// <see cref="Req.Forge"/> that fit the piece, with tracked leaves, their promotions and the "or" recipes of <see cref="Book"/>.
        /// </summary>
        public static RecipeNode For(Req req, Piece piece) => Tree(req, piece, true);

        /// <summary>
        /// The same tree without the "or" ways (promotions and <see cref="Book"/> recipes), for counting: its <see cref="RecipeNode.Made"/> parts
        /// are the same at every level, and it takes a small part of the time. Every refresh counts each piece many times.
        /// </summary>
        public static RecipeNode Counted(Req req, Piece piece)
        {
            var top = Tree(req, piece, false);
            return top.Made.Any() ? top : For(req, piece);
        }

        private static RecipeNode Tree(Req req, Piece piece, bool ways)
        {
            var top = new RecipeNode
            {
                Name = req.Weight + " " + req.Set.PieceWord + " " + piece.Slot, ItemId = piece.ItemId,
                Where = req.Set.PieceWhere, Forge = InForge(req.Set.PieceWhere), Note = req.Set.NoteLabel,
            };
            if (piece.PrecursorId != 0 || piece.Precursor != null)
            {
                var pre = piece.PrecursorId != 0 ? ItemNode(req, piece.PrecursorId, 1, ways) : new RecipeNode { Name = piece.Precursor };
                if (piece.Precursor != null && !Book.Items.ContainsKey(piece.PrecursorId)) pre.Name = piece.Precursor;
                top.Parts.Add(pre);
            }
            top.Parts.AddRange(Nodes(req, piece, req.Forge, ways));
            if (ways) Expand(req, top, new HashSet<int>());
            Localize(top);
            return top;
        }

        /// <summary>Puts the client language's item names on the finished tree; the "or" ways have titles of their own.</summary>
        private static void Localize(RecipeNode n)
        {
            if (!n.Alt) n.Name = Names.Item(n.ItemId, n.Name);
            foreach (var p in n.Parts) Localize(p);
        }

        /// <summary>Whether a "where" text of the set data (always English) names the Mystic Forge.</summary>
        private static bool InForge(string where) => where != null && where.IndexOf("Forge", System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The tree nodes of <paramref name="nodes"/> that fit <paramref name="piece"/>.</summary>
        private static IEnumerable<RecipeNode> Nodes(Req req, Piece piece, IEnumerable<ForgeNode> nodes, bool ways)
        {
            foreach (var f in nodes)
            {
                if (!f.Fits(piece)) continue;
                if (f.Unlock)
                {
                    var unlock = Unlock(req, piece, ways);
                    if (unlock != null) yield return unlock;
                    continue;
                }
                if (f.Key != null)
                {
                    var m = Mat(req, f.Key, f.Qty, ways, Nodes(req, piece, f.Parts, ways).ToArray());
                    if (f.Where != null) { m.Where = f.Where; m.Forge = InForge(f.Where); }
                    if (f.Note != null) m.Note = Loc.Data(f.Note);
                    yield return m;
                    continue;
                }
                var n = new RecipeNode
                {
                    Name = f.Name, ItemId = f.ItemId, Qty = f.Qty, Where = f.Where, Note = Loc.Data(f.Note), Alt = f.Alt,
                    Forge = InForge(f.Where), Craftsman = f.Alt && f.Name != null && f.Name.StartsWith("Master craftsman", System.StringComparison.Ordinal),
                };
                n.Parts.AddRange(Nodes(req, piece, f.Parts, ways));
                yield return n;
            }
        }

        /// <summary>The first-time collection unlock of the piece's slot (<see cref="Req.ArcanumSlots"/>), shown as another way; null when there is none.</summary>
        private static RecipeNode Unlock(Req req, Piece piece, bool ways)
        {
            if (!req.ArcanumSlots.TryGetValue(piece.Slot ?? "", out var slot) || slot.Parts.Count == 0) return null;
            var unlock = new RecipeNode { Name = Loc.T("recipe.unlock"), Alt = true, Where = slot.Boss == null ? null : Loc.F("recipe.unlock.boss", slot.Boss), Note = slot.Where };
            foreach (var g in slot.Parts.GroupBy(p => p.Via))
            {
                var via = g.Key ?? "";
                RecipeNode gift = null;
                if (via.StartsWith("Gift of"))
                {
                    gift = new RecipeNode { Name = via, ItemId = ForgeId(req.Forge, via), Where = Loc.F("recipe.station.rating", 400) };
                }
                foreach (var p in g) (gift?.Parts ?? unlock.Parts).Add(Mat(req, p.Key, p.Qty, ways));
                if (gift != null) unlock.Parts.Add(gift);
            }
            return unlock;
        }

        /// <summary>Item id of the first node named <paramref name="name"/> in <paramref name="nodes"/>; 0 when none is.</summary>
        public static int ForgeId(IEnumerable<ForgeNode> nodes, string name)
        {
            foreach (var f in nodes)
            {
                if (f.Name == name && f.ItemId != 0) return f.ItemId;
                var id = ForgeId(f.Parts, name);
                if (id != 0) return id;
            }
            return 0;
        }

        /// <summary>
        /// Mystic Forge promotion of a T4-T6 fine material (GW2 wiki, Mystic Forge/Material Promotion); null for other keys.
        /// T6: 50 T5 + 1 T6 + 5 Crystalline Dust + 5 Philosopher's Stone gives 5-12 (6.91 on average);
        /// T5 / T4: 50 of the tier below + 1 + 5 dust of the same tier + 4 / 3 stones gives 6-40 / 7-40 (about 18.5 on average).
        /// Dust: 250 of the tier below + 1 + Mystic Crystals and stones (5 / 4 / 3); T6 gives 6-40, T5 / T4 40-200.
        /// T3 / T2 the same way with 2 / 1 stones (and crystals for dust), down to T1 (T1 and T2 from <see cref="LowTiers"/>).
        /// The tier below and the dust each have their own promotion again, so the tree goes all the way down to T1.
        /// </summary>
        private static RecipeNode Promotion(Req req, string key)
        {
            if (key == null || key.Length < 4 || key[0] != 't' || key[2] != '_' || key[1] < '2' || key[1] > '6') return null;
            var tier = key[1] - '0';
            var family = key.Substring(3);
            var below = "t" + (tier - 1) + "_" + family;
            if (req.Materials.All(m => m.Key != key) && !LowTiers.ContainsKey(key)) return null;
            if (req.Materials.All(m => m.Key != below) && !LowTiers.ContainsKey(below)) return null;
            var stones = tier - 1;   // T6: 5, T5: 4, T4: 3, T3: 2, T2: 1
            // The yield goes in the note, so the title stays short in the tree and the detail.
            var n = new RecipeNode { Alt = true, Forge = true, Where = ForgeOnly, Name = Loc.T("recipe.promotion") };
            if (family == "dust")
            {
                n.Note = Loc.F("recipe.yield", tier == 6 ? "6-40" : "40-200");
                n.Parts.Add(Mat(req, below, 250));
                n.Parts.Add(Raw(req, key, 1));
                n.Parts.Add(Gift("Mystic Crystal", stones, null));
            }
            else
            {
                n.Note = tier == 6 ? Loc.F("recipe.yield.avg", "5-12", "6.91") : Loc.F("recipe.yield.avg", "7-40", "18.51");
                n.Parts.Add(Mat(req, below, 50));
                n.Parts.Add(Raw(req, key, 1));
                n.Parts.Add(Mat(req, "t" + tier + "_dust", 5));
            }
            n.Parts.Add(Gift("Philosopher's Stone", stones, Loc.T("recipe.stone.vendor")));
            return n;
        }

        /// <summary>
        /// Copper to make one <paramref name="node"/> from its tracked leaves, at buy-order prices: <c>Buy</c> buys every leaf,
        /// <c>Best</c> makes a leaf only when that is a sure gain (<see cref="BuyVsCraft.Pick.Sure"/>, as <see cref="CraftSteps"/> plans it). Untradable leaves are listed in <c>Unpriced</c>.
        /// With <paramref name="useOwn"/> what is held of each leaf is used first and only the rest is priced; <paramref name="held"/>
        /// (item id -> count, see <see cref="Walk"/>) also takes the made parts held off the tree.
        /// </summary>
        public static (double Buy, double Best, HashSet<string> Unpriced) Cost(RecipeNode node, IList<MaterialRow> mats, bool useOwn = false, IDictionary<int, long> held = null)
        {
            var unpriced = new HashSet<string>();
            // Leaves add up by key first, so what is held counts once against their total.
            var need = new Dictionary<string, (double Qty, string Name)>();
            void Leaf(RecipeNode n, RecipeNode _, long mult)
            {
                if (n.Key == null) return;
                need[n.Key] = ((need.TryGetValue(n.Key, out var o) ? o.Qty : 0) + mult, n.Name);
            }
            foreach (var p in node.Made) Walk(p, node, p.Qty, useOwn ? held : null, Leaf);
            if (node.Key != null && !node.Made.Any()) Leaf(node, null, 1);

            double buy = 0, best = 0;
            foreach (var kv in need)
            {
                var row = mats.FirstOrDefault(m => m.Key == kv.Key);
                var qty = useOwn && row != null ? System.Math.Max(0, kv.Value.Qty - row.Have) : kv.Value.Qty;
                if (qty <= 0) continue;
                if (row?.Buy == null || !row.Tradable) { unpriced.Add(kv.Value.Name); continue; }
                var pick = BuyVsCraft.PickFor(mats, kv.Key);
                buy += qty * row.Buy.Value;
                best += qty * (pick != null && pick.Sure ? pick.Make : row.Buy.Value);
            }
            return (buy, best, unpriced);
        }

        /// <summary>Count of every tracked leaf under one <paramref name="node"/> (material key -> amount); with <paramref name="held"/> the made parts held cover their sub-tree (see <see cref="Walk"/>).</summary>
        public static Dictionary<string, long> Leaves(RecipeNode node, IDictionary<int, long> held = null)
        {
            var d = new Dictionary<string, long>();
            foreach (var p in node.Made)
                Walk(p, node, p.Qty, held, (n, _, mult) => { if (n.Key != null) d[n.Key] = (d.TryGetValue(n.Key, out var v) ? v : 0) + mult; });
            return d;
        }

        /// <summary>
        /// Walks <paramref name="mult"/> of <paramref name="n"/> down to its leaves: <paramref name="leaf"/> gets each leaf with its parent and count,
        /// <paramref name="made"/> each made part (after its own parts) with the count still to make. With <paramref name="held"/> (item id -> count
        /// held, see <see cref="Tracker.Held"/>) a made part already held covers that many of its sub-tree, and the held units used are taken out
        /// of <paramref name="held"/>. A tracked material with parts (Amalgamated Rift Essence) is not taken from it: its holdings count through
        /// <see cref="Material.Plus"/>.
        /// </summary>
        public static void Walk(RecipeNode n, RecipeNode parent, long mult, IDictionary<int, long> held,
            Action<RecipeNode, RecipeNode, long> leaf, Action<RecipeNode, long> made = null)
        {
            var parts = n.Made.ToList();
            if (parts.Count == 0) { leaf(n, parent, mult); return; }
            if (held != null && n.Key == null && n.ItemId != 0 && held.TryGetValue(n.ItemId, out var h) && h > 0)
            {
                var use = Math.Min(h, mult);
                held[n.ItemId] = h - use;
                mult -= use;
                if (mult == 0) return;
            }
            foreach (var p in parts) Walk(p, n, mult * p.Qty, held, leaf, made);
            made?.Invoke(n, mult);
        }
    }
}
