using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// How often maddened beasts come, on a real generated tribal start. The third playtest's letter pile was
    /// mostly packs: a pack weighed half a raid and could come again the next big-threat roll, and a lone tribe
    /// with no hostile neighbour yet had nothing else in the category, so every big threat was a pack. RimWorld
    /// (rimworldwiki.com "Events", event data table) weighs a raid 9.0 to a pack's 2.0 and waits 15 days before
    /// a pack may repeat. That is a colony in wild land; a settlement rising through the eras pushes the wild back,
    /// so here a pack waits a season and a half and stops once the town is industrial (see the content comment). The
    /// wait was 30 days until backlog 119: a town no rival could reach met a pack on nearly every refire, 26 in 900
    /// days, and none killed anyone. A rare danger is a story; a monthly harmless one is noise.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ManhunterFrequencyTests : ContentTestBase
    {
        public ManhunterFrequencyTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static IncidentDef Def(string name) => DefDatabase<IncidentDef>.GetNamed(name);

        [Fact]
        public void A_pack_does_not_come_again_within_a_season_and_a_half_of_the_last()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "beasts-refire", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            Find.TickManager.DebugSetTicksGame(8 * GenDate.TicksPerDay);

            IncidentDef pack = Def("ManhunterPack");
            Assert.True(pack.minRefireDays >= 1.5f * GenDate.DaysPerYear,
                "a pack may come back within " + pack.minRefireDays + " days");
            IncidentParms Parms() => new IncidentParms { target = game.CivilizationTarget, points = 200f };
            Assert.True(pack.Worker.CanFireNow(Parms()), "a pack can come to a fresh tribe on a real map");
            Assert.True(pack.Worker.TryExecute(Parms()));
            int fired = Find.TickManager.TicksGame;

            foreach (int days in new[] { 30, GenDate.DaysPerYear, (int)pack.minRefireDays - 1 })
            {
                Find.TickManager.DebugSetTicksGame(fired + days * GenDate.TicksPerDay);
                Assert.False(pack.Worker.CanFireNow(Parms()), days + " days on, the narrator may not send another pack");
            }
            Find.TickManager.DebugSetTicksGame(fired + (int)pack.minRefireDays * GenDate.TicksPerDay);
            Assert.True(pack.Worker.CanFireNow(Parms()), "after the wait, it may");
        }

        [Fact]
        public void A_settled_land_outgrows_maddened_beasts()
        {
            IncidentDef pack = Def("ManhunterPack");
            Assert.NotNull(pack.maxEra);
            Assert.True(pack.maxEra!.order < EraOrder("Industrial"),
                "packs belong to the ages before the land is cleared; they stop by the industrial age");
            Assert.True(pack.maxEra.order >= EraOrder("Bronze"),
                "a farming people still meets wild beasts for a long while");
        }

        private static int EraOrder(string name) => DefDatabase<global::SimWorld.Research.EraDef>.GetNamed(name).order;

        [Fact]
        public void Among_the_big_threats_a_raid_is_more_than_four_times_as_likely_as_a_pack()
        {
            Assert.True(Def("RaidEnemy").baseChance >= 4f * Def("ManhunterPack").baseChance,
                $"raid {Def("RaidEnemy").baseChance} against pack {Def("ManhunterPack").baseChance}");
            Assert.Equal(0f, Def("RaidEnemy").minRefireDays);
        }
    }
}
