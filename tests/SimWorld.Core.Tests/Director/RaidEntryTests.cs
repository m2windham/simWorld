using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// director.raids: where a raid walks in. RimWorld's <c>RCellFinder.TryFindRandomPawnEntryCell</c> wants a
    /// standable edge cell that reaches the colony; the port used to take any edge cell, and a squad spawned
    /// into rock stood there searching for work every tick until it froze.
    /// </summary>
    public class RaidEntryTests : ContentTestBase
    {
        public RaidEntryTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static global::SimWorld.Director.IncidentWorker_RaidEnemy NewWorker()
        {
            var def = new global::SimWorld.Director.IncidentDef
            {
                defName = "TestRaidEntry",
                category = global::SimWorld.Director.IncidentCategoryDefOf.ThreatBig,
                workerClass = typeof(global::SimWorld.Director.IncidentWorker_RaidEnemy),
            };
            return (global::SimWorld.Director.IncidentWorker_RaidEnemy)def.Worker;
        }

        /// <summary>
        /// A 30x30 map of rock with three openings: a room in the middle where the town is, a corridor from
        /// the east edge into it, and a sealed pocket on the west edge that is standable but reaches nothing.
        /// </summary>
        private static CoreMap RockMapWithOneWayIn()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            ThingDef rock = DefDatabase<ThingDef>.GetNamed("Granite");
            for (int z = 0; z < 30; z++)
            {
                for (int x = 0; x < 30; x++)
                {
                    bool room = x >= 10 && x <= 19 && z >= 10 && z <= 19;
                    bool corridor = x >= 20 && z >= 14 && z <= 16;
                    bool pocket = x <= 2 && z >= 13 && z <= 17;
                    if (room || corridor || pocket) continue;
                    GenSpawn.Spawn(ThingMaker.MakeThing(rock), new IntVec3(x, 0, z), map);
                }
            }
            return map;
        }

        [Theory]
        [InlineData(3)]
        [InlineData(41)]
        [InlineData(977)]
        public void A_raid_walks_in_where_it_can_reach_the_town(int seed)
        {
            CoreMap map = RockMapWithOneWayIn();
            var town = new IntVec3(15, 0, 15);
            GenSpawn.Spawn(NewHuman("Citizen"), town, map);

            Faction rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            var target = new global::SimWorld.Director.CivilizationTarget { Map = map };
            Rand.Current = new RandomStream(seed);

            var parms = new global::SimWorld.Director.IncidentParms { target = target, points = 200f, faction = rough };
            global::SimWorld.Director.IncidentWorker_RaidEnemy worker = NewWorker();

            Assert.True(worker.TryExecute(parms));
            IReadOnlyList<Pawn> squad = worker.LastRaidPawns!;
            Assert.NotEmpty(squad);
            foreach (Pawn raider in squad)
            {
                Assert.True(GenGrid.Standable(raider.Position, map), raider.Position + " is not standable");
                Assert.True(map.reachability.CanReachCells(raider.Position, town),
                    raider.Position + " cannot reach the town");
            }
        }

        /// <summary>
        /// Backlog 62: a band walks in across open ground. The east edge here is a cave mouth under an
        /// overhanging roof, the only roofless way in is the south edge, and the squad must come from the south.
        /// </summary>
        [Theory]
        [InlineData(3)]
        [InlineData(41)]
        [InlineData(977)]
        public void A_raid_never_walks_in_under_a_roof(int seed)
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            RoofDef roof = DefDatabase<RoofDef>.AllDefsListForReading.First();
            // Roof every edge cell but the middle of the south edge.
            for (int i = 0; i < 30; i++)
            {
                foreach (IntVec3 c in new[] { new IntVec3(i, 0, 0), new IntVec3(i, 0, 29), new IntVec3(0, 0, i), new IntVec3(29, 0, i) })
                {
                    bool open = c.z == 0 && c.x >= 12 && c.x <= 17;
                    if (!open) map.roofGrid.SetRoof(c, roof);
                }
            }
            GenSpawn.Spawn(NewHuman("Citizen"), new IntVec3(15, 0, 15), map);

            Faction rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            var target = new global::SimWorld.Director.CivilizationTarget { Map = map };
            Rand.Current = new RandomStream(seed);
            var parms = new global::SimWorld.Director.IncidentParms { target = target, points = 200f, faction = rough };
            global::SimWorld.Director.IncidentWorker_RaidEnemy worker = NewWorker();

            Assert.True(worker.TryExecute(parms));
            IntVec3 entry = parms.location!.cell;
            Assert.False(GenGrid.Roofed(entry, map), entry + " is under a roof");
            Assert.Equal(0, entry.z);
        }

        /// <summary>
        /// Backlog 62: the raid comes for the town, not for whoever it saw first. A passing trader stands in a
        /// sealed pocket on the west edge; the town is in the middle. Before, the trader was the first humanlike
        /// on the map not of the raiding faction and the entry was chosen to reach him.
        /// </summary>
        [Fact]
        public void A_raid_aims_at_the_town_and_not_at_a_passing_stranger()
        {
            CoreMap map = RockMapWithOneWayIn();
            var trader = NewHuman("Trader");
            GenSpawn.Spawn(trader, new IntVec3(1, 0, 15), map);
            var townsfolk = new List<Pawn>();
            Faction ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Faction rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(rough);
            ours.SetRelationDirect(rough, FactionRelationKind.Hostile, -100);
            for (int i = 0; i < 4; i++)
            {
                Pawn p = NewHuman("Citizen" + i);
                p.faction = ours;
                GenSpawn.Spawn(p, new IntVec3(13 + i, 0, 15), map);
                townsfolk.Add(p);
            }

            IntVec3? aim = global::SimWorld.Director.IncidentWorker_RaidEnemy.RaidTarget(map, rough, null);
            Assert.NotNull(aim);
            Assert.Contains(townsfolk, p => p.Position == aim!.Value);
        }

        /// <summary>The citizens of the settlement the raid came for are the target, and of them the one in the
        /// middle of where the people are: an outlying woodcutter is not the town.</summary>
        [Fact]
        public void The_target_is_the_settlement_s_people_nearest_the_middle_of_them()
        {
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Faction ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Faction rough = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(rough);
            ours.SetRelationDirect(rough, FactionRelationKind.Hostile, -100);
            var town = new global::SimWorld.World.Settlement(global::SimWorld.World.WorldObjectDefOf.Settlement, 1, ours, "Town", 0);
            var cells = new[] { new IntVec3(20, 0, 20), new IntVec3(21, 0, 20), new IntVec3(20, 0, 21), new IntVec3(2, 0, 38) };
            var people = new List<Pawn>();
            foreach (IntVec3 c in cells)
            {
                Pawn p = NewHuman("Citizen" + c.x + "_" + c.z);
                town.AddCitizen(p);
                GenSpawn.Spawn(p, c, map);
                people.Add(p);
            }
            // A stranger hostile to the raiders, nearer the edge, who is not of the town.
            Pawn stranger = NewHuman("Stranger");
            stranger.faction = ours;
            GenSpawn.Spawn(stranger, new IntVec3(38, 0, 1), map);

            IntVec3? aim = global::SimWorld.Director.IncidentWorker_RaidEnemy.RaidTarget(map, rough, town);
            Assert.NotNull(aim);
            Assert.NotEqual(new IntVec3(2, 0, 38), aim!.Value);
            Assert.NotEqual(stranger.Position, aim.Value);
            Assert.Contains(people.Take(3), p => p.Position == aim.Value);
        }
    }
}
