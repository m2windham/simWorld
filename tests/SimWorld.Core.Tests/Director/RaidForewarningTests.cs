using System.Collections.Generic;
using System.Linq;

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
    /// A war party is seen before it arrives (<see cref="RaidForewarning"/>, tension C1). Real towns had a watch:
    /// hunters and herders running in, beacon chains, then the telegraph and the radio. A raid of the storyteller's
    /// choosing on a watched town is sighted with a rough size, a direction and an arrival, and queued as the same
    /// people's raid. A band as big as most of the town's fighters cannot hide and is seen at least a day out.
    /// Tests pin the trends and the guarantees, not the tuned hours.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidForewarningTests : ContentTestBase
    {
        public RaidForewarningTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
        }

        private static (Faction player, Faction band) Pair()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var band = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(band);
            player.SetRelationDirect(band, FactionRelationKind.Hostile, -100);
            return (player, band);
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

        private static IncidentDef Raid => IncidentDefOf.RaidEnemy;

        // ---- the watch, by era ----

        [Fact]
        public void Warning_grows_longer_and_misses_fewer_as_the_ages_pass()
        {
            for (int era = 1; era <= 7; era++)
            {
                Assert.True(RaidForewarning.LeadHours(era, false) >= RaidForewarning.LeadHours(era - 1, false), "era " + era);
                Assert.True(RaidForewarning.MissChance(era, false) <= RaidForewarning.MissChance(era - 1, false), "era " + era);
            }
            Assert.True(RaidForewarning.LeadHours(7, false) > RaidForewarning.LeadHours(0, false));
            Assert.True(RaidForewarning.LeadHours(5, true) > RaidForewarning.LeadHours(5, false), "the telegraph adds warning");
            Assert.True(RaidForewarning.MissChance(0, true) < RaidForewarning.MissChance(0, false), "sentries under arms see more");
        }

        // ---- the guarantees ----

        [Fact]
        public void A_band_as_big_as_most_of_the_towns_fighters_is_always_seen_at_least_a_day_out()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(5);
            int big = (int)System.Math.Ceiling(RaidForewarning.MustWarnShare * RaidForewarning.AbleBodied(town));

            for (int seed = 1; seed <= 25; seed++)
            {
                var watch = new RaidForewarning();
                int queuedBefore = Find.Storyteller.incidentQueue.Queued.Count;
                int now = Find.TickManager.TicksGame;

                Assert.True(watch.TryWarn(Raid, Parms(town), band, town, big, 1, "", false, new RandomStream(seed)), "seed " + seed);

                PendingWarParty party = Assert.Single(watch.Pending);
                Assert.True(party.arriveTick - now >= GenDate.TicksPerDay, "seed " + seed + ": " + (party.arriveTick - now) + " ticks");
                Assert.Equal(queuedBefore + 1, Find.Storyteller.incidentQueue.Queued.Count);
                QueuedIncident queued = Find.Storyteller.incidentQueue.Queued.Last();
                Assert.Same(band, queued.faction);
                Assert.True(queued.forced, "the band that was seen is the band that comes");
                Assert.Equal(party.arriveTick, queued.fireTick);
            }
        }

        [Fact]
        public void A_lone_raider_sometimes_slips_past_the_watch_and_an_army_on_campaign_never_does()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(10);
            int seen = 0, missed = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                if (new RaidForewarning().TryWarn(Raid, Parms(town), band, town, 1, 0, "", false, new RandomStream(seed))) seen++;
                else missed++;
                Assert.True(new RaidForewarning().TryWarn(Raid, Parms(town), band, town, 1, 0, "", true, new RandomStream(seed)), "campaign, seed " + seed);
            }
            Assert.True(seen > missed, seen + " seen, " + missed + " missed");
            Assert.True(missed > 0, "a handful should sometimes come unannounced");
        }

        [Fact]
        public void The_warning_letter_gives_size_direction_arrival_and_what_the_town_can_do()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(4);

            Assert.True(new RaidForewarning().TryWarn(Raid, Parms(town), band, town, 8, 3, "They want our grain.", false, new RandomStream(3)));

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading);
            Assert.Equal("War party sighted: Ashford", letter.label);
            Assert.Same(LetterDefOf.ThreatBig, letter.def);
            Assert.Contains("Rough", letter.text, System.StringComparison.Ordinal);
            Assert.Contains("from the north", letter.text, System.StringComparison.Ordinal);
            Assert.Contains("our 4 who can fight", letter.text, System.StringComparison.Ordinal);
            Assert.Contains("They should reach Ashford", letter.text, System.StringComparison.Ordinal);
            Assert.Contains("Take up arms", letter.text, System.StringComparison.Ordinal);
            Assert.EndsWith("They want our grain.", letter.text, System.StringComparison.Ordinal);
            Assert.Contains(Find.Storyteller.Chronicle, line => line.incidentDefName.StartsWith("War party sighted: Rough", System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_sighted_band_arrives_once_and_not_before_it_is_due()
        {
            (_, Faction band) = Pair();
            Settlement town = Town(3);
            var watch = new RaidForewarning();
            Assert.True(watch.TryWarn(Raid, Parms(town), band, town, 3, 2, "", false, new RandomStream(5)));
            PendingWarParty party = watch.Pending[0];

            Assert.True(watch.AnyOnTheRoad(Find.TickManager.TicksGame));
            Assert.Null(watch.ClaimArrival(band, party.arriveTick - 1));
            Assert.Same(party, watch.ClaimArrival(band, party.arriveTick));
            Assert.Null(watch.ClaimArrival(band, party.arriveTick));
            Assert.False(watch.OnTheRoad(band));
        }

        [Fact]
        public void A_band_turns_back_if_a_truce_was_made_while_it_marched()
        {
            (Faction player, Faction band) = Pair();
            Assert.Null(RaidForewarning.WhyTurnedBack(band));

            band.GrantTruce(player, GenDate.TicksPerYear);

            Assert.NotNull(RaidForewarning.WhyTurnedBack(band));
        }

        [Fact]
        public void The_rough_count_is_rough()
        {
            Assert.Equal("one or two", RaidForewarning.RoughSize(2));
            Assert.Contains("4", RaidForewarning.RoughSize(4), System.StringComparison.Ordinal);
            Assert.Equal("about 25, maybe more", RaidForewarning.RoughSize(26));
        }

        [Fact]
        public void A_band_on_the_road_survives_a_save()
        {
            (Faction player, Faction band) = Pair();
            Settlement town = Town(3);
            var watch = new RaidForewarning();
            Assert.True(watch.TryWarn(Raid, Parms(town), band, town, 3, 1, "", true, new RandomStream(9)));
            PendingWarParty before = watch.Pending[0];

            string xml = Scribe.SaveToString(new SaveRoot { factions = { player, band }, watch = watch }, "root");
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            PendingWarParty after = Assert.Single(loaded.watch!.Pending);
            Assert.Equal("Rough", after.faction!.name);
            Assert.Equal(before.arriveTick, after.arriveTick);
            Assert.Equal(before.sightedTick, after.sightedTick);
            Assert.Equal(before.settlementTile, after.settlementTile);
            Assert.Equal(before.settlementName, after.settlementName);
            Assert.Equal(before.side, after.side);
            Assert.Equal(before.toldSize, after.toldSize);
            Assert.Equal(before.toldArriveTick, after.toldArriveTick);
            Assert.True(after.campaign);
            Assert.Equal(1, loaded.watch.WarningsSent);
        }

        private sealed class SaveRoot : IExposable
        {
            public List<Faction> factions = new List<Faction>();
            public RaidForewarning? watch;

            public void ExposeData()
            {
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
                Scribe_Deep.Look(ref watch, "watch");
            }
        }
    }
}
