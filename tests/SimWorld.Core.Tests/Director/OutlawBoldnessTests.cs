using System;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Outlaws left loose grow bolder (<see cref="OutlawBoldness"/>; round 6 blind review). A town of 129 was robbed
    /// thirteen times by the same seven to ten outlaws whatever it did, so turning down the posse cost nothing.
    /// Banditry grew where nobody broke it: each robbery got away with, and each posse beaten off, makes the next band
    /// bigger, until it is big enough to come at the town itself. Expectations read the constants the code uses.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OutlawBoldnessTests : ContentTestBase
    {
        public OutlawBoldnessTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Meal => DefDatabase<ThingDef>.GetNamed("MealSimple");

        private static IncidentWorker_RaidEnemy Worker => (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        private static ChoicePose Stocked(string seed = "1")
        {
            ChoicePose pose = ChoicePose.New(seed);
            pose.Home.AddStore(Meal, 2000);
            pose.Home.AddStore(EconomyThingDefOf.Silver!, 500);
            return pose;
        }

        private static (Quest Quest, QuestPart_OutlawPosse Part) Posse(ChoicePose pose, int seed, int band)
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
            var quest = new Quest { id = 9300 + seed, root = OutlawPosseQuestDefOf.Quest_OutlawPosse, initiateSignal = "Posse.Initiate" };
            quest.AddPart(part);
            quest.appearanceTick = Find.TickManager.TicksGame;
            Find.QuestManager.Add(quest);
            return (quest, part);
        }

        /// <summary>Hunts with seed after seed until one comes back <paramref name="wanted"/>; returns that posse.</summary>
        private static QuestPart_OutlawPosse HuntUntil(ChoicePose pose, PosseOutcome wanted, int band)
        {
            int start = Find.TickManager.TicksGame;
            for (int seed = 1; seed < 200; seed++)
            {
                Find.TickManager.DebugSetTicksGame(start);
                (Quest quest, QuestPart_OutlawPosse part) = Posse(pose, seed, band);
                quest.Accept();
                Find.TickManager.DebugSetTicksGame(part.returnTick);
                quest.QuestTick();
                if (part.outcome == wanted) return part;
                // Every other outcome moves the count too; start each try from the same count.
                while (Boldness.LooseTurns > 0) Boldness.Notify_CameAtTown();
                Boldness.Notify_Robbed(band);
            }
            throw new InvalidOperationException("no seed under 200 came back " + wanted);
        }

        [Fact]
        public void Each_turn_left_loose_grows_the_next_band_up_to_a_ceiling()
        {
            var b = new OutlawBoldness();
            Assert.Equal(1f, b.Factor);
            b.Notify_Robbed(6);
            Assert.Equal(1f + OutlawBoldness.GrowthPerTurn, b.Factor, 3);
            for (int i = 0; i < 40; i++) b.Notify_Robbed(6);
            Assert.Equal(OutlawBoldness.MaxFactor, b.Factor, 3);
            Assert.Equal(6, b.FirstBand);
        }

        [Fact]
        public void A_broken_band_or_one_that_came_at_the_town_starts_the_count_again()
        {
            var b = new OutlawBoldness();
            b.Notify_Robbed(6);
            b.Notify_PosseBack(broke: false, beatenOff: true);
            Assert.Equal(2, b.LooseTurns);
            b.Notify_PosseBack(broke: false, beatenOff: false);
            Assert.Equal(2, b.LooseTurns);
            b.Notify_PosseBack(broke: true, beatenOff: false);
            Assert.Equal(0, b.LooseTurns);
            Assert.Equal(1f, b.Factor);

            b.Notify_Robbed(6);
            b.Notify_CameAtTown();
            Assert.Equal(0, b.LooseTurns);
            Assert.Equal(0, b.FirstBand);
        }

        [Fact]
        public void The_dozen_a_big_town_s_band_is_held_to_grows_and_a_small_town_s_share_does_not()
        {
            Assert.Equal(OutlawBand.MaxBand, OutlawBand.BandCap(200));
            Assert.Equal((int)Math.Round(OutlawBand.MaxBand * 2f), OutlawBand.BandCap(200, 2f));
            Assert.True(OutlawBand.BandCap(200, OutlawBoldness.MaxFactor) > OutlawBand.BandCap(200, 2f));
            // A town of thirty: the band is a fifth of it either way.
            Assert.Equal(OutlawBand.BandCap(30), OutlawBand.BandCap(30, OutlawBoldness.MaxFactor));
        }

        [Fact]
        public void A_posse_never_rides_out_fewer_than_a_grown_band()
        {
            Assert.Equal(QuestPart_OutlawPosse.MaxRiders, QuestPart_OutlawPosse.RidersFor(8));
            Assert.Equal(25, QuestPart_OutlawPosse.RidersFor(25));
        }

        [Fact]
        public void Each_robbery_is_counted_and_the_letter_says_how_the_band_has_grown()
        {
            ChoicePose pose = Stocked();
            OutlawRoads.Rob(pose.Home, 4);
            Assert.Equal(1, Boldness.LooseTurns);
            Letter first = Find.LetterStack.LettersListForReading.Last(l => l.label == "Outlaws on the road");
            Assert.DoesNotContain("has grown", first.text);

            OutlawRoads.Rob(pose.Home, 7);
            Assert.Equal(2, Boldness.LooseTurns);
            Letter second = Find.LetterStack.LettersListForReading.Last(l => l.label == "Outlaws on the road");
            Assert.Contains(Boldness.GrownSentence(7).Trim(), second.text);
            Assert.Contains("from about 4 to about 7", second.text);
        }

        [Fact]
        public void A_band_the_town_has_paid_is_said_to_have_grown_on_its_silver()
        {
            Boldness.Notify_Robbed(4);
            Assert.Contains("nobody has broken it", Boldness.GrownSentence(7));
            Boldness.Notify_Paid(0);
            string paid = Boldness.GrownSentence(7);
            Assert.Contains("silver", paid);
            Assert.DoesNotContain("nobody has broken it", paid);
        }

        [Fact]
        public void A_posse_that_breaks_the_band_starts_it_again_and_one_beaten_off_emboldens_it()
        {
            ChoicePose pose = Stocked();
            Boldness.Notify_Robbed(3);
            QuestPart_OutlawPosse beaten = HuntUntil(pose, PosseOutcome.BeatenOff, 3);
            Assert.Equal(PosseOutcome.BeatenOff, beaten.outcome);
            Assert.Equal(2, Boldness.LooseTurns);

            QuestPart_OutlawPosse broke = HuntUntil(pose, PosseOutcome.Broke, 3);
            Assert.Equal(PosseOutcome.Broke, broke.outcome);
            Assert.Equal(0, Boldness.LooseTurns);
        }

        [Fact]
        public void A_band_left_loose_long_enough_comes_bigger_than_a_fresh_band_ever_could()
        {
            ChoicePose pose = Stocked();
            for (int i = 0; i < 70; i++) pose.Home.AddCitizen(NewHuman("Townsman" + i));
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();

            // The same muster against the same town, by a fresh band and by one left loose to its ceiling.
            int Biggest(bool loose)
            {
                int biggest = 0, came = 0;
                for (int i = 0; i < 60; i++)
                {
                    while (Boldness.LooseTurns > 0) Boldness.Notify_CameAtTown();
                    if (loose) for (int k = 0; k < 10; k++) Boldness.Notify_Robbed(6);
                    if (!Worker.TryExecute(new IncidentParms { target = pose.Civ, points = Points }) || !Worker.LastOutlaws) continue;
                    came++;
                    biggest = Math.Max(biggest, Worker.LastRoadRobbery?.Band ?? Worker.LastRaidPawns?.Count ?? 0);
                    // A band that came at the town is spent, and the next one starts fresh.
                    if (Worker.LastRoadRobbery == null) Assert.Equal(0, Boldness.LooseTurns);
                }
                Assert.True(came > 0, "no outlaws came in 60 tries");
                return biggest;
            }

            int fresh = Biggest(loose: false);
            int grown = Biggest(loose: true);
            Assert.True(fresh <= OutlawBand.MaxBand, "a fresh band is held to the dozen: " + fresh);
            Assert.True(grown > fresh, "the band left loose came no bigger: fresh " + fresh + ", loose " + grown);
            Assert.True(grown > OutlawBand.MaxBand, "a band left loose never grew past the dozen: " + grown);
        }

        [Fact]
        public void A_band_that_comes_at_the_town_is_spent_and_the_next_starts_fresh()
        {
            // A town of children with a handful of grown hands: outlaws come at it rather than keep to the roads.
            ChoicePose pose = Stocked();
            for (int i = 0; i < 60; i++)
            {
                var child = NewHuman("Child" + i);
                child.ageTracker.ageBiologicalTicks = 4L * GenDate.TicksPerYear;
                pose.Home.AddCitizen(child);
            }
            int earliest = (int)((OutlawBand.EarliestDay + 1f) * GenDate.TicksPerDay);
            if (Find.TickManager.TicksGame < earliest) Find.TickManager.DebugSetTicksGame(earliest);
            pose.IntoRaidingSeason();

            bool cameAtTown = false;
            for (int i = 0; i < 60 && !cameAtTown; i++)
            {
                Boldness.Notify_Robbed(3);
                Boldness.Notify_Robbed(3);
                if (!Worker.TryExecute(new IncidentParms { target = pose.Civ, points = 1500f }) || !Worker.LastOutlaws) continue;
                if (Worker.LastRoadRobbery != null) continue;
                cameAtTown = true;
                Assert.Equal(0, Boldness.LooseTurns);
            }
            Assert.True(cameAtTown, "no outlaw band came at the founding town in 60 tries");
        }

        /// <summary>A muster small enough that a fresh band comes under the dozen.</summary>
        private const float Points = 400f;

        [Fact]
        public void Boldness_survives_a_save()
        {
            var aftermath = new RaidAftermath();
            OutlawBoldness b = aftermath.Outlaws;
            b.Notify_Robbed(5);
            b.Notify_Robbed(8);
            string xml = Scribe.SaveToString(aftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            OutlawBoldness back = loaded.Outlaws;
            Assert.Equal(2, back.LooseTurns);
            Assert.Equal(5, back.FirstBand);
            Assert.Equal(b.Factor, back.Factor, 3);
        }
    }
}
