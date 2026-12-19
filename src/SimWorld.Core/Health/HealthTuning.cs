namespace SimWorld.Health
{
    /// <summary>Health constants (RimWorld: <c>Verse.HealthTuning</c>). Content-independent knobs live here.</summary>
    public static class HealthTuning
    {
        /// <summary>Consciousness below this cannot stay awake: the pawn is downed.</summary>
        public const float ConsciousnessAwakeThreshold = 0.3f;

        /// <summary>A capacity at or below this counts as absent.</summary>
        public const float MinCapableLevel = 0.0001f;

        public const int HealInterval = 600;
        /// <summary>60,000 ticks / <see cref="HealInterval"/>.</summary>
        public const int HealIntervalsPerDay = 100;
        public const float BaseHealPerDay = 8f;
        public const float LyingDownHealBonusPerDay = 4f;
        /// <summary>Extra healing per day for a tended wound, × tend quality.</summary>
        public const float TendedHealPerDay = 22f;

        public const int BleedInterval = 60;
        public const float MinBleedRateToBleed = 0.1f;
        /// <summary>Blood-loss severity gained per bleed-rate unit per <see cref="BleedInterval"/> (rate 1 ⇒ 1.0/day).</summary>
        public const float BloodLossPerBleedUnitPerInterval = 0.001f;

        /// <summary>Total injury severity at which any flesh pawn dies regardless of parts.</summary>
        public const float LethalDamageThreshold = 150f;

        public const float BecomePermanentBaseChance = 0.02f;

        /// <summary>Delay before an untended wound rolls for infection.</summary>
        public static readonly IntRange InfectionDelayRange = new IntRange(15000, 45000);

        /// <summary>Malnutrition severity per 150-tick need interval while starving (0.113/day).</summary>
        public const float MalnutritionSeverityPerInterval = 0.113f / 400f;

        /// <summary>The least share of <see cref="MalnutritionSeverityPerInterval"/> a fed body heals at, however long it
        /// went hungry before (<see cref="Pawns.Pawn.WastingRecovery"/>). Not sourced: recovery after a season of famine
        /// takes weeks, not days.</summary>
        public const float WastingRecoveryFloor = 0.25f;

        /// <summary>The most a small body's starving is sped up (<see cref="Pawns.Pawn.StarvingFrailty"/>): a baby. Not
        /// sourced.</summary>
        public const float StarvingFrailtyMax = 2f;

        /// <summary>Random spread applied to a tend's quality.</summary>
        public const float TendQualityVariance = 0.25f;

        /// <summary>
        /// How fast one case of a disease is fought, against the pawn's own immunity gain speed (RimWorld:
        /// <c>ImmunityRecord.ImmunityChangePerTick</c> scales the sick gain by 0.8 to 1.2, drawn per disease
        /// instance; the decompile has it, the wiki does not, and main's #105 left it open as "the
        /// immunity-gain spread"). One person throws off one infection in a day and is laid low by the next:
        /// real infections differ, by the germ and by the day, and the race against an infection is close
        /// enough that this spread decides some of them.
        /// </summary>
        public static readonly FloatRange ImmunityGainSpreadRange = new FloatRange(0.8f, 1.2f);

        /// <summary>
        /// How much dressing an infected wound slows the infection before anything better than poultice,
        /// drainage and rest is known: half of what RimWorld's tend does (<c>severityPerDayTended</c>), which is
        /// read here as what carbolic irrigation and clean dressings achieve (backlog 65). Before Lister an
        /// infected wound was cleaned, drained and dressed and the body had to win; pyaemia and hospital
        /// gangrene killed most of the wounded who died in the American Civil War and the Crimea. This port's
        /// own number, sized so that a pre-industrial town loses roughly a quarter to a third of its wound
        /// infections, pinned by behaviour in WoundInfectionTreatmentTests, not as this literal.
        /// </summary>
        public const float PreModernInfectionTreatmentFactor = 0.5f;
    }
}
