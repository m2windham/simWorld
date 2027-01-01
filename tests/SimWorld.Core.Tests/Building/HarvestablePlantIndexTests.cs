using System.Collections.Generic;
using System.Linq;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <see cref="HarvestablePlantIndex"/> keeps the map's harvestable plants split into those in a growing zone and
    /// those that are no tree and in no growing zone, so the harvest and forage scans stop walking every tree on the
    /// map. Both scans take the nearest plant they accept, the earliest-listed on a tie, so the split must give
    /// exactly the plants a filter of the live list gives, in the list's order. These tests hold it to that filter,
    /// written out here, after plants come and go and zone cells are added and taken away, when the list changes
    /// while a walk is still going, and after the map is saved and loaded.
    /// </summary>
    public class HarvestablePlantIndexTests : ContentTestBase
    {
        public HarvestablePlantIndexTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static readonly string[] PlantDefs = { "Plant_Rice", "Plant_TreePoplar", "Plant_Berry", "Plant_Potato" };

        /// <summary>The filter the scans ran over the live list before the index.</summary>
        private static List<Plant> Filtered(CoreMap map, bool wild)
        {
            var got = new List<Plant>();
            IReadOnlyList<Thing> list = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Plant plant)) continue;
                bool inField = map.zoneManager.ZoneAt(plant.Position) is Zone_Growing;
                if (wild ? !plant.def.plant!.IsTree && !inField : inField) got.Add(plant);
            }
            return got;
        }

        private static void AssertMatches(CoreMap map)
        {
            Assert.Equal(Filtered(map, wild: false), HarvestablePlantIndex.InFields(map));
            Assert.Equal(Filtered(map, wild: true), HarvestablePlantIndex.Wild(map));
        }

        private static IntVec3 RandomCell(CoreMap map, RandomStream rand) =>
            new IntVec3(rand.Range(0, map.Size.x), 0, rand.Range(0, map.Size.z));

        /// <summary>One random change: a plant sown or removed, or a field cell added or taken away.</summary>
        private static void RandomChange(CoreMap map, Zone_Growing field, RandomStream rand)
        {
            IntVec3 cell = RandomCell(map, rand);
            switch (rand.Range(0, 4))
            {
                case 0:
                case 1:
                    if (map.thingGrid.ThingsListAt(cell).Count == 0)
                    {
                        GenSpawn.Spawn(ThingMaker.MakeThing(Def(PlantDefs[rand.Range(0, PlantDefs.Length)])), cell, map);
                    }
                    break;
                case 2:
                    IReadOnlyList<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
                    if (plants.Count > 0) plants[rand.Range(0, plants.Count)].Destroy();
                    break;
                default:
                    if (map.zoneManager.ZoneAt(cell) == null) map.zoneManager.AddCell(field, cell);
                    else map.zoneManager.RemoveCell(field, cell);
                    break;
            }
        }

        private static CoreMap NewFarm(RandomStream rand, out Zone_Growing field)
        {
            var map = new CoreMap(18, 18, SimWorld.Map.TerrainDefOf.Soil);
            field = new Zone_Growing { label = "field", plantDefToGrow = Def("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            for (int k = 0; k < 120; k++) RandomChange(map, field, rand);
            return map;
        }

        [Fact]
        public void The_split_is_the_live_lists_filter_after_every_change()
        {
            var rand = new RandomStream(1207);
            CoreMap map = NewFarm(rand, out Zone_Growing field);
            Assert.NotEmpty(HarvestablePlantIndex.InFields(map));
            Assert.NotEmpty(HarvestablePlantIndex.Wild(map));
            for (int round = 0; round < 80; round++)
            {
                int changes = rand.Range(0, 6); // zero changes: the kept split is read again
                for (int k = 0; k < changes; k++) RandomChange(map, field, rand);
                AssertMatches(map);
            }

            // A field cell added under a wild plant, and taken from under a field plant, with no plant sown or
            // removed: only the zone grid has changed.
            Plant wildOne = HarvestablePlantIndex.Wild(map).First();
            map.zoneManager.AddCell(field, wildOne.Position);
            AssertMatches(map);
            Assert.Contains(wildOne, HarvestablePlantIndex.InFields(map));
            map.zoneManager.RemoveCell(field, wildOne.Position);
            AssertMatches(map);
            Assert.Contains(wildOne, HarvestablePlantIndex.Wild(map));

            // A zone struck off takes its cells with it.
            map.zoneManager.DeregisterZone(field);
            AssertMatches(map);
            Assert.Empty(HarvestablePlantIndex.InFields(map));
        }

        [Fact]
        public void A_change_while_a_walk_is_going_goes_on_as_the_live_walk_would()
        {
            var rand = new RandomStream(55);
            for (int trial = 0; trial < 30; trial++)
            {
                CoreMap map = NewFarm(rand, out Zone_Growing field);
                bool wild = trial % 2 == 0;
                AssertMatches(map); // the split is built before the walk below
                int stopAt = rand.Range(0, 12);
                int seed = rand.Int;

                // The walk as the scans did it before the index, over the live list, changing the map partway.
                var expected = new List<string>(); // what and where, as each plant is reached (a destroyed one moves off)
                var twinRand = new RandomStream(seed);
                CoreMap twin = map; // the same map: the index walk below repeats the changes on a reloaded copy
                string xml = Scribe.SaveToString(map, "map");
                List<string> xmlOrder = Ids(ListOf(map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant)));
                IReadOnlyList<Thing> live = twin.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant);
                for (int i = 0; i < live.Count; i++)
                {
                    if (!(live[i] is Plant plant)) continue;
                    bool inField = twin.zoneManager.ZoneAt(plant.Position) is Zone_Growing;
                    if (!(wild ? !plant.def.plant!.IsTree && !inField : inField)) continue;
                    if (expected.Count == stopAt) ChangeSome(twin, field, twinRand);
                    expected.Add(plant.def.defName + "@" + plant.Position);
                }

                CoreMap copy = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
                Assert.Empty(errors);
                Assert.Equal(xmlOrder, Ids(ListOf(copy.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant))));
                var copyField = (Zone_Growing)copy.zoneManager.AllZones[0];
                AssertMatches(copy);
                var got = new List<string>();
                var copyRand = new RandomStream(seed);
                foreach (Plant plant in wild ? HarvestablePlantIndex.Wild(copy) : HarvestablePlantIndex.InFields(copy))
                {
                    if (got.Count == stopAt) ChangeSome(copy, copyField, copyRand);
                    got.Add(plant.def.defName + "@" + plant.Position);
                }

                Assert.Equal(expected, got);
                AssertMatches(copy);
            }
        }

        private static List<Plant> ListOf(IReadOnlyList<Thing> things)
        {
            var plants = new List<Plant>();
            foreach (Thing t in things) plants.Add((Plant)t);
            return plants;
        }

        private static void ChangeSome(CoreMap map, Zone_Growing field, RandomStream rand)
        {
            for (int k = 0; k < 6; k++) RandomChange(map, field, rand);
        }

        /// <summary>What a plant is and where: the same on a map and on its saved and loaded copy, where ids may differ
        /// for plants sown after the save.</summary>
        private static List<string> Ids(List<Plant> plants) => plants.ConvertAll(p => p.def.defName + "@" + p.Position);

        [Fact]
        public void A_saved_and_loaded_map_splits_the_same_plants()
        {
            var rand = new RandomStream(8080);
            CoreMap map = NewFarm(rand, out _);
            List<string> fields = Ids(new List<Plant>(HarvestablePlantIndex.InFields(map)));
            List<string> wild = Ids(new List<Plant>(HarvestablePlantIndex.Wild(map)));

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            AssertMatches(loaded);
            Assert.Equal(fields, Ids(new List<Plant>(HarvestablePlantIndex.InFields(loaded))));
            Assert.Equal(wild, Ids(new List<Plant>(HarvestablePlantIndex.Wild(loaded))));
        }
    }
}
