using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A death's chronicle tag names the blow where the wound is only how that blow shows on skin. Round 4 review,
    /// hands-off seed 101, day 78: a baby killed in an earthquake was chronicled "(cut)" beside a letter that said
    /// "crushed".
    /// </summary>
    [Collection("GlobalDefs")]
    public class DeathDetailTests : ContentTestBase
    {
        public DeathDetailTests(CoreContentFixture content) : base(content)
        {
        }

        private static HediffDef Hediff(string name) => DefDatabase<HediffDef>.GetNamed(name);

        [Fact]
        public void A_crush_that_cut_the_skin_is_told_as_a_crush()
        {
            Pawn p = NewHuman("Lorcan");
            Hediff cut = HediffMaker.MakeHediff(Hediff("Cut"), p);
            Assert.Equal("crush", StorytellerDeathEvents.DeathDetail(new DamageInfo(global::SimWorld.Building.RoofCollapseDefOf.Crush, 10f), cut));
        }

        [Fact]
        public void A_blade_cut_stays_a_cut_and_a_wound_with_no_blow_keeps_its_name()
        {
            Pawn p = NewHuman("Lorcan");
            Hediff cut = HediffMaker.MakeHediff(Hediff("Cut"), p);
            DamageDef blade = DefDatabase<DamageDef>.GetNamed("Cut");
            Assert.Equal(cut.Label, StorytellerDeathEvents.DeathDetail(new DamageInfo(blade, 10f), cut));
            Assert.Equal(cut.Label, StorytellerDeathEvents.DeathDetail(null, cut));
            Assert.Equal("crush", StorytellerDeathEvents.DeathDetail(new DamageInfo(global::SimWorld.Building.RoofCollapseDefOf.Crush, 10f), null));
        }
    }
}
