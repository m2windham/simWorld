using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Outlaws steal from a small town by night instead of attacking it (<see cref="OutlawNightTheft"/>; Doug, Dec 28:
    /// night theft instead of attacks against towns under about 15 people). Frontier homesteads lost stores and stock
    /// to thieves far more often than they were stormed. Expectations read the constants the code uses.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawNightTheftTests : ContentTestBase
    {
        public OutlawNightTheftTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static IEnumerable<string> Chronicle() => Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        /// <summary>A stocked town of <paramref name="people"/> living townspeople.</summary>
        private static ChoicePose Town(int people, string seed = "1")
        {
            ChoicePose pose = ChoicePose.New(seed);
            FoundingProvisionTestUtil.TakeOut(pose.Home);
            List<Pawn> living = pose.Home.Citizens.Where(p => !p.Dead).ToList();
            for (int i = people; i < living.Count; i++) pose.Home.RemoveCitizen(living[i], Departure.Left);
            while (OutlawNightTheft.People(pose.Home) < people) pose.Home.AddCitizen(NewHuman("Townsman" + OutlawNightTheft.People(pose.Home)));
            pose.Home.AddStore(Meal, 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            Assert.Equal(people, OutlawNightTheft.People(pose.Home));
            return pose;
        }

        private static void ToOutlawSeason(ChoicePose pose)
        {
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();
        }

        private static float FoodHeld(Settlement town) =>
            Meal.ingestible!.nutrition * town.StoreCountOf(Meal);

        /// <summary>Fires the raid incident until outlaws come; false when none came in 60 tries.</summary>
        private static bool OutlawsCome(ChoicePose pose)
        {
            for (int i = 0; i < 60; i++)
            {
                if (Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f }) && Worker.LastOutlaws) return true;
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay / 4);
            }
            return false;
        }

        [Fact]
        public void A_town_of_eight_meets_thieves_in_the_night_not_an_attack()
        {
            ChoicePose pose = Town(8);
            Assert.True(OutlawNightTheft.StealsAtNight(pose.Home));
            ToOutlawSeason(pose);
            Find.LetterStack = new LetterStack();
            int deathsBefore = Find.Storyteller.deaths.Total;
            float foodBefore = FoodHeld(pose.Home);
            float cap = OutlawNightTheft.FoodCap(pose.Home);

            Assert.True(OutlawsCome(pose), "no outlaws came to the small town in 60 tries");

            OutlawNightTheft.Theft theft = Assert.IsType<OutlawNightTheft.Theft>(Worker.LastNightTheft);
            Assert.Null(Worker.LastRaidPawns);
            Assert.Null(Worker.LastRaidOutcome);
            Assert.Null(Worker.LastWarned);
            Assert.Null(Worker.LastRoadRobbery);

            // Nobody is hurt or killed.
            Assert.Equal(8, OutlawNightTheft.People(pose.Home));
            Assert.Equal(deathsBefore, Find.Storyteller.deaths.Total);
            Assert.All(pose.Home.Citizens, p => Assert.False(p.Dead));

            // A bounded take: something, never past a couple of days of the town's eating or a quarter of the store.
            Assert.True(theft.Nutrition > 0f, "the thieves took food");
            Assert.True(theft.Nutrition <= cap + 1e-3f, "no more than the cap");
            Assert.True(theft.Nutrition <= OutlawNightTheft.MaxTownDays * 8 * PunitiveStrike.NutritionPerHeadPerDay + 1e-3f);
            Assert.Equal(foodBefore - theft.Nutrition, FoodHeld(pose.Home), 3);
            Assert.Equal(theft.Band * OutlawRoads.SilverPerRobber, theft.Silver);

            // The band has got away with it: it is loose, and every answer short of a fight is open.
            Assert.True(Boldness.BandLoose);
            Assert.Null(OutlawDealings.PayRefusal(pose.Home));
            Assert.Null(OutlawDealings.PardonRefusal(pose.Home));
            Assert.Null(Find.Storyteller.raidAftermath.Watch.PostRefusal(pose.Home, RoadWatch.SizeFor(theft.Band)));
            Assert.Contains(Find.QuestManager.QuestsListForReading, q => q.PartsListForReading.Any(p => p is QuestPart_OutlawPosse));

            // The town is told what was taken, and the chronicle keeps it as a theft.
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Thieves in the night");
            Assert.Contains(OutlawNightTheft.Lost(theft), letter.text);
            Assert.Contains("Nobody was hurt", letter.text);
            Assert.Contains(Chronicle(), l => l.StartsWith(OutlawNightTheft.ChroniclePrefix) && l.Contains(OutlawNightTheft.Lost(theft)));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Outlaws on the road");

            // What the player reads about the band says it steals by night, not that it will attack.
            string line = OutlawDealings.Line(pose.Home);
            Assert.Contains("by night", line);
            Assert.DoesNotContain("attack the town", line);
            Assert.False(OutlawNightTheft.AttacksTown(pose.Home, OutlawDealings.Band()));
        }

        [Fact]
        public void A_town_of_twenty_is_not_stolen_from_and_meets_the_band_as_before()
        {
            ChoicePose pose = Town(20);
            Assert.False(OutlawNightTheft.StealsAtNight(pose.Home));
            ToOutlawSeason(pose);
            Find.LetterStack = new LetterStack();

            Assert.True(OutlawsCome(pose), "no outlaws came to the town of twenty in 60 tries");

            Assert.Null(Worker.LastNightTheft);
            Assert.True(Worker.LastRaidPawns != null || Worker.LastWarned != null || Worker.LastRoadRobbery != null,
                "the band came at the town, was seen coming, or kept to the roads");
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Thieves in the night");
            Assert.DoesNotContain(Chronicle(), l => l.StartsWith(OutlawNightTheft.ChroniclePrefix));
        }

        [Fact]
        public void A_lean_town_keeps_most_of_what_it_has()
        {
            ChoicePose pose = Town(8);
            pose.Home.AddStore(Meal, -pose.Home.StoreCountOf(Meal));
            pose.Home.AddStore(Meal, 20);
            float before = FoodHeld(pose.Home);

            OutlawNightTheft.Theft theft = OutlawNightTheft.Steal(pose.Home, OutlawBand.MinBand, OutlawBand.GetOrMake());

            Assert.True(theft.Nutrition <= OutlawNightTheft.MaxShareOfStores * before + 1e-3f);
            Assert.True(FoodHeld(pose.Home) >= (1f - OutlawNightTheft.MaxShareOfStores) * before - 1e-3f);
        }

        [Fact]
        public void Thieves_drive_off_a_few_head_of_livestock_and_the_letter_names_them()
        {
            ChoicePose pose = Town(8);
            CoreMap map = pose.Home.EnterMap(pose.World);
            IntVec3 cell = pose.Home.Citizens.First(p => p.Spawned).Position;
            const int herd = 6;
            for (int i = 0; i < herd; i++)
            {
                var ox = new Pawn(DefDatabase<ThingDef>.GetNamed("Muffalo"), "Muffalo") { faction = pose.Player };
                GenSpawn.Spawn(ox, cell, map);
            }
            Assert.Equal(herd, RaidSpoils.LivestockCount(map, pose.Player));

            OutlawNightTheft.Theft theft = OutlawNightTheft.Steal(pose.Home, OutlawBand.MinBand, OutlawBand.GetOrMake());

            int heads = System.Math.Min(OutlawBand.MinBand, herd / OutlawNightTheft.HerdPerHeadTaken);
            Assert.Equal(heads, theft.Livestock.Count);
            Assert.Equal(herd - heads, RaidSpoils.LivestockCount(map, pose.Player));
            string lost = OutlawNightTheft.Lost(theft);
            Assert.Contains(heads + " woolly oxen", lost);
            Letter letter = Find.LetterStack.LettersListForReading.Last(l => l.label == "Thieves in the night");
            Assert.Contains(lost, letter.text);
        }

        [Fact]
        public void What_was_stolen_reads_in_plain_words()
        {
            float perDay = PunitiveStrike.NutritionPerHeadPerDay;
            var none = new List<(string, string)>();
            Assert.Equal("", OutlawNightTheft.Lost(new OutlawNightTheft.Theft(3, 0f, 0, none)));
            Assert.Equal("36 silver", OutlawNightTheft.Lost(new OutlawNightTheft.Theft(3, 0f, 36, none)));
            Assert.Equal("a woolly ox, about 6 days of one person's food and 36 silver",
                OutlawNightTheft.Lost(new OutlawNightTheft.Theft(3, 6f * perDay, 36, new List<(string, string)> { ("woolly ox", "woolly oxen") })));
            Assert.Equal("an alpaca and 2 woolly oxen",
                OutlawNightTheft.Lost(new OutlawNightTheft.Theft(3, 0f, 0, new List<(string, string)>
                    { ("woolly ox", "woolly oxen"), ("alpaca", "alpacas"), ("woolly ox", "woolly oxen") })));
        }

        [Fact]
        public void A_watch_on_the_roads_turns_thieves_back_with_nothing_taken()
        {
            ChoicePose pose = Town(8);
            ToOutlawSeason(pose);
            RoadWatch watch = Find.Storyteller.raidAftermath.Watch;
            Assert.True(watch.Post(pose.Home, RoadWatch.MinWatch));
            int meals = pose.Home.StoreCountOf(Meal);

            bool turned = false;
            for (int i = 0; i < 20 && !turned; i++)
            {
                turned = watch.TryTurnBack(pose.Home, OutlawBand.MinBand, atNight: true);
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
            }

            Assert.True(turned, "a watch of two never turned three thieves back in 20 tries");
            Assert.Equal(meals, pose.Home.StoreCountOf(Meal));
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "The watch turned the thieves back");
            string line = Chronicle().Last(l => l.StartsWith(OutlawNightTheft.ChroniclePrefix));
            Assert.True(OutlawNightTheft.CountsAsRobbery(line), "a theft turned back is no raid met");
        }

        [Fact]
        public void A_night_theft_is_not_counted_as_a_raid_met()
        {
            Find.LetterStack = new LetterStack();
            Find.Storyteller.seasonDispatch.SeasonTick(null);
            // A theft fires the raid incident too: its chronicle line, then the firing.
            Find.Storyteller.RecordChronicle(OutlawNightTheft.ChroniclePrefix + "a band of 3 outlaws stole into Bramblemarsh by night.");
            Find.Storyteller.RecordChronicle("RaidEnemy");
            // A real raid.
            Find.Storyteller.RecordChronicle("RaidEnemy");

            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            Find.TickManager.DebugSetTicksGame((quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick + 1);
            Find.Storyteller.seasonDispatch.SeasonTick(null);

            Letter dispatch = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.Contains("1 raid met", dispatch.text);
            Assert.DoesNotContain("2 raids", dispatch.text);
        }
    }
}
