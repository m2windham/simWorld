using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Sends a builder to take the roof off a cell the player has painted open to the sky (RimWorld:
    /// <c>RimWorld.WorkGiver_RemoveRoof</c> over <see cref="AreaManager.NoRoof"/>; WorkGiverDef <c>RemoveRoofs</c>,
    /// Construction). Ported in main's #94; backlog item 54.
    ///
    /// <para/><b>Why it is needed.</b> Without it a roof, once on, stayed on: the settlement's builders roof every
    /// room they close in, and the player had no way to say "leave this one open", for a courtyard, a smoke hole
    /// over a hearth, or a light well. Real builders take down a section of roof when asked; so do these.
    ///
    /// <para/>A thick natural roof is never work: nothing a builder carries lifts a mountain
    /// (<see cref="Map.View.MapCommands.SetNoRoofArea"/> refuses to paint one, and a cell under one is skipped here
    /// besides). A cell no one can stand next to is reached through the building on it, as for building a roof.
    ///
    /// <para/><b>Not ported.</b> RimWorld's <c>GetPriority</c>, which orders the cells (this port's scanner takes
    /// the closest), and the <c>Ceiling</c> reservation layer (the cell itself is reserved, as
    /// <see cref="WorkGiver_BuildRoof"/> does).
    /// </summary>
    public sealed class WorkGiver_RemoveRoof : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            pawn.Map == null || pawn.Map.areaManager.NoRoof.TrueCount == 0;

        public override IEnumerable<IntVec3> PotentialWorkCellsGlobal(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) yield break;
            foreach (IntVec3 c in map.areaManager.NoRoof.ActiveCells) yield return c;
        }

        public override bool HasJobOnCell(Pawn pawn, IntVec3 cell, bool forced = false)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return false;
            if (!map.areaManager.NoRoof[cell]) return false;
            RoofDef? roof = map.roofGrid.RoofAt(cell);
            if (roof == null || roof.isThickRoof) return false;
            if (!map.reservationManager.CanReserve(pawn, cell)) return false;
            return Reachability.CanReach(pawn, cell, PathEndMode.Touch) || BuildingToTouch(cell, pawn) != null;
        }

        public override Job? JobOnCell(Pawn pawn, IntVec3 cell, bool forced = false)
        {
            LocalTargetInfo stand = cell;
            if (!Reachability.CanReach(pawn, cell, PathEndMode.Touch))
            {
                Thing? building = BuildingToTouch(cell, pawn);
                if (building != null) stand = building;
            }
            return new Job(RemoveRoofJobDefOf.RemoveRoof, cell, stand);
        }

        /// <summary>The building on a cell no one can stand by, when that building can itself be touched.</summary>
        private static Thing? BuildingToTouch(IntVec3 cell, Pawn pawn)
        {
            Map.Map map = pawn.Map!;
            if (GenGrid.Standable(cell, map)) return null;
            Thing? edifice = map.edificeGrid[cell];
            if (edifice == null) return null;
            return Reachability.CanReach(pawn, edifice, PathEndMode.Touch) ? edifice : null;
        }
    }

    /// <summary>
    /// Walks to a no-roof cell and takes its roof off (RimWorld: <c>RimWorld.JobDriver_RemoveRoof</c> over
    /// <c>JobDriver_AffectRoof</c>). Target A is the cell, B where to stand. The same 65 units of work as
    /// building one (<see cref="JobDriver_BuildRoof.BaseWorkAmount"/>, RimWorld's shared <c>BaseWorkAmount</c>),
    /// at the builder's construction speed. Only the one cell is cleared, as RimWorld's is, and any stretch of
    /// roof left touching nothing that holds it up comes down with it, quietly
    /// (<see cref="RoofCollapseCellsFinder.RemoveFlyingRoofsAround"/>).
    /// </summary>
    public sealed class JobDriver_RemoveRoof : JobDriver
    {
        private float workLeft;

        private IntVec3 Cell => job.GetTarget(TargetIndex.A).Cell;

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);

            Toil gotoToil = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            gotoToil.FailOn(NothingLeftToDo);
            yield return gotoToil;

            var doWork = new Toil { defaultCompleteMode = ToilCompleteMode.Never };
            doWork.FailOn(NothingLeftToDo);
            doWork.FailOnCannotReach(TargetIndex.B, PathEndMode.Touch);
            doWork.initAction = () => workLeft = JobDriver_BuildRoof.BaseWorkAmount;
            doWork.tickAction = () =>
            {
                int level = pawn.skills?.GetSkill(SkillDefOf.Construction)?.Level ?? 0;
                workLeft -= JobDriver_ConstructFinishFrame.WorkSpeedFactorFromConstructionLevel.Evaluate(level);
                if (workLeft > 0f) return;
                DoEffect();
                doWork.actor.ReadyForNextToil();
            };
            yield return doWork;
        }

        /// <summary>True when there is nothing to do any more: the cell left the no-roof area, or its roof is
        /// already gone (RimWorld's <c>FailOn(!NoRoof[Cell])</c> and <c>DoWorkFailOn</c>).</summary>
        private bool NothingLeftToDo()
        {
            Map.Map? map = pawn.Map;
            if (map == null || !map.areaManager.NoRoof[Cell]) return true;
            RoofDef? roof = map.roofGrid.RoofAt(Cell);
            return roof == null || roof.isThickRoof;
        }

        private void DoEffect()
        {
            Map.Map map = pawn.Map!;
            map.roofGrid.SetRoof(Cell, null);
            RoofCollapseCellsFinder.RemoveFlyingRoofsAround(Cell, map);
        }
    }

    /// <summary>The remove-roof job (RimWorld: <c>JobDefOf.RemoveRoof</c>). Its own class so
    /// <see cref="RoofJobDefOf"/> is not edited (CLAUDE.md); bound from <c>JobDefs_RemoveRoof.xml</c>.</summary>
    [DefOf]
    public static class RemoveRoofJobDefOf
    {
        public static JobDef RemoveRoof = null!;
    }
}
