using System.Collections.Generic;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Walks to the target — a claimed <see cref="Building.ConstructionThingDefOf.Bed"/> when
    /// <see cref="JobGiver_GetRest"/> found one, else the pawn's own position — and sleeps there until
    /// rested (RimWorld: <c>RimWorld.JobDriver_LayDown</c>). A bed is reserved like any other claimed target
    /// (<see cref="Toils_Reserve.Reserve"/>) so two pawns never converge on the same one; the ground case
    /// reserves nothing, exactly as this job always did before beds existed.
    /// </summary>
    public sealed class JobDriver_LayDown : JobDriver
    {
        /// <summary>
        /// How often a pawn lying down looks up to see whether something more important needs it (RimWorld:
        /// <c>Toils_LayDown.LayDown</c>'s <c>IsHashIntervalTick(211)</c>, with <c>lookForOtherJobs</c> true for
        /// <c>JobDriver_LayDown</c> — both read from the 1.0 decompile).
        /// </summary>
        public const int LookForOtherJobsIntervalTicks = 211;

        public override bool TryMakePreToilReservations()
        {
            LocalTargetInfo target = job.GetTarget(TargetIndex.A);
            if (!target.HasThing) return true;
            return pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, target, SleepingSlots(target), 0);
        }

        /// <summary>A bed is reserved once per sleeping slot, with no stack claimed (RimWorld:
        /// <c>pawn.Reserve(Bed, job, Bed.SleepingSlotsCount, 0)</c>), so a household's dwelling takes all of
        /// it and a single bed still takes one sleeper.</summary>
        private static int SleepingSlots(LocalTargetInfo target) => BedUtility.GetSleepingSlotsCount(target.Thing!.def.size);

        public override IEnumerable<Toil> MakeNewToils()
        {
            bool inBed = job.GetTarget(TargetIndex.A).HasThing;
            if (inBed) yield return Toils_Reserve.Reserve(TargetIndex.A, SleepingSlots(job.GetTarget(TargetIndex.A)), 0);

            // A bed is walked onto at its sleeping slot, not wherever its footprint happens to be nearest
            // (RimWorld: Toils_Bed.GotoBed). The ground case walks to the cell it was given, as it always did.
            yield return inBed ? Toils_Bed.GotoBed(TargetIndex.A) : Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);

            var sleep = new Toil { defaultCompleteMode = ToilCompleteMode.Never };
            sleep.initAction = () =>
            {
                pawn.Asleep = true;
                if (pawn.needs.rest != null)
                {
                    Thing? bed = job.GetTarget(TargetIndex.A).Thing;
                    pawn.needs.rest.lastRestEffectiveness = bed != null ? Need_Rest.BedRestEffectiveness : 1f;
                }
                BedThoughtUtility.ApplyBedThoughts(pawn, job.GetTarget(TargetIndex.A).Thing);
            };
            sleep.tickAction = () =>
            {
                // Something woke the pawn (RimWorld: RestUtility.WakeUp, which this port's
                // Pawn_JobTracker.Notify_DamageTaken calls by clearing the flag). Nothing else in the job
                // clears it, so finding it clear means an interrupt arrived — and lying here awake is the one
                // outcome that must not happen: Need_Rest.Resting reads pawn.Asleep, so an awake sleeper's
                // rest *falls*, the "rested" exit below can never be reached, and the job runs forever. End
                // instead and let the think tree decide: the danger tier sits above the needs tier, so a pawn
                // woken by an enemy it can reach fights, and one woken by a stray shot from across the map
                // simply goes back to bed.
                if (!pawn.Asleep)
                {
                    EndJobWith(JobCondition.InterruptForced);
                    return;
                }
                // Emergency work gets a sleeper up (RimWorld: the lying-down toil re-runs the think tree every
                // 211 ticks, and "Emergency work" sits above the rest giver in its humanlike tree, so a doctor
                // asleep beside a colonist bleeding to death gets up and tends them). Only that one tier is
                // asked here, not the whole tree, and the narrowing is this port's: its tree carries the combat
                // tier (the draft's stand-in, CombatPostureUtility) above needs, so a full re-run would get a
                // sleeper out of bed for a raider it has merely seen — exactly what LayDown's
                // casualInterruptible="false" exists to prevent (JobDefs_Core.xml). Hunger waking a sleeper,
                // which RimWorld's full re-run can also do, is not asked about either.
                if (pawn.IsHashIntervalTick(LookForOtherJobsIntervalTicks))
                {
                    Job? other = job.restUntilHealed ? PatientRestUtility.JobWorthGettingUpFor(pawn) : JobGiver_Work.TryGiveEmergencyJob(pawn);
                    // Hunger and a hungry child do get a sleeper up (backlog 98 and 106). Starving, a sleeper
                    // wakes and eats if there is food to reach; the comment above kept hunger out, and the
                    // Dec 11 play-style logs caught 358 starving citizens lying asleep on their feet beside
                    // stores that held food. A parent wakes for their own baby crying with hunger, and anyone
                    // wakes for one of their own people starving where they lie, as parents and neighbours do.
                    other ??= WakingHunger(pawn);
                    // A sleeper in a bed out in a heat wave gets up and lies down again in the coolest shade
                    // within reach (backlog 107), as people move their bedding indoors or under the eaves.
                    if (!job.restUntilHealed) other ??= WakingHeat(pawn);
                    if (other != null)
                    {
                        pawn.jobs.StartJob(other, JobCondition.InterruptOptional);
                        return;
                    }
                }
                // A patient stays down while there is a medical reason to (RimWorld: Toils_LayDown ends a
                // restUntilHealed lie-down when HealthAIUtility.ShouldSeekMedicalRest stops being true), and
                // after that only as long as any sleeper would.
                if (job.restUntilHealed && Health.HealthAIUtility.ShouldSeekMedicalRest(pawn)) return;
                if (pawn.needs.rest != null && pawn.needs.rest.CurLevel >= 0.999f)
                {
                    EndJobWith(JobCondition.Succeeded);
                }
            };
            sleep.FailOn(() => pawn.needs.rest == null);
            sleep.FailOnDespawnedOrNull(TargetIndex.A);
            // A bed that catches fire is no longer a bed (RimWorld: Toils_Bed.FailOnBedNoLongerUsable, which
            // includes FailOnBurningImmobile on the bed). The ground case has no bed to burn.
            if (inBed) sleep.FailOn(() => job.GetTarget(TargetIndex.A).Thing is Thing bed && bed.IsBurning());
            yield return sleep;
        }

        public override void Notify_Ending() => pawn.Asleep = false;

        private static readonly JobGiver_GetFood GetFood = new JobGiver_GetFood();

        /// <summary>What hunger would get this sleeper up for: their own starvation, with food to reach; their own
        /// baby (or any child of theirs too weak to stand) urgently hungry; or anyone of their people starving
        /// where they lie. Null when none of those is true, which is almost always, and cheap when so: the
        /// starving test is one field read, and the feeding scan returns at its first filter for every pawn who
        /// is not down.</summary>
        /// <summary>Lie down somewhere cooler (backlog 107; <see cref="JobGiver_SeekShade.TryFindCoolerPlaceToSleep"/>),
        /// or null when where the sleeper lies is no worse than anywhere in reach.</summary>
        internal static Job? WakingHeat(Pawn pawn)
        {
            if (pawn.Downed) return null;
            return JobGiver_SeekShade.TryFindCoolerPlaceToSleep(pawn, pawn.CurrentBed(), out SimWorld.Map.IntVec3 cool)
                ? new Job(JobDefOf.LayDown, cool)
                : null;
        }

        internal static Job? WakingHunger(Pawn pawn)
        {
            if (pawn.Downed) return null;
            if (pawn.needs.food != null && pawn.needs.food.Starving)
            {
                Job? eat = GetFood.TryIssueJobPackage(pawn).Job;
                if (eat != null) return eat;
            }
            return JobGiver_FeedTheHelpless.TryGiveFeedJob(pawn, HungerCategory.UrgentlyHungry, ownChildrenOnly: true)
                ?? JobGiver_FeedTheHelpless.TryGiveFeedJob(pawn, HungerCategory.Starving);
        }
    }
}
