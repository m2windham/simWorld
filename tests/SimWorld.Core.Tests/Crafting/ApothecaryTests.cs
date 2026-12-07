using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Backlog 19. Once Pharmacology and Antiseptics are known, a town raises an apothecary's bench and makes its
    /// own medicine from herbal salve and cloth. Before this nothing crafted it, and an Information-age town
    /// dressed wounds with Stone Age salve.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ApothecaryTests : ContentTestBase
    {
        public ApothecaryTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static void Know(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static Settlement Town(int citizens)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Apothecary", 0);
            for (int i = 0; i < citizens; i++) settlement.AddCitizen(NewHuman("C" + i));
            return settlement;
        }

        private static Thing SpawnStack(CoreMap map, IntVec3 cell, string defName, int count)
        {
            Thing t = ThingMaker.MakeThing(Def(defName));
            t.stackCount = count;
            GenSpawn.Spawn(t, cell, map);
            return t;
        }

        private static Thing SpawnBench(CoreMap map, IntVec3 cell)
        {
            Thing t = ThingMaker.MakeThing(ApothecaryDefOf.Apothecary, Def("WoodLog"));
            GenSpawn.Spawn(t, cell, map);
            return t;
        }

        private static CompBillGiver Comp(Thing bench) => ((ThingWithComps)bench).GetComp<CompBillGiver>()!;

        private static List<Blueprint> Planned(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Where(bp => ReferenceEquals(bp.EntityToBuild, ApothecaryDefOf.Apothecary)).ToList();

        [Fact]
        public void Medicine_is_made_from_one_salve_and_is_the_better_dose()
        {
            CoreRecipeDef recipe = ApothecaryDefOf.Make_MedicineIndustrial;
            ThingDef herbal = global::SimWorld.Health.MedicineDefOf.MedicineHerbal;
            ThingDef medicine = global::SimWorld.Health.MedicineDefOf.MedicineIndustrial;

            Assert.Same(medicine, Assert.Single(recipe.products!).thingDef);
            Assert.Equal(1, recipe.products![0].count);
            Assert.Contains(recipe.ingredients!, i => i.filter.Allows(herbal) && i.count == 1);
            Assert.True(medicine.GetStatValue(global::SimWorld.Health.HealthStatDefOf.MedicalPotency) > herbal.GetStatValue(global::SimWorld.Health.HealthStatDefOf.MedicalPotency));
            Assert.Contains(ApothecaryDefOf.Apothecary, recipe.recipeUsers!);
            Assert.Same(WorkTypeDefOf.Crafting, ApothecaryDefOf.Apothecary.GetCompProperties<CompProperties_BillGiver>()!.workType);
        }

        [Fact]
        public void Medicine_waits_for_antiseptics_an_industrial_project()
        {
            CoreRecipeDef recipe = ApothecaryDefOf.Make_MedicineIndustrial;
            Assert.Contains(recipe.researchPrerequisites!, p => p.defName == "Pharmacology");
            ResearchProjectDef antiseptics = Assert.Single(recipe.researchPrerequisites!, p => p.defName == "Antiseptics");
            Assert.Equal(TechLevel.Industrial, antiseptics.techLevel);

            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Settlement town = Town(5);
            SpawnStack(map, new IntVec3(20, 0, 20), "MedicineHerbal", 10);
            Know("Pharmacology");
            ApothecaryInitiative.Run(town, map);
            Assert.Empty(Planned(map));

            Know("Antiseptics");
            ApothecaryInitiative.Run(town, map);
            Blueprint bp = Assert.Single(Planned(map));
            Assert.True(bp.Position.InHorDistOf(new IntVec3(20, 0, 20), WorkGiver_DoBill.IngredientSearchRadius * 1.5f),
                "the bench was planned out of reach of the salve, at " + bp.Position);

            // One bench, however many passes.
            ApothecaryInitiative.Run(town, map);
            Assert.Single(Planned(map));
        }

        [Fact]
        public void The_bench_keeps_one_bill_for_a_dose_per_citizen_and_a_stockpile_for_its_ingredients()
        {
            Know("Pharmacology", "Antiseptics");
            var map = new CoreMap(40, 40, TerrainDefOf.Soil);
            Settlement town = Town(12);
            Thing bench = SpawnBench(map, new IntVec3(20, 0, 20));

            ApothecaryInitiative.Run(town, map);
            ApothecaryInitiative.Run(town, map);

            var bill = Assert.IsType<Bill_Production>(Assert.Single(Comp(bench).BillStack.Bills));
            Assert.Same(ApothecaryDefOf.Make_MedicineIndustrial, bill.recipe);
            Assert.Equal(BillRepeatMode.TargetCount, bill.repeatMode);
            Assert.Equal(CropDemandWorker_Medicine.MedicineWanted(town), bill.targetCount);
            Assert.InRange(bill.unpauseWhenYouHave, 1, bill.targetCount - 1);

            // A bigger town wants more: the target follows it.
            for (int i = 0; i < 8; i++) town.AddCitizen(NewHuman("N" + i));
            ApothecaryInitiative.Run(town, map);
            Assert.True(bill.targetCount > 12);

            Zone_Stockpile pile = Assert.Single(map.zoneManager.AllZones.OfType<Zone_Stockpile>(), z => z.label == ApothecaryInitiative.StockLabel);
            Assert.True(pile.filter.Allows(global::SimWorld.Health.MedicineDefOf.MedicineHerbal));
            Assert.True(pile.filter.Allows(Def("Cloth")));
            Assert.False(pile.filter.Allows(global::SimWorld.Health.MedicineDefOf.MedicineIndustrial));
            Assert.InRange(pile.CellCount, 1, ApothecaryInitiative.BenchStockCells);
            Assert.All(pile.Cells, c => Assert.True(c.InHorDistOf(bench.Position, 3f)));
        }

        [Fact]
        public void A_crafter_makes_medicine_through_the_real_bill_path()
        {
            Know("Pharmacology", "Antiseptics");
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Settlement town = Town(4);
            SpawnBench(map, new IntVec3(8, 0, 8));
            Thing salve = SpawnStack(map, new IntVec3(8, 0, 10), "MedicineHerbal", 4);
            SpawnStack(map, new IntVec3(9, 0, 10), "Cloth", 30);
            Pawn crafter = NewHuman("Apothecary");
            GenSpawn.Spawn(crafter, new IntVec3(3, 0, 3), map);
            crafter.workSettings.DisableAll();
            crafter.workSettings.SetPriority(WorkTypeDefOf.Crafting, 1);

            ApothecaryInitiative.Run(town, map);
            RunTicks(10000, crafter);

            int made = map.listerThings.ThingsOfDef(global::SimWorld.Health.MedicineDefOf.MedicineIndustrial).Sum(t => t.stackCount);
            Assert.True(made > 0, "no medicine was made");
            int salveLeft = map.listerThings.ThingsOfDef(global::SimWorld.Health.MedicineDefOf.MedicineHerbal).Sum(t => t.stackCount);
            Assert.Equal(4, salveLeft + made);
            Assert.True(salve.Destroyed || salve.stackCount < 4);
        }

        [Fact]
        public void A_town_with_nobody_alive_queues_no_bill()
        {
            Know("Pharmacology", "Antiseptics");
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Thing bench = SpawnBench(map, new IntVec3(8, 0, 8));
            ApothecaryInitiative.Run(Town(0), map);
            Assert.Empty(Comp(bench).BillStack.Bills);
        }

        [Fact]
        public void The_medicine_bill_survives_a_save_and_reload()
        {
            Know("Pharmacology", "Antiseptics");
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            Settlement town = Town(6);
            Thing bench = SpawnBench(map, new IntVec3(8, 0, 8));
            ApothecaryInitiative.Run(town, map);
            var before = (Bill_Production)Assert.Single(Comp(bench).BillStack.Bills);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            Thing loadedBench = Assert.Single(loaded.listerThings.ThingsOfDef(ApothecaryDefOf.Apothecary));
            var after = Assert.IsType<Bill_Production>(Assert.Single(Comp(loadedBench).BillStack.Bills));
            Assert.Same(before.recipe, after.recipe);
            Assert.Equal(before.targetCount, after.targetCount);
            Assert.Equal(before.unpauseWhenYouHave, after.unpauseWhenYouHave);

            ApothecaryInitiative.Run(town, loaded);
            Assert.Single(Comp(loadedBench).BillStack.Bills);
        }
    }
}
