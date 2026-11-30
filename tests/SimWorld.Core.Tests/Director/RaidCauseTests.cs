using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A raid letter ends with why the raid came and what its size answers to (<see cref="RaidCause"/>): the
    /// raiders' standing with the player, and whether the settlement's wealth or its numbers drew most of the
    /// strength. Asserted on what a player reads it for, not on the sentence.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidCauseTests : ContentTestBase
    {
        public RaidCauseTests(CoreContentFixture content) : base(content)
        {
            Ablation.Clear();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
            player = NewFaction("Ours", "PlayerCivilization");
        }

        private readonly Faction player;

        private static Faction NewFaction(string name, string defName)
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed(defName), name, "F_" + name);
            Find.FactionManager.Add(f);
            return f;
        }

        private static CivilizationTarget TargetOf(int people, float wealth)
        {
            var target = new CivilizationTarget(Find.Storyteller);
            for (int i = 0; i < people; i++) target.pawns.Add(NewHuman("Person" + i));
            target.PlayerWealthForStoryteller = wealth;
            return target;
        }

        [Fact]
        public void A_sworn_enemy_is_said_to_have_always_been_one()
        {
            Faction rough = NewFaction("the Rough", "RoughOutlanders");
            Assert.True(rough.def.permanentEnemy);
            Assert.Contains("always been enemies", RaidCause.WhyHostile(rough));
        }

        [Fact]
        public void A_faction_that_fell_out_with_you_is_told_by_how_far()
        {
            Faction tribe = NewFaction("the Reed People", "TribalCivilization");
            tribe.SetRelationDirect(player, FactionRelationKind.Hostile, -55);
            player.SetRelationDirect(tribe, FactionRelationKind.Hostile, -55);

            string why = RaidCause.WhyHostile(tribe);
            Assert.Contains("the Reed People", why);
            Assert.Contains("-55", why);
        }

        [Fact]
        public void A_faction_at_war_with_you_is_said_to_be()
        {
            Faction tribe = NewFaction("the Reed People", "TribalCivilization");
            Assert.True(tribe.DeclareWar(player));
            Assert.Contains("at war", RaidCause.WhyHostile(tribe));
        }

        [Fact]
        public void A_poor_crowded_settlement_is_told_its_numbers_drew_the_raid()
        {
            string? why = RaidCause.WhySize(TargetOf(people: 12, wealth: 5000f));
            Assert.NotNull(why);
            Assert.Contains("how many you are", why);
        }

        [Fact]
        public void A_rich_settlement_is_told_its_wealth_drew_the_raid()
        {
            string? why = RaidCause.WhySize(TargetOf(people: 2, wealth: 600000f));
            Assert.NotNull(why);
            Assert.Contains("wealth", why);
        }

        [Fact]
        public void Asking_why_draws_nothing_from_the_random_stream()
        {
            Faction rough = NewFaction("the Rough", "RoughOutlanders");
            CivilizationTarget target = TargetOf(people: 5, wealth: 50000f);

            uint before = Rand.Current.Iterations;
            RaidCause.Describe(rough, target);
            Assert.Equal(before, Rand.Current.Iterations);
        }

        /// <summary>End to end: an unwatched raid's letter carries the why, read before the fight changed the
        /// settlement it was sized from.</summary>
        [Fact]
        public void The_raid_letter_ends_with_why_it_came()
        {
            Faction rough = NewFaction("the Rough", "RoughOutlanders");
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Ashford", 0);
            for (int i = 0; i < 6; i++) settlement.AddCitizen(NewHuman("Villager" + i));
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });

            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            Assert.True(worker.TryExecute(new IncidentParms { target = target, points = 400f, faction = rough }));

            Letter letter = Find.LetterStack.LettersListForReading.Last(l => l.label.StartsWith("Raid:"));
            Assert.Contains("always been enemies", letter.text);
            Assert.Contains("Raids grow", letter.text);
        }
    }
}
