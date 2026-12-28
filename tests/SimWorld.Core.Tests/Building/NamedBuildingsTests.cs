using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The recap's "Buildings raised" counts what a townsperson would name (a granary, a well, a smithy), not every
    /// frame finished. It counted each length of wall and fence and each rebuild, and a long run ended on four digits
    /// that told the player nothing; a town's annals record the mill, not the courses of stone.
    /// </summary>
    [Collection("GlobalDefs")]
    public class NamedBuildingsTests : ContentTestBase
    {
        public NamedBuildingsTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        [Theory]
        [InlineData("Wall")]
        [InlineData("WallGranite")]
        [InlineData("WallEarth")]
        [InlineData("Door")]
        [InlineData("Fence")]
        [InlineData("IrrigationChannel")]
        [InlineData("PowerConduit")]
        public void A_piece_of_a_run_is_not_a_building_raised(string defName)
        {
            Assert.True(NamedBuildings.IsPieceOfARun(Def(defName)));
            Assert.False(NamedBuildings.Counts(Def(defName), replacedOne: false));
        }

        [Theory]
        [InlineData("Granary")]
        [InlineData("Well")]
        [InlineData("Smithy")]
        [InlineData("Bed")]
        [InlineData("ResearchBench")]
        [InlineData("Storehouse")]
        public void A_building_a_townsperson_would_name_counts_but_not_when_rebuilt_in_place(string defName)
        {
            Assert.False(NamedBuildings.IsPieceOfARun(Def(defName)));
            Assert.True(NamedBuildings.Counts(Def(defName), replacedOne: false));
            Assert.False(NamedBuildings.Counts(Def(defName), replacedOne: true));
        }

        [Fact]
        public void Finishing_a_wall_and_a_fence_raises_nothing_and_a_well_raises_one()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "named-buildings", subdivisionOverride: 2,
                soloStart: true, bandSize: 20);
            int before = game.RunStory.Built;
            var map = new CoreMap(12, 12, SimWorld.Map.TerrainDefOf.Soil);
            Pawn builder = NewHuman("Mason");
            builder.SetFaction(Find.FactionManager.OfPlayer);
            Assert.True(builder.Faction!.def.isPlayer);

            int x = 2;
            foreach (string frameDef in new[] { "Frame_Wall", "Frame_Wall", "Frame_Fence", "Frame_Well" })
            {
                var frame = (Frame)ThingMaker.MakeThing(Def(frameDef));
                GenSpawn.Spawn(frame, new IntVec3(x, 0, 5), map);
                x += 2;
                frame.CompleteConstruction(builder);
            }

            Assert.Equal(1, game.RunStory.Built - before);
            Assert.Equal(2, map.listerThings.ThingsOfDef(Def("Wall")).Count);
        }
    }
}
