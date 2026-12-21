using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A death with no wound and no illness behind it says the cause its killing site declared. Round 4 review,
    /// hands-off seed 101, day 105: "Cecily has died." was a mother lost in childbirth.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DeathCauseLetterTests : ContentTestBase
    {
        public DeathCauseLetterTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            DeathCasualtyList.Clear();
        }

        private static string LetterFor(DeathCause cause, int years)
        {
            Pawn p = NewHuman("Cecily");
            p.ageTracker.ageBiologicalTicks = (long)years * GenDate.TicksPerYear;
            p.health.Kill(null, null, cause);
            return StorytellerDeathEvents.DeathLetterText(p, null, null);
        }

        [Fact]
        public void A_mother_lost_in_childbirth_is_named_so()
        {
            Assert.StartsWith("Cecily died in childbirth.", LetterFor(DeathCause.Childbirth, 36));
        }

        [Fact]
        public void An_old_life_ending_is_named_so()
        {
            Assert.StartsWith("Cecily has died of old age.", LetterFor(DeathCause.Age, 84));
        }

        [Fact]
        public void A_death_off_the_map_names_the_occasion_its_killing_site_declared()
        {
            using (DeathReason.During("in the strike on Silverstead"))
            {
                Assert.StartsWith("Cecily was killed in the strike on Silverstead.", LetterFor(DeathCause.Injury, 30));
            }
            // And only while the scope is open.
            Assert.StartsWith("Cecily has died.", LetterFor(DeathCause.Injury, 30));
        }

        [Fact]
        public void A_cause_nobody_declared_stays_plain()
        {
            Assert.StartsWith("Cecily has died.", LetterFor(DeathCause.Unknown, 40));
        }
    }
}
