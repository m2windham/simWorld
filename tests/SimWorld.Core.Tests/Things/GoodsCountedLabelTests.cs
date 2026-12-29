using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Things
{
    /// <summary>
    /// Goods counted in a letter read the way a clerk would write them (<see cref="ThingDef.LabelFor"/>). A grain
    /// purchase read "paid 4 great bow, 1 granite blocks, 1 short bow and 3 other goods": the count never reached the
    /// label. One is singular, many of a counted good are plural, and a measured good (cloth, bronze, silver) keeps
    /// its label whatever the count.
    /// </summary>
    public class GoodsCountedLabelTests : ContentTestBase
    {
        public GoodsCountedLabelTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        [Fact]
        public void A_weapon_is_counted_singular_for_one_and_plural_for_many()
        {
            Assert.Equal("1 great bow", Def("Bow_Great").CountedLabel(1));
            Assert.Equal("4 great bows", Def("Bow_Great").CountedLabel(4));
            Assert.Equal("2 knives", Def("MeleeWeapon_Knife").CountedLabel(2));
        }

        [Fact]
        public void A_plural_label_turns_singular_for_one_and_stays_plural_for_many()
        {
            Assert.Equal("1 granite block", Def("BlocksGranite").CountedLabel(1));
            Assert.Equal("40 granite blocks", Def("BlocksGranite").CountedLabel(40));
            Assert.Equal("1 potato", Def("RawPotatoes").CountedLabel(1));
            Assert.Equal("1 pair of pants", Def("Apparel_Pants").CountedLabel(1));
            Assert.Equal("3 pairs of pants", Def("Apparel_Pants").CountedLabel(3));
        }

        [Fact]
        public void A_measured_good_keeps_its_label_at_any_count()
        {
            Assert.Equal("40 cloth", Def("Cloth").CountedLabel(40));
            Assert.Equal("84 bronze", Def("Bronze").CountedLabel(84));
            Assert.Equal("1 silver", Def("Silver").CountedLabel(1));
        }

        [Fact]
        public void A_stacked_good_counted_one_by_one_takes_its_own_plural()
        {
            Assert.Equal("6 eggs", Def("EggAnimalUnfertilized").CountedLabel(6));
            Assert.Equal("3 chunks of granite", Def("ChunkGranite").CountedLabel(3));
            Assert.Equal("10 plain meals", Def("MealSimple").CountedLabel(10));
        }

        /// <summary>The shared spoil list a raid letter uses goes through the same words.</summary>
        [Fact]
        public void A_spoil_list_reads_the_counts_right()
        {
            var spoil = new List<(ThingDef, int)> { (Def("Bow_Great"), 4), (Def("BlocksGranite"), 1), (Def("Cloth"), 40) };
            Assert.Equal("4 great bows, 1 granite block and 40 cloth", Plunder.Describe(spoil));
        }

        /// <summary>No item reads plural for one ("1 granite blocks"), and no counted item takes a wrong regular
        /// ending for many ("pantses", "knifes").</summary>
        [Fact]
        public void No_item_in_the_content_reads_wrong_for_one_or_for_many()
        {
            var pluralForOne = new HashSet<string> { "Leftovers" };
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.category != ThingCategory.Item) continue;
                string one = def.LabelFor(1);
                if (!pluralForOne.Contains(def.defName))
                {
                    Assert.False(one.EndsWith("s") && !one.EndsWith("ss") && !one.StartsWith("pair of"), def.defName + " reads \"1 " + one + "\"");
                }
                if (def.labelPlural != null) continue;
                string many = def.LabelFor(2);
                Assert.False(many.EndsWith("ses") || many.EndsWith("fes"), def.defName + " reads \"2 " + many + "\"");
            }
        }
    }
}
