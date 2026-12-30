using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;
using SimWorld.World.Siting;

namespace SimWorld.Economy
{
    /// <summary>The numbers <see cref="MetalImport"/> runs on. None is RimWorld's (see the class doc); each is
    /// pinned by behaviour in the tests, not by its value.</summary>
    public static class MetalImportTuning
    {
        /// <summary>How often the town sends for ore: every thirty days, a caravan's round trip.</summary>
        public const int IntervalTicks = GenDate.TicksPerDay * 30;

        /// <summary>A caravan's load, in batches of the ore's smelting recipe: a season's smelting, three times
        /// the prospectors' reserve (<see cref="ProspectingTuning.ReserveBatches"/>), and no more.</summary>
        public const int LoadBatches = 15;

        /// <summary>World ore magnitude on a supplier's tile or a neighbour at which it has ore to sell, the same
        /// floor <see cref="CoalSupply.LocalCoalFloor"/> sets for coal.</summary>
        public const float SupplierOreFloor = CoalSupply.LocalCoalFloor;

        /// <summary>Days of eating a town with no map keeps back when it pays in food. Not sourced: a season's worth,
        /// so a caravan is never paid with the town's winter. A town with a map keeps back what its own fields are
        /// sown to hold instead (<see cref="MetalImport.FoodReserve(Settlement, Map.Map)"/>).</summary>
        public const float FoodReserveDays = 30f;

        /// <summary>Nutrition a citizen eats in a day. Recalled from RimWorld (a human's food need falls about 1.6
        /// a day), not sourced.</summary>
        public const float NutritionPerCitizenPerDay = 1.6f;
    }

    /// <summary>
    /// Trade for ore: a town short of an ore it knows how to smelt sends a caravan to the nearest settlement it is
    /// not at war with that has ore, and buys a load, paying in silver, then in surplus food, then in spare timber (Doug's rule for
    /// the metal lane: "Trade, Discovery Mining, etc. Normal aspects of receiving metal").
    /// <para/>
    /// <b>Why.</b> A map's ore is what map generation placed, and a town on a plain has none at all. Prospecting
    /// (<see cref="ProspectingInitiative"/>) finds more only where there is rock to find it in. The visiting
    /// caravans that could sell ore arrive about once in ten years of an arc run, and nothing buys from them but
    /// the player. Every arc run on the power merge ended with no steel: seed 20/99's last materials line read
    /// "IronOre 0 (no source)".
    /// <para/>
    /// <b>Reused, not reinvented.</b> The need is the prospectors' own (<see cref="ProspectingInitiative.OreShortfalls"/>)
    /// with a caravan's load in place of their reserve; the route and its price premium are
    /// <see cref="TradeRouteUtility"/>'s, closed by war as every trade route is; the prices are
    /// <see cref="TradeUtility"/>'s buy and sell prices; the supplier is chosen as <see cref="CoalSupply"/> chooses
    /// one for coal, by the world's deposits. The ore goes into the town's ledger, from which
    /// <see cref="SettlementBillStock"/> issues it to the smelter's bill.
    /// <para/>
    /// <b>Translated, not ported.</b> RimWorld has no settlement-to-settlement trade; its player buys from traders
    /// who come, or sends a caravan by hand. Gated on <c>PackAnimals</c>: a band with no pack animals carries no
    /// load home. Holds no state of its own: the ledgers on both sides are the record.
    /// </summary>
    public static class MetalImport
    {
        public static void TickMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int tick = Find.TickManager.TicksGame;
            if (tick <= 0 || tick % MetalImportTuning.IntervalTicks != 0) return;
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            if (settlement != null) TryImport(settlement, map);
        }

        /// <summary>Whether the town can send caravans at all.</summary>
        public static bool CanTrade()
        {
            ResearchProjectDef? packAnimals = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("PackAnimals");
            return packAnimals != null && Find.ResearchManager.IsFinished(packAnimals);
        }

