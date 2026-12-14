using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using TownIntake = global::SimWorld.Economy.TownIntake;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// <b>A refugee offer says what taking them in costs in food</b> (backlog 123). A town at empty stores that took
    /// in everyone at the gate never built the surplus the next age asks for. The offer now counts the food the town
    /// really has put by (its granary on the map too, where it used to read the ledger alone and say "0 days"), says
    /// how many days of it the newcomers cost, says plainly when that leaves the town short of the larder it wants in
    /// hand, and lays both numbers out on the view for a host or a stand-in player to weigh. Taking them in is never
    /// refused: a bad decision must be allowed to be bad.
    /// </summary>
    public class RefugeeStoresTests : ContentTestBase
    {
        public RefugeeStoresTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static Settlement Town(int people, int meals)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, player, "Oakmere", 0);
            for (int i = 0; i < people; i++) seat.AddCitizen(NewHuman("Citizen" + i));
            if (meals > 0) seat.AddStore(Meal, meals);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
            return seat;
        }

        private static Quest Generate()
        {
            Quest quest = QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed("Quest_Refugees"), new Slate());
            Find.QuestManager.Add(quest);
            return quest;
        }

        [Fact]
        public void An_offer_at_near_empty_stores_says_what_they_cost_and_that_it_leaves_the_town_short()
        {
            Settlement seat = Town(6, 30);
            Quest quest = Generate();
            QuestPart_Refugees part = RefugeeTerms.Of(quest)!;
            int now = RefugeeTerms.DaysOfFood(seat, 0);
            int then = RefugeeTerms.DaysOfFood(seat, part.count);
            Assert.True(then < TownIntake.WelcomeDays);

            string offer = QuestOfferText.For(quest);

            if (now > then) Assert.Contains("they cost " + (now - then) + (now - then == 1 ? " day" : " days") + " of food put by", offer);
            Assert.Contains("short of the " + (int)TownIntake.WelcomeDays + " days a town wants in hand", offer);
        }

        [Fact]
        public void An_offer_to_a_well_stocked_town_raises_no_shortage()
        {
            Town(6, 400);
            Quest quest = Generate();

            string offer = QuestOfferText.For(quest);

            Assert.DoesNotContain("short of the", offer);
            Assert.Contains("of food put by", offer);
        }

        [Fact]
        public void The_view_lays_out_the_days_of_food_now_and_with_them()
        {
            Settlement seat = Town(6, 30);
            Quest quest = Generate();
            QuestPart_Refugees part = RefugeeTerms.Of(quest)!;

            QuestOfferView view = QuestOfferView.Of(quest);

            Assert.Equal(RefugeeTerms.DaysOfFood(seat, 0), view.DaysOfFoodNow);
            Assert.Equal(RefugeeTerms.DaysOfFood(seat, part.count), view.DaysOfFoodWithThem);
            Assert.True(view.DaysOfFoodWithThem <= view.DaysOfFoodNow);
        }

        [Fact]
        public void An_offer_that_brings_nobody_to_feed_carries_no_food_days()
        {
            Town(6, 30);
            var quest = new Quest { id = 77 };
            quest.AddPart(new QuestPart_Delay());
            QuestOfferView view = QuestOfferView.Of(quest);

            Assert.Null(view.DaysOfFoodNow);
            Assert.Null(view.DaysOfFoodWithThem);
        }

        /// <summary>The player's choice stands: a starving town may still take them in.</summary>
        [Fact]
        public void A_town_with_nothing_put_by_can_still_take_them_in()
        {
            Settlement seat = Town(6, 0);
            Quest quest = Generate();
            QuestPart_Refugees part = RefugeeTerms.Of(quest)!;

            quest.Accept();

            Assert.True(part.takenIn);
            Assert.Equal(6 + part.count, seat.Citizens.Count);
        }

        /// <summary>The granary on the map is food put by. The offer used to read the ledger alone, so a town whose
        /// food sat in its own stockpiles was told it had none.</summary>
        [Fact]
        public void Food_on_the_town_map_counts_in_the_offer()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "refugee-map", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "RefugeeWorld", 2, soloStart: true);
            Find.World = world;
            var taken = new HashSet<int>(world.worldObjects.Select(o => o.tile));
            int tile = Enumerable.Range(0, world.grid.TilesCount)
                .First(i => !world.grid.Tiles[i].WaterCovered && !taken.Contains(i));
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            world.factions.Add(player);
            var seat = new Settlement(WorldObjectDefOf.Settlement, tile, player, "Oakmere", 0);
            world.worldObjects.Add(seat);
            for (int i = 0; i < 4; i++) seat.AddCitizen(NewHuman("Citizen" + i));
            CoreMap map = seat.EnterMap(world);

            IntVec3 cell = map.AllCells.First(c => map.thingGrid.ThingsListAt(c).Count == 0 && map.pathGrid.Walkable(c));
            Thing meals = ThingMaker.MakeThing(Meal);
            meals.stackCount = 80;
            GenSpawn.Spawn(meals, cell, map);

            Assert.True(RefugeeTerms.DaysOfFood(seat, 0) >= 5, "80 meals for 4 people is days of food, not none");
            Assert.Equal((int)System.Math.Floor(TownIntake.DaysPutBy(seat)), RefugeeTerms.DaysOfFood(seat, 0));
        }

        [Fact]
        public void A_short_stores_offer_reads_the_same_after_a_save_and_a_load()
        {
            Town(6, 30);
            Quest quest = Generate();
            string offer = QuestOfferText.For(quest);
            Assert.Contains("short of the", offer);

            string xml = Scribe.SaveToString(Find.QuestManager, "questManager");
            QuestManager loaded = Scribe.Load<QuestManager>(xml, "questManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Assert.Equal(offer, QuestOfferText.For(Assert.Single(loaded.QuestsListForReading)));
        }
    }
}
