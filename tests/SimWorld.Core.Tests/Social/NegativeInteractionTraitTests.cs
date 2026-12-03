using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Social
{
    /// <summary>
    /// Backlog item 63, from main's #105: a person's nature changes how often they insult or slight others
    /// (RimWorld: <c>NegativeInteractionUtility</c>). A gentle person never does it; a sharp-tongued one does it
    /// 2.3 times as often. Asserted as ratios against a plain person, not as weights.
    /// </summary>
    public class NegativeInteractionTraitTests : ContentTestBase
    {
        public NegativeInteractionTraitTests(CoreContentFixture content) : base(content)
        {
            Find.FamilyManager = new FamilyManager();
        }

        [Fact]
        public void A_gentle_person_never_insults_or_slights()
        {
            Pawn gentle = NewHuman("Gentle");
            Pawn other = NewHuman("Other");
            SocialUtility.AddMutualRelation(gentle, other, PawnRelationDefOf.Rival);
            gentle.needs.mood!.CurLevel = 0f;
            gentle.story.traits.GainTrait(new Trait(Trait("Kind")));

            Assert.Equal(0f, InteractionDefOf.Insult.Worker.RandomSelectionWeight(gentle, other));
            Assert.Equal(0f, InteractionDefOf.Slight.Worker.RandomSelectionWeight(gentle, other));
        }

        [Fact]
        public void A_sharp_tongued_person_insults_and_slights_more_often_than_a_plain_one()
        {
            Pawn a = NewHuman("A");
            Pawn b = NewHuman("B");
            float plainInsult = InteractionDefOf.Insult.Worker.RandomSelectionWeight(a, b);
            float plainSlight = InteractionDefOf.Slight.Worker.RandomSelectionWeight(a, b);
            Assert.True(plainInsult > 0f && plainSlight > 0f, "Precondition: a plain stranger can be insulted.");

            a.story.traits.GainTrait(new Trait(Trait("Abrasive")));

            Assert.Equal(plainInsult * NegativeInteractionUtility.AbrasiveSelectionChanceFactor,
                InteractionDefOf.Insult.Worker.RandomSelectionWeight(a, b), 4);
            Assert.Equal(plainSlight * NegativeInteractionUtility.AbrasiveSelectionChanceFactor,
                InteractionDefOf.Slight.Worker.RandomSelectionWeight(a, b), 4);
        }
    }
}
