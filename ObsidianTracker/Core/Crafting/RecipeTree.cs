// Builds the recipe tree of one piece or unlock.
// Used by the Craft & Forge tab, the tracker's materials list and the craft step plan.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>Builds the recipe tree of a piece from the data and the recipe book, and prices and counts its leaves.</summary>
    public static partial class RecipeTree
    {
        /// <summary>The "where" text of a Mystic Forge step, as the set data writes it (shown through <see cref="Words.Where"/>).</summary>
        public const string ForgeOnly = "Mystic Forge";

        /// <summary>Mystic Forge promotion ingredients that are not materials, with item ids (GW2 wiki).</summary>
        private static readonly Dictionary<string, int> PromotionIds = new Dictionary<string, int>
        {
            ["Philosopher's Stone"] = 20796, ["Mystic Crystal"] = 20799,
        };

        /// <summary>Crafting and Mystic Forge recipes of the tracked set (its recipes.json plus the shared one, plus the second set's when two are farmed); process-wide, replaced on every set switch.</summary>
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
                            r.Chance < 1 ? Loc.F("recipe.random", Loc.Decimal(r.Qty * r.Chance)) : null,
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
                Name = piece.Name ?? req.Weight + " " + req.Set.PieceWord + " " + piece.Slot, ItemId = piece.ItemId,
                Where = piece.Where ?? req.Set.PieceWhere, Forge = InForge(piece.Where ?? req.Set.PieceWhere), Note = piece.Note != null ? Loc.Data(piece.Note) : req.Set.NoteLabel,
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
    }
}
