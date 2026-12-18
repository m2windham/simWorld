using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// A town that can make iron stoves puts them in its old houses, a few at a time (heat lane). The iron stove
    /// (<see cref="HeatThingDefOf.IronStove"/>) went only to a hearth spot standing empty
    /// (<see cref="HomeHeat.HearthDefFor"/>), so every house built in an earlier age kept its open hearth for ever: a
    /// town reaching the Industrial age burned three times the wood it needed in every house it already had.
    ///
    /// <para/><b>Real-life analogue.</b> Through the late 1700s and the 1800s households in Europe and North America
    /// gave up the open hearth for the cast-iron stove as soon as they could buy one: the stove sat in the old
    /// fireplace or in front of it with its pipe up the old flue, and heated the room on a fraction of the wood
    /// (Franklin's 1744 pamphlet, recalled; the box and parlour stoves of the following century). It was a household's
    /// job of a day or two, done between heating seasons, and it spread house by house as iron and money allowed,
    /// not in one night across a town.
    ///
    /// <para/>So, as ordinary building work: the settlement marks a finished, lived-in house's open hearth to be
    /// taken down (a settlement deconstruct mark, worked by <see cref="WorkGiver_DeconstructRenewal"/>), and the
    /// empty spot gets a stove blueprint from <see cref="SettlementClimate"/>'s own tending, hauled and built like any
    /// other. Only when
    /// <list type="bullet">
    /// <item>the stove is researched, and the iron for this stove is in hand beyond what every site under way and
    /// every swap already begun will take;</item>
    /// <item>the house's land needs a fire at all (its coldest season is below the household's comfort at home), so
    /// the spot is built again as soon as it is clear;</item>
    /// <item>the fire is not wanted now: in the warm part of the year, or, on land that never has one, while nobody
    /// at home needs it lit; and</item>
    /// <item>fewer than <see cref="SwapsUnderWay"/> houses are between a hearth and a stove.</item>
    /// </list>
    /// Houses go in the order the town lists them. No roll.
    /// </summary>
    public static class HearthToStove
    {
        /// <summary>Houses at most between a hearth and a stove at once: a hearth marked to come down, or a stove
        /// blueprint or frame standing on a hearth spot. Unsourced: "a few homes at a time", which keeps the iron
        /// spoken for small and leaves the builders for everything else.</summary>
        public const int SwapsUnderWay = 2;

        /// <summary>Marks hearths to be replaced by stoves on <paramref name="map"/>; returns how many it marked.</summary>
        public static int Tick(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef stove = HeatThingDefOf.IronStove;
            if (stove == null || !stove.IsResearchFinished || stove.costList == null) return 0;
            if (!map.designationManager.SettlementInitiativeOn(PlayerDesignationDefOf.Deconstruct)) return 0;

            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            if (dwellings.Count == 0) return 0;

            int underWay = 0, markedWaiting = 0;
            for (int i = 0; i < dwellings.Count; i++)
            {
                foreach (IntVec3 spot in dwellings[i].Spots(DwellingPartKind.HearthSpot))
                {
                    Thing? fire = HomeHeat.HearthAt(map, spot);
                    if (fire != null && ReferenceEquals(fire.def, ShelterThingDefOf.Campfire) && MarkedToGo(map, fire))
                    {
                        underWay++;
                        markedWaiting++;
                    }
                    else if (fire == null && StoveSiteAt(map, spot)) underWay++;
                }
            }
            if (underWay >= SwapsUnderWay) return 0;

            float outdoorMean = SettlementClimate.Outlook(map).DailyMean;
            float coldestSeason = HomeHeat.ColdestSeasonMean(map);
            float warmestSeason = WarmestSeasonMean(map);
            int marked = 0;
            for (int i = 0; i < dwellings.Count && underWay < SwapsUnderWay; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId == Pawn_RelationsTracker.None || d.beingDemolished || !d.IsComplete(map)) continue;
                if (!HomeHeat.TryHomeComfortMinOf(settlement, d.householdId, out float homeMin)) continue;
                if (coldestSeason >= homeMin) continue;
                bool neverWarm = warmestSeason < homeMin;
                if (!neverWarm && outdoorMean < homeMin) continue;

                foreach (IntVec3 spot in d.Spots(DwellingPartKind.HearthSpot))
                {
                    if (underWay >= SwapsUnderWay) break;
                    Thing? fire = HomeHeat.HearthAt(map, spot);
                    if (fire == null || !ReferenceEquals(fire.def, ShelterThingDefOf.Campfire) || MarkedToGo(map, fire)) continue;
                    if (neverWarm && (fire as ThingWithComps)?.GetComp<CompFlickable>()?.WantSwitchOn == true) continue;
                    if (!IronInHand(settlement, map, stove, markedWaiting + 1)) return marked;
                    map.designationManager.AddDesignation(new Designation(new AI.LocalTargetInfo(fire), PlayerDesignationDefOf.Deconstruct));
                    marked++;
                    markedWaiting++;
                    underWay++;
                }
            }
            return marked;
        }

        /// <summary>The mean of the warmest part of the year on <paramref name="map"/>'s land (the counterpart of
        /// <see cref="HomeHeat.ColdestSeasonMean"/>); the outdoor air now on a map with no world tile.</summary>
        public static float WarmestSeasonMean(Map.Map map)
        {
            Weather.MapClimate? climate = map.weatherManager?.Climate;
            if (climate == null) return map.outdoorTemperature;
            return climate.averageTemperature + Math.Abs(Weather.GenTemperature.SeasonalShiftAmplitudeAt(climate.latitude));
        }

        private static bool MarkedToGo(Map.Map map, Thing t) =>
            map.designationManager.DesignationOn(t, PlayerDesignationDefOf.Deconstruct) != null;

        /// <summary>Whether a stove blueprint or frame stands on <paramref name="cell"/>.</summary>
        private static bool StoveSiteAt(Map.Map map, IntVec3 cell)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Blueprint bp && ReferenceEquals(bp.def.entityToBuild, HeatThingDefOf.IronStove)) return true;
                if (here[i] is Frame f && ReferenceEquals(f.def.entityToBuild, HeatThingDefOf.IronStove)) return true;
            }
            return false;
        }

        /// <summary>Whether the settlement holds, on its map and in its stores, beyond what every site still needs,
        /// the materials for <paramref name="stoves"/> stoves: those whose hearths are already marked and waiting
        /// for their blueprint, and this one.</summary>
        private static bool IronInHand(Settlement settlement, Map.Map map, ThingDef stove, int stoves)
        {
            for (int i = 0; i < stove.costList!.Count; i++)
            {
                ThingDef material = stove.costList[i].thingDef;
                int held = Crafting.MaterialLadder.OnMap(map, material) + settlement.StoreCountOf(material)
                    - WoodStock.SitesLack(map, material);
                if (held < stove.costList[i].count * stoves) return false;
            }
            return true;
        }
    }
}
