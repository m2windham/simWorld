using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// What warms the town's houses (heat lane): for every finished, lived-in house, whether its hearth spot holds a
    /// fire, a blueprint or frame for one, or nothing; how many of the fires burn and how many have fuel; and, for a
    /// house with nothing, why (no spot, not yet researched, the spot taken). Printed once per <see cref="ArcSuite"/>
    /// sample beside the <c>home air</c> line it explains.
    /// </summary>
    internal static class HearthReading
    {
        public static string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "hearths: -";
            int houses = 0, fires = 0, lit = 0, fuelled = 0, planned = 0, noSpot = 0, notResearched = 0, blocked = 0, notWanted = 0;
            var kinds = new SortedDictionary<string, int>();
            var blockReasons = new SortedDictionary<string, int>();
            foreach (Dwelling d in DwellingUtility.DwellingsOn(map))
            {
                if (!d.IsComplete(map) || d.householdId == Pawn_RelationsTracker.None) continue;
                houses++;
                List<IntVec3> spots = d.Spots(DwellingPartKind.HearthSpot).ToList();
                if (spots.Count == 0)
                {
                    noSpot++;
                    continue;
                }
                bool found = false;
                foreach (IntVec3 spot in spots)
                {
                    foreach (Thing t in map.thingGrid.ThingsListAt(spot))
                    {
                        if (t is Blueprint || t is Frame)
                        {
                            planned++;
                            found = true;
                            break;
                        }
                        CompRefuelable? fuel = (t as ThingWithComps)?.GetComp<CompRefuelable>();
                        if (fuel == null || !HomeHeat.IsHearth(t.def)) continue;
                        fires++;
                        found = true;
                        kinds[t.def.defName] = kinds.TryGetValue(t.def.defName, out int k) ? k + 1 : 1;
                        if (FlickUtility.WantsToBeOn(t)) lit++;
                        if (fuel.HasFuel) fuelled++;
                        break;
                    }
                    if (found) break;
                }
                if (found) continue;
                if (!ShelterThingDefOf.Campfire.IsResearchFinished)
                {
                    notResearched++;
                    continue;
                }
                if (!GenConstruct.CanPlaceBlueprintAt(ShelterThingDefOf.Campfire, spots[0], map, out string? why))
                {
                    blocked++;
                    string reason = why ?? "?";
                    blockReasons[reason] = blockReasons.TryGetValue(reason, out int r) ? r + 1 : 1;
                    continue;
                }
                notWanted++;
            }
            string line = "hearths: lived-in houses " + houses + ", with a fire " + fires + " (lit " + lit + ", fuelled " + fuelled + ")"
                + ", planned " + planned + ", none " + (noSpot + notResearched + blocked + notWanted)
                + " (no spot " + noSpot + ", not researched " + notResearched + ", spot taken " + blocked + ", not asked for " + notWanted + ")";
            if (kinds.Count > 0) line += "; kinds " + string.Join(", ", kinds.Select(kv => kv.Key + " " + kv.Value));
            if (blockReasons.Count > 0) line += "; taken by " + string.Join(", ", blockReasons.Select(kv => kv.Key + " " + kv.Value));
            float comfyLow = float.MaxValue, comfyHigh = float.MinValue;
            foreach (Pawn p in settlement.Citizens)
            {
                if (p.Dead) continue;
                float min = TemperatureInjuryUtility.ComfortableTemperatureRange(p).min;
                comfyLow = System.Math.Min(comfyLow, min);
                comfyHigh = System.Math.Max(comfyHigh, min);
            }
            if (comfyLow <= comfyHigh) line += "; citizens comfortable from " + Report.Num(comfyLow, 0) + " to " + Report.Num(comfyHigh, 0) + " C";
            return line;
        }
    }
}
