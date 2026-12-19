using System.Linq;

using SimWorld.AI;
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
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CorpseThing = SimWorld.Things.Corpse;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The enemy dead give up their arms and metal armour before they are covered (<see cref="SpoilsOfBattle"/>):
    /// a stranger's spear and mail shirt are left lying when the dump is filled in, the shirt they wore goes into the
    /// ground with them, and the town's own dead keep what they wore.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SpoilsOfBattleTests : ContentTestBase
    {
        public SpoilsOfBattleTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            Ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Theirs = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Theirs", "F_Theirs");
        }

        private Faction Ours { get; }

        private Faction Theirs { get; }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static WorkGiver_CoverDumpedBody Giver =>
            (WorkGiver_CoverDumpedBody)DefDatabase<WorkGiverDef>.GetNamed("CoverDumpedBodies").Worker;

        private CorpseThing ArmedDead(CoreMap map, IntVec3 cell, Faction faction, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("MeleeWeapon_Spear"), Def("Bronze")));
            p.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(Def("Apparel_ChainShirt"), Def("Iron")));
            p.apparel.Wear((ThingWithComps)ThingMaker.MakeThing(Def("Apparel_Shirt"), Def("Cloth")));
            GenSpawn.Spawn(p, cell, map);
            p.health.Kill(null, null);
            Assert.NotNull(p.corpse);
            return p.corpse!;
        }

        private (CoreMap map, IntVec3 dumpCell) MapWithDump()
        {
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 15f };
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, Ours, "Pitfield", 0);
            Pawn first = NewHuman("Laid the dump");
            first.faction = Theirs;
            GenSpawn.Spawn(first, new IntVec3(5, 0, 5), map);
            first.health.Kill(null, null);
            GraveyardInitiative.Run(settlement, map);
            Zone_Stockpile dump = GraveyardInitiative.DumpOf(map)!;
            Assert.NotNull(dump);
            return (map, dump.Cells[0]);
        }

        [Fact]
        public void A_raider_covered_in_the_dump_leaves_his_spear_and_mail_behind_and_takes_his_shirt()
        {
            (CoreMap map, IntVec3 cell) = MapWithDump();
            CorpseThing raider = ArmedDead(map, cell, Theirs, "Raider");
            Pawn digger = NewHuman("Digger");
            digger.faction = Ours;
            GenSpawn.Spawn(digger, new IntVec3(30, 0, 30), map);

            digger.jobs!.StartJob(Giver.JobOnThing(digger, raider)!);
            for (int i = 0; i < JobDriver_CoverBody.CoverBodyTicks * 3 && !raider.Destroyed; i++) RunTicks(1, digger);
            Assert.True(raider.Destroyed);

            Thing spear = map.listerThings.ThingsOfDef(Def("MeleeWeapon_Spear")).Single();
            Assert.True(spear.Spawned);
            Assert.Same(Def("Bronze"), spear.Stuff);
            Assert.Same(Def("Iron"), map.listerThings.ThingsOfDef(Def("Apparel_ChainShirt")).Single().Stuff);
            Assert.Empty(map.listerThings.ThingsOfDef(Def("Apparel_Shirt")));
        }

        [Fact]
        public void The_towns_own_dead_are_not_stripped()
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 15f };
            CorpseThing citizen = ArmedDead(map, new IntVec3(10, 0, 10), Ours, "Citizen");
            Assert.True(PawnUtility.IsColonist(citizen.InnerPawn!));

            Assert.Equal(0, SpoilsOfBattle.Strip(citizen, citizen.Position, map));
            Assert.NotNull(citizen.InnerPawn!.equipment.Primary);
        }

        [Fact]
        public void Stripping_lays_the_arms_and_metal_where_the_body_lies()
        {
            var map = new CoreMap(30, 30, SimWorld.Map.TerrainDefOf.Soil) { outdoorTemperature = 15f };
            CorpseThing raider = ArmedDead(map, new IntVec3(10, 0, 10), Theirs, "Raider");
            Assert.Equal(2, SpoilsOfBattle.Strip(raider, raider.Position, map));
            Assert.Null(raider.InnerPawn!.equipment.Primary);
            Assert.Single(raider.InnerPawn.apparel.WornApparel);
            Assert.Equal(raider.Position, map.listerThings.ThingsOfDef(Def("MeleeWeapon_Spear")).Single().Position);
            Assert.True(Salvage.MetalContent(Def("Apparel_ChainShirt"), Def("Iron")).Count > 0);
        }
    }
}
