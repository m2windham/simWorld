using System;
using System.Collections.Generic;

using SimWorld.Caravans;
using SimWorld.Economy;

namespace SimWorld.World
{
    /// <summary>
    /// Where a newcomer people can settle: the land within a set number of days' travel of somebody already
    /// living in the world (backlog 13). Measured the way caravans and raids measure a journey — the route cost
    /// of <see cref="SeaLanes.StepCost"/> times <see cref="CaravanTicksPerMoveUtility.DefaultTicksPerMove"/> — so
    /// a newcomer that settles "within ten days" is ten days away by the same reckoning a trader or a war party
    /// uses to reach it.
    /// <para/>
    /// <b>Why.</b> <see cref="EmergenceManager"/> used to site a newcomer at the best-scoring tile anywhere on
    /// the planet. On the worlds the game ships, a town's own landmass is often a few dozen tiles of six hundred,
    /// so a newcomer usually landed on a continent nobody could walk to: there for the chronicle, never met. Real
    /// peoples spread outward from where people already were, along rivers and coasts.
    /// <para/>
    /// One multi-source search from every settlement at once (uniform cost, the same zero-heuristic search
    /// <see cref="WorldPathFinder"/> runs), stopping at <paramref name="maxDays"/>. Holds no state.
    /// </summary>
    public static class MigrationReach
    {
        private const float TicksPerDay = 60000f;

        /// <summary>
        /// Days of travel from the nearest of <paramref name="fromTiles"/> to every land tile within
        /// <paramref name="maxDays"/>, crossing water as <paramref name="reach"/> allows. Water tiles are crossed
        /// but never returned: nobody settles on the sea.
        /// </summary>
        public static Dictionary<int, float> TravelDaysWithin(WorldGrid grid, IEnumerable<int> fromTiles, SeaReach reach, float maxDays)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (fromTiles == null) throw new ArgumentNullException(nameof(fromTiles));

            float daysPerCost = CaravanTicksPerMoveUtility.DefaultTicksPerMove / TicksPerDay;
            var best = new Dictionary<int, float>();
            var open = new SortedSet<(float days, int tile)>(Comparer<(float days, int tile)>.Create((x, y) =>
            {
                int c = x.days.CompareTo(y.days);
                return c != 0 ? c : x.tile.CompareTo(y.tile);
            }));
            foreach (int tile in fromTiles)
            {
                if (tile < 0 || tile >= grid.TilesCount || best.ContainsKey(tile)) continue;
                best[tile] = 0f;
                open.Add((0f, tile));
            }

            var done = new HashSet<int>();
            while (open.Count > 0)
            {
                (float days, int tile) current = open.Min;
                open.Remove(current);
                if (!done.Add(current.tile)) continue;

                foreach (int next in grid.NeighborsOf(current.tile))
                {
                    if (done.Contains(next)) continue;
                    float cost = SeaLanes.StepCost(grid, current.tile, next, reach);
                    if (cost >= WorldPathGrid.ImpassableMovementDifficulty) continue;
                    float days = current.days + cost * daysPerCost;
                    if (days > maxDays) continue;
                    if (best.TryGetValue(next, out float known))
                    {
                        if (days >= known) continue;
                        open.Remove((known, next));
                    }
                    best[next] = days;
                    open.Add((days, next));
                }
            }

            var land = new Dictionary<int, float>();
            foreach (KeyValuePair<int, float> kv in best)
            {
                if (!grid.Tiles[kv.Key].WaterCovered) land[kv.Key] = kv.Value;
            }
            return land;
        }
    }
}
