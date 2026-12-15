using System;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Weather;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The heat lane's buildings, bound in their own <c>[DefOf]</c> class.</summary>
    [DefOf]
    public static class HeatThingDefOf
    {
        /// <summary>The cast-iron box stove (<c>Buildings_HeatingStove.xml</c>): a house's heat source once coke-smelted
        /// iron is cheap, as warm as the open hearth on a third of the fuel.</summary>
        public static ThingDef IronStove = null!;
    }

    /// <summary>
    /// What a household heats its house with, and to what (heat lane). <see cref="SettlementClimate"/> is the
    /// thermostat; this is the part that answers "which fire" and "how warm is home".
    /// <para/>
    /// <b>Home is kept warm for the body, not for the coat.</b> A person's comfortable minimum
    /// (<see cref="TemperatureInjuryUtility.ComfortableTemperatureRange"/>) counts everything they wear, so a
    /// townsman in a fur parka is "comfortable" at -30 C, and a house of such people never lit its fire: on a cold
    /// world (seed 14, boreal forest, coldest twelfth near -10 C) every one of 15 lived-in houses stood without a
    /// hearth at day 30 with the household comfortable down to -33 C, and the occupied houses sat below 16 C for 61
    /// to 100 percent of the hours. Nobody lives indoors in a parka. A home is where the outer clothes come off, and
    /// every cold-climate house from the Neolithic on was built round a fire that was kept going all winter: the open
    /// hearth in the middle of a pit house or longhouse, the raised hearth and brazier of the Bronze Age and
    /// classical house, the chimneyed fireplace, then the iron stove. So the hearth answers
    /// <see cref="HomeComfortMin"/>: the comfortable minimum with the worn insulation taken back off, 16 C for an
    /// adult human, which is also the WHO's figure (Housing and health guidelines, 2018, recalled) below which a cold
    /// home starts to harm the old and the very young.
    /// <para/>
    /// <b>Which fire.</b> The open hearth (<see cref="ShelterThingDefOf.Campfire"/>, from Fire) through every age
    /// that heated with an open fire, and the iron stove (<see cref="HeatThingDefOf.IronStove"/>) once it is
    /// researched and the iron is to hand. The Bronze Age brazier, the Roman hypocaust and the medieval chimneyed
    /// fireplace are not separate devices here: none of them put more heat into the room than the open hearth did
    /// (a hypocaust warmed the floor from a furnace outside, for the rich; a chimney took the smoke out, and much of
    /// the heat with it), and this model has no smoke, so each would be the hearth under another name. The stove is
    /// the first that burned less wood for the same warmth, which is what the model can feel.
    /// </summary>
    public static class HomeHeat
    {
        /// <summary>
        /// The coolest air <paramref name="p"/> is comfortable in at home: their comfortable minimum with the cold
        /// insulation of what they wear given back (<see cref="Stats.StatPart_ApparelStatOffset"/> takes it off the stat), so
        /// a coat does not stand in for a fire. Never below their comfortable minimum as worn.
        /// </summary>
        public static float HomeComfortMin(Pawn p)
        {
            float comfyMin = TemperatureInjuryUtility.ComfortableTemperatureRange(p).min;
            return comfyMin + AI.KeptCloseUtility.WornColdInsulation(p);
        }

        /// <summary>The warmest <see cref="HomeComfortMin"/> among the living members of a household: the first of
        /// them the house goes cold for. False for a household with nobody alive.</summary>
        public static bool TryHomeComfortMinOf(Settlement settlement, int householdId, out float min)
        {
            min = float.MinValue;
            bool any = false;
            var citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (p.Dead || p.relations.familyId != householdId) continue;
                min = Math.Max(min, HomeComfortMin(p));
                any = true;
            }
            return any;
        }

        /// <summary>
        /// The mean of the coldest part of the year on <paramref name="map"/>'s land: the annual mean less the full
        /// seasonal swing (<see cref="GenTemperature.SeasonalShiftAmplitudeAt"/>), without the weather. A house on land
        /// whose coldest season falls below its household's comfort gets its hearth when it is finished, as a real
        /// house on cold land was built with one, rather than on the first cold day. A map with no world tile has no
        /// seasons: its outdoor air now.
        /// </summary>
        public static float ColdestSeasonMean(Map.Map map)
        {
            MapClimate? climate = map.weatherManager?.Climate;
            if (climate == null) return map.outdoorTemperature;
            return climate.averageTemperature - Math.Abs(GenTemperature.SeasonalShiftAmplitudeAt(climate.latitude));
        }

        /// <summary>Whether <paramref name="def"/> is one of the fires a house's hearth spot holds.</summary>
        public static bool IsHearth(ThingDef? def) =>
            def != null && (ReferenceEquals(def, ShelterThingDefOf.Campfire) || ReferenceEquals(def, HeatThingDefOf.IronStove));

        /// <summary>The fire standing (built, not a blueprint or frame) on <paramref name="cell"/>, or null.</summary>
        public static Thing? HearthAt(Map.Map map, IntVec3 cell)
        {
            var here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if (IsHearth(here[i].def)) return here[i];
            }
            return null;
        }

        /// <summary>The youngest who light or bank a household's fire themselves. Unsourced: children did such chores
        /// from about this age; a baby or a toddler is never asked.</summary>
        public const int TendsFireFromAge = 10;

        /// <summary>
        /// The household's own fire is lit or let die by whoever is in the room with it, at once, rather than waiting for
        /// a flick job (<see cref="WorkGiver_Flick"/>) to come up in somebody's work: putting a log on the fire in the
        /// room you are sitting in is not a chore anyone walks across town for. RimWorld's player marks a heater across
        /// the map to be switched, and a pawn goes; that stays for a hearth with nobody beside it. In a cold-snap famine
        /// on a test village a baby's hearth stood marked to be lit for three hours with the family in the room, too
        /// hungry to take up the work, while the house fell to 4 C. Returns whether the switch moved.
        /// </summary>
        public static bool TendByHand(Map.Map map, Thing fire)
        {
            if (!(fire is ThingWithComps twc) || twc.GetComp<CompFlickable>() is not CompFlickable flick || !flick.WantsFlick()) return false;
            RoomGroup? room = map.roomTracker.RoomAt(fire.Position)?.Group;
            if (room == null || room.UsesOutdoorTemperature) return false;
            var pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || p.Downed || !p.RaceProps.Humanlike || p.InMentalState) continue;
                if (p.ageTracker == null || p.ageTracker.AgeBiologicalYears < TendsFireFromAge) continue;
                if (fire.Faction != null && !ReferenceEquals(p.Faction, fire.Faction)) continue;
                if (!ReferenceEquals(map.roomTracker.RoomAt(p.Position)?.Group, room)) continue;
                flick.DoFlick();
                FlickUtility.UpdateFlickDesignation(fire);
                return true;
            }
            return false;
        }

        /// <summary>
        /// The fire a new hearth spot gets: the iron stove once it is researched and the settlement holds its iron on
        /// the map and in its stores beyond what other sites still need (<see cref="WoodStock.SitesLack"/>), else the
        /// open hearth. A stove left waiting for iron would leave the house with no fire at all.
        /// </summary>
        public static ThingDef HearthDefFor(Settlement? settlement, Map.Map map)
        {
            ThingDef stove = HeatThingDefOf.IronStove;
            if (stove == null || !stove.IsResearchFinished || stove.costList == null) return ShelterThingDefOf.Campfire;
            for (int i = 0; i < stove.costList.Count; i++)
            {
                ThingDef material = stove.costList[i].thingDef;
                int held = Crafting.MaterialLadder.OnMap(map, material) + (settlement?.StoreCountOf(material) ?? 0)
                    - WoodStock.SitesLack(map, material);
                if (held < stove.costList[i].count) return ShelterThingDefOf.Campfire;
            }
            return stove;
        }
    }
}
