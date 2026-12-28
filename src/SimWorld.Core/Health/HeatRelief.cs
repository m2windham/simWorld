using SimWorld.AI;
using SimWorld.Pawns;

namespace SimWorld.Health
{
    /// <summary>
    /// How much cooler the heat feels to a body in the shade, at rest, than to one working in the sun
    /// (backlog 107). Heatstroke here is driven by the air alone, the way RimWorld drives it, and its air is a
    /// shaded thermometer's: the sun on a worker's back and the heat their own work makes are not in it. So a
    /// settlement whose people sat out a heat wave under their roofs died exactly as fast as one that kept
    /// hauling in the noon sun, and the Dec 11 militarist-99 run lost 32 people in one day of one heat wave,
    /// babies, founders and the young alike.
    /// <para/>
    /// <b>The blueprint is real life.</b> Heat-stress limits for work are set against a wet-bulb globe
    /// temperature that counts the sun (ISO 7243, the ACGIH heat-stress TLVs): the same air allows several
    /// degrees more in the shade than in direct sun, and several more again for a body at rest than for one at
    /// hard work. Heat waves kill, but they kill the frail: the 2003 European heat wave's dead were
    /// overwhelmingly the old, and the healthy who rested indoors through it lived. So the air a pawn feels is
    /// the air less <see cref="ShadeDegrees"/> under a roof and less <see cref="RestDegrees"/> while it rests,
    /// lies, sleeps or is down; the old get <see cref="FrailShare"/> of that relief, because a body that sheds
    /// heat badly sheds it badly in the shade too.
    /// <para/>
    /// <b>Unsourced magnitudes.</b> The TLV tables put the gap between resting and heavy work, and between sun
    /// and shade, at several degrees each; the exact values below are this port's within that band, not
    /// literals from any table. <c>HeatReliefTests</c> pins the behaviour (shade and rest each help, together
    /// more, the old less) rather than the numbers.
    /// </summary>
    public static class HeatRelief
    {
        /// <summary>Degrees off the air under a roof: no sun on the body.</summary>
        public const float ShadeDegrees = 4f;

        /// <summary>Degrees off the air for a body that is not working.</summary>
        public const float RestDegrees = 5f;

        /// <summary>Share of the life expectancy past which a body sheds heat badly.</summary>
        public const float FrailAgeShare = 0.85f;

        /// <summary>Share of the relief the frail get.</summary>
        public const float FrailShare = 0.5f;

        /// <summary>Degrees to take off the air this pawn stands in, for heatstroke only: shade and rest, and a small
        /// child kept wet and fanned by a grown-up (<see cref="ChildCooling"/>).</summary>
        public static float Degrees(Pawn pawn)
        {
            float relief = ShadeAndRestDegrees(pawn);
            if (pawn.Spawned && ChildCooling.IsBeingCooled(pawn)) relief += ChildCooling.SpongedDegrees;
            return relief;
        }

        /// <summary>The shade and rest part of <see cref="Degrees"/>, without anybody's help.</summary>
        public static float ShadeAndRestDegrees(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Map == null) return 0f;
            float relief = 0f;
            if (pawn.Map.roofGrid.Roofed(pawn.Position)) relief += ShadeDegrees;
            if (IsResting(pawn)) relief += RestDegrees;
            if (IsFrail(pawn)) relief *= FrailShare;
            return relief;
        }

        /// <summary>Not working: down, asleep, lying down, waiting out the heat or eating.</summary>
        public static bool IsResting(Pawn pawn)
        {
            if (pawn.Downed || pawn.Asleep) return true;
            JobDef? job = pawn.jobs?.curJob?.def;
            return job != null
                && (job == JobDefOf.LayDown || job == JobDefOf.Ingest || job == SafeTemperatureJobDefOf.Wait_SafeTemperature
                    // Sitting by a child with a wet cloth is no heavy work (ChildCooling).
                    || job == ChildCoolingDefOf.CoolChild);
        }

        /// <summary>Old enough that the body sheds heat badly.</summary>
        public static bool IsFrail(Pawn pawn)
        {
            float expectancy = pawn.RaceProps.lifeExpectancy;
            return expectancy > 0f && pawn.ageTracker.AgeBiologicalYearsFloat >= expectancy * FrailAgeShare;
        }
    }
}
