using SimWorld.AI;
using SimWorld.Pawns;

namespace SimWorld.Health
{
    /// <summary>
    /// How much warmer the cold feels to a body wrapped up or under bedding than the bare air says (backlog 94).
    /// Hypothermia here is driven by the air and the wearer's clothes, the way RimWorld drives it, and a baby
    /// wears nothing: a newborn's comfortable floor is the bare human's 16 °C, so it took hypothermia in any
    /// room that fell below 6 °C. The Dec 11 runs lost 35 babies to hypothermia, five to eight at a time in one
    /// cold snap (hands-off 99 on day 236, trader 99 on day 234), while the adults beside them, in robes and
    /// parkas, came through.
    /// <para/>
    /// <b>The blueprint is real life.</b> No people has left its infants bare. Babies were swaddled, wrapped in
    /// skins and furs, carried against a parent and slept beside one, in every age and climate, and a winter
    /// night was slept through under covers. So a baby is always <see cref="SwaddleDegrees"/> warmer than the
    /// air, about what a robe gives an adult, and anyone lying in a bed is <see cref="BeddingDegrees"/> warmer
    /// again. A hard frost in an unheated room still kills: the relief moves where the danger starts, it does
    /// not remove it, and a baby is still carried to a warm house (<see cref="BabySafetyUtility"/>) by the same
    /// reading of the air it always used.
    /// <para/>
    /// <b>Unsourced magnitudes.</b> Clothing and bedding insulation is measured in clo, not degrees, and its
    /// worth in degrees depends on wind and work; the values below are this port's, chosen to sit beside the
    /// robe's 12 and shirt's 4 in Apparel_Basic.xml. <c>ColdReliefTests</c> pins the behaviour (a wrapped baby
    /// comes through a cold room and dies in a hard frost; bedding helps) rather than the numbers. Heat is
    /// untouched: a baby is unwrapped when it is hot, as it always was (<see cref="HeatRelief"/>).
    /// </summary>
    public static class ColdRelief
    {
        /// <summary>Degrees a baby's swaddling and wraps add, about a robe's worth.</summary>
        public const float SwaddleDegrees = 10f;

        /// <summary>Degrees bedding adds to anyone lying in a bed.</summary>
        public const float BeddingDegrees = 6f;

        /// <summary>Degrees to add to the air this pawn lies or stands in, for hypothermia only.</summary>
        public static float Degrees(Pawn pawn)
        {
            if (!pawn.Spawned || !pawn.RaceProps.Humanlike) return 0f;
            return Degrees(IsSwaddled(pawn), pawn.InBed());
        }

        /// <summary>The relief for a body <paramref name="swaddled"/> or not, <paramref name="inBed"/> or not.</summary>
        public static float Degrees(bool swaddled, bool inBed) =>
            (swaddled ? SwaddleDegrees : 0f) + (inBed ? BeddingDegrees : 0f);

        /// <summary>A baby: too young to keep itself warm, so somebody has wrapped it.</summary>
        public static bool IsSwaddled(Pawn pawn) =>
            pawn.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Baby;
    }
}
