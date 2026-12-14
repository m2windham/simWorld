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

        /// <summary>What the spare logs would fetch.</summary>
        public static float SpareValue(Settlement settlement, Map.Map? map) =>
            Spare(settlement, map) * TradeUtility.GetPricePlayerSell(StuffDefOf.WoodLog);

        /// <summary>Pays up to <paramref name="owed"/> silver's worth in spare logs into <paramref name="supplier"/>'s
        /// ledger. Returns what is still owed.</summary>
        public static float Pay(Settlement buyer, Settlement supplier, float owed, Map.Map? map)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (supplier == null) throw new ArgumentNullException(nameof(supplier));
            if (owed <= 0f) return owed;
            float price = TradeUtility.GetPricePlayerSell(StuffDefOf.WoodLog);
            if (price <= 0f) return owed;
            int logs = Math.Min(Spare(buyer, map), (int)Math.Ceiling(owed / price));
            if (logs <= 0) return owed;
            buyer.AddStore(StuffDefOf.WoodLog, -logs);
            supplier.AddStore(StuffDefOf.WoodLog, logs);
            return owed - logs * price;
        }
    }
}
