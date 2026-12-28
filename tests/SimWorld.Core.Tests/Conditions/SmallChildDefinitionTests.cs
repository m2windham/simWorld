using SimWorld.AI;
using SimWorld.Conditions;
using SimWorld.Pawns;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Conditions
{
    /// <summary>
    /// One line for who is a small child (<see cref="SparedChildren.IsSmallChild"/>): babies and children under 13.
    /// The weather letters drew it from the life stage's developmental stage, which the content files a teenager under
    /// as a child's, so a 15 year old in the heat was counted among "small children or babies" while the raiders and
    /// the cold-work rule called the same person grown enough to fight and to work outdoors.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SmallChildDefinitionTests : ContentTestBase
    {
        public SmallChildDefinitionTests(CoreContentFixture content) : base(content)
        {
        }

        [Theory]
        [InlineData(0.5f, true)]
        [InlineData(6f, true)]
        [InlineData(12f, true)]
        [InlineData(15f, false)]
        [InlineData(30f, false)]
        public void The_weather_letters_the_raiders_and_the_cold_work_rule_agree(float age, bool small)
        {
            Pawn p = NewHuman("Aged" + age);
            p.ageTracker.DebugSetAge(age);
            Assert.Equal(small, SparedChildren.IsSmallChild(p));
            Assert.Equal(small, WeatherHarmWatch.IsSmallChild(p));
            Assert.Equal(small, ChildColdWork.IsSmallChild(p));
        }
    }
}
