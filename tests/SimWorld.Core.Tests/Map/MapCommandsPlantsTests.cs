using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Map
{
    /// <summary>
    /// <see cref="MapCommands.SetZonePlant"/>: the player chooses what a field grows (RimWorld's
    /// <c>Command_SetPlantToGrow</c>; backlog item 55, from main's #98).
    /// </summary>
    [Collection("GlobalDefs")]
    public class MapCommandsPlantsTests : ContentTestBase
    {
        public MapCommandsPlantsTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static Settlement OpenedSettlement(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        private static IntVec3 FreeCellNear(CoreMap map, IntVec3 near)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            for (int i = 0; i < pattern.Count; i++)
            {
                IntVec3 candidate = near + pattern[i];
                if (!GenGrid.InBounds(candidate, map) || !GenGrid.Standable(candidate, map)) continue;
                if (map.zoneManager.ZoneAt(candidate) != null || map.edificeGrid[candidate] != null) continue;
                return candidate;
            }
            throw new InvalidOperationException("No free cell near " + near + ".");
        }

        private static (CoreMap map, IntVec3 cell) PlayerField(string seed, string crop = "Plant_Potato")
        {
            Settlement settlement = OpenedSettlement(seed);
            CoreMap map = settlement.InteriorMap!;
            IntVec3 cell = FreeCellNear(map, settlement.Citizens.First(p => p.Spawned).Position);
            map.terrainGrid.SetTerrain(cell, SimWorld.Map.TerrainDefOf.Soil);
            Assert.Equal(MapCommandOutcome.Done, MapCommands.MarkGrowingZone(crop, new[] { cell }).Outcome);
            return (map, cell);
        }

        [Fact]
        public void A_players_field_is_told_to_grow_something_else()
        {
            (CoreMap map, IntVec3 cell) = PlayerField("zone-plant-change");
            var zone = (Zone_Growing)map.zoneManager.ZoneAt(cell)!;
            string label = zone.label;

            MapCommandResult result = MapCommands.SetZonePlant(cell, "Plant_Rice");

            Assert.Equal(MapCommandOutcome.Done, result.Outcome);
            Assert.Same(Def("Plant_Rice"), zone.plantDefToGrow);
            Assert.Equal(label, zone.label);
        }

        [Fact]
        public void The_same_crop_is_no_change_and_the_impossible_is_refused()
        {
            (CoreMap map, IntVec3 cell) = PlayerField("zone-plant-refusals");

            Assert.Equal(MapCommandOutcome.NoChange, MapCommands.SetZonePlant(cell, "Plant_Potato").Outcome);
            Assert.Equal(MapCommandOutcome.UnknownDef, MapCommands.SetZonePlant(cell, "NoSuchCrop").Outcome);
            Assert.Equal(MapCommandOutcome.Refused, MapCommands.SetZonePlant(cell, "WoodLog").Outcome);
            Assert.Equal(MapCommandOutcome.OffMap, MapCommands.SetZonePlant(new IntVec3(-1, 0, -1), "Plant_Rice").Outcome);

            IntVec3 bare = FreeCellNear(map, cell);
            Assert.Equal(MapCommandOutcome.Refused, MapCommands.SetZonePlant(bare, "Plant_Rice").Outcome);
        }

        [Fact]
        public void The_settlements_own_comfrey_field_is_handed_to_the_player_and_kept()
        {
            // Without the hand-over the next pass would put comfrey back on it.
            Settlement settlement = OpenedSettlement("zone-plant-adopt");
            CoreMap map = settlement.InteriorMap!;
            CropDemandDef healroot = DefDatabase<CropDemandDef>.GetNamed("HealrootForMedicine");
            IntVec3 cell = FreeCellNear(map, settlement.Citizens.First(p => p.Spawned).Position);
            var comfrey = new Zone_Growing { label = healroot.fieldLabel, plantDefToGrow = healroot.crop, allowSow = false };
            map.zoneManager.RegisterZone(comfrey);
            map.zoneManager.AddCell(comfrey, cell);

            MapCommandResult result = MapCommands.SetZonePlant(cell, "Plant_Potato");

            Assert.Equal(MapCommandOutcome.Done, result.Outcome);
            Assert.NotEqual(healroot.fieldLabel, comfrey.label);
            Assert.True(comfrey.allowSow, "Handed over, it is sown again.");

            CropDemandFields.Run(map, settlement);
            Assert.Same(Def("Plant_Potato"), comfrey.plantDefToGrow);
            Assert.NotSame(comfrey, CropDemandFields.FieldOf(map, healroot.fieldLabel));
        }

        [Fact]
        public void A_crop_nobody_can_sow_yet_is_set_and_the_result_says_so()
        {
            (CoreMap map, IntVec3 cell) = PlayerField("zone-plant-warn");
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned.Where(p => p.RaceProps.Humanlike))
            {
                p.skills!.GetSkill(SkillDefOf.Plants)!.Level = 0;
            }

            MapCommandResult result = MapCommands.SetZonePlant(cell, "Plant_Healroot");

            Assert.Equal(MapCommandOutcome.Done, result.Outcome);
            Assert.Same(Def("Plant_Healroot"), ((Zone_Growing)map.zoneManager.ZoneAt(cell)!).plantDefToGrow);
            Assert.Contains("Unsown for now.", result.Reason);
            Assert.Contains("Needs a grower with Plants ", result.Reason);
        }
    }
}
