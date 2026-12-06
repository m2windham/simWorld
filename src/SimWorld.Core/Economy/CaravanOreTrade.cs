using System;
using System.Collections.Generic;

using SimWorld.AI;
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
    /// caravan's load), the same payment (silver first, then food above a season's reserve), and the prices,
    /// negotiator, treaty terms and trust the player's own purchase would get, because it is the same session
    /// (<see cref="VisitingTraderTrade.OpenSessionWith"/>).
    /// <para/>
    /// The player is not overruled: this buys only ore the town cannot otherwise smelt for want of, never more
    /// than a load, and the player can still buy and sell anything else the caravan carries. Holds no state:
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
            if (caravan != null) TryBuy(settlement, map, caravan);
        }

        /// <summary>
        /// Buys, from <paramref name="caravan"/>, as much as it carries of the first ore the town is short of, up to
        /// the shortfall and what the town can pay. Returns what was bought, or null when the caravan carried
        /// nothing the town lacks, the caravan is its own people's, or the town had nothing to pay with.
        /// </summary>
        public static (ThingDef Ore, int Count)? TryBuy(Settlement settlement, Map.Map map, TraderCaravan caravan)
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
                List<(Tradeable Line, int Spare, float Unit)> foods = SpareFood(session, settlement, caravan);
                float budget = silver;
                foreach ((Tradeable _, int spare, float unit) in foods) budget += spare * unit;

                int units = Math.Min(Math.Min(shortBy, stock), (int)Math.Floor(budget / unitBuy));
                if (units <= 0) continue;
                oreLine.countToTransfer = units;

                // Barter: what the silver does not cover is paid in food, cheapest-named first, as MetalImport does.
                float owed = units * unitBuy - silver;
                foreach ((Tradeable line, int spare, float unit) in foods)
                {
                    if (owed <= 0f) break;
                    int sell = Math.Min(spare, (int)Math.Ceiling(owed / unit));
                    line.countToTransfer = -sell;
                    owed -= sell * unit;
                }

                // A sale can only overshoot by part of one unit of food, but the caravan must still be able to pay it.
                float net = session.deal.NetPlayerSilverCost();
                int purse = session.deal.silverTradeable?.countOffered ?? 0;
                if (net < 0f && (int)Math.Round(-net) > purse) continue;

                if (!SettlementTradeUtility.TryExecute(session, settlement, null, out bool traded) || !traded) continue;
                VisitingTraderTrade.WriteStockBack(caravan, session);
                TradeTrust.RecordTrade(settlement.faction, caravan.Faction, units * unitBuy);
                return (ore, units);
            }
            return null;
        }

        /// <summary>Each food the town could sell without eating into <see cref="MetalImport.FoodReserve"/>, with the
        /// session line it would be sold on and the caravan's price for one unit, in defName order.</summary>
        private static List<(Tradeable Line, int Spare, float Unit)> SpareFood(TradeSession session, Settlement settlement, TraderCaravan caravan)
        {
            var result = new List<(Tradeable, int, float)>();
            float spareNutrition = SettlementLarder.StoredNutrition(settlement) - MetalImport.FoodReserve(settlement);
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
