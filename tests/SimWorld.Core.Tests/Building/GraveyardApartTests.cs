using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The dead are buried apart from where people work (backlog 77): no grave and no dump on the ground the
    /// settlement's compound keeps, its work yard, street and house plots, however many graves the town digs.
    /// </summary>
    [Collection("GlobalDefs")]
    public class GraveyardApartTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public GraveyardApartTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static CoreMap NewTown(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(settlement.tile);
            CoreMap map = settlement.InteriorMap!;
            for (int i = 0; i < 2 * ConstructionInitiativeTuning.IntervalTicks; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            return map;
        }

        [Theory]
        [InlineData("graves-apart-1")]
        [InlineData("graves-apart-2")]
        [InlineData("graves-apart-3")]
        public void Forty_graves_dug_one_after_another_keep_off_the_compounds_ground(string seed)
        {
            CoreMap map = NewTown(seed);
            SettlementCompound compound = map.settlementCompound!;
            int dug = 0;
            for (int i = 0; i < 40 && GraveyardSiting.TryFindGraveSlot(map, out IntVec3 slot); i++)
            {
                Assert.False(compound.Reserves(GenAdj.OccupiedRect(slot, default, GraveDefOf.Grave.size)),
                    $"grave {i + 1} at {slot} is on the compound's ground (village {compound.Village}, yard {compound.WorkYard})");
                GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(GraveDefOf.Grave)!), slot, map);
                dug++;
            }
            output.WriteLine($"{dug} graves, village {compound.Village}, yard {compound.WorkYard}, graveyard " +
                (GraveyardSiting.TryGetBounds(map, out CellRect bounds) ? bounds.ToString() : "none"));
            Assert.Equal(40, dug);
        }

        [Fact]
        public void The_dump_keeps_off_the_compounds_ground()
        {
            CoreMap map = NewTown("graves-apart-dump");
            SettlementCompound compound = map.settlementCompound!;
            Assert.True(GraveyardSiting.TryFindPlot(new[] { (6, 6), (4, 4), (3, 3) }, map, 0, 0, null, 0,
                out IntVec3 origin, out int width, out int height));
            var dump = new CellRect(origin.x, origin.z, width, height);
            output.WriteLine($"dump {dump}, village {compound.Village}");
            Assert.False(compound.Reserves(dump), $"the dump at {dump} is on the compound's ground {compound.Village}");
        }
    }
}
