using System.Collections.Generic;
using System.Runtime.CompilerServices;

using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// Delivers material to the walls and doors of houses before anything else (translation: citizen-initiated
    /// construction). RimWorld has no such giver, because its player decides which site gets a short material by
    /// drawing it first or forbidding the rest; here the settlement is the player and draws beds, storage and
    /// houses together, and <see cref="WorkGiver_ConstructDeliverResources"/> takes the nearest site.
    /// <para/>
    /// On a wood-poor map that left houses open for want of one door's wood while the same trees went into
    /// spare beds and storage huts. A house is shelter only once its ring closes: a room with one unroofed cell
    /// is outdoor air (<see cref="RoomTracker"/>). It is an order, not a reserve: whatever the waiting shells
    /// cannot use goes on to the other sites as before, so a blocked or finished shell holds nothing back.
    /// </summary>
    public sealed class WorkGiver_ConstructDeliverResourcesToShells : WorkGiver_ConstructDeliverResources
    {
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            // A map with no blueprint and no frame anywhere has none on a shell either: every spawned thing is in its
            // category's group, and a blueprint's or frame's def is of that category (ConstructionSiteGroupTests pins the
            // second). A late town has no site standing most of the time, and walked every house's walls on every job
            // search to learn it (backlog 120, late-game cost).
            if (map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Count == 0
                && map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).Count == 0)
            {
                yield break;
            }
            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            for (int i = 0; i < dwellings.Count; i++)
            {
                IntVec3[] cells = ShellCells(dwellings[i]);
                for (int c = 0; c < cells.Length; c++)
                {
                    IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cells[c]);
                    for (int t = 0; t < here.Count; t++)
                    {
                        if (here[t] is Blueprint || here[t] is Frame) yield return here[t];
                    }
                }
            }
        }

        /// <summary>
        /// The cells of <paramref name="dwelling"/>'s walls and door, in the order <see cref="Dwelling.Parts"/> gives
        /// them: the parts with the beds left out.
        /// <para/>
        /// Kept per house rather than read from <see cref="Dwelling.Parts"/> on every job search (backlog 120). That walk
        /// visits every cell of the plan, floor included, and counts the plan's bed spots again for each house, for
        /// every house in the town, every time a builder looks for work; a late town of twenty houses paid it some eight
        /// thousand times a game day, for a handful of blueprints. The cells depend on the plan, the footprint and the
        /// facing alone (a house's beds, which do change, are not among them), so the list is rebuilt only when one of
        /// those three is no longer what it was built from, and the walk above yields exactly what it yielded before.
        /// </summary>
        internal static IntVec3[] ShellCells(Dwelling dwelling)
        {
            if (Shells.TryGetValue(dwelling, out ShellPlan? plan)
                && ReferenceEquals(plan.Def, dwelling.def) && plan.Footprint.Equals(dwelling.footprint) && plan.Rot == dwelling.rot)
            {
                return plan.Cells;
            }
            var cells = new List<IntVec3>();
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in dwelling.Parts)
            {
                if (kind != DwellingPartKind.Bed) cells.Add(cell);
            }
            plan = new ShellPlan(dwelling.def, dwelling.footprint, dwelling.rot, cells.ToArray());
            Shells.AddOrUpdate(dwelling, plan);
            return plan.Cells;
        }

        /// <summary>What <see cref="ShellCells"/> was built from, and the cells. Held weakly by the house, so a house
        /// struck off the plan takes its entry with it; nothing here is saved or read by anything but this giver.</summary>
        private sealed class ShellPlan
        {
            public readonly DwellingDef Def;
            public readonly CellRect Footprint;
            public readonly Rot4 Rot;
            public readonly IntVec3[] Cells;

            public ShellPlan(DwellingDef def, CellRect footprint, Rot4 rot, IntVec3[] cells)
            {
                Def = def;
                Footprint = footprint;
                Rot = rot;
                Cells = cells;
            }
        }

        private static readonly ConditionalWeakTable<Dwelling, ShellPlan> Shells = new ConditionalWeakTable<Dwelling, ShellPlan>();
    }
}
