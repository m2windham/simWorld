using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// What a tribute may ask, and what it is paid in (backlog 16).
    ///
    /// <para/><b>What was wrong.</b> A demand was the civilization's threat points times the strength gap, and only
    /// silver counted towards it. Threat points are mostly the people (a band of twenty is about 170 points
    /// before it owns anything), so the figure had nothing to do with what the town held: seed 101 was asked 255
    /// silver on day 1, when everything it owned was worth 260, and a town that never trades has no silver at
    /// all. Every demand went unpaid and every one ended in the reprisal, whatever the town could have spared.
    ///
    /// <para/><b>The rule now, from history.</b> Tribute was set at what the payer could bear, because a
    /// tributary bled dry pays nothing next year: the tithe was a tenth, the Athenian <i>phoros</i> and the
    /// Assyrian vassal levies were a fixed share of what a city produced, and the Mongol <i>tamga</i> a few
    /// parts in a hundred. And it was paid in what the payer had: grain, cattle, cloth, metal, and coin where
    /// there was coin. So:
    /// <list type="bullet">
    /// <item><b>How much.</b> At most <see cref="BearableShare"/> (a tenth) of what the treasury could hand over,
    /// times the strength gap's <see cref="TributeDemanders.DemandFactor"/>: an empire four times your size asks
    /// fifteen parts in a hundred, a raiding band a quarter your size five. Never more than the threat-point figure
    /// the demand used to be; a rich town is not asked more than it could be raided for.</item>
    /// <item><b>In what.</b> Silver first, then goods worth carrying off (the same line raids draw,
    /// <see cref="RaidSpoils.WorthCarryingOff"/>: no firewood, stone or ore), a like share of each, at market
    /// value. Taken from the seat's stores, where a quest reward is banked, and never from the larder on the map
    /// (<see cref="SettlementStockInitiative"/> banks only what is above it).</item>
    /// <item><b>The reprisal is not shrunk with it.</b> An unpaid demand is answered by a raid sized to what the
    /// demander could field against you (the old figure, threat points times the gap); a modest demand refused
    /// does not buy a modest punishment.</item>
    /// </list>
    /// A town with nothing to hand over is not asked: nobody sends envoys for nothing.
    ///
    /// <para/><b>Across the eras.</b> The same rule reads differently as a town grows: a Stone Age band hands
    /// over a few baskets of food and hides, a medieval town a cartload of grain and cloth, an industrial one
    /// pays in silver. No roll anywhere in here, for the reason <see cref="QuestPart_Tribute"/> gives.
    ///
    /// <para/>The share is this port's own reading of the history above, not a sourced RimWorld number; tests pin
    /// the behaviour (a demand a town can meet, the order goods go in), not the literal.
    /// </summary>
    public static class TributeBurden
    {
        /// <summary>The share of what the treasury could hand over that a demand at parity may ask: a tenth.</summary>
        public const float BearableShare = 0.10f;

        /// <summary>Market value of what <paramref name="treasury"/> could hand over now: its silver and every
        /// stored good worth carrying off. 0 with no treasury.</summary>
        public static float PayableValue(Settlement? treasury)
        {
            if (treasury == null) return 0f;
            float total = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in treasury.Stores)
            {
                if (entry.Value <= 0 || !Payable(entry.Key)) continue;
                total += TradeUtility.BaseMarketValue(entry.Key) * entry.Value;
            }
            return total;
        }

        /// <summary>The most a demander whose strength gap gives <paramref name="factor"/> may ask of a treasury
        /// that could hand over <paramref name="payable"/>.</summary>
        public static float Ceiling(float payable, float factor) => Math.Max(0f, payable) * BearableShare * factor;

        /// <summary>The demand: the threat-point figure (<paramref name="points"/> times <paramref name="factor"/>),
        /// held to <see cref="Ceiling"/>.</summary>
        public static float Demand(float points, float factor, float payable) =>
            Math.Min(Math.Max(0f, points) * factor, Ceiling(payable, factor));

        /// <summary>Whether <paramref name="def"/> can go to a tribute collector: silver, or a good with a market
        /// value that raiders would carry off.</summary>
        public static bool Payable(ThingDef def)
        {
            if (def == null) return false;
            if (ReferenceEquals(def, EconomyThingDefOf.Silver)) return true;
            return RaidSpoils.WorthCarryingOff(def) && TradeUtility.BaseMarketValue(def) > 0f;
        }

        /// <summary>
        /// Hands <paramref name="value"/> over out of <paramref name="treasury"/>: silver first, then a like share
        /// of every payable good, whole units, rounded up so the collector is never short. Nothing moves unless the
        /// whole of it can (all or nothing, <see cref="QuestPart_Tribute"/>). Deterministic: goods are taken in
        /// def-name order and no roll is drawn.
        /// </summary>
        public static TributeHandOver TryHandOver(Settlement? treasury, int value)
        {
            if (treasury == null || value <= 0) return default;
            if (PayableValue(treasury) < value) return default;

            int silver = 0;
            ThingDef? silverDef = EconomyThingDefOf.Silver;
            if (silverDef != null)
            {
                silver = Math.Min(value, treasury.StoreCountOf(silverDef));
                if (silver > 0) treasury.AddStore(silverDef, -silver);
            }
            int owed = value - silver;
            var goods = new List<KeyValuePair<ThingDef, int>>();
            float goodsValue = 0f;
            if (owed > 0)
            {
                List<KeyValuePair<ThingDef, int>> stock = treasury.Stores
                    .Where(e => e.Value > 0 && !ReferenceEquals(e.Key, silverDef) && Payable(e.Key))
                    .OrderBy(e => e.Key.defName, StringComparer.Ordinal)
                    .ToList();
                float stockValue = stock.Sum(e => TradeUtility.BaseMarketValue(e.Key) * e.Value);
                float share = stockValue > 0f ? Math.Min(1f, owed / stockValue) : 0f;
                foreach (KeyValuePair<ThingDef, int> e in stock)
                {
                    if (goodsValue >= owed) break;
                    int take = Math.Min(e.Value, (int)Math.Ceiling(e.Value * share - 1e-4));
                    if (take <= 0) continue;
                    treasury.AddStore(e.Key, -take);
                    goods.Add(new KeyValuePair<ThingDef, int>(e.Key, take));
                    goodsValue += TradeUtility.BaseMarketValue(e.Key) * take;
                }
                // Rounding down a share can leave a sliver owed; the collector takes whole units until it is met.
                foreach (KeyValuePair<ThingDef, int> e in stock)
                {
                    if (goodsValue >= owed) break;
                    float unit = TradeUtility.BaseMarketValue(e.Key);
                    int left = treasury.StoreCountOf(e.Key);
                    if (left <= 0 || unit <= 0f) continue;
                    int take = Math.Min(left, (int)Math.Ceiling((owed - goodsValue) / unit - 1e-4));
                    if (take <= 0) continue;
                    treasury.AddStore(e.Key, -take);
                    int at = goods.FindIndex(g => ReferenceEquals(g.Key, e.Key));
                    if (at >= 0) goods[at] = new KeyValuePair<ThingDef, int>(e.Key, goods[at].Value + take);
                    else goods.Add(new KeyValuePair<ThingDef, int>(e.Key, take));
                    goodsValue += unit * take;
                }
            }
            return new TributeHandOver(silver, (int)Math.Round(goodsValue, MidpointRounding.AwayFromZero), Describe(silver, goods));
        }

        private static string Describe(int silver, List<KeyValuePair<ThingDef, int>> goods)
        {
            var parts = new List<string>();
            if (silver > 0) parts.Add(silver.ToString(CultureInfo.InvariantCulture) + " silver");
            foreach (KeyValuePair<ThingDef, int> g in goods.OrderByDescending(g => TradeUtility.BaseMarketValue(g.Key) * g.Value).Take(3))
            {
                parts.Add(g.Value.ToString(CultureInfo.InvariantCulture) + " " + (g.Key.label ?? g.Key.defName));
            }
            int more = goods.Count - 3;
            var sb = new StringBuilder(string.Join(", ", parts));
            if (more > 0) sb.Append(" and ").Append(more.ToString(CultureInfo.InvariantCulture)).Append(more == 1 ? " other good" : " other goods");
            return sb.ToString();
        }
    }

    /// <summary>What one tribute handed over. Values only.</summary>
    public readonly struct TributeHandOver
    {
        internal TributeHandOver(int silver, int goodsValue, string description)
        {
            Silver = silver;
            GoodsValue = goodsValue;
            Description = description;
        }

        /// <summary>Silver coins handed over.</summary>
        public int Silver { get; }

        /// <summary>Market value of the goods handed over besides the silver.</summary>
        public int GoodsValue { get; }

        /// <summary>The total handed over, silver and goods at market value.</summary>
        public int Total => Silver + GoodsValue;

        /// <summary>"120 silver, 40 rice, 6 cloth and 2 other goods", or "" when nothing was handed over.</summary>
        public string Description { get; }
    }
}
