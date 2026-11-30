using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Finds a wild animal worth hunting and issues the <c>Hunt</c> job (RimWorld:
    /// <c>RimWorld.WorkGiver_HunterHunt</c>). Wires the <c>Hunt</c> <see cref="WorkGiverDef"/>'s
    /// <c>giverClass</c> in <c>WorkGivers.xml</c>, which until now fell back to the empty
    /// <see cref="WorkGiver_Pending"/> — the work type appeared in every pawn's priority grid and could never
    /// produce a job.
    /// <para/>
    /// <b>The one predicate that could not be ported.</b> RimWorld scans animals carrying
    /// <c>Designation.Hunt</c>. This codebase had no Designation system when this was ported (it now has one,
    /// for Mine only), so what replaces it is
    /// <see cref="HuntingInitiative"/>: the settlement hunts while it is short of food and stops when it is
    /// not. See that class for the whole argument, including why copying <see cref="WorkGiver_Miner"/>'s
    /// "just do all of it" translation would have been wrong here.
    /// <para/>
    /// <b>Ordering against taming — this doc was wrong, and the measurement is what corrected it.</b> It used
    /// to read: "<c>Handling</c> (naturalPriority 950) outranks <c>Hunting</c> (850) in content, so a pawn who
    /// could either tame or hunt the same animal tames it — which is the right way round and needed no
    /// special-casing here." The ordering claim is true and the conclusion was not. With
    /// <see cref="WorkGiver_TameAnimals"/> gated on nothing at all, <i>every</i> wild animal was
    /// higher-priority work unconditionally, so this giver was never reached: twelve in-game days on a
    /// founded settlement produced sixty-six tamings and zero hunts, and the animal population was not hunted
    /// flat, it was tamed flat. What "the right way round" needs is that the two verbs are never both on at
    /// once, and nothing said so.
    /// <para/>
    /// <see cref="TamingInitiative"/> says it now, on the taming side and in terms of the same food figure
    /// this giver reads: <b>while the settlement is short of food, an animal on its land is meat rather than
    /// livestock</b>, so the Handling giver skips and this one runs. Note what did <i>not</i> change —
    /// no <c>naturalPriority</c> anywhere. Handling still outranks Hunting exactly as RimWorld's content
    /// says, which is why this is a missing predicate rather than a priority tweak.
    /// </summary>
    public sealed class WorkGiver_Hunt : WorkGiver_Scanner
    {
        /// <summary>The hunter closes to weapon range itself inside <see cref="JobDriver_Hunt"/> (prey moves,
        /// so a single path computed up front would be stale on arrival); <see cref="Touch"/> is what the
        /// reachability test in <see cref="HasJobOnThing"/> asks for, and the worst case the driver may have
        /// to walk.</summary>
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        /// <summary>
        /// Cheap refusals before any scan, cheapest first: no map, no ranged weapon (RimWorld's own
        /// <see cref="HuntUtility.HasHuntingWeapon"/> gate), violence disabled (RimWorld checks this too;
        /// <see cref="Pawn_WorkSettings"/> already zeroes the whole Hunting work type for such a pawn, so this
        /// is belt-and-braces rather than the only guard), and finally the food gate — the map-and-ledger
        /// walk, kept last so it is only paid by a pawn who could actually hunt — and beside it the hide gate
        /// (<see cref="LeatherHunting.WantsLeather(Map.Map)"/>): the tailor's leather bills send hunters out too.
        /// </summary>
        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return true;
            if (!HuntUtility.HasHuntingWeapon(pawn)) return true;
            if (pawn.WorkTagIsDisabled(WorkTags.Violent)) return true;
            // The hunter's mandate is the order to hunt every animal worth the arrow, as if each one carried a
            // painted hunt mark (RimWorld's Designation.Hunt driving WorkGiver_HunterHunt): it opens the food gate
            // and the player's "only hunt what I mark" rule alike.
            if (God.EdictWorkUtility.Demands(pawn, def.workType)) return false;
            // The player's standing rule "only hunt what I mark" (DesignationManager.SettlementInitiativeOn);
            // the marked animals are WorkGiver_HunterHunt's either way.
            if (!map.designationManager.SettlementInitiativeOn(Designations.PlayerDesignationDefOf.Hunt)) return true;
            // Hides as well as meat: the tailor's standing leather bills open the gate too (LeatherHunting).
            return !HuntingInitiative.WantsMeat(map) && !LeatherHunting.WantsLeather(map);
        }

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            // Out for hides alone, an animal with no hide is not worth the arrow.
            bool hidesOnly = !HuntingInitiative.WantsMeat(map);
            IReadOnlyList<Thing> pawnsOnMap = map.listerThings.ThingsInGroup(ThingRequestGroup.Pawn);
            for (int i = 0; i < pawnsOnMap.Count; i++)
            {
                if (pawnsOnMap[i] is Pawn animal && HuntUtility.IsHuntableAnimal(animal)
                    && (!hidesOnly || LeatherHunting.YieldsLeather(animal))) yield return animal;
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn animal) || !HuntUtility.IsHuntableAnimal(animal)) return false;
            if (ReferenceEquals(animal, pawn)) return false;
            // An animal the player marked for taming is not the settlement's meat.
            if (pawn.Map!.designationManager.HasPlayerDesignationOn(animal, Designations.PlayerDesignationDefOf.Tame)) return false;
            if (!HuntUtility.IsSafeToHunt(pawn, animal)) return false;
            if (!Reachability.CanReach(pawn, animal, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, animal);
        }

        /// <summary>RimWorld: <c>WorkGiver_HunterHunt.JobOnThing</c>, a bare hunt job. A chase after fleeing
        /// prey cannot run forever because the driver gives up after <see cref="JobDriver_Hunt.MaxHuntTicks"/>.</summary>
        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            new Job(HuntingDefOf.Hunt, thing);
    }
}
