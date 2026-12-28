using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// The armoury makes no bow, blade or armour for a baby (<see cref="ArmsBearers"/>). Measured on the metal
    /// lane's seed 40/202: nine babies held the great bow bill at nine bows nobody could take up, and each time the
    /// bill was dropped the nine went to the town's stores, to be made again; the ledger reached 130 great bows.
    /// Since Dec 28 (backlog 94) children under 13 are not armed either: real villages did not hand a five year old a
    /// spear. Teenagers are.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ArmsBearersTests : ContentTestBase
    {
        public ArmsBearersTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Know(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static Thing Spawn(CoreMap map, string def, int x, int z, int count = 1)
        {
            Thing t = ThingMaker.MakeThing(Def(def));
            t.stackCount = count;
            return GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
        }

        private static Pawn Person(CoreMap map, int x, string name, float age, string? weapon = null)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.DebugSetAge(age);
            GenSpawn.Spawn(p, new IntVec3(x, 0, 1), map);
            if (weapon != null) p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def(weapon)));
            p.skills!.GetSkill(SkillDefOf.Melee)!.Level = 3;
            p.skills.GetSkill(SkillDefOf.Shooting)!.Level = 8;
            return p;
        }

        private static Bill_Production? BillOn(CompBillGiver bench, string recipe) =>
            bench.BillStack.Bills.OfType<Bill_Production>().SingleOrDefault(b => b.recipe.defName == recipe);

        /// <summary>A smithy with wood, two short-bow archers, an unarmed child and three babies.</summary>
        private static (CoreMap Map, CompBillGiver Smithy, List<Pawn> Babies) Town()
        {
            Know("Bows", "BronzeWeapons");
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var smithy = ((ThingWithComps)Spawn(map, "Smithy", 15, 15)).GetComp<CompBillGiver>()!;
            Spawn(map, "WoodLog", 12, 12, 75);
            Person(map, 1, "Archer", 30f, "Bow_Short");
            Person(map, 2, "Hunter", 40f, "Bow_Short");
            Person(map, 3, "Child", 9f);
            var babies = new List<Pawn> { Person(map, 5, "Baby", 0.5f), Person(map, 6, "Toddler", 2f), Person(map, 7, "Infant", 1f) };
            return (map, smithy, babies);
        }

        [Fact]
        public void Babies_and_children_under_13_are_too_young_to_arm_and_teenagers_are_not()
        {
            (CoreMap map, CompBillGiver _, List<Pawn> babies) = Town();
            Assert.All(babies, b => Assert.False(ArmsBearers.OldEnough(b)));
            Pawn child = map.mapPawns.AllPawnsSpawned.Single(p => p.name == "Child");
            Assert.False(ArmsBearers.OldEnough(child));
            child.ageTracker.DebugSetAge(12.9f);
            Assert.False(ArmsBearers.OldEnough(child));
            child.ageTracker.DebugSetAge(13.1f);
            Assert.True(ArmsBearers.OldEnough(child));
            Assert.All(map.mapPawns.AllPawnsSpawned.Where(p => p.name == "Archer" || p.name == "Hunter"), p => Assert.True(ArmsBearers.OldEnough(p), p.name));
        }

        [Fact]
        public void The_bow_bill_counts_the_archers_and_no_child_or_baby()
        {
            (CoreMap map, CompBillGiver smithy, List<Pawn> babies) = Town();
            List<Pawn> citizens = map.mapPawns.AllPawnsSpawned.ToList();

            Assert.Equal(2, Armoury.WouldTakeUpRanged(Def("Bow_Recurve"), citizens));
            OutfittingInitiative.Run(map);
            Assert.Equal(2, BillOn(smithy, "Make_Bow_Recurve")!.targetCount);
            Assert.Equal(0, Armoury.WouldTakeUpRanged(Def("Bow_Recurve"), babies));
            Assert.Equal(0, OutfittingInitiative.Lacking(DefDatabase<SimWorld.Crafting.RecipeDef>.GetNamed("Make_Bow_Short"), babies));
        }

        [Fact]
        public void A_baby_or_child_is_counted_for_no_armour_and_picks_up_no_weapon_and_a_teenager_does()
        {
            (CoreMap map, CompBillGiver _, List<Pawn> babies) = Town();
            Pawn child = map.mapPawns.AllPawnsSpawned.Single(p => p.name == "Child");
            Assert.Equal(0, Armoury.WouldWear(Def("Apparel_HideArmor"), babies));
            Assert.Equal(0, Armoury.WouldWear(Def("Apparel_HideArmor"), new List<Pawn> { child }));
            Assert.Equal(2, Armoury.WouldWear(Def("Apparel_HideArmor"), map.mapPawns.AllPawnsSpawned.ToList()));

            Spawn(map, "Bow_Recurve", 5, 3);
            var giver = new JobGiver_PickUpOpportunisticWeapon { maxDistance = 30f };
            Assert.All(babies, b => Assert.Null(giver.TryIssueJobPackage(b).Job));
            Assert.Null(giver.TryIssueJobPackage(child).Job);
            child.ageTracker.DebugSetAge(14f);
            Assert.NotNull(giver.TryIssueJobPackage(child).Job);
        }

        [Fact]
        public void A_baby_who_grows_into_a_teenager_is_armed()
        {
            (CoreMap map, CompBillGiver smithy, List<Pawn> babies) = Town();
            babies[1].ageTracker.DebugSetAge(5f);
            Assert.False(ArmsBearers.OldEnough(babies[1]));
            babies[1].ageTracker.DebugSetAge(13.5f);
            Assert.True(ArmsBearers.OldEnough(babies[1]));
            OutfittingInitiative.Run(map);
            Assert.Equal(3, BillOn(smithy, "Make_Bow_Recurve")!.targetCount);
        }

        [Fact]
        public void Scribe_round_trip_keeps_babies_out_of_the_count()
        {
            (CoreMap map, CompBillGiver _, List<Pawn> _) = Town();
            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            List<Pawn> pawns = loaded.mapPawns.AllPawnsSpawned.ToList();
            Assert.Equal(4, pawns.Count(p => !ArmsBearers.OldEnough(p)));
            Assert.Equal(2, Armoury.WouldTakeUpRanged(Def("Bow_Recurve"), pawns));
        }
    }
}
