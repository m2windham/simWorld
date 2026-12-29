using System.Globalization;
using System.Linq;

using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The word of a defence says what the quiet buys and what it does not (<see cref="RaidReputation"/>). The
    /// chronicle used to say raiders "will keep away for a while", and a raid came two days later: a people paying
    /// back a refused tribute, or a war party at war with us, neither of which the quiet holds back. Now it names
    /// the days, which match the quiet actually bought, and who still comes.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RenownWordingTests : ContentTestBase
    {
        private const int Day = GenDate.TicksPerDay;

        public RenownWordingTests(CoreContentFixture content) : base(content) { }

        [Fact]
        public void The_word_names_the_days_the_quiet_lasts_and_who_still_comes()
        {
            var rep = new RaidReputation();
            rep.Notify_RaidRepulsed(0, "Rough", sendLetter: false);
            rep.Notify_RaidRepulsed(Day, "Rough", sendLetter: false);
            int now = 2 * Day;
            string? text = rep.Notify_RaidRepulsed(now, "Rough", sendLetter: false);

            float quiet = RaidReputation.QuietDays(RaidReputation.RenownedAt);
            string days = quiet.ToString("0", CultureInfo.InvariantCulture);

            // The days told are the days bought.
            Assert.Equal(now + (int)(quiet * Day), rep.DeterredUntilTick);
            Assert.True(rep.Deters(rep.DeterredUntilTick - 1));
            Assert.False(rep.Deters(rep.DeterredUntilTick));

            Assert.NotNull(text);
            Assert.Contains("for about " + days + " days no band out for plunder will try us", text);
            Assert.Contains(RaidReputation.StillComes, text);

            string line = Assert.Single(Find.Storyteller.Chronicle.Select(e => e.incidentDefName ?? ""), l => l.StartsWith("Renown: "));
            Assert.Contains("for about " + days + " days", line);
            Assert.Contains(RaidReputation.StillComesShort, line);
            Assert.DoesNotContain("for a while", line);
        }
    }
}
