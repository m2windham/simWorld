using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

        /// <summary>Purpose offset for the roll that picks a regrown tree's species (<see cref="TreeSpecies.PickWild"/>),
        /// above every pass's own, so naming the species moved no roll that decides whether and where a tree returns.</summary>
        private const int TreeSpeciesPurpose = 700;

        /// <summary>Called once per map per tick from <see cref="Map.Map.MapTick"/>. Three kinds of wild plant
        /// come back here, each toward its own density and all at the biome's one regrow pace: ordinary
        /// scrub (<see cref="WildPlantDefOf.WildPlant"/>), the plant that bears food
        /// (<see cref="WildFoodDefOf.Plant_Berry"/> — see <see cref="WildFoodTuning"/> for why the second one
        /// is load-bearing rather than decoration) and the trees (<see cref="TreeSpecies"/>: whichever of the biome's
        /// species suits the cell), the map's one renewable source of wood.</summary>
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
            // The trees are one pass whatever their species: they are counted together and the species is picked
            // only once a cell is found (TrySpawnOne), so a forest of mixed wood regrows at the rate one of poplars did.
            RegrowToward(map, tile, biome, tick, TreeDefOf.Plant_TreePoplar, DesiredTreeCount(map, tile),
                chancePurpose: TreeChancePurpose, cellPurposeBase: TreeCellPurposeBase);
            // Wild comfrey (WildMedicineTuning): the medicine a band gathers comes back too.
            RegrowToward(map, tile, biome, tick, WildMedicineDefOf.Plant_HealrootWild, DesiredWildMedicinePlantCount(map, tile),
                chancePurpose: MedicinePlantChancePurpose, cellPurposeBase: MedicinePlantCellPurposeBase);
        }

        /// <summary>Purpose offsets for wild comfrey's rolls, above every pass before it, for the same reason.</summary>
        private const int MedicinePlantChancePurpose = 500;

        private const int MedicinePlantCellPurposeBase = 600;

        /// <summary>How many wild comfrey plants this map's tile supports (<see cref="WildMedicineTuning"/>).</summary>
        public static int DesiredWildMedicinePlantCount(Map.Map map, Tile tile) =>
            map == null ? 0 : WildMedicineTuning.DesiredMedicinePlantCount(map.cellIndices.NumGridCells, tile);

        /// <summary>How many trees this map's tile supports: <see cref="MapGen.TreeTuning.DesiredTreeCount"/>,
        /// the formula <c>MapGen.GenStep_Trees</c> placed them with.</summary>
        public static int DesiredTreeCount(Map.Map map, Tile tile) =>
            map == null ? 0 : TreeTuning.DesiredTreeCount(map.cellIndices.NumGridCells, tile);

        /// <summary>One plant kind's regrowth: the same "a whole map's worth over the biome's regrow days,
        /// rolled once per tick" model for every kind, differing only in what is being counted and which seeded
        /// stream the rolls come off. Whether a cell still wants one is judged by its neighbourhood
        /// (<see cref="SaturatedAt"/>), never by the whole map's count.</summary>
        private static void RegrowToward(
            Map.Map map, Tile tile, BiomeDef biome, int tick, ThingDef def, int desired, int chancePurpose, int cellPurposeBase)
        {
            if (desired <= 0) return;

            float chance = SpawnChancePerTick(desired, biome.wildPlantRegrowDays);
            if (!RandomStream.ChanceSeeded(chance, SeedFor(map, tick, chancePurpose))) return;

            TrySpawnOne(map, biome, tick, def, cellPurposeBase, desired);
        }

        /// <summary>
        /// Whether the ground a walker at <paramref name="cell"/> could reach already holds its share of the map's
        /// <paramref name="desired"/> plants of <paramref name="def"/> (RimWorld: <c>WildPlantSpawner.SaturatedAt</c>,
        /// which counts the plants, and the plants wanted, in the regions it can walk to from the cell, for every wild
        /// plant alike).
        ///
        /// <para/><b>The defect this closes.</b> Regrowth used to stop once the whole map held
        /// <paramref name="desired"/> plants of a kind, wherever they stood. Citizens fell and pick only what they can
        /// reach, and regrowth lands on any open cell, so over years the plants gathered in hollows the mountain walls
        /// off, never taken and always counted, until the map was "full" with none a citizen could reach. Seed 101 of
        /// the 20-citizen arc had 500 trees from day 450, 488 of them in rock-walled pockets, and no wood. Trees were
        /// fixed first (wood-reach lane); berry bushes and scrub drifted the same way, and wild food is what a band
        /// eats before its fields come in and whenever they fail (regrowth lane).
        ///
        /// <para/>A walkable area's share is the map's density on its kind's ground (<see cref="IsGroundFor"/>) times
        /// the ground it holds, so a stripped area regrows toward the density generation gave it, whatever stands
        /// behind the rock.
        ///
        /// <para/><b>A recorded deviation.</b> RimWorld walks only the regions within about 20 cells of the cell.
        /// Here the neighbourhood is the cell's whole walkable area (its regions' connected component): regions in
        /// this port are not RimWorld's 12x12 squares, and judged over a 20-cell disc a freshly generated map read
        /// its ordinary unevenness, and a town's cleared ground, as thin. A founded town's map grew a fifth more
        /// trees than generation placed within twenty days, among its building sites, and stalled its renewal
        /// (<c>RenewalLaterErasTests</c>). What matters for the defect is the part kept: ground nobody can walk to
        /// is somebody else's neighbourhood.
        /// </summary>
        private static bool SaturatedAt(Map.Map map, IntVec3 cell, ThingDef def, int desired)
        {
            int component = map.reachability.ComponentAt(cell);
            Neighbourhoods n = NeighbourhoodsOf(map);
            bool tree = IsTree(def);
            int mapGround = tree ? n.treeMapGround : n.plantMapGround;
            if (mapGround == 0 || component < 0) return true;
            (tree ? n.treeGround : n.plantGround).TryGetValue(component, out int ground);

            int plants = 0;
            if (tree)
            {
                // Every species counts toward the one tree target, as every species was placed against it.
                IReadOnlyList<ThingDef> species = TreeSpecies.All;
                for (int s = 0; s < species.Count; s++) plants += CountIn(map, species[s], component);
            }
            else
            {
                plants = CountIn(map, def, component);
            }
            return plants >= (float)desired / mapGround * ground;
        }

        private static int CountIn(Map.Map map, ThingDef def, int component)
        {
            int plants = 0;
            IReadOnlyList<Thing> all = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < all.Count; i++)
            {
                if (map.reachability.ComponentAt(all[i].Position) == component) plants++;
            }
            return plants;
        }

        private static bool IsTree(ThingDef def) => def.plant != null && def.plant.IsTree;

        /// <summary>Ground a wild plant of its kind could stand on, whatever is on it now: walkable and not water, and
        /// for a tree fertile enough to take root (<see cref="TreeTuning.MinFertility"/>), for anything else fertile at
        /// all (<see cref="CanRegrowAt"/>'s terrain test).</summary>
        private static bool IsGroundFor(bool tree, Map.Map map, IntVec3 c)
        {
            TerrainDef terrain = map.terrainGrid.TerrainAt(c);
            if (terrain.IsWater || !map.pathGrid.Walkable(c)) return false;
            return tree ? terrain.fertility >= TreeTuning.MinFertility : terrain.fertility > 0f;
        }

        /// <summary>Each walkable area's ground, by the component <see cref="AI.Reachability.ComponentAt"/> gives it,
        /// for trees and for every other wild plant, and how many cells each area holds. Recounted only when the regions
        /// rebuild (a wall, a door, a building raised or razed), not on every spawn try: a try used to walk every cell of
        /// the map asking reachability of each, and with every wild plant judged this way that walk would run three
        /// times as often. A floor laid between two rebuilds is counted at the next one.</summary>
        private sealed class Neighbourhoods
        {
            public int version = -1;
            public int treeMapGround, plantMapGround;
            public readonly Dictionary<int, int> treeGround = new Dictionary<int, int>();
            public readonly Dictionary<int, int> plantGround = new Dictionary<int, int>();
            public readonly Dictionary<int, int> cells = new Dictionary<int, int>();
        }

        // Keyed weakly so a map that is dropped takes its counts with it.
        private static readonly ConditionalWeakTable<Map.Map, Neighbourhoods> neighbourhoods = new ConditionalWeakTable<Map.Map, Neighbourhoods>();

        private static Neighbourhoods NeighbourhoodsOf(Map.Map map)
        {
            map.regionAndRoomUpdater.RebuildIfNeeded();
            Neighbourhoods n = neighbourhoods.GetOrCreateValue(map);
            int version = map.regionAndRoomUpdater.Version;
            if (n.version == version) return n;

            n.version = version;
            n.treeMapGround = n.plantMapGround = 0;
            n.treeGround.Clear();
            n.plantGround.Clear();
            n.cells.Clear();
            foreach (IntVec3 c in map.AllCells)
            {
                int component = map.reachability.ComponentAt(c);
                if (component >= 0) Add(n.cells, component);
                if (IsGroundFor(true, map, c))
                {
                    n.treeMapGround++;
                    if (component >= 0) Add(n.treeGround, component);
                }
                if (IsGroundFor(false, map, c))
                {
                    n.plantMapGround++;
                    if (component >= 0) Add(n.plantGround, component);
                }
            }
            return n;

            static void Add(Dictionary<int, int> counts, int key) => counts[key] = counts.TryGetValue(key, out int v) ? v + 1 : 1;
        }

        /// <summary>
        /// Trees a day regrowth can bring back to the ground a walker at <paramref name="cell"/> can reach, while that
        /// ground is short of its share: the map's daily spawn rate for trees (<see cref="SpawnChancePerTick"/>) times
        /// the chance that a spawn lands there. A spawn tries up to <see cref="MaxCellTriesPerSpawn"/> random cells and
        /// roots on the first that would take a tree now (<see cref="TreeTuning.CanGrowTreeAt"/>: fertile enough,
        /// open, unroofed and bare), so that chance is the share of the map such reachable cells make, <c>g</c>, summed
        /// over the tries a spawn gets before it roots: <c>g (1 - (1 - G)^tries) / G</c>, with <c>G</c> the share of
        /// such cells on the whole map. Read by the settlement deciding
        /// whether the wild keeps its fires and sites in wood. 0 on a map with no world tile, where nothing regrows.
        ///
        /// <para/><b>The defect this closes.</b> The estimate used to count every reachable cell as ground a tree
        /// could root on, rock, sand and thin soil alike. On seed 99 (builder play style) only about 400 cells were
        /// fertile enough for a tree, generation placed none, and the map never held more than four; the estimate
        /// still credited the wild with 3.2 trees a day, some 87 logs, against a town wanting 4 to 5. So no tree farm
        /// was ever sown, the town held no wood for 600 days, and its pit houses stood for a hundred days with their
        /// earth walls up and their wooden beds unbuilt, nobody moving in. A real band whose ground grows no timber
        /// plants or fetches it; it does not wait on a forest that is not there.
        ///
        /// <para/>Counting fertile ground was not enough: generation scatters scrub, berry bushes and comfrey over the
        /// same soil, a cell with any plant on it takes no tree, and on seed 99 that still credited 0.56 trees a day
        /// (15 logs) while one tree stood for a hundred days. So the cells are counted as they are now, and the
        /// estimate falls as fields, stockpiles and undergrowth cover the ground and rises as it is cleared. Snow,
        /// which also stops a spawn, is a season's pause and is not counted. Recounted on every call, a walk of the
        /// map's cells: the settlement reads it once a rare tick per town.
        /// </summary>
        public static float TreesRegrownPerDayNear(Map.Map map, IntVec3 cell)
        {
            if (map == null) return 0f;
            Tile? tile = TryResolveTile(map);
            BiomeDef? biome = tile?.biome;
            if (tile == null || biome == null || biome.wildPlantRegrowDays <= 0f) return 0f;
            int desired = DesiredTreeCount(map, tile);
            int component = map.reachability.ComponentAt(cell);
            if (desired <= 0 || component < 0) return 0f;
            // The cells counted are those TreeTuning.CanGrowTreeAt takes, as before; only the ground's half of that
            // question is answered once and kept until the terrain changes (backlog 120: the whole map was walked on
            // every call, a rare tick per town for the rest of the game, though the fertile ground on it never moved).
            // Counts are sums, so walking the kept cells gives the same two numbers.
            int ground = 0, mapGround = 0;
            int[] fertile = TreeGround(map);
            CellIndices indices = map.cellIndices;
            for (int k = 0; k < fertile.Length; k++)
            {
                IntVec3 c = indices.IndexToCell(fertile[k]);
                if (!TreeTuning.IsOpenForTreeAt(map, c)) continue;
                mapGround++;
                if (map.reachability.ComponentAt(c) == component) ground++;
            }
            if (ground <= 0) return 0f;
            float cells = map.cellIndices.NumGridCells;
            float mapShare = mapGround / cells;
            float landsHere = ground / cells * (1f - (float)System.Math.Pow(1f - mapShare, MaxCellTriesPerSpawn)) / mapShare;
            return desired / biome.wildPlantRegrowDays * landsHere;
        }

        /// <summary>Every cell of <paramref name="map"/> whose ground would take a tree (<see cref="TreeTuning.GroundTakesTree"/>),
        /// by index in map order, rebuilt when the terrain grid has changed since (<see cref="TerrainGrid.Version"/>).</summary>
        internal static int[] TreeGround(Map.Map map)
        {
            TreeGroundCells kept = treeGroundCells.GetOrCreateValue(map);
            TerrainGrid terrain = map.terrainGrid;
            if (kept.cells != null && ReferenceEquals(kept.grid, terrain) && kept.version == terrain.Version) return kept.cells;
            var cells = new List<int>();
            int n = map.cellIndices.NumGridCells;
            for (int i = 0; i < n; i++)
            {
                if (TreeTuning.GroundTakesTree(terrain.TerrainAt(i))) cells.Add(i);
            }
            kept.cells = cells.ToArray();
            kept.grid = terrain;
            kept.version = terrain.Version;
            return kept.cells;
        }

        private sealed class TreeGroundCells
        {
            public int[]? cells;
            public TerrainGrid? grid;
            public int version;
        }

        private static readonly ConditionalWeakTable<Map.Map, TreeGroundCells> treeGroundCells = new ConditionalWeakTable<Map.Map, TreeGroundCells>();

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

        /// <summary>One plant on the first of a few random cells that will take it. <paramref name="desired"/> is the
        /// map's target for the kind, and a cell whose neighbourhood already holds its share of it is passed over
        /// (<see cref="SaturatedAt"/>). For trees <paramref name="def"/> only says "a tree": the species is the one
        /// <see cref="TreeSpecies.PickWild"/> gives the cell found.</summary>
        private static void TrySpawnOne(Map.Map map, BiomeDef biome, int tick, ThingDef def, int cellPurposeBase, int desired)
        {
            for (int attempt = 1; attempt <= MaxCellTriesPerSpawn; attempt++)
            {
                int x = RandomStream.RangeSeeded(0, map.Size.x, SeedFor(map, tick, cellPurposeBase + attempt * 2));
                int z = RandomStream.RangeSeeded(0, map.Size.z, SeedFor(map, tick, cellPurposeBase + attempt * 2 + 1));
                var cell = new IntVec3(x, 0, z);
                if (IsTree(def) ? !TreeTuning.CanGrowTreeAt(map, cell) : !CanRegrowAt(map, cell)) continue;
                // RimWorld's CheckSpawnWildPlantAt refuses a snowed-in cell for every wild plant, trees included.
                if (!PlantUtility.SnowAllowsPlanting(cell, map)) continue;
                if (SaturatedAt(map, cell, def, desired)) continue;

                // A tree's species is the biome's, by bank and stand (TreeSpecies): a felled birch grove comes back birch.
                ThingDef kind = IsTree(def)
                    ? TreeSpecies.PickWild(map, biome, cell, RandomStream.ValueSeeded(SeedFor(map, tick, TreeSpeciesPurpose)))
                    : def;
                Thing plant = ThingMaker.MakeThing(kind);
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
