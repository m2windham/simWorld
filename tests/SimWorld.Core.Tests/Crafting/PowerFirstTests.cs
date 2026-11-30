using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Work;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// While a planned generator still waits for steel, the armoury makes nothing of steel
    /// (<see cref="PowerFirst"/>). Measured: seed 20/99 smelted steel every season from day 300 and put it all into
    /// mail and plate; its first generator stood as a blueprint from day 480 to the end of the run.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PowerFirstTests : ContentTestBase
    {
        public PowerFirstTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Know(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static Thing Spawn(CoreMap map, string def, int x, int z, int count = 1)
        {
            Thing t = ThingMaker.MakeThing(Def(def), Def(def).MadeFromStuff ? Def("WoodLog") : null);
            t.stackCount = count;
            return GenSpawn.Spawn(t, new IntVec3(x, 0, z), map);
        }

        private static Bill_Production? BillOn(Thing bench, string recipe) =>
            ((ThingWithComps)bench).GetComp<CompBillGiver>()!.BillStack.Bills.OfType<Bill_Production>().SingleOrDefault(b => b.recipe.defName == recipe);

        private static void Citizen(CoreMap map, int x, string name)
        {
            Pawn p = NewHuman(name);
            GenSpawn.Spawn(p, new IntVec3(x, 0, 2), map);
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("Bow_Short")));
            p.skills!.GetSkill(SkillDefOf.Shooting)!.Level = 8;
        }

        private static Thing PlanGenerator(CoreMap map, IntVec3 cell) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Def("WoodFiredGenerator"))!), cell, map);

        /// <summary>A smithy, a bloomery, iron in the ground and three archers in short-bow and no armour: a town
        /// that would make plate and rifles of steel.</summary>
        private static (CoreMap Map, ThingWithComps Smithy) SteelTown()
        {
            Know("StoneTools", "Copper", "Bronze", "Iron", "Steel", "SteelWeapons", "Knighthood");
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            var smithy = (ThingWithComps)Spawn(map, "Smithy", 20, 20);
            Spawn(map, "Bloomery", 22, 20);
            Spawn(map, "MineableSteel", 33, 33);
            Spawn(map, "WoodLog", 10, 10, 75);
            for (int i = 0; i < 3; i++) Citizen(map, 2 + i, "Archer" + i);
            return (map, smithy);
        }

        [Fact]
        public void Plants_and_batteries_hold_the_armoury_and_heaters_do_not()
        {
            Assert.True(PowerFirst.IsPlantOrStore(Def("WoodFiredGenerator")));
            Assert.True(PowerFirst.IsPlantOrStore(Def("WindTurbine")));
            Assert.True(PowerFirst.IsPlantOrStore(Def("Battery")));
            Assert.False(PowerFirst.IsPlantOrStore(Def("Heater")));
            Assert.False(PowerFirst.IsPlantOrStore(Def("PowerConduit")));
            Assert.False(PowerFirst.IsPlantOrStore(Def("Wall")));
        }

        [Fact]
        public void A_planned_generator_holds_back_steel_armour_until_its_steel_is_in()
        {
            (CoreMap map, ThingWithComps smithy) = SteelTown();
            OutfittingInitiative.Run(map);
            Assert.True(BillOn(smithy, "Make_Apparel_PlateArmor")?.targetCount > 0, "plate is planned with no generator waiting");

            Thing blueprint = PlanGenerator(map, new IntVec3(30, 0, 10));
            Dictionary<ThingDef, int> owed = PowerFirst.MetalOwedToPlants(map);
            Assert.Equal(Def("WoodFiredGenerator").costList!.Single(c => c.thingDef == Def("Steel")).count, owed[Def("Steel")]);

            OutfittingInitiative.Run(map);
            Assert.Null(BillOn(smithy, "Make_Apparel_PlateArmor"));
            Assert.Null(BillOn(smithy, "Make_Gun_BoltActionRifle"));
            // Nothing for the armoury to smelt steel for, so the steel the bloomery makes goes to the generator.
            Assert.False(Armoury.MetalWanted(map).ContainsKey(Def("Steel")));
            Assert.True(MaterialLadder.ConstructionMetalWanted(map).TryGetValue(Def("Steel"), out int forPower) && forPower > 0);

            // The steel is in: the frame owes nothing, and the armoury goes back to plate.
            blueprint.Destroy();
            var frame = (Frame)GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.FrameDefFor(Def("WoodFiredGenerator"))!), new IntVec3(30, 0, 10), map);
            Assert.True(PowerFirst.MetalOwedToPlants(map).ContainsKey(Def("Steel")), "an empty frame still owes its steel");
            frame.AddMaterial(Def("Steel"), frame.MaterialStillNeeded(Def("Steel")));
            Assert.Empty(PowerFirst.MetalOwedToPlants(map));
            OutfittingInitiative.Run(map);
            Assert.True(BillOn(smithy, "Make_Apparel_PlateArmor")?.targetCount > 0, "plate comes back once the generator has its steel");
        }

        [Fact]
        public void A_waiting_heater_does_not_hold_the_armoury()
        {
            (CoreMap map, ThingWithComps smithy) = SteelTown();
            GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Def("Heater"))!), new IntVec3(30, 0, 10), map);

            Assert.Empty(PowerFirst.MetalOwedToPlants(map));
            OutfittingInitiative.Run(map);
            Assert.True(BillOn(smithy, "Make_Apparel_PlateArmor")?.targetCount > 0);
        }

        [Fact]
        public void Armour_of_a_metal_no_plant_waits_for_is_still_made()
        {
            (CoreMap map, ThingWithComps _) = SteelTown();
            var owed = new Dictionary<ThingDef, int> { [Def("Steel")] = 100 };

            Assert.True(PowerFirst.HoldsBack(map, DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_PlateArmor"), owed));
            Assert.False(PowerFirst.HoldsBack(map, DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_HideArmor"), owed));
            Assert.False(PowerFirst.HoldsBack(map, DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_PlateArmor"), new Dictionary<ThingDef, int>()));
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_hold_while_the_frame_waits()
        {
            (CoreMap map, ThingWithComps _) = SteelTown();
            var frame = (Frame)GenSpawn.Spawn(ThingMaker.MakeThing(GenConstruct.FrameDefFor(Def("WoodFiredGenerator"))!), new IntVec3(30, 0, 10), map);
            frame.AddMaterial(Def("Steel"), 40);
            int owed = PowerFirst.MetalOwedToPlants(map)[Def("Steel")];

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(owed, PowerFirst.MetalOwedToPlants(loaded)[Def("Steel")]);
        }
    }
}
