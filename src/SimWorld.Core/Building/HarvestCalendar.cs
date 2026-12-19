using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Weather;

namespace SimWorld.Building
{
    /// <summary>
    /// When the next harvest comes in, read off the field standing on a map and the tile's own seasons. The one
    /// place the food forecast (<c>Economy.FoodForecast</c>), the harvest reckoning (<c>Economy.HarvestReckoning</c>)
    /// and the sowing stop (<see cref="FarmingInitiative.StoreIsFull"/>) ask "how long until we eat what we grow".
    ///
    /// <para/><b>Real-life analogue.</b> A reeve reckoned the year by the fields: how far on the standing corn is,
    /// and how long the winter is before anything sown can be cut. That is all this does. It does not run the
    /// plants forward tick by tick; it uses the same fertility × light × temperature product <see cref="Plant.TickLong"/>
    /// grows by, with the day's light averaged and each twelfth at its seasonal mean temperature, so a cold snap
    /// or a warm night does not swing the answer. A drought in force slows the current twelfth only: its end is not
    /// something a farmer knows.
    ///
    /// <para/>No state, no roll: a pure function of the map, the climate and the clock.
    /// </summary>
    public static class HarvestCalendar
    {
        /// <summary>Days looked ahead before a harvest counts as never coming: two years.</summary>
        public const float HorizonDays = GenDate.DaysPerYear * 2f;

        private static float meanDaylight = -1f;

        /// <summary>The day's light factor averaged over twenty-four hours (<see cref="PlantUtility.GrowthRateFactor_Light"/>):
        /// a plant grows by day only, so a crop of six growing days takes about twelve.</summary>
        public static float MeanDaylight
        {
            get
            {
                if (meanDaylight >= 0f) return meanDaylight;
                const int samples = 96;
                float sum = 0f;
                for (int i = 0; i < samples; i++) sum += PlantUtility.GrowthRateFactor_Light((long)i * GenDate.TicksPerDay / samples);
                meanDaylight = sum / samples;
                return meanDaylight;
            }
        }

        /// <summary>The twelfth of the year <paramref name="ticksAbs"/> falls in (the same reading
        /// <see cref="FarmingInitiative.GrowingSeasonNow"/> makes).</summary>
        public static int TwelfthAt(long ticksAbs) => (int)(ticksAbs / GenDate.TicksPerTwelfth % GenDate.TwelfthsPerYear);

        /// <summary>Whether twelfth <paramref name="twelfth"/> is one things grow in on this climate (always, with none).</summary>
        public static bool GrowsIn(MapClimate? climate, int twelfth)
        {
            if (climate == null) return true;
            float mean = TwelfthUtility.AverageTemperatureForTwelfth(climate, twelfth);
            return mean >= TwelfthUtility.GrowingPeriodMinTemperature && mean <= TwelfthUtility.GrowingPeriodMaxTemperature;
        }

        /// <summary>Growth a plant on ground of <paramref name="fertility"/> gains per day through twelfth
        /// <paramref name="twelfth"/>, as a share of the whole crop (so 1 / that is its growing time in days).</summary>
        public static float GrowthPerDay(MapClimate? climate, int twelfth, float fertility, float growDays)
        {
            if (growDays <= 0f) growDays = 0.01f;
            float temperature = climate == null ? 20f : TwelfthUtility.AverageTemperatureForTwelfth(climate, twelfth);
            return fertility * MeanDaylight * PlantUtility.GrowthRateFactor_Temperature(temperature) / growDays;
        }

