using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>Food does not keep for ever.</b> Once a day, every town with a map loses a share of the food in its
    /// ledger, by the keeping its content gives each food (<see cref="FoodKeepingDef"/>): fresh meat and cooked food
    /// go off in days unless the weather is freezing, and faster the hotter it is; berries in a week or so; grain and
    /// roots a few percent a season heaped in the open, and much less once the town has a store building to keep
    /// them in; trail cake hardly at all.
    ///
    /// <para/><b>Why.</b> Before this nothing a town held ever spoiled (only corpses rotted), so a town that had
    /// once filled its barns was safe for ever, Lean rations had nothing to pull against, and a heat wave's "food
    /// spoils faster" was untrue. Real towns lost grain to damp and rats and meat to the warmth, which is why they
    /// built granaries, and dried, smoked and salted what they killed: the trail cake recipe is that, and now it
    /// matters.
    ///
    /// <para/><b>Which towns.</b> Only towns with a map: a town nobody has opened has its food modelled as a rate
    /// (<see cref="SettlementSubsistence"/>), not as a harvest put by, so there is nothing there to spoil. Food on
    /// the map itself (the few days issued for the cooks and the table) is left alone; it is eaten first.
    ///
    /// <para/><b>No roll.</b> Shares are rounded half up from whole units, in defName order.
    /// </summary>
    public static class StoreShrinkage
    {
        [ThreadStatic] private static Dictionary<ThingDef, FoodKeepingDef>? keepingByThing;
        [ThreadStatic] private static DefDatabase? keepingFrom;

        /// <summary>Daily entry point, on the larder's cadence: the pass that starts each day.</summary>
        public static void Tick()
        {
            if (Find.TickManager.TicksGame % GenDate.TicksPerDay != 0) return;
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            foreach (Settlement settlement in world.Settlements)
            {
                Map.Map? map = settlement.InteriorMap;
                if (map != null) RunDay(settlement, map);
            }
        }

        /// <summary>How a food keeps, or null when content gives it no keeping (it keeps).</summary>
        public static FoodKeepingDef? KeepingFor(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (keepingByThing == null || !ReferenceEquals(keepingFrom, DefDatabase.Global))
            {
                var map = new Dictionary<ThingDef, FoodKeepingDef>();
                IReadOnlyList<FoodKeepingDef> all = DefDatabase<FoodKeepingDef>.AllDefsListForReading;
                for (int i = 0; i < all.Count; i++)
                {
                    for (int t = 0; t < all[i].things.Count; t++) map[all[i].things[t]] = all[i];
                }
                keepingByThing = map;
                keepingFrom = DefDatabase.Global;
            }
            return keepingByThing.TryGetValue(def, out FoodKeepingDef? k) ? k : null;
        }

        /// <summary>
        /// How much faster than at 10°C fresh food spoils at <paramref name="temperature"/>: nothing at or below
        /// freezing, a ramp up to 1 at 10°C (<see cref="Things.RotUtility.RotRateAtTemperature"/>, the corpse rot
        /// curve), then doubling every ten degrees, up to four times at 30°C. The doubling is the Q10 rule of thumb
        /// for spoilage; the cap keeps a heat wave in the tropics from emptying a store in an hour.
        /// </summary>
        public static float WarmthFactor(float temperature)
        {
            float cool = Things.RotUtility.RotRateAtTemperature(temperature);
            if (temperature <= Things.RotUtility.FullRotRateTemperature) return cool;
            return Math.Min(4f, (float)Math.Pow(2.0, (temperature - Things.RotUtility.FullRotRateTemperature) / 10.0));
        }

        /// <summary>Whether a store building (any rung of the storage ladder) stands finished on <paramref name="map"/>.</summary>
        public static bool HasStoreBuilding(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<ThingDef> forms = StorageForms.All;
            for (int i = 0; i < forms.Count; i++)
            {
                if (map.listerThings.ThingsOfDef(forms[i]).Count > 0) return true;
            }
            return false;
        }

        /// <summary>The share of <paramref name="keeping"/>'s food lost in a day at <paramref name="temperature"/>.</summary>
        public static float DailyShare(FoodKeepingDef keeping, float temperature, bool stored)
        {
            float season = stored ? keeping.lossPerSeasonStored : keeping.lossPerSeasonOpen;
            float share = keeping.spoilPerDayWarm * WarmthFactor(temperature) + season / GenDate.DaysPerQuadrum;
            return Math.Min(1f, Math.Max(0f, share));
        }

        /// <summary>One day's loss for one town. Returns the nutrition lost.</summary>
        public static float RunDay(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));

            var held = new List<(ThingDef Def, int Count)>();
            foreach (KeyValuePair<ThingDef, int> kv in settlement.Stores)
            {
                if (kv.Value > 0 && kv.Key.IsNutritionGivingIngestible && KeepingFor(kv.Key) != null) held.Add((kv.Key, kv.Value));
            }
            if (held.Count == 0) return 0f;
            held.Sort((a, b) => string.CompareOrdinal(a.Def.defName, b.Def.defName));

            bool stored = HasStoreBuilding(map);
            float temperature = map.outdoorTemperature;
            float lostNutrition = 0f;
            for (int i = 0; i < held.Count; i++)
            {
                float share = DailyShare(KeepingFor(held[i].Def)!, temperature, stored);
                int lost = Math.Min(held[i].Count, (int)Math.Floor(held[i].Count * share + 0.5f));
                if (lost <= 0) continue;
                settlement.AddStore(held[i].Def, -lost);
                lostNutrition += lost * held[i].Def.ingestible!.nutrition;
            }

            if (lostNutrition > 0f) FoodWatch.Current.For(settlement.tile).spoiledSinceReading += lostNutrition;
            return lostNutrition;
        }

        /// <summary>The share of each perishable a day loses, for ordering what is eaten first: fresh before
        /// preserved. 0 for a food that keeps.</summary>
        public static float Perishability(ThingDef def)
        {
            FoodKeepingDef? k = KeepingFor(def);
            if (k == null) return 0f;
            return k.spoilPerDayWarm + k.lossPerSeasonOpen / GenDate.DaysPerQuadrum;
        }
    }
}
