using System.Collections.Generic;

using SimWorld.Defs;

namespace SimWorld.Economy
{
    /// <summary>
    /// How a kind of food keeps in a town's stores (<see cref="StoreShrinkage"/>): what share of it spoils each day
    /// with the warmth, and what share a season is lost to damp, mould and vermin, in the open and inside a store
    /// building. Content, not code, so a new food or a new preserve says how it keeps in its own file.
    ///
    /// <para/>RimWorld has no counterpart: its food rots by <c>CompRottable</c> on the map, and nothing is ever lost
    /// from a stockpile otherwise. This port keeps most of a town's food in a ledger, which no comp can reach, so
    /// the ledger's food keeps by these rates instead. The figures are sourced in spirit, not to the digit: raw meat
    /// and cooked food go off in days in the warm and keep frozen (as RimWorld's rot does), grain in traditional
    /// storage loses around 5 to 15 percent a year (FAO post-harvest loss estimates), more in the open, and a dried
    /// ration of meat and fat keeps almost for ever.
    /// </summary>
    public class FoodKeepingDef : Def
    {
        /// <summary>The foods this keeping applies to.</summary>
        public List<ThingDef> things = new List<ThingDef>();

        /// <summary>Share spoiled per day at 10°C; none at or below freezing, ramping up to it, and doubling with
        /// every ten degrees warmer (<see cref="StoreShrinkage.WarmthFactor"/>).</summary>
        public float spoilPerDayWarm;

        /// <summary>Share lost per season (a quadrum, fifteen days) kept in the open: heaped, under a cloth, in a pit.</summary>
        public float lossPerSeasonOpen;

        /// <summary>Share lost per season kept inside a store building (a storage hut, granary, barn, warehouse).</summary>
        public float lossPerSeasonStored;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (things.Count == 0) yield return "FoodKeepingDef " + defName + " names no things.";
            if (spoilPerDayWarm < 0f || lossPerSeasonOpen < 0f || lossPerSeasonStored < 0f) yield return "FoodKeepingDef " + defName + " has a negative rate.";
            if (lossPerSeasonStored > lossPerSeasonOpen) yield return "FoodKeepingDef " + defName + " loses more inside a store than in the open.";
        }
    }
}
