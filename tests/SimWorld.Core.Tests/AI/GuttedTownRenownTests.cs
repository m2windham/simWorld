using System.Collections.Generic;
using System.Linq;

using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A band that broke and ran only counts as beaten off (<see cref="RaidReputation"/>'s renown, and the
    /// "word of the defence spreads" letter) when it did not leave more of the town dead or on the ground than it
    /// lost itself. A playtest's town lost 21 of 26 to one raid of 27 and was told, the same day, that raiders
    /// were keeping away from it. Real neighbours hear the opposite: the place is there for the taking.
    /// </summary>
    public class GuttedTownRenownTests : ContentTestBase
    {
        public GuttedTownRenownTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction ours, Faction theirs) HostilePair()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static List<Pawn> Spawn(CoreMap map, Faction faction, int count, int z, string name)
        {
            var list = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn pawn = NewHuman(name + i);
                pawn.faction = faction;
                GenSpawn.Spawn(pawn, new IntVec3(10 + i, 0, z), map);
                list.Add(pawn);
            }
            return list;
        }

        private static Lord Raid(CoreMap map, Faction raiders, List<Pawn> squad) =>
            LordMaker.MakeNewLord(raiders, new LordJob_AssaultColony(raiders), map, squad);

        private static void DownAll(CoreMap map, IEnumerable<Pawn> pawns)
        {
            foreach (Pawn p in pawns) p.health.ForceDowned = true;
            map.lordManager.LordManagerTick();
        }

        [Fact]
        public void A_band_cut_down_without_hurting_anyone_is_beaten_off()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            (Faction ours, Faction raiders) = HostilePair();
            Spawn(map, ours, 5, 20, "Defender");
            List<Pawn> squad = Spawn(map, raiders, 2, 30, "Raider");
            Raid(map, raiders, squad);

            DownAll(map, squad);

            Assert.Empty(map.lordManager.lords);
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);
        }

        [Fact]
        public void A_band_that_left_more_defenders_down_than_it_lost_is_not_beaten_off()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            (Faction ours, Faction raiders) = HostilePair();
            List<Pawn> defenders = Spawn(map, ours, 5, 20, "Defender");
            List<Pawn> squad = Spawn(map, raiders, 2, 30, "Raider");
            Raid(map, raiders, squad);

            foreach (Pawn d in defenders.Take(3)) d.health.ForceDowned = true;
            DownAll(map, squad);

            Assert.Empty(map.lordManager.lords);
            Assert.Equal(0, Find.Storyteller.raidReputation.RepulsesEver);
        }

        [Fact]
        public void As_many_wounded_as_raiders_lost_is_still_a_defence()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            (Faction ours, Faction raiders) = HostilePair();
            List<Pawn> defenders = Spawn(map, ours, 5, 20, "Defender");
            List<Pawn> squad = Spawn(map, raiders, 2, 30, "Raider");
            Raid(map, raiders, squad);

            foreach (Pawn d in defenders.Take(2)) d.health.ForceDowned = true;
            DownAll(map, squad);

            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);
        }

        [Fact]
        public void The_dead_this_raid_killed_count_against_it_but_earlier_raids_do_not()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            (Faction ours, Faction raiders) = HostilePair();
            Spawn(map, ours, 5, 20, "Defender");
            string raid = global::SimWorld.Director.IncidentDefOf.RaidEnemy.defName;

            // Ten died to raids before this one: no part of its toll.
            Find.Storyteller.deaths.RecordAttributed(raid, 10);
            List<Pawn> first = Spawn(map, raiders, 2, 30, "RaiderA");
            Raid(map, raiders, first);
            DownAll(map, first);
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);

            // This one kills three and loses two.
            List<Pawn> second = Spawn(map, raiders, 2, 32, "RaiderB");
            Raid(map, raiders, second);
            Find.Storyteller.deaths.RecordAttributed(raid, 3);
            DownAll(map, second);
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);
        }

        [Fact]
        public void A_raid_saved_mid_assault_remembers_the_toll_it_started_from()
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            (Faction ours, Faction raiders) = HostilePair();
            Spawn(map, ours, 5, 20, "Defender");
            string raid = global::SimWorld.Director.IncidentDefOf.RaidEnemy.defName;
            Find.Storyteller.deaths.RecordAttributed(raid, 10);
            List<Pawn> squad = Spawn(map, raiders, 2, 30, "Raider");
            Raid(map, raiders, squad);

            string xml = Scribe.SaveToString(new SaveRoot { map = map, factions = new List<Faction> { ours, raiders } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            CoreMap back = loaded.map!;
            Lord lord = Assert.Single(back.lordManager.lords);
            // With the starting toll lost, all ten earlier deaths would be laid at this raid's door.
            Assert.Equal(0, ((LordJob_AssaultColony)lord.LordJob!).DefendersFallen(lord));
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
            }
        }
    }
}
