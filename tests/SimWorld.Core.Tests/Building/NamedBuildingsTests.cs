using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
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
        [InlineData("ResearchBench")]
        [InlineData("Storehouse")]
        [InlineData("WaterPump")]
        [InlineData("WindTurbine")]
        [InlineData("WoodFiredGenerator")]
        [InlineData("Turret_Mini")]
        public void A_building_a_townsperson_would_name_counts_but_not_when_rebuilt_in_place(string defName)
        {
            Assert.False(NamedBuildings.IsPieceOfARun(Def(defName)));
            Assert.True(NamedBuildings.Counts(Def(defName), replacedOne: false));
            Assert.False(NamedBuildings.Counts(Def(defName), replacedOne: true));
        }

        /// <summary>A town of forty-five read 400 to 650 "buildings raised" by day 600: every bed, table and hearth
        /// counted, four or five beds to a house. The furniture and fixtures inside a room are not buildings.</summary>
        [Theory]
        [InlineData("Bed")]
        [InlineData("DiningTable")]
        [InlineData("Furnishing_Bronze")]
        [InlineData("Campfire")]
        [InlineData("PassiveCooler")]
        [InlineData("IronStove")]
        [InlineData("Heater")]
        [InlineData("Sculpture")]
        [InlineData("Grave")]
        [InlineData("FuneralPyre")]
        [InlineData("Battery")]
        [InlineData("TrapSpike")]
        public void Furniture_fixtures_graves_and_traps_are_not_buildings_raised(string defName)
        {
            Assert.False(NamedBuildings.IsPieceOfARun(Def(defName)));
            Assert.False(NamedBuildings.Counts(Def(defName), replacedOne: false));
        }

        [Fact]
        public void A_house_counts_once_when_it_first_stands_whole_and_its_beds_do_not()
        {
            CoreMap.ResetMapIdCounter();
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "named-houses", subdivisionOverride: 3, soloStart: true,
                startTile: global::SimWorld.Tests.Content.WrittenOnSite.Of("named-houses"), bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            Faction faction = settlement.Citizens.First(p => p.Spawned).Faction!;
            CoreMap map = settlement.InteriorMap!;
            for (int i = 0; i < 2000 && map.settlementCompound == null; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("WindbreakShelters"));
            DwellingPlanner.Plan(settlement, map, dormitoryCovered: false);

            List<int> households = DwellingUtility.Households(settlement).Keys.ToList();
            Assert.True(households.Count >= 2);
            int before = game.RunStory.Built;
            for (int i = 0; i < 2; i++)
                Assert.NotNull(ShelterKit.RaiseOnPlot(map, ShelterKit.Rung("House_Paleo"), households[i], faction));

            DwellingPlanner.Plan(settlement, map, dormitoryCovered: false);
            Assert.Equal(2, game.RunStory.Built - before);
            DwellingPlanner.Plan(settlement, map, dormitoryCovered: false);
            Assert.Equal(2, game.RunStory.Built - before);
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
