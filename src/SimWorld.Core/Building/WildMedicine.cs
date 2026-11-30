using SimWorld.Defs;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The wild plant that yields medicine. Its own <c>[DefOf]</c> class, per CLAUDE.md.</summary>
    [DefOf]
    public static class WildMedicineDefOf
    {
        public static ThingDef Plant_HealrootWild = null!;
    }

    /// <summary>
    /// How much wild comfrey (<c>Plant_HealrootWild</c>, RimWorld's wild healroot) a map's undergrowth carries:
    /// a fixed share of its food plants (<see cref="WildFoodTuning"/>), so it follows the biome's
    /// <see cref="BiomeDef.forageability"/> the same way, placed by <c>MapGen.GenStep_Scatterers</c> and kept there
    /// by <see cref="WildPlantSpawner"/>, both from <see cref="DesiredMedicinePlantCount"/>.
    /// <para/>
    /// <b>Why.</b> Medicine came from the starting stock and from the sown crop, which needs a grower at Plants 8.
    /// A band with nobody that skilled ran out within days of its first raid and never had another dose, so every
    /// later wound was tended bare-handed and infection killed about half of those it reached. See
    /// <c>Plants_HealrootWild.xml</c> for the measurement.
    /// <para/>
    /// <b>Ported, with the amount this port's own.</b> No era changes that a band gathers herbs. The share is not
    /// RimWorld's (its per-biome <c>wildPlants</c> table is not carried); it is set so that a temperate map holds a
    /// few dozen doses and regrows a few a day at most: enough to tend a raid's wounded, not enough to make
    /// medicine free. The tests pin that it grows, scales with the land and comes back, never the count.
    /// </summary>
    public static class WildMedicineTuning
    {
        /// <summary>Food plants per wild comfrey plant. This port's own.</summary>
        public const float FoodPlantsPerMedicinePlant = 20f;

        /// <summary>Cells of map per wild comfrey plant on <paramref name="tile"/>, or 0 where nothing grows wild.</summary>
        public static float MedicinePlantCellsPerItem(Tile? tile)
        {
            float food = WildFoodTuning.FoodPlantCellsPerItem(tile);
            return food <= 0f ? 0f : food * FoodPlantsPerMedicinePlant;
        }

        /// <summary>How many wild comfrey plants a map of <paramref name="numGridCells"/> cells on
        /// <paramref name="tile"/> should carry.</summary>
        public static int DesiredMedicinePlantCount(int numGridCells, Tile? tile)
        {
            float cellsPerItem = MedicinePlantCellsPerItem(tile);
            if (cellsPerItem <= 0f || numGridCells <= 0) return 0;
            return (int)(numGridCells / cellsPerItem);
        }
    }
}
