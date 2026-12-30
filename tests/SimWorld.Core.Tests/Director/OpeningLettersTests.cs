using System.Linq;

using SimWorld.Conditions;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using Letter = global::SimWorld.Letters.Letter;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 86 and 93: the opening teaches before it punishes. The founding council says what the band has to eat
    /// and how long to the first harvest before any stores letter can; a spell of weather says what our people do about
    /// it and the lever, if any; a common sickness says what it is; and an omen is chronicled as the omen it was, not as a
    /// quest offered.
    /// </summary>
    public class OpeningLettersTests : ContentTestBase
    {
        public OpeningLettersTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static Game NewOpenGame(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            GodCommands.OpenSettlement(game.CivilizationTarget.Seat!.tile);
            return game;
        }

        private static Letter Only(string label) =>
            Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == label);

        // ---- 86: food before the first stores letter ----

        [Fact]
        public void The_first_council_says_what_the_band_has_to_eat_and_how_long_to_the_harvest()
        {
            Game game = NewOpenGame("opening-food");
            OfficeManager.ReconcileWorld(Find.World!);
            var lessons = new FirstLessons();
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter council = Only(FirstLessons.FoundingLabel);
            Settlement seat = game.CivilizationTarget.Seat!;
            string? food = FirstLessons.FoodAhead(seat);
            Assert.NotNull(food);
            Assert.Contains(food!, council.text);
            Assert.Contains("in store for " + seat.Citizens.Count(p => !p.Dead) + " mouths", food);
            // Either the harvest's distance or that nothing ripens yet: the stores letters' own two cases.
            Assert.True(food.Contains("can first be cut in") || food.Contains("Nothing will ripen"), food);
        }

        [Fact]
        public void The_food_line_says_the_stores_last_only_when_they_do()
        {
            Game game = NewOpenGame("opening-food-holds");
            Settlement seat = game.CivilizationTarget.Seat!;
            global::SimWorld.Map.Map map = seat.InteriorMap!;
            float burn = global::SimWorld.AI.HuntingInitiative.NutritionEatenPerDay(seat, map);
            float days = global::SimWorld.AI.HuntingInitiative.NutritionAvailable(seat, map) / burn;
            float toHarvest = global::SimWorld.Building.HarvestCalendar.DaysToNextHarvest(map, global::SimWorld.Building.FarmingInitiative.CropFor(map),
                global::SimWorld.Weather.MapClimate.TryResolve(map));
            string food = FirstLessons.FoodAhead(seat)!;

            if (float.IsInfinity(toHarvest)) Assert.Contains("hunters and foragers", food);
            else if (days >= toHarvest * FirstLessons.FoodAheadMargin) Assert.Contains("the stores last until then", food);
            else if (days >= toHarvest) Assert.Contains("only just last", food);
            else
            {
                Assert.DoesNotContain("last until then", food);
                Assert.Contains("hunters and foragers", food);
            }
        }

        // ---- 86: weather letters name what is done and the lever ----

        [Fact]
        public void A_heat_wave_letter_says_what_our_people_do_and_names_the_roof_edict_for_an_unhoused_band()
        {
            Game game = NewOpenGame("opening-heat");
            Assert.True(ConditionIncidentDefOf.HeatWave.Worker.TryExecute(new IncidentParms { target = game.CivilizationTarget, forced = true }));

            Letter letter = Only(GameConditionDefOf.HeatWave.LabelCap);
            Assert.StartsWith(GameConditionDefOf.HeatWave.description!, letter.text);
            string advice = letter.text.Substring(GameConditionDefOf.HeatWave.description!.Length);
            Assert.Contains("small children cool", advice);
            Assert.True(advice.Contains("Nobody has a roof yet") || advice.Contains("without a roof"), advice);
            Assert.Contains("puts building first", advice);
        }

        [Fact]
        public void The_roof_edict_is_not_named_when_it_cannot_be_issued()
        {
            Game game = NewOpenGame("opening-cold");
            Assert.True(GodCommands.IssueEdict("RaiseTheRoofs").Changed);
            Assert.True(ConditionIncidentDefOf.ColdSnap.Worker.TryExecute(new IncidentParms { target = game.CivilizationTarget, forced = true }));

            Letter letter = Only(GameConditionDefOf.ColdSnap.LabelCap);
            Assert.Contains("kept in out of the frost", letter.text);
            Assert.DoesNotContain("puts building first", letter.text);
        }

        [Fact]
        public void A_dry_thunderstorm_letter_says_a_roof_stops_lightning_and_who_fights_the_fires()
        {
            Game game = NewOpenGame("opening-storm");
            Assert.True(ConditionIncidentDefOf.Flashstorm.Worker.TryExecute(new IncidentParms { target = game.CivilizationTarget, forced = true }));

            Letter letter = Only(GameConditionDefOf.Flashstorm.LabelCap);
            Assert.Contains("roof", letter.text);
            Assert.Contains("beaten out", letter.text);
        }

        // ---- 86: a sickness letter says what the sickness is ----

        [Fact]
        public void Every_sickness_the_storyteller_can_send_says_what_it_is()
        {
            var missing = DefDatabase<IncidentDef>.AllDefsListForReading
                .Where(i => i.diseaseIncident != null && string.IsNullOrWhiteSpace(i.diseaseIncident.description))
                .Select(i => i.defName + " -> " + i.diseaseIncident!.defName)
                .ToList();
            Assert.Empty(missing);
        }

        // ---- 93: an omen is not a quest offered ----

        [Fact]
        public void An_omen_goes_into_the_chronicle_as_its_sign_and_not_as_a_quest_offered()
        {
            Game game = NewOpenGame("opening-omen");
            int now = Find.TickManager.TicksGame;
            QuestScriptDef omen = DefDatabase<QuestScriptDef>.GetNamed("Quest_Omen");
            // Every other script has just fired, so the draw can only be the omen.
            foreach (QuestScriptDef d in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                if (d != omen) Find.QuestManager.Notify_QuestScriptFired(d, now);
            }
            int before = Find.Storyteller.Chronicle.Count;
            IncidentDef give = DefDatabase<IncidentDef>.GetNamed("GiveQuest_Random");
            Assert.True(give.Worker.TryExecute(new IncidentParms { target = game.CivilizationTarget, points = 10f, forced = true }));

            var lines = Find.Storyteller.Chronicle.Skip(before).Select(c => c.incidentDefName ?? "").ToList();
            Assert.DoesNotContain(lines, l => l.StartsWith("Quest offered", System.StringComparison.Ordinal));
            string line = Assert.Single(lines, l => l.StartsWith(QuestPart_Omen.OmenCategory + ": ", System.StringComparison.Ordinal));
            Assert.True(line.EndsWith("read as an ill sign.", System.StringComparison.Ordinal) || line.EndsWith("read as a good sign.", System.StringComparison.Ordinal), line);
            Assert.Contains(QuestPart_Omen.OmenCategory, MomentCurator.RoutineCategories);
        }
    }
}
