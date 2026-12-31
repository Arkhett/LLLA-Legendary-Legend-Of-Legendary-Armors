// Craft & Forge tab: how much of each material the shown piece needs.
using System.Collections.Generic;
using LLLA.Core;

namespace LLLA.UI
{
    /// <summary>What one piece's recipe tree needs of each material, in total and per row.</summary>
    internal sealed class CraftingNeeds
    {
        /// <summary>What the shown piece needs of each tracked material, all through its tree ("or" recipes left out).</summary>
        private readonly Dictionary<string, long> _pieceNeed = new Dictionary<string, long>();
        /// <summary>Each row's own amount in the piece's tree (its quantity times those above it); rows under an "or" are in <see cref="_orRows"/>.</summary>
        private readonly Dictionary<RecipeNode, long> _rowNeed = new Dictionary<RecipeNode, long>();
        private readonly HashSet<RecipeNode> _orRows = new HashSet<RecipeNode>();

        /// <summary>Counts the needs of the tree under <paramref name="top"/>; null leaves them empty.</summary>
        public void Count(RecipeNode top)
        {
            _pieceNeed.Clear();
            _rowNeed.Clear();
            _orRows.Clear();
            if (top != null) SumNeed(top, 1);
        }

        /// <summary>The piece's total of a tracked material; null when it needs none.</summary>
        public long? InPiece(string key) => key != null && _pieceNeed.TryGetValue(key, out var need) ? need : (long?)null;

        private void SumNeed(RecipeNode n, long mult, bool or = false)
        {
            if (n.Alt) or = true;
            var qty = mult * n.Qty;
            _rowNeed[n] = qty;
            if (or) _orRows.Add(n);
            else if (n.Key != null) _pieceNeed[n.Key] = _pieceNeed.Get(n.Key) + qty;
            // a tracked material is a leaf: its forge promotion under it is a way to get it, not more of the piece's need
            // (the amalgamated gemstone is made from its parts, as in CraftSteps)
            if (n.Key != null && n.Key != "amalg") return;
            foreach (var p in n.Parts) SumNeed(p, qty, or);
        }

        /// <summary>
        /// What a row's material needs for this piece: the piece's total on the main recipe; under an "or" (collection unlock,
        /// forge promotion) that branch's own amount, as the "or" is not counted in the piece's total.
        /// </summary>
        public long? NeedOf(RecipeNode n)
        {
            if (!_orRows.Contains(n) && _pieceNeed.TryGetValue(n.Key, out var need)) return need;
            return _rowNeed.TryGetValue(n, out var own) ? own : (long?)null;
        }
    }
}
