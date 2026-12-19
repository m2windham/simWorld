using System;
using System.Collections.Generic;

using SimWorld.Defs;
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
    /// gave up the open hearth for the cast-iron stove as soon as they could get one: the stove was ordered from the
    /// foundry or the ironmonger, set in the old fireplace or in front of it with its pipe up the old flue, and heated
    /// the room on a fraction of the wood (Franklin's 1744 pamphlet, recalled; the box and parlour stoves of the century
    /// after). The old fire burned until the stove was in, and the change spread house by house as iron and hands
    /// allowed, not in one night across a town.
    ///
    /// <para/>So, as ordinary building work: once the stove is researched, the settlement plans a stove over a
    /// finished, lived-in house's open hearth with RimWorld's replace-in-place (<see cref="GenConstruct.PlaceReplacement"/>):
    /// the blueprint is hauled to and built like any other, the hearth keeps burning and is tended until the frame is
    /// finished, and only then is it taken down and the stove set in its place (<see cref="Frame.CompleteConstruction"/>).
    /// A house is never without its fire for the change, so the order is placed in any season.
    /// <para/>
    /// The order is the iron's demand, not the iron's leftover. A stove planned only when idle iron lay in store (as a
    /// new hearth spot's is, <see cref="HomeHeat.HearthDefFor"/>) never came on a cold-world arc (seed 12, Cold): the town
    /// smelted 2,520 iron by day 450 and every bar went into steel and arms as it was made, so none ever lay idle, and with
    /// no stove planned nothing asked the smelters for any. A planned stove's iron counts in the smelting plan
    /// (<see cref="Crafting.MaterialLadder.ConstructionMetalWanted"/>), as a household's order reached the foundry. At
    /// most <see cref="SwapsUnderWay"/> houses wait on a stove at once, so the iron spoken for stays small beside the
    /// armoury's. Houses go in the order the town lists them. No roll.
    /// <para/><b>The town's works first.</b> No new stove is planned while another building site still waits for smelted
    /// metal the town does not hold (<see cref="WorksShortOfMetal"/>): a stove replaces a fire that works, and a
    /// generator, a smelter or a mill is what the age turns on. Measured on seed 101, a town with no ore of its own: from
    /// day 570 to 900 its generator waited for 100 steel while 14 stoves took 840 of the 1,070 iron it smelted, and the
    /// Industrial age never ended. A foundry with one big works order and a queue of stove orders fills the works
    /// first; the stoves already ordered are built as before, so a house is never left mid-change.
    /// </summary>
    public static class HearthToStove
    {
        /// <summary>Houses at most with a stove planned or going up over their hearth at once. Unsourced: "a few homes
        /// at a time", which keeps the iron spoken for to a couple of stoves and leaves the builders for everything
        /// else.</summary>
        public const int SwapsUnderWay = 2;

        /// <summary>Plans stoves over old hearths on <paramref name="map"/>; returns how many it planned.</summary>
        public static int Tick(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef stove = HeatThingDefOf.IronStove;
            if (stove == null || !stove.IsResearchFinished) return 0;

            IReadOnlyList<Dwelling> dwellings = DwellingUtility.DwellingsOn(map);
            int underWay = 0;
            for (int i = 0; i < dwellings.Count; i++)
            {
                foreach (IntVec3 spot in dwellings[i].Spots(DwellingPartKind.HearthSpot))
                {
                    if (StoveSiteAt(map, spot)) underWay++;
                }
            }

            if (underWay >= SwapsUnderWay || WorksShortOfMetal(map)) return 0;

            int planned = 0;
            for (int i = 0; i < dwellings.Count && underWay < SwapsUnderWay; i++)
            {
                Dwelling d = dwellings[i];
                if (d.householdId == Pawn_RelationsTracker.None || d.beingDemolished || !d.IsComplete(map)) continue;
                foreach (IntVec3 spot in d.Spots(DwellingPartKind.HearthSpot))
                {
                    if (underWay >= SwapsUnderWay) break;
                    Thing? fire = HomeHeat.HearthAt(map, spot);
                    if (fire == null || !ReferenceEquals(fire.def, ShelterThingDefOf.Campfire) || StoveSiteAt(map, spot)) continue;
                    if (GenConstruct.PlaceReplacement(stove, null, spot, map) == null) continue;
                    planned++;
                    underWay++;
                }
            }
            return planned;
        }

        /// <summary>Whether a building site other than a stove's still needs smelted metal beyond what lies on the map
        /// and in the town's store.</summary>
        public static bool WorksShortOfMetal(Map.Map map)
        {
            foreach (KeyValuePair<ThingDef, int> want in Crafting.MaterialLadder.ConstructionMetalWanted(map, HeatThingDefOf.IronStove))
            {
                if (want.Value > Crafting.MaterialLadder.OnMap(map, want.Key)) return true;
            }
            return false;
        }

        /// <summary>Whether a stove blueprint or frame stands on <paramref name="cell"/>.</summary>
        public static bool StoveSiteAt(Map.Map map, IntVec3 cell)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if ((here[i] is Blueprint || here[i] is Frame) && ReferenceEquals(here[i].def.entityToBuild, HeatThingDefOf.IronStove)) return true;
            }
            return false;
        }
    }
}
