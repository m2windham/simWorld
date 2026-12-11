using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Sim;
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

        /// <summary>
        /// How much each paid demand raises the next one from the same demander: about two fifths (backlog C1, the
        /// Danegeld rule). Æthelred's payments ran 10,000, 16,000, 24,000, 36,000 and 48,000 pounds between 991 and
        /// 1012: every payment bought a respite and taught the Danes the next could be larger. This port's reading of
        /// that run, not a sourced number; tests pin that the next demand rises after a payment, not this literal.
        /// </summary>
        public const float EscalationPerPayment = 1.4f;

        /// <summary>What a good counts for in a tribute while the treasury holds more than a year of food: half its
        /// market value. A granary full past next harvest is worth less to the man who must carry it off than its
        /// price at market, and a tribute paid wholly out of a glut cost the town nothing it would have missed
        /// (the Dec 11 logs: "771 silver's worth (200 silver, 2038 rice…)", all surplus). Counting it at half means a
        /// demand met in grain takes twice the sacks. This port's own figure; tests pin that a glut counts for less.</summary>
        public const float SurplusFoodValueFactor = 0.5f;

        /// <summary>How many times <see cref="EscalationPerPayment"/> applies after <paramref name="paidBefore"/>
        /// payments to the same demander: 1, 1.4, 1.96, 2.74...</summary>
        public static float Escalation(int paidBefore) =>
            (float)Math.Pow(EscalationPerPayment, Math.Max(0, paidBefore));

        /// <summary>The demand after <paramref name="paidBefore"/> earlier payments to the same demander: the
        /// ordinary demand raised by <see cref="Escalation"/>, never more than the whole of what the treasury could
        /// hand over.</summary>
        public static float Demand(float points, float factor, float payable, int paidBefore) =>
            Math.Min(Math.Max(0f, payable), Demand(points, factor, payable) * Escalation(paidBefore));

        /// <summary>Market value of what <paramref name="treasury"/> could hand over now: its silver and every
        /// stored good worth carrying off, food at <see cref="SurplusFoodValueFactor"/> while the stores hold more
        /// than a year of it. 0 with no treasury.</summary>
        public static float PayableValue(Settlement? treasury)
        {
            if (treasury == null) return 0f;
            bool glut = HoldsYearOfFood(treasury);
            float total = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in treasury.Stores)
            {
                if (entry.Value <= 0 || !Payable(entry.Key)) continue;
                total += UnitValue(entry.Key, glut) * entry.Value;
            }
            return total;
        }

        /// <summary>What one unit of <paramref name="def"/> counts for in a tribute: its market value, halved for
        /// food while <paramref name="glut"/> (<see cref="HoldsYearOfFood"/>).</summary>
        public static float UnitValue(ThingDef def, bool glut)
        {
            float value = TradeUtility.BaseMarketValue(def);
            return glut && def.IsNutritionGivingIngestible ? value * SurplusFoodValueFactor : value;
        }

        /// <summary>Whether <paramref name="treasury"/>'s stores hold more food than its people eat in a year
        /// (<see cref="GenDate.DaysPerYear"/> days at <see cref="SettlementSubsistence.BurnPerDay"/>). False for a
        /// town that eats nothing (no one to feed), so a glut is never read off an empty roll.</summary>
        public static bool HoldsYearOfFood(Settlement treasury)
        {
            if (treasury == null) return false;
            float burn = SettlementSubsistence.BurnPerDay(treasury);
            if (burn <= 0f) return false;
            float held = 0f;
            foreach (KeyValuePair<ThingDef, int> entry in treasury.Stores)
            {
                if (entry.Value <= 0 || !entry.Key.IsNutritionGivingIngestible) continue;
                held += entry.Key.ingestible!.nutrition * entry.Value;
            }
            return held > burn * GenDate.DaysPerYear;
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
            bool glut = HoldsYearOfFood(treasury);
            var goods = new List<KeyValuePair<ThingDef, int>>();
            float goodsValue = 0f;
            if (owed > 0)
            {
                List<KeyValuePair<ThingDef, int>> stock = treasury.Stores
                    .Where(e => e.Value > 0 && !ReferenceEquals(e.Key, silverDef) && Payable(e.Key))
                    .OrderBy(e => e.Key.defName, StringComparer.Ordinal)
                    .ToList();
                float stockValue = stock.Sum(e => UnitValue(e.Key, glut) * e.Value);
                float share = stockValue > 0f ? Math.Min(1f, owed / stockValue) : 0f;
                foreach (KeyValuePair<ThingDef, int> e in stock)
                {
                    if (goodsValue >= owed) break;
                    int take = Math.Min(e.Value, (int)Math.Ceiling(e.Value * share - 1e-4));
                    if (take <= 0) continue;
                    treasury.AddStore(e.Key, -take);
                    goods.Add(new KeyValuePair<ThingDef, int>(e.Key, take));
                    goodsValue += UnitValue(e.Key, glut) * take;
                }
                // Rounding down a share can leave a sliver owed; the collector takes whole units until it is met.
                foreach (KeyValuePair<ThingDef, int> e in stock)
                {
                    if (goodsValue >= owed) break;
                    float unit = UnitValue(e.Key, glut);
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
            return new TributeHandOver(silver, (int)Math.Round(goodsValue, MidpointRounding.AwayFromZero), Describe(silver, goods, glut));
        }

        private static string Describe(int silver, List<KeyValuePair<ThingDef, int>> goods, bool glut)
        {
            var parts = new List<string>();
            if (silver > 0) parts.Add(silver.ToString(CultureInfo.InvariantCulture) + " silver");
            foreach (KeyValuePair<ThingDef, int> g in goods.OrderByDescending(g => UnitValue(g.Key, glut) * g.Value).Take(3))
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
