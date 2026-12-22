using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Map
{
    /// <summary>
    /// <see cref="LeverCatalogue.SowableCrops"/>: the crop picker for a field, from content rather than a list the
    /// host carries (which offered potato and rice only, though cotton and comfrey are sowable and the settlement
    /// needs cloth and medicine). Every row must be one <see cref="MapCommands.SetZonePlant"/> accepts, and a row
    /// nobody can sow yet must give the very reason the command's own result gives.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SowableCropsTests : ContentTestBase
    {
        public SowableCropsTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Game NewGame(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);

        private static Settlement Opened(string seed)
        {
            Game game = NewGame(seed);
            Settlement settlement = game.CivilizationTarget.Seat!;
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

        private static IntVec3 PlayerField(Settlement settlement)
        {
            CoreMap map = settlement.InteriorMap!;
            IntVec3 cell = FreeCellNear(map, settlement.Citizens.First(p => p.Spawned).Position);
            map.terrainGrid.SetTerrain(cell, SimWorld.Map.TerrainDefOf.Soil);
            Assert.Equal(MapCommandOutcome.Done, MapCommands.MarkGrowingZone("Plant_Potato", new[] { cell }).Outcome);
            return cell;
        }

        private static void SetPlants(Settlement settlement, int level)
        {
            foreach (Pawn p in settlement.InteriorMap!.mapPawns.AllPawnsSpawned)
            {
                SkillRecord? plants = p.skills?.GetSkill(SkillDefOf.Plants);
                if (plants != null) plants.Level = level;
            }
        }

        [Fact]
        public void No_open_settlement_lists_nothing()
        {
            NewGame("sowable-no-map");
            Assert.Empty(LeverCatalogue.SowableCrops());
        }

        [Fact]
        public void The_picker_lists_every_crop_content_sows_in_open_ground_and_nothing_wild()
        {
            Opened("sowable-list");
            IReadOnlyList<SowableCrop> crops = LeverCatalogue.SowableCrops();
            var names = crops.Select(c => c.DefName).ToList();

            foreach (string crop in new[] { "Plant_Potato", "Plant_Rice", "Plant_Cotton", "Plant_Healroot" })
                Assert.Contains(crop, names);
            Assert.DoesNotContain("Plant_HealrootWild", names);

            // Exactly content's own sowable set, each once.
            var expected = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.plant != null && d.plant.SowableInGround).Select(d => d.defName).OrderBy(n => n, StringComparer.Ordinal);
            Assert.Equal(expected, names.OrderBy(n => n, StringComparer.Ordinal));

            // Field crops before trees, each group by label; a label in words, never the defName.
            int firstTree = crops.TakeWhile(c => !c.IsTree).Count();
            Assert.All(crops.Skip(firstTree), c => Assert.True(c.IsTree));
            Assert.False(crops.Single(c => c.DefName == "Plant_Cotton").IsTree);
            var cropLabels = crops.Take(firstTree).Select(c => c.Label).ToList();
            Assert.Equal(cropLabels.OrderBy(l => l, StringComparer.Ordinal), cropLabels);
            Assert.All(crops, c =>
            {
                Assert.False(string.IsNullOrWhiteSpace(c.Label));
                Assert.NotEqual(c.DefName, c.Label);
                Assert.Equal(c.CanSowNow, c.Reason == null);
            });
        }

        [Fact]
        public void Every_listed_crop_is_accepted_by_the_field_command_with_the_same_reason()
        {
            Settlement settlement = Opened("sowable-accepted");
            SetPlants(settlement, 0); // so some rows (comfrey, the trees) cannot be sown yet
            IntVec3 cell = PlayerField(settlement);

            IReadOnlyList<SowableCrop> crops = LeverCatalogue.SowableCrops();
            Assert.Contains(crops, c => !c.CanSowNow);
            Assert.Contains(crops, c => c.CanSowNow);

            foreach (SowableCrop crop in crops)
            {
                if (crop.DefName == "Plant_Potato") continue; // the field already grows it: NoChange, tested elsewhere
                MapCommandResult result = MapCommands.SetZonePlant(cell, crop.DefName);
                Assert.Equal(MapCommandOutcome.Done, result.Outcome);
                if (crop.CanSowNow)
                    Assert.DoesNotContain("Nobody here can sow", result.Reason);
                else
                    Assert.Contains(crop.Reason!, result.Reason);
            }
        }

        [Fact]
        public void Comfrey_waits_on_a_skilled_grower_and_opens_when_one_arrives()
        {
            Settlement settlement = Opened("sowable-skill");
            int needed = DefDatabase<ThingDef>.GetNamed("Plant_Healroot").plant!.sowMinSkill;
            Assert.True(needed > 0, "Comfrey asks for a skilled grower.");

            SetPlants(settlement, needed - 1);
            SowableCrop comfrey = LeverCatalogue.SowableCrops().Single(c => c.DefName == "Plant_Healroot");
            Assert.False(comfrey.CanSowNow);
            Assert.Contains("Plants " + needed, comfrey.Reason);
            Assert.True(LeverCatalogue.SowableCrops().Single(c => c.DefName == "Plant_Potato").CanSowNow,
                "A crop that asks no skill can always be sown by somebody.");

            Pawn grower = settlement.InteriorMap!.mapPawns.AllPawnsSpawned
                .First(p => !p.Dead && !p.Downed && p.RaceProps.Humanlike && p.skills != null);
            grower.skills!.GetSkill(SkillDefOf.Plants)!.Level = needed;
            comfrey = LeverCatalogue.SowableCrops().Single(c => c.DefName == "Plant_Healroot");
            Assert.True(comfrey.CanSowNow);
            Assert.Null(comfrey.Reason);
        }
    }
}
