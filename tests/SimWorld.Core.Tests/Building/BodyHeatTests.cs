using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// People warm the room they are in (<see cref="BodyHeat"/>, backlog 94 and 122). Pinned as behaviour: a
    /// household asleep in a small hut keeps it several degrees above a frost outside, one person in a big hall
    /// barely warms it, an empty room only follows the outdoor air, and people in the open warm nothing.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BodyHeatTests : ContentTestBase
    {
        public BodyHeatTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap(float outdoor) =>
            new CoreMap(20, 20, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = outdoor };

        /// <summary>A walled, roofed room of <paramref name="w"/> by <paramref name="h"/> inside, its lower-left
        /// inner cell at (2, 2), a door in its east wall, its air at the outdoor temperature.</summary>
        private static void BuildRoom(CoreMap map, int w, int h)
        {
            var shell = new CellRect(1, 1, w + 2, h + 2);
            var door = new IntVec3(shell.maxX, 0, shell.minZ + shell.Height / 2);
            foreach (IntVec3 c in shell.EdgeCells)
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(c == door ? "Door" : "Wall")), c, map);
            }
            foreach (IntVec3 c in shell.Cells) map.roofGrid.SetRoof(c, SimWorld.Map.RoofDefOf.RoofConstructed);
            map.MapTick();
            Assert.False(map.roomTracker.RoomAt(new IntVec3(2, 0, 2))!.Group.UsesOutdoorTemperature);
            map.roomTracker.RoomAt(new IntVec3(2, 0, 2))!.Group.temperature = map.outdoorTemperature;
        }

        /// <summary>Puts <paramref name="count"/> people to sleep in the room, the way the game does: tired enough
        /// that they lie down where they are.</summary>
        private static void People(CoreMap map, int count, int w)
        {
            for (int i = 0; i < count; i++)
            {
                Pawn p = NewHuman("Sleeper " + i);
                GenSpawn.Spawn(p, new IntVec3(2 + i % w, 0, 2 + i / w), map);
                p.needs.rest!.CurLevel = 0f;
            }
        }

        /// <summary>Runs the map, keeping everyone exhausted so they sleep through it where they lay down.</summary>
        private static void Run(CoreMap map, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (i % 250 == 0)
                {
                    foreach (Pawn p in map.mapPawns.AllPawnsSpawned) p.needs.rest!.CurLevel = 0f;
                }
                Find.TickManager.DoSingleTick();
                map.MapTick();
            }
        }

        private static float Air(CoreMap map) => map.roomTracker.RoomAt(new IntVec3(2, 0, 2))!.Temperature;

        /// <summary>
        /// Six people in a 12-cell hut in a frost of -1 C: about 600 W into a small shelter keeps it several degrees
        /// above the air outside (about 5 C in this model), as a family sleeping together in a sod or earth lodge
        /// does, and nowhere near what a fire would give.
        /// </summary>
        [Fact]
        public void A_household_in_a_small_hut_keeps_it_several_degrees_above_a_frost()
        {
            CoreMap map = NewMap(-1f);
            BuildRoom(map, 3, 4);
            People(map, 6, 3);
            Run(map, 30000);
            float rise = Air(map) - map.outdoorTemperature;
            Assert.InRange(rise, 3f, 9f);
            Assert.All(map.mapPawns.AllPawnsSpawned, p => Assert.Equal(map.roomTracker.RoomAt(new IntVec3(2, 0, 2)), map.roomTracker.RoomAt(p.Position)));
        }

        /// <summary>The same room left empty only follows the outdoor air, and one person in a big hall barely warms it.</summary>
        [Fact]
        public void An_empty_room_follows_the_outdoor_air_and_one_person_barely_warms_a_hall()
        {
            CoreMap empty = NewMap(-1f);
            BuildRoom(empty, 3, 4);
            Run(empty, 30000);
            Assert.InRange(Air(empty) - empty.outdoorTemperature, -0.5f, 0.5f);

            CoreMap hall = NewMap(-1f);
            BuildRoom(hall, 12, 12);
            People(hall, 1, 12);
            Run(hall, 30000);
            float rise = Air(hall) - hall.outdoorTemperature;
            Assert.True(rise > 0f, "a person in a closed hall warmed nothing");
            Assert.True(rise < 1f, "one person warmed a 144-cell hall by " + rise + " degrees");
        }

        /// <summary>In warm weather a full house is no hotter for the people in it: they open it up once the air
        /// is past comfortable, so body heat never pushes a room above the top of their comfortable range.</summary>
        [Fact]
        public void A_full_house_in_warm_weather_gets_no_hotter_than_comfortable()
        {
            CoreMap map = NewMap(24f);
            BuildRoom(map, 3, 4);
            People(map, 6, 3);
            Run(map, 30000);
            float top = BodyHeat.VentAbove(map.mapPawns.AllPawnsSpawned[0]);
            Assert.True(Air(map) <= System.Math.Max(top, map.outdoorTemperature) + 0.5f,
                "six sleepers pushed a warm room to " + Air(map) + " C, past the comfortable top " + top + " C");
        }

        /// <summary>People in the open warm nothing: there is no room to hold the heat, and the outdoor air is
        /// untouched.</summary>
        [Fact]
        public void People_in_the_open_warm_nothing()
        {
            CoreMap map = NewMap(-1f);
            map.MapTick();
            People(map, 6, 3);
            Run(map, 600);
            Assert.Equal(-1f, map.outdoorTemperature);
            Assert.True(map.roomTracker.RoomAt(new IntVec3(2, 0, 2))!.Group.UsesOutdoorTemperature);
            Assert.Equal(-1f, Air(map));
        }
    }
}
