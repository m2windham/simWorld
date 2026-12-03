using System;
using System.Collections.Generic;

using SimWorld.Caravans;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>How far onto the water the town's goods can go.</summary>
    public enum SeaReach
    {
        /// <summary>Overland only: water closes the route, as it closes a caravan's.</summary>
        None,

        /// <summary>Along a coast: a water tile that borders land. <c>Sailing</c>: "rivers and coastlines become
        /// roads".</summary>
        Coastal,

        /// <summary>Across open water. <c>Navigation</c>: "find a coast without ever seeing it first".</summary>
        Open,
    }

    /// <summary>The numbers <see cref="SeaLanes"/> runs on.</summary>
    public static class SeaLanesTuning
    {
        /// <summary>
        /// Route cost of one world tile of water, in the units of <see cref="WorldPathGrid.MovementCostBetween"/>,
        /// where the cheapest land tile costs 1 plus its biome's difficulty. Not sourced as a value: the shape is
        /// that a hold carries goods far more cheaply than a pack train (Diocletian's price edict of 301 puts land
        /// carriage at tens of times the sea rate), so a tile of sea is priced below any tile of land. Half a flat
        /// tile is a deliberately mild reading of that, so a sea leg never makes a far supplier free.
        /// </summary>
        public const float WaterTileCost = 0.5f;
    }

    /// <summary>
    /// Trade by water. <see cref="TradeRouteUtility"/>, <see cref="CoalSupply"/> and through them
    /// <see cref="MetalImport"/> found their routes on foot, so water closed them: a town founded on an island
    /// could learn <c>Sailing</c> and <c>Navigation</c> and still never buy a load of ore from the coast across
    /// the strait. Seed 99's arc town sits on a one-tile island with water on all six sides, reached no other
    /// settlement of 36, and spent its last 270 days of the Industrial age with its bloomery idle and its grid
    /// unbuilt for want of iron ore, while 21 settlements with ore were at peace with it. Seeds 7 and 20 are
    /// cut off the same way.
    /// <para/>
    /// <b>Real life is the blueprint.</b> Islands are where sea trade began: Bronze Age Cyprus shipped copper
    /// across the eastern Mediterranean, tin crossed from Britain, and Minoan Crete lived by its ships. So the
    /// research the town already holds opens the water: <c>Sailing</c> (Bronze) lets goods hug a coast, any
    /// water tile that borders land; <c>Navigation</c> (Classical) lets them cross open water. A ship needs a
    /// shore, so the town and its trading partner each stand on land and the land legs cost what they always
    /// did. Water is priced at <see cref="SeaLanesTuning.WaterTileCost"/> a tile, below any land tile.
    /// <para/>
    /// <b>Translated, not ported.</b> RimWorld has no settlement-to-settlement trade and its caravans never cross
    /// water. The <see cref="Caravan"/> on the world map still walks; this changes what a trade route can reach,
    /// not where a band of people can go on foot. Holds no state: the reach is read fresh from research.
    /// </summary>
    public static class SeaLanes
    {
        /// <summary>The reach the town's research gives now: <c>Navigation</c> open water, <c>Sailing</c> coasts,
        /// otherwise none.</summary>
        public static SeaReach ReachNow()
        {
            ResearchManager? research = Find.ResearchManager;
            if (research == null) return SeaReach.None;
            if (Finished(research, "Navigation")) return SeaReach.Open;
            if (Finished(research, "Sailing")) return SeaReach.Coastal;
            return SeaReach.None;
        }

        private static bool Finished(ResearchManager research, string defName)
        {
            ResearchProjectDef? def = Defs.DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName);
            return def != null && research.IsFinished(def);
        }

        /// <summary>
        /// Cost of a step from <paramref name="fromTile"/> into <paramref name="toTile"/> for goods with
        /// <paramref name="reach"/>: a land tile costs what it costs a caravan; a water tile costs
        /// <see cref="SeaLanesTuning.WaterTileCost"/> where the reach allows it and is closed otherwise.
        /// </summary>
        public static float StepCost(WorldGrid grid, int fromTile, int toTile, SeaReach reach)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            Tile to = grid.Tiles[toTile];
            if (!to.WaterCovered || reach == SeaReach.None) return WorldPathGrid.MovementCostBetween(grid, fromTile, toTile);
            if (reach == SeaReach.Open || BordersLand(grid, toTile)) return SeaLanesTuning.WaterTileCost;
            return WorldPathGrid.ImpassableMovementDifficulty;
        }

        /// <summary>Whether the water tile has any land tile beside it: a coast a ship can keep in sight.</summary>
        public static bool BordersLand(WorldGrid grid, int tile)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            IReadOnlyList<int> neighbours = grid.NeighborsOf(tile);
            for (int i = 0; i < neighbours.Count; i++)
            {
                if (!grid.Tiles[neighbours[i]].WaterCovered) return true;
            }
            return false;
        }

        /// <summary>
        /// The cheapest route for goods between two tiles with <paramref name="reach"/>, and its total cost.
        /// False when none exists. Identical to the caravan's own route when <paramref name="reach"/> is
        /// <see cref="SeaReach.None"/>.
        /// </summary>
        public static bool TryRoute(WorldGrid grid, int fromTile, int toTile, SeaReach reach, out float cost)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            cost = 0f;
            if (fromTile == toTile) return true;
            // Nobody keeps a market on the water: both ends are a shore, whatever the reach.
            if (grid.Tiles[fromTile].WaterCovered || grid.Tiles[toTile].WaterCovered) return false;
            if (!WorldPathFinder.FindPath(grid, fromTile, toTile, (a, b) => StepCost(grid, a, b, reach), out List<int> path) || path.Count < 2)
            {
                return false;
            }
            for (int i = 0; i < path.Count - 1; i++) cost += StepCost(grid, path[i], path[i + 1], reach);
            return true;
        }
    }
}
