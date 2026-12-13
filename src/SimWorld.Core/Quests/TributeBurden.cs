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
        /// Hands <paramref name="value"/> over out of <paramref name="treasury"/>, made up as <see cref="Plan"/> makes
        /// it up. Nothing moves unless the whole of it can (all or nothing, <see cref="QuestPart_Tribute"/>): the
        /// same test <see cref="PayableValue"/> answers, so an offer that reads as payable is one this pays.
        /// </summary>
        public static TributeHandOver TryHandOver(Settlement? treasury, int value)
        {
            TributeHandOver plan = Plan(treasury, value);
            if (!plan.Covered || treasury == null) return default;
            ThingDef? silverDef = EconomyThingDefOf.Silver;
            if (plan.Silver > 0 && silverDef != null) treasury.AddStore(silverDef, -plan.Silver);
            foreach (KeyValuePair<ThingDef, int> g in plan.Goods) treasury.AddStore(g.Key, -g.Value);
            return plan;
        }

        /// <summary>
        /// What handing <paramref name="value"/> over out of <paramref name="treasury"/> would take, without taking
        /// it (backlog 130): the offer reads it to say what will go before the player answers, and
        /// <see cref="TryHandOver"/> takes exactly this.
        ///
        /// <para/><b>How a debt in silver is made up, as it was in practice.</b> Coin first. Then goods, chosen to
        /// come close to the sum rather than a little of everything: the dearest goods that fit under what is
        /// still owed, as many as fit, and the last sliver with the cheapest single thing that covers it. A
        /// collector owed six silver is handed a few lengths of cloth, not a thirty-silver knife, when the cloth is
        /// there; a captive's ransom goes in the town's valuables, which carry. Food the town needs goes last: a
        /// town hands over its grain only once its other goods are gone, except out of a granary holding more
        /// than a year (<see cref="HoldsYearOfFood"/>), whose surplus is the first thing it can spare. When the
        /// only thing left that covers the sum is worth far more than it, it goes, and
        /// <see cref="TributeHandOver.OverpaidForWantOfSmaller"/> says so, so the letter can.
        ///
        /// <para/>Deterministic: ties are broken by defName and no roll is drawn. Not covered (nothing to take)
        /// when the treasury could not hand the whole of it over.
        /// </summary>
        public static TributeHandOver Plan(Settlement? treasury, int value)
        {
            if (treasury == null || value <= 0) return default;
            if (PayableValue(treasury) < value) return new TributeHandOver(value);

            ThingDef? silverDef = EconomyThingDefOf.Silver;
            int silver = silverDef != null ? Math.Min(value, treasury.StoreCountOf(silverDef)) : 0;
            int owed = value - silver;
            bool glut = HoldsYearOfFood(treasury);
            var goods = new List<KeyValuePair<ThingDef, int>>();
            if (owed > 0)
            {
                List<Stock> stock = treasury.Stores
                    .Where(e => e.Value > 0 && !ReferenceEquals(e.Key, silverDef) && Payable(e.Key))
                    .Select(e => new Stock(e.Key, e.Value, UnitValue(e.Key, glut), !glut && e.Key.IsNutritionGivingIngestible ? 1 : 0))
                    .Where(s => s.Unit > 0f)
                    .OrderBy(s => s.Tier).ThenByDescending(s => s.Unit).ThenBy(s => s.Def.defName, StringComparer.Ordinal)
                    .ToList();
                Dictionary<ThingDef, int> greedy = Greedy(stock, owed);
                Dictionary<ThingDef, int>? single = SingleCover(stock, owed);
                Dictionary<ThingDef, int> chosen = single != null && Worth(single, stock) < Worth(greedy, stock) ? single : greedy;
                if (Worth(chosen, stock) + Epsilon < owed) return new TributeHandOver(value); // never short
                foreach (Stock s in stock)
                {
                    if (chosen.TryGetValue(s.Def, out int n) && n > 0) goods.Add(new KeyValuePair<ThingDef, int>(s.Def, n));
                }
            }
            float goodsValue = goods.Sum(g => UnitValue(g.Key, glut) * g.Value);
            return new TributeHandOver(silver, (int)Math.Round(goodsValue, MidpointRounding.AwayFromZero), Describe(silver, goods, glut),
                value, goods);
        }

        private readonly struct Stock
        {
            public Stock(ThingDef def, int count, float unit, int tier)
            {
                Def = def;
                Count = count;
                Unit = unit;
                Tier = tier;
            }

            public ThingDef Def { get; }
            public int Count { get; }
            public float Unit { get; }
            public int Tier { get; }
        }

        /// <summary>The dearest goods that fit under what is owed, as many as fit, food the town needs last; then
        /// the cheapest single unit that covers the sliver left; then any unit the sum no longer needs is put
        /// back.</summary>
        private static Dictionary<ThingDef, int> Greedy(List<Stock> stock, float owed)
        {
            var taken = new Dictionary<ThingDef, int>();
            float left = owed;
            foreach (Stock s in stock)
            {
                if (left <= Epsilon) break;
                int n = Math.Min(s.Count, (int)Math.Floor(left / s.Unit + Epsilon));
                if (n <= 0) continue;
                taken[s.Def] = n;
                left -= n * s.Unit;
            }
            if (left > Epsilon)
            {
                Stock? cover = null;
                foreach (Stock s in stock)
                {
                    int already = taken.TryGetValue(s.Def, out int t) ? t : 0;
                    if (already >= s.Count || s.Unit + Epsilon < left) continue;
                    if (cover == null || s.Unit < cover.Value.Unit) cover = s;
                }
                if (cover != null)
                {
                    taken[cover.Value.Def] = (taken.TryGetValue(cover.Value.Def, out int t) ? t : 0) + 1;
                    left -= cover.Value.Unit;
                }
            }
            // The last unit can make an earlier, cheaper one unneeded: put back what the sum still stands without.
            foreach (Stock s in stock.OrderBy(x => x.Unit).ThenBy(x => x.Def.defName, StringComparer.Ordinal))
            {
                while (taken.TryGetValue(s.Def, out int n) && n > 0 && -left >= s.Unit - Epsilon)
                {
                    if (n == 1) taken.Remove(s.Def);
                    else taken[s.Def] = n - 1;
                    left += s.Unit;
                }
            }
            return taken;
        }

        /// <summary>The cheapest single unit worth the whole of what is owed, when there is one: one axe for a debt
        /// a knife and a half would otherwise make up at twice the sum.</summary>
        private static Dictionary<ThingDef, int>? SingleCover(List<Stock> stock, float owed)
        {
            Stock? best = null;
            foreach (Stock s in stock)
            {
                if (s.Unit + Epsilon < owed) continue;
                if (best == null || s.Unit < best.Value.Unit) best = s;
            }
            return best == null ? null : new Dictionary<ThingDef, int> { [best.Value.Def] = 1 };
        }

        private static float Worth(Dictionary<ThingDef, int> taken, List<Stock> stock) =>
            stock.Sum(s => taken.TryGetValue(s.Def, out int n) ? n * s.Unit : 0f);

        private const float Epsilon = 1e-4f;

        /// <summary>How far over the sum a hand-over may run on whole units before the letter says so: a tenth of
        /// it, and at least one silver. This port's own line; tests pin a fivefold overpayment named and an exact
        /// one not.</summary>
        public static bool Overshoots(int asked, int handedOver) =>
            asked > 0 && handedOver - asked > Math.Max(1, asked / 10);

        /// <summary>
        /// What an offer that asks <paramref name="value"/> would take out of <paramref name="treasury"/> as it stands
        /// now, for the offer's own words: "as your stores stand now, that would be 120 silver and 3 bolts of cloth";
        /// with nothing smaller in store, "... 1 knife, worth 30 silver: nothing smaller is in store"; and when the
        /// stores could not cover it, "your stores hold only 140 silver's worth now, so as they stand nothing would
        /// be handed over". "" with no treasury.
        /// </summary>
        public static string PreviewText(Settlement? treasury, int value)
        {
            if (treasury == null || value <= 0) return "";
            TributeHandOver plan = Plan(treasury, value);
            if (!plan.Covered)
            {
                return "your stores hold only " + Num((int)PayableValue(treasury)) + " silver's worth now, so as they stand"
                    + " nothing would be handed over";
            }
            string text = "as your stores stand now, that would be " + plan.Description;
            if (plan.OverpaidForWantOfSmaller) text += ", worth " + Num(plan.Total) + " silver: nothing smaller is in store";
            return text;
        }

        /// <summary>A hand-over in a receipt's words: "60 silver" when it came to the sum, "1 knife (30 silver's worth,
        /// against the 6 asked: nothing smaller was in store)" when it ran well over (<see cref="Overshoots"/>).</summary>
        public static string ReceiptText(string description, int asked, int handedOver)
        {
            if (Overshoots(asked, handedOver))
            {
                return description + " (" + Num(handedOver) + " silver's worth, against the " + Num(asked)
                    + " asked: nothing smaller was in store)";
            }
            return description;
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        private static string Describe(int silver, List<KeyValuePair<ThingDef, int>> goods, bool glut)
        {
            var parts = new List<string>();
            if (silver > 0) parts.Add(silver.ToString(CultureInfo.InvariantCulture) + " silver");
            List<KeyValuePair<ThingDef, int>> byValue = goods
                .OrderByDescending(g => UnitValue(g.Key, glut) * g.Value)
                .ThenBy(g => g.Key.defName, StringComparer.Ordinal)
                .ToList();
            int shown = byValue.Count <= MaxNamed ? byValue.Count : MaxNamed - 1;
            for (int i = 0; i < shown; i++)
            {
                parts.Add(byValue[i].Value.ToString(CultureInfo.InvariantCulture) + " " + (byValue[i].Key.label ?? byValue[i].Key.defName));
            }
            int more = byValue.Count - shown;
            if (more > 0) parts.Add(more.ToString(CultureInfo.InvariantCulture) + (more == 1 ? " other good" : " other goods"));
            if (parts.Count <= 1) return parts.Count == 0 ? "" : parts[0];
            return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        /// <summary>How many kinds a hand-over names before it counts the rest as "other goods".</summary>
        private const int MaxNamed = 4;
    }

    /// <summary>What one tribute handed over, or would hand over (<see cref="TributeBurden.Plan"/>). Values only.</summary>
    public readonly struct TributeHandOver
    {
        internal TributeHandOver(int silver, int goodsValue, string description)
            : this(silver, goodsValue, description, silver + goodsValue, null)
        {
        }

        /// <summary>A plan the stores could not cover: nothing would move.</summary>
        internal TributeHandOver(int asked)
        {
            Silver = 0;
            GoodsValue = 0;
            description = "";
            Asked = asked;
            Covered = false;
            goods = null;
        }

        internal TributeHandOver(int silver, int goodsValue, string description, int asked, List<KeyValuePair<ThingDef, int>>? goods)
        {
            Silver = silver;
            GoodsValue = goodsValue;
            this.description = description;
            Asked = asked;
            Covered = silver + goodsValue > 0;
            this.goods = goods;
        }

        private readonly List<KeyValuePair<ThingDef, int>>? goods;

        /// <summary>Silver coins handed over.</summary>
        public int Silver { get; }

        /// <summary>Market value of the goods handed over besides the silver.</summary>
        public int GoodsValue { get; }

        /// <summary>The total handed over, silver and goods at market value.</summary>
        public int Total => Silver + GoodsValue;

        /// <summary>What was asked, in silver's worth.</summary>
        public int Asked { get; }

        /// <summary>Whether the stores cover the whole of it (all or nothing).</summary>
        public bool Covered { get; }

        /// <summary>Each good and how many, besides the silver.</summary>
        public IReadOnlyList<KeyValuePair<ThingDef, int>> Goods =>
            goods ?? (IReadOnlyList<KeyValuePair<ThingDef, int>>)Array.Empty<KeyValuePair<ThingDef, int>>();

        /// <summary>Whether whole units ran well over the sum because nothing smaller was in store
        /// (<see cref="TributeBurden.Overshoots"/>).</summary>
        public bool OverpaidForWantOfSmaller => Covered && TributeBurden.Overshoots(Asked, Total);

        private readonly string? description;

        /// <summary>"120 silver, 40 rice, 6 cloth and 2 other goods", or "" when nothing was handed over.</summary>
        public string Description => description ?? "";
    }
}
