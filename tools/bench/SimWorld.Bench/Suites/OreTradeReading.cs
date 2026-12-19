using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.World;
using SimWorld.World.Siting;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Why the town does or does not buy ore (<see cref="MetalImport"/>): whether it can send caravans, what it is
    /// short of, and for each such ore how many settlements hold some, how many of those are at war with it, how
    /// many have a route, the supplier it would pick, and what it has to pay with. Reads only; buys nothing.
    /// </summary>
    internal static class OreTradeReading
    {
        /// <summary>Whether the town can reach anyone over land: the tiles a caravan could walk to from its own,
        /// the settlements on them, and the home tile's terrain.</summary>
        public static string RoutesLine(SimWorld.World.Settlement town)
        {
            WorldGrid? grid = Sim.Find.World?.grid;
            if (grid == null) return "routes: no world";
            Tile home = grid.Tiles[town.tile];
            var seen = new HashSet<int> { town.tile };
            var queue = new Queue<int>();
            queue.Enqueue(town.tile);
            while (queue.Count > 0)
            {
                int t = queue.Dequeue();
                foreach (int n in grid.NeighborsOf(t))
                {
                    if (seen.Contains(n)) continue;
                    if (Caravans.WorldPathGrid.MovementCostBetween(grid, t, n) >= Caravans.WorldPathGrid.ImpassableMovementDifficulty) continue;
                    seen.Add(n);
                    queue.Enqueue(n);
                }
            }
            int settlements = 0, reachable = 0, blockedHome = 0;
            foreach (SimWorld.World.Settlement s in Sim.Find.World!.Settlements)
            {
                if (ReferenceEquals(s, town)) continue;
                settlements++;
                if (seen.Contains(s.tile)) reachable++;
                else if (Caravans.WorldPathGrid.CalculatedMovementDifficultyAt(grid.Tiles[s.tile]) >= Caravans.WorldPathGrid.ImpassableMovementDifficulty) blockedHome++;
            }
            int impassableNeighbours = 0, waterNeighbours = 0, neighbours = 0;
            foreach (int n in grid.NeighborsOf(town.tile))
            {
                neighbours++;
                Tile nt = grid.Tiles[n];
                if (nt.WaterCovered) waterNeighbours++;
                else if (Caravans.WorldPathGrid.CalculatedMovementDifficultyAt(nt) >= Caravans.WorldPathGrid.ImpassableMovementDifficulty) impassableNeighbours++;
            }
            return "routes: home tile " + town.tile + " " + (home.biome?.defName ?? "-") + " " + home.hilliness
                + ", neighbours " + neighbours + " (water " + waterNeighbours + ", impassable " + impassableNeighbours + ")"
                + ", tiles reachable " + seen.Count + " of " + grid.Tiles.Count
                + ", settlements reachable " + reachable + " of " + settlements + " (on impassable tiles " + blockedHome + ")"
                + "; deposits " + Deposits(home) + "; coal tiles " + CoalTiles(grid, seen);
        }

        // The home tile's deposits that read above nothing, two places (backlog 32: does this town sit on coal?).
        private static string Deposits(Tile tile)
        {
            var parts = new List<string>();
            foreach (DepositDef def in DefDatabase<DepositDef>.AllDefsListForReading)
            {
                float m = tile.DepositMagnitude(def);
                if (m > 0.005f) parts.Add(def.defName + " " + m.ToString("0.00", CultureInfo.InvariantCulture));
            }
            return parts.Count == 0 ? "none" : string.Join(" ", parts);
        }

        // Land tiles carrying a coal deposit at CoalSupply's local floor: in the world, and among those reachable.
        private static string CoalTiles(WorldGrid grid, HashSet<int> seen)
        {
            int all = 0, reach = 0;
            for (int i = 0; i < grid.Tiles.Count; i++)
            {
                if (grid.Tiles[i].DepositMagnitude(DepositDefOf.Coal) < CoalSupply.LocalCoalFloor) continue;
                all++;
                if (seen.Contains(i)) reach++;
            }
            return all + " (reachable " + reach + ")";
        }

        public static string Line(SimWorld.World.Settlement town)
        {
            var sb = new StringBuilder("ore trade: ");
            Map.Map? map = town.InteriorMap;
            if (map == null) return sb.Append("no map").ToString();
            sb.Append(MetalImport.CanTrade() ? "caravans" : "no pack animals");
            sb.Append(", silver ").Append(town.StoreCountOf(EconomyThingDefOf.Silver))
                .Append(", food to spare worth ").Append(MetalImport.SurplusFoodValue(town, map).ToString("0", CultureInfo.InvariantCulture))
                .Append(" (held ").Append(AI.HuntingInitiative.NutritionAvailable(town, map).ToString("0", CultureInfo.InvariantCulture))
                .Append(", ledger ").Append(SettlementLarder.StoredNutrition(town).ToString("0", CultureInfo.InvariantCulture))
                .Append(", kept back ").Append(MetalImport.FoodReserve(town, map).ToString("0", CultureInfo.InvariantCulture))
                .Append("; sowing stops at ").Append(Building.FarmingInitiative.DaysOfFoodWantedNow(map).ToString("0.0", CultureInfo.InvariantCulture)).Append(" days)");
            WorldGrid? grid = Sim.Find.World?.grid;
            if (grid == null) return sb.Append(", no world").ToString();
            List<(ThingDef Ore, int Short)> shorts = AI.ProspectingInitiative.OreShortfalls(town, map, MetalImportTuning.LoadBatches);
            if (shorts.Count == 0) return sb.Append(", short of nothing").ToString();
            foreach ((ThingDef ore, int shortBy) in shorts)
            {
                int holders = 0, atWar = 0, routed = 0;
                foreach (SimWorld.World.Settlement s in Sim.Find.World!.Settlements)
                {
                    if (ReferenceEquals(s, town)) continue;
                    bool has = s.StoreCountOf(ore) > 0
                        || (s.tile >= 0 && s.tile < grid.Tiles.Count
                            && SiteScorer.BestNearbyMagnitude(grid, s.tile, DepositDefOf.Ore) >= MetalImportTuning.SupplierOreFloor);
                    if (!has) continue;
                    holders++;
                    if (town.faction != null && s.faction != null && town.faction.WarWith(s.faction)) { atWar++; continue; }
                    if (TradeRouteUtility.Evaluate(grid, town.tile, s.tile).HasRoute) routed++;
                }
                SimWorld.World.Settlement? pick = MetalImport.CheapestSupplier(grid, town, ore, out TradeRouteAccess route);
                sb.Append("; ").Append(ore.defName).Append(" short ").Append(shortBy)
                    .Append(": holders ").Append(holders).Append(", at war ").Append(atWar).Append(", routed ").Append(routed);
                if (pick != null)
                    sb.Append(", pick ").Append(pick.name).Append(" at ")
                        .Append(route.UnitCostFor(ore).ToString("0.0", CultureInfo.InvariantCulture)).Append(" each");
            }
            return sb.ToString();
        }
    }
}
