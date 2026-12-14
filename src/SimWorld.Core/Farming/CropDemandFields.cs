using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Farming
{
    /// <summary>
    /// Keeps one growing zone per <see cref="CropDemandDef"/>, sized by its worker (crafting.billcreators).
    /// Called from <c>Building.FarmingInitiative.Run</c> on the same cadence as the food field, so the
    /// non-food crops share the farmer's pass without that class knowing any of them.
    ///
    /// <para/>A field grows toward its worker's figure by at most
    /// <see cref="FarmingTuning.MaxCellsPerPass"/> a pass and never shrinks (the food field's rule); when the
    /// figure falls to zero the field stops being sown (<see cref="Zone_Growing.allowSow"/>), so what stands
    /// is harvested and nothing replaces it. Cells come from <see cref="FarmingInitiative.CanSowIn"/>, which
    /// refuses any cell already zoned, so two fields never overlap. No state of its own: the zones are
    /// the state, and the zone manager saves them.
    /// </summary>
    public static class CropDemandFields
    {
        public static void Run(Map.Map map, Settlement? settlement)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));

            var defs = new List<CropDemandDef>(DefDatabase<CropDemandDef>.AllDefsListForReading);
            defs.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            for (int d = 0; d < defs.Count; d++)
            {
                CropDemandDef def = defs[d];
                if (def.crop?.plant == null || !def.crop.IsResearchFinished) continue;
                long tpw = Sim.TickProfiler.Begin();
                int wanted = def.Worker.CellsWanted(map, settlement);
                if (tpw != 0L) Sim.TickProfiler.End("crops/CellsWanted/" + def.defName, tpw);
                Zone_Growing? field = FieldOf(map, def.fieldLabel);
                if (wanted <= 0)
                {
                    if (field != null) field.allowSow = false;
                    continue;
                }

                if (field == null)
                {
                    field = new Zone_Growing { label = def.fieldLabel };
                    map.zoneManager.RegisterZone(field);
                }
                field.plantDefToGrow = def.crop;
                field.allowSow = true;
                if (field.CellCount < wanted)
                {
                    long tpg = Sim.TickProfiler.Begin();
                    Grow(map, field, def, Math.Min(wanted - field.CellCount, FarmingTuning.MaxCellsPerPass));
                    Sim.TickProfiler.End("crops/Grow", tpg);
                }
            }
        }

        /// <summary>The growing zone labelled <paramref name="label"/> on <paramref name="map"/>, or null.</summary>
        public static Zone_Growing? FieldOf(Map.Map map, string label)
        {
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i] is Zone_Growing growing && growing.label == label) return growing;
            }
            return null;
        }

        /// <summary>Adds up to <paramref name="budget"/> sowable cells, spiralling out from the field's own
        /// first cell, else a bench that works what the crop yields, else the food field's, else the first
        /// humanlike on the map, unless the def's worker names its own start. Never on ground the settlement's
        /// compound keeps (<see cref="SettlementCompound.Reserves"/>), nor on a cell the worker refuses.</summary>
        private static void Grow(Map.Map map, Zone_Growing field, CropDemandDef def, int budget)
        {
            ThingDef crop = def.crop;
            IntVec3 seed = field.CellCount > 0 ? field.Cells[0] : def.Worker.SeedCell(map) ?? SeedCell(map, field, crop);
            SettlementCompound? compound = map.settlementCompound;
            IntVec3? band = SettlementReach.BandCell(map);
            int added = 0;
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            for (int i = 0; i < pattern.Count && added < budget; i++)
            {
                IntVec3 candidate = seed + pattern[i];
                if (!FarmingInitiative.CanSowIn(map, candidate, crop)) continue;
                if (!SettlementReach.CanReach(map, band, candidate)) continue;
                if (compound != null && compound.Reserves(CellRect.SingleCell(candidate))) continue;
                if (!def.Worker.AllowsCell(map, candidate)) continue;
                if (map.zoneManager.AddCell(field, candidate)) added++;
            }

            if (added < budget)
            {
                long tpb = Sim.TickProfiler.Begin();
                GrowBeyondRadialReach(map, field, def, seed, band, budget - added);
                Sim.TickProfiler.End("crops/Grow/beyond", tpb);
            }
        }

        /// <summary>
        /// The rest of a field the radial spiral could not find room for: the nearest cells anywhere on the map that
        /// pass the same tests, by distance from where the field starts, as the food field already does
        /// (<c>FarmingInitiative.GrowFieldBeyondRadialReach</c>).
        ///
        /// <para/><b>Why.</b> <see cref="GenRadial.RadialPattern"/> stops at <see cref="GenRadial.MaxRadius"/>, and a
        /// field that starts at the food field's first cell found nothing inside that circle once the food field
        /// filled it. On seed 99 (builder play style) the town wanted two or three trees for wood, about forty cells
        /// on the map would have taken them, the food field covered a thousand cells round the spiral's start, and
        /// the tree farm stayed at none for the whole run while the pit houses waited on wooden beds. A player zones a
        /// woodlot wherever the soil will take trees; this does the same. One scan of the map, and only on a pass
        /// where the circle has already run dry.
        /// </summary>
        private static void GrowBeyondRadialReach(
            Map.Map map, Zone_Growing field, CropDemandDef def, IntVec3 seed, IntVec3? band, int budget)
        {
            ThingDef crop = def.crop;
            SettlementCompound? compound = map.settlementCompound;
            var candidates = new List<(int distSq, IntVec3 cell)>();
            // The cells fertile enough for the crop, kept until the terrain changes (backlog 120), not the whole map:
            // nothing else can pass CanSowIn, and the sort below orders them the same way whichever way they came.
            int[] ground = FarmingInitiative.SowableGround(map, crop);
            for (int k = 0; k < ground.Length; k++)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(ground[k]);
                if (!FarmingInitiative.CanSowIn(map, cell, crop)) continue;
                if (compound != null && compound.Reserves(CellRect.SingleCell(cell))) continue;
                candidates.Add(((cell - seed).LengthHorizontalSquared, cell));
            }
            // Nearest first; ties by position, so the field is a pure function of the map (no Rand draw).
            candidates.Sort((a, b) => a.distSq != b.distSq ? a.distSq.CompareTo(b.distSq)
                : a.cell.x != b.cell.x ? a.cell.x.CompareTo(b.cell.x) : a.cell.z.CompareTo(b.cell.z));

            int added = 0;
            for (int i = 0; i < candidates.Count && added < budget; i++)
            {
                IntVec3 cell = candidates[i].cell;
                if (!SettlementReach.CanReach(map, band, cell)) continue;
                if (!def.Worker.AllowsCell(map, cell)) continue;
                if (map.zoneManager.AddCell(field, cell)) added++;
            }
        }

        private static IntVec3 SeedCell(Map.Map map, Zone_Growing field, ThingDef crop)
        {
            if (field.CellCount > 0) return field.Cells[0];
            // A crop a bench works (cotton for a tailor's table) starts beside that bench, built or planned,
            // so the harvest lands within the bill's ingredient reach and is hauled to the bench's own stock
            // rather than to a granary out of reach. The spiral grows nearest-first, so the field starts as
            // close to the bench as sowable ground allows.
            ThingDef? product = crop.plant?.harvestedThingDef;
            if (product != null && TryFindBenchWorking(map, product, out IntVec3 bench)) return bench;
            Zone_Growing? food = FarmingInitiative.FieldOf(map);
            if (food != null && food.CellCount > 0) return food.Cells[0];
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i].RaceProps.Humanlike) return pawns[i].Position;
            }
            return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
        }

        /// <summary>The first bench on <paramref name="map"/>, standing, framed or planned, one of whose
        /// recipes takes <paramref name="product"/>.</summary>
        private static bool TryFindBenchWorking(Map.Map map, ThingDef product, out IntVec3 at)
        {
            foreach (ThingRequestGroup group in new[] { ThingRequestGroup.Building, ThingRequestGroup.BuildingFrame, ThingRequestGroup.Blueprint })
            {
                IReadOnlyList<Thing> things = map.listerThings.ThingsInGroup(group);
                for (int i = 0; i < things.Count; i++)
                {
                    ThingDef? benchDef = things[i] switch
                    {
                        Blueprint blueprint => blueprint.EntityToBuild,
                        Frame frame => frame.EntityToBuild,
                        _ => things[i].def,
                    };
                    if (benchDef == null || !Takes(benchDef, product)) continue;
                    at = things[i].Position;
                    return true;
                }
            }
            at = default;
            return false;
        }

        private static bool Takes(ThingDef bench, ThingDef product)
        {
            IReadOnlyList<Crafting.RecipeDef> recipes = bench.AllRecipes;
            for (int r = 0; r < recipes.Count; r++)
            {
                if (recipes[r].ingredients is not List<Crafting.IngredientCount> ingredients) continue;
                for (int i = 0; i < ingredients.Count; i++)
                {
                    if (ingredients[i].filter.Allows(product)) return true;
                }
            }
            return false;
        }
    }
}
