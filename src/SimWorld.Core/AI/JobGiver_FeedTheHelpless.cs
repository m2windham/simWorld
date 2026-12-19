using System.Collections.Generic;
using SimWorld.Health;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// A grown or half-grown citizen feeds a hungry baby, or anyone of their own people too weak to stand, before
    /// their own meal, their sleep, their break or their work (backlog items 98 and 106: small children starving
    /// beside thousands of meals in store).
    /// <para/>
    /// <b>Why it is not a work type.</b> Feeding the helpless was only ever <see cref="WorkGiver_FeedPatient"/>,
    /// a Doctor giver in the routine work tier. That tier sits below the edict tier, and an edict hands out work
    /// to everyone it can, so under a hunters' mandate or a building drive no grown citizen ever reached the
    /// routine list and the babies went unfed for weeks (chaotic-99, Dec 11: four children under two dead of
    /// malnutrition with 735 nutrition in store and ten adults at home). A player who had turned Doctor work off
    /// for everyone got the same result. RimWorld's own childcare is a work type too, but RimWorld has a player
    /// watching the cradle; this civilization does not, and the real-world answer is not a rota at all: a mother
    /// or father feeds their baby, and in any village a child who cannot feed itself is fed by whoever is near.
    /// So this is a standing behaviour, like eating or sleeping, not a job anybody has to be assigned.
    /// <para/>
    /// <b>The mechanism is the doctor's, unchanged.</b> The patient filter and the meal it carries are
    /// <see cref="WorkGiver_FeedPatient"/>'s (own people, not a prisoner, hungry, food reachable and unclaimed);
    /// this node only changes who asks and when. One feeder per patient: the driver reserves the patient.
    /// <para/>
    /// <b>Who feeds.</b> Anyone past childhood (a teenager or an adult, as older siblings have always minded the
    /// baby), awake on their feet, with working hands. A parent's own children come first, then the nearest.
    /// <para/>
    /// No draw from <see cref="Sim.Rand"/>: the order is total (own child, then distance, then id).
    /// </summary>
    public sealed class JobGiver_FeedTheHelpless : ThinkNode_JobGiver
    {
        private static readonly WorkGiver_FeedPatient Feeder = new WorkGiver_FeedPatient();

        protected override Job? TryGiveJob(Pawn pawn) => TryGiveFeedJob(pawn, minCategory: HungerCategory.Hungry);

        /// <summary>The feeding job this pawn would take now for a helpless patient at least as hungry as
        /// <paramref name="minCategory"/>, or null. Public because a sleeper asks it too
        /// (<see cref="JobDriver_LayDown"/>), with a stricter <paramref name="minCategory"/>: a parent wakes for a
        /// baby crying with hunger, not for one that will want feeding in an hour.</summary>
        public static Job? TryGiveFeedJob(Pawn pawn, HungerCategory minCategory, bool ownChildrenOnly = false)
        {
            if (!CanFeedOthers(pawn)) return null;
            Map.Map map = pawn.Map!;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;

            Pawn? best = null;
            bool bestOwn = false;
            int bestDist = int.MaxValue;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn patient = pawns[i];
                if (ReferenceEquals(patient, pawn) || !patient.Downed || patient.Dead) continue;
                if (!ReferenceEquals(patient.faction, pawn.faction)) continue;
                Need_Food? food = patient.needs?.food;
                if (food == null || food.CurCategory < minCategory) continue;
                bool own = IsParentOf(pawn, patient);
                if (ownChildrenOnly && !own) continue;
                int dist = (patient.Position - pawn.Position).LengthHorizontalSquared;
                if (best != null)
                {
                    if (bestOwn && !own) continue;
                    if (bestOwn == own && (dist > bestDist || (dist == bestDist && patient.thingIDNumber > best.thingIDNumber))) continue;
                }
                // The expensive checks (food search, reachability, reservations) only for a patient that would win.
                if (!Feeder.HasJobOnThing(pawn, patient)) continue;
                best = patient;
                bestOwn = own;
                bestDist = dist;
            }
            return best != null ? Feeder.JobOnThing(pawn, best) : null;
        }

        /// <summary>A teenager or adult, awake and on their feet, of some people, with hands that work.</summary>
        public static bool CanFeedOthers(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Map == null || pawn.Downed || pawn.Dead) return false;
            if (!pawn.RaceProps.Humanlike || pawn.faction == null) return false;
            if (pawn.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Baby) return false;
            if (pawn.ageTracker != null && pawn.ageTracker.AgeBiologicalYearsFloat < MinFeederAgeYears) return false;
            return pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
        }

        /// <summary>Old enough to mind a baby: the age a child joins <c>HumanlikeTeenager</c>. Children younger
        /// than this have always helped, but a town that leaves its babies to a seven-year-old is a town with no
        /// adults left, and then the seven-year-old will not be able to carry the food either.</summary>
        public const float MinFeederAgeYears = 13f;

        private static bool IsParentOf(Pawn parent, Pawn child)
        {
            Pawn_RelationsTracker? r = child.relations;
            if (r == null) return false;
            return r.parentIdA == parent.thingIDNumber || r.parentIdB == parent.thingIDNumber;
        }
    }
}
