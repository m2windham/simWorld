using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using TownIntake = global::SimWorld.Economy.TownIntake;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// <b>A wanderer settles where food is put by</b> (backlog 123). Builder seed 99 sat in the Agrarian age for 245
    /// days, held by "Food in store for 10 days", while a stranger joined every twelve days and ate the surplus the
    /// age was waiting on. A parish under the 1662 Settlement Act moved on a newcomer likely to fall on its poor
    /// rate; a town in dearth shut its gates. These pin that a town with nothing put by mostly sees a wanderer
    /// pass through, that a full larder still takes every one in, that a standing crop makes a little room, and
    /// that passing through is told rather than silent.
    /// </summary>
    public class WandererStoresTests : ContentTestBase
    {
        public WandererStoresTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            NameUseChecker.Clear();
        }

        private static IncidentDef Wanderer => DefDatabase<IncidentDef>.GetNamed("WandererJoin");

        private static IncidentWorker_WandererJoin Worker => (IncidentWorker_WandererJoin)Wanderer.Worker;

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        /// <summary>History begins in the Agrarian age: the stores rule is a farming town's rule.</summary>
        private static void FarmingTown()
        {
            foreach (ResearchProjectDef p in DefDatabase<EraDef>.GetNamed("SticksAndStones").Projects) SeedForSetup(p);
            Assert.False(TownIntake.ForagersShare(), "the town is past the first age");
        }

        private (CoreWorld world, Settlement town) Town(string seed, int citizens, int meals, bool farming = true)
        {
            if (farming) FarmingTown();
            CoreWorld world = WorldGenerator.GenerateWorld(
                seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "IntakeWorld", 2, soloStart: true);
            Find.World = world;
            var taken = new HashSet<int>(world.worldObjects.Select(o => o.tile));
            int tile = Enumerable.Range(0, world.grid.TilesCount)
                .First(i => !world.grid.Tiles[i].WaterCovered && !taken.Contains(i));
            var home = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home");
            world.factions.Add(home);
            var town = new Settlement(WorldObjectDefOf.Settlement, tile, home, "Hearth", 0);
            world.worldObjects.Add(town);
            for (int i = 0; i < citizens; i++) town.AddCitizen(NewHuman("Resident" + i));
            if (meals > 0) town.AddStore(Meal, meals);
            return (world, town);
        }

        private static IncidentParms Onto(Settlement town)
        {
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            return new IncidentParms { target = target };
        }

        /// <summary>Fires the incident <paramref name="times"/> times at distinct ticks; returns how many settled.</summary>
        private static int Fire(Settlement town, int times)
        {
            int joined = 0;
            for (int i = 0; i < times; i++)
            {
                Find.TickManager.DebugSetTicksGame(2500 * (i + 1));
                Pawn? before = Worker.LastWanderer;
                Assert.True(Wanderer.Worker.TryExecute(Onto(town)), "passing through is still the incident happening");
                if (!ReferenceEquals(before, Worker.LastWanderer)) joined++;
            }
            return joined;
        }

        [Fact]
        public void The_chance_to_settle_rises_with_the_food_put_by_and_a_standing_crop_makes_room()
        {
            Assert.Equal(1f, TownIntake.StayChance(TownIntake.WelcomeDays, false));
            Assert.Equal(1f, TownIntake.StayChance(float.PositiveInfinity, false));
            float bare = TownIntake.StayChance(0f, false);
            float fields = TownIntake.StayChance(0f, true);
            Assert.InRange(bare, 0.01f, 0.33f);
            Assert.True(fields > bare, "a crop standing in the fields wants hands");
            Assert.True(fields < 1f, "but a harvest to come is not food put by");
            Assert.True(TownIntake.StayChance(TownIntake.WelcomeDays / 2f, false) > bare);
            Assert.True(TownIntake.StayChance(TownIntake.WelcomeDays / 2f, false) < 1f);
        }

        /// <summary>
        /// A foraging band in the first age takes every wanderer in, nothing put by or not: foragers share the day's
        /// take rather than store it, so the larder says nothing about one more mouth. Without this a new game's
        /// first wanderer, against a fifth of a day put by, walked on nine times in ten.
        /// </summary>
        [Fact]
        public void A_foraging_band_takes_every_wanderer_in_whatever_it_has_put_by()
        {
            (_, Settlement town) = Town("intake-band", 6, 0, farming: false);
            Assert.True(TownIntake.ForagersShare());
            Assert.Equal(1f, TownIntake.WandererStayChance(town));
            int passedBefore = Worker.PassedThrough;

            int joined = Fire(town, 10);

            Assert.Equal(10, joined);
            Assert.Equal(passedBefore, Worker.PassedThrough);
        }

        /// <summary>The backlog's town: nothing put by. Before backlog 123 every one of these settled.</summary>
        [Fact]
        public void A_town_with_nothing_put_by_mostly_sees_wanderers_pass_through()
        {
            (_, Settlement town) = Town("intake-bare", 6, 0);
            int passedBefore = Worker.PassedThrough;

            int joined = Fire(town, 40);

            Assert.InRange(joined, 0, 10);
            Assert.Equal(6 + joined, town.Citizens.Count);
            Assert.Equal(40 - joined, Worker.PassedThrough - passedBefore);
            Assert.Contains(Find.Storyteller.Chronicle, e => (e.incidentDefName ?? "").StartsWith("Wanderer: a stranger passed through Hearth"));
        }

        [Fact]
        public void A_town_with_its_larder_in_hand_takes_every_wanderer_in()
        {
            (_, Settlement town) = Town("intake-full", 4, 600);

            int joined = Fire(town, 10);

            Assert.Equal(10, joined);
            Assert.Equal(14, town.Citizens.Count);
        }

        /// <summary>Food in a granary on the town's map counts, as the Agrarian gate counts it, not the ledger alone.</summary>
        [Fact]
        public void Food_on_the_map_counts_as_food_put_by()
        {
            (CoreWorld world, Settlement town) = Town("intake-map", 4, 0);
            CoreMap map = town.EnterMap(world);
            float before = TownIntake.DaysPutBy(town);

            IntVec3 cell = map.AllCells.First(c => map.thingGrid.ThingsListAt(c).Count == 0 && map.pathGrid.Walkable(c));
            Thing meals = ThingMaker.MakeThing(Meal);
            meals.stackCount = 60;
            GenSpawn.Spawn(meals, cell, map);

            Assert.True(TownIntake.DaysPutBy(town) > before + 3f);
            Assert.True(TownIntake.DaysPutBy(town, 4) < TownIntake.DaysPutBy(town), "more mouths, the same food");
        }

        [Fact]
        public void A_food_crop_sown_in_a_field_counts_as_standing_and_a_wild_one_does_not()
        {
            (CoreWorld world, Settlement town) = Town("intake-crop", 4, 0);
            CoreMap map = town.EnterMap(world);
            Assert.False(TownIntake.CropStanding(town));

            ThingDef potato = DefDatabase<ThingDef>.GetNamed("Plant_Potato");
            IntVec3 cell = map.AllCells.First(c => map.thingGrid.ThingsListAt(c).Count == 0 && map.pathGrid.Walkable(c));
            GenSpawn.Spawn(ThingMaker.MakeThing(potato), cell, map);
            Assert.False(TownIntake.CropStanding(town), "a stray plant outside any field is not a harvest coming");

            var field = new Zone_Growing { plantDefToGrow = potato };
            map.zoneManager.RegisterZone(field);
            map.zoneManager.AddCell(field, cell);
            Assert.True(TownIntake.CropStanding(town));
            Assert.Equal(TownIntake.StayChance(0f, true), TownIntake.WandererStayChance(town));
        }

        [Fact]
        public void A_watched_town_is_told_why_the_wanderer_moved_on()
        {
            (CoreWorld world, Settlement town) = Town("intake-letter", 4, 0);
            town.EnterMap(world);
            Find.God.Attention.Focus(town);
            int passedBefore = Worker.PassedThrough;

            for (int i = 0; i < 20 && Worker.PassedThrough == passedBefore; i++)
            {
                Find.TickManager.DebugSetTicksGame(3000 * (i + 1));
                Wanderer.Worker.TryExecute(Onto(town));
            }

            Assert.True(Worker.PassedThrough > passedBefore);
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "A wanderer moves on");
            Assert.Contains("nothing put by", letter.text);
            Assert.Contains("went on down the road", letter.text);
        }

        [Fact]
        public void An_unwatched_town_keeps_the_passing_in_its_chronicle_without_a_letter()
        {
            (_, Settlement town) = Town("intake-quiet", 4, 0);

            Fire(town, 10);

            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "A wanderer moves on");
            Assert.Contains(Find.Storyteller.Chronicle, e => (e.incidentDefName ?? "").Contains("did not stay"));
        }
    }
}
