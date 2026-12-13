using System.Collections.Generic;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// The warmth living bodies give off into the room they are in (backlog 94 and 122). A resting person gives off
    /// about 100 W, so a closed room full of people is warmer than an empty one, and a family sleeping together in
    /// a small hut in a frost keeps it several degrees above the air outside without a fire.
    /// <para/>
    /// <b>Why.</b> In the Dec 12 soak on seed 99 every cold snap killed small children, and some of them lay in
    /// roofed rooms at -2 to -7 C while the air outside was -1 C: an unheated room only follows the outdoor air,
    /// hours behind it (<see cref="RoomTracker"/>), so after a cold night it was colder inside than out, with the
    /// whole household asleep in it. No shelter people actually live in does that while they are in it.
    /// <para/>
    /// <b>RimWorld</b> has no body heat; its rooms are warmed only by heaters and fires. The idea is ported from
    /// life, not from the game, and in RimWorld's own heat units: each body pushes heat into its room the way a
    /// campfire's <c>CompHeatPusher</c> does, every <see cref="CompHeatPusher.HeatPushInterval"/> ticks, so it
    /// meets a room's walls and roof in exactly the same model. A body outdoors, or in a room open to the sky,
    /// warms nothing.
    /// </summary>
    public static class BodyHeat
    {
        /// <summary>
        /// Heat a body of size 1 (an adult human) pushes per <see cref="CompHeatPusher.HeatPushInterval"/> ticks.
        /// <para/>
        /// Not sourced from RimWorld, which has none. Anchored two ways that agree: a resting adult gives off about
        /// 100 W and an open wood fire about 10 kW, and RimWorld's campfire pushes 21, so a person is about a
        /// hundredth of that; and six people asleep in a 12-cell hut with a closed door sit about 5 C above a frost
        /// outside, the few degrees a household gives a small unheated shelter, while one person in a 144-cell hall
        /// adds about 0.2 C. BodyHeatTests pins the behaviour (a band above the outdoor
        /// air for a household in a hut, none for one person in a big hall), not this value.
        /// </summary>
        public const float HeatPerSecondPerBodySize = 0.21f;

        /// <summary>
        /// The room temperature above which a body adds nothing: the top of the person's own comfortable range.
        /// People in a warm, stuffy room open the door, the shutters or the smoke hole, so in summer a full house
        /// is no hotter for having people in it; body heat only builds up when the cold makes them close it.
        /// RimWorld's own heat pushers stop the same way, at <see cref="CompProperties_HeatPusher.heatPushMaxTemperature"/>.
        /// </summary>
        internal static float VentAbove(Pawn pawn) =>
            Health.TemperatureInjuryUtility.ComfortableTemperatureRange(pawn).max;

        /// <summary>Pushes the body heat of every spawned flesh pawn on <paramref name="map"/> whose interval falls
        /// on this tick into its room. Called once per tick from <see cref="RoomTracker.RoomTrackerTick"/>.</summary>
        public static void Tick(Map.Map map)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!HashInterval.IsHashIntervalTick(pawn.thingIDNumber, CompHeatPusher.HeatPushInterval)) continue;
                if (pawn.Dead || !pawn.RaceProps.IsFlesh) continue;
                RoomGroup? group = map.roomTracker.RoomAt(pawn.Position)?.Group;
                if (group == null || group.UsesOutdoorTemperature) continue;
                if (group.Temperature >= VentAbove(pawn)) continue;
                group.PushHeat(HeatPerSecondPerBodySize * pawn.BodySize);
            }
        }
    }
}
