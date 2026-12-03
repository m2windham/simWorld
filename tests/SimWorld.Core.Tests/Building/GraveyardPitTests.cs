using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CorpseThing = SimWorld.Things.Corpse;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The dump is a pit and the pit is filled in (<see cref="GraveyardInitiative"/>): a stranger's body that has
    /// lain in the dump long enough is covered over and leaves the map, so the dump has room for the next fight's
    /// dead and nobody walks past last season's raiders. Before this, a settlement raided every few weeks kept
    /// every body it ever killed, the dump full by day 90 and the rest rotting where they fell. Asserted as
    /// "covered after the wait, not before", never as the literal wait.
    /// </summary>
    public class GraveyardPitTests : ContentTestBase
    {
        public GraveyardPitTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Theirs = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Theirs", "F_Theirs");
        }

        private Faction Ours { get; }

        private Faction Theirs { get; }

        private Settlement NewSettlement() => new Settlement(WorldObjectDefOf.Settlement, 0, Ours, "Pitfield", 0);

        private CorpseThing Dead(CoreMap map, IntVec3 cell, Faction? faction, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            GenSpawn.Spawn(p, cell, map);
            p.health.Kill(null, null);
            Assert.NotNull(p.corpse);
            return p.corpse!;
        }

        /// <summary>A map with its dump laid (by a first stranger far off) and the dump's first cell.</summary>
        private (CoreMap map, Settlement settlement, IntVec3 dumpCell) MapWithDump()
        {
            var map = new CoreMap(80, 80, SimWorld.Map.TerrainDefOf.Soil);
            Settlement settlement = NewSettlement();
            Dead(map, new IntVec3(5, 0, 5), Theirs, "Laid the dump");
            GraveyardInitiative.Run(settlement, map);
            Zone_Stockpile dump = GraveyardInitiative.DumpOf(map)!;
            Assert.NotNull(dump);
            return (map, settlement, dump.Cells[0]);
        }

        private static void AgeBy(CorpseThing body, int ticks) => body.timeOfDeath = (Find.TickManager.TicksGame) - ticks;

        [Fact]
        public void A_strangers_body_that_has_lain_in_the_dump_long_enough_is_covered_over()
        {
            (CoreMap map, Settlement settlement, IntVec3 cell) = MapWithDump();
            CorpseThing raider = Dead(map, cell, Theirs, "Raider");
            AgeBy(raider, GraveyardTuning.CoverDumpedBodiesAfterTicks);

            GraveyardInitiative.Run(settlement, map);

            Assert.True(raider.Destroyed);
            Assert.DoesNotContain(raider, map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse));
            Assert.Empty(map.thingGrid.ThingsListAt(cell).OfType<CorpseThing>());
            Assert.NotNull(GraveyardInitiative.DumpOf(map)); // the pit stays, ready for the next
        }

        [Fact]
        public void A_body_just_laid_in_the_dump_waits_before_the_pit_is_filled()
        {
            (CoreMap map, Settlement settlement, IntVec3 cell) = MapWithDump();
            CorpseThing raider = Dead(map, cell, Theirs, "Raider");
            AgeBy(raider, GraveyardTuning.CoverDumpedBodiesAfterTicks - 1);

            GraveyardInitiative.Run(settlement, map);

            Assert.False(raider.Destroyed);
            Assert.True(raider.Spawned);
        }

        [Fact]
        public void A_body_outside_the_dump_is_not_covered_where_it_lies()
        {
            (CoreMap map, Settlement settlement, IntVec3 cell) = MapWithDump();
            var outside = new IntVec3(70, 0, 70);
            Assert.Null(map.zoneManager.ZoneAt(outside));
            CorpseThing raider = Dead(map, outside, Theirs, "Raider");
            AgeBy(raider, GraveyardTuning.CoverDumpedBodiesAfterTicks * 4);

            GraveyardInitiative.Run(settlement, map);

            Assert.False(raider.Destroyed);
        }

        [Fact]
        public void The_settlements_own_dead_are_never_covered_in_the_pit()
        {
            (CoreMap map, Settlement settlement, IntVec3 cell) = MapWithDump();
            CorpseThing citizen = Dead(map, cell, Ours, "Citizen");
            AgeBy(citizen, GraveyardTuning.CoverDumpedBodiesAfterTicks * 4);

            GraveyardInitiative.Run(settlement, map);

            Assert.False(citizen.Destroyed); // waits for a grave
        }

        [Fact]
        public void A_body_somebody_has_claimed_is_left_for_them()
        {
            (CoreMap map, Settlement settlement, IntVec3 cell) = MapWithDump();
            CorpseThing raider = Dead(map, cell, Theirs, "Raider");
            AgeBy(raider, GraveyardTuning.CoverDumpedBodiesAfterTicks);
            Pawn hauler = NewHuman("Hauler");
            hauler.faction = Ours;
            GenSpawn.Spawn(hauler, new IntVec3(40, 0, 40), map);
            Assert.True(map.reservationManager.Reserve(hauler, raider));

            GraveyardInitiative.Run(settlement, map);

            Assert.False(raider.Destroyed);
        }
    }
}
