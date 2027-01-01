using SimWorld.Sim;
using SimWorld.Weather;

namespace SimWorld.God.View
{
    /// <summary>
    /// The sky over one settlement: season, weather and temperature, for a host's grade, grass tint, rain and
    /// ambient sound (host ux-plan C9). Values only; the weather is a defName.
    ///
    /// <para/>A settlement nobody has entered has no map and so no weather of its own: <see cref="HasMap"/> is
    /// false, the weather fields are null and the temperature is the tile's seasonal mean
    /// (<see cref="GenTemperature.SeasonalTemperatureAt"/>) rather than a reading.
    /// </summary>
    public sealed class AmbienceView
    {
        internal AmbienceView(
            int settlementTile, Season season, string quadrumLabel, float outdoorTemperature, bool hasMap,
            string? weatherDefName, string? weatherLabel, float rainRate, float snowRate, float windSpeed)
        {
            SettlementTile = settlementTile;
            Season = season;
            QuadrumLabel = quadrumLabel;
            OutdoorTemperature = outdoorTemperature;
            HasMap = hasMap;
            WeatherDefName = weatherDefName;
            WeatherLabel = weatherLabel;
            RainRate = rainRate;
            SnowRate = snowRate;
            WindSpeed = windSpeed;
        }

        public int SettlementTile { get; }

        /// <summary>The season at this settlement's latitude now (<see cref="GenDate.SeasonAt"/>): the tropics are
        /// <see cref="Season.PermanentSummer"/> and the poles <see cref="Season.PermanentWinter"/>.</summary>
        public Season Season { get; }

        /// <summary>"Spring", "Permanent winter" — <see cref="Season"/> in words.</summary>
        public string SeasonLabel => SeasonUtility.Label(Season);

        /// <summary>The calendar's quarter at this settlement's longitude ("Seedtide", "Frosttide").</summary>
        public string QuadrumLabel { get; }

        /// <summary>°C outdoors: the map's reading with a map, the tile's seasonal mean without.</summary>
        public float OutdoorTemperature { get; }

        /// <summary>Whether the settlement has a map, and so the weather fields below are readings.</summary>
        public bool HasMap { get; }

        /// <summary>The weather now (e.g. "Clear", "Rain"); null without a map.</summary>
        public string? WeatherDefName { get; }

        public string? WeatherLabel { get; }

        /// <summary>0-1-ish rain intensity, blended across a weather change; 0 without a map.</summary>
        public float RainRate { get; }

        /// <summary>Snowfall intensity, blended the same way; 0 without a map.</summary>
        public float SnowRate { get; }

        /// <summary>Wind speed, 1 being ordinary; 0 without a map.</summary>
        public float WindSpeed { get; }
    }

    public sealed partial class GodViewSnapshot
    {
        /// <summary>
        /// The sky over the settlement on <paramref name="settlementTile"/> now — see <see cref="AmbienceView"/>.
        /// Null when no settlement sits there or its tile has no climate. A query taken when it is called, like
        /// <see cref="CitizensOf"/>; pass <see cref="FocusedSettlementTile"/> for the settlement being watched.
        /// </summary>
        public static AmbienceView? AmbienceAt(int settlementTile)
        {
            World.Settlement? settlement = AttentionManager.SettlementAt(settlementTile);
            World.World? world = Find.World;
            if (settlement == null || world == null) return null;
            MapClimate? climate = MapClimate.ForTile(world, settlement.tile);
            if (climate == null) return null;

            long ticksAbs = Find.TickManager.TicksAbs;
            Season season = GenDate.SeasonAt(ticksAbs, climate.longitude, climate.latitude);
            string quadrum = GenDate.QuadrumLabel(GenDate.QuadrumAt(ticksAbs, climate.longitude), climate.latitude);

            Map.Map? map = settlement.InteriorMap;
            if (map == null || map.weatherManager == null)
            {
                return new AmbienceView(settlement.tile, season, quadrum,
                    GenTemperature.SeasonalTemperatureAt(climate, ticksAbs), false, null, null, 0f, 0f, 0f);
            }

            WeatherManager weather = map.weatherManager;
            WeatherDef? cur = weather.CurWeather;
            return new AmbienceView(settlement.tile, season, quadrum, map.outdoorTemperature, true,
                cur?.defName, cur?.LabelCap, weather.RainRate, weather.SnowRate, weather.WindSpeed);
        }
    }
}
