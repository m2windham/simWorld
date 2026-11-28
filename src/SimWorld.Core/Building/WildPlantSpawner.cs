using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.MapGen;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The wild plant <see cref="WildPlantSpawner"/> regrows, bound by defName in its own
    /// <c>[DefOf]</c> class the way every other per-module one here is (<see cref="ConstructionThingDefOf"/>).
    /// The same def <c>MapGen.MapGenThingDefOf.WildPlant</c> names: generation scatters it, this regrows
    /// it.</summary>
    [DefOf]
    public static class WildPlantDefOf
    {
        public static ThingDef WildPlant = null!;
    }

    /// <summary>
    /// Wild plants coming back after something clears them (RimWorld: <c>RimWorld.WildPlantSpawner</c>, a
    /// per-map component that keeps a map's undergrowth near the density its biome supports).
    ///
    /// <para/><b>The defect this closes.</b> <c>MapGen.GenStep_Scatterers</c> scattered undergrowth across a
    /// new map at the density its tile's biome implied, and that was the last word on the subject: cut a
    /// map's plants for wood, burn them, build over them, and the ground stayed bare for the rest of the
    /// game. <see cref="BiomeDef.wildPlantRegrowDays"/> — content authored for all eleven land biomes, from a
    /// tropical rainforest's 8 days to an extreme desert's 80 — was read by no line of the core. So a
    /// rainforest and a desert recovered at exactly the same speed, which is to say neither of them did.
    ///
    /// <para/><b>The model.</b> Two numbers, both taken from content rather than invented here:
    /// <list type="bullet">
    /// <item>How much undergrowth this map should carry — <see cref="MapGenTuning.WildPlantSignal"/> and
    /// <see cref="MapGenTuning.PlantCellsPerItem"/>, the very formula generation used to place it, so a map
    /// regrows toward the density it was born with rather than toward a second, separately-tuned one.</item>
    /// <item>How fast it comes back — <see cref="BiomeDef.wildPlantRegrowDays"/>, read as the days a map
    /// stripped bare needs to fill itself again. That reading is this port's own (RimWorld's exact use of the
    /// field is not sourceable in this sandbox), so it is pinned by tests asserting the trend and the rough
    /// timescale — a rainforest beats a desert, a cleared map is meaningfully back within its own regrow
    /// window — never by a literal count.</item>
    /// </list>
    /// The two combine into a plants-per-tick rate of <c>desired / (regrowDays × 60000)</c>, rolled as a
    /// chance each tick while the map is below its desired count. Linear, not asymptotic: a map missing half
    /// its plants and a map missing all of them regrow at the same rate per tick, which is what makes
    /// "regrow days" mean the plain thing it says.
    ///
    /// <para/><b>Determinism.</b> Every roll goes through <see cref="RandomStream.ChanceSeeded"/> and
    /// <see cref="RandomStream.RangeSeeded"/>, seeded from the map's own id and the current tick, so this
    /// draws nothing from the ambient <see cref="Rand.Current"/> stream and cannot shift any other system's
    /// sequence — the same reason <c>World.EmergenceManager</c> owns a stream of its own. Two runs of the
    /// same game regrow the same plants in the same cells on the same ticks.
    ///
    /// <para/><b>A map with no world tile does nothing here</b>, exactly as <c>Weather.MapClimate</c> treats
    /// the same state: most tests build a bare <see cref="Map.Map"/> that never sat on a planet, and nothing
    /// should start growing on it.
    /// </summary>
    public static class WildPlantSpawner
    {
        /// <summary>Random cells tried per spawn before giving up until the next tick. A miss is cheap and
        /// common (roofed, built on, water, infertile, already planted); an exhaustive search for a cell the
        /// undergrowth does not need is not worth paying for, the same trade
        /// <c>MapGen.GenStep_Scatterers</c> already makes when it scatters.</summary>
        public const int MaxCellTriesPerSpawn = 5;

        /// <summary>
        /// Purpose offsets handed to <see cref="SeedFor"/> for the food-bearing plant's own rolls. Above
        /// everything the scrub pass uses (0 for its chance, then 2..2×<see cref="MaxCellTriesPerSpawn"/>+1
        /// for its cell tries) so that adding a second plant to this tick moved no roll the first one was
        /// already making: a save generated before food plants existed regrows its scrub in exactly the same
        /// cells on exactly the same ticks as it did then. Determinism is a feature, and "I added a system"
        /// is not a licence to reshuffle another one's stream.
        /// </summary>
        private const int FoodPlantChancePurpose = 100;

        private const int FoodPlantCellPurposeBase = 200;

        /// <summary>Purpose offsets for the tree's rolls, above both passes before it for the same reason the
        /// food plant's sit above scrub's: adding trees moved no roll either of them makes.</summary>
        private const int TreeChancePurpose = 300;

        private const int TreeCellPurposeBase = 400;

        /// <summary>Called once per map per tick from <see cref="Map.Map.MapTick"/>. Three kinds of wild plant
        /// come back here, each toward its own density and all at the biome's one regrow pace: ordinary
        /// scrub (<see cref="WildPlantDefOf.WildPlant"/>), the plant that bears food
        /// (<see cref="WildFoodDefOf.Plant_Berry"/> — see <see cref="WildFoodTuning"/> for why the second one
        /// is load-bearing rather than decoration) and the tree (<see cref="TreeDefOf.Plant_TreePoplar"/>),
        /// the map's one renewable source of wood.</summary>
        public static void WildPlantSpawnerTick(Map.Map map)
        {
            if (map == null) return;

            Tile? tile = TryResolveTile(map);
            if (tile == null) return;

            BiomeDef? biome = tile.biome;
            if (biome == null || biome.wildPlantRegrowDays <= 0f) return;

            int tick = Find.TickManager.TicksGame;

            RegrowToward(map, tile, biome, tick, WildPlantDefOf.WildPlant, DesiredWildPlantCount(map, tile),
                chancePurpose: 0, cellPurposeBase: 0);
            RegrowToward(map, tile, biome, tick, WildFoodDefOf.Plant_Berry, DesiredWildFoodPlantCount(map, tile),
                chancePurpose: FoodPlantChancePurpose, cellPurposeBase: FoodPlantCellPurposeBase);
            // Trees (RimWorld's WildPlantSpawner regrows them with everything else): a forest felled for its
            // wood comes back at the biome's pace, toward the count MapGen.GenStep_Trees placed. A regrown tree
            // starts as a seedling and cannot be felled until it reaches its harvestMinGrowth, so the wood
            // comes back more slowly than the trees do.
            RegrowToward(map, tile, biome, tick, TreeDefOf.Plant_TreePoplar, DesiredTreeCount(map, tile),
                chancePurpose: TreeChancePurpose, cellPurposeBase: TreeCellPurposeBase);
        }

        /// <summary>How many trees this map's tile supports: <see cref="MapGen.TreeTuning.DesiredTreeCount"/>,
        /// the formula <c>MapGen.GenStep_Trees</c> placed them with.</summary>
        public static int DesiredTreeCount(Map.Map map, Tile tile) =>
            map == null ? 0 : TreeTuning.DesiredTreeCount(map.cellIndices.NumGridCells, tile);

        /// <summary>One plant kind's regrowth: the same "a whole map's worth over the biome's regrow days,
        /// rolled once per tick while below target" model for both, differing only in what is being counted
        /// and which seeded stream the rolls come off.</summary>
        private static void RegrowToward(
            Map.Map map, Tile tile, BiomeDef biome, int tick, ThingDef def, int desired, int chancePurpose, int cellPurposeBase)
        {
            if (desired <= 0) return;
            bool local = def.plant != null && def.plant.IsTree && JudgedLocally(map, desired);
            if (!local && map.listerThings.ThingsOfDef(def).Count >= desired) return;

            float chance = SpawnChancePerTick(desired, biome.wildPlantRegrowDays);
            if (!RandomStream.ChanceSeeded(chance, SeedFor(map, tick, chancePurpose))) return;

            TrySpawnOne(map, tick, def, cellPurposeBase, local ? desired : 0);
        }

        /// <summary>How far round a candidate cell a tree looks to judge whether its neighbourhood is full
        /// (RimWorld: <c>WildPlantSpawner.SaturatedAt</c> walks the regions within this distance of the cell).
        /// Recalled from the decompile, not sourced in this sandbox: the tests pin "a felled stand regrows while
        /// a walled-off one stands full", not the literal.</summary>
        public const float LocalSaturationRadius = 20f;

        /// <summary>Below this many trees expected in one <see cref="LocalSaturationRadius"/> disc, a neighbourhood
        /// is too sparse to judge on its own and the whole map's count decides, as RimWorld's
        /// <c>SaturatedAt</c> does for a thin map. Recalled, not sourced, like the radius.</summary>
        public const float LocalSaturationMinDesired = 4f;

        /// <summary>Whether trees are judged full by neighbourhood rather than by the whole map's count: when the
        /// map is dense enough that one <see cref="LocalSaturationRadius"/> disc expects more than
        /// <see cref="LocalSaturationMinDesired"/> of them.</summary>
        private static bool JudgedLocally(Map.Map map, int desired) =>
            desired * (float)GenRadial.NumCellsInRadius(LocalSaturationRadius) / map.cellIndices.NumGridCells > LocalSaturationMinDesired;

        /// <summary>
        /// Whether the ground a walker at <paramref name="cell"/> could reach within <see cref="LocalSaturationRadius"/>
        /// already holds its share of the map's <paramref name="desired"/> trees (RimWorld:
        /// <c>WildPlantSpawner.SaturatedAt</c>, which counts the plants and the plants wanted in the regions it can
        /// walk to from the cell).
        ///
        /// <para/><b>The defect this closes.</b> Regrowth used to stop once the whole map held
        /// <paramref name="desired"/> trees, wherever they stood. Citizens fell only the trees they can reach, and
        /// regrowth lands on any open cell, so over years the trees gathered in hollows the mountain walls off —
        /// never felled, always counted — until the map was "full" with none a citizen could reach. Seed 101 of
        /// the 20-citizen arc had 500 trees from day 450, 488 of them in rock-walled pockets, and no wood. Judged
        /// by neighbourhood, a felled stand comes back whatever stands behind the rock.
        ///
        /// <para/>A neighbourhood's share is the map's density on tree ground (fertile enough, open, not water)
        /// times the tree ground it holds, so it regrows toward the density generation gave it.
        /// </summary>
        private static bool TreeSaturatedAt(Map.Map map, IntVec3 cell, int desired)
        {
            int mapGround = 0;
            foreach (IntVec3 c in map.AllCells)
            {
                if (IsTreeGround(map, c)) mapGround++;
            }
            if (mapGround == 0) return true;

            int ground = 0, trees = 0;
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            int count = GenRadial.NumCellsInRadius(LocalSaturationRadius);
            for (int i = 0; i < count; i++)
            {
                IntVec3 c = cell + pattern[i];
                // Ground walled off from the cell is another neighbourhood, as a region RimWorld cannot walk into is.
                if (!GenGrid.InBounds(c, map) || !map.reachability.CanReachCells(cell, c)) continue;
                if (IsTreeGround(map, c)) ground++;
                Plant? plant = map.thingGrid.ThingAt<Plant>(c);
                if (plant != null && plant.def.plant != null && plant.def.plant.IsTree) trees++;
            }
            return trees >= (float)desired / mapGround * ground;
        }

        /// <summary>Ground a tree could stand on, whatever is on it now: walkable, not water, fertile enough.</summary>
        private static bool IsTreeGround(Map.Map map, IntVec3 c)
        {
            TerrainDef terrain = map.terrainGrid.TerrainAt(c);
            return !terrain.IsWater && terrain.fertility >= TreeTuning.MinFertility && map.pathGrid.Walkable(c);
        }

        /// <summary>
        /// How many wild plants this map's tile supports, from the same density formula
        /// <c>MapGen.GenStep_Scatterers</c> placed them with.
        /// </summary>
        public static int DesiredWildPlantCount(Map.Map map, Tile tile)
        {
            float signal = MapGenTuning.WildPlantSignal(tile);
            if (signal <= 0f) return 0;
            float cellsPerItem = MapGenTuning.PlantCellsPerItem(signal);
            if (cellsPerItem <= 0f) return 0;
            return (int)(map.cellIndices.NumGridCells / cellsPerItem);
        }

        /// <summary>
        /// How many food-bearing wild plants this map's tile supports, from the same formula
        /// <c>MapGen.GenStep_Scatterers</c> placed them with (<see cref="WildFoodTuning"/>) — the second
        /// instance of this class's "one formula, two readers" rule, and the reason a map's larder does not
        /// drift away from its own biome over a game's length.
        /// </summary>
        public static int DesiredWildFoodPlantCount(Map.Map map, Tile tile) =>
            map == null ? 0 : WildFoodTuning.DesiredFoodPlantCount(map.cellIndices.NumGridCells, tile);

        /// <summary>
        /// Chance of one plant returning this tick: the whole map's worth spread evenly over
        /// <paramref name="regrowDays"/> days, capped at 1 (a cap the shipped biomes never come near — the
        /// densest biome on a default-sized map sits near 0.004).
        /// </summary>
        public static float SpawnChancePerTick(int desiredCount, float regrowDays)
        {
            if (desiredCount <= 0 || regrowDays <= 0f) return 0f;
            float perTick = desiredCount / (regrowDays * GenDate.TicksPerDay);
            return perTick > 1f ? 1f : perTick;
        }

        /// <summary>One plant on the first of a few random cells that will take it. <paramref name="localDesired"/>,
        /// when positive, is the map's tree target, and a cell whose neighbourhood already holds its share of it is
        /// passed over (<see cref="TreeSaturatedAt"/>).</summary>
        private static void TrySpawnOne(Map.Map map, int tick, ThingDef def, int cellPurposeBase, int localDesired)
        {
            for (int attempt = 1; attempt <= MaxCellTriesPerSpawn; attempt++)
            {
                int x = RandomStream.RangeSeeded(0, map.Size.x, SeedFor(map, tick, cellPurposeBase + attempt * 2));
                int z = RandomStream.RangeSeeded(0, map.Size.z, SeedFor(map, tick, cellPurposeBase + attempt * 2 + 1));
                var cell = new IntVec3(x, 0, z);
                if (def.plant != null && def.plant.IsTree ? !TreeTuning.CanGrowTreeAt(map, cell) : !CanRegrowAt(map, cell)) continue;
                // RimWorld's CheckSpawnWildPlantAt refuses a snowed-in cell for every wild plant, trees included.
                if (!PlantUtility.SnowAllowsPlanting(cell, map)) continue;
                if (localDesired > 0 && TreeSaturatedAt(map, cell, localDesired)) continue;

                Thing plant = ThingMaker.MakeThing(def);
                if (plant is Plant seedling) seedling.Growth = Plant.SeedlingGrowth;
                GenSpawn.Spawn(plant, cell, map);
                return;
            }
        }

        /// <summary>Open, unroofed, fertile ground with nothing already growing on it — the same conditions
        /// generation scatters plants under, plus the "nothing already growing here" check generation can
        /// skip because it only ever runs on an empty map.</summary>
        private static bool CanRegrowAt(Map.Map map, IntVec3 cell)
        {
            if (map.roofGrid.Roofed(cell)) return false;
            if (map.edificeGrid[cell] != null) return false;
            if (map.thingGrid.CellContains(cell, ThingCategory.Plant)) return false;
            TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
            return !terrain.IsWater && terrain.fertility > 0f;
        }

        /// <summary>The world tile this map sits on, or null when it has none (no world current, no tile
        /// assigned, or a tile outside this world's grid) — resolved live and guarded exactly as
        /// <c>Weather.MapClimate.TryResolve</c> does it, and for the same reason.</summary>
        private static Tile? TryResolveTile(Map.Map map)
        {
            global::SimWorld.World.World? world = Find.World;
            if (world == null || world.grid == null) return null;
            if (map.tile < 0 || map.tile >= world.grid.TilesCount) return null;
            return world.grid.Tiles[map.tile];
        }

        /// <summary>A seed unique to (map, tick, purpose); <see cref="RandomStream"/>'s seeded statics hash it
        /// before use, so a plain mix is enough to keep two maps, two ticks and two cell tries independent.</summary>
        private static int SeedFor(Map.Map map, int tick, int purpose)
        {
            unchecked
            {
                uint hash = (uint)map.uniqueID * 2654435761u;
                hash ^= (uint)tick * 2246822519u;
                hash ^= (uint)purpose * 3266489917u;
                return (int)hash;
            }
        }
    }
}
