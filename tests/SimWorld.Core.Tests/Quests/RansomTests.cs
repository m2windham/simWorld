using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Thoughts;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// One of ours seized by a raiding people, and a ransom asked (backlog 85). The analogue is the medieval ransom
    /// and the Barbary captive: paying brings them home and empties the stores; refusing leaves them in the captors'
    /// hands, where most are sold away, some escape, and a few walk home years later.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RansomTests : ContentTestBase
    {
        public RansomTests(CoreContentFixture content) : base(content)
        {
        }

        private static IncidentWorker_CaptiveTaken Worker() =>
            (IncidentWorker_CaptiveTaken)DefDatabase<IncidentDef>.GetNamed("CaptiveTaken").Worker;

        private static IncidentParms Parms(ChoicePose pose) => new IncidentParms { target = pose.Civ, points = 200f };

        /// <summary>A world with a raiding band in reach, in raiding season, and one of ours just taken.</summary>
        private static (ChoicePose Pose, Faction Band, CaptiveHold Hold, Quest Quest) Taken(string seed = "1")
        {
            ChoicePose pose = ChoicePose.New(seed);
            (Faction band, _) = pose.Raiders();
            pose.IntoRaidingSeason();
            IncidentWorker_CaptiveTaken worker = Worker();
            Assert.True(worker.CanFireNow(Parms(pose)));
            Assert.True(worker.TryExecute(Parms(pose)));
            return (pose, band, worker.LastHold!, worker.LastQuest!);
        }

        private static QuestPart_Ransom Part(Quest quest) =>
            Assert.IsType<QuestPart_Ransom>(quest.PartsListForReading.Single(p => p is QuestPart_Ransom));

        private static void Clear(Settlement town)
        {
            foreach (ThingDef def in town.Stores.Keys.ToList()) town.SetStoreCount(def, 0);
        }

        private static void PlayOut(ChoicePose pose, CaptiveHold hold)
        {
            Find.TickManager.DebugSetTicksGame(hold.FateTick);
            hold.Tick(pose.World);
        }

        private static IEnumerable<string> Chronicle() =>
            Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? "");

        [Fact]
        public void A_captive_is_taken_off_the_roster_and_the_letter_names_the_price()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Raiders("Reavers");
            pose.IntoRaidingSeason();
            int citizens = pose.Home.Citizens.Count;
            IncidentWorker_CaptiveTaken worker = Worker();
            Assert.True(worker.TryExecute(Parms(pose)));
            CaptiveHold hold = worker.LastHold!;
            Quest quest = worker.LastQuest!;
            QuestPart_Ransom part = Part(quest);

            Pawn captive = hold.Captive!;
            Assert.Equal(citizens - 1, pose.Home.Citizens.Count);
            Assert.DoesNotContain(captive, pose.Home.Citizens);
            Assert.True(captive.Suspended);
            Assert.False(captive.Spawned);
            Assert.Equal(CaptiveFate.AwaitingAnswer, hold.Fate);
            Assert.Contains(hold, pose.World.worldObjects);

            ChoiceLetter letter = Assert.IsType<ChoiceLetter>(Find.LetterStack.LettersListForReading.Last());
            Assert.Same(quest, letter.quest);
            Assert.Contains(letter.choices, c => c.label == "Pay the ransom" && c.kind == LetterChoiceKind.AcceptQuest);
            Assert.Contains(letter.choices, c => c.label == "Refuse" && c.kind == LetterChoiceKind.RejectQuest);

            string offer = QuestOfferText.For(quest);
            Assert.Contains("From: Reavers.", offer);
            Assert.Contains("Asks: " + part.ransom + " silver's worth", offer);
            Assert.Contains(captive.Label + " (", offer);
            Assert.Contains("sold far away", offer);
            Assert.Contains("Ignoring the offer counts as refusing", offer);
            Assert.Equal(part.ransom, QuestOfferTerms.SilverDemanded(quest));
            Assert.True(part.ransom >= RansomTerms.BaseRansom);
            Assert.Contains(Chronicle(), l => l.StartsWith(RansomTerms.ChroniclePrefix) && l.Contains("seized"));

            // One captive at a time: while the offer stands, nobody else is taken.
            Assert.False(worker.CanFireNow(new IncidentParms { target = pose.Civ, points = 200f, forced = true }));
        }

        [Fact]
        public void Paying_takes_the_ransom_from_the_stores_and_brings_them_home()
        {
            (ChoicePose pose, _, CaptiveHold hold, Quest quest) = Taken();
            QuestPart_Ransom part = Part(quest);
            ThingDef silver = EconomyThingDefOf.Silver!;
            pose.Home.AddStore(silver, part.ransom + 50);
            int coins = pose.Home.StoreCountOf(silver);
            Pawn captive = hold.Captive!;
            int citizens = pose.Home.Citizens.Count;

            quest.Accept();

            Assert.True(part.paid);
            Assert.Equal(coins - part.ransom, pose.Home.StoreCountOf(silver));
            Assert.Equal(CaptiveFate.Ransomed, hold.Fate);
            Assert.Equal("Ransom paid: " + captive.Label, Find.LetterStack.LettersListForReading.Last().label);
            Assert.DoesNotContain(captive, pose.Home.Citizens);

            Find.TickManager.DebugSetTicksGame(hold.FateTick - 1);
            hold.Tick(pose.World);
            Assert.DoesNotContain(captive, pose.Home.Citizens);

            PlayOut(pose, hold);

            Assert.True(hold.Finished);
            Assert.Same(captive, hold.Returned);
            Assert.Null(hold.Captive);
            Assert.Contains(captive, pose.Home.Citizens);
            Assert.Equal(citizens + 1, pose.Home.Citizens.Count);
            Assert.False(captive.Suspended);
            Assert.Equal("Ransomed home: " + captive.Label, Find.LetterStack.LettersListForReading.Last().label);
        }

        [Fact]
        public void Stores_that_cannot_cover_the_ransom_count_as_refusing()
        {
            (ChoicePose pose, _, CaptiveHold hold, Quest quest) = Taken();
            Clear(pose.Home);
            Pawn captive = hold.Captive!;

            quest.Accept();

            Assert.False(Part(quest).paid);
            Assert.Contains(hold.Fate, new[] { CaptiveFate.WillEscape, CaptiveFate.WillBeSold, CaptiveFate.WillComeBackYearsLater });
            Assert.Equal("Ransom not raised: " + captive.Label, Find.LetterStack.LettersListForReading.Last().label);
            Assert.DoesNotContain(captive, pose.Home.Citizens);
            Assert.True(captive.Suspended);
        }

        [Fact]
        public void Refusing_keeps_them_away_and_their_family_takes_it_hard()
        {
            (ChoicePose pose, _, CaptiveHold hold, Quest quest) = Taken();
            Pawn captive = hold.Captive!;
            Pawn spouse = pose.Home.Citizens.First(p => p.needs?.mood != null);
            captive.relations.spouseId = spouse.thingIDNumber;
            spouse.relations.spouseId = captive.thingIDNumber;
            ThoughtDef grief = ChoiceQuestDefOf.KinLeftInCaptivity;
            int before = spouse.needs.mood!.thoughts.memories.NumMemoriesOfDef(grief);
            int coins = pose.Home.StoreCountOf(EconomyThingDefOf.Silver!);

            quest.Reject();

            Assert.Contains(hold.Fate, new[] { CaptiveFate.WillEscape, CaptiveFate.WillBeSold, CaptiveFate.WillComeBackYearsLater });
            Assert.True(hold.FateTick > Find.TickManager.TicksGame);
            Assert.DoesNotContain(captive, pose.Home.Citizens);
            Assert.True(captive.Suspended);
            Assert.Equal(coins, pose.Home.StoreCountOf(EconomyThingDefOf.Silver!));
            Assert.Equal(before + 1, spouse.needs.mood.thoughts.memories.NumMemoriesOfDef(grief));
            Assert.Contains(Chronicle(), l => l.StartsWith(RansomTerms.ChroniclePrefix) && l.Contains(captive.Label));
        }

        [Fact]
        public void Left_unransomed_most_are_sold_some_escape_and_a_few_come_back_years_later()
        {
            ChoicePose pose = ChoicePose.New();
            (Faction band, Settlement camp) = pose.Raiders();
            Pawn victim = IncidentWorker_CaptiveTaken.Victims(pose.Home).First();
            var counts = new Dictionary<CaptiveFate, int>();
            const int trials = 300;

            for (int i = 0; i < trials; i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                CaptiveHold hold = CaptiveHold.Take(pose.Home, victim, band, camp.tile, GenDate.TicksPerDay);
                hold.Refused();
                counts[hold.Fate] = counts.TryGetValue(hold.Fate, out int c) ? c + 1 : 1;
                pose.World.worldObjects.Remove(hold);
                victim.Suspended = false;
                pose.Home.AddCitizen(victim);
            }

            float Share(CaptiveFate f) => counts.TryGetValue(f, out int n) ? n / (float)trials : 0f;
            Assert.InRange(Share(CaptiveFate.WillBeSold), CaptiveHold.SoldChance - 0.1f, CaptiveHold.SoldChance + 0.1f);
            Assert.InRange(Share(CaptiveFate.WillEscape), CaptiveHold.EscapeChance - 0.1f, CaptiveHold.EscapeChance + 0.1f);
            Assert.InRange(Share(CaptiveFate.WillComeBackYearsLater), CaptiveHold.YearsLaterChance - 0.08f, CaptiveHold.YearsLaterChance + 0.08f);
            Assert.True(Share(CaptiveFate.WillBeSold) > Share(CaptiveFate.WillEscape));
        }

        [Fact]
        public void Each_fate_plays_out_as_the_letter_said()
        {
            ChoicePose pose = ChoicePose.New();
            (Faction band, Settlement camp) = pose.Raiders();
            var played = new HashSet<CaptiveFate>();

            for (int i = 0; i < 200 && played.Count < 3; i++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                Pawn victim = IncidentWorker_CaptiveTaken.Victims(pose.Home).First();
                CaptiveHold hold = CaptiveHold.Take(pose.Home, victim, band, camp.tile, GenDate.TicksPerDay);
                hold.Refused();
                CaptiveFate fate = hold.Fate;
                if (played.Contains(fate))
                {
                    pose.World.worldObjects.Remove(hold);
                    victim.Suspended = false;
                    pose.Home.AddCitizen(victim);
                    continue;
                }
                played.Add(fate);

                PlayOut(pose, hold);
                Assert.True(hold.Finished, fate + " should have played out");
                string label = Find.LetterStack.LettersListForReading.Last().label;
                switch (fate)
                {
                    case CaptiveFate.WillBeSold:
                        Assert.Equal(CaptiveFate.Sold, hold.Fate);
                        Assert.Equal("Sold away: " + victim.Label, label);
                        Assert.DoesNotContain(victim, pose.Home.Citizens);
                        Assert.Same(victim, hold.Captive);
                        break;
                    case CaptiveFate.WillEscape:
                        Assert.Equal(CaptiveFate.Home, hold.Fate);
                        Assert.Equal("Escaped: " + victim.Label, label);
                        Assert.Contains(victim, pose.Home.Citizens);
                        Assert.False(victim.Suspended);
                        break;
                    case CaptiveFate.WillComeBackYearsLater:
                        Assert.Equal(CaptiveFate.Home, hold.Fate);
                        Assert.Equal("Home after years: " + victim.Label, label);
                        Assert.Contains(victim, pose.Home.Citizens);
                        Assert.True(hold.FateTick - hold.TakenTick >= CaptiveHold.YearsLater.min * GenDate.TicksPerYear);
                        break;
                    default:
                        Assert.Fail("refusal drew " + fate);
                        break;
                }
            }

            Assert.Equal(3, played.Count);
        }

        [Fact]
        public void When_the_captors_camp_is_gone_the_captive_walks_home()
        {
            (ChoicePose pose, Faction band, CaptiveHold hold, Quest quest) = Taken();
            Pawn captive = hold.Captive!;
            quest.Reject();
            band.defeated = true;

            int now = Find.TickManager.TicksGame;
            Find.TickManager.DebugSetTicksGame(now + CaptiveHold.CheckIntervalTicks - now % CaptiveHold.CheckIntervalTicks);
            hold.Tick(pose.World);
            Assert.Equal(CaptiveFate.Freed, hold.Fate);

            PlayOut(pose, hold);
            Assert.Equal(CaptiveFate.Home, hold.Fate);
            Assert.Contains(captive, pose.Home.Citizens);
            Assert.Equal("Freed: " + captive.Label, Find.LetterStack.LettersListForReading.Last().label);
        }

        [Fact]
        public void No_capture_without_a_raiding_people_in_reach()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Neighbours();
            pose.IntoRaidingSeason();
            Assert.False(Worker().CanFireNow(Parms(pose)));
            Assert.Empty(IncidentWorker_CaptiveTaken.Captors(pose.Civ));

            (Faction band, _) = pose.Raiders();
            Assert.Contains(band, IncidentWorker_CaptiveTaken.Captors(pose.Civ));

            pose.Player.SetRelationDirect(band, FactionRelationKind.Neutral, 0);
            Assert.Empty(IncidentWorker_CaptiveTaken.Captors(pose.Civ));
        }

        [Fact]
        public void The_ransom_letter_is_never_drawn_on_its_own()
        {
            ChoicePose pose = ChoicePose.New();
            pose.Raiders();
            Assert.False(ChoiceQuestDefOf.Quest_Ransom.CanRun(200f));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_captive_held_and_the_offer_answerable()
        {
            (ChoicePose pose, _, CaptiveHold hold, Quest quest) = Taken();
            Pawn captive = hold.Captive!;
            int id = captive.thingIDNumber;
            int homeTile = pose.Home.tile;
            int citizens = pose.Home.Citizens.Count;

            string xml = Scribe.SaveToString(pose.Game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            CaptiveHold again = loaded.World!.worldObjects.OfType<CaptiveHold>().Single();
            Assert.NotSame(hold, again);
            Assert.Equal(id, again.CaptiveId);
            Assert.NotNull(again.Captive);
            Assert.Equal(id, again.Captive!.thingIDNumber);
            Assert.True(again.Captive.Suspended);
            Assert.Equal(hold.TakenTick, again.TakenTick);
            Assert.Equal(hold.TravelTicks, again.TravelTicks);
            Assert.Equal(CaptiveFate.AwaitingAnswer, again.Fate);
            Assert.Equal(hold.CaptorName, again.CaptorName);
            Assert.NotNull(again.Captor);
            Settlement home = loaded.World.Settlements.Single(s => s.tile == homeTile);
            Assert.Equal(citizens, home.Citizens.Count);
            Assert.DoesNotContain(home.Citizens, p => p.thingIDNumber == id);
            Assert.Same(again, CaptiveHold.Of(id));

            Quest offer = loaded.QuestManager.QuestsListForReading.Single(q => q.id == quest.id);
            Assert.Equal(QuestState.NotYetAccepted, offer.State);
            Assert.Equal(Part(quest).ransom, Part(offer).ransom);

            // The refusal drawn after the load is the refusal the unsaved game would have drawn.
            offer.Reject();
            hold.Refused();
            Assert.Equal(hold.Fate, again.Fate);
            Assert.Equal(hold.FateTick, again.FateTick);

            // And it still plays out against the loaded world.
            Find.TickManager.DebugSetTicksGame(again.FateTick);
            again.Tick(loaded.World);
            Assert.True(again.Finished);
            Assert.Equal(again.Fate == CaptiveFate.Home, home.Citizens.Any(p => p.thingIDNumber == id));
        }
    }
}
