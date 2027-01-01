using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>Tuning for the work buildings (buildings lane B3). RimWorld has none to port; these are the port's own
    /// figures, pinned by tests as behaviour rather than literals.</summary>
    public static class WorkBuildingTuning
    {
        /// <summary>
        /// How many days of work must wait on a craft's benches, for each bench it has, before the town fits a
        /// journeyman's bench of that craft. Unsourced. It is counted as if each bench were worked round the clock at
        /// skill 0, which overstates what a bench turns out, so the figure errs toward no new bench. That is the side
        /// the arithmetic points to: one mason outruns every wall the town can find stone for
        /// (<see cref="StonecuttingTuning"/>), and one tailor turns out a robe in a twenty-seventh of a day
        /// (900 work at 0.4 a tick), so a second bench of either is rare, and a bench nobody works is waste.
        /// </summary>
        public const float JourneymanBacklogDays = 3f;

        /// <summary>What one bench turns out in a day at skill 0, worked round the clock
        /// (<see cref="JobDriver_DoBill.BaseWorkPerTick"/> times the skill-0 factor).</summary>
        public static float BenchWorkPerDay =>
            GenDate.TicksPerDay * JobDriver_DoBill.BaseWorkPerTick * JobDriver_DoBill.WorkSpeedFactorFromSkillLevel.Evaluate(0);
    }

    /// <summary>
    /// What the work buildings (buildings lane B3: the forge family's works, the workshop family) read off the town:
    /// which of its benches stand, whether a craft is wanted at all, and whether its benches have more work than
    /// hands. All of it from state the sim already keeps; nothing here draws from <c>Rand</c>.
    /// </summary>
    public static class WorkBuildings
    {
        /// <summary>
        /// How many benches of <paramref name="bench"/> the settlement has standing that are staying: its own, built,
        /// not marked to come down, and not on a bench spot of another public building that is staying (that bench is
        /// that building's, not this one's to take). A bench on <paramref name="building"/>'s own spots counts, as do
        /// the ones in the building it replaces: those are moving in.
        /// </summary>
        public static int StandingBenches(Settlement settlement, Map.Map map, PublicBuilding? building, ThingDef bench)
        {
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(bench);
            int n = 0;
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (!t.Spawned || !settlement.IsOwnStructure(t)) continue;
                if (map.designationManager.DesignationOn(t, Designations.PlayerDesignationDefOf.Deconstruct) != null) continue;
                if (OnOtherStayingSpot(map, building, t)) continue;
                n++;
            }
            return n;
        }

        private static bool OnOtherStayingSpot(Map.Map map, PublicBuilding? building, Thing t)
        {
            IReadOnlyList<PublicBuilding> all = CivicWorksInitiative.On(map);
            for (int i = 0; i < all.Count; i++)
            {
                PublicBuilding b = all[i];
                if (ReferenceEquals(b, building) || b.beingDemolished || b.replacedById != 0) continue;
                if (building != null && b.id == building.replacesId) continue;
                if (!b.footprint.Contains(t.Position)) continue;
                foreach ((ThingDef d, IntVec3 cell) in b.BenchSpots)
                {
                    if (ReferenceEquals(d, t.def) && cell == t.Position) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Whether the town has a use for a <paramref name="bench"/> it does not have, by the reasoning the yard's
        /// own bench planners use (<see cref="SettlementWorkshops"/>, <see cref="StonecutterInitiative"/>): a tailor's
        /// bench once a citizen lacks what one of its available recipes makes, a mason's bench once stone it cuts lies
        /// on the map or in the stores, and any bench once the age the town is in asks for one
        /// (<see cref="SettlementWorkshops.AgeAsksFor"/>). Its research must be done.
        /// </summary>
        public static bool CraftWanted(Map.Map map, ThingDef bench)
        {
            if (!bench.IsResearchFinished) return false;
            if (SettlementWorkshops.AgeAsksFor(bench)) return true;
            if (StonecutterInitiative.IsStonecutterBenchDef(bench))
            {
                List<RecipeDef> cuttable = StonecutterInitiative.CuttableRecipesOn(map);
                IReadOnlyList<RecipeDef> lists = bench.AllRecipes;
                for (int i = 0; i < cuttable.Count; i++)
                {
                    for (int r = 0; r < lists.Count; r++)
                    {
                        if (ReferenceEquals(lists[r], cuttable[i])) return true;
                    }
                }
                return false;
            }
            IReadOnlyList<RecipeDef> recipes = bench.AllRecipes;
            List<Pawn>? citizens = null;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!OutfittingInitiative.IsOutfitting(recipe) || !recipe.AvailableNow) continue;
                citizens ??= OutfittingInitiative.CitizensOn(map);
                if (OutfittingInitiative.Lacking(recipe, citizens) > 0) return true;
            }
            return false;
        }

        /// <summary>
        /// The work waiting on the town's benches of <paramref name="bench"/>: every bill that should be done now, its
        /// iterations still to go times its recipe's work. A bill kept forever counts as a full
        /// <see cref="WorkBuildingTuning.JourneymanBacklogDays"/> of one bench's work, since it never runs out.
        /// </summary>
        public static float Backlog(Settlement settlement, Map.Map map, ThingDef bench)
        {
            float work = 0f;
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(bench);
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (!t.Spawned || !settlement.IsOwnStructure(t) || !(t is ThingWithComps twc)) continue;
                CompBillGiver? comp = twc.GetComp<CompBillGiver>();
                if (comp == null) continue;
                IReadOnlyList<Bill> bills = comp.BillStack.Bills;
                for (int b = 0; b < bills.Count; b++)
                {
                    if (!(bills[b] is Bill_Production bill) || !bill.ShouldDoNow()) continue;
                    work += bill.repeatMode switch
                    {
                        BillRepeatMode.RepeatCount => bill.repeatCount * bill.recipe.workAmount,
                        BillRepeatMode.TargetCount => Math.Max(0, bill.targetCount - (comp.BillStack.Owner?.ProductCounter?.CountProducts(bill) ?? 0)) * bill.recipe.workAmount,
                        _ => WorkBuildingTuning.JourneymanBacklogDays * WorkBuildingTuning.BenchWorkPerDay,
                    };
                }
            }
            return work;
        }

        /// <summary>Whether the town's <paramref name="standing"/> benches of <paramref name="bench"/> have more work
        /// waiting than they could do in <see cref="WorkBuildingTuning.JourneymanBacklogDays"/>: a master takes on a
        /// journeyman when orders outrun his hands for days, not for an afternoon.</summary>
        public static bool MoreWorkThanHands(Settlement settlement, Map.Map map, ThingDef bench, int standing)
        {
            if (standing <= 0) return false;
            return Backlog(settlement, map, bench) > standing * WorkBuildingTuning.JourneymanBacklogDays * WorkBuildingTuning.BenchWorkPerDay;
        }

        /// <summary>Whether <paramref name="bench"/> turns ore into metal (a furnace, not a forge).</summary>
        public static bool IsFurnace(ThingDef bench)
        {
            IReadOnlyList<RecipeDef> recipes = bench.AllRecipes;
            for (int i = 0; i < recipes.Count; i++)
            {
                if (MaterialLadder.IsMetallurgy(recipes[i])) return true;
            }
            return false;
        }

        /// <summary>The distinct benches a plan lists, in order.</summary>
        public static List<ThingDef> DistinctBenches(BuildingPlanDef def)
        {
            var result = new List<ThingDef>();
            for (int i = 0; i < def.benches.Count; i++)
            {
                if (!result.Contains(def.benches[i])) result.Add(def.benches[i]);
            }
            return result;
        }
    }

    /// <summary>
    /// Whether the town wants a workshop (buildings lane B3, the workshop family): once at least half the crafts it
    /// houses, rounded up, already have a bench standing in the town.
    ///
    /// <para/><b>Why half.</b> The workshop houses two crafts, the tailor's and the mason's, and a town that works one
    /// of them in the open yard has a craft worth a roof: a Bronze Age craftsman's shop held whatever trades its
    /// householders had, and took in others as they came. Waiting for every craft, the default rule
    /// (<see cref="PlanWantWorker"/>), leaves a town that never finds stone to cut tailoring in the rain for ever.
    /// Fewer than half is a shop mostly of empty floor. An empty spot costs nothing more than floor, because the
    /// fit-out only fills it when the craft is wanted (<see cref="PlanFitOutWorker_Crafts"/>). Crafts, not benches,
    /// are counted, so a journeyman's second bench does not raise the bar.
    /// </summary>
    public sealed class PlanWantWorker_Crafts : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            List<ThingDef> crafts = WorkBuildings.DistinctBenches(def);
            if (crafts.Count == 0) return false;
            int standing = 0;
            for (int i = 0; i < crafts.Count; i++)
            {
                if (Stands(settlement, map, crafts[i])) standing++;
            }
            return standing >= 1 && standing * 2 >= crafts.Count;
        }
    }

    /// <summary>
    /// Whether the town wants the works (buildings lane B3, the forge family's third form): once its forge stands, as
    /// for the smith's and guild workshops. Its furnaces are not asked for: a town that smelts brings its furnace in
    /// (<see cref="PlanFitOutWorker_Works"/>), and one that buys its metal still works iron at the forge.
    /// </summary>
    public sealed class PlanWantWorker_Works : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            bool any = false;
            for (int i = 0; i < def.benches.Count; i++)
            {
                if (WorkBuildings.IsFurnace(def.benches[i])) continue;
                any = true;
                if (!Stands(settlement, map, def.benches[i])) return false;
            }
            return any;
        }
    }

    /// <summary>
    /// Which bench spots of a workshop get their bench (buildings lane B3). For each craft, in the plan's order:
    /// <list type="bullet">
    /// <item>a spot for a bench the town already has standing takes it in (the first spot the oldest, as the
    /// initiative moves them);</item>
    /// <item>the craft's first spot, when the town has none of its benches, is filled only if the craft is wanted
    /// (<see cref="WorkBuildings.CraftWanted"/>): a tailor's bench nobody needs is waste;</item>
    /// <item>the next spot past the benches the town has, a journeyman's bench, is filled only when those benches have
    /// more work waiting than hands (<see cref="WorkBuildings.MoreWorkThanHands"/>);</item>
    /// <item>any spot beyond that waits its turn.</item>
    /// </list>
    /// So a guild workshop or factory that houses four tailors' benches has one in most towns, and the floor for the
    /// rest. That is the history: a guild master's shop had the benches its orders kept busy, and a mill floor was
    /// filled frame by frame as trade grew.
    /// </summary>
    public class PlanFitOutWorker_Crafts : PlanFitOutWorker
    {
        public override bool HoldsBench(Settlement settlement, Map.Map map, PublicBuilding building, ThingDef bench, int nth)
        {
            int standing = WorkBuildings.StandingBenches(settlement, map, building, bench);
            if (nth < standing) return true;
            if (nth > standing) return false;
            return standing == 0 ? WorkBuildings.CraftWanted(map, bench) : WorkBuildings.MoreWorkThanHands(settlement, map, bench, standing);
        }
    }

    /// <summary>
    /// Which bench spots of the works get their bench (buildings lane B3): every forge spot, as the guild workshop's
    /// two hearths, and a furnace spot only for a furnace the town already has standing, which moves inside with its
    /// bills. A works is built round the smelting the town does; it does not light a furnace nobody feeds, and the
    /// smelting initiative (<see cref="SmeltingInitiative"/>) already raises a furnace when metal is wanted.
    /// </summary>
    public sealed class PlanFitOutWorker_Works : PlanFitOutWorker
    {
        public override bool HoldsBench(Settlement settlement, Map.Map map, PublicBuilding building, ThingDef bench, int nth)
        {
            if (!WorkBuildings.IsFurnace(bench)) return true;
            return nth < WorkBuildings.StandingBenches(settlement, map, building, bench);
        }
    }
}
