using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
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
    }
}
