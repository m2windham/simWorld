using System.Linq;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Backlog item 38 (<see cref="ClothesUnderArmour"/>): the tailor sews no robe for somebody the armoury is about
    /// to put in a hide coat, because the coat takes the robe's place the day it is ready and the robe is left lying.
    /// A baby, whom the armoury never armours, is still counted for one, and a coat worn on another layer (the parka)
    /// is counted as before.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ClothesUnderArmourTests : ContentTestBase
    {
        public ClothesUnderArmourTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CoreRecipeDef Recipe(string name) => DefDatabase<CoreRecipeDef>.GetNamed(name);

        private static Thing Spawn(CoreMap map, string def, int x, int z, int count = 1)
        {
            Thing t = ThingMaker.MakeThing(Def(def));
            t.stackCount = count;
            return GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
        }

        private static Pawn Person(CoreMap map, int x, string name, float age)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, new IntVec3(x, 0, 1), map);
            p.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(Def("Apparel_Shirt"), Def("Cloth")));
            return p;
        }

        private static CoreMap Town()
        {
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("Tanning"));
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Spawn(map, "TableTailor", 10, 10);
            Spawn(map, "Leather_Plain", 8, 8, 75);
            return map;
        }

        [Fact]
        public void No_robe_is_counted_for_somebody_a_hide_coat_is_coming_for_but_a_baby_still_gets_one()
        {
            CoreMap map = Town();
            Pawn adult = Person(map, 1, "Adult", 30f);
            Pawn baby = Person(map, 2, "Baby", 0.5f);
            var both = new[] { adult, baby };

            Assert.Contains(Def("Apparel_HideArmor"), ClothesUnderArmour.PlannedArmour(map));
            Assert.Equal(1, Armoury.WouldWear(Def("Apparel_HideArmor"), both));
            Assert.True(ClothesUnderArmour.ArmourComingInstead(adult, Def("Apparel_TribalRobe"), ClothesUnderArmour.PlannedArmour(map)));
            Assert.False(ClothesUnderArmour.ArmourComingInstead(baby, Def("Apparel_TribalRobe"), ClothesUnderArmour.PlannedArmour(map)));

            Assert.Equal(1, OutfittingInitiative.Lacking(Recipe("Make_Apparel_TribalRobe"), both));
            // The parka goes over the coat, so both are still counted for one.
            Assert.Equal(2, OutfittingInitiative.Lacking(Recipe("Make_Apparel_Parka"), both));
        }

        [Fact]
        public void With_no_armour_the_town_can_make_everybody_is_counted_for_a_robe_as_before()
        {
            CoreMap map = Town();
            Pawn adult = Person(map, 1, "Adult", 30f);
            Pawn other = Person(map, 2, "Other", 25f);
            // Nothing to make a hide coat from: neither the coat nor, here, the robe is held back for the other.
            foreach (Thing hide in map.listerThings.ThingsOfDef(Def("Leather_Plain")).ToList()) hide.Destroy();

            Assert.Empty(ClothesUnderArmour.PlannedArmour(map));
            Assert.Equal(2, OutfittingInitiative.Lacking(Recipe("Make_Apparel_TribalRobe"), new[] { adult, other }));
        }

        [Fact]
        public void Armour_is_never_held_back_for_itself()
        {
            CoreMap map = Town();
            Pawn adult = Person(map, 1, "Adult", 30f);
            Assert.False(ClothesUnderArmour.ArmourComingInstead(adult, Def("Apparel_HideArmor"), ClothesUnderArmour.PlannedArmour(map)));
            Assert.Equal(1, OutfittingInitiative.Lacking(Recipe("Make_Apparel_HideArmor"), new[] { adult }));
        }
    }
}
