using System.Collections.Generic;
using SimWorld.World;

namespace SimWorld.Defs
{
    /// <summary>
    /// How common a wild plant is in one biome (RimWorld: <c>RimWorld.PlantBiomeRecord</c>, the entries of
    /// <c>PlantProperties.wildBiomes</c>). RimWorld carries the same table from both sides, a biome's
    /// <c>wildPlants</c> and a plant's <c>wildBiomes</c>, and merges them; this port keeps only the plant's side, so a
    /// new species is one new file and no biome is edited.
    /// </summary>
    public class PlantBiomeRecord
    {
        public BiomeDef biome = null!;

        /// <summary>Relative weight among the biome's other wild species of the same kind. Only the ratios matter.</summary>
        public float commonality;
    }

    /// <summary>The wild half of <see cref="PlantProperties"/>: where a plant grows by itself. Its own file, so the
    /// trees lane added it without reshaping the growth half every crop reads.</summary>
    public partial class PlantProperties
    {
        /// <summary>The biomes this plant grows wild in and how common it is in each (RimWorld:
        /// <c>PlantProperties.wildBiomes</c>). Read for trees by <see cref="Building.TreeSpecies"/>: map generation
        /// and wild regrowth pick a tree's species from it, and a town's tree farm plants one that grows here.</summary>
        public List<PlantBiomeRecord>? wildBiomes;

        /// <summary>
        /// Multiplies <see cref="wildBiomes"/>' commonality on ground beside water (within
        /// <see cref="Building.TreeSpecies.WatersideRadius"/> cells of a pond, a river or a marsh's standing water).
        /// Above 1 for the trees whose roots want wet ground (willow, poplar, date palm), so they line the banks the way
        /// they do in life; 1, the default, for every other plant. This port's own: RimWorld places its willows by
        /// biome alone.
        /// </summary>
        public float wildWatersideFactor = 1f;

        /// <summary>This plant's <see cref="PlantBiomeRecord.commonality"/> in <paramref name="biome"/>, 0 where it does
        /// not grow wild.</summary>
        public float WildCommonalityIn(BiomeDef? biome)
        {
            if (biome == null || wildBiomes == null) return 0f;
            for (int i = 0; i < wildBiomes.Count; i++)
            {
                if (ReferenceEquals(wildBiomes[i].biome, biome)) return wildBiomes[i].commonality;
            }
            return 0f;
        }
    }
}
