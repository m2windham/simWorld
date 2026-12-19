using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// The settlement decides for itself to melt down captured arms and armour (system: crafting.materialladder):
    /// while some metal is wanted (<see cref="MaterialLadder.MetalWanted"/>) and spare pieces holding it lie on the
    /// map (<see cref="Salvage.SpareOnMap"/>), each furnace that can work them keeps a standing melting-down bill at
    /// the top of its stack; when none is left, the bill goes. A piece no standing furnace can work has one raised,
    /// as <see cref="SmeltingInitiative.EnsureBench"/> raises a furnace for ore. RimWorld's player queues "smelt
    /// weapon" by hand; there is no player here, the translation <see cref="SmeltingInitiative"/> made for ore.
    ///
    /// <para/>The bill itself takes only what <see cref="Salvage.MeltableNow"/> allows, piece by piece, so a citizen's
    /// next spear is never melted and a furnace never takes metal it cannot work. Stateless: the bill saves with its
    /// bench.
    /// </summary>
    public static class SalvageInitiative
    {
        public static void TickMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (Find.TickManager.TicksGame % SmeltingInitiative.IntervalTicks != 0) return;
            Run(map);
        }

        /// <summary>The ungated logic, public so a test can drive one pass. Returns the benches holding a bill.</summary>
        public static int Run(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            RecipeDef recipe = SalvageDefOf.Salvage_MeltDown;

            var melt = new List<Thing>();
            IReadOnlyList<Thing> spare = Salvage.SpareOnMap(map);
            if (spare.Count > 0)
            {
                IReadOnlyDictionary<ThingDef, int> wanted = Salvage.WantedNow(map, fresh: true);
                for (int i = 0; i < spare.Count; i++)
                {
                    if (Salvage.GivesWanted(spare[i], wanted)) melt.Add(spare[i]);
                }
            }

            int billed = 0;
            var workable = new HashSet<Thing>();
            IReadOnlyList<Thing> benches = map.listerThings.ThingsInGroup(ThingRequestGroup.PotentialBillGiver);
            for (int b = 0; b < benches.Count; b++)
            {
                if (!(benches[b] is ThingWithComps bench) || bench.GetComp<CompBillGiver>() is not CompBillGiver comp) continue;
                if (recipe.recipeUsers == null || !recipe.recipeUsers.Contains(bench.def)) continue;
                bool any = false;
                for (int i = 0; i < melt.Count; i++)
                {
                    if (!Salvage.CanMeltAt(bench.def, Salvage.MetalContent(melt[i].def, melt[i].Stuff))) continue;
                    workable.Add(melt[i]);
                    any = true;
                }
                Bill? bill = BillFor(comp, recipe);
                if (!any)
                {
                    if (bill != null) comp.BillStack.Delete(bill);
                    continue;
                }
                if (bill == null)
                {
                    bill = new Bill_Production(recipe) { repeatMode = BillRepeatMode.Forever };
                    comp.BillStack.AddBill(bill);
                }
                // First on the bench: the pieces are there now, and a melted spear is the metal the next bill needs.
                for (int moves = IndexOf(comp.BillStack, bill); moves > 0; moves--) comp.BillStack.Reorder(bill, -1);
                billed++;
            }

            // A piece no standing furnace can work: raise the furnace for its metal, once a pass.
            for (int i = 0; i < melt.Count; i++)
            {
                if (workable.Contains(melt[i])) continue;
                if (RaiseFurnaceFor(map, melt[i])) break;
            }
            return billed;
        }

        private static bool RaiseFurnaceFor(Map.Map map, Thing piece)
        {
            foreach (KeyValuePair<ThingDef, int> metal in Salvage.MetalContent(piece.def, piece.Stuff))
            {
                foreach (RecipeDef maker in Salvage.MakersOf(metal.Key))
                {
                    if (MaterialLadder.BenchFor(map, maker) != MaterialLadder.BenchState.CanRaise) continue;
                    SmeltingInitiative.EnsureBench(map, maker);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The melting-down bill on a bench, or null.</summary>
        public static Bill? BillFor(CompBillGiver comp, RecipeDef recipe)
        {
            IReadOnlyList<Bill> bills = comp.BillStack.Bills;
            for (int i = 0; i < bills.Count; i++)
            {
                if (ReferenceEquals(bills[i].recipe, recipe)) return bills[i];
            }
            return null;
        }

        private static int IndexOf(BillStack stack, Bill bill)
        {
            for (int i = 0; i < stack.Count; i++)
            {
                if (ReferenceEquals(stack[i], bill)) return i;
            }
            return -1;
        }
    }
}
