// The data of one account read, and when each part of it is renewed by the API.
using System;
using System.Collections.Generic;
using LLLA.Core;

namespace LLLA.Api
{
    /// <summary>What one refresh read: the account, the game data around it and the resolved achievement plan.</summary>
    internal sealed class AccountSnapshot
    {
        /// <summary>Wallet, items by place, crafting, masteries, armory, map chests, skins and PvP league.</summary>
        public AccountData Account;
        /// <summary>Achievement categories, definitions and progress, item details, prices and currency icons.</summary>
        public Catalog Catalog;
        /// <summary>Which achievements each tracked set's requirements map to, weeklies resolved; in the order of the sets read.</summary>
        public List<AchievementPlan> Plans;
        /// <summary>When the API made the newest account answer: the time of this update for the parts that are read live.</summary>
        public DateTime DataUtc;
        /// <summary>The parts the API renews only every few minutes, soonest first; an update before Next shows the same numbers.</summary>
        public List<Renewal> Renewals = new List<Renewal>();
    }

    /// <summary>One cached part of the account: how often the API renews it (Cache-Control max-age) and when next (Expires).</summary>
    internal sealed class Renewal
    {
        /// <summary>Display names of the endpoints that share this renewal time, comma-separated.</summary>
        public string Name;
        /// <summary>True when the map chests are among these endpoints.</summary>
        public bool MapChests;
        /// <summary>How often the API renews these endpoints.</summary>
        public TimeSpan Every;
        /// <summary>Soonest renewal among these endpoints, UTC.</summary>
        public DateTime NextUtc;
    }
}
