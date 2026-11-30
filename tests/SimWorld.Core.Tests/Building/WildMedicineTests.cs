using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.MapGen;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Wild comfrey (<see cref="WildMedicineDefOf.Plant_HealrootWild"/>): medicine anyone can gather, at a share of
    /// the land's food plants (<see cref="WildMedicineTuning"/>). Measured: a band with no grower at Plants 8 used
    /// its starting medicine by day ten and never had another dose, and most of its later raid deaths were
    /// infections in wounds tended without it. Trends and bands, never counts: the share is this port's own.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WildMedicineTests : ContentTestBase
    {
        public WildMedicineTests(CoreContentFixture content) : base(content)
        {
        }

        private const int Size = 150;

        private static global::SimWorld.World.World NewWorld(string seed)
        {
            var world = new global::SimWorld.World.World(
                new WorldInfo { name = "Test", seedString = seed, seed = 11, subdivisionLevel = 2 },
                WorldGrid.Generate(2));
            Find.World = world;
            return world;
        }

        private static (CoreMap Map, Tile Tile) MapOn(global::SimWorld.World.World world, string biome, string seed, int tileId = 5)
        {
            Tile tile = world.grid.Tiles[tileId];
            tile.biome = DefDatabase<BiomeDef>.GetNamed(biome);
            tile.hilliness = Hilliness.Flat;
            tile.elevation = 100f;
            tile.rainfall = 1200f;
            tile.deposits.Add(new TileDeposit(DepositDefOf.Timber, 0.4f));
            CoreMap map = MapGenerator.GenerateMap(tile, tileId, seed, new global::SimWorld.Map.IntVec2(Size, Size));
            return (map, tile);
        }

        private static List<Plant> Comfrey(CoreMap map) =>
            map.listerThings.ThingsOfDef(WildMedicineDefOf.Plant_HealrootWild).OfType<Plant>().ToList();

        private static int MedicineOnMap(CoreMap map) =>
            map.listerThings.AllThings.Where(t => t.def.IsMedicine).Sum(t => t.stackCount);

        [Fact]
        public void A_forest_grows_wild_comfrey_that_anyone_can_gather_into_medicine()
        {
            (CoreMap map, Tile _) = MapOn(NewWorld("wildmed-gather"), "TemperateForest", "wildmed-gather");
            List<Plant> comfrey = Comfrey(map);
            Assert.NotEmpty(comfrey);
            // Few: a handful of doses, not a pharmacy.
            Assert.True(comfrey.Count < map.listerThings.ThingsOfDef(WildFoodDefOf.Plant_Berry).Count / 5,
                comfrey.Count + " comfrey against " + map.listerThings.ThingsOfDef(WildFoodDefOf.Plant_Berry).Count + " berry bushes");

            Plant plant = comfrey[0];
            plant.Growth = 1f;
            Pawn forager = NewHuman("Forager");
            forager.skills!.GetSkill(SimWorld.Work.SkillDefOf.Plants)!.Level = 0;
            GenSpawn.Spawn(forager, plant.Position, map);
            Assert.True(new WorkGiver_ForageWild().HasJobOnThing(forager, plant), "an unskilled forager would not gather it");

            int before = MedicineOnMap(map);
            plant.Harvest(forager);
            Assert.True(MedicineOnMap(map) > before, "gathering it gave no medicine");
        }

        [Fact]
        public void A_richer_land_grows_more_and_an_ice_sheet_none()
        {
            global::SimWorld.World.World world = NewWorld("wildmed-trend");
            (CoreMap forest, Tile _) = MapOn(world, "TemperateForest", "wildmed-trend", tileId: 5);
            (CoreMap desert, Tile _) = MapOn(world, "Desert", "wildmed-trend", tileId: 9);
            (CoreMap ice, Tile _) = MapOn(world, "IceSheet", "wildmed-trend", tileId: 12);

            Assert.True(Comfrey(forest).Count > Comfrey(desert).Count, "a forest grew no more comfrey than a desert");
            Assert.Empty(Comfrey(ice));
        }

        [Fact]
        public void Gathered_ground_grows_it_back_and_no_further()
        {
            (CoreMap map, Tile tile) = MapOn(NewWorld("wildmed-regrow"), "TemperateForest", "wildmed-regrow");
            foreach (Plant p in Comfrey(map)) p.Destroy();
            Assert.Empty(Comfrey(map));

            int desired = WildPlantSpawner.DesiredWildMedicinePlantCount(map, tile);
            Assert.True(desired > 0);
            int ticks = (int)(tile.biome!.wildPlantRegrowDays * GenDate.TicksPerDay / 2);
            for (int i = 0; i < ticks; i++)
            {
                Find.TickManager.DoSingleTick();
                WildPlantSpawner.WildPlantSpawnerTick(map);
            }

            Assert.NotEmpty(Comfrey(map));
            Assert.True(Comfrey(map).Count <= desired, "regrowth ran past what the land supports");
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
            }
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_wild_comfrey_and_its_growth()
        {
            (CoreMap map, Tile _) = MapOn(NewWorld("wildmed-scribe"), "TemperateForest", "wildmed-scribe");
            Plant plant = Comfrey(map)[0];
            plant.Growth = 0.4f;
            global::SimWorld.Map.IntVec3 at = plant.Position;
            int count = Comfrey(map).Count;

            string xml = Scribe.SaveToString(new SaveRoot { map = map }, "root");
            SaveRoot back = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            List<Plant> loaded = Comfrey(back.map!);
            Assert.Equal(count, loaded.Count);
            Assert.Equal(0.4f, loaded.Single(p => p.Position == at).Growth, 3);
        }
    }
}
