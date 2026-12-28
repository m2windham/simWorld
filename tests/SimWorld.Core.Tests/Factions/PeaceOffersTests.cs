using System.Linq;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// A rival worn down by a long war asks for peace by letter (<see cref="PeaceOffers"/>). Wars end by exhaustion, not
    /// by a census, and the player answers. Expectations read the constants the code uses and assert behaviour.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PeaceOffersTests : ContentTestBase
    {
        public PeaceOffersTests(CoreContentFixture content) : base(content)
        {
        }

        private static PeaceOffers Peace => Find.Storyteller.raidAftermath.Peace;

        private static BloodLedger Blood => Find.Storyteller.raidAftermath.Blood;

        private static int Day => GenDate.TicksPerDay;

        private static (ChoicePose Pose, Faction Rival) AtWar()
        {
            ChoicePose pose = ChoicePose.New("7");
            Faction rival = pose.Neighbours("Red Tribe");
            Assert.True(DiplomacyActions.DeclareWar(pose.Player, rival, "test"));
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood); // starts keeping the war, dead counted from here
            return (pose, rival);
        }

        /// <summary>Runs the daily pass for <paramref name="days"/> days; returns the day an offer arrived, or -1.</summary>
        private static int RunDays(int days)
        {
            int offeredBefore = Peace.Offered;
            for (int d = 1; d <= days; d++)
            {
                Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + Day);
                Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
                if (Peace.Offered > offeredBefore) return d;
            }
            return -1;
        }

        private static ChoiceLetter OfferLetter() =>
            Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>()
                .Single(l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer));

        [Fact]
        public void Weariness_rises_with_their_dead_and_the_years_and_falls_with_ours()
        {
            int year = GenDate.TicksPerYear;
            // their dead, their war party, our dead, our people, raids, raids beaten off, time at war
            float baseline = PeaceOffers.Weariness(5, 10, 0, 40, 2, 1, year);
            Assert.True(PeaceOffers.Weariness(15, 10, 0, 40, 2, 1, year) > baseline, "more of their dead did not weary them more");
            Assert.True(PeaceOffers.Weariness(5, 10, 0, 40, 2, 1, 3 * year) > baseline, "a longer war did not weary them more");
            Assert.True(PeaceOffers.Weariness(5, 10, 10, 40, 2, 1, year) < baseline, "our losses did not hearten them");
            Assert.True(PeaceOffers.Weariness(5, 10, 0, 40, 2, 2, year) > baseline, "raids beaten off did not weary them more");
            Assert.True(PeaceOffers.Weariness(5, 30, 0, 40, 2, 1, year) < baseline, "the same dead weighed as much from bigger bands");
            Assert.True(PeaceOffers.Weariness(5, 10, 0, 80, 2, 1, year) > baseline, "a town that outnumbers their bands did not weigh on them");
            Assert.Equal(PeaceOffers.Weariness(0, 10, 0, 40, 0, 0, 50 * year), PeaceOffers.Weariness(0, 10, 0, 40, 0, 0, 500 * year));
        }

        [Fact]
        public void A_war_nobody_fights_in_never_brings_envoys()
        {
            AtWar();
            Assert.Equal(-1, RunDays(4 * GenDate.DaysPerYear));
            Assert.Equal(0, Peace.Offered);
        }

        [Fact]
        public void A_costly_war_brings_envoys_but_not_before_a_year()
        {
            (_, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            int day = RunDays(3 * GenDate.DaysPerYear);
            Assert.True(day >= PeaceOffers.MinConflictDays, "envoys came on day " + day + ", before a year of war");
            Assert.True(day > 0, "a rival that lost 20 of 50 never asked for peace in three years");
            ChoiceLetter letter = OfferLetter();
            Assert.Contains("Red Tribe", letter.label);
            Assert.Contains("20 of their fighters", letter.text);
            Assert.Equal(new[] { "Make peace", "Fight on" }, letter.choices.Select(c => c.label).ToArray());
        }

        [Fact]
        public void The_envoys_letter_says_each_fact_once_in_short_sentences()
        {
            string text = PeaceOffers.OfferText("Red Tribe", 8, 0, 2, atWar: true);
            Assert.Contains("In 2 years of war, 8 of their fighters have fallen to us, and none of ours to them.", text);
            Assert.Contains("They cannot keep it up.", text);
            Assert.Contains("the war ends", text);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "fallen"));
            Assert.Contains("1 of their fighters has fallen", PeaceOffers.OfferText("Red Tribe", 1, 3, 1, atWar: false));
            Assert.Contains("the raiding goes on", PeaceOffers.OfferText("Red Tribe", 1, 3, 1, atWar: false));
            Assert.DoesNotContain("the war ends", PeaceOffers.OfferText("Red Tribe", 1, 3, 1, atWar: false));
        }

        [Fact]
        public void Dead_from_before_the_war_do_not_count()
        {
            ChoicePose pose = ChoicePose.New("7");
            Faction rival = pose.Neighbours("Red Tribe");
            Blood.CreditTheirDead(rival, 30); // an old feud's dead, before this war
            DiplomacyActions.DeclareWar(pose.Player, rival, "test");
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            Assert.Equal(0, Peace.Of(rival)!.TheirDead(Blood));
            Assert.Equal(-1, RunDays(2 * GenDate.DaysPerYear));
        }

        [Fact]
        public void Making_peace_ends_the_war_lifts_relations_out_of_enmity_and_counts()
        {
            (ChoicePose pose, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            ChoiceLetter letter = OfferLetter();

            GodCommandResult r = GodCommands.ResolveLetterChoice(letter.letterID, PeaceOffers.AcceptIndex);
            Assert.Equal(GodCommandOutcome.Done, r.Outcome);
            Assert.False(pose.Player.WarWith(rival));
            Assert.False(pose.Player.HostileTo(rival));
            Assert.True(rival.InTruceWith(pose.Player), "the peace bought no truce");
            Assert.Equal(1, Peace.Taken);
            Assert.Null(Peace.Of(rival));
        }

        [Fact]
        public void Fighting_on_keeps_the_war_and_they_wait_before_asking_again_wearier()
        {
            (ChoicePose pose, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            RivalWar war = Peace.Of(rival)!;
            float before = PeaceOffers.Threshold(war);

            Assert.Equal(GodCommandOutcome.Done, GodCommands.ResolveLetterChoice(OfferLetter().letterID, PeaceOffers.RefuseIndex).Outcome);
            Assert.True(pose.Player.WarWith(rival));
            Assert.Equal(1, Peace.Refused);
            Assert.True(PeaceOffers.Threshold(war) > before, "a refusal did not raise what the next offer needs");
            int again = RunDays(PeaceOffers.RefusedGapDays - 1);
            Assert.Equal(-1, again);
        }

        [Fact]
        public void Silence_counts_as_fighting_on()
        {
            (ChoicePose pose, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            RunDays(PeaceOffers.AnswerDays + 1);
            Assert.Equal(1, Peace.Refused);
            Assert.True(pose.Player.WarWith(rival));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>(),
                l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer));
        }

        [Fact]
        public void A_hostile_neighbour_raiding_without_a_war_can_ask_too()
        {
            ChoicePose pose = ChoicePose.New("7");
            Faction rival = pose.Neighbours("Red Tribe");
            pose.Player.SetRelationDirect(rival, FactionRelationKind.Hostile, -90);
            Assert.False(pose.Player.WarWith(rival));
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            GodCommands.ResolveLetterChoice(OfferLetter().letterID, PeaceOffers.AcceptIndex);
            Assert.False(pose.Player.HostileTo(rival));
            Assert.False(rival.HostileTo(pose.Player));
        }

        [Fact]
        public void A_raiding_band_is_never_talked_to_peace()
        {
            ChoicePose pose = ChoicePose.New("7");
            (Faction band, _) = pose.Raiders();
            Assert.False(PeaceOffers.InConflict(band, pose.Player));
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            Assert.Null(Peace.Of(band));
        }

        [Fact]
        public void A_peace_made_another_way_drops_the_war_and_its_open_offer()
        {
            (ChoicePose pose, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            DiplomacyActions.MakePeace(pose.Player, rival, "test");
            RunDays(1);
            Assert.Null(Peace.Of(rival));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>(),
                l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer));
        }

        [Fact]
        public void The_world_no_longer_makes_peace_with_the_player_behind_their_back()
        {
            // The rival is weaker by head count, which used to let DiplomacyAI end the war without asking.
            ChoicePose pose = ChoicePose.New("7");
            Faction rival = pose.Neighbours("Red Tribe");
            foreach (SimWorld.World.Settlement s in pose.World.Settlements.Where(s => ReferenceEquals(s.faction, rival)))
            {
                s.RemoveStatisticalPeople(25);
            }
            DiplomacyActions.DeclareWar(pose.Player, rival, "test");
            int start = Find.TickManager.TicksGame;
            for (int t = 0; t < 4 * GenDate.TicksPerYear; t += DiplomacyAI.AssessmentIntervalTicks)
            {
                Find.TickManager.DebugSetTicksGame(start + t + DiplomacyAI.AssessmentIntervalTicks - (start % DiplomacyAI.AssessmentIntervalTicks));
                DiplomacyAI.Tick(Find.FactionManager);
            }
            Assert.True(pose.Player.WarWith(rival));
        }

        [Fact]
        public void An_offer_survives_a_save_and_its_answer_still_works()
        {
            (_, Faction rival) = AtWar();
            Blood.CreditTheirDead(rival, 20);
            Assert.True(RunDays(3 * GenDate.DaysPerYear) > 0);
            RivalWar war = Peace.Of(rival)!;

            string xml = Scribe.SaveToString(Find.Storyteller.raidAftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            RivalWar back = loaded.Peace.Of(rival)!;
            Assert.NotNull(back);
            Assert.Equal(war.sinceTick, back.sinceTick);
            Assert.Equal(war.theirDeadAtStart, back.theirDeadAtStart);
            Assert.Equal(war.letterID, back.letterID);
            Assert.Equal(war.deadlineTick, back.deadlineTick);
            Assert.Equal(Peace.Offered, loaded.Peace.Offered);
            Assert.Same(rival, back.faction);

            ChoiceLetter letter = OfferLetter();
            string letterXml = Scribe.SaveToString(letter, "letter");
            ChoiceLetter loadedLetter = Scribe.Load<ChoiceLetter>(letterXml, "letter", out System.Collections.Generic.IReadOnlyList<string> letterErrors);
            Assert.Empty(letterErrors);
            Assert.All(loadedLetter.choices, c => Assert.Equal(LetterChoiceKind.PeaceOffer, c.kind));
            Assert.All(loadedLetter.choices, c => Assert.NotNull(c.action));
        }
    }
}
