using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// The town's own store of the metals it can make: the everyday bronze, iron and steel a working town keeps in
    /// use and in hand, beside what its arms, armour and buildings call for (system: crafting.materialladder).
    ///
    /// <para/><b>The problem.</b> <see cref="SmeltingInitiative"/> smelted only for what a bill or a site still
    /// wanted (<see cref="MaterialLadder.MetalWanted"/>): a blade for a citizen who fights better than they shoot, a
    /// helmet, a building's fittings. A town whose people all kept their bows, or whose smithy was not yet standing,
    /// had nothing calling for bronze at all, and the Bronze age's "50 bronze cast" waited on nothing but a reason:
    /// the Dec 13 hands-off run on seed 99 read "nothing calls for bronze" from day 157 to day 600.
    ///
    /// <para/><b>Real-life analogue.</b> A Bronze Age town cast for far more than war. Sickles, axes, chisels, awls,
    /// pins, razors, cauldrons and mirrors were bronze; the Pylos tablets list bronze issued to some 270 smiths; and
    /// bronze was kept as wealth, in hoards of scrap and in the oxhide ingots the Uluburun ship carried by the ton.
    /// Iron took the tools when it came, but bronze stayed the metal that was cast (vessels, lamps, mirrors, bells)
    /// for a thousand years after. So a town that can make a metal keeps a store of it, and casts to fill it.
    ///
    /// <para/><b>What is kept.</b> Every metal the town can get (<see cref="MaterialLadder.CanGet"/>) that a
    /// researched recipe makes, except one that only goes into another metal the town can get: copper once bronze can
    /// be cast, iron once it can be made into steel. Bronze is kept beside iron, as it was. Nothing is kept of a
    /// metal the town cannot get, so the ore is still the town's to secure, by mining, prospecting or trade; once it
    /// has the ore and the know-how, it casts.
    ///
    /// <para/><b>How much.</b> <see cref="UnitsPerCitizen"/> for each living citizen, so a growing town keeps
    /// casting. The store is counted on the map and in the ledger. Arms, armour and buildings draw on it like any
    /// other metal and it is cast again; only the optional upgrade of a door or wall to metal
    /// (<see cref="MaterialLadder.BestBuildingMetal"/>) leaves it alone, so the store is not melted into doors.
    ///
    /// <para/>Stateless: the target is read off the map, the ledger and the roster each pass. Translation, recorded
    /// in <c>docs/status.json</c> (crafting.materialladder): RimWorld's player keeps a stock of steel by hand.
    /// </summary>
    public static class MetalStore
    {
        /// <summary>
        /// Units of each kept metal held for every living citizen. Not sourced as a number: on this content's scale a
        /// helmet takes 15 (about a kilo and a half of bronze in life), so a unit is about a hundred grams, and a
        /// household's everyday bronze (a sickle, a knife, awls, pins) was a few hundred grams a head. Pinned by
        /// tests that the store grows with the town and stops when full, not by this value.
        /// </summary>
        public const int UnitsPerCitizen = 2;

        /// <summary>The metals the town on <paramref name="map"/> keeps a store of, by defName.</summary>
        public static List<ThingDef> Kept(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var made = new List<ThingDef>();
            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                if (!MaterialLadder.IsMetallurgy(recipes[r]) || !recipes[r].AvailableNow) continue;
                foreach (ThingDefCountClass product in recipes[r].products!)
                {
                    if (!made.Contains(product.thingDef) && MaterialLadder.CanGet(map, product.thingDef)) made.Add(product.thingDef);
                }
            }
            var kept = new List<ThingDef>();
            for (int i = 0; i < made.Count; i++)
            {
                if (!GoesIntoAnother(made[i], made)) kept.Add(made[i]);
            }
            kept.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            return kept;
        }

        /// <summary>The store the town on <paramref name="map"/> keeps of <paramref name="metal"/>: zero for a map
        /// with no settlement, and for a metal not <see cref="Kept"/>.</summary>
        public static int Target(Map.Map map, ThingDef metal)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int citizens = LivingCitizens(map);
            if (citizens == 0 || metal == null || !Kept(map).Contains(metal)) return 0;
            return citizens * UnitsPerCitizen + AgeStillAsks(metal);
        }

        /// <summary>
        /// Units of <paramref name="metal"/> the town's current age still asks to be made (an
        /// <see cref="EraCondition_Made"/> naming it, less what the town has made of it), or zero. The store grows by
        /// this much while the ask stands, so the furnace keeps working toward it.
        /// <para/><b>Why.</b> A household's store is a few units a head, and the industrial age asks for 500 steel made:
        /// a town whose plate, guns and works were all supplied stopped at the store and stood at 360 of 500 steel for
        /// the last 240 days of a 600-day run (Dec 19, hands-off seed 99), buying iron ore it then had no call to work.
        /// An industrial town did not stop making steel when its homes had their share: its works ran for rails,
        /// engines, bridges and the next building. Counted toward the age only once made, as before.
        /// </summary>
        public static int AgeStillAsks(ThingDef metal)
        {
            if (metal == null) return 0;
            EraDef? era = Find.ResearchManager?.CurrentEra;
            if (era == null) return 0;
            int rest = 0;
            for (int i = 0; i < era.conditions.Count; i++)
            {
                if (era.conditions[i] is not EraCondition_Made made || !made.things.Contains(metal)) continue;
                int done = 0;
                for (int t = 0; t < made.things.Count; t++) done += Find.ResearchManager!.Industry.MadeCount(made.things[t]);
                rest = Math.Max(rest, made.count - done);
            }
            return rest;
        }

        /// <summary>
        /// What the store still lacks, by metal, before what lies on the map: each kept metal's target less what the
        /// ledger holds of it. <see cref="MaterialLadder.MetalWanted"/> adds it to the smithies' and the sites' wants
        /// and takes off the map's stock, so a bar on the map or in the ledger counts once.
        /// </summary>
        public static Dictionary<ThingDef, int> WantedBeforeMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            var wanted = new Dictionary<ThingDef, int>();
            int citizens = LivingCitizens(map);
            if (citizens == 0) return wanted;
            World.Settlement? settlement = HuntingInitiative.SettlementFor(map);
            foreach (ThingDef metal in Kept(map))
            {
                int lacking = citizens * UnitsPerCitizen + AgeStillAsks(metal) - (settlement?.StoreCountOf(metal) ?? 0);
                if (lacking > 0) wanted[metal] = lacking;
            }
            return wanted;
        }

        private static int LivingCitizens(Map.Map map)
        {
            World.Settlement? settlement = HuntingInitiative.SettlementFor(map);
            if (settlement == null) return 0;
            int n = 0;
            IReadOnlyList<Pawns.Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) n++;
            }
            return n;
        }

        /// <summary>Whether a researched recipe turns <paramref name="metal"/> into another of
        /// <paramref name="made"/>: copper into bronze, iron into steel.</summary>
        private static bool GoesIntoAnother(ThingDef metal, List<ThingDef> made)
        {
            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!MaterialLadder.IsMetallurgy(recipe) || !recipe.AvailableNow || recipe.ingredients == null) continue;
                bool takes = false;
                foreach (IngredientCount ingredient in recipe.ingredients)
                {
                    if (ReferenceEquals(Guild.FixedDefOf(ingredient), metal)) takes = true;
                }
                if (!takes) continue;
                foreach (ThingDefCountClass product in recipe.products!)
                {
                    if (!ReferenceEquals(product.thingDef, metal) && made.Contains(product.thingDef)) return true;
                }
            }
            return false;
        }
    }
}
