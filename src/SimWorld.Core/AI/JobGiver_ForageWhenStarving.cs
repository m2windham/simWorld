using System.Collections.Generic;
using SimWorld.Building;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// A starving citizen with nothing to eat goes and picks something that grows. Sits in the starving tier of
    /// <c>ThinkTrees_Humanlike.xml</c>, after <see cref="JobGiver_GetFood"/>, so it is asked only when there is no
    /// food item a citizen can reach and reserve.
    ///
    /// <para/><b>Not RimWorld, and why.</b> RimWorld has no such node: a colonist whose player has switched off every
    /// food job wanders until malnutrition kills them, because there the player is watching and is expected to
    /// notice. In this port the player sets work for a whole people across eras and is often looking at another
    /// scale. A player-intervention run (bot 304, world r3d) put every citizen on one non-food job and the whole
    /// settlement starved beside a ripe berry patch. A person does not starve beside berries because nobody told
    /// them to pick them; the work settings say what a citizen does with their day, not whether they eat.
    ///
    /// <para/><b>Why only when starving.</b> Hunger short of starving is still the player's decision to make:
    /// who forages, who farms, who hunts, and what it costs to leave those jobs undone. A citizen who has to
    /// forage for themselves has already spent their food margin and lost a day's work to it, so the cost of
    /// neglecting food stays real (CLAUDE.md: a cost the player can shrug off is not a decision). What it
    /// removes is only the death that no sensible person would let happen to themselves.
    ///
    /// <para/><b>What counts.</b> Any plant harvestable now whose harvest is food, wild or in a field (a starving
    /// person eats from their own crop), never a tree. Nearest first, ties broken by thing id, so the choice is a
    /// pure function of the map. The job is <see cref="ForageJobDefOf.Forage"/>, the same harvest the forage work
    /// gives; the food it drops is then picked up by <see cref="JobGiver_GetFood"/> on the next think.
    /// </summary>
    public sealed class JobGiver_ForageWhenStarving : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null || pawn.needs.food == null) return null;

            Plant? best = null;
            float bestDist = float.MaxValue;
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant plant) || !IsFoodToPick(plant)) continue;
                float dist = (plant.Position - pawn.Position).LengthHorizontalSquared;
                if (dist > bestDist) continue;
                if (dist == bestDist && best != null && plant.thingIDNumber > best.thingIDNumber) continue;
                if (!map.reservationManager.CanReserve(pawn, plant)) continue;
                if (!Reachability.CanReach(pawn, plant, PathEndMode.Touch)) continue;
                best = plant;
                bestDist = dist;
            }
            return best != null ? new Job(ForageJobDefOf.Forage, best) : null;
        }

        private static bool IsFoodToPick(Plant plant)
        {
            if (!plant.Spawned || !plant.HarvestableNow) return false;
            var props = plant.def.plant!;
            if (props.IsTree) return false;
            return props.harvestedThingDef != null && props.harvestedThingDef.IsNutritionGivingIngestible;
        }
    }
}
