using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.AI
{
    /// <summary>
    /// <b>A settlement hunts for hides as well as for meat.</b> The second half of the hunting gate
    /// (<see cref="HuntingInitiative.WantsMeat(Map.Map)"/> is the first): hunters go out while the leather the
    /// settlement holds cannot pay for the leather work standing on its benches, and stop once it can.
    /// <para/>
    /// <b>The defect this closes.</b> Leather comes only from butchering an animal, and the settlement hunted only
    /// while short of food. Once the fields fed the town, nobody hunted again, so the hides of the first two months
    /// (a manhunter pack, the founding hunts) were all the leather a town ever had. On the 2026-11-30 arcs the hide
    /// coat bill stood unfilled for years: seed 4242 (band 30) stopped at 42 coats for 59 people; in a world with
    /// rival peoples from the start, where raids killed two or three a month, seed 99 (band 20) had 8 of 29 in
    /// armour on day 210, against 26 of 29 in the solo world the same seed founds.
    /// <para/>
    /// <b>Translation.</b> A RimWorld player marks animals for hunting when the tailor runs out of hides, not only
    /// when the larder does. With no player the settlement does it on the figure the benches already carry: what
    /// the standing leather bills still have to make, in leather. Bounded by those bills, which
    /// <see cref="OutfittingInitiative"/> sizes by the citizens who lack the product, so a town that has dressed
    /// everybody stops hunting for hides.
    /// <para/>
    /// <b>Which defs are leather.</b> Whatever an animal race names as its <see cref="RaceProperties.leatherDef"/>:
    /// leather is what butchering yields, so that is the honest list, read from content and never from a name.
    /// <para/>
    /// Stateless, like <see cref="HuntingInitiative"/>: read fresh on every job search, nothing to save.
    /// </summary>
    public static class LeatherHunting
    {
        /// <summary>Whether the settlement that owns <paramref name="map"/> (or, with none, the people on it)
        /// should be hunting for hides.</summary>
        public static bool WantsLeather(Map.Map map) => WantsLeather(HuntingInitiative.SettlementFor(map), map);

        /// <summary>
        /// Whether the leather <paramref name="settlement"/> holds, on <paramref name="map"/> and in its ledger, is
        /// less than its standing leather bills still need (<see cref="LeatherWanted"/>). Strictly less, like the
        /// food gate.
        /// </summary>
        public static bool WantsLeather(Settlement? settlement, Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int wanted = LeatherWanted(map);
            return wanted > 0 && LeatherHeld(settlement, map) < wanted;
        }

        /// <summary>
        /// Leather the production bills standing on <paramref name="map"/>'s benches still have to use: for every
        /// bill that would be worked now, the iterations it has left (<see cref="IterationsLeft"/>) times the
        /// leather one iteration takes.
        /// </summary>
        public static int LeatherWanted(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            HashSet<ThingDef> leathers = Leathers();
            if (leathers.Count == 0) return 0;
            int wanted = 0;
            IReadOnlyList<Thing> benches = map.listerThings.ThingsInGroup(ThingRequestGroup.PotentialBillGiver);
            for (int b = 0; b < benches.Count; b++)
            {
                if (!benches[b].Spawned) continue;
                CompBillGiver? comp = (benches[b] as ThingWithComps)?.GetComp<CompBillGiver>();
                if (comp == null) continue;
                IReadOnlyList<Bill> bills = comp.BillStack.Bills;
                for (int i = 0; i < bills.Count; i++)
                {
                    if (bills[i] is not Bill_Production bill || bill.recipe.ingredients == null) continue;
                    if (!bill.ShouldDoNow() || !bill.recipe.AvailableNow) continue;
                    int perIteration = LeatherPerIteration(bill.recipe, leathers);
                    if (perIteration > 0) wanted += perIteration * IterationsLeft(bill, comp);
                }
            }
            return wanted;
        }

        /// <summary>Leather lying on <paramref name="map"/> plus leather in <paramref name="settlement"/>'s ledger.</summary>
        public static int LeatherHeld(Settlement? settlement, Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int held = 0;
            foreach (ThingDef leather in Leathers())
            {
                held += MaterialLadder.OnMap(map, leather) + (settlement?.StoreCountOf(leather) ?? 0);
            }
            return held;
        }

        /// <summary>
        /// Whether a wild animal that yields <paramref name="def"/> when butchered stands on <paramref name="map"/>:
        /// the leather is to be had by hunting it. What lets a leather recipe stay "in reach" once the last hide is
        /// used (<see cref="Armoury.IngredientsInReach"/>); without it the bill was deleted the moment the leather
        /// ran out, and with no bill there was nothing to hunt for.
        /// </summary>
        public static bool OnTheHoof(Map.Map map, ThingDef def)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (def == null) return false;
            IReadOnlyList<Thing> pawns = map.listerThings.ThingsInGroup(ThingRequestGroup.Pawn);
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i] is Pawn animal && HuntUtility.IsHuntableAnimal(animal)
                    && ReferenceEquals(animal.RaceProps.leatherDef, def)) return true;
            }
            return false;
        }

        /// <summary>Whether butchering <paramref name="animal"/> yields any leather.</summary>
        public static bool YieldsLeather(Pawn animal) => animal?.RaceProps.leatherDef != null;

        /// <summary>Every def some race yields as leather.</summary>
        public static HashSet<ThingDef> Leathers()
        {
            var leathers = new HashSet<ThingDef>();
            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef? leather = all[i].race?.leatherDef;
                if (leather != null) leathers.Add(leather);
            }
            return leathers;
        }

        /// <summary>Leather one iteration of <paramref name="recipe"/> takes: the count of every ingredient that
        /// accepts a leather.</summary>
        private static int LeatherPerIteration(RecipeDef recipe, HashSet<ThingDef> leathers)
        {
            int per = 0;
            foreach (IngredientCount ingredient in recipe.ingredients!)
            {
                foreach (ThingDef leather in leathers)
                {
                    if (!ingredient.filter.Allows(leather)) continue;
                    per += (int)Math.Ceiling(ingredient.GetBaseCount());
                    break;
                }
            }
            return per;
        }

        /// <summary>Iterations <paramref name="bill"/> has still to make: the gap to its target for a target-count
        /// bill (products lying unclaimed count, as the bill itself counts them), the repeats left for a repeat-count
        /// bill, one at a time for a bill that repeats forever.</summary>
        private static int IterationsLeft(Bill_Production bill, CompBillGiver comp)
        {
            switch (bill.repeatMode)
            {
                case BillRepeatMode.TargetCount:
                    return Math.Max(0, bill.targetCount - comp.CountProducts(bill));
                case BillRepeatMode.RepeatCount:
                    return Math.Max(0, bill.repeatCount);
                default:
                    return 1;
            }
        }
    }
}
