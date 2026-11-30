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

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A settlement hunts for hides as well as for meat (<see cref="LeatherHunting"/>). Leather comes only from
    /// butchering, and the town hunted only while short of food, so once its fields fed it no hide was ever taken
    /// again: on the 2026-11-30 arcs seed 4242 stopped at 42 hide coats for 59 people, and in a world with rivals
    /// from the start seed 99 had 8 of 29 in armour on day 210 while raids killed two or three a month.
    /// Asserted against the recipe's own counts and as behaviour, never as a tuned figure.
    /// <para/>
    /// Nothing here is saved: the gate is read from the bills and the map, which save themselves.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LeatherHuntingTests : ContentTestBase
    {
        public LeatherHuntingTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Leather => Def("Leather_Plain");

        private static RecipeDef HideCoat => DefDatabase<RecipeDef>.GetNamed("Make_Apparel_HideArmor");

        private static WorkGiver_Hunt Giver => (WorkGiver_Hunt)DefDatabase<WorkGiverDef>.GetNamed("Hunt").Worker;

        private static int LeatherPerCoat => (int)HideCoat.ingredients!.Single(i => i.filter.Allows(Def("Leather_Plain"))).GetBaseCount();

        private static void Learn(string project) =>
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(project));

        private static Pawn SpawnAnimal(CoreMap map, string race, IntVec3 cell, string name)
        {
            var p = new Pawn(Def(race), name);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>A hunter with a bow who neither tames nor works at a bench, so the hunt is all it does. It shoots
        /// at the untrained baseline: a pawn built directly has Shooting 0, and since every shot is taken at the
        /// shooter's own skill (<see cref="SimWorld.Combat.PawnCombatSkills"/>) such a hunter wounds a husky in half a
        /// day and kills none. What is under test here is when the town hunts, not how well its hunter shoots.</summary>
        private static Pawn SpawnHunter(CoreMap map, IntVec3 cell)
        {
            Pawn p = NewHuman("Hunter");
            p.skills!.GetSkill(SkillDefOf.Shooting)!.Level = SimWorld.Combat.PawnCombatSkills.UntrainedLevel;
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("Bow_Short")));
            p.workSettings.Disable(WorkTypeDefOf.Handling);
            p.workSettings.Disable(WorkTypeDefOf.Tailoring);
            p.workSettings.Disable(WorkTypeDefOf.Crafting);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static void SpawnItem(CoreMap map, IntVec3 cell, ThingDef def, int count)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, cell, map);
        }

        /// <summary>Meals well past what the people on the map want, so the food gate is shut.</summary>
        private static void Feed(CoreMap map)
        {
            float wanted = HuntingInitiative.NutritionWanted(null, map);
            int meals = (int)(wanted / Def("MealSimple").ingestible!.nutrition) * 3 + 10;
            SpawnItem(map, new IntVec3(1, 0, 1), Def("MealSimple"), meals);
            Assert.False(HuntingInitiative.WantsMeat(map));
        }

        /// <summary>A tailor's bench with a hide-coat bill for <paramref name="coats"/> people, as
        /// <see cref="OutfittingInitiative"/> stands one.</summary>
        private static Bill_Production HideCoatBill(CoreMap map, int coats)
        {
            var bench = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(Def("TableTailor")), new IntVec3(3, 0, 3), map);
            var bill = new Bill_Production(HideCoat) { repeatMode = BillRepeatMode.TargetCount, targetCount = coats };
            bench.GetComp<CompBillGiver>()!.BillStack.AddBill(bill);
            return bill;
        }

        [Fact]
        public void A_fed_town_hunts_for_the_hides_its_tailor_needs_and_stops_once_it_has_them()
        {
            Learn("Tanning");
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn hunter = SpawnHunter(map, new IntVec3(2, 0, 2));
            Pawn husky = SpawnAnimal(map, "Husky", new IntVec3(18, 0, 18), "Husky");
            Feed(map);

            // Fed, and nothing to make: the wild animals are left alone, as before.
            Assert.Equal(0, LeatherHunting.LeatherWanted(map));
            Assert.True(Giver.ShouldSkip(hunter));

            // Coats for two people and no hide to make them from: the hunt is on.
            HideCoatBill(map, 2);
            Assert.Equal(2 * LeatherPerCoat, LeatherHunting.LeatherWanted(map));
            Assert.False(Giver.ShouldSkip(hunter));
            Assert.True(Giver.HasJobOnThing(hunter, husky));

            // One coat's worth is not enough for two; two coats' worth closes the gate.
            SpawnItem(map, new IntVec3(5, 0, 5), Leather, LeatherPerCoat);
            Assert.False(Giver.ShouldSkip(hunter));
            SpawnItem(map, new IntVec3(6, 0, 5), Leather, LeatherPerCoat);
            Assert.True(Giver.ShouldSkip(hunter));
        }

        [Fact]
        public void Out_for_hides_alone_a_hunter_passes_over_an_animal_with_no_hide()
        {
            Learn("Tanning");
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn hunter = SpawnHunter(map, new IntVec3(2, 0, 2));
            Pawn husky = SpawnAnimal(map, "Husky", new IntVec3(18, 0, 18), "Husky");
            Pawn chicken = SpawnAnimal(map, "Chicken", new IntVec3(18, 0, 4), "Chicken");
            HideCoatBill(map, 1);

            // Hungry: any game is meat.
            List<Thing> hungry = Giver.PotentialWorkThingsGlobal(hunter).ToList();
            Assert.Contains(husky, hungry);
            Assert.Contains(chicken, hungry);

            // Fed: only what has a hide.
            Feed(map);
            List<Thing> fed = Giver.PotentialWorkThingsGlobal(hunter).ToList();
            Assert.Contains(husky, fed);
            Assert.DoesNotContain(chicken, fed);
        }

        [Fact]
        public void A_hide_coat_stays_in_reach_while_there_is_game_to_hunt_for_it()
        {
            Learn("Tanning");
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);

            // No leather anywhere and nothing to take it from: the coat is out of reach, as before.
            Assert.False(Armoury.IngredientsInReach(map, HideCoat));

            // A chicken has no hide to give.
            SpawnAnimal(map, "Chicken", new IntVec3(10, 0, 10), "Chicken");
            Assert.False(Armoury.IngredientsInReach(map, HideCoat));

            // A wild husky has: the coat can be made by hunting it, so the bill is not dropped for want of leather.
            Pawn husky = SpawnAnimal(map, "Husky", new IntVec3(12, 0, 12), "Husky");
            Assert.True(Armoury.IngredientsInReach(map, HideCoat));

            // Somebody's own dog is not game.
            husky.faction = new SimWorld.Factions.Faction(DefDatabase<SimWorld.Factions.FactionDef>.GetNamed("PlayerCivilization"), "Kennel", "F_Kennel");
            Assert.False(Armoury.IngredientsInReach(map, HideCoat));
        }

        /// <summary>A fed town with three wild huskies, a hunter, and a hide-coat bill for three when
        /// <paramref name="bill"/>; returns the leather on the map after half a day and how many huskies were taken.</summary>
        private int HalfADayOfHunting(bool bill, out int taken)
        {
            Learn("Tanning");
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn hunter = SpawnHunter(map, new IntVec3(2, 0, 2));
            var game = new List<Pawn>();
            for (int i = 0; i < 3; i++) game.Add(SpawnAnimal(map, "Husky", new IntVec3(14 + 2 * i, 0, 16), "Husky" + i));
            Feed(map);
            if (bill) HideCoatBill(map, 3);

            var ticking = new List<Pawn> { hunter };
            ticking.AddRange(game);
            RunTicks(12000, ticking.ToArray());

            taken = game.Count(a => a.Destroyed);
            return MaterialLadder.OnMap(map, Leather);
        }

        [Fact]
        public void The_hunter_brings_back_hides_for_the_tailor()
        {
            int leather = HalfADayOfHunting(bill: true, out int taken);
            Assert.True(taken > 0, "no husky was hunted and butchered for its hide");
            Assert.True(leather > 0, "the hunt brought back no leather");
        }

        [Fact]
        public void Without_hide_work_a_fed_town_leaves_the_game_alone()
        {
            int leather = HalfADayOfHunting(bill: false, out int taken);
            Assert.Equal(0, taken);
            Assert.Equal(0, leather);
        }
    }
}
