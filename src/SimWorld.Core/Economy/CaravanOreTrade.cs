using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// A town short of an ore buys it from a trade caravan standing at its gate (backlog 41).
    /// <para/>
    /// <b>Why.</b> A visiting caravan could only be traded with by the player's own hand
    /// (<c>God.View.GodCommands.BuyFromTrader</c>), and no caravan carried ore at all, so a town with no tin on
    /// its map waited weeks for its prospectors to find some (seed 102 waited 41 days to cast its first bronze).
    /// Real towns bought the metal their ground lacked from whoever brought it: the Old Assyrian merchants at
    /// Kanesh sold tin to Anatolian towns by the donkey-load, and a town's own smiths and elders did that buying,
    /// not a distant ruler. So the town does it here, the way it already sends its own caravans out for ore
    /// (<see cref="MetalImport"/>): the same shortfall (<see cref="ProspectingInitiative.OreShortfalls"/> with a
    /// caravan's load), the same payment (silver first, then food above the fields' reserve, then logs beyond what
    /// the woodpile is kept for, <see cref="TimberPayment"/>, as many as the caravan's pack has room for:
    /// <see cref="PackCapacity"/>), and the prices,
    /// negotiator, treaty terms and trust the player's own purchase would get, because it is the same session
    /// (<see cref="VisitingTraderTrade.OpenSessionWith"/>).
    /// <para/>
    /// The player is not overruled: this buys only ore the town cannot otherwise smelt for want of, never more
    /// than a load, and the player can still buy and sell anything else the caravan carries. Each trade is written
    /// to the chronicle with everything it was paid in, so a town that sold its logs at the gate says so. Holds no state:
    /// the caravan's stock and the town's ledger are the record. Checked once an hour, so a caravan that stays
    /// a day or two is always met.
    /// </summary>
    public static class CaravanOreTrade
    {
        /// <summary>How often the town looks at its gate for a caravan: hourly.</summary>
        public const int IntervalTicks = GenDate.TicksPerHour;

        public static void TickMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int tick = Find.TickManager.TicksGame;
            if (tick <= 0 || tick % IntervalTicks != 0) return;
            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            if (settlement == null) return;
            TraderCaravan? caravan = TraderArrival.At(settlement.tile);
            if (caravan == null) return;
            Purchase? bought = TryTrade(settlement, map, caravan);
            if (bought != null) Find.Storyteller?.RecordChronicle(bought.Describe(settlement, caravan));
        }

        /// <summary>
        /// The most goods, in units, a caravan of <paramref name="kind"/> carries: the top of every range its stock is
        /// rolled from, silver aside. What it can take home is this less what it still carries.
        /// <para/>
        /// <b>Why a cap.</b> A caravan of pack animals travels loaded, and timber is bulky for what it is worth: a
        /// cart-trader next door could take a town's woodpile, a pack train far from home takes what its beasts can
        /// carry. This game gives its goods no mass and its caravans no beasts, so the pack is read from the most the
        /// kind ever sets out with, counted in units: RimWorld's masses (recalled, not checked: a log 0.4 kg, a unit of
        /// steel 0.5 kg) make a log about the bulk of a unit of metal, so a log takes the room of a unit of ore. Food
        /// the town pays with is not counted against the room: a unit of grain or trail cake weighs a small part of a
        /// log. Pinned by test as a behaviour (a full pack takes no logs, a light one does), not as a literal.
        /// </summary>
        public static int PackCapacity(TraderKindDef kind)
        {
            if (kind == null) throw new ArgumentNullException(nameof(kind));
            int total = 0;
            if (kind.stockGenerators == null) return 0;
            foreach (StockGenerator generator in kind.stockGenerators)
            {
                if (generator is StockGenerator_SingleDef single)
                {
                    if (single.thingDef != null && !ReferenceEquals(single.thingDef, EconomyThingDefOf.Silver)) total += single.countRange.max;
                }
                else if (generator is StockGenerator_MultiDef multi && multi.thingDefs != null)
                {
                    foreach (ThingDefCountRange entry in multi.thingDefs)
                    {
                        if (entry.def != null && !ReferenceEquals(entry.def, EconomyThingDefOf.Silver)) total += entry.count.max;
                    }
                }
            }
            return total;
        }

        /// <summary>Units of goods, silver aside, <paramref name="caravan"/> carries now.</summary>
        public static int Carried(TraderCaravan caravan)
        {
            if (caravan == null) throw new ArgumentNullException(nameof(caravan));
            int total = 0;
            foreach ((ThingDef def, int count) in caravan.Goods)
            {
                if (!ReferenceEquals(def, EconomyThingDefOf.Silver)) total += count;
            }
            return total;
        }

        /// <summary>What a gate trade bought and exactly what the town paid for it.</summary>
        public sealed class Purchase
        {
            public Purchase(ThingDef ore, int count, int silverPaid, IReadOnlyList<(ThingDef Food, int Count)> food, int logs)
            {
                Ore = ore;
                Count = count;
                SilverPaid = silverPaid;
                Food = food;
                Logs = logs;
            }

            public ThingDef Ore { get; }

            public int Count { get; }

            /// <summary>Silver out of the town's chest, net: negative when the caravan paid change for goods worth
            /// more than the ore.</summary>
            public int SilverPaid { get; }

            /// <summary>Food sold to the caravan in part payment.</summary>
            public IReadOnlyList<(ThingDef Food, int Count)> Food { get; }

            /// <summary>Spare logs sold to the caravan in part payment (<see cref="TimberPayment.Spare"/>).</summary>
            public int Logs { get; }

            /// <summary>The chronicle line: what was bought, from whom, and every good it was paid with.</summary>
            public string Describe(Settlement settlement, TraderCaravan caravan)
            {
                string who = caravan.Faction == null || string.IsNullOrEmpty(caravan.Faction.name)
                    ? "a passing caravan" : caravan.Faction.name + "'s caravan";
                var paid = new List<string>();
                if (SilverPaid > 0) paid.Add(SilverPaid + " silver");
                foreach ((ThingDef food, int count) in Food) paid.Add(count + " " + (food.label ?? food.defName));
                if (Logs > 0) paid.Add(Logs + " " + (StuffDefOf.WoodLog.label ?? StuffDefOf.WoodLog.defName));
                string payment = paid.Count == 0 ? "" : ", paying " + JoinList(paid);
                string change = SilverPaid < 0 ? " and taking " + (-SilverPaid) + " silver back" : "";
                return "Trade at the gate: " + settlement.name + " bought " + Count + " " + (Ore.label ?? Ore.defName)
                    + " from " + who + payment + change + ".";
            }

            private static string JoinList(List<string> items) =>
                items.Count == 1 ? items[0]
                : string.Join(", ", items.GetRange(0, items.Count - 1)) + " and " + items[items.Count - 1];
        }

        /// <summary>
        /// Buys, from <paramref name="caravan"/>, as much as it carries of the first ore the town is short of, up to
        /// the shortfall and what the town can pay. Returns what was bought, or null when the caravan carried
        /// nothing the town lacks, the caravan is its own people's, or the town had nothing to pay with.
        /// </summary>
        public static (ThingDef Ore, int Count)? TryBuy(Settlement settlement, Map.Map map, TraderCaravan caravan) =>
            TryTrade(settlement, map, caravan) is Purchase p ? (p.Ore, p.Count) : ((ThingDef, int)?)null;

        /// <summary>
        /// <see cref="TryBuy"/>, returning what was paid as well: silver first, then food above the fields' reserve,
        /// then spare logs (<see cref="TimberPayment.Spare"/>, the same keep the town's own ore caravans sell over) at
        /// the caravan's buy price, no more of them than its pack has room for once the ore is off it
        /// (<see cref="PackCapacity"/> less <see cref="Carried"/>).
        /// </summary>
        public static Purchase? TryTrade(Settlement settlement, Map.Map map, TraderCaravan caravan)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (caravan == null) throw new ArgumentNullException(nameof(caravan));
            if (settlement.faction != null && ReferenceEquals(settlement.faction, caravan.Faction)) return null;

            foreach ((ThingDef ore, int shortBy) in ProspectingInitiative.OreShortfalls(settlement, map, MetalImportTuning.LoadBatches))
            {
                int stock = caravan.StockOf(ore);
                if (stock <= 0) continue;

                TradeSession session = VisitingTraderTrade.OpenSessionWith(settlement, caravan);
                Tradeable oreLine = VisitingTraderTrade.LineFor(session, settlement, caravan, ore);
                float unitBuy = session.deal.UnitPrice(oreLine, TradeAction.Buy);
                if (unitBuy <= 0f) continue;

                int silver = session.deal.PlayerSilverAvailable();
                List<(Tradeable Line, int Spare, float Unit)> foods = SpareFood(session, settlement, map, caravan);
                float budget = silver;
                foreach ((Tradeable _, int spare, float unit) in foods) budget += spare * unit;
                (Tradeable Line, int Spare, float Unit)? timber = SpareTimber(session, settlement, map, caravan);

                int room = PackCapacity(caravan.TraderKind) - Carried(caravan);
                int units = Affordable(Math.Min(shortBy, stock), unitBuy, budget, timber, room);
                // Barter: what the silver does not cover is paid in food, cheapest-named first, as MetalImport does,
                // then in spare logs, as many as the caravan's pack has room for. Goods come in whole units, so a
                // payment can overshoot by part of one, and the caravan must have the silver to give that back; when it
                // has not, the town takes a unit less ore rather than be given change out of an empty purse.
                List<(ThingDef, int)>? foodPaid = null;
                int logs = 0;
                for (; units > 0; units--)
                {
                    foodPaid = Settle(session, oreLine, units, unitBuy, silver, foods, timber, room, out logs);
                    if (foodPaid != null) break;
                }
                if (units <= 0 || foodPaid == null) continue;

                int silverBefore = settlement.StoreCountOf(EconomyThingDefOf.Silver);
                if (!SettlementTradeUtility.TryExecute(session, settlement, null, out bool traded) || !traded) continue;
                VisitingTraderTrade.WriteStockBack(caravan, session);
                TradeTrust.RecordTrade(settlement.faction, caravan.Faction, units * unitBuy);
                return new Purchase(ore, units, silverBefore - settlement.StoreCountOf(EconomyThingDefOf.Silver), foodPaid, logs);
            }
            return null;
        }

        /// <summary>
        /// Sets <paramref name="session"/>'s lines to buy <paramref name="units"/> of ore, paid in silver, then food,
        /// then logs. Returns the food paid, or null (with every line cleared) when the payment overshoots by more
        /// silver than the caravan holds to give back.
        /// </summary>
        private static List<(ThingDef, int)>? Settle(
            TradeSession session, Tradeable oreLine, int units, float unitBuy, int silver,
            List<(Tradeable Line, int Spare, float Unit)> foods, (Tradeable Line, int Spare, float Unit)? timber, int room,
            out int logs)
        {
            foreach (Tradeable line in session.deal.tradeables) line.countToTransfer = 0;
            oreLine.countToTransfer = units;
            float owed = units * unitBuy - silver;
            var foodPaid = new List<(ThingDef, int)>();
            foreach ((Tradeable line, int spare, float unit) in foods)
            {
                if (owed <= 0f) break;
                int sell = Math.Min(spare, (int)Math.Ceiling(owed / unit));
                line.countToTransfer = -sell;
                owed -= sell * unit;
                foodPaid.Add((line.thingDef, sell));
            }
            logs = 0;
            if (owed > 0f && timber != null)
            {
                logs = Math.Min(LogRoom(timber.Value.Spare, room, units), (int)Math.Ceiling(owed / timber.Value.Unit));
                timber.Value.Line.countToTransfer = -logs;
            }

            float net = session.deal.NetPlayerSilverCost();
            int purse = session.deal.silverTradeable?.countOffered ?? 0;
            if (net >= 0f || (int)Math.Round(-net) <= purse) return foodPaid;
            foreach (Tradeable line in session.deal.tradeables) line.countToTransfer = 0;
            logs = 0;
            return null;
        }

        /// <summary>Logs, of <paramref name="spare"/>, a caravan with <paramref name="room"/> free in its pack can
        /// carry home once it has sold <paramref name="oreUnits"/> of ore, which frees their room too.</summary>
        private static int LogRoom(int spare, int room, int oreUnits) =>
            Math.Max(0, Math.Min(spare, room + oreUnits));

        /// <summary>
        /// The most ore, up to <paramref name="cap"/>, the town can pay for with <paramref name="budget"/> in silver and
        /// spare food and then its spare logs, of which only <see cref="LogRoom"/> count for a purchase of that size.
        /// What the town can pay less the price falls once the logs run out or fill the room, so the affordable counts
        /// are every count up to the largest; this walks down to it.
        /// </summary>
        private static int Affordable(int cap, float unitBuy, float budget, (Tradeable Line, int Spare, float Unit)? timber, int room)
        {
            for (int units = cap; units > 0; units--)
            {
                float pay = budget + (timber == null ? 0f : LogRoom(timber.Value.Spare, room, units) * timber.Value.Unit);
                if (units * unitBuy <= pay) return units;
            }
            return 0;
        }

        /// <summary>The town's spare logs (<see cref="TimberPayment.Spare"/>) with the session line they would be sold
        /// on and the caravan's price for one; null when it has none or the caravan would pay nothing for them.</summary>
        private static (Tradeable Line, int Spare, float Unit)? SpareTimber(TradeSession session, Settlement settlement, Map.Map map, TraderCaravan caravan)
        {
            int spare = TimberPayment.Spare(settlement, map);
            if (spare <= 0) return null;
            Tradeable line = VisitingTraderTrade.LineFor(session, settlement, caravan, StuffDefOf.WoodLog);
            float unit = session.deal.UnitPrice(line, TradeAction.Sell);
            if (unit <= 0f) return null;
            return (line, spare, unit);
        }

        /// <summary>Each food the town could sell without eating into its reserve (<see cref="MetalImport.SpareNutrition"/>),
        /// with the session line it would be sold on and the caravan's price for one unit, in defName order.</summary>
        private static List<(Tradeable Line, int Spare, float Unit)> SpareFood(TradeSession session, Settlement settlement, Map.Map map, TraderCaravan caravan)
        {
            var result = new List<(Tradeable, int, float)>();
            float spareNutrition = MetalImport.SpareNutrition(settlement, map);
            if (spareNutrition <= 0f) return result;
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(settlement))
            {
                if (spareNutrition <= 0f) break;
                float nutrition = food.ingestible!.nutrition;
                int spare = Math.Min(count, (int)Math.Floor(spareNutrition / nutrition));
                if (spare <= 0) continue;
                Tradeable line = VisitingTraderTrade.LineFor(session, settlement, caravan, food);
                float unit = session.deal.UnitPrice(line, TradeAction.Sell);
                if (unit <= 0f) continue;
                result.Add((line, spare, unit));
                spareNutrition -= spare * nutrition;
            }
            return result;
        }
    }
}
