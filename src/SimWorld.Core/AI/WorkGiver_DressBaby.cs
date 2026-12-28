using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Wraps a baby in a spare garment from the stores when it has nothing on where that garment goes (backlog 94,
    /// Dec 28). Anyone grown does it, as anyone grown keeps a cold baby warm (<see cref="WorkGiver_KeepChildWarm"/>).
    /// <para/>
    /// <b>Why.</b> A baby cannot walk to a spare and put it on (<see cref="JobGiver_OptimizeApparel"/>), and the only
    /// carer who dressed anybody (<see cref="WorkGiver_DressPatient"/>) swapped out worn pieces, never added one. So
    /// every baby born in the settlement went naked until it could walk, while the tailor made a shirt for it (the
    /// outfitting count includes babies) that nobody ever put on. In the hands-off 600-day run on seed 99 the babies
    /// were the first to die in every cold snap and heat wave: the adults wore robes, the babies wore nothing.
    /// <para/>
    /// <b>The blueprint is real life.</b> Newborns everywhere were swaddled at once, in linen, wool or hide, and
    /// carried in a fold of the mother's robe or in a fur bag in winter. A swaddle is a garment cut down or folded
    /// from what the household had, not a special trade good. This port has no garment sizes: every garment fits
    /// every wearer, and the settlement already tailors adult garments for its children (see Recipes_Tailoring.xml).
    /// So a baby is wrapped in the same shirt, robe or parka, which stand for a swaddle cut from the same cloth or
    /// hide and carry its warmth. No armour: nobody swaddles a baby in mail.
    /// <para/>
    /// <b>Reuses</b> <see cref="JobDriver_DressPatient"/>: fetch, carry, a while helping, dress.
    /// </summary>
    public sealed class WorkGiver_DressBaby : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (BabySafetyUtility.IsBabyOnMap(pawns[i])) yield return pawns[i];
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn baby) || !NeedsWrapping(pawn, baby)) return false;
            if (FindWrapFor(pawn, baby) == null) return false;
            if (!Reachability.CanReach(pawn, baby, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, baby);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (!(thing is Pawn baby)) return null;
            ThingWithComps? wrap = FindWrapFor(pawn, baby);
            return wrap != null ? new Job(DressPatientJobDefOf.DressPatient, baby, wrap) : null;
        }

        /// <summary>A living baby of the carer's own faction on the carer's map (never a prisoner's), with a carer
        /// old enough to look after it (<see cref="KeptCloseUtility.CanKeep"/>).</summary>
        public static bool NeedsWrapping(Pawn carer, Pawn baby)
        {
            if (!BabySafetyUtility.IsBabyOnMap(baby) || baby.apparel == null || baby.Dead) return false;
            if (!KeptCloseUtility.CanKeep(carer, baby)) return false;
            return CaptureUtility.FindHostFaction(baby) == null;
        }

        /// <summary>
        /// The sound, unclaimed, reachable spare garment that would do the baby the most good and takes the place of
        /// nothing it wears, by the baby's own reckoning (<see cref="JobGiver_OptimizeApparel.ApparelScoreGain"/>);
        /// never armour. Null when there is none.
        /// </summary>
        public static ThingWithComps? FindWrapFor(Pawn carer, Pawn baby)
        {
            Map.Map? map = carer.Map;
            if (map == null || baby.apparel == null) return null;
            ThingWithComps? best = null;
            float bestGain = JobGiver_OptimizeApparel.MinScoreGainToCare;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.Item);
            for (int i = 0; i < items.Count; i++)
            {
                if (!(items[i] is ThingWithComps spare) || !spare.def.IsApparel || !spare.Spawned) continue;
                if (ApparelWear.IsWorn(spare) || Armoury.IsArmour(spare.def)) continue;
                if (baby.apparel.WouldConflictWithWorn(spare.def)) continue;
                float gain = JobGiver_OptimizeApparel.ApparelScoreGain(baby, spare);
                if (gain < bestGain) continue;
                if (!map.reservationManager.CanReserve(carer, spare)) continue;
                if (!Reachability.CanReach(carer, spare, PathEndMode.ClosestTouch)) continue;
                best = spare;
                bestGain = gain;
            }
            return best;
        }
    }
}
