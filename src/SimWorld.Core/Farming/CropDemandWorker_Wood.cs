using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Farming
{
    /// <summary>
    /// Plants trees for wood when the wild near the town can no longer keep its fires and building sites in it
    /// (<c>CropDemands_Wood.xml</c>). RimWorld's player does this: once tree sowing is researched, a grower with
    /// Plants 6 may sow the biome's own trees in a growing zone (rimworldwiki.com/wiki/Trees), and a colony that has
    /// felled the forest round its walls zones a tree farm. There is no player here, so the settlement makes that
    /// call, the way <see cref="CropDemandWorker_Medicine"/> zones healroot when the medicine runs low.
    ///
    /// <para/><b>Why every era needs it.</b> Wood is the only fuel a hearth burns in every age, and before this the
    /// wild was the only wood that ever came back. A town whose own ground was felled bare waited on wild regrowth
    /// alone, which a large town outburns (seed 101 of the 20-citizen arc ran out of wood from day 450).
    ///
    /// <para/><b>When.</b> Only while both hold: the town burns and builds more wood a day than regrowth can bring
    /// back to the ground its citizens can walk to (<see cref="WildPlantSpawner.TreesRegrownPerDayNear"/>), and the
    /// wood it holds, loose and in its ledger, with the trees standing within reach, would not cover that deficit
    /// for a year (<see cref="GenDate.DaysPerYear"/>). A town with forest to spare, or a wild that keeps up, plants
    /// nothing. When the reason passes the field stops being sown (<see cref="CropDemandFields"/>), so what stands
    /// is felled when grown and nothing replaces it.
    ///
    /// <para/><b>How many.</b> Enough trees that one harvest each per growth covers the deficit over that growth:
    /// the deficit a day times the tree's <see cref="PlantProperties.growDays"/>, over its yield. A real cell grows
    /// slower than rate 1 (the wiki's poplar takes 27.78 days on soil against 15.05 listed), so the farm meets part
    /// of the gap, not all of it, and the wild and the stock carry the rest: a habit, not a plantation.
    ///
    /// <para/><b>Where.</b> One tree on every other cell of every other row, so no two farm trees stand side by side
    /// (the wiki: trees "require at least a one tile distance (orthagonal and diagonal) from other crops and from
    /// other trees"), never beside another zone or a building, and never on the town's ground: the compound's
    /// village (<see cref="SettlementCompound.Reserves"/>), the rows of its first street, or the rows of the back
    /// streets it has opened and the next two it may. It starts at the food field, which already lies off the
    /// town's ground and within its reach.
    ///
    /// <para/><b>Recorded deviations.</b> This port has no tree-sowing research, so trees are sowable from the start
    /// like every other crop here; the Plants 6 gate is RimWorld's (<see cref="PlantProperties.sowMinSkill"/>). The
    /// year of cover, the burn of every standing fire at its full rate (a player stocking for the cold counts every
    /// hearth; a cooler and a hearth seldom burn together, so it is the generous reading) and the year over which
    /// building wood is spread are this port's own figures, pinned by tests as "a wood-short town sows trees, a
    /// wood-rich town does not", never as literals.
    /// </summary>
    public class CropDemandWorker_Wood : CropDemandWorker
    {
        /// <summary>Back streets past the ones opened whose rows stay clear of trees, so the town's next streets do
        /// not open onto a farm it must fell first. This port's own.</summary>
        public const int StreetsAhead = 2;

        /// <summary>
        /// The tree this town plants: the one native to its land that gives the most wood a day for how common it is
        /// there (<see cref="TreeSpecies.BestToPlant"/>), so a northern town plants pine and a town in dry warm country
        /// acacia, as foresters do, and never a tree its winters or its droughts would kill. The def's own crop, the
        /// poplar, where the map sits on no tile or the land names no tree.
        /// </summary>
        public override ThingDef CropFor(Map.Map map) => TreeSpecies.BestToPlant(TreeSpecies.BiomeOf(map)) ?? def.crop;

        public override int CellsWanted(Map.Map map, Settlement? settlement)
        {
            ThingDef crop = CropFor(map);
            PlantProperties? plant = crop.plant;
            ThingDef? wood = plant?.harvestedThingDef;
            if (settlement == null || plant == null || wood == null || plant.harvestYield <= 0) return 0;
            IntVec3? band = BandCell(settlement, map);
            if (band == null || !AnyoneCanSow(map, crop)) return 0;

            // A regrown wild tree is worth the land's own trees' wood, not the farm tree's (TreeSpecies.MeanWildYield).
            float wildYield = TreeSpecies.MeanWildYield(TreeSpecies.BiomeOf(map), plant.harvestYield);
            float deficit = WoodWantedPerDay(map, wood) - WildPlantSpawner.TreesRegrownPerDayNear(map, band.Value) * wildYield;
            if (deficit <= 0f) return 0;
            if (WoodInHand(settlement, map, wood, band.Value) >= deficit * GenDate.DaysPerYear) return 0;
            return (int)Math.Ceiling(deficit * plant.growDays / plant.harvestYield);
        }

        /// <summary>Wood the town burns and builds with a day: every standing fire that burns it at its full rate, and
        /// what its blueprints and frames still lack spread over a year.</summary>
        public static float WoodWantedPerDay(Map.Map map, ThingDef wood)
        {
            float perDay = 0f;
            IReadOnlyList<Thing> buildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < buildings.Count; i++)
            {
                CompRefuelable? refuelable = (buildings[i] as ThingWithComps)?.GetComp<CompRefuelable>();
                if (refuelable != null && refuelable.Props.fuelFilter.Allows(wood)) perDay += refuelable.Props.fuelConsumptionRate;
            }

            int building = 0;
            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp) building += bp.ThingCountNeeded(wood);
            }
            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f) building += f.MaterialStillNeeded(wood);
            }
            return perDay + (float)building / GenDate.DaysPerYear;
        }

        /// <summary>Wood the town has or can fell: loose on its map, in its ledger, and the wood in every tree a citizen
        /// at <paramref name="band"/> can walk to, at its growth now.</summary>
        public static float WoodInHand(Settlement settlement, Map.Map map, ThingDef wood, IntVec3 band)
        {
            float held = settlement.StoreCountOf(wood);
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(wood);
            for (int i = 0; i < stacks.Count; i++) held += stacks[i].stackCount;

            IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < plants.Count; i++)
            {
                if (!(plants[i] is Plant tree) || !tree.Spawned || tree.def.plant?.harvestedThingDef != wood) continue;
                if (!map.reachability.CanReachCells(band, tree.Position)) continue;
                held += tree.def.plant.harvestYield * tree.Growth;
            }
            return held;
        }

        public override bool AllowsCell(Map.Map map, IntVec3 cell)
        {
            if (cell.x % 2 != 0 || cell.z % 2 != 0) return false;
            if (TownKeeps(map, cell)) return false;
            foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(cell))
            {
                if (!GenGrid.InBounds(c, map)) continue;
                if (map.edificeGrid[c] != null) return false;
                Zone? zone = map.zoneManager.ZoneAt(c);
                // This field itself, whichever tree it grows; any other zone keeps its distance.
                if (zone != null && !(zone is Zone_Growing g && g.label == def.fieldLabel)) return false;
            }
            return true;
        }

        /// <summary>The food field's first cell, else where a citizen stands: never a bench, which stands in the
        /// town.</summary>
        public override IntVec3? SeedCell(Map.Map map)
        {
            Zone_Growing? food = FarmingInitiative.FieldOf(map);
            if (food != null && food.CellCount > 0) return food.Cells[0];
            return SettlementReach.BandCell(map);
        }

        /// <summary>Ground the town keeps for its houses and streets: the village, the rows of its first street, and the
        /// rows of every back street it has opened and the next <see cref="StreetsAhead"/>, each a cell wider.</summary>
        public static bool TownKeeps(Map.Map map, IntVec3 cell)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null) return false;
            if (compound.Reserves(CellRect.SingleCell(cell))) return true;

            int depth = DwellingUtility.PlotSize.z;
            if (cell.z >= compound.StreetZ - 2 - depth && cell.z <= compound.StreetZ + 2 + depth) return true;
            for (int street = 1; street <= compound.openedStreets + StreetsAhead; street++)
            {
                CellRect block = compound.BackStreetBlock(street, map.Size);
                if (!block.IsEmpty && cell.z >= block.minZ - 1 && cell.z <= block.maxZ + 1) return true;
            }
            return false;
        }

        /// <summary>Where a living citizen of <paramref name="settlement"/> stands on <paramref name="map"/>, or null
        /// (<see cref="SettlementReach.BandCell"/>, from the settlement in hand rather than looked up).</summary>
        private static IntVec3? BandCell(Settlement settlement, Map.Map map)
        {
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead && citizens[i].Spawned && citizens[i].Map == map) return citizens[i].Position;
            }
            return null;
        }

        private static bool AnyoneCanSow(Map.Map map, ThingDef crop)
        {
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p.Dead || !p.RaceProps.Humanlike) continue;
                if (WorkGiver_GrowerSow.CanSow(p, crop)) return true;
            }
            return false;
        }
    }
}
