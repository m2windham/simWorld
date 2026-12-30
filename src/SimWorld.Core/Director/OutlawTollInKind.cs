using System;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// The outlaws' toll paid in food where the silver runs out (Dec 28 town-choices playtest, trader seed 101: a band
    /// of 8 asked 240 silver of a town that had spent its last coin trading, so paying them off was never on the table
    /// and the player was left with a posse that was beaten off).
    ///
    /// <para/><b>Real-world shape.</b> Protection was paid in whatever a place had. Danegeld was often raised in kind,
    /// the "black rent" Scottish border farms paid the reivers was meal and cattle as often as coin, and the brigands
    /// of the Mezzogiorno and the Balkans took grain, cheese and sheep from villages that had no money at all. A band
    /// that robs the carts for food will take food to stay off them. So when <see cref="OutlawDealings.Toll"/> is more
    /// silver than the town holds, the town pays every coin it has and the rest in food.
    ///
    /// <para/><b>The rate</b> is the one a robbery already puts on the two: each robber carries off
    /// <see cref="OutlawRoads.SilverPerRobber"/> silver and <see cref="OutlawRoads.DaysOfFoodPerRobber"/> days of one
    /// person's food (<see cref="OutlawRoads.Rob"/>), so a day of one person's food stands for
    /// <see cref="SilverPerPersonDay"/> silver. One figure for both, so a toll in kind is never a cheaper way out of a
    /// robbery than the robbery itself.
    ///
    /// <para/><b>The reserve.</b> The food comes only from what the town can spare above what it keeps back
    /// (<see cref="MetalImport.SpareOverStock"/>): the store against its next lean season, the line it draws when it
    /// pays a neighbour for ore in food, and in a market age the larger stock it buys toward. A town does not buy off
    /// a band with its seed corn. A town that can't cover the toll from its silver and its spare food together is
    /// refused, and told how short it is.
    ///
    /// <para/>No roll; a reading and a payment. The food leaves the town's stores by def name, as a robbery's does.
    /// </summary>
    public static class OutlawTollInKind
    {
        /// <summary>Silver a day of one person's food stands for: what a robber takes of each, set against each other.</summary>
        public const float SilverPerPersonDay = OutlawRoads.SilverPerRobber / OutlawRoads.DaysOfFoodPerRobber;

        /// <summary>How a toll splits between silver and food for one town.</summary>
        public readonly struct Split
        {
            public Split(int toll, int silver, int foodDays, float foodNutrition, float spareNutrition)
            {
                Toll = toll;
                Silver = silver;
                FoodDays = foodDays;
                FoodNutrition = foodNutrition;
                SpareNutrition = spareNutrition;
            }

            /// <summary>The toll, in silver.</summary>
            public int Toll { get; }

            /// <summary>The silver paid: all the town holds, up to the toll.</summary>
            public int Silver { get; }

            /// <summary>Days of one person's food paid for the silver the town is short; 0 when the silver covers it.</summary>
            public int FoodDays { get; }

            /// <summary><see cref="FoodDays"/> in nutrition.</summary>
            public float FoodNutrition { get; }

            /// <summary>The food the town can spare, in nutrition (negative when it holds less than its reserve).</summary>
            public float SpareNutrition { get; }

            /// <summary>Whether the town's silver and spare food together cover the toll.</summary>
            public bool Covered => FoodNutrition <= Math.Max(0f, SpareNutrition) + 1e-3f;

            /// <summary>Days of one person's food the town can spare, rounded down.</summary>
            public int SpareDays => SpareNutrition <= 0f ? 0 : (int)Math.Floor(SpareNutrition / PunitiveStrike.NutritionPerHeadPerDay + 1e-4f);
        }

        /// <summary>How <paramref name="toll"/> silver would be paid from <paramref name="town"/> now: its silver first,
        /// the rest as days of food at <see cref="SilverPerPersonDay"/>.</summary>
        public static Split SplitFor(CoreSettlement town, int toll)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            int held = SilverHeld(town);
            int silver = Math.Max(0, Math.Min(held, toll));
            int shortBy = Math.Max(0, toll - silver);
            int days = shortBy <= 0 ? 0 : (int)Math.Ceiling(shortBy / SilverPerPersonDay - 1e-4f);
            float spare = shortBy <= 0 ? 0f : MetalImport.SpareOverStock(town, town.InteriorMap);
            return new Split(toll, silver, days, days * PunitiveStrike.NutritionPerHeadPerDay, spare);
        }

        /// <summary>Takes the split's silver and food out of <paramref name="town"/>'s stores. Returns the nutrition
        /// actually taken. The caller has checked <see cref="Split.Covered"/>.</summary>
        public static float Take(CoreSettlement town, Split split)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            ThingDef? silverDef = EconomyThingDefOf.Silver;
            if (split.Silver > 0 && silverDef != null) town.AddStore(silverDef, -split.Silver);
            float took = 0f;
            if (split.FoodNutrition <= 0f) return took;
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(town))
            {
                if (took >= split.FoodNutrition - 1e-4f) break;
                float each = food.ingestible!.nutrition;
                if (each <= 0f) continue;
                int units = Math.Min(count, (int)Math.Ceiling((split.FoodNutrition - took) / each - 1e-4f));
                if (units <= 0) continue;
                town.AddStore(food, -units);
                took += units * each;
            }
            return took;
        }

        /// <summary>What the toll comes to, in words: "240 silver", "120 silver and about 40 days of one person's food",
        /// or "about 120 days of one person's food" when the town has no silver.</summary>
        public static string Words(Split split)
        {
            if (split.FoodDays <= 0) return Num(split.Silver) + " silver";
            string food = "about " + Num(split.FoodDays) + (split.FoodDays == 1 ? " day" : " days") + " of one person's food";
            return split.Silver > 0 ? Num(split.Silver) + " silver and " + food : food;
        }

        /// <summary>Why <paramref name="town"/> can't pay the split; null when it can.</summary>
        public static string? Refusal(CoreSettlement town, Split split)
        {
            if (split.Covered) return null;
            int need = split.FoodDays;
            string spare = split.SpareDays <= 0
                ? "no food to spare"
                : "only about " + Num(split.SpareDays) + " days of one person's food to spare";
            return town.name + " has " + Num(split.Silver) + " silver and " + spare + ". The band wants "
                + Num(split.Toll) + " silver, or food for what's short: about " + Num(need) + " days' worth.";
        }

        private static int SilverHeld(CoreSettlement town)
        {
            ThingDef? silver = EconomyThingDefOf.Silver;
            return silver == null ? 0 : town.StoreCountOf(silver);
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
