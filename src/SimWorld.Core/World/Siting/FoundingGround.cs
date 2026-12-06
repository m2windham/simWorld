using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.MapGen;
using SimWorld.Things;

namespace SimWorld.World.Siting
{
    /// <summary>
    /// Whether a founding band could farm a tile at all: some ground its map can be made of
    /// (<see cref="GenStep_Terrain.BaseTerrainsFor"/>) is fertile enough to sow a food crop on, by the same
    /// test <see cref="FarmingInitiative.CropFor"/> uses to pick one. <c>Sim.Game.PickStartingTile</c> prefers
    /// such tiles for the founding settlement only.
    ///
    /// <para/><b>Why.</b> RimWorld's player sees a tile's terrain and growing season before settling and does
    /// not found a tribe on bare sand by accident; this port picks the founding tile itself. With RimWorld's
    /// fertility (sand 10%, below every food crop's sowing floor) an arid tile's all-sand map could feed nobody,
    /// and a threat-free band starved on one (<c>docs/perf/storyteller-pressure</c>, seed 2024). Later
    /// settlements choose by <see cref="SiteScorer"/> alone and may still land on hard ground.
    /// </summary>
    public static class FoundingGround
    {
        /// <summary>Deep soil (<see cref="DepositDefOf.ArableSoil"/>) on the tile at or above which a founding site counts
        /// as farmland in full. Our own number (translation): about the magnitude of a flat, well-watered lowland
        /// tile without a river, so a floodplain clears it with room to spare and a hill forest does not.</summary>
        public const float FoundingArableFloor = 0.4f;

        /// <summary>What a site with no deep soil of its own keeps of its score: a band can still be set down there
        /// when nowhere better exists, but never ahead of farmland.</summary>
        public const float FoundingNoSoilShare = 0.2f;

        /// <summary>
        /// How much of a site's <see cref="SiteScorer"/> score the founding settlement takes from its soil: from
        /// <see cref="FoundingNoSoilShare"/> with no deep soil on the tile up to 1 at <see cref="FoundingArableFloor"/>.
        ///
        /// <para/><b>Why (translation, not a port).</b> The first permanent towns rose where a crop could be grown
        /// year after year: the alluvial plains of the Tigris and Euphrates, the Nile, the Indus and the Yellow
        /// River, never the closed rainforest, whose thin soils carry shifting plots and not a town. The founding
        /// band here takes up farming within days, so its seat is a farming site. <see cref="SiteScorer"/> reads
        /// food as the best of soil, game and timber, which is right for a hunting camp, and with it every bench
        /// seed founded on a hill tile in tropical rainforest with no deep soil at all, its timber, game and stone
        /// outscoring the floodplains (backlog 76). This reads the soil the founding band will live on as a
        /// necessity, the way <see cref="SiteScorer"/> reads fresh water. Only the founding seat uses it.
        /// </summary>
        public static float SoilFactor(WorldGrid grid, int tileId)
        {
            // The tile's own soil, not a neighbour's: the settlement's map is this tile, and its fields are on it.
            float soil = grid.Tiles[tileId].DepositMagnitude(DepositDefOf.ArableSoil);
            return FoundingNoSoilShare + (1f - FoundingNoSoilShare) * GenMath.Clamp01(soil / FoundingArableFloor);
        }

        public static bool CanFarm(Tile tile)
        {
            float best = 0f;
            foreach (TerrainDef terrain in GenStep_Terrain.BaseTerrainsFor(tile))
            {
                if (terrain.fertility > best) best = terrain.fertility;
            }
            if (best <= 0f) return false;

            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef def = all[i];
                if (def.category != ThingCategory.Plant || def.plant == null || !def.plant.SowableInGround) continue;
                if (def.plant.sowMinFertility > best) continue;
                if (FarmingInitiative.NutritionPerCellPerDay(def) > 0f) return true;
            }
            return false;
        }
    }
}
