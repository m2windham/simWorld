using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Raises the butcher's table, the tailor's table and the smithy, each once something on the map wants
    /// it, in the settlement's work yard (<see cref="SettlementCompound.WorkSite"/>). RimWorld's player places
    /// every bench; this is the settlement doing it, the same translation as <see cref="SettlementWorksInitiative"/>,
    /// which calls this on its own gated pass.
    ///
    /// <para/><b>What wants each one</b>, read from state that already exists rather than a new economy:
    /// <list type="bullet">
    /// <item>a butcher's table, once an animal carcass lies on the map that could be butchered
    /// (<see cref="Corpse.IsButcherable"/>);</item>
    /// <item>a tailor's table or a smithy, once one of its outfitting recipes is available
    /// (<see cref="RecipeDef.AvailableNow"/>) and a citizen on the map lacks what it makes
    /// (<see cref="OutfittingInitiative.Lacking"/>), the head count that bench's bill is then set to. A bench
    /// nobody lacks anything from would hold no bill (<see cref="OutfittingInitiative"/> never queues a zero
    /// target), and with no tailor's table standing no cotton field is sown either, so this is the gate that
    /// starts the clothing chain.</item>
    /// <item>any of them, once the age the town is in asks for one to stand (<see cref="AgeAsksFor"/>: the Bronze
    /// age's smithy).</item>
    /// </list>
    /// One of each, like the stonecutter, for the same reason: the bench is not the bottleneck. (The stove
    /// was one of each too until a town of sixty showed its kitchen was: <c>CookingTuning.StovesWanted</c>.)
    /// Research prerequisites are honoured.
    ///
    /// <para/><b>Content looked up by name.</b> Every bench is found by defName and one with no Blueprint
    /// content is skipped, so a pack without the workshops simply gets none.
    ///
    /// <para/><b>Where.</b> The yard site first, when the material lies within a crafter's reach of it
    /// (<see cref="WorkGiver_DoBill.IngredientSearchRadius"/>, the reach a bill's ingredients are searched
    /// over), and otherwise the first free cell within that reach of the material, never on ground the
    /// compound keeps (<see cref="SettlementCompound.Refuses"/>). A bench out of reach of its material is a
    /// bench nobody can work. For the tailor's table and the smithy the material is any stack one of the
    /// wanted recipes takes and any field growing a crop harvested as one (cotton for cloth); with none on
    /// the map yet the bench goes in the yard, beside the storage whatever is harvested is hauled to.
    /// The butcher's table is the exception: butchery is worked without a bill's reach (the butcher carries
    /// the carcass in from wherever it lies), so it always goes in the yard, or as near it as a free cell
    /// allows, never out by the carcass that asked for it (backlog 158).
    /// </summary>
    public static class SettlementWorkshops
    {
        public const string ButcherDefName = "TableButcher";
        public const string TailorDefName = "TableTailor";
        public const string SmithyDefName = "Smithy";

        public static void Run(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));

            EnsureButcher(map);
            List<Pawn>? citizens = null;
            EnsureOutfitting(map, TailorDefName, SettlementCompound.WorkSite.Tailor, ref citizens);
            EnsureOutfitting(map, SmithyDefName, SettlementCompound.WorkSite.Smithy, ref citizens);
            EnsureBenchStock(map, TailorDefName);
            EnsureBenchStock(map, SmithyDefName);
        }

        /// <summary>Cells in the stockpile kept beside a built tailor's table or smithy. Unsourced: four
        /// stacks, enough for several bills' worth, pinned by a test that the bench's material ends up within
        /// its reach rather than by this number.</summary>
        public const int BenchStockCells = 4;

        /// <summary>
        /// A small stockpile beside a built tailor's table or smithy that takes only what the bench's recipes
        /// take (food excepted: it has the granary and its own reserve). Haulers carry a thing to the nearest
        /// stockpile cell that accepts it (<see cref="AI.HaulAIUtility.TryFindBestStockpileCell"/>), so cloth
        /// cut from a cotton field near the bench comes here instead of to a granary out of the crafter's reach,
        /// the stockpile a RimWorld player paints beside a workbench. Banking leaves it alone while a bill
        /// wants it (<see cref="Economy.SettlementStockInitiative.BankStoredGoods"/>).
        /// </summary>
        private static void EnsureBenchStock(Map.Map map, string benchDefName)
        {
            ThingDef? def = DefDatabase<ThingDef>.GetNamedSilentFail(benchDefName);
            if (def == null) return;
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(def);
            if (built.Count == 0) return;
            Thing bench = built[0];

            string label = def.label + " stock";
            Zone_Stockpile? pile = null;
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int z = 0; z < zones.Count; z++)
            {
                if (zones[z] is Zone_Stockpile s && s.label == label) pile = s;
            }
            if (pile == null)
            {
                pile = new Zone_Stockpile { label = label };
                pile.filter.SetDisallowAll();
                IReadOnlyList<RecipeDef> recipes = def.AllRecipes;
                for (int r = 0; r < recipes.Count; r++)
                {
                    if (recipes[r].ingredients is not List<IngredientCount> ingredients) continue;
                    foreach (IngredientCount ingredient in ingredients)
                    {
                        foreach (ThingDef allowed in ingredient.filter.AllowedThingDefs)
                        {
                            if (!allowed.IsNutritionGivingIngestible) pile.filter.SetAllow(allowed, true);
                        }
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

        private static void EnsureButcher(Map.Map map)
        {
            if (!TryBench(map, ButcherDefName, out ThingDef bench, out ThingDef blueprintDef)) return;
            List<IntVec3> material = MaterialCells(map, t => t is Corpse corpse && corpse.IsButcherable);
            if (material.Count == 0) return;

            // The carcass says a table is wanted, not where it goes (backlog 158). Butchery is no bill with an
            // ingredient reach: AI.WorkGiver_ButcherCorpse has the butcher fetch the body from anywhere reachable
            // and carry it to the table, so a table raised out by the first kill only makes every later carcass,
            // and the meat, walk that far. Seed 7 put one about 100 cells out, by a deer killed on the far side
            // of the fields. A village butchered at its own edge, by the kitchen and the stores the meat goes to.
            SettlementCompound? compound = map.settlementCompound;
            if (compound == null)
            {
                Place(map, SettlementCompound.WorkSite.Butcher, bench, blueprintDef, material); // no town yet to be near
                return;
            }
            if (!compound.TryFindWorkSite(map, SettlementCompound.WorkSite.Butcher, bench, out IntVec3 cell)
                && !TryNearest(map, bench, compound.WorkSiteCells(SettlementCompound.WorkSite.Butcher).First(), ButcherFallbackRadius, out cell))
            {
                return;
            }
            Raise(map, bench, blueprintDef, cell);
        }

        /// <summary>How far from its yard site a butcher's table may go when the site is taken, in cells: the
        /// reach a crafter searches a bill's ingredients over (<see cref="WorkGiver_DoBill.IngredientSearchRadius"/>),
        /// borrowed as "a short walk from the kitchen and the stores", not because butchery searches over it.
        /// Unsourced; pinned by a test that the table stays within this band of the yard.</summary>
        public const int ButcherFallbackRadius = WorkGiver_DoBill.IngredientSearchRadius;

        /// <summary>The tailor's table or the smithy, once a citizen on the map lacks what one of its
        /// available recipes makes. <paramref name="citizens"/> is read once a pass, on first need.</summary>
        private static void EnsureOutfitting(Map.Map map, string benchDefName, SettlementCompound.WorkSite site, ref List<Pawn>? citizens)
        {
            if (!TryBench(map, benchDefName, out ThingDef bench, out ThingDef blueprintDef)) return;

            var wanted = new List<RecipeDef>();
            IReadOnlyList<RecipeDef> recipes = bench.AllRecipes;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!OutfittingInitiative.IsOutfitting(recipe) || !recipe.AvailableNow) continue;
                citizens ??= OutfittingInitiative.CitizensOn(map);
                if (OutfittingInitiative.Lacking(recipe, citizens) > 0) wanted.Add(recipe);
            }
            if (wanted.Count == 0 && !AgeAsksFor(bench)) return;

            List<IntVec3> material = MaterialCells(map, t => t.def.category == ThingCategory.Item && TakesAny(wanted, t.def));
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int z = 0; z < zones.Count; z++)
            {
                // A field growing what a recipe takes is the stock still to come.
                if (zones[z] is Zone_Growing field && field.plantDefToGrow?.plant?.harvestedThingDef is ThingDef crop && TakesAny(wanted, crop))
                {
                    material.AddRange(field.Cells);
                }
            }
            Place(map, site, bench, blueprintDef, material);
        }

        /// <summary>
        /// Whether the age the civilization is in asks for <paramref name="bench"/> to stand and none does yet
        /// (backlog 114): the Bronze age asks for a smithy. A town that has learned to cast bronze sets up a smith
        /// because the age's work is metal; it does not wait for somebody to go without a knife first. Without this,
        /// seed 99 sat in the Bronze age from day 143 with "none is planned" until a citizen happened to lack a tool.
        /// </summary>
        internal static bool AgeAsksFor(ThingDef bench)
        {
            Research.ResearchManager? research = Find.ResearchManager;
            Research.EraDef? era = research?.CurrentEra;
            if (era == null || research!.NextEra == null) return false;
            for (int i = 0; i < era.conditions.Count; i++)
            {
                if (era.conditions[i] is Research.EraCondition_Building b && b.things.Contains(bench)
                    && b.Current(Research.EraConditionContext.Now()) < b.Target)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TakesAny(List<RecipeDef> recipes, ThingDef def)
        {
            for (int r = 0; r < recipes.Count; r++)
            {
                List<IngredientCount>? ingredients = recipes[r].ingredients;
                if (ingredients == null) continue;
                for (int i = 0; i < ingredients.Count; i++)
                {
                    if (ingredients[i].filter.Allows(def)) return true;
                }
            }
            return false;
        }

        /// <summary>The bench and its blueprint, when the content exists, its research is done and none is
        /// built or planned yet.</summary>
        private static bool TryBench(Map.Map map, string benchDefName, out ThingDef bench, out ThingDef blueprintDef)
        {
            bench = null!;
            blueprintDef = null!;
            ThingDef? found = DefDatabase<ThingDef>.GetNamedSilentFail(benchDefName);
            if (found == null || !found.IsResearchFinished) return false;
            ThingDef? blueprint = GenConstruct.BlueprintDefFor(found);
            if (blueprint == null) return false;
            if (SettlementWorksInitiative.CountBuiltOrPlanned(map, found) > 0) return false;
            bench = found;
            blueprintDef = blueprint;
            return true;
        }

        /// <summary>The yard site, when <paramref name="material"/> is empty or some of it lies within reach
        /// of the site; else a free cell within reach of the first of it.</summary>
        private static void Place(Map.Map map, SettlementCompound.WorkSite site, ThingDef bench, ThingDef blueprintDef, List<IntVec3> material)
        {
            int reach = WorkGiver_DoBill.IngredientSearchRadius;
            SettlementCompound? compound = map.settlementCompound;
            IntVec3 cell = default;
            bool placed = compound != null && compound.TryFindWorkSite(map, site, bench, out cell)
                && (material.Count == 0 || WithinReach(cell, material, reach));
            if (!placed && material.Count > 0) placed = TryNear(map, bench, material[0], reach, out cell);
            if (!placed) return;
            Raise(map, bench, blueprintDef, cell);
        }

        private static void Raise(Map.Map map, ThingDef bench, ThingDef blueprintDef, IntVec3 cell)
        {
            var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
            blueprint.stuffToUse = GenStuff.AffordableStuffFor(map, bench); // wood first, else what is on hand or can be got
            GenSpawn.Spawn(blueprint, cell, map);
        }

        /// <summary>The free cell nearest <paramref name="anchor"/> within <paramref name="radius"/>, never on
        /// ground the compound keeps, scanned outward so the first found is the shortest walk. Also siting a
        /// second stove beside the kitchen (<see cref="CookingInitiative"/>).</summary>
        internal static bool TryNearest(Map.Map map, ThingDef bench, IntVec3 anchor, int radius, out IntVec3 cell)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(anchor, radius, true))
            {
                if (!GenGrid.InBounds(c, map)) continue;
                if (SettlementCompound.Refuses(map, bench, c)) continue;
                if (!GenConstruct.CanPlaceBlueprintAt(bench, c, map, out _)) continue;
                cell = c;
                return true;
            }
            cell = default;
            return false;
        }

        private static bool WithinReach(IntVec3 site, List<IntVec3> material, int reach)
        {
            CellRect around = CellRect.CenteredOn(site, reach);
            for (int i = 0; i < material.Count; i++)
            {
                if (around.Contains(material[i])) return true;
            }
            return false;
        }

        private static bool TryNear(Map.Map map, ThingDef bench, IntVec3 near, int reach, out IntVec3 cell)
        {
            foreach (IntVec3 c in CellRect.CenteredOn(near, reach).ClipInsideMap(map).Cells)
            {
                if (SettlementCompound.Refuses(map, bench, c)) continue;
                if (!GenConstruct.CanPlaceBlueprintAt(bench, c, map, out _)) continue;
                cell = c;
                return true;
            }
            cell = default;
            return false;
        }

        private static List<IntVec3> MaterialCells(Map.Map map, Func<Thing, bool> wants)
        {
            var cells = new List<IntVec3>();
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Spawned && wants(items[i])) cells.Add(items[i].Position);
            }
            return cells;
        }
    }
}
