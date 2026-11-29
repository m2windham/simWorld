using System;

using SimWorld.Sim;

namespace SimWorld.Building
{
    /// <summary>
    /// A wind turbine's plant (RimWorld: <c>RimWorld.CompPowerPlantWind</c>, power lane). Its output is its rated
    /// 2300 W (wiki, Wind turbine, read: "2300 W at 100% wind speed and 3450 W at 150%, the maximum") times the
    /// wind, capped at 1.5 as RimWorld caps it (<c>MaxUsableWindIntensity</c>, recalled). The wind is
    /// <see cref="WindAt"/>. Not ported: the 7x2 footprint and the clear-area blockage (20% lost per obstructed
    /// cell, wiki); the turbine stands on one cell like every building here, and the settlement keeps its cells clear.
    /// </summary>
    public sealed class CompPowerPlantWind : CompPowerPlant
    {
        /// <summary>RimWorld: <c>CompPowerPlantWind.MaxUsableWindIntensity</c>, recalled; matches the wiki's 150% maximum.</summary>
        public const float MaxUsableWindIntensity = 1.5f;

        protected override float RatedOutput
        {
            get
            {
                Map.Map? map = parent.Map;
                if (map == null) return 0f;
                return -BasePowerConsumption * Math.Min(WindAt(map, Find.TickManager.TicksAbs), MaxUsableWindIntensity);
            }
        }

        /// <summary>RimWorld's base wind range (<c>WindManager.WindSpeedRange</c>, 0.04 to 2, recalled).</summary>
        public const float MinBaseWind = 0.04f, MaxBaseWind = 2f;

        /// <summary>How long one gust of the base wind lasts before it turns toward the next: a quarter of a day.
        /// UNSOURCED: RimWorld's base wind is a Perlin noise over time whose frequency was not read; this keeps
        /// its shape (a wind that wanders over hours, calm to gale) and is pinned by a test on the wander, not
        /// on this number.</summary>
        public const int GustTicks = GenDate.TicksPerDay / 4;

        /// <summary>
        /// The wind at a turbine on <paramref name="map"/>: a base wind that wanders between
        /// <see cref="MinBaseWind"/> and <see cref="MaxBaseWind"/> over hours, times the weather's factor plus its
        /// offset (RimWorld: <c>WindManager.WindSpeed</c>, a Perlin base times <c>WeatherDef.windSpeedFactor</c>).
        /// <see cref="Weather.WeatherManager.WindSpeed"/> carries only the weather's half, its doc says why: a
        /// wander drawn from <c>Rand</c> every tick would be a draw nothing read. This one draws nothing: each
        /// gust's strength is a hash of the map and the gust's index, eased into the next (a cosine), so the same
        /// map at the same tick always has the same wind, saved or not.
        /// </summary>
        public static float WindAt(Map.Map map, int ticksAbs)
        {
            float baseWind = BaseWind(map.uniqueID, map.tile, ticksAbs);
            Weather.WeatherManager? weather = map.weatherManager;
            // WindSpeed is the weather's offset plus its factor times a base of 1; no shipped weather sets an offset,
            // so this is the factor times the wandering base.
            return weather == null ? baseWind : Math.Max(0f, weather.WindSpeed * baseWind);
        }

        internal static float BaseWind(int mapId, int tile, int ticksAbs)
        {
            int gust = Math.DivRem(Math.Max(0, ticksAbs), GustTicks, out int into);
            float a = GustStrength(mapId, tile, gust);
            float b = GustStrength(mapId, tile, gust + 1);
            float t = (1f - (float)Math.Cos(Math.PI * into / GustTicks)) * 0.5f;
            return a + (b - a) * t;
        }

        private static float GustStrength(int mapId, int tile, int gust)
        {
            uint h = (uint)MurmurHash.GetInt((uint)(tile * 7919 + mapId), (uint)gust);
            float u = (h & 0xFFFFFF) / (float)0x1000000;
            return MinBaseWind + (MaxBaseWind - MinBaseWind) * u;
        }
    }
}
