using SimWorld.Building;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// A child is not sent to work where the air would harm it: in a hard frost the small ones stay in, at whatever
    /// work there is indoors, or rest, while the grown-ups go out (backlog 122, 128).
    /// <para/>
    /// <b>Why.</b> PR 213 made a child on its feet go in out of the cold at the minor hypothermia stage instead of
    /// the serious one, but nothing kept it from being handed outdoor work in the first place. In a famine cold snap
    /// a three-year-old was given sowing, hauling and mining on open ground, walked out to it, cooled for hours, and
    /// only turned back once the cold had already hurt it. In farming and herding societies children did real work,
    /// but not in a hard frost: frostbite and exposure took the small ones first, and they were kept by the hearth.
    /// <para/>
    /// <b>The lines, all read from code already here rather than invented.</b>
    /// <list type="bullet">
    /// <item><description>Who: the <c>HumanlikeChild</c> life stage (ages 3 to 13), the same band
    /// <see cref="JobGiver_ChildTakeCover"/> keeps indoors during a raid. Babies never work; teenagers work and
    /// take the cold as adults do. Adults are untouched.</description></item>
    /// <item><description>How cold: the child's own safe minimum
    /// (<see cref="TemperatureInjuryUtility.SafeTemperatureRange"/>, its comfortable minimum less 10 C), the air
    /// below which hypothermia starts to build. It counts what the child wears, so a child in a fur robe is sent out
    /// in more frost than a child in nothing. Above that line the cold does the child no harm and nothing changes:
    /// mild weather assigns work exactly as before.</description></item>
    /// <item><description>Where: the air at the place of work, not only outdoors. A heated room is fine in any
    /// frost; an unheated shed colder than the yard is not. A wall or rock face has no air of its own and is
    /// worked from beside it, so it reads the warmest room on one of its four sides (a cave face mined from a warm
    /// cave is indoor work; a cliff mined from the open is outdoor work).</description></item>
    /// <item><description>Which work: the routine and edict tiers. Emergency work (fire, a bleeding neighbour) is
    /// not held back: in a fire everybody carries water, and it is over in minutes.</description></item>
    /// </list>
    /// Not RimWorld: RimWorld's player restricts children to a safe area by hand, if at all. A job already under
    /// way is not cut short by a temperature drop; <see cref="JobGiver_SeekSafeTemperature"/> brings a child in at
    /// the minor stage. Pure reads, no random draw, so the choice is deterministic.
    /// </summary>
    public static class ChildColdWork
    {
        /// <summary>The limit for anyone the cold does not keep in: every air passes.</summary>
        public const float NoLimit = float.NegativeInfinity;

        /// <summary>A child of the age that is kept in from the cold: a baby or a small child, the one definition
        /// (<see cref="SparedChildren.IsSmallChild"/>). A baby does no work, so for the work rule it is the child stage
        /// that counts.</summary>
        public static bool IsSmallChild(Pawn pawn) => SparedChildren.IsSmallChild(pawn);

        /// <summary>
        /// The coldest air <paramref name="pawn"/> is sent to work in: a small child's safe minimum, or
        /// <see cref="NoLimit"/> for everybody else.
        /// </summary>
        public static float ColdestWorkAir(Pawn pawn)
        {
            if (pawn == null || !pawn.RaceProps.Humanlike || !IsSmallChild(pawn)) return NoLimit;
            if (TemperatureDefOf.ComfyTemperatureMin == null) return NoLimit;
            return TemperatureInjuryUtility.SafeTemperatureRange(pawn).min;
        }

        /// <summary>The air someone working at <paramref name="cell"/> stands in: its room's, or for a wall or rock
        /// face (no room of its own) the warmest room beside it; outdoor air when there is none.</summary>
        public static float AirAtWorkPlace(Map.Map map, IntVec3 cell)
        {
            if (!GenGrid.InBounds(cell, map)) return map.outdoorTemperature;
            RoomTracker rooms = map.roomTracker;
            Room? room = rooms.RoomAt(cell);
            if (room != null) return room.Temperature;
            bool any = false;
            float warmest = 0f;
            for (int i = 0; i < GenAdj.CardinalDirections.Length; i++)
            {
                Room? side = rooms.RoomAt(cell + GenAdj.CardinalDirections[i]);
                if (side == null) continue;
                float t = side.Temperature;
                if (!any || t > warmest)
                {
                    warmest = t;
                    any = true;
                }
            }
            return any ? warmest : map.outdoorTemperature;
        }

        /// <summary>Whether work at <paramref name="cell"/> is in air colder than <paramref name="coldest"/>
        /// (from <see cref="ColdestWorkAir"/>).</summary>
        public static bool TooColdToWorkAt(Map.Map map, IntVec3 cell, float coldest) =>
            coldest != NoLimit && AirAtWorkPlace(map, cell) < coldest;

        /// <summary>Whether the open air is too cold for <paramref name="pawn"/> to be sent out to work in now: what
        /// the idle line tells the player.</summary>
        public static bool KeptInFromTheCold(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return false;
            float coldest = ColdestWorkAir(pawn);
            return coldest != NoLimit && map.outdoorTemperature < coldest;
        }
    }
}
