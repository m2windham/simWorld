using System.Collections.Generic;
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
    /// Peace offers from peoples the size the world makes them (several hundred), at war with a town of a few dozen.
    /// Before, their dead were weighed against the fieldable share of their whole people, so a people of 800 had to lose
    /// some 120 men in a year, or fight five or six years, before it asked; the old tests passed with rivals of 40. A
    /// people tires of a war by what it costs the war parties it sends, by how long it runs and by being beaten off.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PeaceOffersWorldScaleTests : ContentTestBase
    {
        public PeaceOffersWorldScaleTests(CoreContentFixture content) : base(content)
        {
        }

        private const int WorldSizedPeople = 800;

        private static PeaceOffers Peace => Find.Storyteller.raidAftermath.Peace;

        private static BloodLedger Blood => Find.Storyteller.raidAftermath.Blood;

        private static (ChoicePose Pose, Faction Rival) AtWarWithAGreatPeople(string name)
        {
            ChoicePose pose = ChoicePose.New("7");
            Faction rival = pose.Neighbours(name);
            SimWorld.World.Settlement village = pose.World.Settlements.First(s => ReferenceEquals(s.faction, rival));
            village.AddStatisticalPeople(WorldSizedPeople - village.TotalPopulation);
            Assert.True(DiplomacyAI.StrengthOf(rival, pose.World) >= WorldSizedPeople);
            Assert.True(DiplomacyActions.DeclareWar(pose.Player, rival, "test"));
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            return (pose, rival);
        }

        /// <summary>
        /// Runs the war day by day for <paramref name="days"/>: every <paramref name="raidEvery"/> days a band of
        /// <paramref name="band"/> raids us; <paramref name="beatenOff"/> says, by raid number from 1, whether we beat it
        /// off; a beaten-off band loses <paramref name="theirDeadBeaten"/> and kills none of ours, a band that wins loses
        /// <paramref name="theirDeadWon"/> and kills <paramref name="ourDeadWon"/>. Returns the day an offer came, or -1.
        /// </summary>
        private static int RunWar(Faction rival, int days, int raidEvery, int band, System.Func<int, bool> beatenOff,
            int theirDeadBeaten, int theirDeadWon, int ourDeadWon, bool stopAtOffer = true)
        {
            int raid = 0;
            int offeredBefore = Peace.Offered;
            for (int d = 1; d <= days; d++)
            {
                int now = Find.TickManager.TicksGame + GenDate.TicksPerDay;
                Find.TickManager.DebugSetTicksGame(now);
                if (d % raidEvery == 0)
                {
                    raid++;
                    bool beaten = beatenOff(raid);
                    Blood.CreditRaid(rival, band, beaten);
                    Blood.CreditTheirDead(rival, beaten ? theirDeadBeaten : theirDeadWon);
                    if (!beaten) Blood.CreditOurDead(rival, ourDeadWon, null, now);
                }
                Peace.PeaceTick(now, Blood);
                if (stopAtOffer && Peace.Offered > offeredBefore) return d;
            }
            return Peace.Offered > offeredBefore ? days : -1;
        }

        [Theory]
        [InlineData("Red Tribe")]
        [InlineData("Ash Kin")]
        [InlineData("Grey Hill Folk")]
        public void A_great_people_beaten_off_again_and_again_asks_for_peace_within_two_years(string name)
        {
            (_, Faction rival) = AtWarWithAGreatPeople(name);

            // A raid of twelve every twenty days (three a year); three in four beaten off with four of theirs left on the
            // field, the fourth gets in, losing one and killing two of ours.
            int day = RunWar(rival, 3 * GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: r => r % 4 != 0,
                theirDeadBeaten: 4, theirDeadWon: 1, ourDeadWon: 2);

            Assert.True(day > 0, name + " never asked for peace in three years of losing its war parties");
            Assert.True(day >= PeaceOffers.MinConflictDays, "envoys came on day " + day + ", before a year of war");
            Assert.True(day <= 2 * GenDate.DaysPerYear, name + "'s envoys came only on day " + day + ", past two years");
        }

        [Fact]
        public void A_year_of_losing_bands_weighs_on_a_great_people_more_than_its_census_would_say()
        {
            (ChoicePose pose, Faction rival) = AtWarWithAGreatPeople("Red Tribe");
            RunWar(rival, GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: _ => true,
                theirDeadBeaten: 4, theirDeadWon: 0, ourDeadWon: 0, stopAtOffer: false);

            float weariness = Peace.Exhaustion(rival, pose.Player, Blood, Find.TickManager.TicksGame);
            Assert.True(weariness >= PeaceOffers.ExhaustionToOffer,
                "three bands of twelve beaten off, a third of them left dead, and the weariness is only " + weariness);
            Assert.True(Peace.Eligible(rival, pose.Player, Blood, Find.TickManager.TicksGame));
            Assert.Equal(12, PeaceOffers.BandOf(Peace.Of(rival)!.Raids(Blood), Peace.Of(rival)!.RaidersSent(Blood), WorldSizedPeople));
        }

        [Fact]
        public void A_war_they_are_winning_brings_no_envoys()
        {
            (ChoicePose pose, Faction rival) = AtWarWithAGreatPeople("Red Tribe");

            // Every raid gets in: one of theirs falls, two of ours.
            int day = RunWar(rival, 3 * GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: _ => false,
                theirDeadBeaten: 0, theirDeadWon: 1, ourDeadWon: 2);

            Assert.Equal(-1, day);
            Assert.True(Peace.Exhaustion(rival, pose.Player, Blood, Find.TickManager.TicksGame) < PeaceOffers.ExhaustionToOffer);
        }

        [Fact]
        public void A_rival_whose_enmity_ended_and_came_back_remembers_being_refused()
        {
            (ChoicePose pose, Faction rival) = AtWarWithAGreatPeople("Red Tribe");
            Assert.True(RunWar(rival, 3 * GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: _ => true,
                theirDeadBeaten: 4, theirDeadWon: 0, ourDeadWon: 0) > 0);
            ChoiceLetter letter = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>()
                .Single(l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer));
            GodCommands.ResolveLetterChoice(letter.letterID, PeaceOffers.RefuseIndex);
            RivalWar refused = Peace.Of(rival)!;
            int nextOffer = refused.nextOfferTick;
            float raisedBar = PeaceOffers.Threshold(refused);
            Assert.Equal(1, refused.refusals);

            // The war ends another way (a peace the player negotiated), and the record goes...
            Assert.True(DiplomacyActions.MakePeace(pose.Player, rival, "test"));
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay);
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            Assert.Null(Peace.Of(rival));
            Assert.Equal(1, Peace.RememberedRefusals(rival));

            // ...but when they sink back into enmity, they ask on the terms they were refused on, not fresh ones.
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (PeaceTerms.TruceDays + 1) * GenDate.TicksPerDay);
            Assert.True(DiplomacyActions.DeclareWar(pose.Player, rival, "test"));
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay);
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            RivalWar again = Peace.Of(rival)!;
            Assert.Equal(1, again.refusals);
            Assert.Equal(nextOffer, again.nextOfferTick);
            Assert.Equal(raisedBar, PeaceOffers.Threshold(again));
            Assert.Equal(0, again.TheirDead(Blood));
            Assert.Equal(0, again.Raids(Blood));
        }

        [Fact]
        public void A_peace_they_asked_for_and_got_leaves_nothing_refused_behind()
        {
            (ChoicePose pose, Faction rival) = AtWarWithAGreatPeople("Red Tribe");
            Assert.True(RunWar(rival, 3 * GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: _ => true,
                theirDeadBeaten: 4, theirDeadWon: 0, ourDeadWon: 0) > 0);
            GodCommands.ResolveLetterChoice(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>()
                .Single(l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer)).letterID, PeaceOffers.AcceptIndex);

            Assert.False(pose.Player.WarWith(rival));
            Assert.Equal(0, Peace.RememberedRefusals(rival));
        }

        [Fact]
        public void The_war_record_and_what_ended_wars_remember_survive_a_save()
        {
            (ChoicePose pose, Faction rival) = AtWarWithAGreatPeople("Red Tribe");
            Faction other = pose.Neighbours("Ash Kin");
            Assert.True(DiplomacyActions.DeclareWar(pose.Player, other, "test"));
            Assert.True(RunWar(rival, 3 * GenDate.DaysPerYear, raidEvery: 20, band: 12, beatenOff: _ => true,
                theirDeadBeaten: 4, theirDeadWon: 0, ourDeadWon: 0) > 0);
            GodCommands.ResolveLetterChoice(Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>()
                .Single(l => l.choices.Any(c => c.kind == LetterChoiceKind.PeaceOffer)).letterID, PeaceOffers.RefuseIndex);
            Assert.True(DiplomacyActions.MakePeace(pose.Player, rival, "test"));
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay);
            Peace.PeaceTick(Find.TickManager.TicksGame, Blood);
            Blood.CreditRaid(other, 7, beatenOff: true);
            RivalWar otherWar = Peace.Of(other)!;

            string xml = Scribe.SaveToString(Find.Storyteller.raidAftermath, "root");
            RaidAftermath loaded = Scribe.Load<RaidAftermath>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(1, loaded.Peace.RememberedRefusals(rival));
            RivalWar back = loaded.Peace.Of(other)!;
            Assert.Equal(otherWar.raidsAtStart, back.raidsAtStart);
            Assert.Equal(otherWar.raidersSentAtStart, back.raidersSentAtStart);
            Assert.Equal(otherWar.beatenOffAtStart, back.beatenOffAtStart);
            Assert.Equal(otherWar.Raids(Blood), back.Raids(loaded.Blood));
            Assert.Equal(otherWar.RaidersSent(Blood), back.RaidersSent(loaded.Blood));
            Assert.Equal(otherWar.RaidsBeatenOff(Blood), back.RaidsBeatenOff(loaded.Blood));
            Assert.Equal(Blood.Of(rival)!.raidsEver, loaded.Blood.Of(rival)!.raidsEver);
        }
    }
}