        /// <summary>
        /// Buys one load of the first ore the town is short of from the cheapest supplier it has a route to.
        /// Returns what was bought (the ore and its count), or null when nothing was wanted, nobody could sell
        /// it, or the town had nothing to pay with.
        /// </summary>
        public static (ThingDef Ore, int Count)? TryImport(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (!CanTrade()) return null;
            WorldGrid? grid = Find.World?.grid;
            if (grid == null) return null;

            foreach ((ThingDef ore, int shortBy) in ProspectingInitiative.OreShortfalls(settlement, map, MetalImportTuning.LoadBatches))
            {
                Settlement? supplier = CheapestSupplier(grid, settlement, ore, out TradeRouteAccess route);
                if (supplier == null) continue;
                // The era's path can cheapen the haul (EraPathDef.importCostFactor: canals).
                float unitCost = route.UnitCostFor(ore) * Find.God.EraPaths.ImportCostFactor;
                int bought = Buy(settlement, supplier, ore, shortBy, unitCost, map, route);
                if (bought > 0) return (ore, bought);
            }
            return null;
        }

        /// <summary>The settlement with a route open to <paramref name="buyer"/> that has <paramref name="ore"/>
        /// (in its ledger, or in the ground round its tile) at the lowest route premium; ties to the lower tile.</summary>
        public static Settlement? CheapestSupplier(WorldGrid grid, Settlement buyer, ThingDef ore, out TradeRouteAccess route)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (ore == null) throw new ArgumentNullException(nameof(ore));
            route = TradeRouteAccess.None;
            Settlement? best = null;
            IEnumerable<Settlement>? all = Find.World?.Settlements;
            if (all == null) return null;
            foreach (Settlement candidate in all)
            {
                if (ReferenceEquals(candidate, buyer) || !HasOre(grid, candidate, ore)) continue;
                if (buyer.faction != null && candidate.faction != null && buyer.faction.WarWith(candidate.faction)) continue;
                TradeRouteAccess access = TradeRouteUtility.Evaluate(grid, buyer.tile, candidate.tile);
                if (!access.HasRoute) continue;
                if (best == null || access.PriceMultiplier < route.PriceMultiplier
                    || (access.PriceMultiplier == route.PriceMultiplier && candidate.tile < best.tile))
                {
                    best = candidate;
                    route = access;
                }
            }
            return best;
        }

        private static bool HasOre(WorldGrid grid, Settlement s, ThingDef ore) =>
            s.StoreCountOf(ore) > 0
            || (s.tile >= 0 && s.tile < grid.Tiles.Count
                && SiteScorer.BestNearbyMagnitude(grid, s.tile, DepositDefOf.Ore) >= MetalImportTuning.SupplierOreFloor);

        /// <summary>
        /// Buys up to <paramref name="wanted"/> of <paramref name="ore"/> at <paramref name="unitCost"/> silver each,
        /// paying from <paramref name="buyer"/>'s silver, then its food above
        /// <see cref="MetalImportTuning.FoodReserveDays"/> of eating, each sold at
        /// <see cref="TradeUtility.GetPricePlayerSell"/>, then its spare timber (<see cref="TimberPayment"/>) at what
        /// <paramref name="supplier"/> gives for a log over <paramref name="route"/> (nothing with no route known).
        /// The payment goes into <paramref name="supplier"/>'s ledger; the ore comes out of it as far as it holds
        /// any and out of its ground for the rest. Returns the units bought, and records what was paid in the chronicle.
        /// </summary>
        public static int Buy(Settlement buyer, Settlement supplier, ThingDef ore, int wanted, float unitCost, Map.Map? map = null,
            TradeRouteAccess? route = null)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (supplier == null) throw new ArgumentNullException(nameof(supplier));
            if (wanted <= 0 || unitCost <= 0f) return 0;

            float purse = Purse(buyer, map, route);
            int units = wanted * unitCost <= purse ? wanted : Math.Min(wanted, (int)Math.Floor(purse / unitCost));
            if (units <= 0) return 0;

            float owed = units * unitCost;
            int silver = Math.Min(buyer.StoreCountOf(EconomyThingDefOf.Silver), (int)Math.Ceiling(owed));
            if (silver > 0)
            {
                buyer.AddStore(EconomyThingDefOf.Silver, -silver);
                supplier.AddStore(EconomyThingDefOf.Silver, silver);
                owed -= silver;
            }
            var paid = new List<(ThingDef def, int count)>();
            if (silver > 0) paid.Add((EconomyThingDefOf.Silver, silver));
            if (owed > 0f) owed = PayInFood(buyer, supplier, owed, map, paid);
            int logs = 0;
            if (owed > 0f) TimberPayment.Pay(buyer, supplier, owed, map, route, out logs);
            if (logs > 0) paid.Add((StuffDefOf.WoodLog, logs));

            int fromStores = Math.Min(units, supplier.StoreCountOf(ore));
            if (fromStores > 0) supplier.AddStore(ore, -fromStores);
            buyer.AddStore(ore, units);
            Find.Storyteller?.RecordChronicle(Describe(buyer, supplier, ore, units, wanted, paid, route, map));
            return units;
        }

        /// <summary>
        /// The chronicle line for a load of ore bought: what came and what was paid, and, true to the payment, when
        /// the seller took the town's timber at a discount for the carting or would not take its spare timber at all.
        /// </summary>
        private static string Describe(Settlement buyer, Settlement supplier, ThingDef ore, int units, int wanted,
            List<(ThingDef def, int count)> paid, TradeRouteAccess? route, Map.Map? map)
        {
            ThingDef wood = StuffDefOf.WoodLog;
            var parts = paid.ConvertAll(p => p.def.CountedLabel(p.count));
            string text = "Ore bought: " + buyer.name + " sent to " + supplier.name + " for "
                + ore.CountedLabel(units)
                + (parts.Count > 0 ? ", paying " + Words(parts) : "") + ".";
            bool woodPaid = paid.Exists(p => ReferenceEquals(p.def, wood));
            float share = PaymentInKind.NetShare(wood, route);
            if (woodPaid && share < 1f) text += " " + supplier.name + " took the wood at a discount, for the carting.";
            else if (!woodPaid && units < wanted && share <= 0f && TimberPayment.Spare(buyer, map) > 0)
                text += " " + supplier.name + " would not take the town's spare wood: not worth the carting that far.";
            return text;
        }

        private static string Words(List<string> parts) =>
            parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[parts.Count - 1];

        /// <summary>Nutrition a town with no map keeps back: <see cref="MetalImportTuning.FoodReserveDays"/> of
        /// eating for every citizen.</summary>
        public static float FoodReserve(Settlement settlement) =>
            settlement.TotalPopulation * MetalImportTuning.NutritionPerCitizenPerDay * MetalImportTuning.FoodReserveDays;

        /// <summary>
        /// Nutrition the town keeps back when it pays for ore in food: with a map, what its fields are sown to hold today
        /// (<see cref="Building.FarmingInitiative.StoreTarget"/>: the harvest after the next lean season, and a lean
        /// month over); without one, <see cref="FoodReserve(Settlement)"/>.
        /// <para/>
        /// Why one figure. The flat thirty days was set when the fields were sown to hold a year, so it sat at half
        /// the store. Once the sowing stop became the season (the store shrinkage pass), the town held fifteen to
        /// twenty days and thirty stood above it all year: a Classical town with no ore underfoot had no food to
        /// spare for 435 days and smelted no iron, for want of a load that cost less than a day's eating (arc, seed
        /// 101). A real town sold the grain its winter did not need, and kept the rest.
        /// <para/>
        /// Ore is paid over this reserve in every age, a market age included: an industrial town sold its produce for
        /// the raw stuff of its works and bought its bread at the market, which tops the larder back up toward its
        /// stock (<see cref="GrainPurchase.MarketReserve"/>). Holding the whole market stock back from ore starved the
        /// works instead: on the 4-seed arc and the trader and builder play styles (seed 99, Dec 30) the town stood
        /// short of 300 iron ore with no food to spare, and its first generator came a month late.
        /// </summary>
        public static float FoodReserve(Settlement settlement, Map.Map? map) =>
            map == null ? FoodReserve(settlement) : Building.FarmingInitiative.StoreTarget(settlement, map);

        /// <summary>Nutrition the town could sell for ore without eating into its reserve: what it holds on its map and in
        /// its ledger over <see cref="FoodReserve(Settlement, Map.Map)"/> (its ledger alone without a map), and no more
        /// than its ledger holds, since a load is paid out of the ledger.</summary>
        public static float SpareNutrition(Settlement settlement, Map.Map? map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            return map == null ? SpareOver(settlement, null, FoodReserve(settlement)) : SpareOver(settlement, map, FoodReserve(settlement, map));
        }

        /// <summary>Nutrition the town could give or sell away for anything but ore: as <see cref="SpareNutrition"/>,
        /// but in a market age over the stock it buys toward (<see cref="GrainPurchase.MarketReserve"/>), so that grain
        /// bought at the market is not handed on as a toll, to a neighbour's plea or to another buyer and bought again.</summary>
        public static float SpareOverStock(Settlement settlement, Map.Map? map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) return SpareNutrition(settlement, null);
            return SpareOver(settlement, map, GrainPurchase.MarketReserve(settlement, map, FoodReserve(settlement, map)));
        }

        private static float SpareOver(Settlement settlement, Map.Map? map, float reserve)
        {
            float ledger = SettlementLarder.StoredNutrition(settlement);
            if (map == null) return ledger - reserve;
            return Math.Min(ledger, HuntingInitiative.NutritionAvailable(settlement, map) - reserve);
        }

        /// <summary>What the town's food above its reserve would fetch.</summary>
        public static float SurplusFoodValue(Settlement settlement, Map.Map? map = null)
        {
            float spare = SpareNutrition(settlement, map);
            if (spare <= 0f) return 0f;
            float value = 0f;
            foreach ((ThingDef food, int count) in FoodsByDefName(settlement))
            {
                float nutrition = food.ingestible!.nutrition;
                int sellable = Math.Min(count, (int)Math.Floor(spare / nutrition));
                if (sellable <= 0) continue;
                value += sellable * TradeUtility.GetPricePlayerSell(food);
                spare -= sellable * nutrition;
                if (spare <= 0f) break;
            }
            return value;
        }

        /// <summary>What <paramref name="settlement"/> can pay a neighbour at the far end of <paramref name="route"/>
        /// for ore: its silver, its food above its reserve (<see cref="SurplusFoodValue"/>), and its timber beyond what
        /// its woodpile is kept for at what that neighbour gives for a log over the road
        /// (<see cref="TimberPayment.SpareValue"/>; nothing with no route known), paid in that order.</summary>
        public static float Purse(Settlement settlement, Map.Map? map, TradeRouteAccess? route)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            return settlement.StoreCountOf(EconomyThingDefOf.Silver) + SurplusFoodValue(settlement, map) + TimberPayment.SpareValue(settlement, map, route);
        }

        private static float PayInFood(Settlement buyer, Settlement supplier, float owed, Map.Map? map, List<(ThingDef def, int count)> paid)
        {
            float spare = SpareNutrition(buyer, map);
            foreach ((ThingDef food, int count) in FoodsByDefName(buyer))
            {
                if (owed <= 0f || spare <= 0f) break;
                float price = TradeUtility.GetPricePlayerSell(food);
                float nutrition = food.ingestible!.nutrition;
                if (price <= 0f || nutrition <= 0f) continue;
                int units = Math.Min(count, Math.Min((int)Math.Ceiling(owed / price), (int)Math.Floor(spare / nutrition)));
                if (units <= 0) continue;
                buyer.AddStore(food, -units);
                supplier.AddStore(food, units);
                paid.Add((food, units));
                owed -= units * price;
                spare -= units * nutrition;
            }
            return owed;
        }

        internal static List<(ThingDef, int)> FoodsByDefName(Settlement settlement)
        {
            var foods = new List<(ThingDef, int)>();
            foreach (KeyValuePair<ThingDef, int> kv in settlement.Stores)
            {
                if (kv.Value > 0 && kv.Key.IsNutritionGivingIngestible && kv.Key.ingestible!.nutrition > 0f) foods.Add((kv.Key, kv.Value));
            }
            foods.Sort((a, b) => string.CompareOrdinal(a.Item1.defName, b.Item1.defName));
            return foods;
        }
    }
}
