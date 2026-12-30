using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A child under 13 does not go on carrying a weapon or wearing armour it had before PR 254 stopped the armoury
    /// arming children, and does not put on armour it finds lying about (backlog 94). Everyday clothes are not armour.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LayDownArmsTests : ContentTestBase
    {
        public LayDownArmsTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingWithComps Make(string def) => (ThingWithComps)ThingMaker.MakeThing(Def(def));

        private static Pawn Person(CoreMap map, int x, string name, float age)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, new IntVec3(x, 0, 5), map);
            return p;
        }

        private static string ArmourDef() =>
            DefDatabase<ThingDef>.AllDefsListForReading.First(d => d.defName == "Apparel_HideArmor" && Armoury.IsArmour(d)).defName;

        private static string ClothesDef() =>
            DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.IsApparel && !Armoury.IsArmour(d) && d.apparel != null
                            && !d.apparel.ConflictsWith(Def(ArmourDef()).apparel!))
                .OrderBy(d => d.defName, System.StringComparer.Ordinal)
                .First().defName;

        [Fact]
        public void A_child_holding_a_bow_and_wearing_armour_puts_both_down_and_keeps_its_clothes()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn child = Person(map, 5, "Child", 8f);
            child.equipment.AddEquipment(Make("Bow_Short"));
            child.apparel.Wear(Make(ArmourDef()));
            ThingWithComps shirt = Make(ClothesDef());
            child.apparel.Wear(shirt);

            Job? job = new JobGiver_LayDownArms().TryIssueJobPackage(child).Job;
            Assert.NotNull(job);
            Assert.Equal(LayDownArmsJobDefOf.LayDownArms, job!.def);

            Assert.Equal(2, JobDriver_LayDownArms.LayDown(child));
            Assert.Empty(child.equipment.AllEquipmentListForReading);
            Assert.DoesNotContain(child.apparel.WornApparel, a => Armoury.IsArmour(a.def));
            Assert.Contains(shirt, child.apparel.WornApparel);
            List<Thing> onTheGround = map.thingGrid.ThingsListAt(child.Position).Where(t => t.def.IsWeapon || t.def.IsApparel).ToList();
            Assert.Equal(2, onTheGround.Count);
            Assert.Null(new JobGiver_LayDownArms().TryIssueJobPackage(child).Job);
        }

        [Fact]
        public void A_teenager_and_an_adult_keep_their_arms()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn teen = Person(map, 5, "Teen", 14f);
            Pawn adult = Person(map, 7, "Adult", 30f);
            teen.equipment.AddEquipment(Make("Bow_Short"));
            adult.equipment.AddEquipment(Make("Bow_Short"));
            adult.apparel.Wear(Make(ArmourDef()));

            var giver = new JobGiver_LayDownArms();
            Assert.Null(giver.TryIssueJobPackage(teen).Job);
            Assert.Null(giver.TryIssueJobPackage(adult).Job);
        }

        [Fact]
        public void A_child_who_holds_nothing_gets_no_job()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn child = Person(map, 5, "Child", 8f);
            child.apparel.Wear(Make(ClothesDef()));
            Assert.Null(new JobGiver_LayDownArms().TryIssueJobPackage(child).Job);
        }

        [Fact]
        public void A_child_leaves_armour_on_the_floor_and_a_teenager_puts_it_on()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn child = Person(map, 5, "Child", 8f);
            Thing armour = GenSpawn.Spawn(Make(ArmourDef()), new IntVec3(6, 0, 6), map);

            var giver = new JobGiver_OptimizeApparel();
            Assert.Null(giver.TryIssueJobPackage(child).Job);

            child.ageTracker.DebugSetAge(14f);
            child.mindState.nextApparelOptimizeTick = 0;
            Job? job = giver.TryIssueJobPackage(child).Job;
            Assert.NotNull(job);
            Assert.Same(armour, job!.GetTarget(TargetIndex.A).Thing);
        }

        [Fact]
        public void A_child_still_dresses_in_clothes_from_the_floor()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn child = Person(map, 5, "Child", 8f);
            Thing shirt = GenSpawn.Spawn(Make(ClothesDef()), new IntVec3(6, 0, 6), map);

            Job? job = new JobGiver_OptimizeApparel().TryIssueJobPackage(child).Job;
            Assert.NotNull(job);
            Assert.Same(shirt, job!.GetTarget(TargetIndex.A).Thing);
        }

        [Fact]
        public void Scribe_round_trip_a_loaded_child_with_a_bow_still_puts_it_down()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Pawn child = Person(map, 5, "Child", 8f);
            child.equipment.AddEquipment(Make("Bow_Short"));

            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            Pawn again = loaded.mapPawns.AllPawnsSpawned.Single(p => p.name == "Child");
            Assert.Single(again.equipment.AllEquipmentListForReading);
            Assert.NotNull(new JobGiver_LayDownArms().TryIssueJobPackage(again).Job);
            Assert.Equal(1, JobDriver_LayDownArms.LayDown(again));
            Assert.Empty(again.equipment.AllEquipmentListForReading);
        }
    }
}
