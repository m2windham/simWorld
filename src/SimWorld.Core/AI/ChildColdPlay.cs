using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI
{
    /// <summary>
    /// In a hard frost a child plays indoors (backlog 128, the half <see cref="ChildColdWork"/> left out): it is
    /// called in, and walks about the house, sits with whoever is by the fire, or idles there, instead of going
    /// for a walk across the frozen yard, lying out under the open sky or wandering off into the cold.
    /// <para/>
    /// <b>Why.</b> <see cref="ChildColdWork"/> kept small children off outdoor work in air that harms them, but
    /// recreation and the idle wander still sent them out into it, so a child the work scan had kept in went out
    /// to play in the frost and got hypothermia anyway. Wherever children have lived through cold winters they
    /// were called in when it was too cold for them and played indoors, by the hearth; a child dressed for the
    /// weather played out.
    /// <para/>
    /// <b>The lines are <see cref="ChildColdWork"/>'s own</b>, so play and work never disagree about who is kept
    /// in or how cold is too cold: the <c>HumanlikeChild</c> life stage, below its safe minimum
    /// (<see cref="Health.TemperatureInjuryUtility.SafeTemperatureRange"/>, which counts what the child wears,
    /// so a child in a parka plays out in more frost than a child in a shirt), at the air of the place it would
    /// go to. Adults and teenagers are untouched.
    /// <para/>
    /// <b>Only when there is an "in".</b> A child can be called in only to somewhere warmer. On a map with no
    /// air anywhere at or above the child's safe minimum (a band with no shelter yet, or every house as cold
    /// as the yard), keeping it from the cold air would keep it from everything and change nothing about the
    /// cold, so play goes on as before and the recreation need does not collapse for want of a place to take
    /// it. Unlike work, which can simply wait, recreation is a need.
    /// <para/>
    /// Not RimWorld: RimWorld's player keeps children in by hand with an allowed area. Gatherings are not
    /// touched because none here sends anyone onto the map: rituals and festivals are reckoned at the
    /// settlement's scale (<c>Social.Ideology.RitualUtility</c>). When one is built that gathers people at a
    /// spot outdoors, the town choosing to hold it in the frost is the town's call, and a small child staying in
    /// from it is the realistic answer; it should read <see cref="ColdestPlayAir"/>.
    /// </summary>
    public static class ChildColdPlay
    {
        /// <summary>Random cells drawn from a warm room before giving up on it. Not sourced: enough that a few
        /// furniture-filled cells do not hide a room's free floor.</summary>
        private const int WarmRoomTries = 10;

        /// <summary>
        /// The coldest air <paramref name="pawn"/> goes to play or wander in now: a small child's safe minimum
        /// while somewhere on its map is at least that warm, or <see cref="ChildColdWork.NoLimit"/> (everybody
        /// else, and a child with nowhere warmer to be called in to).
        /// </summary>
        public static float ColdestPlayAir(Pawn pawn)
        {
            if (pawn == null) return ChildColdWork.NoLimit;
            float coldest = ChildColdWork.ColdestWorkAir(pawn);
            if (coldest == ChildColdWork.NoLimit) return ChildColdWork.NoLimit;
            Map.Map? map = pawn.Map;
            if (map == null) return ChildColdWork.NoLimit;
            if (map.outdoorTemperature >= coldest) return coldest;
            return AnyWarmRoom(map, coldest) != null ? coldest : ChildColdWork.NoLimit;
        }

        /// <summary>Whether <paramref name="cell"/> is in air colder than <paramref name="coldest"/> (from
        /// <see cref="ColdestPlayAir"/>): the same reading <see cref="ChildColdWork.TooColdToWorkAt"/> makes.</summary>
        public static bool TooColdToPlayAt(Map.Map map, IntVec3 cell, float coldest) =>
            ChildColdWork.TooColdToWorkAt(map, cell, coldest);

        /// <summary>
        /// A standable, reachable cell indoors in air at least <paramref name="coldest"/>: in the room the child
        /// stands in when that room is warm enough, otherwise in the nearest warm room. What a child called in
        /// does with itself when the usual random pick round it finds only frost. False when there is none, or
        /// for anyone not kept in (<see cref="ChildColdWork.NoLimit"/>).
        /// </summary>
        public static bool TryFindWarmCell(Pawn pawn, float coldest, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            if (coldest == ChildColdWork.NoLimit) return false;
            Map.Map? map = pawn.Map;
            if (map == null || !pawn.Spawned) return false;

            Room? here = map.roomTracker.RoomAt(pawn.Position);
            Room? room = here != null && !here.TouchesOutside && here.Temperature >= coldest
                ? here
                : NearestWarmRoom(map, pawn.Position, coldest);
            if (room == null) return false;

            IReadOnlyList<IntVec3> cells = room.Cells;
            if (cells.Count == 0) return false;
            for (int i = 0; i < WarmRoomTries; i++)
            {
                IntVec3 candidate = cells[Rand.Range(0, cells.Count)];
                if (candidate == pawn.Position) continue;
                if (!GenGrid.Standable(candidate, map)) continue;
                if (!Reachability.CanReach(pawn, candidate, PathEndMode.OnCell)) continue;
                result = candidate;
                return true;
            }
            return false;
        }

        /// <summary>Any indoor room whose air is at least <paramref name="coldest"/>, or null.</summary>
        private static Room? AnyWarmRoom(Map.Map map, float coldest)
        {
            IReadOnlyList<Room> rooms = map.roomTracker.Rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                if (!room.TouchesOutside && room.Cells.Count > 0 && room.Temperature >= coldest) return room;
            }
            return null;
        }

        /// <summary>The warm indoor room whose first cell is nearest <paramref name="from"/> (lowest index on a
        /// tie, so the choice is deterministic).</summary>
        private static Room? NearestWarmRoom(Map.Map map, IntVec3 from, float coldest)
        {
            IReadOnlyList<Room> rooms = map.roomTracker.Rooms;
            Room? best = null;
            int bestDistSq = int.MaxValue;
            for (int i = 0; i < rooms.Count; i++)
            {
                Room room = rooms[i];
                if (room.TouchesOutside || room.Cells.Count == 0 || room.Temperature < coldest) continue;
                int distSq = (room.Cells[0] - from).LengthHorizontalSquared;
                if (distSq >= bestDistSq) continue;
                best = room;
                bestDistSq = distSq;
            }
            return best;
        }
    }
}
