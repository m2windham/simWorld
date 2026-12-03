using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CorpseThing = SimWorld.Things.Corpse;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Backlog item 63, from main's #102: a stranger's body in the dump is covered by a citizen's hands
    /// (<see cref="WorkGiver_CoverDumpedBody"/>), not by the settlement pass on its own. Asserted as "somebody
    /// walks there, works a while, then the body is gone", never as the literal hour.
    /// </summary>
    public class CoverBodyTests : ContentTestBase
    {
        public CoverBodyTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Theirs = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Theirs", "F_Theirs");
        }

        private Faction Ours { get; }

        private Faction Theirs { get; }

        private static WorkGiver_CoverDumpedBody Giver =>
            (WorkGiver_CoverDumpedBody)DefDatabase<WorkGiverDef>.GetNamed("CoverDumpedBodies").Worker;

        private CorpseThing Dead(CoreMap map, IntVec3 cell, Faction? faction, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            GenSpawn.Spawn(p, cell, map);
            p.health.Kill(null, null);
            Assert.NotNull(p.corpse);
            return p.corpse!;
        }

        private (CoreMap map, IntVec3 dumpCell) MapWithDump()
        {
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 15f };
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, Ours, "Pitfield", 0);
            Dead(map, new IntVec3(5, 0, 5), Theirs, "Laid the dump");
            GraveyardInitiative.Run(settlement, map);
            Zone_Stockpile dump = GraveyardInitiative.DumpOf(map)!;
            Assert.NotNull(dump);
            return (map, dump.Cells[0]);
        }

        private Pawn Digger(CoreMap map)
        {
            Pawn digger = NewHuman("Digger");
            digger.faction = Ours;
            GenSpawn.Spawn(digger, new IntVec3(30, 0, 30), map);
            return digger;
        }

        [Fact]
        public void A_citizen_walks_to_a_body_in_the_dump_digs_a_while_and_covers_it()
        {
            (CoreMap map, IntVec3 cell) = MapWithDump();
            CorpseThing raider = Dead(map, cell, Theirs, "Raider");
            Pawn digger = Digger(map);

            Assert.True(Giver.HasJobOnThing(digger, raider), "A fresh body in the dump is work at once.");
            Job job = Giver.JobOnThing(digger, raider)!;
            Assert.Same(CoverBodyJobDefOf.CoverBody, job.def);
            digger.jobs!.StartJob(job);

            // Well short of the hour's digging: still there.
            RunTicks(JobDriver_CoverBody.CoverBodyTicks / 2, digger);
            Assert.False(raider.Destroyed, "Covering a body takes time.");

            for (int i = 0; i < JobDriver_CoverBody.CoverBodyTicks * 2 && !raider.Destroyed; i++) RunTicks(1, digger);
            Assert.True(raider.Destroyed, "The body is covered over.");
            Assert.NotNull(GraveyardInitiative.DumpOf(map));
        }

        [Fact]
        public void The_settlements_own_dead_and_bodies_outside_the_dump_are_not_this_work()
        {
            (CoreMap map, IntVec3 cell) = MapWithDump();
            CorpseThing citizen = Dead(map, cell, Ours, "Citizen");
            CorpseThing roadside = Dead(map, new IntVec3(50, 0, 50), Theirs, "Roadside");
            Pawn digger = Digger(map);

            Assert.False(Giver.HasJobOnThing(digger, citizen), "The settlement's own dead go to graves, not the pit.");
            Assert.False(Giver.HasJobOnThing(digger, roadside), "A body is carried to the dump first, then covered.");
        }

        [Fact]
        public void A_body_carried_off_mid_dig_ends_the_job_without_covering_anything()
        {
            (CoreMap map, IntVec3 cell) = MapWithDump();
            CorpseThing raider = Dead(map, cell, Theirs, "Raider");
            Pawn digger = Digger(map);
            digger.jobs!.StartJob(Giver.JobOnThing(digger, raider)!);
            RunTicks(10, digger);

            raider.DeSpawn();
            RunTicks(5, digger);

            Assert.False(raider.Destroyed);
            Assert.NotSame(CoverBodyJobDefOf.CoverBody, digger.jobs!.curJob?.def);
        }
    }
}
