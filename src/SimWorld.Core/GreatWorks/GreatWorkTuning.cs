namespace SimWorld.GreatWorks
{
    /// <summary>
    /// The great work's pace and its hard-times rules. Judgement unless a comment sources it; tests pin the
    /// behaviour (it needs materials, it needs hands, hard times stop it), not these literals.
    /// </summary>
    public static class GreatWorkTuning
    {
        /// <summary>How often the work is read and advanced: an hour of game time.</summary>
        public const int CheckIntervalTicks = 2500;

        /// <summary>Hours in one builder-day: a mason's working day.</summary>
        public const float HoursPerBuilderDay = 8f;

        /// <summary>Cut blocks one rough stone yields. Sourced: the shipped stonecutting recipes and RimWorld's
        /// make 20 blocks from one chunk (Recipes_Stonecutting.xml).</summary>
        public const int BlocksPerChunk = 20;

        /// <summary>
        /// Below this outdoor temperature (°C) masonry stops. Real building seasons ended at the frost: lime mortar
        /// will not set when it freezes, so medieval masons covered the walls in straw for the winter and went home.
        /// </summary>
        public const float FrostCelsius = 0f;

        /// <summary>Food on hand per person below which the town stops sparing hands for the work: the same
        /// line as the "Low food" alert (<see cref="Alerts.Alert_LowFood.NutritionThresholdPerColonist"/>).</summary>
        public static float HungryNutritionPerPerson => Alerts.Alert_LowFood.NutritionThresholdPerColonist;
    }
}
