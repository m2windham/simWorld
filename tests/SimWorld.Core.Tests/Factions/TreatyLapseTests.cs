using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// A treaty with a fixed term warns before it runs out and says when it has, and signing it again reads as a
    /// renewal. Before, a 60-day pact ended in silence and the same pact was "signed" three times (engagement round 4,
    /// builder seed 101, days 50, 110 and 170).
    /// </summary>
    public class TreatyLapseTests : ContentTestBase
    {
        private const int Day = GenDate.TicksPerDay;

        public TreatyLapseTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
        }

        private static (Faction player, Faction them) Pair()
        {
            Faction player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Riverband", "F_Riverband");
            Faction them = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Kin", "F_RedKin");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(them);
            player.SetRelationDirect(them, FactionRelationKind.Neutral, 0);
            return (player, them);
        }

        private static TreatyDef Pact => DefDatabase<TreatyDef>.GetNamed("NonAggressionPact");

        /// <summary>Runs the daily check at the start of every day from <paramref name="fromDay"/> to
        /// <paramref name="toDay"/>, inclusive.</summary>
        private static void Days(int fromDay, int toDay)
        {
            for (int d = fromDay; d <= toDay; d++)
            {
                Find.TickManager.DebugSetTicksGame(d * Day);
                TreatyLapse.Tick(Find.FactionManager);
            }
        }

        private static List<Letter> About(string label) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.Contains(label, StringComparison.Ordinal)).ToList();

        [Fact]
        public void A_pact_left_to_run_out_warns_once_then_says_it_has_run_out_once()
        {
            (Faction player, Faction them) = Pair();
            Find.TickManager.DebugSetTicksGame(10 * Day);
            Assert.True(DiplomacyActions.SignTreaty(player, them, Pact));

            Days(11, 80);

            List<Letter> soon = About("runs out soon");
            List<Letter> gone = About("has run out");
            Assert.Single(soon);
            Assert.Single(gone);
            Assert.Contains("Red Kin", soon[0].text);
            Assert.Contains("day 70", soon[0].text);
            Assert.Contains("making war on us", gone[0].text);
            Assert.True(Find.LetterStack.LettersListForReading.ToList().IndexOf(soon[0]) < Find.LetterStack.LettersListForReading.ToList().IndexOf(gone[0]));
        }

        [Fact]
        public void A_pact_signed_again_before_it_ends_says_nothing_of_running_out_and_is_recorded_as_a_renewal()
        {
            (Faction player, Faction them) = Pair();
            Find.TickManager.DebugSetTicksGame(10 * Day);
            Assert.True(DiplomacyActions.SignTreaty(player, them, Pact));
            Days(11, 60);

            Find.TickManager.DebugSetTicksGame(66 * Day + 100);
            Assert.True(DiplomacyActions.SignTreaty(player, them, Pact));
            Days(67, 80);

            Assert.Empty(About("has run out"));
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Treaty signed:", StringComparison.Ordinal)
                && e.incidentDefName.Contains(", renewed", StringComparison.Ordinal));
        }

        [Fact]
        public void A_first_pact_is_not_called_a_renewal()
        {
            (Faction player, Faction them) = Pair();
            Find.TickManager.DebugSetTicksGame(10 * Day);
            Assert.False(TreatyLapse.WouldRenew(player, them, Pact));
            Assert.True(DiplomacyActions.SignTreaty(player, them, Pact));
            Assert.DoesNotContain(Find.Storyteller.Chronicle, e => e.incidentDefName.Contains(", renewed", StringComparison.Ordinal));
        }

        [Fact]
        public void A_treaty_without_a_term_never_runs_out()
        {
            (Faction player, Faction them) = Pair();
            player.SetRelationDirect(them, FactionRelationKind.Ally, 100);
            Find.TickManager.DebugSetTicksGame(10 * Day);
            Assert.True(DiplomacyActions.SignTreaty(player, them, DefDatabase<TreatyDef>.GetNamed("Alliance")));
            Days(11, 400);
            Assert.Empty(About("runs out"));
            Assert.Empty(About("has run out"));
        }
    }
}
