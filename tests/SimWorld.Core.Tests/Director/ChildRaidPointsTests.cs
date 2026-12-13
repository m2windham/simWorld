using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Raiders size a party to the people who can fight back. RimWorld Biotech's pawn points (wiki "Raid
    /// points", read 2026-12-13): a baby adds nothing, a child's share rises from nothing at 3 to half at 13,
    /// and to whole at 18. Before, every head counted in full, so a town with more children met the same raid
    /// with fewer defenders.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildRaidPointsTests : ContentTestBase
    {
        public ChildRaidPointsTests(CoreContentFixture content) : base(content)
        {
        }

        private static CivilizationTarget TownOf(int adults, params float[] youngAges)
        {
            var storyteller = new global::SimWorld.Director.Storyteller(
                DefDatabase<StorytellerDef>.GetNamed("Randy_Random"),
                DefDatabase<DifficultyDef>.GetNamed("Medium"));
            Find.Storyteller = storyteller;
            var target = new CivilizationTarget(storyteller);
            for (int i = 0; i < adults; i++) target.pawns.Add(NewHuman("Adult" + i));
            for (int i = 0; i < youngAges.Length; i++)
            {
                Pawn young = NewHuman("Young" + i);
                young.ageTracker.DebugSetAge(youngAges[i]);
                target.pawns.Add(young);
            }
            return target;
        }

        private static float Points(int adults, params float[] youngAges) =>
            StorytellerUtility.DefaultThreatPointsNow(TownOf(adults, youngAges));

        [Fact]
        public void Babies_do_not_make_a_raid_bigger()
        {
            Assert.Equal(Points(10), Points(10, 0.5f, 1f, 2.5f), 3);
        }

        [Fact]
        public void A_child_adds_part_of_a_grown_person_and_more_as_it_grows()
        {
            float adultShare = Points(11) - Points(10);
            Assert.True(adultShare > 0f);

            float eight = Points(10, 8f) - Points(10);
            float thirteen = Points(10, 13f) - Points(10);
            float sixteen = Points(10, 16f) - Points(10);

            Assert.InRange(eight, 0.05f * adultShare, 0.45f * adultShare);
            Assert.InRange(thirteen, 0.45f * adultShare, 0.55f * adultShare);
            Assert.InRange(sixteen, 0.55f * adultShare, 0.95f * adultShare);
            Assert.True(eight < thirteen && thirteen < sixteen);
        }

        [Fact]
        public void A_grown_person_counts_in_full()
        {
            Assert.Equal(Points(11), Points(10, 18f), 3);
            Assert.Equal(Points(11), Points(10, 40f), 3);
        }

        [Fact]
        public void A_town_of_children_is_sized_like_its_grown_people()
        {
            // Same headcount, three of them babies: the raid is sized as for seven, not ten.
            Assert.Equal(Points(7), Points(7, 0f, 1f, 2f), 3);
            Assert.True(Points(7, 0f, 1f, 2f) < Points(10));
        }
    }
}
