using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Crafting
{
    /// <summary>The bench and recipe this module reads by name. Its own class, per CLAUDE.md, rather than fields
    /// appended to another module's DefOf.</summary>
    [DefOf]
    public static class ApothecaryDefOf
    {
        public static ThingDef Apothecary = null!;
        public static RecipeDef Make_MedicineIndustrial = null!;
    }

    /// <summary>
    /// A town makes its own medicine once it knows how (backlog 19). Before this, nothing crafted
    /// <c>MedicineIndustrial</c>: an Information-age town dressed every wound with the herbal salve a Stone Age
    /// band used, at 60% of medicine's potency and capped at 70% tend quality.
    ///
    /// <para/><b>What it does</b>, on the same rare tick as the other bench initiatives, for a settlement whose map
    /// is open:
    /// <list type="number">
    /// <item>Once <see cref="ApothecaryDefOf.Make_MedicineIndustrial"/> can be worked (Pharmacology and
    /// Antiseptics are both known), it lays one apothecary's bench in the work yard. If the yard has no free
    /// site, the bench goes within a crafter's reach of the town's herbal salve.</item>
    /// <item>Beside a built bench, it keeps a small stockpile that takes only the recipe's herbal salve and
    /// cloth, so both lie within the crafter's reach. Bill ingredients are never banked off the map
    /// (<c>Economy.SettlementStockInitiative.BankStoredGoods</c>).</item>
    /// <item>On the bench, it keeps one standing bill for medicine. The target is the dose per living citizen
    /// that the comfrey field already aims for (<see cref="CropDemandWorker_Medicine.MedicineWanted"/>). Work
    /// resumes once the stock has fallen to half that target.</item>
    /// </list>
    ///
    /// <para/><b>Why one dose per citizen.</b> The comfrey field and this bill read the same number, so the
    /// town's stock of medicine of either kind settles at one dose a head. The bill turns salve into medicine
    /// one for one, so it never changes how many doses the town holds. When medicine is used up, the field sows
    /// more comfrey and the bench turns the new salve into medicine.
    ///
    /// <para/>Nothing here is saved: the bench and its bill save with the map, and each pass works out again
    /// from them.
    /// </summary>
    public static class ApothecaryInitiative
    {
        /// <summary>Cells in the stockpile kept beside the bench. Four, like the tailor's and the smithy's
        /// (<see cref="SettlementWorkshops.BenchStockCells"/>), for the same unsourced reason: several bills'
        /// worth of material within reach.</summary>
        public const int BenchStockCells = SettlementWorkshops.BenchStockCells;

        /// <summary>The label of the stockpile kept beside the bench, so a later pass finds it again.</summary>
        public const string StockLabel = "apothecary stock";

        /// <summary>Called once per tick from <c>Sim.Game.WireTickHooks</c>; does its work on the rare tick.</summary>
        public static void Tick()
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            if (Find.TickManager.TicksGame % WorksInitiativeTuning.IntervalTicks != 0) return;
            foreach (Settlement settlement in world.Settlements)
            {
                Map.Map? map = settlement.InteriorMap;
                if (map != null) Run(settlement, map);
            }
        }

        /// <summary>One pass for one settlement, with no interval check. Public so tests can drive it.</summary>
        public static void Run(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            RecipeDef recipe = ApothecaryDefOf.Make_MedicineIndustrial;
            if (!recipe.AvailableNow) return;

            EnsureBench(map);
            int wanted = CropDemandWorker_Medicine.MedicineWanted(settlement);
            IReadOnlyList<Thing> benches = map.listerThings.ThingsOfDef(ApothecaryDefOf.Apothecary);
            for (int i = 0; i < benches.Count; i++)
            {
                if (!benches[i].Spawned) continue;
                if ((benches[i] as ThingWithComps)?.GetComp<CompBillGiver>() is not CompBillGiver comp) continue;
                KeepBill(comp, recipe, wanted);
                EnsureStock(map, benches[i], recipe);
            }
        }

        /// <summary>
        /// The bill for medicine on <paramref name="comp"/>, added if missing. The target follows the town as
        /// it grows or shrinks, so the bill is set again every pass. A town with nobody alive wants nothing,
        /// and no bill is queued for it.
        /// </summary>
        public static Bill_Production? KeepBill(CompBillGiver comp, RecipeDef recipe, int wanted)
        {
            if (comp == null) throw new ArgumentNullException(nameof(comp));
            Bill_Production? bill = null;
            IReadOnlyList<Bill> bills = comp.BillStack.Bills;
            for (int i = 0; i < bills.Count; i++)
            {
                if (bills[i] is Bill_Production p && ReferenceEquals(p.recipe, recipe)) bill = p;
            }
            if (bill == null)
            {
                if (wanted <= 0) return null;
                bill = new Bill_Production(recipe) { repeatMode = BillRepeatMode.TargetCount };
                comp.BillStack.AddBill(bill);
            }
            bill.targetCount = wanted;
            bill.unpauseWhenYouHave = wanted / 2;
            return bill;
        }

        private static void EnsureBench(Map.Map map)
        {
            ThingDef bench = ApothecaryDefOf.Apothecary;
            if (!bench.IsResearchFinished) return;
            if (SettlementWorksInitiative.CountBuiltOrPlanned(map, bench) > 0) return;
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(bench);
            if (blueprintDef == null) return;
            if (!TryFindSite(map, bench, out IntVec3 cell)) return;

            var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
            blueprint.stuffToUse = GenStuff.AffordableStuffFor(map, bench);
            GenSpawn.Spawn(blueprint, cell, map);
        }

        /// <summary>The yard first: the learned row beside research, then the open sites art fills. Without a
        /// free one there, any free cell within a crafter's reach of the town's herbal salve. Neither: no
        /// bench this pass.</summary>
        private static bool TryFindSite(Map.Map map, ThingDef bench, out IntVec3 cell)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound != null)
            {
                if (compound.TryFindWorkSite(map, SettlementCompound.WorkSite.Research, bench, out cell)) return true;
                if (compound.TryFindWorkSite(map, SettlementCompound.WorkSite.Art, bench, out cell)) return true;
            }

            IReadOnlyList<Thing> salve = map.listerThings.ThingsOfDef(Health.MedicineDefOf.MedicineHerbal);
            int reach = WorkGiver_DoBill.IngredientSearchRadius;
            for (int s = 0; s < salve.Count; s++)
            {
                if (!salve[s].Spawned) continue;
                foreach (IntVec3 c in CellRect.CenteredOn(salve[s].Position, reach).ClipInsideMap(map).Cells)
                {
                    if (SettlementCompound.Refuses(map, bench, c)) continue;
                    if (!GenConstruct.CanPlaceBlueprintAt(bench, c, map, out _)) continue;
                    cell = c;
                    return true;
                }
            }
            cell = default;
            return false;
        }

        /// <summary>A stockpile of <see cref="BenchStockCells"/> cells beside the bench, taking only what the
        /// recipe takes. Haulers carry a thing to the nearest stockpile cell that accepts it, so salve and cloth
        /// come here rather than to a store out of the crafter's reach.</summary>
        private static void EnsureStock(Map.Map map, Thing bench, RecipeDef recipe)
        {
            Zone_Stockpile? pile = null;
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int z = 0; z < zones.Count; z++)
            {
                if (zones[z] is Zone_Stockpile s && s.label == StockLabel) pile = s;
            }
            if (pile == null)
            {
                pile = new Zone_Stockpile { label = StockLabel };
                pile.filter.SetDisallowAll();
                if (recipe.ingredients != null)
                {
                    foreach (IngredientCount ingredient in recipe.ingredients)
                    {
                        foreach (ThingDef allowed in ingredient.filter.AllowedThingDefs) pile.filter.SetAllow(allowed, true);
                    }
                }
                if (pile.filter.AllowedDefCount == 0) return;
                map.zoneManager.RegisterZone(pile);
            }

            CellRect occupied = bench.OccupiedRect();
            foreach (IntVec3 c in CellRect.CenteredOn(bench.Position, 2).ClipInsideMap(map).Cells)
            {
                if (pile.CellCount >= BenchStockCells) return;
                if (occupied.Contains(c) || !GenGrid.Standable(c, map)) continue;
                if (map.zoneManager.ZoneAt(c) != null || GenGrid.GetEdifice(c, map) != null) continue;
                if (HasBlueprintAt(map, c)) continue;
                map.zoneManager.AddCell(pile, c);
            }
        }

        private static bool HasBlueprintAt(Map.Map map, IntVec3 c)
        {
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Blueprint || here[i] is Frame) return true;
            }
            return false;
        }
    }
}
