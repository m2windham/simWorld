using SimWorld.Tests.Content;

using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// Exploration only: a long bot run whose log is read by hand, for hunting new failures. Does nothing unless
    /// <c>PIB_DAYS</c> is set, so the suite never pays for it: <c>PIB_WORLD</c> (world seed), <c>PIB_BOT</c> (bot
    /// seed), <c>PIB_APD</c> (actions a day) and <c>PIB_DAYS</c> pick the run; <c>PIB_SOLO=0</c> starts in a world with rivals and <c>PIB_THREATS=0</c> turns raids off. A failure prints the last actions
    /// before it, which is what to turn into a scripted test.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlayerBotExploreTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PlayerBotExploreTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        [Fact]
        public void Explore()
        {
            if (System.Environment.GetEnvironmentVariable("PIB_DAYS") == null) return;
            string world = System.Environment.GetEnvironmentVariable("PIB_WORLD") ?? "bot-a";
            int bot = int.Parse(System.Environment.GetEnvironmentVariable("PIB_BOT") ?? "1");
            int actionsPerDay = int.Parse(System.Environment.GetEnvironmentVariable("PIB_APD") ?? "40");
            int days = int.Parse(System.Environment.GetEnvironmentVariable("PIB_DAYS") ?? "2");
            bool solo = System.Environment.GetEnvironmentVariable("PIB_SOLO") != "0";
            bool threats = System.Environment.GetEnvironmentVariable("PIB_THREATS") != "0";
            var run = new BotRun(world, bot, actionsPerDay, threats: threats, solo: solo);
            bool ok = run.Run(days * global::SimWorld.Sim.GenDate.TicksPerDay);
            output.WriteLine(run.Summary());
            foreach (string l in run.Bot.Log) output.WriteLine(l);
            Assert.True(ok, run.Failure);
        }
    }
}
