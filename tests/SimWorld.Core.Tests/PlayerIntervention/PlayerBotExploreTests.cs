using System.Linq;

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
            int trace = int.Parse(System.Environment.GetEnvironmentVariable("PIB_TRACE") ?? "-1");
            var run = new BotRun(world, bot, actionsPerDay, threats: threats, solo: solo);
            bool ok = true;
            for (int d = 0; d < days && ok; d++)
            {
                var home = run.Home;
                if (trace >= 0 && d >= trace)
                {
                    for (int h = 0; h < 24 && ok; h++)
                    {
                        ok = run.Run(global::SimWorld.Sim.GenDate.TicksPerDay / 24);
                        output.WriteLine(Hour(run, d, h));
                    }
                }
                else ok = run.Run(global::SimWorld.Sim.GenDate.TicksPerDay);
                output.WriteLine("day " + (d + 1) + ": citizens " + home.Citizens.Count + ", deaths " + run.Deaths
                    + ", hungry " + home.Citizens.Count(p => p.needs?.food != null && p.needs.food.CurLevel < 0.1f)
                    + ", mood<0.2 " + home.Citizens.Count(p => p.needs?.mood != null && p.needs.mood.CurLevel < 0.2f)
                    + ", stores " + home.Stores.Sum(kv => kv.Value));
            }
            output.WriteLine(run.Summary());
            foreach (string l in run.Bot.Log) output.WriteLine(l);
            Assert.True(ok, run.Failure);
        }

        /// <summary>One hour of a traced day: who is hungry and what they are doing, against the food on the
        /// map and in the ledger.</summary>
        private static string Hour(BotRun run, int d, int h)
        {
            var map = run.Map!;
            var home = run.Home;
            float onMap = 0f; int stacks = 0;
            foreach (var t in map.listerThings.ThingsInGroup(global::SimWorld.Map.ThingRequestGroup.Item))
            {
                if (!t.def.IsNutritionGivingIngestible) continue;
                onMap += t.def.ingestible!.nutrition * t.stackCount; stacks++;
            }
            float ledger = home.Stores.Where(kv => kv.Key.IsNutritionGivingIngestible).Sum(kv => kv.Key.ingestible!.nutrition * kv.Value);
            var hungry = home.Citizens.Where(p => !p.Dead && p.needs?.food != null && p.needs.food.CurLevel < 0.25f).ToList();
            string jobs = string.Join(",", hungry.GroupBy(p => (p.Spawned ? "" : "OFF:") + (p.Downed ? "downed:" : "") + (p.jobs?.curJob?.def.defName ?? "none"))
                .OrderByDescending(g => g.Count()).Select(g => g.Key + "x" + g.Count()));
            return "  d" + (d + 1) + "h" + h + " alive " + home.Citizens.Count(p => !p.Dead) + " hungry " + hungry.Count
                + " mapFood " + onMap.ToString("0.0") + "/" + stacks + " ledgerFood " + ledger.ToString("0.0")
                + " wanted " + global::SimWorld.AI.HuntingInitiative.NutritionWanted(home, map).ToString("0.0") + " | " + jobs;
        }
    }
}
