using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog 120: two scans a late town paid for over and over, made cheaper without changing what they answer. Each
    /// test puts the new code beside the code it replaced, written out here as it stood, and asks both the same
    /// questions on a map built to have every case in it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ScanCostTests : ContentTestBase
    {
        public ScanCostTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        // ----------------------------------------------------------------------------------------------------------
        // The shells giver's walk: kept cells per house, same things in the same order.
        // ----------------------------------------------------------------------------------------------------------

        /// <summary>The walk as it stood before backlog 120: every part of every house, beds skipped.</summary>
        private static List<Thing> OldShellWalk(CoreMap map)
        {
            var found = new List<Thing>();
            foreach (Dwelling d in DwellingUtility.DwellingsOn(map))
            {
                foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 _) in d.Parts)
                {
                    if (kind == DwellingPartKind.Bed) continue;
                    foreach (Thing t in map.thingGrid.ThingsListAt(cell))
                    {
                        if (t is Blueprint || t is Frame) found.Add(t);
                    }
                }
            }
            return found;
        }

        private static WorkGiver_ConstructDeliverResourcesToShells ShellGiver() =>
            (WorkGiver_ConstructDeliverResourcesToShells)DefDatabase<WorkGiverDef>.GetNamed("ConstructDeliverResourcesToShells").Worker;

        private static Blueprint Plan(CoreMap map, ThingDef def, IntVec3 cell, Rot4 rot)
        {
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(def)!);
            if (def.MadeFromStuff) bp.stuffToUse = Def("WoodLog");
            GenSpawn.Spawn(bp, cell, map, rot);
            return bp;
        }

        /// <summary>Three houses: one going up (wall blueprints, a door frame, some walls built, blueprints on its beds), one
        /// turned the other way with a single lost wall, and a third planned on the first one's plot, as a house renewed in place is. A
        /// storage hut's blueprint stands outside them all, and a builder stands on a planned wall.</summary>
        private (CoreMap Map, Pawn Builder, List<Dwelling> Houses) Town()
        {
            var map = new CoreMap(60, 40, TerrainDefOf.Soil);
            DwellingDef neo = ShelterKit.Rung("House_Neo");
            DwellingDef meso = ShelterKit.Rung("House_Meso");
            SettlementCompound compound = ShelterKit.Compound(map);

            var rising = new Dwelling(neo, new CellRect(10, 10, neo.Size.x, neo.Size.z), Rot4.North);
            var shaken = new Dwelling(meso, new CellRect(30, 10, meso.Size.x, meso.Size.z), Rot4.South);
            var renewal = new Dwelling(neo, new CellRect(10, 10, neo.Size.x, neo.Size.z), Rot4.North);
            compound.dwellings.Add(rising);
            compound.dwellings.Add(shaken);
            compound.dwellings.Add(renewal);

            int n = 0;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in rising.Parts)
            {
                n++;
                if (kind == DwellingPartKind.Bed)
                {
                    Plan(map, ConstructionThingDefOf.Bed, cell, rot);
                    continue;
                }
                ThingDef part = kind == DwellingPartKind.Door ? CompoundThingDefOf.Door : ShelterThingDefOf.WallEarth;
                if (kind == DwellingPartKind.Wall && n % 3 == 0)
                {
                    GenSpawn.Spawn(ThingMaker.MakeThing(part), cell, map, rot);
                    continue;
                }
                Blueprint bp = Plan(map, part, cell, rot);
                if (kind == DwellingPartKind.Door) bp.ReplaceWithFrame();
            }

            bool lost = false;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in shaken.Parts)
            {
                if (kind != DwellingPartKind.Wall) continue;
                if (!lost)
                {
                    Plan(map, ShelterThingDefOf.WallEarth, cell, rot);
                    lost = true;
                    continue;
                }
                GenSpawn.Spawn(ThingMaker.MakeThing(ShelterThingDefOf.WallEarth), cell, map, rot);
            }

            Plan(map, ConstructionThingDefOf.StorageHut, new IntVec3(50, 0, 30), Rot4.North);

            Pawn builder = NewHuman("Builder");
            IntVec3 onWall = rising.Parts.First(p => p.Kind == DwellingPartKind.Wall
                && map.thingGrid.ThingsListAt(p.Cell).Any(t => t is Blueprint)).Cell;
            GenSpawn.Spawn(builder, onWall, map);
            return (map, builder, new List<Dwelling> { rising, shaken, renewal });
        }

        [Fact]
        public void The_shells_giver_offers_the_same_sites_in_the_same_order_as_the_parts_walk()
        {
            (CoreMap map, Pawn builder, List<Dwelling> _) = Town();

            List<Thing> old = OldShellWalk(map);
            List<Thing> now = ShellGiver().PotentialWorkThingsGlobal(builder).ToList();

            // The scene has what it is for: blueprints and a frame on house walls and doors, a site under two houses
            // at once, and sites the walk must leave out (beds, the hut).
            Assert.Contains(now, t => t is Frame);
            Assert.True(now.Count > now.Distinct().Count(), "a site under two houses is offered once for each, as before");
            Assert.DoesNotContain(now, t => t is Blueprint b && b.def.entityToBuild == ConstructionThingDefOf.Bed);
            Assert.DoesNotContain(now, t => t is Blueprint b && b.def.entityToBuild == ConstructionThingDefOf.StorageHut);
            Assert.Equal(old, now);
        }

        [Fact]
        public void A_house_moved_or_turned_is_walked_where_it_now_stands()
        {
            (CoreMap map, Pawn builder, List<Dwelling> houses) = Town();
            WorkGiver_ConstructDeliverResourcesToShells giver = ShellGiver();
            Assert.Equal(OldShellWalk(map), giver.PotentialWorkThingsGlobal(builder).ToList());

            // Nothing in the game moves a planned house today; the kept cells must still follow it if anything does.
            Dwelling renewal = houses[2];
            renewal.rot = Rot4.South;
            Assert.Equal(OldShellWalk(map), giver.PotentialWorkThingsGlobal(builder).ToList());
            renewal.footprint = new CellRect(29, 9, renewal.footprint.Width, renewal.footprint.Height);
            Assert.Equal(OldShellWalk(map), giver.PotentialWorkThingsGlobal(builder).ToList());
            renewal.def = ShelterKit.Rung("House_Neo");
            renewal.footprint = new CellRect(29, 9, renewal.def.Size.x, renewal.def.Size.z);
            Assert.Equal(OldShellWalk(map), giver.PotentialWorkThingsGlobal(builder).ToList());

            // And a house whose beds change keeps the same walls and door.
            houses[0].bedsRequired = 1;
            Assert.Equal(OldShellWalk(map), giver.PotentialWorkThingsGlobal(builder).ToList());
        }

        // ----------------------------------------------------------------------------------------------------------
        // Whether a cell may join a field: the ground asked first, same answer.
        // ----------------------------------------------------------------------------------------------------------

        /// <summary><see cref="FarmingInitiative.CanSowIn"/> as it stood before backlog 120.</summary>
        private static bool OldCanSowIn(CoreMap map, IntVec3 cell, ThingDef crop)
        {
            if (crop?.plant == null) return false;
            if (!GenGrid.InBounds(cell, map) || !GenGrid.Standable(cell, map)) return false;
            if (map.zoneManager.ZoneAt(cell) != null) return false;
            if (map.roofGrid.Roofed(cell)) return false;
            if (map.edificeGrid[cell] != null) return false;
            TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
            if (terrain.IsWater) return false;
            return terrain.fertility >= crop.plant.sowMinFertility;
        }

        /// <summary>A 24x24 map with every reason a cell can be refused, some of them stacked on one cell: water, poor
        /// and rich ground, a roof, a field already there, a wall, a planned wall, a person standing, an item, a sapling.</summary>
        private CoreMap Farmland()
        {
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            TerrainDef rich = DefDatabase<TerrainDef>.GetNamed("SoilRich");
            for (int x = 0; x < 24; x++)
            {
                for (int z = 0; z < 24; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (x < 3) map.terrainGrid.SetTerrain(c, TerrainDefOf.WaterShallow);
                    else if (x < 6) map.terrainGrid.SetTerrain(c, TerrainDefOf.Sand);
                    else if (x < 9) map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
                    else if (x >= 20) map.terrainGrid.SetTerrain(c, rich);
                }
            }
            // Every refusal laid across every kind of ground, along its own row.
            for (int x = 0; x < 24; x += 2)
            {
                map.roofGrid.SetRoof(new IntVec3(x, 0, 2), RoofDefOf.RoofConstructed);
                GenSpawn.Spawn(ThingMaker.MakeThing(ShelterThingDefOf.WallEarth), new IntVec3(x, 0, 6), map);
                Plan(map, ShelterThingDefOf.WallEarth, new IntVec3(x, 0, 8), Rot4.North);
                Thing log = ThingMaker.MakeThing(Def("WoodLog"));
                GenSpawn.Spawn(log, new IntVec3(x, 0, 10), map);
            }
            var field = new Zone_Growing { label = FarmingInitiative.FieldLabel };
            map.zoneManager.RegisterZone(field);
            for (int x = 0; x < 24; x++) map.zoneManager.AddCell(field, new IntVec3(x, 0, 4));
            map.roofGrid.SetRoof(new IntVec3(12, 0, 4), RoofDefOf.RoofConstructed);
            for (int x = 1; x < 24; x += 4) GenSpawn.Spawn(NewHuman("Farmer" + x), new IntVec3(x, 0, 12), map);
            return map;
        }

        [Fact]
        public void Whether_a_cell_may_be_sown_is_the_answer_the_old_order_gave_on_every_cell()
        {
            CoreMap map = Farmland();
            string[] crops = { "Plant_Rice", "Plant_TreePoplar", "Plant_Cotton", "Plant_Healroot", "WoodLog" };
            foreach (string name in crops)
            {
                ThingDef crop = Def(name);
                int yes = 0, no = 0;
                for (int x = -2; x < 26; x++)
                {
                    for (int z = -2; z < 26; z++)
                    {
                        var c = new IntVec3(x, 0, z);
                        bool old = OldCanSowIn(map, c, crop);
                        Assert.True(old == FarmingInitiative.CanSowIn(map, c, crop), name + " at " + c);
                        if (old) yes++;
                        else no++;
                    }
                }
                // Each crop that grows anywhere has both answers on this map, so the comparison means something.
                if (crop.plant != null) Assert.True(yes > 0 && no > 0, name + ": " + yes + " yes, " + no + " no");
            }
        }

        // ----------------------------------------------------------------------------------------------------------
        // Ground kept until the terrain changes: the fields' walk of the map, and the wild's count of tree ground.
        // ----------------------------------------------------------------------------------------------------------

        /// <summary>The kept list holds exactly the cells whose ground alone would take the crop, so every cell the old
        /// whole-map walk could have found is on it and nothing it walks is new.</summary>
        private static void AssertSowableGroundIsTheGround(CoreMap map, ThingDef crop)
        {
            var kept = new HashSet<int>(FarmingInitiative.SowableGround(map, crop));
            for (int i = 0; i < map.cellIndices.NumGridCells; i++)
            {
                IntVec3 c = map.cellIndices.IndexToCell(i);
                TerrainDef ground = map.terrainGrid.TerrainAt(c);
                Assert.Equal(!ground.IsWater && ground.fertility >= crop.plant!.sowMinFertility, kept.Contains(i));
                if (FarmingInitiative.CanSowIn(map, c, crop)) Assert.Contains(i, kept);
            }
        }

        [Fact]
        public void The_sowable_ground_is_every_cell_a_crop_could_take_and_follows_the_terrain()
        {
            CoreMap map = Farmland();
            ThingDef rice = Def("Plant_Rice");
            ThingDef poplar = Def("Plant_TreePoplar");
            AssertSowableGroundIsTheGround(map, rice);
            AssertSowableGroundIsTheGround(map, poplar);

            // Sand made rich, soil flooded, and a floor's under layer lifted: the next reading follows each of them.
            var sand = new IntVec3(4, 0, 15);
            var soil = new IntVec3(14, 0, 15);
            Assert.DoesNotContain(map.cellIndices.CellToIndex(sand), FarmingInitiative.SowableGround(map, poplar));
            map.terrainGrid.SetTerrain(sand, DefDatabase<TerrainDef>.GetNamed("SoilRich"));
            map.terrainGrid.SetTerrain(soil, TerrainDefOf.WaterShallow);
            AssertSowableGroundIsTheGround(map, rice);
            AssertSowableGroundIsTheGround(map, poplar);
            Assert.Contains(map.cellIndices.CellToIndex(sand), FarmingInitiative.SowableGround(map, poplar));
            map.terrainGrid.RemoveTopLayer(soil);
            AssertSowableGroundIsTheGround(map, rice);
        }

        /// <summary>TreesRegrownPerDayNear's two counts as the old walk of every cell made them.</summary>
        private static (int MapGround, int Ground) OldTreeGround(CoreMap map, int component)
        {
            int ground = 0, mapGround = 0;
            foreach (IntVec3 c in map.AllCells)
            {
                if (!global::SimWorld.MapGen.TreeTuning.CanGrowTreeAt(map, c)) continue;
                mapGround++;
                if (map.reachability.ComponentAt(c) == component) ground++;
            }
            return (mapGround, ground);
        }

        private static (int MapGround, int Ground) NewTreeGround(CoreMap map, int component)
        {
            int ground = 0, mapGround = 0;
            foreach (int i in WildPlantSpawner.TreeGround(map))
            {
                IntVec3 c = map.cellIndices.IndexToCell(i);
                if (!global::SimWorld.MapGen.TreeTuning.IsOpenForTreeAt(map, c)) continue;
                mapGround++;
                if (map.reachability.ComponentAt(c) == component) ground++;
            }
            return (mapGround, ground);
        }

        [Fact]
        public void The_wild_counts_the_same_tree_ground_and_follows_the_terrain()
        {
            CoreMap map = Farmland();
            // A wall across the rich strip cuts part of it off, so the reachable count differs from the map's.
            for (int z = 0; z < 24; z++) GenSpawn.Spawn(ThingMaker.MakeThing(ShelterThingDefOf.WallEarth), new IntVec3(19, 0, z), map);
            int component = map.reachability.ComponentAt(new IntVec3(12, 0, 20));

            (int MapGround, int Ground) old = OldTreeGround(map, component);
            Assert.True(old.MapGround > old.Ground && old.Ground > 0, "the scene has tree ground on both sides of the wall");
            Assert.Equal(old, NewTreeGround(map, component));

            // Ground that changes under the kept list, and things that come and go on it.
            map.terrainGrid.SetTerrain(new IntVec3(7, 0, 20), DefDatabase<TerrainDef>.GetNamed("SoilRich"));
            map.terrainGrid.SetTerrain(new IntVec3(14, 0, 20), TerrainDefOf.Sand);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("WoodLog")), new IntVec3(15, 0, 21), map);
            map.roofGrid.SetRoof(new IntVec3(16, 0, 21), RoofDefOf.RoofConstructed);
            Assert.Equal(OldTreeGround(map, component), NewTreeGround(map, component));
        }
    }
}
