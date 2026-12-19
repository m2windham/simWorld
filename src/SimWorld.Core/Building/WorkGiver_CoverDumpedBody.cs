using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Sends a citizen to shovel earth over a stranger's body lying in the dump (backlog item 63). Hauling work,
    /// below carrying bodies in (<c>HaulCorpses</c>, 110) and above general hauling (100): the dead are brought
    /// in first, then covered, then the clutter is cleared.
    ///
    /// <para/><b>Why.</b> <see cref="GraveyardInitiative"/> filled the dump in by itself: half a day after a raider
    /// was laid in it, the body was gone, with nobody's hands on a shovel. After a fight a real village does this
    /// work: the attackers' dead are dragged to a pit and somebody spends the afternoon covering them. So that is
    /// who does it here. A body is work the moment it lies in the dump, and the pass only covers what nobody has
    /// got to in <see cref="GraveyardTuning.CoverDumpedBodiesAfterTicks"/> (see that constant).
    ///
    /// <para/><b>RimWorld</b> leaves the dump to its player, who burns the bodies at a crematorium or buries
    /// them in graves; there is no covering job to port. The work is this port's, shaped like RimWorld's
    /// <c>JobDriver_Mine</c> stand-and-work job. <b>The pyre</b>: in the ages whose custom was to burn the dead
    /// (<see cref="GraveyardInitiative.RiteFor"/>) a body in the dump waits for the pyre (<see cref="Building_Pyre"/>)
    /// while one stands with room or is being built, and is not covered.
    /// </summary>
    public sealed class WorkGiver_CoverDumpedBody : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            pawn.Map == null || Ablation.IsDisabled(GraveyardInitiative.AblationName) || GraveyardInitiative.DumpOf(pawn.Map) == null;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            IReadOnlyList<Thing> bodies = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
            for (int i = 0; i < bodies.Count; i++) yield return bodies[i];
        }

        public override bool HasJobOnThing(Pawn pawn, Thing thing, bool forced = false)
        {
            Map.Map? map = pawn.Map;
            if (map == null || !(thing is Corpse body)) return false;
            if (!IsCoverable(body, map)) return false;
            if (!Reachability.CanReach(pawn, body, PathEndMode)) return false;
            return map.reservationManager.CanReserve(pawn, body);
        }

        public override Job? JobOnThing(Pawn pawn, Thing thing, bool forced = false) =>
            thing is Corpse ? new Job(CoverBodyJobDefOf.CoverBody, thing) : null;

        /// <summary>A stranger's humanlike body lying, spawned, in the settlement's dump.</summary>
        public static bool IsCoverable(Corpse body, Map.Map map)
        {
            if (!body.Spawned || body.Destroyed) return false;
            Pawn? inner = body.InnerPawn;
            if (inner == null || !inner.RaceProps.Humanlike || PawnUtility.IsColonist(inner)) return false;
            Zone? zone = map.zoneManager.ZoneAt(body.Position);
            if (zone == null || !GraveyardInitiative.IsDump(zone)) return false;
            // In an age that burns its dead, a body in the dump waits there for the pyre rather than the shovel.
            return !GraveyardInitiative.PyreAwaitsBodies(map);
        }
    }

    /// <summary>
    /// Walks to a body in the dump and covers it over with earth: an hour's digging
    /// (<see cref="CoverBodyTicks"/>), then the body is gone from the map.
    /// </summary>
    public sealed class JobDriver_CoverBody : JobDriver
    {
        /// <summary>An hour of shovelling for one body. This port's own figure: about half a cubic metre of earth
        /// over a body laid in an open pit, at the cubic metre an hour a person shifts by hand. Pinned by tests as
        /// "takes time, then the body is gone", not as the literal.</summary>
        public const int CoverBodyTicks = GenDate.TicksPerHour;

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            Toil gotoBody = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoBody.FailOn(NoLongerCoverable);
            yield return gotoBody;

            Toil dig = Toils_General.Wait(CoverBodyTicks);
            dig.FailOn(NoLongerCoverable);
            yield return dig;

            yield return Toils_General.Do(() =>
            {
                if (NoLongerCoverable()) return;
                Thing body = job.GetTarget(TargetIndex.A).Thing!;
                // The dead give up their arms and metal before the earth goes over them (SpoilsOfBattle).
                if (body is Corpse corpse && pawn.Map != null) SpoilsOfBattle.Strip(corpse, corpse.Position, pawn.Map);
                body.Destroy();
            });
        }

        private bool NoLongerCoverable() =>
            pawn.Map == null
            || !(job.GetTarget(TargetIndex.A).Thing is Corpse body)
            || !WorkGiver_CoverDumpedBody.IsCoverable(body, pawn.Map);
    }

    /// <summary>The cover-body job. Its own class (CLAUDE.md); bound from <c>JobDefs_CoverBody.xml</c>.</summary>
    [DefOf]
    public static class CoverBodyJobDefOf
    {
        public static JobDef CoverBody = null!;
    }
}
