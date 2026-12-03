using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>What lies loose on the map versus in storage, what is in hands,
    /// how many are hauling right now, and any stack over its limit (backlog item 51: carried things must neither vanish nor pile up on the ground).</summary>
    internal static class GroundReading
    {
        public static string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "ground: -";
            int looseStacks = 0, looseUnits = 0, storedUnits = 0, over = 0;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
            for (int i = 0; i < items.Count; i++)
            {
                Thing t = items[i];
                if (!t.Spawned || t.def.category != ThingCategory.Item || t is Corpse) continue;
                if (t.stackCount > t.def.stackLimit) over++;
                if (HaulAIUtility.IsInValidStorage(t)) storedUnits += t.stackCount;
                else { looseStacks++; looseUnits += t.stackCount; }
            }
            int carrying = 0, hauling = 0;
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i].carryTracker?.CarriedThing != null) carrying++;
                if (pawns[i].jobs?.curJob?.def == JobDefOf.HaulToCell) hauling++;
            }
            return "ground: loose " + looseStacks + " stacks / " + looseUnits + " units; stored " + storedUnits
                + " units; in hand " + carrying + "; hauling " + hauling + "; over limit " + over;
        }
    }
}
