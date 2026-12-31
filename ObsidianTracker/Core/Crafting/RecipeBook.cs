// Recipes read from recipes.json and the nodes of a recipe tree.
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    /// <summary>
    /// One node of the recipe tree of a piece, top down: the piece, its parts and gifts, down to materials and currencies.
    /// Leaves carry a <see cref="RecipeNode.Key"/>: a tracked material (prices, have / need), a T1 / T2 material or "id:&lt;item id&gt;".
    /// </summary>
    public class RecipeNode
    {
        /// <summary>Display name; material key (null for a made part); where it is made or bought; note text.</summary>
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
        /// <summary>On a recipe (<see cref="Alt"/>) node: the node of the item it makes.</summary>
        public RecipeNode For;
        /// <summary>On a recipe node: how many one craft gives, and the upper bound when random (0 when fixed).</summary>
        public long Makes, Upper;
        /// <summary>Chance that one craft gives anything (Mystic Clover: about 0.31); 1 for a sure recipe.</summary>
        public double Chance = 1;
        /// <summary>What this node is made from, including the "or" ways (<see cref="Alt"/>).</summary>
        public List<RecipeNode> Parts = new List<RecipeNode>();

        /// <summary>The parts that count toward the cost: <see cref="Parts"/> without the alternative ways.</summary>
        public IEnumerable<RecipeNode> Made => Parts.Where(p => !p.Alt);
        /// <summary>Whether <see cref="CraftSteps"/> has something to plan: a recipe to make, or a material to buy or forge.</summary>
        [Newtonsoft.Json.JsonIgnore] public bool HasPlan => Key != null || Made.Any();
    }

    /// <summary>A recipes.json file (a set's or the shared one): item names by id and their recipes (from the GW2 wiki).</summary>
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
}
