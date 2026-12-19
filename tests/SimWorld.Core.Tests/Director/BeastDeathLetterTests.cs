using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A death by an animal with no raid or pack behind it names the animal (round 6 blind review, rusher seed 101,
    /// days 53 and 60: two stewards "bitten to death" with nothing to say by what).
    /// </summary>
    [Collection("GlobalDefs")]
    public class BeastDeathLetterTests : ContentTestBase
    {
        public BeastDeathLetterTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            DeathCasualtyList.Clear();
        }

        [Fact]
        public void A_bite_with_no_occasion_names_the_animal()
        {
            Pawn ines = NewHuman("Ines");
            ines.ageTracker.ageBiologicalTicks = 36L * GenDate.TicksPerYear;
            var dog = new Pawn(Husky, "Rex");
            var bite = new DamageInfo(DefDatabase<DamageDef>.GetNamed("Bite"), 20f, instigator: dog);
            string text = StorytellerDeathEvents.DeathLetterText(ines, bite, null);
            Assert.StartsWith("Ines has been bitten to death.", text);
            Assert.Contains("It was a ", text);
            Assert.Contains(" that killed Ines.", text);
        }

        [Fact]
        public void A_person_s_blow_with_no_occasion_adds_nothing()
        {
            Pawn ines = NewHuman("Ines");
            Pawn other = NewHuman("Other");
            var blow = new DamageInfo(DamageDefOf.Blunt, 20f, instigator: other);
            string text = StorytellerDeathEvents.DeathLetterText(ines, blow, null);
            Assert.DoesNotContain("It was ", text);
        }
    }
}
