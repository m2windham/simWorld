using System;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// Timber as payment for ore (<see cref="MetalImport"/>): the logs a town holds beyond everything its own woodpile
    /// is kept for, sold to the neighbour it buys ore from, after its silver and its spare food.
    ///
    /// <para/><b>The problem.</b> A town paid for ore in silver and then in food above what its fields must hold. On
    /// seed 102 (builder, Dec 14) Hartglen spent its 83 silver on its first load of copper ore on day 90; at the next
    /// two caravans, days 120 and 150, its food sat under its fields' reserve, so it bought nothing, and the Bronze
    /// age's "50 bronze cast" stood at 40 for 87 days while the town held 436 to 954 logs in its ledger over a wood
    /// target of nothing to 214.
    ///
    /// <para/><b>Real-life analogue.</b> Timber was one of the great goods of the Bronze Age trade that carried
    /// copper and tin: Byblos shipped cedar to Egypt, Ugarit and Cyprus sent timber with their copper, and Mesopotamia,
    /// short of both wood and metal, bought them together. A town pays with what it has to spare.
    ///
    /// <para/><b>What is spare.</b> The logs held, on the map and in the ledger (<see cref="WoodStock.Held"/>), over
    /// what the town keeps wood for: its sites' lack, its fires' want, and a season of their burn, counted whether or
    /// not a fire is being stoked this moment (<see cref="WoodStock.Target"/> drops the season while one is, which is
    /// right for felling and wrong for selling). No more than the ledger holds, since a load is paid out of the ledger.
    /// The woodcutters fell only to the town's own target, so selling the surplus never sends them out for more.
    ///
    /// <para/><b>What a log is worth down a road (Dec 14, trade follow-up).</b> A log was full price to the ore seller
    /// however far off it stood, while a grain seller took the same log less the carting (<see cref="PaymentInKind"/>).
    /// One rule now prices both: <see cref="PaymentInKind.Price"/> over the road to the seller, so a log is worth its
    /// price at the seller's own door less the carting there, and nothing once the carting would eat two thirds of it.
    /// The buyer's own pack train carries the logs out, so it is the buyer who pays the carting, and no back load caps
    /// how many go. A caravan at the gate (<see cref="CaravanOreTrade"/>) values them its own way, up to its pack room.
    /// Real life: overland, timber stayed local; it went far only by water (Byblos's cedar went to Egypt by sea), and a
    /// town with a forest and no river sold its timber to its near neighbours.
    ///
    /// <para/>Stateless; nothing here draws from <see cref="Sim.Rand"/>. Translation, recorded in
    /// <c>docs/status.json</c> (economy): RimWorld's player sells what they choose to a trader.
    /// </summary>
    public static class TimberPayment
    {
        /// <summary>Logs <paramref name="settlement"/> could sell without touching what its woodpile is kept for. Zero
        /// without a map: the keep cannot be read.</summary>
        public static int Spare(Settlement settlement, Map.Map? map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) return 0;
            ThingDef wood = StuffDefOf.WoodLog;
            int keep = WoodStock.SitesLack(map, wood) + WorkGiver_ConstructChopWood.FuelWanted(map, wood)
                + (int)Math.Ceiling(WoodStock.DailyBurn(map, wood) * WoodStock.ReserveDays);
            int spare = WoodStock.Held(map, wood, settlement) - keep;
            return Math.Max(0, Math.Min(spare, settlement.StoreCountOf(wood)));
        }

        /// <summary>What one log fetches from a seller at the far end of <paramref name="route"/>:
        /// <see cref="PaymentInKind.Price"/>, the price a grain seller over the same road gives for it.</summary>
        public static float PriceOver(TradeRouteAccess? route) => PaymentInKind.Price(StuffDefOf.WoodLog, route);

        /// <summary>What the spare logs would fetch from a seller at the far end of <paramref name="route"/>
        /// (<see cref="PriceOver"/>).</summary>
        public static float SpareValue(Settlement settlement, Map.Map? map, TradeRouteAccess? route) =>
            Spare(settlement, map) * PriceOver(route);

        /// <summary>Pays up to <paramref name="owed"/> silver's worth in spare logs into <paramref name="supplier"/>'s
        /// ledger, at what <paramref name="supplier"/> gives for a log over <paramref name="route"/>
        /// (<see cref="PriceOver"/>). Returns what is still owed; <paramref name="logs"/> is how many went.</summary>
        public static float Pay(Settlement buyer, Settlement supplier, float owed, Map.Map? map, TradeRouteAccess? route, out int logs)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (supplier == null) throw new ArgumentNullException(nameof(supplier));
            logs = 0;
            if (owed <= 0f) return owed;
            float price = PriceOver(route);
            if (price <= 0f) return owed;
            logs = Math.Min(Spare(buyer, map), (int)Math.Ceiling(owed / price - 0.0001f));
            if (logs <= 0) { logs = 0; return owed; }
            buyer.AddStore(StuffDefOf.WoodLog, -logs);
            supplier.AddStore(StuffDefOf.WoodLog, logs);
            return owed - logs * price;
        }
    }
}
