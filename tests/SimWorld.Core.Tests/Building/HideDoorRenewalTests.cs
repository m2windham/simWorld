using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreBuilding = SimWorld.Building.Building;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A plank door for the hide flap once there is timber (<see cref="MaterialLadder.ReplaceMakeshiftDoors"/>). A town
    /// on a treeless map hangs its doors as hide flaps or woven mats (<see cref="HideDoorTests"/>); once logs come (a
    /// trade, a tree line grown back) a household fits a plank door, the flap standing until the planks are hung. These
    /// pin the swap happening with logs to spare and only then, never leaving the doorway open, a few at a time, and
    /// the player's own hide door left as the player chose it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HideDoorRenewalTests : ContentTestBase
    {
        private static readonly IntVec3 HouseCorner = new IntVec3(20, 0, 10);

        public HideDoorRenewalTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        private static ThingDef Hides => Def("Leather_Plain");

        private static ThingDef Door => CompoundThingDefOf.Door;

        /// <summary>Logs a wooden door is held to: its cost, with renewal's reserve.</summary>
        private static int LogsToSpare => (int)System.Math.Ceiling(Door.CostListCountFor(Wood, Wood) * RenewalTuning.MaterialReserve);

        private static Faction Ours() => new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");

        private static void Spawn(CoreMap map, ThingDef def, int count, IntVec3 at)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, at, map);
        }

        private static void PlantTrees(CoreMap map, int count)
        {
            foreach (IntVec3 c in map.AllCells.Where(x => x.x % 3 == 0 && x.z < 6 && map.thingGrid.ThingsListAt(x).Count == 0 && GenGrid.Standable(x, map)).Take(count).ToList())
            {
                var tree = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Plant_TreePoplar")), c, map);
                tree.Growth = 1f;
            }
        }

        /// <summary>A whole pit house on a map with no tree and no log, its door a hide flap the town hung.</summary>
        private static (CoreMap Map, Dwelling House, CoreBuilding Flap) PitHouseWithAHideDoor(Faction faction)
        {
            var map = new CoreMap(40, 30, TerrainDefOf.Soil);
            DwellingDef def = ShelterKit.Rung("House_Meso");
            var house = new Dwelling(def, new CellRect(HouseCorner.x, HouseCorner.z, def.Size.x, def.Size.z), Rot4.North);
            ShelterKit.Compound(map).dwellings.Add(house);
            CoreBuilding? flap = null;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in house.Parts)
            {
                ThingDef part;
                ThingDef? stuff;
                if (kind == DwellingPartKind.Door)
                {
                    part = Door;
                    stuff = Hides;
                }
                else
                {
                    (part, stuff) = DwellingUtility.PartDef(map, house, kind);
                    if (part.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(part);
                }
                Thing built = GenSpawn.Spawn(ThingMaker.MakeThing(part, stuff), cell, map, rot);
                built.SetFaction(faction);
                if (kind == DwellingPartKind.Door) flap = (CoreBuilding)built;
            }
            Assert.NotNull(flap);
            Assert.False(ObtainableStuff.WoodCanCome(map, Door));
            return (map, house, flap!);
        }

        private static CoreBuilding StandingDoor(CoreMap map, IntVec3 cell, ThingDef stuff, Faction? faction)
        {
            var door = (CoreBuilding)GenSpawn.Spawn(ThingMaker.MakeThing(Door, stuff), cell, map);
            if (faction != null) door.SetFaction(faction);
            return door;
        }

        private static IEnumerable<Blueprint> DoorSites(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().Where(b => ReferenceEquals(b.EntityToBuild, Door));

        [Fact]
        public void A_hide_door_becomes_a_plank_door_once_logs_are_to_spare_and_the_doorway_is_never_open()
        {
            Faction ours = Ours();
            (CoreMap map, Dwelling house, CoreBuilding flap) = PitHouseWithAHideDoor(ours);
            IntVec3 doorCell = flap.Position;
            uint draws = Rand.Current.Iterations;

            // No wood: the flap stays.
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Empty(DoorSites(map));

            // Logs arrive (a trade): a plank door is planned over the flap, which still stands.
            Spawn(map, Wood, LogsToSpare, new IntVec3(5, 0, 5));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Blueprint site = Assert.Single(DoorSites(map));
            Assert.Equal(doorCell, site.Position);
            Assert.Same(Wood, site.stuffToUse);
            Assert.Same(flap, GenConstruct.ThingToReplace(site));
            Assert.True(flap.Spawned);
            Assert.Equal(draws, Rand.Current.Iterations);

            // A builder carries real logs to it and hangs it. At no step is the doorway without a door.
            Pawn builder = NewHuman("Builder");
            builder.SetFaction(ours);
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            GenSpawn.Spawn(builder, new IntVec3(6, 0, 6), map);
            for (int step = 0; step < 80 && map.listerThings.ThingsOfDef(Door).Any(d => ReferenceEquals(d.Stuff, Hides)); step++)
            {
                RunTicks(50, builder);
                Assert.IsAssignableFrom<SimWorld.Building.Door>(map.edificeGrid[doorCell]);
                Assert.True(house.IsComplete(map), "the house stands whole while its door is rebuilt");
            }

            Thing door = Assert.Single(map.listerThings.ThingsOfDef(Door));
            Assert.Equal(doorCell, door.Position);
            Assert.Same(Wood, door.Stuff);
            Assert.False(flap.Spawned);
            Assert.True(house.IsComplete(map));
            Assert.True(door.MaxHitPoints > flap.MaxHitPoints, "a plank door outlasts the flap it replaced");
            Assert.Empty(DoorSites(map));
            // The plank door is the town's, and is no makeshift: nothing more is planned.
            Assert.Same(ours, door.Faction);
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
        }

        [Fact]
        public void A_hide_door_stays_hide_while_the_wood_is_only_standing_or_already_owed()
        {
            (CoreMap map, Dwelling _, CoreBuilding flap) = PitHouseWithAHideDoor(Ours());

            // A grown tree line: wood could come, but no log is cut, and the town does not plan on timber it has not got.
            PlantTrees(map, 6);
            Assert.True(ObtainableStuff.WoodCanCome(map, Door));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));

            // Logs in hand, but a bed waiting on them has first call.
            var bed = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(ConstructionThingDefOf.Bed)!);
            bed.stuffToUse = Wood;
            GenSpawn.Spawn(bed, new IntVec3(3, 0, 20), map);
            Spawn(map, Wood, bed.ThingCountNeeded(Wood) + LogsToSpare - 1, new IntVec3(5, 0, 8));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Empty(DoorSites(map));
            Assert.Same(Hides, flap.Stuff);
            Assert.True(flap.Spawned);

            // One log more and there is wood to spare after the bed.
            Spawn(map, Wood, 1, new IntVec3(6, 0, 8));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
        }

        [Fact]
        public void A_few_doors_at_a_time_the_most_worn_flap_first()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Faction ours = Ours();
            CoreBuilding a = StandingDoor(map, new IntVec3(10, 0, 10), Hides, ours);
            CoreBuilding b = StandingDoor(map, new IntVec3(14, 0, 10), Hides, ours);
            CoreBuilding c = StandingDoor(map, new IntVec3(18, 0, 10), Def("Cloth"), ours);
            c.HitPoints = c.MaxHitPoints / 3;
            Spawn(map, Wood, LogsToSpare * 10, new IntVec3(5, 0, 5));

            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Same(c, GenConstruct.ThingToReplace(Assert.Single(DoorSites(map))));
            // One under way fills a budget of one; a budget of two takes one more, in map order.
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 2));
            Assert.Contains(DoorSites(map), s => ReferenceEquals(GenConstruct.ThingToReplace(s), a));
            Assert.DoesNotContain(DoorSites(map), s => ReferenceEquals(GenConstruct.ThingToReplace(s), b));
            Assert.Equal(2, DoorSites(map).Count());
        }

        [Fact]
        public void The_players_own_hide_door_a_heritage_door_and_a_wooden_door_are_left_alone()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Faction ours = Ours();
            CoreBuilding chosen = StandingDoor(map, new IntVec3(10, 0, 10), Hides, ours);
            chosen.stuffChosenByPlayer = true;
            CoreBuilding kept = StandingDoor(map, new IntVec3(14, 0, 10), Hides, ours);
            kept.isHeritage = true;
            StandingDoor(map, new IntVec3(18, 0, 10), Wood, ours);
            StandingDoor(map, new IntVec3(22, 0, 10), Hides, faction: null); // a ruin's, not the town's
            Spawn(map, Wood, LogsToSpare * 10, new IntVec3(5, 0, 5));

            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 4));
            Assert.Empty(DoorSites(map));
        }

        [Fact]
        public void A_stuff_the_player_named_reaches_the_built_door_and_the_material_passes_keep_it()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Door)!);
            bp.stuffToUse = Hides;
            bp.stuffChosenByPlayer = true;
            GenSpawn.Spawn(bp, new IntVec3(15, 0, 15), map);
            ThingDef steel = Def("Steel");
            Spawn(map, steel, Door.CostListCountFor(steel, steel) * 2, new IntVec3(5, 0, 5));

            // Spare metal does not take the player's hide door, as it takes the town's own (HideDoorTests).
            Assert.Equal(0, MaterialLadder.UpgradeBlueprints(map));
            Assert.Same(Hides, bp.stuffToUse);

            Frame frame = bp.ReplaceWithFrame();
            Assert.True(frame.stuffChosenByPlayer);
            frame.AddMaterial(Hides, Door.CostListCountFor(Hides, Hides));
            Pawn builder = NewHuman("Builder");
            builder.SetFaction(Ours());
            GenSpawn.Spawn(builder, new IntVec3(6, 0, 6), map);
            var built = (CoreBuilding)frame.CompleteConstruction(builder);
            Assert.True(built.stuffChosenByPlayer);
            Assert.Same(Hides, built.Stuff);

            Spawn(map, Wood, LogsToSpare * 4, new IntVec3(8, 0, 8));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 2));
        }

        [Fact]
        public void The_players_choice_and_a_door_replacement_survive_a_save()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            CoreBuilding chosen = StandingDoor(map, new IntVec3(10, 0, 10), Hides, faction: null);
            chosen.stuffChosenByPlayer = true;
            CoreBuilding flap = StandingDoor(map, new IntVec3(14, 0, 10), Hides, faction: null);
            Frame replacing = GenConstruct.PlaceReplacement(Door, Wood, flap.Position, map)!.ReplaceWithFrame();
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Door)!);
            bp.stuffToUse = Hides;
            bp.stuffChosenByPlayer = true;
            GenSpawn.Spawn(bp, new IntVec3(18, 0, 10), map);
            Frame chosenFrame = ((Blueprint)GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Door)!), new IntVec3(22, 0, 10), map)).ReplaceWithFrame();
            chosenFrame.stuffChosenByPlayer = true;
            Assert.False(replacing.stuffChosenByPlayer);

            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            var doors = loaded.listerThings.ThingsOfDef(Door).Cast<CoreBuilding>().ToList();
            Assert.True(doors.Single(d => d.Position == chosen.Position).stuffChosenByPlayer);
            Assert.False(doors.Single(d => d.Position == flap.Position).stuffChosenByPlayer);
            Assert.True(loaded.thingGrid.ThingsListAt(bp.Position).OfType<Blueprint>().Single().stuffChosenByPlayer);
            Assert.True(loaded.thingGrid.ThingsListAt(chosenFrame.Position).OfType<Frame>().Single().stuffChosenByPlayer);

            // The flap still holds its doorway beneath its replacement's frame.
            Frame back = loaded.thingGrid.ThingsListAt(flap.Position).OfType<Frame>().Single();
            Assert.Same(Wood, back.Stuff);
            Assert.IsAssignableFrom<SimWorld.Building.Door>(loaded.edificeGrid[flap.Position]);
            Assert.Same(Hides, loaded.edificeGrid[flap.Position]!.Stuff);
            Assert.NotNull(GenConstruct.ThingToReplace(back));
        }
    }
}
