using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;
using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// The borderland people's def says Industrial, and every people now lives in the world's age
    /// (<see cref="FactionAdvancement.TechLevelOf"/>). What was left of that Industrial level showed through
    /// wherever a stone-age world first met the people: its name, its roads, when it could turn up.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BorderlandFirstAgeTests : ContentTestBase
    {
        public BorderlandFirstAgeTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
        }

        private static FactionDef Def(string name) => DefDatabase<FactionDef>.GetNamed(name);

        /// <summary>Words that date a name to the age of steam and after: no people met in the stone age and kept
        /// for eight eras should carry one.</summary>
        private static readonly string[] ModernWords = { "Combine", "Federation", "State", "Union", "Grand", "Port", "Fort" };

        [Fact]
        public void A_borderland_people_is_named_like_an_old_trading_people_and_every_name_is_unique()
        {
            FactionDef borderland = Def("OutlanderCivilization");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rand = new RandomStream(4242);
            for (int i = 0; i < 30; i++)
            {
                string name = FactionNameMaker.MakeFactionName(borderland, rand, names);
                Assert.True(names.Add(name), "duplicate name " + name);
                string[] words = name.Split(' ');
                Assert.DoesNotContain(words, w => ModernWords.Contains(w));
            }
            // The bank is still a borderland bank of its own: not a tribe's clan names, not a medieval hold's.
            var tribeNames = new HashSet<string>();
            var tribeRand = new RandomStream(4242);
            for (int i = 0; i < 30; i++) tribeNames.Add(FactionNameMaker.MakeFactionName(Def("TribalCivilization"), tribeRand, tribeNames));
            Assert.Empty(names.Intersect(tribeNames, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>
        /// A world is made in its first age, and so are its roads: tracks between the borderland people's towns, not
        /// the paved roads its def's Industrial level used to buy. Over several seeds so roads touching borderland
        /// towns are sure to be laid.
        /// </summary>
        [Fact]
        public void A_new_world_lays_only_first_age_roads_between_borderland_towns()
        {
            TechLevel firstAge = FactionAdvancement.FirstEra()!.techLevel;
            int borderlandRoads = 0;
            foreach (string seed in new[] { "roads-a", "roads-b", "roads-c" })
            {
                global::SimWorld.World.World world = WorldGenerator.GenerateWorld(
                    seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal, OverallPopulation.Normal, "Test",
                    subdivisionOverride: 3, soloStart: false);
                var borderTowns = new HashSet<int>(world.Settlements
                    .Where(s => s.faction?.def.defName == "OutlanderCivilization").Select(s => s.tile));
                Assert.NotEmpty(borderTowns);
                foreach (Tile tile in world.grid.Tiles)
                {
                    foreach (RoadLink link in tile.potentialRoads)
                    {
                        Assert.True(link.road.minTechLevel <= firstAge,
                            link.road.defName + " laid in a world that is still in its first age");
                    }
                }
                foreach (int town in borderTowns) borderlandRoads += world.grid.Tiles[town].potentialRoads.Count;
            }
            Assert.True(borderlandRoads > 0, "no road reached a borderland town on any seed");
        }
    }
}
