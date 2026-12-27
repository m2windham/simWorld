using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Map
{
    /// <summary>
    /// One local play area (RimWorld: <c>Verse.Map</c>): a grid of terrain and roof plus every Thing spawned
    /// on it. Local map generation (later systems) builds the terrain/roof layout; this module is the grid
    /// machinery and Thing bookkeeping everything else spawns onto.
    /// </summary>
    public sealed class Map : IExposable
    {
        private static int nextMapId;

        public int uniqueID = -1;

        /// <summary>Index of the world tile this local map sits on; -1 until the world module assigns one.</summary>
        public int tile = -1;

        public IntVec3 Size { get; private set; }

        public CellIndices cellIndices = null!;
        public TerrainGrid terrainGrid = null!;
        public RoofGrid roofGrid = null!;
        public ThingGrid thingGrid = null!;
        public EdificeGrid edificeGrid = null!;
        public PathGrid pathGrid = null!;

        /// <summary>How deep the snow lies on each cell (RimWorld: <c>Map.snowGrid</c>; see
        /// <see cref="Weather.SnowGrid"/>). Built with the other grids and before <see cref="pathGrid"/>, which
        /// reads it.</summary>
        public Weather.SnowGrid snowGrid = null!;

        /// <summary>Snow falling and melting a few cells a tick (RimWorld: <c>Map.steadyEnvironmentEffects</c>;
        /// see <see cref="Weather.SteadyEnvironmentEffects"/>). Ticked from <see cref="MapTick"/>.</summary>
        public Weather.SteadyEnvironmentEffects steadyEnvironmentEffects = null!;
        public ListerThings listerThings = null!;
        public MapPawns mapPawns = null!;

        /// <summary>What has changed on this map since a host last drew it (<c>Map/View</c>, spec §12a's
        /// missing half — see <see cref="View.MapViewTracker"/>). Transient by design: never saved, rebuilt
        /// with the grids, and a fresh one after a load is what tells a host to re-pull everything.</summary>
        [Unsaved] public View.MapViewTracker mapView = null!;

        /// <summary>Who has claimed what, so two pawns never act on the same target (system 9 / AI).</summary>
        public ReservationManager reservationManager = null!;

        /// <summary>Reachability queries for this map (system 9 / AI); answers via BFS over <see cref="regionGrid"/>.</summary>
        public Reachability reachability = null!;

        /// <summary>The region/region-link graph over this map's passability (RimWorld: <c>Verse.Map.regionGrid</c>);
        /// <see cref="regionAndRoomUpdater"/> keeps it up to date, <see cref="reachability"/> is its consumer.</summary>
        public RegionGrid regionGrid = null!;

        /// <summary>Dirty-cell tracking and incremental rebuilds for <see cref="regionGrid"/> (RimWorld:
        /// <c>Verse.Map.regionAndRoomUpdater</c>) — see that class's own remarks for why its "Room" half is
        /// not built here.</summary>
        public RegionAndRoomUpdater regionAndRoomUpdater = null!;

        /// <summary>This map's A* search (system 9 / AI); one instance, its working arrays reused across searches.</summary>
        public PathFinder pathFinder = null!;

        /// <summary>Every power net on this map, maintained incrementally as transmitters/traders spawn and
        /// despawn (system 16: Building) — see its own remarks for why that beats a full rebuild.</summary>
        public Building.PowerNetManager powerNetManager = null!;

        /// <summary>Rooms and room groups, flood-filled lazily off the edifice grid, and their temperatures
        /// (system 16: Building).</summary>
        public Building.RoomTracker roomTracker = null!;

        /// <summary>Marks the build-roof area over a room its builders just closed in (RimWorld:
        /// <c>Map.autoBuildRoofAreaSetter</c>; see <see cref="Building.AutoBuildRoofAreaSetter"/>). Fed by
        /// <see cref="roomTracker"/>; holds nothing between ticks, so nothing to save.</summary>
        public Building.AutoBuildRoofAreaSetter autoBuildRoofAreaSetter = null!;

        /// <summary>Every player-designated Zone on this map, one zone per cell (system 16: Building — zones).</summary>
        public Building.ZoneManager zoneManager = null!;

        /// <summary>Every Area on this map — today, only the home area (system 16: Building — zones).</summary>
        public Building.AreaManager areaManager = null!;

        /// <summary>Every designation on this map (RimWorld: <c>Map.designationManager</c>); saved by <see cref="ExposeData"/>.</summary>
        public Designations.DesignationManager designationManager = null!;

        /// <summary>The layout this map's settlement is building itself into, or null while it has none
        /// (system 16: Building — see <see cref="Building.SettlementCompound"/>). Planned and read by
        /// <see cref="Building.SettlementConstructionInitiative"/>; saved by <see cref="ExposeData"/>.</summary>
        public Building.SettlementCompound? settlementCompound;

        /// <summary>
        /// The settlement's own standing rule for how aggressively to tend its people (RimWorld:
        /// <c>Pawn_PlayerSettings.medCare</c>, one dropdown per colonist; this port has one settlement-wide
        /// value instead of a per-pawn one — see <see cref="Health.MedicalCareCategory"/>'s own doc for why).
        /// <see cref="AI.WorkGiver_Tend"/> and <see cref="Health.MedicineUtility.FindBestMedicine"/> both read
        /// it fresh every time, so <c>Map.View.MapCommands.SetMedicalCare</c> changes what the very next tend
        /// decision does with no other wiring needed. Defaults to RimWorld's own default for a colonist
        /// (<c>PlaySettings.defaultCareForColonyHumanlike</c>).
        /// </summary>
        public Health.MedicalCareCategory medicalCare = Health.MedicalCareCategory.Best;

        /// <summary>The weather over this map, its transition to the next, and everything weather does here
        /// (system: weather — <see cref="SimWorld.Weather.WeatherManager"/>). Constructed with this map's
        /// other managers, ticked from <see cref="MapTick"/>, saved by <see cref="ExposeData"/>.</summary>
        public Weather.WeatherManager weatherManager = null!;

        /// <summary>Conditions local to this map, and the way this map reaches the civilization-scale ones
        /// (system: conditions — <see cref="SimWorld.Conditions.GameConditionManager"/>, whose
        /// <c>Parent</c> is the world's). Ticked from <see cref="MapTick"/> ahead of
        /// <see cref="weatherManager"/>, so a condition that ends this tick is already gone before the
        /// outdoor temperature is recomputed from it.</summary>
        public Conditions.GameConditionManager gameConditionManager = null!;

        /// <summary>Every lord on this map — a raid, today (RimWorld: <c>Map.lordManager</c>; see
        /// <see cref="AI.Group.Lord"/>). Ticked from <see cref="MapTick"/>, saved by <see cref="ExposeData"/>.</summary>
        public AI.Group.LordManager lordManager = null!;

        /// <summary>Outdoor temperature every unroofed/unenclosed cell tracks directly, and every enclosed
        /// room equalises toward (system 16: Building). Still a plain settable value — but on a map that
        /// knows its world tile, <see cref="weatherManager"/> now sets it every tick from that tile's annual
        /// mean, the season, the hour and whatever weather is overhead (<c>Weather.GenTemperature</c>). A map
        /// with no world tile (most tests) keeps whatever its owner set, exactly as before.</summary>
        public float outdoorTemperature = 21f;

        /// <summary>Things read from a save but not yet re-spawned; consumed by <see cref="FinalizeLoading"/>.</summary>
        private List<Thing>? loadedThings;

        /// <summary>For Scribe: fields are populated by <see cref="ExposeData"/> before anything else touches this map.</summary>
        private Map()
        {
        }

        public Map(int sizeX, int sizeZ, TerrainDef fill)
        {
            if (fill == null) throw new ArgumentNullException(nameof(fill));
            uniqueID = AllocateMapId();
            InitializeGridsExceptPath(sizeX, sizeZ, fill);
            pathGrid = new PathGrid(this);
            InitializeAIManagers();
        }

        public static int AllocateMapId() => nextMapId++;

        /// <summary>
        /// Restarts map ids from zero, the way <see cref="Pawns.Pawn.ResetThingIdCounter"/> restarts thing
        /// ids. A new game or a load hands over to a fresh world and must not inherit a counter from the one
        /// before it; a test must not inherit one from the test before it either.
        ///
        /// <para/><b>This is not cosmetic.</b> <c>Building.WildPlantSpawner</c> seeds every roll it makes
        /// from <see cref="uniqueID"/> — deliberately, so regrowth draws nothing from the ambient stream —
        /// which means the id a map is handed <i>is</i> its weather of random outcomes. With the counter
        /// running for the life of the process, a map's id depended on how many maps every earlier test in
        /// the run happened to build, so <c>WildPlantRegrowthTests.A_cleared_map_grows_its_undergrowth_back</c>
        /// passed alone and failed in the suite the moment another test class started making maps — which is
        /// exactly what happened when the recreation tests landed. Determinism is a feature (CLAUDE.md), and
        /// a process-global counter that no reset ever touches is the opposite of one.
        /// </summary>
        public static void ResetMapIdCounter() => nextMapId = 0;

        /// <summary>The id the next map made will get, and a way to put it back: saved with the game
        /// (<c>Sim.Game</c>'s run state), because the id seeds a new map's wild regrowth (see
        /// <see cref="ResetMapIdCounter"/>) and a loaded game must make the same map the saved one would have.</summary>
        public static int NextMapId
        {
            get => nextMapId;
            set => nextMapId = value;
        }

        public int Area => Size.x * Size.z;

        public IEnumerable<IntVec3> AllCells
        {
            get
            {
                for (int z = 0; z < Size.z; z++)
                {
                    for (int x = 0; x < Size.x; x++)
                    {
                        yield return new IntVec3(x, 0, z);
                    }
                }
            }
        }

        /// <summary>
        /// This map's own per-tick systems (weather, power, rooms) — every spawned Thing itself still ticks
        /// through <see cref="Find.TickManager"/>'s own tick lists, not this. A running game reaches this
        /// automatically: <c>Sim.Game.WireTickHooks</c> registers <c>TickMaps</c> as one of
        /// <see cref="Sim.TickManager.PostTickers"/>, which calls this once per live map, exactly as that
        /// list's own doc comment describes ("map post-tick"). Tests call it directly. (This comment used to
        /// say nothing called it automatically; that stopped being true when <c>Sim.Game</c> landed, and
        /// weather depends on it being true — see <see cref="weatherManager"/>.)
        /// </summary>
        public void MapTick()
        {
            long p;
            // RimWorld runs this first in Map.MapPreTick. Its queue is filled and emptied inside the room
            // tracker's own rebuild below, so this finds it empty; kept for RimWorld's shape.
            autoBuildRoofAreaSetter.AutoBuildRoofAreaSetterTick_First();

            // Before the weather, which reads gameConditionManager.AggregateTemperatureOffset() as part of
            // the offset it hands GenTemperature: a heat wave that ends on this tick must already be gone
            // when that number is taken, not one tick later.
            p = Sim.TickProfiler.Begin();
            gameConditionManager.GameConditionManagerTick();
            Sim.TickProfiler.End("map/gameConditionManager", p);

            // Then, so the rooms equalise toward the outdoor temperature this tick's weather just set
            // rather than the previous tick's (RimWorld ticks its own weatherManager ahead of the map's
            // temperature work for the same reason).
            p = Sim.TickProfiler.Begin();
            weatherManager.WeatherManagerTick();
            Sim.TickProfiler.End("map/weatherManager", p);
            p = Sim.TickProfiler.Begin();
            powerNetManager.PowerNetManagerTick();
            Sim.TickProfiler.End("map/powerNetManager", p);
            p = Sim.TickProfiler.Begin();
            roomTracker.RoomTrackerTick();
            Sim.TickProfiler.End("map/roomTracker", p);

            // After the rooms, so a cell's room (and so whether it melts at the outdoor or the indoor
            // temperature) is this tick's; after the weather, so the snow rate is this tick's.
            p = Sim.TickProfiler.Begin();
            steadyEnvironmentEffects.SteadyEnvironmentEffectsTick();
            Sim.TickProfiler.End("map/steadyEnvironmentEffects", p);

            // Undergrowth grows back toward what this map's biome supports, at the pace that biome sets
            // (Building.WildPlantSpawner). Stateless and seeded from this map's own id and the tick, so it
            // needs nothing here to own or save, and draws nothing from the ambient Rand stream. A map with
            // no world tile — which is most test maps — is left exactly as its owner built it.
            p = Sim.TickProfiler.Begin();
            Building.WildPlantSpawner.WildPlantSpawnerTick(this);
            Sim.TickProfiler.End("map/WildPlantSpawner", p);

            // And the wildlife comes back the same way the undergrowth does, toward what this map's biome
            // supports (Pawns.WildAnimalSpawner) — without which a map's animals are a one-off scatter that
            // hunters clear in a week and hunting is dormant again for ever. Stateless and seeded from this
            // map's own id and the tick, so it needs nothing here to own or save and draws nothing from the
            // ambient Rand stream; self-gated on the rare bucket, so the population walk it makes is paid
            // once every 250 ticks rather than every one. A map with no world tile is left alone.
            p = Sim.TickProfiler.Begin();
            Pawns.WildAnimalSpawner.WildAnimalSpawnerTick(this);
            Sim.TickProfiler.End("map/WildAnimalSpawner", p);

            // The settlement's own food economy, both halves self-gated on the rare bucket exactly like the
            // initiatives Sim.Game.WireTickHooks drives: the field it clears and sows (Building.FarmingInitiative,
            // which is what finally gives WorkGiver_GrowerSow a Zone_Growing to find) and the kitchen it raises
            // over its larder (Crafting.CookingInitiative, the bill nobody was queueing). Driven from here
            // rather than from that list because both act on a map and nothing else: they need no Game, they
            // are a no-op on a map no settlement owns, and this is the tick every map already gets.
            p = Sim.TickProfiler.Begin();
            Building.FarmingInitiative.TickMap(this);
            Sim.TickProfiler.End("map/FarmingInitiative", p);
            p = Sim.TickProfiler.Begin();
            Crafting.CookingInitiative.TickMap(this);
            Sim.TickProfiler.End("map/CookingInitiative", p);
            // Shirts and knives for the citizens who lack them, at whatever bench stands (same cadence).
            p = Sim.TickProfiler.Begin();
            Crafting.OutfittingInitiative.TickMap(this);
            Sim.TickProfiler.End("map/OutfittingInitiative", p);
            // The metal those weapon bills want, smelted back to the ore (crafting.materialladder; same cadence,
            // after the bills it reads and before the mining that digs its ore).
            p = Sim.TickProfiler.Begin();
            Crafting.SmeltingInitiative.TickMap(this);
            Sim.TickProfiler.End("map/SmeltingInitiative", p);
            // Captured arms and armour the town can spare, melted down for the metal it wants (crafting.materialladder).
            p = Sim.TickProfiler.Begin();
            Crafting.SalvageInitiative.TickMap(this);
            Sim.TickProfiler.End("map/SalvageInitiative", p);
            // The rock it wants dug: Mine designations by need (AI.MiningInitiative, same cadence).
            p = Sim.TickProfiler.Begin();
            AI.MiningInitiative.TickMap(this);
            Sim.TickProfiler.End("map/MiningInitiative", p);
            // New seams in the hills for a town that knows a metal and has run out of its ore (AI.ProspectingInitiative).
            p = Sim.TickProfiler.Begin();
            AI.ProspectingInitiative.TickMap(this);
            Sim.TickProfiler.End("map/ProspectingInitiative", p);

            // And where no seam can be found, a caravan buys the ore from a neighbour with some.
            p = Sim.TickProfiler.Begin();
            Economy.MetalImport.TickMap(this);
            Sim.TickProfiler.End("map/MetalImport", p);
            // Or a caravan at the gate sells it (backlog 41).
            p = Sim.TickProfiler.Begin();
            Economy.CaravanOreTrade.TickMap(this);
            Sim.TickProfiler.End("map/CaravanOreTrade", p);

            // Raids: each lord notices who it has lost and whether that, or the clock, ends the assault.
            p = Sim.TickProfiler.Begin();
            lordManager.LordManagerTick();
            Sim.TickProfiler.End("map/lordManager", p);
        }

        private void InitializeGridsExceptPath(int sizeX, int sizeZ, TerrainDef fill)
        {
            Size = new IntVec3(sizeX, 1, sizeZ);
            cellIndices = new CellIndices(sizeX, sizeZ);

            // Before every grid that reports into it: TerrainGrid's fill and, on a load, SetTerrainDirect
            // both notify, and a null tracker there would be a NullReferenceException on the first line of
            // map construction rather than anywhere useful.
            mapView = new View.MapViewTracker(sizeX, sizeZ);

            terrainGrid = new TerrainGrid(this, fill);
            roofGrid = new RoofGrid(this);
            snowGrid = new Weather.SnowGrid(this);
            thingGrid = new ThingGrid(this);
            edificeGrid = new EdificeGrid(this);
            listerThings = new ListerThings();
            mapPawns = new MapPawns();
        }

        /// <summary>Constructed after <see cref="pathGrid"/> exists so <see cref="Reachability"/>/<see cref="PathFinder"/>
        /// can size their working arrays off the map's own cell count; <see cref="reservationManager"/> is
        /// fresh state that a load overwrites via <see cref="ExposeData"/> right after this runs.</summary>
        private void InitializeAIManagers()
        {
            reservationManager = new ReservationManager();
            regionGrid = new RegionGrid(this);
            regionAndRoomUpdater = new RegionAndRoomUpdater(this, regionGrid);
            reachability = new Reachability(this);
            pathFinder = new PathFinder(this);
            powerNetManager = new Building.PowerNetManager(this);
            roomTracker = new Building.RoomTracker(this);
            autoBuildRoofAreaSetter = new Building.AutoBuildRoofAreaSetter(this);
            zoneManager = new Building.ZoneManager(this);
            areaManager = new Building.AreaManager(this);
            designationManager = new Designations.DesignationManager();
            gameConditionManager = new Conditions.GameConditionManager(this);
            weatherManager = new Weather.WeatherManager(this);
            steadyEnvironmentEffects = new Weather.SteadyEnvironmentEffects(this);
            lordManager = new AI.Group.LordManager(this);
        }

        // ---- Scribe ----

        /// <summary>
        /// Map presence of things is saved as a flat list; each Thing's own <c>ExposeData</c> carries its
        /// position, so no separate per-cell thing grid needs saving. Terrain and roofs are run-length
        /// encoded ("defName*count" tokens in row-major cell order) since most of a map repeats long runs
        /// of the same terrain. Only the visible terrain layer is saved — the under-layer <see cref="TerrainGrid.RemoveTopLayer"/>
        /// can reveal is not yet persisted; nothing depends on that round-tripping yet.
        /// </summary>
        public void ExposeData()
        {
            Scribe_Values.Look(ref uniqueID, "uniqueID", -1);
            // RimWorld never hands a loaded map's id out again: Map.uniqueID comes from
            // UniqueIDsManager.GetNextMapID, and the manager is saved with the game, so a load resumes the
            // counter past every map in the save. This port keeps the counter here, beside the map, so a load
            // moves it past each map it reads — the same step Thing.ExposeData takes for thing ids. Left behind,
            // the next map made would take a loaded map's id, and with it that map's WildPlantSpawner and
            // WildAnimalSpawner seeds and its lords' graph seeds.
            if (Scribe.mode == LoadSaveMode.LoadingVars && uniqueID >= nextMapId) nextMapId = uniqueID + 1;
            Scribe_Values.Look(ref tile, "tile", -1);
            Scribe_Values.Look(ref outdoorTemperature, "outdoorTemperature", 21f);

            int sizeX = Size.x, sizeZ = Size.z;
            Scribe_Values.Look(ref sizeX, "sizeX");
            Scribe_Values.Look(ref sizeZ, "sizeZ");

            string terrainString = Scribe.mode == LoadSaveMode.Saving ? EncodeTerrain() : "";
            Scribe_Values.Look(ref terrainString, "terrain", "");
            string roofString = Scribe.mode == LoadSaveMode.Saving ? EncodeRoof() : "";
            Scribe_Values.Look(ref roofString, "roof", "");
            // Beside terrain and roof, and decoded with them below, because the path grid rebuilt right after
            // costs every cell's snow (Weather.SnowGrid.Encode for the format).
            string snowString = Scribe.mode == LoadSaveMode.Saving ? snowGrid.Encode() : "";
            Scribe_Values.Look(ref snowString, "snowDepth", "");

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // Rebuild every grid at the saved size before decoding into them. TerrainGrid needs some
                // non-null fill to start from; any loaded TerrainDef works since every cell is about to be
                // overwritten from the decoded string.
                TerrainDef placeholder = FirstLoadedTerrain();
                InitializeGridsExceptPath(sizeX, sizeZ, placeholder);
                DecodeTerrainInto(terrainString ?? "");
                DecodeRoofInto(roofString ?? "");
                snowGrid.Decode(snowString);
                pathGrid = new PathGrid(this);
                InitializeAIManagers();
            }

            List<Thing>? things = Scribe.mode == LoadSaveMode.Saving ? new List<Thing>(listerThings.AllThings) : loadedThings;
            Scribe_Collections.Look(ref things, "things", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                loadedThings = things;
            }

            ReservationManager? rm = reservationManager;
            Scribe_Deep.Look(ref rm, "reservationManager");
            reservationManager = rm ?? new ReservationManager();

            roomTracker.ExposeTemperatures();
            zoneManager.ExposeData();
            areaManager.ExposeData();
            designationManager.ExposeData();
            // A save written before compounds existed has no node and loads with none; the settlement
            // then plans one on its next pass, as a new one would.
            Scribe_Deep.Look(ref settlementCompound, "settlementCompound");
            gameConditionManager.ExposeData();
            weatherManager.ExposeData();
            steadyEnvironmentEffects.ExposeData();
            Scribe_Values.Look(ref medicalCare, "medicalCare", Health.MedicalCareCategory.Best);

            // After the things, so every member a lord points at is already in the document. A save written
            // before lords existed has no node and loads with none.
            AI.Group.LordManager? lm = lordManager;
            Scribe_Deep.Look(ref lm, "lordManager", this);
            lordManager = lm ?? new AI.Group.LordManager(this);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                FinalizeLoading();
            }
        }

        /// <summary>Re-spawns every loaded Thing at its saved position, without minting new ids.</summary>
        private void FinalizeLoading()
        {
            if (loadedThings == null) return;
            foreach (Thing thing in loadedThings)
            {
                thing.SpawnSetup(this, respawningAfterLoad: true);
            }
            loadedThings = null;
        }

        private static TerrainDef FirstLoadedTerrain()
        {
            foreach (TerrainDef t in Scribe.loader.Defs.For<TerrainDef>().AllDefs) return t;
            throw new InvalidOperationException("No TerrainDef is loaded; cannot rebuild a map's terrain grid.");
        }

        private string EncodeTerrain() =>
            EncodeRunLength(cellIndices.NumGridCells, i => terrainGrid.TerrainAt(cellIndices.IndexToCell(i)).defName);

        private string EncodeRoof() =>
            EncodeRunLength(cellIndices.NumGridCells, i =>
            {
                RoofDef? roof = roofGrid.RoofAt(cellIndices.IndexToCell(i));
                return roof == null ? "null" : roof.defName;
            });

        private static string EncodeRunLength(int n, Func<int, string> tokenAt)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (i < n)
            {
                string cur = tokenAt(i);
                int count = 1;
                while (i + count < n && tokenAt(i + count) == cur) count++;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(cur).Append('*').Append(count.ToString(CultureInfo.InvariantCulture));
                i += count;
            }
            return sb.ToString();
        }

        private void DecodeTerrainInto(string s)
        {
            int n = cellIndices.NumGridCells;
            int i = 0;
            TerrainDef? last = null;
            foreach ((string name, int count) in ParseRunLength(s))
            {
                TerrainDef? def = Scribe.loader.Defs.GetNamedSilentFail<TerrainDef>(name);
                if (def == null)
                {
                    Scribe.loader.Error("Map terrain: no TerrainDef named '" + name + "'.");
                    def = last;
                }
                if (def == null) continue;
                last = def;
                for (int k = 0; k < count && i < n; k++, i++)
                {
                    terrainGrid.SetTerrainDirect(cellIndices.IndexToCell(i), def);
                }
            }
        }

        private void DecodeRoofInto(string s)
        {
            int n = cellIndices.NumGridCells;
            int i = 0;
            foreach ((string name, int count) in ParseRunLength(s))
            {
                RoofDef? def = null;
                if (name != "null")
                {
                    def = Scribe.loader.Defs.GetNamedSilentFail<RoofDef>(name);
                    if (def == null) Scribe.loader.Error("Map roof: no RoofDef named '" + name + "'.");
                }
                for (int k = 0; k < count && i < n; k++, i++)
                {
                    roofGrid.SetRoof(cellIndices.IndexToCell(i), def);
                }
            }
        }

        private static IEnumerable<(string name, int count)> ParseRunLength(string s)
        {
            if (string.IsNullOrEmpty(s)) yield break;
            foreach (string token in s.Split(','))
            {
                int star = token.LastIndexOf('*');
                if (star < 0) continue;
                string name = token.Substring(0, star);
                if (!int.TryParse(token.Substring(star + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)) continue;
                yield return (name, count);
            }
        }

        public override string ToString() => "Map" + uniqueID + " (" + Size.x + "x" + Size.z + ")";
    }
}
