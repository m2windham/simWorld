using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// Whether raising a frame would close the last way out of a small pocket of ground with somebody in it: the
    /// other half of <see cref="GenConstruct.FirstBlockingPawn"/>. That one keeps a frame from going up <i>on</i> a
    /// pawn; this keeps one from going up across the mouth of a dead end a pawn is standing in.
    /// <para/>
    /// <b>The defect this closes.</b> A frame of an impassable building is itself impassable, so a wall raised across
    /// the only opening of a hollow walls in whoever is inside. On the 2026-11-29 arcs (seed 2024, a band of 20) a
    /// four-year-old was playing in an 81-cell hollow of limestone when the back wall of a new house went up across
    /// its mouth. Nobody on the map could reach the child and the child could reach nothing: 289 of the map's 291
    /// meals were out of reach. The child cleaned and sowed and slept in the hollow for eleven days with three
    /// thousand meals in store, and died of malnutrition on day 304.
    /// <para/>
    /// <b>Translation.</b> RimWorld has no such check (recalled): a player who walls a colonist into a cave sees it and
    /// knocks the wall down. Here the settlement places its own walls and nobody is watching, so the builders wait, as
    /// they already wait for a pawn standing on a blueprint, and raise the wall once the pocket is empty. A pawn shut in
    /// goes hungry within the day and walks out to eat, so the wait is short.
    /// <para/>
    /// <b>Doors are exempt.</b> A door's frame is impassable here too, but it becomes a way through once finished, so a
    /// door going up last in a ring shuts nobody in for good; holding it back while anybody was inside would stall
    /// every house whose door is the last thing built around a sleeping household.
    /// <para/>
    /// <b>How big a pocket.</b> Only ground that is shut in <i>and</i> small: the search from each side of the frame
    /// gives up at <see cref="MaxPocketCells"/> cells and counts the side as open. A walled town with no door yet is
    /// larger than that and is never held up by this; a hollow, a nook between two houses or a dead-end corridor is
    /// smaller. Movement is counted on the four cardinal steps only, so a gap a pawn could perhaps squeeze through
    /// diagonally counts as shut: this errs towards waiting, never towards walling somebody in.
    /// </summary>
    public static class SealedPocket
    {
        /// <summary>Largest shut-in area that is searched for people. SimWorld's own figure: a few houses' worth of
        /// ground, well above the 81-cell hollow that was measured and below the interior of a settlement's ring.</summary>
        public const int MaxPocketCells = 1024;

        /// <summary>
        /// A pawn of <paramref name="blueprint"/>'s own people (or any person) standing in ground that would be shut
        /// off from the rest of the map once <paramref name="blueprint"/>'s frame went up; null when nobody would be.
        /// The delivering pawn is not exempt: a hauler delivering from inside the hollow would wall itself in.
        /// </summary>
        public static Pawn? FirstPawnSealedIn(Blueprint blueprint)
        {
            Map.Map? map = blueprint.Map;
            ThingDef entity = blueprint.EntityToBuild;
            if (map == null || entity.passability != Traversability.Impassable) return null;
            if (entity.thingClass != null && typeof(Door).IsAssignableFrom(entity.thingClass)) return null;

            CellRect footprint = GenAdj.OccupiedRect(blueprint.Position, blueprint.Rotation, entity.size);

            // The walkable cells around the footprint, in groups that touch each other without crossing it. One group
            // means the frame cannot cut anything off; the common case, answered without a search.
            List<List<IntVec3>> sides = Sides(map, footprint);
            if (sides.Count < 2) return null;

            var reachedFrom = new Dictionary<IntVec3, int>();
            var pockets = new List<List<IntVec3>>();
            bool anyOpen = false;
            for (int s = 0; s < sides.Count; s++)
            {
                if (reachedFrom.ContainsKey(sides[s][0])) continue; // already joined to an open side
                if (pockets.Exists(p => p.Contains(sides[s][0]))) continue; // the same pocket as an earlier side
                if (Search(map, footprint, sides[s][0], s, reachedFrom, out List<IntVec3> pocket)) anyOpen = true;
                else pockets.Add(pocket);
            }
            // Ground that was already shut in on every side is not this frame's doing.
            if (!anyOpen) return null;
            foreach (List<IntVec3> pocket in pockets)
            {
                for (int i = 0; i < pocket.Count; i++)
                {
                    IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(pocket[i]);
                    for (int k = 0; k < here.Count; k++)
                    {
                        if (here[k] is Pawn p && !p.Dead && Counts(p, blueprint)) return p;
                    }
                }
            }
            return null;
        }

        private static bool Counts(Pawn p, Blueprint blueprint) =>
            p.RaceProps.Humanlike || (p.Faction != null && ReferenceEquals(p.Faction, blueprint.Faction));

        /// <summary>Flood from <paramref name="start"/> over walkable ground, not through the footprint. True when the
        /// side is open: the search reached the map's edge, passed <see cref="MaxPocketCells"/>, or ran into a side an
        /// earlier search already found open. False with the pocket's cells when it is shut in.</summary>
        private static bool Search(Map.Map map, CellRect footprint, IntVec3 start, int side,
            Dictionary<IntVec3, int> reachedFrom, out List<IntVec3> pocket)
        {
            pocket = new List<IntVec3>();
            var seen = new HashSet<IntVec3> { start };
            var open = new Queue<IntVec3>();
            open.Enqueue(start);
            bool escaped = false;
            while (open.Count > 0)
            {
                IntVec3 c = open.Dequeue();
                pocket.Add(c);
                if (pocket.Count > MaxPocketCells) { escaped = true; break; }
                if (c.x == 0 || c.z == 0 || c.x == map.Size.x - 1 || c.z == map.Size.z - 1) { escaped = true; break; }
                if (reachedFrom.TryGetValue(c, out int earlier) && earlier != side) { escaped = true; break; }
                for (int d = 0; d < 4; d++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[d];
                    if (footprint.Contains(n) || !map.pathGrid.Walkable(n) || !seen.Add(n)) continue;
                    open.Enqueue(n);
                }
            }
            // Everything this search touched is one piece of ground: an open piece if it escaped. Recording it lets a
            // later side that runs into it stop at once.
            if (escaped)
            {
                foreach (IntVec3 c in seen) reachedFrom.TryAdd(c, side);
                return true;
            }
            return false;
        }

        /// <summary>The walkable cells of the ring around <paramref name="footprint"/>, grouped by cardinal adjacency
        /// along the ring.</summary>
        private static List<List<IntVec3>> Sides(Map.Map map, CellRect footprint)
        {
            CellRect ring = footprint.ExpandedBy(1);
            var cells = new List<IntVec3>();
            foreach (IntVec3 c in ring.Cells)
            {
                if (!footprint.Contains(c) && GenGrid.InBounds(c, map) && map.pathGrid.Walkable(c)) cells.Add(c);
            }
            var groups = new List<List<IntVec3>>();
            var placed = new HashSet<IntVec3>();
            foreach (IntVec3 first in cells)
            {
                if (!placed.Add(first)) continue;
                var group = new List<IntVec3> { first };
                for (int i = 0; i < group.Count; i++)
                {
                    for (int d = 0; d < 4; d++)
                    {
                        IntVec3 n = group[i] + GenAdj.CardinalDirections[d];
                        if (cells.Contains(n) && placed.Add(n)) group.Add(n);
                    }
                }
                groups.Add(group);
            }
            return groups;
        }
    }
}