        /// <summary>
        /// Days from <paramref name="fromTicksAbs"/> until a plant <paramref name="remaining"/> short of ripe on ground
        /// of <paramref name="fertility"/> is ripe, walking the twelfths forward at their mean temperatures;
        /// <see cref="float.PositiveInfinity"/> past <see cref="HorizonDays"/>. <paramref name="nowFactor"/> scales the
        /// first twelfth only (a drought in force).
        /// </summary>
        public static float DaysToGrow(float remaining, float fertility, float growDays, MapClimate? climate, long fromTicksAbs, float nowFactor = 1f)
        {
            if (remaining <= 0f) return 0f;
            float days = 0f;
            long tick = fromTicksAbs;
            bool first = true;
            while (days < HorizonDays)
            {
                int twelfth = TwelfthAt(tick);
                long twelfthEnd = (tick / GenDate.TicksPerTwelfth + 1) * GenDate.TicksPerTwelfth;
                float span = (float)(twelfthEnd - tick) / GenDate.TicksPerDay;
                float rate = GrowthPerDay(climate, twelfth, fertility, growDays) * (first ? nowFactor : 1f);
                if (rate > 0f && rate * span >= remaining) return days + remaining / rate;
                remaining -= Math.Max(0f, rate * span);
                days += span;
                tick = twelfthEnd;
                first = false;
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// Days until the field on <paramref name="map"/> brings in its next harvest: until the middle plant of
        /// <paramref name="crop"/> standing on the map is ripe, or, with none standing, until a crop sown today would
        /// be. <see cref="float.PositiveInfinity"/> with no crop to grow or none that ripens within
        /// <see cref="HorizonDays"/>. "The middle plant" because a field cut a stalk at a time is not a harvest: the
        /// day half of it is in is the day the barn fills.
        /// </summary>
        public static float DaysToNextHarvest(Map.Map map, ThingDef? crop, MapClimate? climate)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (crop?.plant == null) return float.PositiveInfinity;
            long now = Find.TickManager.TicksAbs;
            float nowFactor = map.gameConditionManager.AggregateGrowthFactor();

            IReadOnlyList<Thing> standing = map.listerThings.ThingsOfDef(crop);
            var remaining = new List<(float Left, float Fertility)>(standing.Count);
            for (int i = 0; i < standing.Count; i++)
            {
                if (!(standing[i] is Plant plant) || !plant.Spawned) continue;
                float fertility = map.terrainGrid.TerrainAt(plant.Position).fertility;
                remaining.Add((Math.Max(0f, (crop.plant.harvestMinGrowth > 0f ? crop.plant.harvestMinGrowth : 1f) - plant.Growth), fertility));
            }

            if (remaining.Count == 0)
            {
                float fertility = Math.Max(crop.plant.sowMinFertility, 1f);
                return DaysToGrow(1f, fertility, crop.plant.growDays, climate, now, nowFactor);
            }

            // Ordered by how far each has to go; ties by fertility so the order is total and the answer a pure function.
            remaining.Sort((a, b) => a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Fertility.CompareTo(b.Fertility));
            (float left, float fert) = remaining[remaining.Count / 2];
            return DaysToGrow(left, fert, crop.plant.growDays, climate, now, nowFactor);
        }

        /// <summary>
        /// Days until the first harvest after the next stretch of the year nothing grows in: how long what the
        /// barns hold has to last once the fields stop. On a tile that grows all year round it is simply a crop's
        /// growing time. <see cref="float.PositiveInfinity"/> when nothing ever grows here. <paramref name="nowFactor"/>
        /// scales the growth of the twelfth in hand (a drought in force), as <see cref="DaysToGrow"/>'s does; a
        /// spring a winter away is not slowed by today's weather.
        /// </summary>
        public static float DaysToHarvestAfterNextGap(MapClimate? climate, ThingDef crop, float fertility, long fromTicksAbs, float nowFactor = 1f)
        {
            if (crop?.plant == null) return float.PositiveInfinity;
            int start = TwelfthAt(fromTicksAbs);
            // Find the next twelfth nothing grows in, then the first growing twelfth after it.
            int gapAt = -1;
            for (int k = 0; k < GenDate.TwelfthsPerYear; k++)
            {
                if (!GrowsIn(climate, (start + k) % GenDate.TwelfthsPerYear)) { gapAt = k; break; }
            }
            if (gapAt < 0) return DaysToGrow(1f, fertility, crop.plant.growDays, climate, fromTicksAbs, nowFactor);

            int spring = -1;
            for (int k = gapAt + 1; k <= gapAt + GenDate.TwelfthsPerYear; k++)
            {
                if (GrowsIn(climate, (start + k) % GenDate.TwelfthsPerYear)) { spring = k; break; }
            }
            if (spring < 0) return float.PositiveInfinity;

            long springTick = (fromTicksAbs / GenDate.TicksPerTwelfth + spring) * GenDate.TicksPerTwelfth;
            float toSpring = (float)(springTick - fromTicksAbs) / GenDate.TicksPerDay;
            return toSpring + DaysToGrow(1f, fertility, crop.plant.growDays, climate, springTick);
        }

        /// <summary>Mean fertility of the cells <paramref name="crop"/> stands on (or the settlement's field covers),
        /// 1 when neither exists — the ground a reckoning of the next harvest should assume.</summary>
        public static float FieldFertility(Map.Map map, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Zone_Growing? field = FarmingInitiative.FieldOf(map);
            if (field == null || field.CellCount == 0) return Math.Max(1f, crop.plant?.sowMinFertility ?? 1f);
            float sum = 0f;
            IReadOnlyList<IntVec3> cells = field.Cells;
            for (int i = 0; i < cells.Count; i++) sum += map.terrainGrid.TerrainAt(cells[i]).fertility;
            return sum / cells.Count;
        }

        /// <summary>The crop's label for a letter ("the rice"), or "the crop".</summary>
        public static string CropWord(ThingDef? crop)
        {
            string? label = crop?.plant?.harvestedThingDef?.label ?? crop?.label;
            return string.IsNullOrEmpty(label) ? "the crop" : "the " + label;
        }
    }
}
