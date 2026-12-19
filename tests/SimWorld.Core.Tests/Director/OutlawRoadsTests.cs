using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Outlaws keep to the roads when the town is too strong to rob at home, and the town may send a posse after
    /// them (<see cref="OutlawRoads"/>, <see cref="QuestPart_OutlawPosse"/>; round 4 engagement review). The fourth
    /// blind playtest found the late game's dullest stretch was four or five outlaws walking into a town of forty-five
    /// fighters every few weeks and dying to a man. Highwaymen robbed the roads, not the town; the town answered with
    /// a posse that took men from their work and often came home with nothing.
    ///
    /// <para/>Expectations read the constants the code uses, never a tuned literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawRoadsTests : ContentTestBase
    {
        public OutlawRoadsTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static IEnumerable<string> Chronicle() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        private static List<Quest> Posses() =>
            Find.QuestManager.QuestsListForReading.Where(q => q.PartsListForReading.Any(p => p is QuestPart_OutlawPosse)).ToList();

        private static QuestPart_OutlawPosse Part(Quest quest) =>
            Assert.IsType<QuestPart_OutlawPosse>(quest.PartsListForReading.Single(p => p is QuestPart_OutlawPosse));

        /// <summary>A town with a well-stocked store and a market purse.</summary>
        private static ChoicePose Stocked(string seed = "1")
        {
            ChoicePose pose = ChoicePose.New(seed);
            pose.Home.AddStore(Meal, 600);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            return pose;
        }

        /// <summary>A posse with fixed terms, so a test can try one hunt against another.</summary>
        private static (Quest Quest, QuestPart_OutlawPosse Part) Fixed(ChoicePose pose, int seed, int band = 3)
        {
            var part = new QuestPart_OutlawPosse
            {
                band = band,
                count = QuestPart_OutlawPosse.RidersFor(band),
                seed = seed,
                homeName = pose.Home.name,
                homeTile = pose.Home.tile,
                inSignal = "Posse.Initiate",
            };
            var quest = new Quest { id = 9100 + seed, root = OutlawPosseQuestDefOf.Quest_OutlawPosse, initiateSignal = "Posse.Initiate" };
            quest.AddPart(part);
            quest.appearanceTick = Find.TickManager.TicksGame;
            Find.QuestManager.Add(quest);
            return (quest, part);
        }

        private static void Return(Quest quest, QuestPart_OutlawPosse part)
        {
            Find.TickManager.DebugSetTicksGame(part.returnTick);
            quest.QuestTick();
        }

        /// <summary>Past the outlaws' first day and into the raiding season.</summary>
        private static void ToOutlawSeason(ChoicePose pose)
        {
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();
        }

        /// <summary>The first seed, from 1, whose hunt out of a town <paramref name="make"/> builds comes back with
        /// <paramref name="wanted"/>. Every try departs at the same tick, as the test's own hunt will.</summary>
        private static int SeedFor(PosseOutcome wanted, Func<ChoicePose> make)
        {
            ChoicePose pose = make();
            int start = Find.TickManager.TicksGame;
            for (int seed = 1; seed < 200; seed++)
            {
                Find.TickManager.DebugSetTicksGame(start);
                (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, seed);
                quest.Accept();
                Return(quest, part);
                if (part.outcome == wanted) return seed;
            }
            throw new InvalidOperationException("no seed under 200 came back " + wanted);
        }

        // ---- who keeps to the roads ----

        [Fact]
        public void A_band_keeps_to_the_roads_only_when_the_town_outnumbers_it_enough()
        {
            ChoicePose pose = ChoicePose.New();
            int fighters = PunitiveStrike.AbleFighters(pose.Home).Count;
            int most = (int)Math.Floor(fighters / OutlawRoads.OutnumberedBy);
            Assert.True(most >= 1, "the founding band should outnumber a single robber");

            Assert.True(OutlawRoads.KeepToTheRoads(pose.Home, most));
            Assert.False(OutlawRoads.KeepToTheRoads(pose.Home, most + 1));
            Assert.False(OutlawRoads.KeepToTheRoads(pose.Home, OutlawBand.MaxBand));
        }

        [Fact]
        public void A_big_town_is_robbed_on_the_road_not_raided()
        {
            ChoicePose pose = Stocked();
            for (int i = 0; i < 70; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            ToOutlawSeason(pose);
            Find.LetterStack = new LetterStack();

            bool robbed = false;
            for (int i = 0; i < 60 && !robbed; i++)
            {
                if (Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f }) && Worker.LastOutlaws)
                {
                    Assert.NotNull(Worker.LastRoadRobbery);
                    Assert.Null(Worker.LastRaidPawns);
                    Assert.True(OutlawRoads.KeepToTheRoads(pose.Home, Worker.LastRoadRobbery!.Value.Band));
                    Assert.Null(Worker.LastRaidOutcome);
                    robbed = true;
                }
                else
                {
                    Assert.Null(Worker.LastRoadRobbery);
                }
            }
            Assert.True(robbed, "no outlaw band came to the big town in 60 tries");
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Outlaws on the road");
            Assert.Single(Posses());
        }

        // ---- the robbery ----

        [Fact]
        public void A_robbery_takes_what_the_band_can_carry_and_tells_the_town()
        {
            ChoicePose pose = Stocked();
            const int band = 3;
            int mealsBefore = pose.Home.StoreCountOf(Meal);
            int silverBefore = pose.Home.StoreCountOf(EconomyThingDefOf.Silver!);

            OutlawRoads.Robbery robbery = OutlawRoads.Rob(pose.Home, band);

            float wanted = band * OutlawRoads.DaysOfFoodPerRobber * PunitiveStrike.NutritionPerHeadPerDay;
            float meal = Meal.ingestible!.nutrition;
            Assert.True(robbery.Nutrition >= wanted - 0.001f, "the band takes what it came for");
            Assert.True(robbery.Nutrition < wanted + meal + 0.001f, "and no more than one meal over");
            Assert.Equal(band, robbery.Band);
            Assert.Equal(band * OutlawRoads.SilverPerRobber, robbery.Silver);
            Assert.Equal(silverBefore - robbery.Silver, pose.Home.StoreCountOf(EconomyThingDefOf.Silver!));
            Assert.True(pose.Home.StoreCountOf(Meal) <= mealsBefore, "food leaves the stores, never arrives");

            Letter letter = Find.LetterStack.LettersListForReading.First(l => l.label == "Outlaws on the road");
            Assert.Contains("A band of about " + band + " outlaws", letter.text);
            Assert.Contains(OutlawRoads.Lost(robbery), letter.text);
            Assert.Contains(Chronicle(), l => l.StartsWith(OutlawRoads.ChroniclePrefix) && l.Contains("robbed the carts"));
        }

        [Fact]
        public void What_was_taken_is_told_against_the_whole_town_s_eating()
        {
            float perDay = PunitiveStrike.NutritionPerHeadPerDay;
            Assert.Equal(", less than a day's eating for the town", OutlawRoads.TownShare(new OutlawRoads.Robbery(5, 60f * perDay, 0), 70));
            Assert.Equal(", about 1 day's eating for the town", OutlawRoads.TownShare(new OutlawRoads.Robbery(5, 30f * perDay, 0), 26));
            Assert.Equal(", about 3 days' eating for the town", OutlawRoads.TownShare(new OutlawRoads.Robbery(5, 30f * perDay, 0), 10));
            Assert.Equal("", OutlawRoads.TownShare(new OutlawRoads.Robbery(5, 0f, 40), 26));
            Assert.Equal("", OutlawRoads.TownShare(new OutlawRoads.Robbery(5, 30f * perDay, 0), 0));
        }

        [Fact]
        public void The_robbery_letter_says_what_the_loss_means_to_the_town()
        {
            ChoicePose pose = Stocked();
            OutlawRoads.Robbery robbery = OutlawRoads.Rob(pose.Home, 5);
            Assert.True(robbery.PersonDays > 1f && pose.Home.TotalPopulation > 0, "the pose has food and people");
            Letter letter = Find.LetterStack.LettersListForReading.First(l => l.label == "Outlaws on the road");
            Assert.Contains(OutlawRoads.Lost(robbery) + OutlawRoads.TownShare(robbery, pose.Home.TotalPopulation), letter.text);
            Assert.Contains("eating for the town", letter.text);
        }

        [Fact]
        public void A_robbery_never_takes_more_silver_than_the_town_has()
        {
            ChoicePose pose = ChoicePose.New();
            ThingDef silver = EconomyThingDefOf.Silver!;
            pose.Home.AddStore(silver, -pose.Home.StoreCountOf(silver));
            pose.Home.AddStore(silver, 5);

            OutlawRoads.Robbery robbery = OutlawRoads.Rob(pose.Home, 4);

            Assert.Equal(5, robbery.Silver);
            Assert.Equal(0, pose.Home.StoreCountOf(silver));
        }

        [Fact]
        public void What_was_lost_reads_in_days_of_food_and_silver()
        {
            float perDay = PunitiveStrike.NutritionPerHeadPerDay;
            Assert.Equal("about 18 days of one person's food and 36 silver", OutlawRoads.Lost(new OutlawRoads.Robbery(3, 18f * perDay, 36)));
            Assert.Equal("about 1 day of one person's food", OutlawRoads.Lost(new OutlawRoads.Robbery(3, perDay, 0)));
            Assert.Equal("12 silver", OutlawRoads.Lost(new OutlawRoads.Robbery(3, 0f, 12)));
            Assert.Equal("", OutlawRoads.Lost(new OutlawRoads.Robbery(3, 0f, 0)));
        }

        // ---- the posse offer ----

        [Fact]
        public void A_robbery_offers_one_posse_and_no_second_while_it_waits()
        {
            ChoicePose pose = Stocked();

            OutlawRoads.Rob(pose.Home, 3);
            OutlawRoads.Rob(pose.Home, 3);

            Quest quest = Assert.Single(Posses());
            Assert.Equal(QuestState.NotYetAccepted, quest.State);
            Assert.True(OutlawRoads.PosseOpen());
            QuestPart_OutlawPosse part = Part(quest);
            Assert.Equal(3, part.band);
            Assert.Equal(QuestPart_OutlawPosse.RidersFor(3), part.count);
            Assert.Equal(pose.Home.name, part.homeName);
            Assert.Contains(Chronicle(), l => l.StartsWith("Quest offered: "));
        }

        [Fact]
        public void The_offer_names_the_hands_the_days_the_chance_and_what_refusing_leaves()
        {
            ChoicePose pose = Stocked();
            OutlawRoads.Rob(pose.Home, 3);
            Quest quest = Posses().Single();
            QuestPart_OutlawPosse part = Part(quest);

            string offer = QuestOfferText.For(quest);

            Assert.Contains(part.count + " of your best fighters for about " + QuestPart_OutlawPosse.Days + " days", offer);
            Assert.Contains("neither work nor keep watch at home", offer);
            Assert.Contains("band of about 3", offer);
            Assert.Contains(QuestPart_OutlawPosse.ClearDays + " days", offer);
            Assert.Contains("times in 10", offer);
            Assert.Contains("about half come back hurt", offer);
            Assert.Contains("the band stays loose", offer);
            Assert.Equal(0, QuestOfferTerms.SilverDemanded(quest));
        }

        [Fact]
        public void The_chance_of_finding_the_band_grows_with_the_posse_and_stops_at_its_ceiling()
        {
            Assert.Equal(QuestPart_OutlawPosse.BaseFindChance, QuestPart_OutlawPosse.FindChance(QuestPart_OutlawPosse.MinRiders), 5);
            Assert.True(QuestPart_OutlawPosse.FindChance(QuestPart_OutlawPosse.MaxRiders)
                > QuestPart_OutlawPosse.FindChance(QuestPart_OutlawPosse.MinRiders));
            Assert.Equal(QuestPart_OutlawPosse.MaxFindChance, QuestPart_OutlawPosse.FindChance(1000), 5);
            Assert.Equal(QuestPart_OutlawPosse.MinRiders, QuestPart_OutlawPosse.RidersFor(1));
            Assert.Equal(QuestPart_OutlawPosse.MaxRiders, QuestPart_OutlawPosse.RidersFor(OutlawBand.MaxBand));
        }

        // ---- the hunt ----

        [Fact]
        public void Accepting_sends_the_best_fighters_away_and_they_come_back()
        {
            ChoicePose pose = Stocked();
            (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, 7);
            List<int> best = PunitiveStrike.AbleFighters(pose.Home).Take(part.count).Select(p => p.thingIDNumber).ToList();

            quest.Accept();

            Assert.True(part.Away);
            Assert.Equal(best, part.memberIds);
            List<Pawn> gone = part.memberIds.Select(id => pose.Home.Citizens.Single(p => p.thingIDNumber == id)).ToList();
            Assert.All(gone, p => Assert.True(p.Suspended, p.Label + " should be away"));
            Letter sent = Find.LetterStack.LettersListForReading.Last();
            Assert.Equal("A posse rides out", sent.label);
            Assert.All(gone, p => Assert.Contains(p.Label, sent.text));

            Find.TickManager.DebugSetTicksGame(part.returnTick - 1);
            quest.QuestTick();
            Assert.True(part.Away);

            Return(quest, part);

            Assert.False(part.Away);
            Assert.NotEqual(PosseOutcome.Pending, part.outcome);
            Assert.All(gone.Where(p => !p.Dead), p => Assert.False(p.Suspended));
            Assert.NotEqual(QuestState.Ongoing, quest.State);
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_OutlawPosse.ChroniclePrefix) && l.Contains("rode out"));
        }

        [Fact]
        public void A_posse_that_breaks_the_band_clears_the_roads_for_a_while()
        {
            int seed = SeedFor(PosseOutcome.Broke, () => ChoicePose.New());
            ChoicePose pose = ChoicePose.New();
            (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, seed);
            quest.Accept();
            Return(quest, part);

            Assert.Equal(PosseOutcome.Broke, part.outcome);
            Assert.Equal(QuestState.EndedSuccess, quest.State);
            int now = Find.TickManager.TicksGame;
            Assert.True(OutlawRoads.Cleared(now));
            Assert.True(OutlawRoads.Cleared(now + QuestPart_OutlawPosse.ClearDays * GenDate.TicksPerDay - 1));
            Assert.False(OutlawRoads.Cleared(now + QuestPart_OutlawPosse.ClearDays * GenDate.TicksPerDay));
            Assert.Equal("The posse broke the outlaws", Find.LetterStack.LettersListForReading.Last().label);
        }

        [Fact]
        public void While_the_roads_are_clear_no_outlaws_come()
        {
            ChoicePose Big()
            {
                ChoicePose made = Stocked();
                for (int i = 0; i < 70; i++) made.Home.AddCitizen(NewHuman("Townsman" + i));
                ToOutlawSeason(made);
                return made;
            }
            int seed = SeedFor(PosseOutcome.Broke, Big);
            ChoicePose pose = Big();
            (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, seed);
            quest.Accept();
            Return(quest, part);
            Assert.Equal(PosseOutcome.Broke, part.outcome);
            Assert.True(OutlawRoads.Cleared(Find.TickManager.TicksGame), "the season opened before the roads filled again");

            for (int i = 0; i < 40; i++)
            {
                Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 300f });
                Assert.False(Worker.LastOutlaws);
                Assert.Null(Worker.LastRoadRobbery);
            }
        }

        [Fact]
        public void A_posse_that_comes_back_empty_leaves_the_roads_open()
        {
            int seed = SeedFor(PosseOutcome.NotFound, () => ChoicePose.New());
            ChoicePose pose = ChoicePose.New();
            (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, seed);
            quest.Accept();
            Return(quest, part);

            Assert.Equal(PosseOutcome.NotFound, part.outcome);
            Assert.False(OutlawRoads.Cleared(Find.TickManager.TicksGame));
            Assert.Contains("found no trace", Find.LetterStack.LettersListForReading.Last().text);
        }

        [Fact]
        public void The_same_hunt_sends_the_same_riders_and_comes_back_the_same()
        {
            (List<int> Riders, PosseOutcome Outcome, int Hurt) Run()
            {
                ChoicePose pose = ChoicePose.New("7");
                (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, 4242);
                quest.Accept();
                List<int> riders = part.memberIds.ToList();
                Return(quest, part);
                return (riders, part.outcome, part.woundedNames.Count);
            }

            var a = Run();
            var b = Run();

            Assert.Equal(a.Riders, b.Riders);
            Assert.Equal(a.Outcome, b.Outcome);
            Assert.Equal(a.Hurt, b.Hurt);
        }

        [Fact]
        public void Refusing_sends_nobody_and_the_band_stays_loose()
        {
            ChoicePose pose = Stocked();
            OutlawRoads.Rob(pose.Home, 3);
            Quest quest = Posses().Single();
            int able = PunitiveStrike.AbleFighters(pose.Home).Count;

            quest.Reject();

            Assert.Equal(able, PunitiveStrike.AbleFighters(pose.Home).Count);
            Assert.Empty(Part(quest).memberIds);
            Assert.False(OutlawRoads.PosseOpen());
            Assert.False(OutlawRoads.Cleared(Find.TickManager.TicksGame));
            Assert.Contains(Chronicle(), l => l.StartsWith(QuestPart_OutlawPosse.ChroniclePrefix) && l.Contains("nobody rode out"));
        }

        // ---- Scribe ----

        [Fact]
        public void Scribe_round_trip_mid_hunt_keeps_the_riders_away_and_they_still_come_home()
        {
            ChoicePose pose = Stocked();
            OutlawRoads.Rob(pose.Home, 3);
            Quest quest = Posses().Single();
            QuestPart_OutlawPosse part = Part(quest);
            quest.Accept();
            Find.TickManager.DebugSetTicksGame(part.departTick + (part.returnTick - part.departTick) / 2);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Quest again = loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id);
            QuestPart_OutlawPosse back = Part(again);
            Assert.Equal(QuestState.Ongoing, again.State);
            Assert.True(back.Away);
            Assert.Equal(part.band, back.band);
            Assert.Equal(part.count, back.count);
            Assert.Equal(part.seed, back.seed);
            Assert.Equal(part.memberIds, back.memberIds);
            Assert.Equal(part.memberNames, back.memberNames);
            Assert.Equal(part.returnTick, back.returnTick);
            Assert.Equal(part.homeName, back.homeName);

            Settlement home = loaded.World!.Settlements.Single(s => s.tile == pose.Home.tile);
            List<Pawn> away = back.memberIds.Select(id => home.Citizens.Single(p => p.thingIDNumber == id)).ToList();
            Assert.All(away, p => Assert.True(p.Suspended));

            Return(again, back);
            Assert.NotEqual(PosseOutcome.Pending, back.outcome);
            Assert.All(away.Where(p => !p.Dead), p => Assert.False(p.Suspended));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_roads_clear()
        {
            int seed = SeedFor(PosseOutcome.Broke, () => ChoicePose.New());
            ChoicePose pose = ChoicePose.New();
            (Quest quest, QuestPart_OutlawPosse part) = Fixed(pose, seed);
            quest.Accept();
            Return(quest, part);

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            QuestPart_OutlawPosse back = Part(loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id));
            Assert.Equal(PosseOutcome.Broke, back.outcome);
            Assert.Equal(part.clearedUntilTick, back.clearedUntilTick);
        }
    }
}
