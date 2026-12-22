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
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Map
{
    /// <summary>
    /// <see cref="MapCommands.CheckPlacement"/>: the read a host tints its placement ghost from, before the click.
    /// The point of it is that it agrees with the click. Every building game players know shows green or red
    /// before the click; a ghost that is green where the click is then refused teaches the player not to trust it.
    /// So each test asks the check first and then places, and the two must give the same outcome in the same words.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlacementCheckTests : ContentTestBase
    {
        public PlacementCheckTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement OpenedSettlement(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        private static IntVec3 FreeCellNear(CoreMap map, ThingDef def, IntVec3 near)
        {
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            for (int i = 0; i < pattern.Count; i++)
            {
                IntVec3 c = near + pattern[i];
                if (GenGrid.InBounds(c, map) && GenConstruct.CanPlaceBlueprintAt(def, c, map, out _)
                    && !map.thingGrid.ThingsListAt(c).Any(t => t is Pawn))
                {
                    return c;
                }
            }
            throw new InvalidOperationException("No free cell near " + near + ".");
        }

        private static int BlueprintsOn(CoreMap map) => map.listerThings.AllThings.Count(t => t is Blueprint);

        [Fact]
        public void A_free_cell_checks_green_places_nothing_and_then_the_click_is_accepted()
        {
            Settlement settlement = OpenedSettlement("check-free");
            CoreMap map = settlement.InteriorMap!;
            IntVec3 near = settlement.Citizens.First(p => p.Spawned && p.Map == map).Position;
            IntVec3 site = FreeCellNear(map, DefDatabase<ThingDef>.GetNamed("Wall"), near);
            int before = BlueprintsOn(map);

            MapCommandResult check = MapCommands.CheckPlacement("Wall", site);

            Assert.Equal(MapCommandOutcome.Done, check.Outcome);
            Assert.Equal(before, BlueprintsOn(map));
            Assert.Equal(MapCommandOutcome.Done, MapCommands.PlaceBlueprint("Wall", site).Outcome);
            Assert.Equal(before + 1, BlueprintsOn(map));
        }

        [Fact]
        public void An_occupied_cell_checks_red_with_the_same_words_the_click_gets()
        {
            Settlement settlement = OpenedSettlement("check-occupied");
            CoreMap map = settlement.InteriorMap!;
            IntVec3 near = settlement.Citizens.First(p => p.Spawned && p.Map == map).Position;
            IntVec3 site = FreeCellNear(map, DefDatabase<ThingDef>.GetNamed("Wall"), near);
            Assert.Equal(MapCommandOutcome.Done, MapCommands.PlaceBlueprint("Wall", site).Outcome);

            MapCommandResult check = MapCommands.CheckPlacement("Wall", site);
            MapCommandResult click = MapCommands.PlaceBlueprint("Wall", site);

            Assert.Equal(MapCommandOutcome.Occupied, check.Outcome);
            Assert.Equal(click.Outcome, check.Outcome);
            Assert.Equal(click.Reason, check.Reason);
        }

        [Fact]
        public void Off_map_and_unknown_things_check_red_as_the_click_would()
        {
            Settlement settlement = OpenedSettlement("check-offmap");
            CoreMap map = settlement.InteriorMap!;
            var offMap = new IntVec3(map.Size.x + 3, 0, map.Size.z + 3);

            Assert.Equal(MapCommandOutcome.OffMap, MapCommands.CheckPlacement("Wall", offMap).Outcome);
            Assert.Equal(MapCommandOutcome.UnknownDef, MapCommands.CheckPlacement("NoSuchThingAtAll", IntVec3.Zero).Outcome);
        }

        [Fact]
        public void A_refusal_reads_as_a_sentence()
        {
            Assert.Equal("Out of bounds.", MapCommands.AsSentence("out of bounds"));
            Assert.Equal("Already a sentence.", MapCommands.AsSentence("Already a sentence."));
        }
    }
}
