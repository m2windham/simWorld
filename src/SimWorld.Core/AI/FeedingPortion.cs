using System;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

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
    /// are to hand is still fed, and since the kidfood lane leaves the rest of the meal as leftovers.
    /// <para/>
    /// <b>A child's portion (kidfood lane).</b> A child of 3 to 13 feeding itself took a whole meal the same way: its
    /// stomach is body size 0.5 × food max 0.7 = 0.35, it eats when that is down to a third, so each 0.9 meal put
    /// about 0.25 into it and threw 0.65 away. Measured over four days with a pile of plain meals: a six-year-old
    /// ate 3.6 nutrition a day against the 1.1 it burns, a fifteen-year-old (0.81 stomach) 2.0 against 1.4, and an
    /// adult 1.8 against 1.6; on raw grain the six-year-old ate 1.1. In a real household the pot stays on the
    /// hearth: a child is served a child's bowl and the rest stays in the pot for the next one, nobody empties a
    /// grown man's bowl into the midden. So when one unit of a food is more than the eater's whole stomach
    /// (<see cref="FitsTheMouth"/> false: a child, a teenager or a baby given a meal) it eats what its stomach
    /// takes and the rest of the meal stays as <see cref="FeedingPortionDefOf.Leftovers"/>, cooked food in small
    /// units, on the spot (<see cref="EatServing"/>). A hungry child goes to leftovers before it opens a fresh meal
    /// when they would leave it no worse a memory (<see cref="JobGiver_GetFood.BestFoodFor"/>), and a carer feeding
    /// a baby brings them ahead of raw grain. An adult's meal fits its stomach, so adults eat exactly as before.
    /// RimWorld's own <c>Thing.Ingested</c> takes whole units and wastes the overflow (recalled), which is what this
    /// port did; the arc changes nothing here, it is a plain household fact.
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
            /// <summary>
        /// Puts <paramref name="count"/> units of <paramref name="food"/> into <paramref name="eater"/>. Where one unit
        /// is more than the eater's stomach holds (<see cref="FitsTheMouth"/>), only what the stomach takes is eaten,
        /// to the nearest leftovers unit, and the rest stays as leftovers at <paramref name="at"/> on
        /// <paramref name="map"/>. Otherwise, or with no map, the whole serving is eaten and any overflow wasted, as
        /// before. Returns the nutrition eaten.
        /// </summary>
        public static float EatServing(Pawn eater, ThingDef food, int count, Map.Map? map, IntVec3 at)
        {
            Needs.Need_Food? need = eater?.needs?.food;
            float perUnit = food?.ingestible?.nutrition ?? 0f;
            if (need == null || food == null || count <= 0) return 0f;
            float served = perUnit * count;
            ThingDef? leftovers = FeedingPortionDefOf.Leftovers;
            float leftUnit = leftovers?.ingestible?.nutrition ?? 0f;
            if (FitsTheMouth(eater!, food) || map == null || leftovers == null || leftUnit <= 0f || food == leftovers)
            {
                need.Eat(served);
                return served;
            }

            float wanted = Math.Max(0f, need.NutritionWanted);
            // Round the leftovers down, so the eater always gets at least what it wants (the stomach clamps the rest).
            int left = (int)Math.Floor((served - wanted) / leftUnit + 1e-4f);
            if (left < 0) left = 0;
            float eaten = served - left * leftUnit;
            need.Eat(eaten);
            if (left > 0) PutDown(leftovers, left, map, at);
            return eaten;
        }

        /// <summary>Adds <paramref name="count"/> leftovers to a stack of them on <paramref name="at"/> with room, or
        /// lays down a new one.</summary>
        private static void PutDown(ThingDef leftovers, int count, Map.Map map, IntVec3 at)
        {
            if (!GenGrid.InBounds(at, map)) return;
            var here = map.thingGrid.ThingsListAt(at);
            for (int i = 0; i < here.Count && count > 0; i++)
            {
                Thing t = here[i];
                if (t.def != leftovers || t.Destroyed) continue;
                int room = leftovers.stackLimit - t.stackCount;
                if (room <= 0) continue;
                int add = Math.Min(room, count);
                t.stackCount += add;
                count -= add;
            }
            while (count > 0)
            {
                Thing pile = ThingMaker.MakeThing(leftovers);
                pile.stackCount = Math.Min(count, Math.Max(1, leftovers.stackLimit));
                count -= pile.stackCount;
                GenSpawn.Spawn(pile, at, map);
            }
        }
    }

    /// <summary>The defs a child's portion binds by name (kidfood lane, <see cref="FeedingPortion"/>).</summary>
    [DefOf]
    public static class FeedingPortionDefOf
    {
        /// <summary>What is left of a meal after a child's portion: cooked food in small units.</summary>
        public static ThingDef Leftovers = null!;
    }
}
