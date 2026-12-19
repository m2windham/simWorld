using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// What a pawn does while it is on fire (RimWorld: the <c>BurningResponse</c> think tree —
    /// <c>ThinkNode_ConditionalBurning</c> over <c>JobGiver_ExtinguishSelf</c> and
    /// <c>JobGiver_RunRandom</c>). It runs about, and each time it stops there is a one-in-ten chance it
    /// stops to put itself out instead of running again.
    ///
    /// <para/><b>The missing link.</b> This port set pawns alight (<c>Health.DamageWorker_Flame</c>,
    /// <see cref="FireUtility.TryAttachFire"/>) and gave them nothing to do about it. Traced on a
    /// threat-free founding band (<c>docs/perf/storyteller-pressure</c>): a citizen caught by a lightning
    /// strike went back to harvesting with the fire still on him and took twenty burns over 2,700 ticks
    /// before he fell; nobody on fire ever put it out, and every one of them burned until downed.
    /// </summary>
    public sealed class ThinkNode_ConditionalBurning : ThinkNode_Conditional
    {
        protected override bool Satisfied(Pawn pawn) => pawn.Spawned && pawn.GetAttachedFire() != null;
    }

    /// <summary>
    /// Stop and put the fire out. An animal, or a person out of their mind, does it one time in ten and runs
    /// the rest (RimWorld: <c>JobGiver_ExtinguishSelf</c>, whose <c>ActivateChance</c> is 0.1); a person in
    /// their right mind does it straight away.
    ///
    /// <para/><b>Recorded translation (backlog item 45).</b> RimWorld's one-in-ten roll is panic: a colonist
    /// alight runs about and stops to beat at their clothes now and then. Here it meant a citizen who caught
    /// fire beating out a house fire carried it for an hour or more, one burn every fire pass: on seed 2025
    /// twenty firefighters came away with 7 to 25 burns each, and the infections that followed killed
    /// seventeen. People in a village that cooks and heats over open flame know what to do when their clothes
    /// catch: they step back, drop and smother it, and the person beside them helps. That is what a sane
    /// humanlike does here; animals and people in a mental state still panic as RimWorld's do.
    /// </summary>
    public sealed class JobGiver_ExtinguishSelf : ThinkNode_JobGiver
    {
        /// <summary>RimWorld's own chance, kept for animals and for people in a mental state.</summary>
        public const float ActivateChance = 0.1f;

        /// <summary>A humanlike in their right mind puts the fire out at once.</summary>
        public const float SaneHumanlikeActivateChance = 1f;

        public static float ActivateChanceFor(Pawn pawn) =>
            pawn.RaceProps.Humanlike && !pawn.InMentalState ? SaneHumanlikeActivateChance : ActivateChance;

        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!Rand.Chance(ActivateChanceFor(pawn))) return null;
            Fire? fire = pawn.GetAttachedFire();
            return fire != null ? new Job(BurningJobDefOf.ExtinguishSelf, fire) : null;
        }
    }

    /// <summary>Otherwise run somewhere nearby (RimWorld: <c>JobGiver_RunRandom</c>, a wander of radius 7).
    /// This port's wander already has that radius; RimWorld also sprints, and there is no locomotion urgency
    /// here to ask for.</summary>
    public sealed class JobGiver_RunRandom : JobGiver_WanderAnywhere
    {
        /// <summary>A burning child runs wherever it runs; the frost is not what will hurt it in the next minute.</summary>
        protected override bool KeepsChildrenInFromTheCold => false;
    }

    /// <summary>
    /// Stands still for <see cref="ExtinguishTicks"/> and then the fire is out (RimWorld:
    /// <c>JobDriver_ExtinguishSelf</c>: a 150-tick wait, then the attached fire is destroyed). The pawn
    /// goes on burning for those 150 ticks.
    ///
    /// <para/><b>Step out of the flames first</b> (this port's, backlog item 45). Someone whose clothes caught
    /// from the burning grass they stand in does not lie down in it to smother them: they take a step back onto
    /// ground that is not alight. Without the step, the fire under them kept burning them through the whole
    /// wait and could set them alight again the moment they were out.
    /// </summary>
    public sealed class JobDriver_ExtinguishSelf : JobDriver
    {
        public const int ExtinguishTicks = 150;

        public override bool TryMakePreToilReservations() => true;

        public override IEnumerable<Toil> MakeNewToils()
        {
            var stepBack = new Toil { defaultCompleteMode = ToilCompleteMode.PatherArrival };
            stepBack.initAction = () =>
            {
                IntVec3? clear = ClearCellBeside(pawn);
                if (clear.HasValue) pawn.pather.StartPath(clear.Value, PathEndMode.OnCell);
            };
            yield return stepBack;
            yield return Toils_General.Wait(ExtinguishTicks);
            yield return Toils_General.Do(() =>
            {
                Fire? fire = job.GetTarget(TargetIndex.A).Thing as Fire;
                if (fire != null && !fire.Destroyed) fire.Destroy();
            });
        }

        /// <summary>A standable cell beside <paramref name="pawn"/> with no fire in it, when the pawn's own
        /// cell is burning; null when it is not, or when every neighbour is alight too.</summary>
        public static IntVec3? ClearCellBeside(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null || FireUtility.StaticFireIn(pawn.Position, map) == null) return null;
            for (int i = 0; i < GenAdj.AdjacentCells.Length; i++)
            {
                IntVec3 c = pawn.Position + GenAdj.AdjacentCells[i];
                if (!GenGrid.InBounds(c, map) || !GenGrid.Standable(c, map)) continue;
                if (FireUtility.StaticFireIn(c, map) != null) continue;
                return c;
            }
            return null;
        }
    }

    [DefOf]
    public static class BurningJobDefOf
    {
        public static JobDef ExtinguishSelf = null!;
    }
}
