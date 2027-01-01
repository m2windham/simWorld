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
    /// The felling scan reads the wood-giving tree defs the map has ever held from a list kept per map, rebuilt when
    /// <see cref="ListerThings.DefsEverListed"/> grows, instead of filtering every def the map has ever held on every
    /// job search. These tests hold the list to that filter, written out here, in the same order, as new kinds of tree
    /// and other things arrive, after the last of a kind is felled, and after a save and load.
    /// </summary>
    public class TreeDefsEverListedTests : ContentTestBase
    {
        public TreeDefsEverListedTests(CoreContentFixture content) : base(content)
        {
        }

        private static List<ThingDef> Filtered(CoreMap map) =>
            map.listerThings.DefsEverListed
                .Where(d => d.category == ThingCategory.Plant && d.plant != null && d.plant.IsTree && d.plant.harvestedThingDef != null)
                .ToList();

        [Fact]
        public void The_list_is_the_filter_of_every_def_the_map_has_held_in_order()
        {
            var map = new CoreMap(24, 24, SimWorld.Map.TerrainDefOf.Soil);
            Assert.Empty(WorkGiver_ConstructChopWood.TreeDefsEverListed(map));
            List<ThingDef> kinds = DefDatabase<ThingDef>.AllDefs
                .Where(d => d.category == ThingCategory.Plant || (d.category == ThingCategory.Item && d.stackLimit > 1))
                .OrderBy(d => d.defName).ToList();
            var rand = new RandomStream(2718);
            var spawned = new List<Thing>();
            for (int k = 0; k < 90; k++)
            {
                var cell = new IntVec3(rand.Range(0, 24), 0, rand.Range(0, 24));
                if (map.thingGrid.ThingsListAt(cell).Count > 0) continue;
                ThingDef def = kinds[rand.Range(0, kinds.Count)];
                spawned.Add(GenSpawn.Spawn(ThingMaker.MakeThing(def, def.MadeFromStuff ? SimWorld.Crafting.GenStuff.DefaultStuffFor(def) : null), cell, map));
                if (k % 7 == 0 && spawned.Count > 1)
                {
                    Thing gone = spawned[rand.Range(0, spawned.Count)];
                    if (!gone.Destroyed) gone.Destroy(); // a def whose last thing went stays listed, as before
                }
                Assert.Equal(Filtered(map), WorkGiver_ConstructChopWood.TreeDefsEverListed(map));
            }
            Assert.True(WorkGiver_ConstructChopWood.TreeDefsEverListed(map).Count >= 2);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(Filtered(loaded), WorkGiver_ConstructChopWood.TreeDefsEverListed(loaded));
        }
    }
}
