using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// One chronicle line a day for the ore a town buys from one caravan, however many hourly purchases it took.
    ///
    /// <para/><b>Why.</b> <see cref="CaravanOreTrade"/> looks at the gate every hour and buys what the caravan carries
    /// and the town can pay for that hour, so a caravan staying two days wrote a line per purchase: fourteen "bought 1
    /// tin ... paying 4 plain meal" lines on days 181 and 182 (round 6 review, hands-off seed 101). A town's books
    /// would show the day's dealings with one trader as one entry. The purchases themselves are unchanged.
    ///
    /// <para/>Holds the day's open line in memory only: after a load the next purchase starts a new line, which at
    /// worst writes one line more.
    /// </summary>
    internal static class CaravanTradeLine
    {
        [ThreadStatic] private static ChronicleEntry? openEntry;
        [ThreadStatic] private static TraderCaravan? openCaravan;
        [ThreadStatic] private static Settlement? openTown;
        [ThreadStatic] private static CaravanOreTrade.Purchase? openTotal;

        /// <summary>Writes <paramref name="bought"/> to the chronicle, or adds it to today's line for the same town,
        /// caravan and ore.</summary>
        public static void Record(Settlement town, TraderCaravan caravan, CaravanOreTrade.Purchase bought)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (caravan == null) throw new ArgumentNullException(nameof(caravan));
            if (bought == null) throw new ArgumentNullException(nameof(bought));
            Storyteller? teller = Find.Storyteller;
            if (teller == null) return;

            int today = Find.TickManager.TicksGame / GenDate.TicksPerDay;
            ChronicleEntry? entry = openEntry;
            CaravanOreTrade.Purchase? total = openTotal;
            if (entry != null && total != null && ReferenceEquals(openCaravan, caravan) && ReferenceEquals(openTown, town)
                && total.Ore == bought.Ore && entry.tick / GenDate.TicksPerDay == today && Contains(teller.Chronicle, entry))
            {
                total = Merge(total, bought);
                entry.incidentDefName = total.Describe(town, caravan);
                openTotal = total;
                return;
            }

            openEntry = teller.RecordChronicle(bought.Describe(town, caravan));
            openCaravan = caravan;
            openTown = town;
            openTotal = bought;
        }

        private static bool Contains(IReadOnlyList<ChronicleEntry> chronicle, ChronicleEntry entry)
        {
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(chronicle[i], entry)) return true;
            }
            return false;
        }

        internal static CaravanOreTrade.Purchase Merge(CaravanOreTrade.Purchase a, CaravanOreTrade.Purchase b)
        {
            var food = new List<(ThingDef Food, int Count)>(a.Food);
            foreach ((ThingDef f, int n) in b.Food)
            {
                int at = food.FindIndex(x => x.Food == f);
                if (at >= 0) food[at] = (f, food[at].Count + n);
                else food.Add((f, n));
            }
            return new CaravanOreTrade.Purchase(a.Ore, a.Count + b.Count, a.SilverPaid + b.SilverPaid, food, a.Logs + b.Logs);
        }
    }
}
