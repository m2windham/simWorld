using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// What the wild gives the town and what its fires hold (regrowth lane): trees and berry bushes on the map and
    /// how many of them a citizen can walk to, scrub likewise, any growing zone sown with trees, and the wood-burning
    /// fires (how many, how many lit, how many lit and empty, the fuel they hold against their tanks). Printed once
    /// per <see cref="ArcSuite"/> sample, so a late arc shows whether the reachable wild ran out.
    /// </summary>
    internal static class WildReading
    {
        public static string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "wild: (settlement has no map)";
            IntVec3? band = SettlementReach.BandCell(map);

            List<Plant> trees = Plants(map, p => p.def.plant?.IsTree == true);
            List<Plant> berries = Plants(map, p => p.def == WildFoodDefOf.Plant_Berry);
            List<Plant> scrub = Plants(map, p => p.def == WildPlantDefOf.WildPlant);
            List<Plant> treesInReach = trees.Where(t => SettlementReach.CanReach(map, band, t.Position)).ToList();
            List<Plant> berriesInReach = berries.Where(b => SettlementReach.CanReach(map, band, b.Position)).ToList();

            int farmCells = 0, farmSown = 0;
            string farmTree = "";
            foreach (Zone zone in map.zoneManager.AllZones)
            {
                if (zone is not Zone_Growing growing || growing.plantDefToGrow?.plant?.IsTree != true) continue;
                farmCells += growing.CellCount;
                farmTree = growing.plantDefToGrow.label ?? growing.plantDefToGrow.defName;
                farmSown += growing.Cells.Count(c => map.thingGrid.ThingsListAt(c).Any(t => t.def == growing.plantDefToGrow));
            }

            ThingDef log = DefDatabase<ThingDef>.GetNamed("WoodLog");
            int fires = 0, lit = 0, litEmpty = 0;
            float fuel = 0f, tanks = 0f;
            foreach (Thing b in map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
            {
                CompRefuelable? refuel = (b as ThingWithComps)?.GetComp<CompRefuelable>();
                if (refuel == null || !refuel.Props.fuelFilter.Allows(log)) continue;
                fires++;
                fuel += refuel.Fuel;
                tanks += refuel.TargetFuelLevel;
                if (!FlickUtility.WantsToBeOn(b)) continue;
                lit++;
                if (!refuel.HasFuel) litEmpty++;
            }

            return "wild: trees " + trees.Count + " (in reach " + treesInReach.Count + ", fellable " + treesInReach.Count(t => t.HarvestableNow)
                + "), berries " + berries.Count + " (in reach " + berriesInReach.Count + ", ripe " + berriesInReach.Count(b => b.HarvestableNow)
                + "), scrub " + scrub.Count + " (in reach " + scrub.Count(s => SettlementReach.CanReach(map, band, s.Position))
                + "); tree farm " + farmSown + "/" + farmCells + (farmTree.Length > 0 ? " " + farmTree : "")
                + "; species " + Species(trees) + "; wood fires " + fires + ", lit " + lit + ", lit and empty " + litEmpty
                + ", fuel " + Report.Num(fuel, 0) + "/" + Report.Num(tanks, 0);
        }

        /// <summary>The trees by species, commonest first (trees lane: each land grows its own).</summary>
        private static string Species(List<Plant> trees) =>
            trees.Count == 0 ? "none" : string.Join(", ", trees.GroupBy(t => t.def.defName.Replace("Plant_Tree", ""))
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, System.StringComparer.Ordinal).Select(g => g.Key + " " + g.Count()));

        private static List<Plant> Plants(Map.Map map, System.Func<Plant, bool> which) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).OfType<Plant>().Where(p => p.Spawned && which(p)).ToList();
    }
}
