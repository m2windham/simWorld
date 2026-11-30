using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Health
{
    /// <summary>
    /// A killing blow that lands on a wound already there still records who struck it.
    ///
    /// <para/><b>What this suite stops happening again.</b> A second blow to the same part merges into the wound
    /// the first one left (<see cref="Hediff_Injury.TryMergeWith"/>). The merge raised the old wound's
    /// <see cref="Hediff.Severity"/>, and the setter re-ran the death check at once, with no
    /// <see cref="DamageInfo"/> to hand, before <see cref="Pawn_HealthTracker.AddHediff(Hediff, BodyPartRecord?, DamageInfo?)"/>
    /// reached its own check that carries the blow. So a citizen beaten to death in a brawl on day 7 of a long
    /// run died "of bruise": no killer, not a violent death, nobody to name in the chronicle. RimWorld's setter
    /// only re-checks on a stage change or a lethal severity, and an injury has neither, so there the blow that
    /// landed is the blow that is recorded. Long run, seed 99, band 20, rivals on, Nov 30.
    /// </summary>
    public class MergedWoundDeathTests : ContentTestBase
    {
        public MergedWoundDeathTests(CoreContentFixture content) : base(content)
        {
        }

        private static DamageDef Blunt => DefDatabase<DamageDef>.GetNamed("Blunt");

        private static BodyPartRecord Torso(Pawn p) => p.health.hediffSet.GetNotMissingParts().First(x => x.IsCorePart);

        /// <summary>Two blows to the torso from the same hand: the first leaves it standing, the second lands on
        /// the same bruise and kills.</summary>
        private static Pawn BeatenTwice(Pawn killer)
        {
            Pawn victim = NewHuman("Victim");
            BodyPartRecord torso = Torso(victim);

            Blunt.Worker.Apply(new DamageInfo(Blunt, 28f, 0f, killer, torso), victim);
            Assert.False(victim.Dead);
            Assert.Single(victim.health.hediffSet.hediffs.OfType<Hediff_Injury>(), h => ReferenceEquals(h.Part, torso));

            Blunt.Worker.Apply(new DamageInfo(Blunt, 28f, 0f, killer, torso), victim);
            return victim;
        }

        [Fact]
        public void The_second_blow_merges_into_the_first_wound()
        {
            Pawn victim = BeatenTwice(NewHuman("Killer"));

            Assert.True(victim.Dead);
            // One wound on the torso, not two: the case is exactly the merge.
            Assert.Single(victim.health.hediffSet.hediffs.OfType<Hediff_Injury>(), h => ReferenceEquals(h.Part, Torso(victim)));
        }

        [Fact]
        public void A_blow_that_kills_through_an_existing_wound_records_the_killer()
        {
            Pawn victim = BeatenTwice(NewHuman("Killer"));

            Assert.True(victim.Dead);
            Assert.Same(Blunt, victim.health.DeathCauseDamage);
            Assert.True(victim.health.DiedViolently);
            Assert.True(victim.health.KilledByAnotherPawn);
        }

        [Fact]
        public void A_wound_that_grows_without_a_blow_still_kills()
        {
            // The death check still runs when a wound grows on its own: only the merge waits for the blow.
            Pawn victim = NewHuman("Victim");
            BodyPartRecord torso = Torso(victim);
            Blunt.Worker.Apply(new DamageInfo(Blunt, 28f, 0f, NewHuman("Killer"), torso), victim);
            Hediff_Injury wound = victim.health.hediffSet.hediffs.OfType<Hediff_Injury>().First(h => ReferenceEquals(h.Part, torso));

            wound.Severity += 28f;

            Assert.True(victim.Dead);
            Assert.False(victim.health.KilledByAnotherPawn);
        }

        [Fact]
        public void A_merged_blow_that_does_not_kill_leaves_one_larger_wound()
        {
            Pawn victim = NewHuman("Victim");
            BodyPartRecord torso = Torso(victim);
            Blunt.Worker.Apply(new DamageInfo(Blunt, 5f, 0f, null, torso), victim);
            Blunt.Worker.Apply(new DamageInfo(Blunt, 5f, 0f, null, torso), victim);

            Assert.False(victim.Dead);
            Hediff_Injury wound = Assert.Single(victim.health.hediffSet.hediffs.OfType<Hediff_Injury>(), h => ReferenceEquals(h.Part, torso));
            Assert.True(wound.Severity > 5f);
            Assert.True(victim.health.summaryHealth.SummaryHealthPercent < 1f);
        }

        [Fact]
        public void Scribe_round_trips_a_death_through_a_merged_wound()
        {
            // The killer goes in the save too: the victim's "harmed me" memory points at them.
            Pawn killer = NewHuman("Killer");
            Pawn victim = BeatenTwice(killer);

            var holder = new DeathAttributionHolder { pawns = new List<Pawn> { killer, victim } };
            string xml = Scribe.SaveToString(holder, "game");
            Pawn.ResetThingIdCounter();
            DeathAttributionHolder loaded = Scribe.Load<DeathAttributionHolder>(xml, "game", out IReadOnlyList<string> errors);

            Assert.True(errors.Count == 0, string.Join(" | ", errors));
            Pawn back = loaded.pawns![1];
            Assert.True(back.Dead);
            Assert.True(back.health.KilledByAnotherPawn);
            Assert.Same(Blunt, back.health.DeathCauseDamage);
        }
    }
}
