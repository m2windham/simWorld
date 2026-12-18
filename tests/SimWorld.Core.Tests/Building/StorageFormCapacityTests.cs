using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A later store holds more than an earlier one (<see cref="StorageHutNeed.StacksIn"/>), so a town that renews
    /// its stores ends up with fewer of them. Before, every form counted as one hut: a town kept about forty and
    /// renewed every one of them each era (2026-11-29 arcs: 107 of 109 renewed by day 600 on seed 201). Asserted as
    /// trends against the stock, never as the figures, which are SimWorld's own.
    /// <para/>
    /// Nothing here is saved: what a form holds is content, and the need is read off the ledger and the map on every
    /// pass. A store marked to be taken down carries an ordinary designation, which the designation manager saves.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StorageFormCapacityTests : ContentTestBase
    {
        public StorageFormCapacityTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        /// <summary>A settlement with nobody in it, so storage is all it ever plans.</summary>
        private static Settlement Hoard() => new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hoard", 0);

        private static void Learn(string project) =>
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(project));

        /// <summary>Every store standing or planned on <paramref name="map"/>, by the form it is or will be.</summary>
        private static List<ThingDef> Stores(CoreMap map)
        {
            var forms = new List<ThingDef>();
            foreach (ThingDef f in StorageForms.All) forms.AddRange(map.listerThings.ThingsOfDef(f).Select(t => t.def));
            forms.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Select(bp => bp.EntityToBuild).Where(StorageForms.IsStorage));
            return forms;
        }

        private static void RunUntilSettled(Settlement settlement, CoreMap map)
        {
            for (int pass = 0; pass < 400; pass++)
            {
                int before = Stores(map).Count;
                Find.TickManager.DebugSetTicksGame(pass * ConstructionInitiativeTuning.IntervalTicks);
                SettlementConstructionInitiative.TickSettlement(settlement, map);
                if (Stores(map).Count == before) return;
            }
            Assert.Fail("the settlement was still planning storage after 400 passes");
        }

        [Fact]
        public void Each_later_store_holds_more_and_more_for_its_material_than_the_one_before()
        {
            IReadOnlyList<ThingDef> ladder = StorageForms.All;
            Assert.Equal(StorageHutNeed.StacksPerStorageHut, StorageHutNeed.StacksIn(ConstructionThingDefOf.StorageHut));
            for (int i = 1; i < ladder.Count; i++)
            {
                ThingDef before = ladder[i - 1], after = ladder[i];
                Assert.True(StorageHutNeed.StacksIn(after) > StorageHutNeed.StacksIn(before), after.defName + " holds no more than " + before.defName);
                float perUnitBefore = StorageHutNeed.StacksIn(before) / (float)Material(before);
                float perUnitAfter = StorageHutNeed.StacksIn(after) / (float)Material(after);
                Assert.True(perUnitAfter > perUnitBefore, after.defName + " holds less for its material than " + before.defName);
            }
            Assert.Equal(0, StorageHutNeed.StacksIn(ConstructionThingDefOf.Bed));
        }

        private static int Material(ThingDef form) => form.CostListAdjusted(form.MadeFromStuff ? Wood : null).Sum(c => c.count);

        [Fact]
        public void A_town_that_knows_the_granary_builds_granaries_and_fewer_of_them_than_huts()
        {
            Learn("Granaries");
            Assert.Equal("Granary", StorageForms.Newest().defName);
            Settlement settlement = Hoard();
            settlement.AddStore(Wood, 30 * Wood.stackLimit);
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil);

            RunUntilSettled(settlement, map);

            List<ThingDef> stores = Stores(map);
            int needed = StorageHutNeed.StacksNeedingCover(settlement);
            Assert.NotEmpty(stores);
            Assert.All(stores, f => Assert.Equal("Granary", f.defName));
            Assert.True(stores.Sum(StorageHutNeed.StacksIn) >= needed, stores.Count + " granaries do not hold " + needed + " stacks");
            Assert.True((stores.Count - 1) * StorageHutNeed.StacksIn(StorageForms.Newest()) < needed, stores.Count + " granaries is more than " + needed + " stacks take");
            int huts = (needed + StorageHutNeed.StacksPerStorageHut - 1) / StorageHutNeed.StacksPerStorageHut;
            Assert.True(stores.Count < huts, stores.Count + " granaries where " + huts + " huts would do");
        }

        [Fact]
        public void A_town_raises_only_the_new_stores_it_needs_and_takes_the_old_ones_down_once_they_stand()
        {
            // Ten huts from the first era, holding the 30 stacks of wood in store, and the granary now known.
            Settlement settlement = Hoard();
            settlement.AddStore(Wood, 30 * Wood.stackLimit);
            var map = new CoreMap(60, 60, SimWorld.Map.TerrainDefOf.Soil);
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Hoarders", "F_Hoarders");
            var huts = new List<Thing>();
            for (int i = 0; i < 10; i++)
            {
                Thing hut = ThingMaker.MakeThing(ConstructionThingDefOf.StorageHut);
                hut.SetFaction(faction);
                GenSpawn.Spawn(hut, new IntVec3(10 + 3 * i, 0, 20), map);
                huts.Add(hut);
            }
            Learn("Granaries");

            int planned = StructureRenewal.Renew(map, 20, settlement);

            int needed = StorageHutNeed.StacksNeedingCover(settlement);
            int perGranary = StorageHutNeed.StacksIn(StorageForms.Newest());
            List<Blueprint> granaries = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Where(bp => StorageForms.IsStorage(bp.EntityToBuild)).ToList();
            Assert.Equal(planned, granaries.Count);
            Assert.True(planned * perGranary >= needed, planned + " granaries will not hold " + needed + " stacks");
            Assert.True(planned < huts.Count, "a granary for every hut");
            // A granary is no hut's size, so it is raised on its own ground, not over a hut.
            Assert.All(granaries, bp => Assert.Null(GenConstruct.ThingToReplace(bp)));
            // The huts keep the goods until the granaries stand.
            Assert.All(huts, h => Assert.Null(map.designationManager.DesignationOn(h, PlayerDesignationDefOf.Deconstruct)));

            // The granaries go up; the huts are now spare and come down, and nothing more is planned.
            foreach (Blueprint bp in granaries)
            {
                IntVec3 cell = bp.Position;
                Rot4 rot = bp.Rotation;
                bp.Destroy(DestroyMode.Cancel);
                Thing granary = ThingMaker.MakeThing(StorageForms.Newest(), Wood);
                granary.SetFaction(faction);
                GenSpawn.Spawn(granary, cell, map, rot);
            }
            Assert.Equal(0, StructureRenewal.Renew(map, 20, settlement));
            Assert.All(huts, h => Assert.NotNull(map.designationManager.DesignationOn(h, PlayerDesignationDefOf.Deconstruct)));

            // Once the granaries are up, the construction initiative asks for no more stores.
            Assert.True(StorageHutNeed.TargetOn(settlement, map) <= StorageHutNeed.StoresOn(map).Count);
        }
    }
}
