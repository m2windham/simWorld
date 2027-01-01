using System;
using SimWorld.Director;
using SimWorld.God.View;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The raiding season's chronicle lines ("The rains: the raiding season is over.") each have a recap title of
    /// their own. Through the generic rule they read "First the rains" and "First the tracks dry" (DougPC recap,
    /// 2027-01-01).
    /// </summary>
    public class RaidingSeasonRecapTitleTests
    {
        [Fact]
        public void Every_season_turn_has_its_own_recap_title()
        {
            foreach (RaidingSeason.LullKind kind in Enum.GetValues(typeof(RaidingSeason.LullKind)))
            {
                string closing = MomentCurator.CategoryForFreeform(RaidingSeason.ChronicleClosing(kind));
                string opening = MomentCurator.CategoryForFreeform(RaidingSeason.ChronicleOpening(kind));
                Assert.True(GodViewSnapshot.TitleByCategory.TryGetValue(closing, out string? end), kind + " closing: " + closing);
                Assert.True(GodViewSnapshot.TitleByCategory.TryGetValue(opening, out string? open), kind + " opening: " + opening);
                Assert.Equal("The raiding season ends", end);
                Assert.Equal("The raiding season opens", open);
            }
        }
    }
}
