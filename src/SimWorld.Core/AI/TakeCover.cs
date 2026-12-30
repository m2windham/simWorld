using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI
{
    /// <summary>
    /// A child goes indoors while raiders, or maddened beasts, are on the map, and waits there until they have gone.
    /// <para/>
    /// <b>Why.</b> No citizen here flees (<see cref="CombatPostureUtility"/>, "no citizen flees"), so during a raid a
    /// child goes on with whatever it was doing, and a child's work is cleaning and hauling about the yards. Raiders
    /// take the nearest target they can reach. Measured on the metal lane's arc runs, threats on: seed 40/202 lost
    /// 11 children aged 3 to 7 to raids in 600 days (38 deaths in all), seed 40/201 lost children on days 350 and
    /// 377 to bruises taken while cleaning outdoors.
    /// <para/>
    /// <b>Translated, not ported.</b> RimWorld's player drafts the fighters and restricts everyone else to a safe
    /// area, by hand, each raid. Here nobody does, so the rule a parent would keep is made standing: children (the
    /// <c>HumanlikeChild</c> life stage, ages 3 to 13; teenagers work and fight as adults do) go to the nearest
    /// enclosed room. Cornered is still cornered: the fight tier sits above this one, so a raider who walks in on a
    /// child is still swung at. Below the starving tier, so a long siege never keeps a child from food it needs.
    /// Gives nothing with no raider on the map, or with no enclosed room the child can reach.
    /// <para/>
    /// A grown defender hurt below half while a raid presses (<see cref="TurnOut.FallsBack"/>) takes the same
    /// cover, as a RimWorld player pulls a wounded colonist back from the line.
    /// </summary>
    public sealed class JobGiver_ChildTakeCover : ThinkNode_JobGiver
    {
        /// <summary>How long a child waits in cover before thinking again, so it walks out soon after the raid
        /// ends. Not sourced: a tenth of an hour.</summary>
        public const int WaitTicks = 250;

        /// <summary>Cells tried in the chosen room before giving up on it.</summary>
        private const int CellTries = 20;

        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!ShouldTakeCover(pawn)) return null;
            Map.Map map = pawn.Map!;
            if (IsCover(map.roomTracker.RoomAt(pawn.Position)))
            {
                return new Job(TakeCoverJobDefOf.Wait_TakeCover) { expiryInterval = WaitTicks };
            }
            return TryFindCover(pawn, out IntVec3 cell) ? new Job(TakeCoverJobDefOf.GotoTakeCover, cell) : null;
        }

        /// <summary>Whether <paramref name="pawn"/> is a child on its feet with a raider or a maddened beast it could
        /// reach anywhere on its map, or a grown defender falling back from a raid or a beast near it.</summary>
        public static bool ShouldTakeCover(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || !pawn.RaceProps.Humanlike) return false;
            if (TurnOut.FallsBack(pawn)) return true;
            if (!ReferenceEquals(pawn.ageTracker?.CurLifeStage, LifeStageDefOf.HumanlikeChild)) return false;
            Map.Map map = pawn.Map!;
            float wholeMap = map.Size.x + map.Size.z;
            return AttackTargetFinder.BestAttackTarget(pawn, wholeMap) != null;
        }

        /// <summary>A room with walls and a roof all round: not open to the sky or the map's edge.</summary>
        public static bool IsCover(Room? room) => room != null && room.Cells.Count > 0 && !room.TouchesOutside;

        /// <summary>A standable cell the child can reach in the nearest enclosed room.</summary>
        public static bool TryFindCover(Pawn pawn, out IntVec3 cell)
        {
            Map.Map map = pawn.Map!;
            var candidates = new List<Room>();
            IReadOnlyList<Room> rooms = map.roomTracker.Rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (IsCover(rooms[i])) candidates.Add(rooms[i]);
            }
            IntVec3 from = pawn.Position;
            candidates.Sort((a, b) => NearestDistSq(a, from).CompareTo(NearestDistSq(b, from)));
            for (int r = 0; r < candidates.Count; r++)
            {
                IReadOnlyList<IntVec3> cells = candidates[r].Cells;
                for (int i = 0; i < CellTries; i++)
                {
                    IntVec3 c = cells[Rand.Range(0, cells.Count)];
                    if (!GenGrid.Standable(c, map) || !Reachability.CanReach(pawn, c, PathEndMode.OnCell)) continue;
                    cell = c;
                    return true;
                }
            }
            cell = IntVec3.Invalid;
            return false;
        }

        private static int NearestDistSq(Room room, IntVec3 from)
        {
            int best = int.MaxValue;
            IReadOnlyList<IntVec3> cells = room.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                int dx = cells[i].x - from.x, dz = cells[i].z - from.z;
                int d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return best;
        }
    }

    /// <summary>Walks into cover (a plain goto).</summary>
    public sealed class JobDriver_GotoTakeCover : JobDriver
    {
        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
        }
    }

    /// <summary>Stays put in cover until the job expires, then thinks again.</summary>
    public sealed class JobDriver_WaitTakeCover : JobDriver
    {
        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_General.Wait(JobGiver_ChildTakeCover.WaitTicks);
        }
    }

    [DefOf]
    public static class TakeCoverJobDefOf
    {
        public static JobDef GotoTakeCover = null!;
        public static JobDef Wait_TakeCover = null!;
    }
}
