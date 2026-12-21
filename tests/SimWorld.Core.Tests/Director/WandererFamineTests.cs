using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreWorld = SimWorld.World.World;
using TownIntake = global::SimWorld.Economy.TownIntake;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// <b>Nobody settles in a starving town</b> (<see cref="TownIntake.Starving"/>), whatever stands in its fields and
    /// whatever age it is in. Builder seed 99 took in four wanderers through a hundred and fifty days in which some of
    /// its people starved every day, each on the floor a standing crop gives; a foraging band took one in the day its
    /// fourteen were going without. Famine sent people onto the roads, never toward the hungry village.
    /// </summary>
    public class WandererFamineTests : ContentTestBase
    {
        public WandererFamineTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            NameUseChecker.Clear();
        }

        private static IncidentDef Wanderer => DefDatabase<IncidentDef>.GetNamed("WandererJoin");

        private static IncidentWorker_WandererJoin Worker => (IncidentWorker_WandererJoin)Wanderer.Worker;

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        private (CoreWorld world, Settlement town) Town(string seed, int citizens, int meals, bool farming)
        {
            if (farming)
            {
                foreach (ResearchProjectDef p in DefDatabase<EraDef>.GetNamed("SticksAndStones").Projects) SeedForSetup(p);
            }
            CoreWorld world = WorldGenerator.GenerateWorld(
                seed, 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "FamineWorld", 2, soloStart: true);
            Find.World = world;
            var taken = new HashSet<int>(world.worldObjects.Select(o => o.tile));
            int tile = Enumerable.Range(0, world.grid.TilesCount)
                .First(i => !world.grid.Tiles[i].WaterCovered && !taken.Contains(i));
            var home = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Home", "F_Home");
            world.factions.Add(home);
            var town = new Settlement(WorldObjectDefOf.Settlement, tile, home, "Hearth", 0);
            world.worldObjects.Add(town);
            for (int i = 0; i < citizens; i++) town.AddCitizen(NewHuman("Resident" + i));
            if (meals > 0) town.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), meals);
            return (world, town);
        }

        private static void Starve(Pawn p) => p.needs!.food!.CurLevel = 0f;

        private static IncidentParms Onto(Settlement town)
        {
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            return new IncidentParms { target = target };
        }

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
        public void A_town_is_starving_only_while_one_of_its_people_is()
        {
            (_, Settlement town) = Town("famine-read", 5, 0, farming: true);
            Assert.False(TownIntake.Starving(town));
            Starve(town.Citizens[2]);
            Assert.True(TownIntake.Starving(town));
            Assert.Equal(0f, TownIntake.WandererStayChance(town));
        }

        /// <summary>One person off their food in a town of thirty, a breakdown or a sickbed with the granary full, is
        /// not a hungry town; a tenth of them going without is (round 6 review, rusher seed 101, day 537).</summary>
        [Fact]
        public void One_hungry_person_in_a_large_town_is_not_a_famine_but_a_tenth_of_them_is()
        {
            (_, Settlement town) = Town("famine-share", 30, 0, farming: true);
            Starve(town.Citizens[0]);
            Starve(town.Citizens[1]);
            Assert.False(TownIntake.Starving(town));
            Starve(town.Citizens[2]);
            Assert.True(TownIntake.Starving(town));
        }

        /// <summary>A full granary in the ledger does not make a starving town one a stranger joins: the people at
        /// the gate are what the stranger sees.</summary>
        [Fact]
        public void A_farming_town_whose_people_are_starving_takes_nobody_in_whatever_it_holds()
        {
            (_, Settlement town) = Town("famine-farm", 5, 600, farming: true);
            Assert.Equal(1f, TownIntake.WandererStayChance(town));
            Starve(town.Citizens[0]);
            int passedBefore = Worker.PassedThrough;

            int joined = Fire(town, 10);

            Assert.Equal(0, joined);
            Assert.Equal(10, Worker.PassedThrough - passedBefore);
            Assert.Contains(Find.Storyteller.Chronicle, e => (e.incidentDefName ?? "").Contains("its people starving"));
        }

        [Fact]
        public void A_foraging_band_that_is_itself_starving_takes_nobody_in()
        {
            (_, Settlement town) = Town("famine-band", 5, 0, farming: false);
            Assert.True(TownIntake.ForagersShare());
            Assert.Equal(1f, TownIntake.WandererStayChance(town));
            Starve(town.Citizens[1]);

            Assert.Equal(0, Fire(town, 10));
        }

        [Fact]
        public void A_watched_town_is_told_the_wanderer_moved_on_because_its_people_are_hungry()
        {
            (CoreWorld world, Settlement town) = Town("famine-letter", 4, 0, farming: true);
            town.EnterMap(world);
            Find.God.Attention.Focus(town);
            Starve(town.Citizens[0]);

            Fire(town, 1);

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "A wanderer moves on");
            Assert.Contains("going without food", letter.text);
            Assert.DoesNotContain("food put by", letter.text);
        }
    }
}
