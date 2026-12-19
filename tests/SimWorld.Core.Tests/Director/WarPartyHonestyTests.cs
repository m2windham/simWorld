using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// What the watch says of a war party, and what a burned camp promises, holds when the party comes (backlog 129).
    /// Militarist seed 101, day 151: "about 8, maybe more" was sighted and "a band of 25 raiders (the scouts said about
    /// 8)" arrived; the next day the letter on their burned camp said "no more raids will come from there" over the
    /// raid its people had just made.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarPartyHonestyTests : ContentTestBase
    {
        public WarPartyHonestyTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static Faction Band()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            return band;
        }

        private static Settlement Town(int people)
        {
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Ashford", 0);
            for (int i = 0; i < people; i++) town.AddCitizen(NewHuman("Ashford" + i));
            return town;
        }

        private static IncidentParms Parms(Settlement town)
        {
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });
            return new IncidentParms { target = target, points = 400f };
        }

        private static List<Pawn> Muster(int n)
        {
            var list = new List<Pawn>();
            for (int i = 0; i < n; i++) list.Add(NewHuman("Raider" + i));
            return list;
        }

        [Fact]
        public void The_party_that_arrives_is_no_larger_than_the_party_that_was_seen()
        {
            Faction band = Band();
            Settlement town = Town(10);
            var watch = Find.Storyteller.raidAftermath.Forewarning;
            Assert.True(watch.TryWarn(IncidentDefOf.RaidEnemy, Parms(town), band, town, 8, 3, "", true, new RandomStream(4)));
            PendingWarParty party = Assert.Single(watch.Pending);
            Assert.Equal(8, party.bandSize);

            // A fresh muster on arrival drew three times the band; it is held to what was seen.
            List<Pawn> arriving = Muster(25);
            Assert.Equal(17, RaidForewarning.HoldToSighted(arriving, party));
            Assert.Equal(8, arriving.Count);

            // The scouts' word stays within their spread of the band that came.
            Assert.InRange(party.toldSize, (int)System.Math.Floor(8 * (1f - RaidForewarning.CountSpread)), (int)System.Math.Ceiling(8 * (1f + RaidForewarning.CountSpread)));

            // A smaller muster is not padded, and a raid nobody saw coming is not held to anything.
            List<Pawn> fewer = Muster(5);
            Assert.Equal(0, RaidForewarning.HoldToSighted(fewer, party));
            Assert.Equal(5, fewer.Count);
            Assert.Equal(0, RaidForewarning.HoldToSighted(Muster(25), null));
        }

        [Fact]
        public void A_party_saved_before_its_size_was_kept_is_not_cut_to_nothing()
        {
            var old = new PendingWarParty { toldSize = 8, bandSize = 0 };
            List<Pawn> arriving = Muster(12);
            Assert.Equal(0, RaidForewarning.HoldToSighted(arriving, old));
            Assert.Equal(12, arriving.Count);
        }

        [Fact]
        public void The_sighted_size_survives_a_save()
        {
            var party = new PendingWarParty { toldSize = 9, bandSize = 8, arriveTick = 500 };
            PendingWarParty loaded = Scribe.Load<PendingWarParty>(Scribe.SaveToString(party, "p"), "p");
            Assert.Equal(8, loaded.bandSize);
            Assert.Equal(9, loaded.toldSize);
        }

        [Fact]
        public void A_camp_burned_while_its_fighters_are_out_does_not_promise_that_no_raid_comes()
        {
            Faction band = Band();
            Settlement town = Town(10);
            Assert.False(RaidForewarning.WarPartyOut(band));
            string quiet = RaidForewarning.NoMoreRaidsLine("The band has scattered", RaidForewarning.WarPartyOut(band));
            Assert.Equal("The band has scattered, and no more raids will come from there.", quiet);

            Assert.True(Find.Storyteller.raidAftermath.Forewarning.TryWarn(IncidentDefOf.RaidEnemy, Parms(town), band, town, 8, 3, "", true, new RandomStream(4)));
            Assert.True(RaidForewarning.WarPartyOut(band));
            string honest = RaidForewarning.NoMoreRaidsLine("The band has scattered", RaidForewarning.WarPartyOut(band));
            Assert.DoesNotContain("no more raids will come", honest, System.StringComparison.Ordinal);
            Assert.Contains("no new war party will set out from there", honest, System.StringComparison.Ordinal);
            Assert.Contains("already sent against us", honest, System.StringComparison.Ordinal);
        }
    }
}
