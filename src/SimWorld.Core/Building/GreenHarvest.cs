using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Weather;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Which unripe plants of a town's fields are cut green, and how many: only enough to bridge the gap to the
    /// harvest, the ripest first (farming lane). <see cref="WorkGiver_GrowerHarvest.EarlyHarvestWanted"/> asks this
    /// for every food crop standing in a field.
    ///
    /// <para/><b>What was wrong.</b> The early harvest opened on the food economy's one shortage figure
    /// (<see cref="HuntingInitiative.ShortOfFood(Map.Map)"/>: less than four days of food held), and while it was
    /// open every food plant past <see cref="PlantProperties.harvestMinGrowth"/> was harvest work. A crop's yield
    /// scales with its growth (<see cref="Plant.Harvest"/>), so a short town cut its whole field at 65 to 80 percent
    /// and threw a quarter to a third of the year's grain away, days before it would have ripened; and since a
    /// short town is short again a week later, it did so field after field (the Dec 15 cold runs).
    ///
    /// <para/><b>Real-life analogue.</b> Hungry farmers do eat green: green wheat parched as freekeh, the first
    /// early potatoes lifted, the "hungry gap" before the harvest bridged with whatever the field could spare. But
    /// they cut only what they must to reach the harvest, from the rows furthest on, and they eat their stores,
    /// hunt, forage and buy first; mowing a whole field at half growth when it would ripen in a few days is the
    /// famine-maker every farming people warned against. So a plant is cut green here only when both hold:
    /// <list type="bullet">
    /// <item>the larder is low (the same four-day figure: before that a farmer waits, because a plant cut later is
    /// a plant cut riper), and</item>
    /// <item>what the town holds, with the field's ripe yield arriving as each plant ripens, would run out before
    /// the field feeds it (<see cref="Shortfall"/>).</item>
    /// </list>
    /// and then only the ripest plants whose green yield covers the smaller of that shortfall and what tops the larder
    /// back up to four days: the gap is bridged a few days at a time, so what is still standing keeps growing.
    ///
    /// <para/>Wild food is not this class's: foraging what grows wild is not cutting a sown field short, and keeps the
    /// plain larder rule. No roll; a pure function of the map, its people and the clock, read once per map per tick.
    /// </summary>
    public static class GreenHarvest
    {
        private static Map.Map? memoMap;
        private static int memoTick = -1;
        private static readonly HashSet<int> memoWanted = new HashSet<int>();
        private static readonly List<(Plant Plant, float Days, float Yield)> field = new List<(Plant, float, float)>();
        private static readonly List<(Plant Plant, float Yield)> candidates = new List<(Plant, float)>();

        /// <summary>Whether <paramref name="plant"/>, an unripe food crop standing in a field, is one of those its town
        /// cuts green now. See the class doc.</summary>
        public static bool Wanted(Plant plant)
        {
            if (plant == null) throw new ArgumentNullException(nameof(plant));
            Map.Map? map = plant.Map;
            if (map == null || plant.FullyGrown || !plant.HarvestableNow) return false;
            int tick = Find.TickManager.TicksGame;
            if (!ReferenceEquals(map, memoMap) || tick != memoTick)
            {
                memoWanted.Clear();
                Choose(map, memoWanted);
                memoMap = map;
                memoTick = tick;
            }
            return memoWanted.Contains(plant.thingIDNumber);
        }

        /// <summary>Whether <paramref name="plant"/> is a sown food crop: a non-tree plant in a growing zone whose
        /// harvest is eaten. Only these are this class's; wild food keeps the larder rule.</summary>
        public static bool IsFieldFood(Plant plant)
        {
            PlantProperties? props = plant.def.plant;
            if (props == null || props.IsTree || !(props.harvestedThingDef?.IsNutritionGivingIngestible ?? false)) return false;
            return plant.Spawned && plant.Map!.zoneManager.ZoneAt(plant.Position) is Zone_Growing;
        }

        /// <summary>The nutrition one plant of <paramref name="props"/> yields at full growth, at this difficulty.</summary>
        public static float RipeYield(PlantProperties props) =>
            props.harvestYield * (props.harvestedThingDef?.ingestible?.nutrition ?? 0f) * Director.DifficultyUtility.CropYieldFactor;

        /// <summary>
        /// The most food the town on <paramref name="map"/> would be short of before its fields feed it, in nutrition:
        /// walking its field food plants in the order they ripen, the largest gap between what its people will have
        /// eaten by the day a plant ripens and what it holds now plus every plant that ripened before. 0 when what it
        /// holds carries it plant to plant to the end of the field. A plant that ripens past
        /// <see cref="HarvestCalendar.HorizonDays"/> is not counted on.
        /// </summary>
        public static float Shortfall(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            float eaten = HuntingInitiative.NutritionEatenPerDay(settlement, map);
            if (eaten <= 0f) return 0f;
            GatherField(map);
            return Shortfall(HuntingInitiative.NutritionAvailable(settlement, map), eaten);
        }

        private static float Shortfall(float held, float eatenPerDay)
        {
            float peak = 0f, have = held;
            for (int i = 0; i < field.Count; i++)
            {
                if (float.IsPositiveInfinity(field[i].Days)) break;
                peak = Math.Max(peak, eatenPerDay * field[i].Days - have);
                have += field[i].Yield;
            }
            return peak;
        }

        private static void Choose(Map.Map map, HashSet<int> wanted)
        {
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            if (!HuntingInitiative.ShortOfFood(settlement, map)) return;
            float eaten = HuntingInitiative.NutritionEatenPerDay(settlement, map);
            if (eaten <= 0f) return;
            float held = HuntingInitiative.NutritionAvailable(settlement, map);

            GatherField(map);
            float shortfall = Shortfall(held, eaten);
            if (shortfall <= 0f) return;

            // Ripe plants already standing are food on its way to the barn: they count toward the top-up.
            float ripeStanding = 0f;
            candidates.Clear();
            for (int i = 0; i < field.Count; i++)
            {
                Plant p = field[i].Plant;
                if (p.FullyGrown) ripeStanding += field[i].Yield;
                else if (p.HarvestableNow) candidates.Add((p, field[i].Yield * p.Growth));
            }
            float topUp = HuntingInitiative.NutritionWanted(settlement, map) - held - ripeStanding;
            float quota = Math.Min(shortfall, topUp);
            if (quota <= 0f || candidates.Count == 0) return;

            // The ripest first; thing id breaks a tie, so the choice is a pure function of the map.
            candidates.Sort((a, b) => a.Plant.Growth != b.Plant.Growth
                ? b.Plant.Growth.CompareTo(a.Plant.Growth)
                : a.Plant.thingIDNumber.CompareTo(b.Plant.thingIDNumber));
            float covered = 0f;
            for (int i = 0; i < candidates.Count && covered < quota; i++)
            {
                wanted.Add(candidates[i].Plant.thingIDNumber);
                covered += candidates[i].Yield;
            }
        }

        /// <summary>Fills <see cref="field"/> with the map's field food plants, each with its days to ripe and its
        /// ripe yield, in ripening order (ties by thing id).</summary>
        private static void GatherField(Map.Map map)
        {
            field.Clear();
            MapClimate? climate = map.weatherManager?.Climate;
            long now = Find.TickManager.TicksAbs;
            float nowFactor = map.gameConditionManager.AggregateGrowthFactor();
            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant plant) || !IsFieldFood(plant)) continue;
                PlantProperties props = plant.def.plant!;
                float yield = RipeYield(props);
                if (yield <= 0f) continue;
                float fertility = map.terrainGrid.TerrainAt(plant.Position).fertility;
                float days = plant.FullyGrown ? 0f
                    : HarvestCalendar.DaysToGrow(1f - plant.Growth, fertility, props.growDays, climate, now, nowFactor);
                field.Add((plant, days, yield));
            }
            field.Sort((a, b) => a.Days != b.Days
                ? a.Days.CompareTo(b.Days)
                : a.Plant.thingIDNumber.CompareTo(b.Plant.thingIDNumber));
        }
    }
}
