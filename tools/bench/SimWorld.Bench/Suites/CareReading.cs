using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Health;
using SimWorld.Needs;
using SimWorld.Pawns;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// How a settlement looks after its wounded (backlog item 45, the fire-and-infection cascade): legs lost
    /// and who is left without both, how the bedridden are fed, how long burns wait to be dressed, and how many
    /// wounds turn septic. Sampled every game hour by <see cref="ArcSuite"/> and printed once per arc sample as
    /// running totals. Reads hediffs and needs directly, through nothing the item-45 lane changed, so the same
    /// instrument reads a build from before that lane.
    /// </summary>
    internal sealed class CareReading
    {
        public const int Every = 2500;

        private readonly Dictionary<int, int> legsMissing = new Dictionary<int, int>();
        private readonly Dictionary<int, float> lastFood = new Dictionary<int, float>();
        private readonly HashSet<Hediff> infections = new HashSet<Hediff>();
        private int legsLost, lostBothLegs;
        private int bedriddenHours, bedriddenHungryHours, bedriddenMeals;
        private int burnHours, untendedBurnHours, maxBurnsOnOne;
        private int peakBedridden;

        public void Sample(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            int bedriddenNow = 0;
            foreach (Pawn p in settlement.Citizens)
            {
                if (p.Dead || !p.Spawned || p.Map != map) continue;
                int id = p.thingIDNumber;

                int legs = 0, burns = 0, untended = 0;
                foreach (Hediff h in p.health.hediffSet.hediffs)
                {
                    if (h is Hediff_MissingPart && h.Part?.def.defName == "Leg") legs++;
                    else if (h.def.defName == "WoundInfection") infections.Add(h);
                    else if (h is Hediff_Injury && h.def.defName == "Burn")
                    {
                        burns++;
                        if (!h.IsTended && !h.IsPermanent) untended++;
                    }
                }
                legsMissing.TryGetValue(id, out int before);
                if (legs > before)
                {
                    legsLost += legs - before;
                    if (legs >= 2) lostBothLegs++;
                }
                legsMissing[id] = legs;
                burnHours += burns;
                untendedBurnHours += untended;
                if (burns > maxBurnsOnOne) maxBurnsOnOne = burns;

                Need_Food? food = p.needs?.food;
                if (p.Downed && !p.health.LifeStageForcesDowned && food != null)
                {
                    bedriddenNow++;
                    bedriddenHours++;
                    if (food.CurCategory >= HungerCategory.Hungry) bedriddenHungryHours++;
                    if (lastFood.TryGetValue(id, out float was) && food.CurLevelPercentage > was + 0.15f) bedriddenMeals++;
                }
                if (food != null) lastFood[id] = food.CurLevelPercentage;
            }
            if (bedriddenNow > peakBedridden) peakBedridden = bedriddenNow;
        }

        public string Line(SimWorld.World.Settlement settlement)
        {
            int nowOne = 0, nowBoth = 0;
            Map.Map? map = settlement.InteriorMap;
            foreach (Pawn p in settlement.Citizens)
            {
                if (p.Dead || map == null || p.Map != map) continue;
                legsMissing.TryGetValue(p.thingIDNumber, out int legs);
                if (legs >= 2) nowBoth++;
                else if (legs == 1) nowOne++;
            }
            double days = bedriddenHours / 24.0;
            return "care: legs lost " + legsLost + " (" + lostBothLegs + " people lost both); living now missing one leg "
                + nowOne + ", both " + nowBoth
                + "; bedridden adult-days " + Num(days) + " (peak " + peakBedridden + "), hungry "
                + Pct(bedriddenHungryHours, bedriddenHours) + ", meals per bedridden day "
                + (days > 0 ? Num(bedriddenMeals / days) : "-")
                + "; burn-hours " + burnHours + ", untended " + Pct(untendedBurnHours, burnHours)
                + ", most burns on one person " + maxBurnsOnOne
                + "; wound infections " + infections.Count;
        }

        private static string Num(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        private static string Pct(int part, int whole) =>
            whole == 0 ? "-" : (100.0 * part / whole).ToString("0", CultureInfo.InvariantCulture) + "%";
    }
}
