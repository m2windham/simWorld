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
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Map
{
    /// <summary>
    /// Two host requests (backlog 11) on the build side of the map seam: each <see cref="BuildableOption"/> carries
    /// the heading the simulation files it under (<see cref="BuildableOption.CategoryDefName"/>), so the host's
    /// Build tab stops grouping by the words in a defName; and a blueprint's <see cref="ThingView.StuffDefName"/>
    /// says what it will be made of, so the inspector can call a planned wall granite.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BuildCategoryAndBlueprintStuffTests : ContentTestBase
    {
        public BuildCategoryAndBlueprintStuffTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static IEnumerable<ThingDef> AllBuildable() =>
            DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.category == ThingCategory.Blueprint && d.entityToBuild is ThingDef)
                .Select(d => (ThingDef)d.entityToBuild!)
                .Distinct();

        private static Settlement Opened(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        private static IntVec3 FreeCell(CoreMap map, ThingDef def, IntVec3 near)
        {
            for (int r = 0; r < 60; r++)
            {
                foreach (IntVec3 c in CellRect.CenteredOn(near, r).EdgeCells)
                {
                    if (!GenGrid.InBounds(c, map) || !GenConstruct.CanPlaceBlueprintAt(def, c, map, out _)) continue;
                    if (GenAdj.OccupiedRect(c, Rot4.North, def.size).Cells.Any(x => map.thingGrid.ThingsListAt(x).Count > 0)) continue;
                    return c;
                }
            }
            throw new System.InvalidOperationException("no free cell for " + def.defName);
        }

        private static IntVec3 Near(Settlement s, CoreMap map) => s.Citizens.First(p => p.Spawned && p.Map == map).Position;

        // ---- the heading ----

        [Fact]
        public void Every_shipped_buildable_is_filed_under_exactly_one_heading()
        {
            List<DesignationCategoryDef> headings = DefDatabase<DesignationCategoryDef>.AllDefsListForReading.ToList();
            Assert.Contains(DesignationCategoryDefOf.Misc, headings);
            foreach (ThingDef def in AllBuildable())
            {
                int listedBy = headings.Count(h => h.buildables != null && h.buildables.Contains(def));
                Assert.True(listedBy == 1, def.defName + " is listed by " + listedBy + " headings; name it under one");
            }
            // Only buildings are filed: no heading lists a blueprint, a frame or an item.
            foreach (DesignationCategoryDef h in headings)
            {
                foreach (ThingDef d in h.buildables ?? new List<ThingDef>())
                    Assert.True(AllBuildable().Contains(d), h.defName + " lists " + d.defName + ", which nothing builds");
            }
        }

        [Fact]
        public void A_heading_orders_and_labels_without_a_def_leaving_the_seam()
        {
            List<DesignationCategoryDef> headings = DefDatabase<DesignationCategoryDef>.AllDefsListForReading.ToList();
            Assert.Equal(headings.Count, headings.Select(h => h.order).Distinct().Count());
            Assert.All(headings, h => Assert.False(string.IsNullOrWhiteSpace(h.label)));
            // The fallback sits last, so whatever falls into it is read after everything filed on purpose.
            Assert.Equal(headings.Max(h => h.order), DesignationCategoryDefOf.Misc.order);
        }

        [Fact]
        public void The_build_list_carries_each_options_heading()
        {
            Opened("buildables-heading");
            BuildCatalogue catalogue = MapViewSnapshot.CaptureBuildables();
            Assert.True(catalogue.HasMap);
            Assert.NotEmpty(catalogue.Options);

            Assert.Equal("Structure", catalogue.Find("Wall")!.CategoryDefName);
            Assert.Equal("structure", catalogue.Find("Wall")!.CategoryLabel);
            Assert.Equal("Furniture", catalogue.Find("Bed")!.CategoryDefName);
            Assert.Equal("Storage", catalogue.Find("StorageHut")!.CategoryDefName);
            Assert.Equal("Structure", catalogue.Find("Door")!.CategoryDefName);

            foreach (BuildableOption option in catalogue.Options)
            {
                DesignationCategoryDef heading = DefDatabase<DesignationCategoryDef>.GetNamed(option.CategoryDefName);
                Assert.Equal(heading.label, option.CategoryLabel);
                Assert.Equal(heading.order, option.CategoryOrder);
            }
            // Walls come before furniture: the order is the simulation's, not the alphabet's.
            Assert.True(catalogue.Find("Wall")!.CategoryOrder < catalogue.Find("Bed")!.CategoryOrder);
        }

        [Fact]
        public void A_building_no_heading_lists_falls_under_misc_rather_than_being_lost()
        {
            ThingDef unlisted = new ThingDef { defName = "Test_UnlistedBuilding", category = ThingCategory.Building };
            Assert.Same(DesignationCategoryDefOf.Misc, DesignationCategoryDef.Of(unlisted));
        }

        // ---- the blueprint's stuff ----

        [Fact]
        public void A_blueprint_says_what_it_will_be_made_of_and_its_frame_says_the_same()
        {
            Settlement settlement = Opened("blueprint-stuff");
            CoreMap map = settlement.InteriorMap!;
            ThingDef wall = DefDatabase<ThingDef>.GetNamed("Wall");
            BuildableOption option = MapViewSnapshot.CaptureBuildables().Find("Wall")!;
            Assert.NotEmpty(option.Stuffs);
            // A stuff the player chose, not the default, so the view cannot be reading the default back.
            string chosen = option.Stuffs.Select(s => s.DefName).FirstOrDefault(d => d != option.DefaultStuffDefName)
                ?? option.Stuffs[0].DefName;

            IntVec3 cell = FreeCell(map, wall, Near(settlement, map));
            Assert.Equal(MapCommandOutcome.Done, MapCommands.PlaceBlueprint("Wall", cell, Rot4.North, chosen).Outcome);
            Blueprint blueprint = map.thingGrid.ThingsListAt(cell).OfType<Blueprint>().Single();
            Assert.Null(blueprint.Stuff);
            Assert.Equal(chosen, blueprint.stuffToUse!.defName);

            ThingView view = MapViewSnapshot.Capture(map).AllThings().Single(t => t.ThingId == blueprint.thingIDNumber);
            Assert.Equal(ThingCategory.Blueprint, view.Category);
            Assert.Equal(chosen, view.StuffDefName);

            // Through a save: stuffToUse is saved, so the first capture after a load says the same.
            string xml = Scribe.SaveToString(Find.CurrentGame!, "game");
            NameUseChecker.Clear();
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            CoreMap reloaded = loaded.World!.worldObjects.OfType<Settlement>().Single(s => s.tile == settlement.tile).InteriorMap!;
            ThingView after = MapViewSnapshot.Capture(reloaded).AllThings().Single(t => t.ThingId == blueprint.thingIDNumber);
            Assert.Equal(chosen, after.StuffDefName);

            // The frame it becomes carries the same stuff as its own.
            Blueprint again = reloaded.thingGrid.ThingsListAt(cell).OfType<Blueprint>().Single();
            Frame frame = again.ReplaceWithFrame();
            ThingView frameView = MapViewSnapshot.Capture(reloaded).AllThings().Single(t => t.ThingId == frame.thingIDNumber);
            Assert.Equal(ThingCategory.Frame, frameView.Category);
            Assert.Equal(chosen, frameView.StuffDefName);
        }

        [Fact]
        public void A_blueprint_of_a_thing_not_made_from_stuff_has_no_stuff()
        {
            Settlement settlement = Opened("blueprint-nostuff");
            CoreMap map = settlement.InteriorMap!;
            ThingDef hut = DefDatabase<ThingDef>.GetNamed("StorageHut");
            Assert.False(hut.MadeFromStuff);
            IntVec3 cell = FreeCell(map, hut, Near(settlement, map));
            Assert.Equal(MapCommandOutcome.Done, MapCommands.PlaceBlueprint("StorageHut", cell).Outcome);
            Blueprint blueprint = map.thingGrid.ThingsListAt(cell).OfType<Blueprint>().Single();
            ThingView view = MapViewSnapshot.Capture(map).AllThings().Single(t => t.ThingId == blueprint.thingIDNumber);
            Assert.Null(view.StuffDefName);
        }
    }
}
