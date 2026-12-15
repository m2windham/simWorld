using SimWorld.Defs;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// What a carer brings to somebody who cannot feed themselves: food the mouth can hold. A meal for whoever can
    /// eat a meal; for a baby, a little from the grain store, not a grown man's bowl.
    /// <para/>
    /// <b>The defect this closes.</b> <see cref="WorkGiver_FeedPatient"/> brought the best food by optimality, and
    /// <see cref="JobDriver_Warden_Feed"/> feeds at least one whole unit of it
    /// (<see cref="Crafting.FoodUtility.WillIngestStackCountOf"/>). A baby's stomach is body size 0.2 × food max 0.3
    /// = 0.06 nutrition, a simple meal is 0.9, so every feeding put fifteen times what the baby could hold into it and
    /// threw the rest away, eight or so feedings a day as the little stomach emptied. Measured on the cold arc (heatfix
    /// lane, seeds 12, 22 and 29 to day 330): a baby ate 4 to 5 nutrition a day against the 0.48 its hunger rate
    /// burns, and the town's babies ate 0.55 to 0.99 per head of population per day, a quarter to two fifths of
    /// everything the town ate, while the field was sized for what they burn
    /// (<see cref="HuntingInitiative.NutritionEatenPerDay"/>). On a cold world whose store already ran to a
    /// fortnight a head at the end of summer, that leak decided which winters ended in a famine.
    /// <para/>
    /// <b>Real-world precedent.</b> An infant was nursed, and weaned on pap or panada, a few spoonfuls of grain
    /// boiled in water or milk, taken from the household's own pot (Valerie Fildes, <i>Breasts, Bottles and
    /// Babies</i>, 1986): nobody set a full adult portion before a baby and threw out what it did not eat. RimWorld
    /// (Biotech, recalled, not checked) never feeds a baby an adult meal either: a baby is nursed or given baby food,
    /// milk or the like. This port has neither nursing nor baby food, so the carer takes the baby's share from food
    /// that comes in small units (raw grain, a unit of which is 0.05) when there is any; a baby fed where only meals
    /// are to hand is still fed, and wastes the rest as before.
    /// </summary>
    public static class FeedingPortion
    {
        /// <summary>
        /// Whether one unit of <paramref name="food"/> fits in <paramref name="eater"/>'s stomach when it is empty:
        /// false when a single unit is more than the whole stomach holds, so feeding it throws food away whatever the
        /// eater's hunger. True for any adult and any food this port ships; false for a baby and a meal.
        /// </summary>
        public static bool FitsTheMouth(Pawn eater, ThingDef food)
        {
            float perUnit = food?.ingestible?.nutrition ?? 0f;
            Needs.Need_Food? need = eater?.needs?.food;
            if (need == null || perUnit <= 0f) return true;
            return perUnit <= need.MaxLevel;
        }
    }
}
