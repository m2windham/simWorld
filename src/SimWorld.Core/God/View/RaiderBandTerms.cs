using System.Globalization;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.God.View
{
    /// <summary>
    /// What a raiding band will and will not do, in words that name the paths that work (lane L6, feedback E).
    ///
    /// <para/><b>What was wrong.</b> Peace, treaties and gifts with a raiding band were refused with "X is a permanent
    /// enemy — no peace is possible" (486 times in one 600-day log), while the game's own tribute settled such a band
    /// after a few payments and a strike could burn its camp. A refusal that says "impossible" about a thing the game
    /// lets you do by another road teaches the player the wrong lesson.
    ///
    /// <para/><b>Now.</b> The refusal says the band will not talk, then the two roads that do move it: tribute (how
    /// many payments settle a band, how many it has had) and its nearest camp (where, how many hold it, how many we
    /// could send, our odds and the march). Peace with raiders was bought or won, never talked: Danegeld and then the
    /// Danelaw after Wedmore; Charles the Simple granting Rollo Normandy in 911; punitive columns against camps on
    /// every frontier.
    /// </summary>
    public static class RaiderBandTerms
    {
        /// <summary>
        /// "Raven Watch will not talk peace. A raiding band settles on its land after it has been paid tribute 4 times
        /// (paid 1 so far), or you can burn its camp: the nearest is Fenfell, held by 41 fighters against the 17 Oakmere
        /// could send (about 1 in 5 to win), 3 days' march." <paramref name="refused"/> is what they will not do, e.g.
        /// "talk peace", "sign any treaty", "take gifts".
        /// </summary>
        public static string Refusal(Faction band, string refused)
        {
            string name = band.name.Length > 0 ? band.name : "This band";
            string text = name + " will not " + refused + ". A raiding band settles on its land after it has been paid tribute "
                + Num(Faction.TributesToSettle) + " times (paid " + Num(band.tributesTaken) + " so far)";
            string camp = NearestCampText(band);
            return text + (camp.Length > 0 ? ", or you can burn its camp: " + camp : ", or once its camps are burned") + ".";
        }

        /// <summary>The nearest of <paramref name="band"/>'s camps to any of our towns, with both sides' strength, our
        /// odds and the march; "" when the band holds no camp in the world or we hold no town.</summary>
        public static string NearestCampText(Faction band)
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            CoreWorld? world = Find.World;
            if (player == null || world == null) return "";

            CoreSettlement? bestTown = null, bestCamp = null;
            float bestDays = float.MaxValue;
            foreach (CoreSettlement camp in world.Settlements)
            {
                if (!ReferenceEquals(camp.faction, band) || camp.TotalPopulation <= 0) continue;
                foreach (CoreSettlement town in world.Settlements)
                {
                    if (!ReferenceEquals(town.faction, player)) continue;
                    float days = PunitiveStrike.MarchDays(town, camp, player);
                    if (float.IsInfinity(days) || days >= bestDays) continue;
                    bestDays = days;
                    bestTown = town;
                    bestCamp = camp;
                }
            }
            if (bestTown == null || bestCamp == null) return "";

            int defenders = PunitiveStrike.FightingMenAt(bestCamp);
            var fighters = PunitiveStrike.AbleFighters(bestTown);
            float odds = PunitiveStrike.WinChance(PunitiveStrike.PartyStrength(fighters, 1f), PunitiveStrike.CampStrength(bestCamp));
            return "the nearest is " + bestCamp.name + ", held by " + Num(defenders) + " fighters against the " + Num(fighters.Count)
                + " " + bestTown.name + " could send (" + OddsText(odds) + "), " + MarchText(bestDays);
        }

        /// <summary>A chance as a plain-English likelihood: "about 1 in 5 to win", "about even", "about 4 in 5 to win".</summary>
        public static string OddsText(float chance)
        {
            if (chance <= 0.02f) return "almost no chance to win";
            if (chance >= 0.98f) return "almost sure to win";
            if (chance > 0.45f && chance < 0.55f) return "about even";
            if (chance < 0.5f)
            {
                int oneIn = (int)System.Math.Round(1f / chance);
                return "about 1 in " + Num(oneIn) + " to win";
            }
            int tenths = (int)System.Math.Round(chance * 10f);
            return "about " + Num(tenths) + " in 10 to win";
        }

        private static string MarchText(float days)
        {
            int d = System.Math.Max(1, (int)System.Math.Round(days));
            return d == 1 ? "a day's march" : Num(d) + " days' march";
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
