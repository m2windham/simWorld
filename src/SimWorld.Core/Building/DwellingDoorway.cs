using System.Collections.Generic;

using SimWorld.Map;

namespace SimWorld.Building
{
    /// <summary>
    /// <b>A house is not planned with its door against a wall.</b> The cell just outside a house's door must be open
    /// ground the town can walk on, and no other house may be planned over it.
    /// <para/>
    /// <b>The problem it solves.</b> Chaotic seed 101, day 116: Tarn, 22, starved to death in his own house beside 57
    /// stacks of food. The plot check looked only at the house's own footprint, and the cell outside its one door held a
    /// wall of the ruin the map was made with. When the last wall went up with him inside, the house was sealed: he
    /// could reach no food, and nobody could reach him to bring any. Backlog 98/106 asked why people starve with
    /// thousands of meals in store; this is one way, and it can take a child as easily as an adult.
    /// <para/>
    /// <b>Real-life analogue.</b> Nobody builds a house whose doorway opens onto a wall; a builder pacing out the plot
    /// steps through the doorway first. A town that found an old wall there would set the door in another face or build
    /// on the next plot, which is what the planner now does (the plot is passed over).
    /// <para/>
    /// Every era: a doorway is a doorway from the pit house to the tower block.
    /// </summary>
    public static class DwellingDoorway
    {
        /// <summary>The cells just outside <paramref name="dwelling"/>'s outer doors: each door's side neighbours that
        /// lie off the footprint. A door between two rooms of the same house has none.</summary>
        public static IEnumerable<IntVec3> DoorFronts(Dwelling dwelling)
        {
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in dwelling.Parts)
            {
                if (kind != DwellingPartKind.Door) continue;
                for (int i = 0; i < GenAdj.CardinalDirections.Length; i++)
                {
                    IntVec3 front = cell + GenAdj.CardinalDirections[i];
                    if (!dwelling.footprint.Contains(front)) yield return front;
                }
            }
        }

        /// <summary>
        /// Whether <paramref name="dwelling"/>, planned on <paramref name="map"/>, has an outer door that opens onto
        /// walkable ground with nothing built on it and no other house planned over it. A house with no outer door at
        /// all is not judged here. <paramref name="clearing"/> is a house coming down to make room (renewal in place):
        /// its ground counts as clear.
        /// </summary>
        public static bool OpensOntoOpenGround(Map.Map map, Dwelling dwelling, Dwelling? clearing = null)
        {
            IReadOnlyList<Dwelling> others = DwellingUtility.DwellingsOn(map);
            bool anyFront = false;
            foreach (IntVec3 front in DoorFronts(dwelling))
            {
                anyFront = true;
                if (!GenGrid.InBounds(front, map)) continue;
                bool clears = clearing != null && clearing.footprint.Contains(front);
                if (!clears && (!map.pathGrid.Walkable(front) || map.edificeGrid[front] != null)) continue;
                if (UnderAnotherHouse(others, front, dwelling, clearing)) continue;
                return true;
            }
            return !anyFront;
        }

        /// <summary>Whether <paramref name="footprint"/> would cover the ground outside a door of a house already
        /// planned on <paramref name="map"/> (other than <paramref name="clearing"/>, which is coming down).</summary>
        public static bool CoversADoorway(Map.Map map, CellRect footprint, Dwelling? clearing = null)
        {
            IReadOnlyList<Dwelling> others = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < others.Count; i++)
            {
                if (ReferenceEquals(others[i], clearing)) continue;
                foreach (IntVec3 front in DoorFronts(others[i]))
                {
                    if (footprint.Contains(front)) return true;
                }
            }
            return false;
        }

        private static bool UnderAnotherHouse(IReadOnlyList<Dwelling> others, IntVec3 cell, Dwelling self, Dwelling? clearing)
        {
            for (int i = 0; i < others.Count; i++)
            {
                if (ReferenceEquals(others[i], self) || ReferenceEquals(others[i], clearing)) continue;
                if (others[i].footprint.Contains(cell)) return true;
            }
            return false;
        }
    }
}
