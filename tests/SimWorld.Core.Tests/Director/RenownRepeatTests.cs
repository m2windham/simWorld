using System.Linq;

using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The year's tally of raids beaten off rolls, so an old victory can drop off as a new one arrives and the
    /// count stands still. Word of the defence spreads when the tally climbs, not every time it is re-reached:
    /// a playtest town heard "the third in the past year" on day 394 and again on day 407.
    /// </summary>
    public class RenownRepeatTests : ContentTestBase
    {
        private const int Day = GenDate.TicksPerDay;

        public RenownRepeatTests(CoreContentFixture content) : base(content) { }

        private static int Letters() =>
            Find.LetterStack.LettersListForReading.Count(l => l.label == "Word of the defence spreads");

        [Fact]
        public void The_same_tally_reached_again_within_the_year_is_not_announced_twice()
        {
            var rep = new RaidReputation();
            int year = RaidReputation.MemoryTicks;
            rep.Notify_RaidRepulsed(0, "Rough");
            rep.Notify_RaidRepulsed(20 * Day, "Rough");
            rep.Notify_RaidRepulsed(40 * Day, "Rough");
            Assert.Equal(1, Letters());

            // The first victory has aged out; this one brings the tally back to three.
            int later = year + 10 * Day;
            rep.Notify_RaidRepulsed(later, "Rough");
            Assert.Equal(3, rep.Remembered(later));
            Assert.Equal(1, Letters());

            // A fourth in the year is news.
            rep.Notify_RaidRepulsed(later + Day, "Rough");
            Assert.Equal(2, Letters());
        }

        [Fact]
        public void A_year_after_the_last_word_the_tally_is_news_again()
        {
            var rep = new RaidReputation();
            for (int i = 0; i < 3; i++) rep.Notify_RaidRepulsed(i * Day, "Rough");
            Assert.Equal(1, Letters());

            int later = 2 * RaidReputation.MemoryTicks;
            for (int i = 0; i < 3; i++) rep.Notify_RaidRepulsed(later + i * Day, "Rough");
            Assert.Equal(2, Letters());
        }

        [Fact]
        public void A_save_remembers_what_word_was_last_given()
        {
            var rep = new RaidReputation();
            for (int i = 0; i < 3; i++) rep.Notify_RaidRepulsed(i * 20 * Day, "Rough");
            RaidReputation back = Scribe.Load<RaidReputation>(Scribe.SaveToString(rep, "rep"), "rep");

            // Back to three as the first ages out: no repeat after the load either.
            int later = RaidReputation.MemoryTicks + 5 * Day;
            Assert.Equal(1, Letters());
            back.Notify_RaidRepulsed(later, "Rough");
            Assert.Equal(1, Letters());
        }
    }
}
