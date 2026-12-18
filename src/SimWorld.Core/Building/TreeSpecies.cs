using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Noise;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Which tree grows where (RimWorld: the trees a biome's <c>wildPlants</c> list names, placed by
    /// <c>GenStep_Plants</c> and regrown by <c>WildPlantSpawner</c>).
    ///
    /// <para/><b>The defect this closes.</b> Every map grew one tree, the poplar, from the boreal forest to the
    /// rainforest, so every world looked the same and a town in the tundra planted the same woodlot as one on the
    /// equator. The engagement study scored Boredom lowest and named that sameness. Real land is not like that: a
    /// temperate wood is oak, maple and birch with willow and poplar on the banks; a boreal one spruce and pine with
    /// birch and aspen where it was cleared; dry warm country acacia, olive and cypress; the tropics trumpet trees,
    /// teak, palm and bamboo.
    ///
    /// <para/><b>The model.</b> Each tree says where it grows wild and how common it is there
    /// (<see cref="PlantProperties.wildBiomes"/>), the plant's side of RimWorld's two-sided table. Where one cell gets
    /// a tree, which species it is follows three things, in the order they matter in life: the biome (a palm never
    /// grows in the taiga), whether the cell is beside water (<see cref="PlantProperties.wildWatersideFactor"/>:
    /// willows line the banks), and the stand it falls in (<see cref="StandFactor"/>): trees of one kind grow in
    /// groves, because a seed falls near its parent, so a forest reads as a birch stand beside an oak wood rather
    /// than a salad of every species on every cell.
    ///
    /// <para/>Only which species stands where comes from here. How many trees a map carries is still
    /// <c>MapGen.TreeTuning</c>'s, read off the tile's Timber deposit, so no wood count, no treeless-map logic and no
    /// regrowth rate moved. Every reader that asks "is this a tree" already asks <see cref="PlantProperties.IsTree"/>,
    /// so a woodcutter, a builder roofing over a sapling and the town counting the wood standing within reach treat
    /// every species alike. All of them yield the same wood (WoodLog), as in RimWorld.
    /// </summary>
    public static class TreeSpecies
    {
        /// <summary>Cells from water within which a tree counts as on the bank (<see cref="BesideWater"/>). This port's
        /// own: a willow's or a poplar's roots reach a few metres to the water table by a river.</summary>
        public const int WatersideRadius = 3;

        /// <summary>Frequency, per cell, of the noise that groups a species into stands: about one stand every 14
        /// cells. This port's own, chosen so a 200-cell map holds a few dozen groves of each common species.</summary>
        public const double StandFrequency = 0.07;

        /// <summary>How strongly the stand noise sways the pick. At 1.2 a species is about twice its biome weight at
        /// the heart of its stand and nearly absent between them; at 0 every cell would be an even mix.</summary>
        public const float StandContrast = 1.2f;

        /// <summary>Weight a species keeps however far it is from its stands, so a lone tree of any native kind can
        /// still turn up, as one does in life.</summary>
        public const float StandFloor = 0.05f;

        private sealed class Cache
        {
            public DefDatabase? database;
            public int count = -1;
            public List<ThingDef> trees = new List<ThingDef>();
        }

        private static Cache cache = new Cache();

        /// <summary>Every tree in content (<see cref="PlantProperties.IsTree"/>), by defName, rebuilt when the def
        /// database changes.</summary>
        public static IReadOnlyList<ThingDef> All
        {
            get
            {
                DefDatabase global = DefDatabase.Global;
                int count = DefDatabase<ThingDef>.DefCount;
                Cache c = cache;
                if (ReferenceEquals(c.database, global) && c.count == count) return c.trees;

                var fresh = new Cache { database = global, count = count };
                IReadOnlyList<ThingDef> defs = DefDatabase<ThingDef>.AllDefsListForReading;
                for (int i = 0; i < defs.Count; i++)
                {
                    if (defs[i].plant != null && defs[i].plant!.IsTree) fresh.trees.Add(defs[i]);
                }
                fresh.trees.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
                cache = fresh;
                return fresh.trees;
            }
        }

        /// <summary>The trees that grow wild in <paramref name="biome"/>, by defName.</summary>
        public static List<ThingDef> WildIn(BiomeDef? biome)
        {
            var result = new List<ThingDef>();
            IReadOnlyList<ThingDef> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].plant!.WildCommonalityIn(biome) > 0f) result.Add(all[i]);
            }
            return result;
        }

        /// <summary>Whether any cell within <see cref="WatersideRadius"/> of <paramref name="c"/> is water.</summary>
        public static bool BesideWater(Map.Map map, IntVec3 c)
        {
            for (int dx = -WatersideRadius; dx <= WatersideRadius; dx++)
            {
                for (int dz = -WatersideRadius; dz <= WatersideRadius; dz++)
                {
                    var n = new IntVec3(c.x + dx, 0, c.z + dz);
                    if (!GenGrid.InBounds(n, map)) continue;
                    if (map.terrainGrid.TerrainAt(n).IsWater) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The stand multiplier for <paramref name="tree"/> at <paramref name="c"/>: a smooth noise field, one per
        /// species and world tile, so a species is thick in its groves and thin between them. A pure function of the
        /// tile, the species and the cell, so map generation and regrowth years later agree on where the birch stand
        /// is, and a felled grove grows back as the same kind of wood.
        /// </summary>
        public static float StandFactor(Map.Map map, ThingDef tree, IntVec3 c)
        {
            int seed = unchecked(GenText.StableStringHash(tree.defName) ^ (map.tile * 7919));
            var noise = new Perlin(StandFrequency, 2.0, 0.5, 2, seed, NoiseQuality.Standard);
            double v = noise.GetValue(c.x, 0.0, c.z);
            return Math.Max(StandFloor, 1f + StandContrast * (float)v);
        }

        /// <summary>How likely <paramref name="tree"/> is, relative to the biome's other trees, to be the one at
        /// <paramref name="c"/>: its commonality in the biome, times its waterside factor on a bank, times its stand.</summary>
        public static float WeightAt(Map.Map map, ThingDef tree, BiomeDef? biome, IntVec3 c, bool besideWater)
        {
            PlantProperties props = tree.plant!;
            float w = props.WildCommonalityIn(biome);
            if (w <= 0f) return 0f;
            if (besideWater) w *= props.wildWatersideFactor;
            return w * StandFactor(map, tree, c);
        }

        /// <summary>
        /// The species of a wild tree rooting at <paramref name="c"/>, from <paramref name="roll"/> in [0, 1): a
        /// weighted pick over the biome's trees by <see cref="WeightAt"/>. A biome that names no tree (the ice
        /// sheet, which has no ground a tree could root in anyway) and a map on no tile fall back to the poplar, the
        /// tree this port grew everywhere before, so nothing that already grew a tree grows none.
        /// </summary>
        public static ThingDef PickWild(Map.Map map, BiomeDef? biome, IntVec3 c, float roll)
        {
            IReadOnlyList<ThingDef> all = All;
            bool besideWater = BesideWater(map, c);
            Span<float> weights = all.Count <= 64 ? stackalloc float[all.Count] : new float[all.Count];
            float total = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                weights[i] = WeightAt(map, all[i], biome, c, besideWater);
                total += weights[i];
            }
            if (total <= 0f) return TreeDefOf.Plant_TreePoplar;

            float target = roll * total;
            for (int i = 0; i < all.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                target -= weights[i];
                if (target < 0f) return all[i];
            }
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (weights[i] > 0f) return all[i];
            }
            return TreeDefOf.Plant_TreePoplar;
        }

        /// <summary>A tree counts among a biome's common trees, the ones a town would think to plant, when it is at
        /// least this share as common there as the biome's commonest. This port's own.</summary>
        public const float CommonShareToPlant = 0.5f;

        /// <summary>
        /// The tree a town on <paramref name="biome"/> plants for wood, or null where none grows wild there. Among the
        /// biome's common trees that can be sown (<see cref="CommonShareToPlant"/>), the one giving the most wood a day
        /// (yield ÷ grow days). That is how foresters choose: the fast timber that already thrives in the local
        /// climate, so poplar in temperate country, pine in the north, birch at the tree line, willow in cold bogs,
        /// acacia in dry warm land and the palm at a desert oasis, and never a tree the winters or droughts would
        /// kill. Ties go to the first defName, so the choice is a pure function of the content.
        /// </summary>
        public static ThingDef? BestToPlant(BiomeDef? biome)
        {
            if (biome == null) return null;
            IReadOnlyList<ThingDef> all = All;
            float commonest = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                if (Sowable(all[i].plant!)) commonest = Math.Max(commonest, all[i].plant!.WildCommonalityIn(biome));
            }
            if (commonest <= 0f) return null;

            ThingDef? best = null;
            float bestScore = 0f;
            for (int i = 0; i < all.Count; i++)
            {
                PlantProperties props = all[i].plant!;
                if (!Sowable(props) || props.WildCommonalityIn(biome) < commonest * CommonShareToPlant) continue;
                float score = props.harvestYield / props.growDays;
                if (score > bestScore)
                {
                    best = all[i];
                    bestScore = score;
                }
            }
            return best;

            static bool Sowable(PlantProperties p) => p.SowableInGround && p.harvestYield > 0 && p.growDays > 0f;
        }

        /// <summary>The wood a wild tree of <paramref name="biome"/> gives, on average over its species by commonality,
        /// or <paramref name="fallback"/> where none grows wild there: what one tree regrown in the wild is worth.</summary>
        public static float MeanWildYield(BiomeDef? biome, float fallback)
        {
            float weight = 0f, wood = 0f;
            IReadOnlyList<ThingDef> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                float c = all[i].plant!.WildCommonalityIn(biome);
                weight += c;
                wood += c * all[i].plant!.harvestYield;
            }
            return weight > 0f ? wood / weight : fallback;
        }

        /// <summary>The biome of the world tile <paramref name="map"/> sits on, or null when it sits on none.</summary>
        public static BiomeDef? BiomeOf(Map.Map map)
        {
            global::SimWorld.World.World? world = Find.World;
            if (map == null || world == null || world.grid == null) return null;
            if (map.tile < 0 || map.tile >= world.grid.TilesCount) return null;
            return world.grid.Tiles[map.tile].biome;
        }
    }
}
