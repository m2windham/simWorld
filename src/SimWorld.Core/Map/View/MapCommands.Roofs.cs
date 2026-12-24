using System.Collections.Generic;

using SimWorld.Building;

namespace SimWorld.Map.View
{
    /// <summary>
    /// The roof-area half of <see cref="MapCommands"/>: <see cref="SetBuildRoofArea"/> and
    /// <see cref="SetNoRoofArea"/> (RimWorld: <c>Designator_AreaBuildRoof</c> and <c>Designator_AreaNoRoof</c>).
    /// Its own file, the split <c>MapCommands.StandingRules.cs</c> keeps; <see cref="MapCommands.SetSnowClearArea"/>
    /// is the closest sibling. Backlog item 54, from main's #94.
    ///
    /// <para/><b>Why.</b> The settlement roofs every room it closes in (<see cref="AutoBuildRoofAreaSetter"/>), and
    /// until now the player could neither ask for a roof where the builders would not put one (a lean-to over an
    /// open workshop, a porch) nor ask for one to be left off or taken away (a courtyard, a smoke hole, a light
    /// well). Both are ordinary building decisions across every era, from a pit house's smoke hole to an atrium.
    ///
    /// <para/><b>The two areas exclude each other, as RimWorld's two designators do:</b> painting a cell into one
    /// takes it out of the other.
    ///
    /// <para/><b>One refusal: a thick natural roof cannot be painted open.</b> RimWorld refuses it
    /// ("Nothing can remove thick roofs"), and it is a physical fact, not a judgement: no builder lifts a
    /// mountain off a cave, so the order could never be carried out.
    /// </summary>
    public static partial class MapCommands
    {
        /// <summary>
        /// Adds or removes <paramref name="cells"/> from <see cref="AreaManager.BuildRoof"/>: "roof here". Adding
        /// takes the cells out of the no-roof area. Builders roof a cell once something within
        /// <see cref="RoofCollapseUtility.RoofMaxSupportDistance"/> holds it up, felling any tree in the way first.
        ///
        /// <para/>Refuses only: no map open; no cells; a cell off the map. A roof nothing yet holds up is not
        /// refused: it waits for its walls.
        /// </summary>
        public static MapCommandResult SetBuildRoofArea(IReadOnlyList<IntVec3> cells, bool included)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);

            MapCommandResult? boundsBad = ValidateCellsInBounds(cells, map);
            if (boundsBad != null) return boundsBad;

            for (int i = 0; i < cells!.Count; i++)
            {
                map.areaManager.BuildRoof[cells[i]] = included;
                if (included) map.areaManager.NoRoof[cells[i]] = false;
            }

            return MapCommandResult.Done(AreaChanged("Roof area", included, cells.Count));
        }

        /// <summary>
        /// Adds or removes <paramref name="cells"/> from <see cref="AreaManager.NoRoof"/>: "leave this open to the
        /// sky". Adding takes the cells out of the roofing area; builders take down any roof already there
        /// (<see cref="WorkGiver_RemoveRoof"/>) and the settlement will not roof it again.
        ///
        /// <para/>Refuses only: no map open; no cells; a cell off the map; and, when adding, any cell under a
        /// thick natural roof, checked over the whole batch before anything changes. Opening a roof that keeps the
        /// weather off a bedroom is not refused: that choice is the player's.
        /// </summary>
        public static MapCommandResult SetNoRoofArea(IReadOnlyList<IntVec3> cells, bool included)
        {
            SimWorld.Map.Map? map = ResolveMap(out string? mapReason);
            if (map == null) return MapCommandResult.NoMap(mapReason!);

            MapCommandResult? boundsBad = ValidateCellsInBounds(cells, map);
            if (boundsBad != null) return boundsBad;

            if (included)
            {
                for (int i = 0; i < cells!.Count; i++)
                {
                    RoofDef? roof = map.roofGrid.RoofAt(cells[i]);
                    if (roof != null && roof.isThickRoof)
                    {
                        return MapCommandResult.Refused("Mountain roof can't be removed.");
                    }
                }
            }

            for (int i = 0; i < cells!.Count; i++)
            {
                map.areaManager.NoRoof[cells[i]] = included;
                if (included) map.areaManager.BuildRoof[cells[i]] = false;
            }

            return MapCommandResult.Done(AreaChanged("Open sky area", included, cells.Count));
        }

        /// <summary>The result of an area paint: "Roof area: 9 cells added." One shape for every area tool.</summary>
        private static string AreaChanged(string area, bool included, int cells) =>
            area + ": " + Cells(cells) + (included ? " added." : " removed.");
    }
}
