// "Farm more than one legendary set": builds every tracked set's model from one account read.
using System;
using System.Collections.Generic;
using System.Linq;

namespace LLLA.Core
{
    public static partial class Tracker
    {
        /// <summary>
        /// The model of the first of <paramref name="sets"/>, with the models of the others in <see cref="TrackerModel.More"/>. Materials go to the
        /// sets in order: each one is built from what those before it leave (<see cref="Reserve"/>). <paramref name="stateOf"/> gives the saved
        /// progress of a set id. The first of several weights of one set is built on that progress, the others on a copy
        /// (<see cref="TrackerState.ForOtherWeight"/>) whose history is then taken back.
        /// </summary>
        public static TrackerModel BuildAll(IList<(Req Req, AchievementPlan Plan)> sets, AccountData acc, Catalog cat, Func<string, TrackerState> stateOf,
            DateTime nowUtc, TimeZoneInfo tz, string firstPiece, Func<Req, ICollection<string>> omitted)
        {
            TrackerModel first = null, last = null;
            var left = acc;
            var built = new HashSet<string>();
            var before = new List<string>();
            foreach (var (req, plan) in sets)
            {
                if (last != null)
                {
                    // only the first set can be farmed for one piece: what it leaves is counted for the whole set
                    Focus(last, null);
                    left = Reserve(left, last);
                }
                var state = stateOf(req.Set.Id);
                var own = built.Add(req.Set.Id) ? state : state.ForOtherWeight();
                var model = Build(req, left, cat, plan, own, nowUtc, tz, first == null ? firstPiece : null, omitted(req), acc,
                    string.Join(",", before.OrderBy(k => k, StringComparer.Ordinal)));   // sorted: together they take the same in any order
                if (own != state) state.TakeBack(own);
                if (first == null) first = model;
                else
                {
                    Focus(model, null);
                    model.Ahead.AddRange(first.All);
                    model.Place = first.More.Count + 1;
                    first.More.Add(model);
                }
                before.Add(model.Key);
                last = model;
            }
            return first;
        }
    }
}
