using System.Collections.Generic;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Walks to a reachable, unclaimed <see cref="ResearchWorkDefOf.ResearchBench"/> and spends work ticks
    /// advancing <see cref="Research.ResearchManager.CurrentProj"/> there (RimWorld: <c>RimWorld.WorkGiver_ResearchStudy</c>
    /// against RimWorld's own simple/hi-tech bench pair, collapsed to this port's single bench tier —
    /// <c>Research</c>'s own <c>giverClass</c> in <c>WorkGivers.xml</c>).
    /// <para/>
    /// <b>Judgment call — a bench is required, matching RimWorld.</b> RimWorld itself never lets a colonist
    /// research without one; this port keeps that rule rather than inventing a bench-less fallback, so a
    /// civilization that has not yet built <see cref="ResearchWorkDefOf.ResearchBench"/> produces no research
    /// job at all — <see cref="PotentialWorkThingsGlobal"/> simply finds nothing to scan, the same "no bench,
    /// no job" outcome <see cref="HasJobOnThing"/> would also reach if a bench existed but were unreachable or
    /// already claimed. See this giver's own report for why: a research bench, unlike a bed or a stockpile,
    /// only unlocks *itself* (no researchPrerequisites — see <c>Buildings_Research.xml</c>), so this is never
    /// a chicken-and-egg lock a civilization cannot get out of, only ever a "build one first" prompt.
    /// </summary>
    public sealed class WorkGiver_Research : WorkGiver_Scanner
    {
        /// <summary>RimWorld's own per-ThingDef interaction cell; this port treats it identically to
        /// <see cref="PathEndMode.Touch"/> (see that enum member's own remarks) — a pawn stands adjacent to
        /// the bench, never on top of it, matching the bench's own <c>Impassable</c> passability.</summary>
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;

        /// <summary>
        /// The bench is the scholars' (backlog 43, <see cref="ScholarInitiative.MayStudy"/>): while
        /// somebody on the map puts study first, nobody else sits down at it unless an edict sends them.
        /// <para/>
        /// No current project at all: skip the scan outright rather than walking every bench on the map only
        /// to find nothing to do at any of them (RimWorld: <c>Find.ResearchManager.GetProject() == null</c> —
        /// the "what happens when CurrentProj is null" case this giver's brief calls for).
        /// </summary>
        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            Find.ResearchManager.CurrentProj == null || (!forced && !ScholarInitiative.MayStudy(pawn));

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            // The bench's own list, not every building filtered down to it: the building list holds every rock of
            // the mountain. Both lists keep spawn order, so the benches come out in the same order either way.
            IReadOnlyList<Thing> benches = map.listerThings.ThingsOfDef(ResearchWorkDefOf.ResearchBench);
            for (int i = 0; i < benches.Count; i++) yield return benches[i];
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            if (thing.def != ResearchWorkDefOf.ResearchBench || thing.Destroyed || !thing.Spawned) return false;
            if (Find.ResearchManager.CurrentProj == null) return false;
            if (!Reachability.CanReach(pawn, thing, PathEndMode)) return false;
            return pawn.Map!.reservationManager.CanReserve(pawn, thing) || StandInAt(pawn, thing) != null;
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            // Stand the stand-in down now, without letting it pick a new job yet: the job returned here starts
            // in the same call and reserves the bench in its first toil, before the stand-in's next tick.
            StandInAt(pawn, thing)?.jobs?.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            return new Job(ResearchWorkDefOf.Research, thing);
        }

        /// <summary>
        /// The citizen sitting at <paramref name="bench"/> who should give it up to <paramref name="pawn"/>, or
        /// null. That is someone researching there for whom research ranks lower than it does for
        /// <paramref name="pawn"/>: whoever holds the settlement's research role (<c>Scholar</c>, the
        /// <c>Elder</c> office) has it at <see cref="Pawn_WorkSettings.EmphasizedPriority"/>, everyone else at the
        /// default.
        /// <para/>
        /// <b>Why, and why it departs from RimWorld.</b> RimWorld's reservations are first come, first served,
        /// and a stand-in keeps the bench until its sitting ends; there the player fixes it by switching research
        /// off for everyone but the researcher. Here no player sets work priorities: the civilization says who
        /// researches by giving out the role, and every other citizen keeps research on at the default so a bench
        /// does not sit empty while the scholar sleeps. Without this, the scholar who comes back finds the town's
        /// one bench held by someone with a fraction of the skill and goes wandering; long runs showed that cost
        /// a tenth of all research once streets stopped needing sweeping and idle hands found the bench. RimWorld
        /// lets a forced job bump another pawn's claim (see <see cref="ReservationManager.CanReserve"/>'s
        /// remarks); the role is this port's version of the player's order. Equal priorities never bump, so a
        /// settlement with no role holder behaves exactly as RimWorld does.
        /// </para>
        /// </summary>
        private Pawn? StandInAt(Pawn pawn, Thing bench)
        {
            Map.Map? map = pawn.Map;
            if (map == null || pawn.workSettings == null) return null;
            int mine = pawn.workSettings.GetPriorityOrDefault(def.workType);
            if (mine <= 0) return null;
            foreach (Pawn other in map.mapPawns.AllPawnsSpawned)
            {
                if (ReferenceEquals(other, pawn) || other.Dead) continue;
                Job? job = other.jobs?.curJob;
                if (job?.def != ResearchWorkDefOf.Research || job.targetA.Thing != bench) continue;
                if (!map.reservationManager.IsReservedBy(other, bench)) continue;
                int theirs = other.workSettings?.GetPriorityOrDefault(def.workType) ?? 0;
                return theirs > mine ? other : null;
            }
            return null;
        }
    }
}
