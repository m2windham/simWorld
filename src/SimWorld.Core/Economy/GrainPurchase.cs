using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.AI;
using SimWorld.Caravans;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>The numbers <see cref="GrainPurchase"/> runs on. None is RimWorld's (it has no towns buying from
    /// towns); each is pinned by behaviour in <c>GrainPurchaseTests</c>, not by its value.</summary>
    public static class GrainPurchaseTuning
    {
        /// <summary>Days of food under which a town short of food sends to its neighbours: the forecast's own
        /// "stores nearly empty" line (<see cref="FoodForecastTuning.CriticalDays"/>). Set there and not higher so
        /// that ordinary play, where a store dips and the next hunt fills it, never sees a cart: this is a famine
        /// answer, not a market.</summary>
        public const float OrderBelowDays = FoodForecastTuning.CriticalDays;

        /// <summary>Days of the town's eating an order asks for when no harvest is in sight: a season (a quadrum), to
        /// the next purchase. With a crop standing the order is sized to the harvest instead
        /// (<see cref="GrainPurchase.DaysWanted"/>). What the town can pay for and what its neighbours can spare
        /// often cut it short of either.</summary>
        public const float LoadDays = GenDate.DaysPerQuadrum;

        /// <summary>The most days of eating one order asks for, however far off the harvest: a year, the longest a
        /// council's corn purchase was ever meant to bridge (harvest to harvest).</summary>
        public const float MaxOrderDays = GenDate.DaysPerYear;

        /// <summary>
        /// The dearth price: how much over grain's ordinary market price (its market value) it costs when it is
        /// bought because a town is starving. Not sourced as one figure. English wheat in the dearth years of the
        /// 1590s and 1630s ran at about half again to twice its ordinary price, and a council buying in a hurry
        /// paid the top of the market; this sits inside that band. It is the seller's whole margin: a council
        /// bought wholesale at the neighbour's market, so the passing trader's retail markup
        /// (<see cref="TradeUtility.BuyPriceFactor"/>) is not stacked on it, and the carriage is the route's own
        /// premium (<see cref="GrainPurchase.UnitPrice"/>). The tests pin that a dearth purchase costs more than
        /// grain's ordinary market price over the same road, and less than a trader's markup with the dearth on top.
        /// </summary>
        public const float DearthPriceFactor = 1.5f;

        /// <summary>Share of what a neighbour's land grows beyond its own eating that it will sell in a dearth. The
        /// rest it keeps against its own bad year, as every town's own dearth orders told it to. Judgement, not
        /// sourced.</summary>
        public const float SurplusShare = 0.5f;

        /// <summary>Days of a neighbour's surplus one window holds: a season. A neighbour sells at most its
        /// <see cref="SurplusShare"/> of that many days' surplus to all buyers together until the window has
        /// passed since each sale.</summary>
        public const float SellingWindowDays = GenDate.DaysPerQuadrum;

        /// <summary>
        /// The least a load is worth sending for, in days of the buying town's eating: half a day, a sack or two a
        /// household. A council in dearth bought what it could afford, and the carriage is already in the price of
        /// every unit (the route premium), so this is not a minimum order; it only keeps a town from sending carts,
        /// and a letter, for the last few coins in its chest. Judgement, not sourced. It was a whole day, which
        /// shut out the very towns this is for: at the dearth price a town of 58 with 702 silver (Dec 12 soak, seed
        /// 99) and one of 39 with 332 (Dec 14, seed 99) could each buy most of a day and bought nothing.
        /// </summary>
        public const float MinLoadDays = 0.5f;

        /// <summary>The shortest a purchase takes, buying to bread: a day, for word to go next door and the carts
        /// to be loaded, even from a town on the same tile.</summary>
        public const int MinTravelTicks = GenDate.TicksPerDay;
    }

    /// <summary>
    /// <b>A town in dearth buys grain from its neighbours</b> (backlog 122). Once a day, a town of the player's
    /// whose stores are nearly empty and still short (<see cref="FoodForecast.Reading.Short"/> under
    /// <see cref="GrainPurchaseTuning.OrderBelowDays"/>) and which has silver or goods to pay with sends to the settlements at peace with
    /// it that have grain to spare, cheapest road first, for enough to see it to the next harvest
    /// (<see cref="DaysWanted"/>), pays at a dearth price, and the grain comes in when each seller's carts have made
    /// the round trip (<see cref="GrainShipment"/>). One order on the road at a time; when it is all in and the town
    /// is still short, it sends again.
    ///
    /// <para/><b>Why it bought so little (follow-up, Dec 14).</b> Three things cut an order short, the first of them
    /// to nothing. (1) A neighbour's surplus was reckoned from its named citizens only, and every settlement the
    /// world is generated with is a statistical population with no roster (seeds 42, 99, 101 at founding: 80 to 385
    /// people each, none named), so no neighbour ever had grain to sell; it now counts everyone who farms its land
    /// (<see cref="FarmersEatPerDay"/>). (2) Only the cheapest neighbour was asked, so a small one capped the load;
    /// an order now goes on to the next. (3) An order asked for a flat season whatever the harvest; it now asks
    /// to the harvest. What still bounds it is the honest part: what the town can pay, and what the neighbours'
    /// land grows over their own eating.
    ///
    /// <para/><b>Why a poor town still bought nothing (second follow-up, Dec 14).</b> A town of 58 with 702 silver
    /// (seed 99, Dec 12) and one of 39 with 332 and under 500 in all (seed 99 builder, Dec 14, at no food from day
    /// 150) bought nothing. (1) The price counted the seller's margin twice: a passing trader's retail markup
    /// (x1.4) with the dearth premium (x1.5) on top, about 17 to 21 silver a person a day; a council bought at the
    /// neighbour's market at the dearth price and paid the carriage, now about 12 to 15 (<see cref="UnitPrice"/>).
    /// (2) A town short of coin paid in nothing else; councils sold or pledged plate and goods, and a neighbour took
    /// goods in kind, so the town's stored goods now pay where its silver runs out, at what the seller gives for
    /// them (<see cref="GoodsInKind"/>). (3) An order under a whole day of the town's eating was not sent, though a
    /// council bought what it could afford; the floor is now half a day, there only so the last coins in a chest
    /// do not send carts (<see cref="GrainPurchaseTuning.MinLoadDays"/>). With all three, those two towns buy most
    /// of a day: a near-miss bridged, not a famine ended. A town's silver is still the hard limit, as it was.
    ///
    /// <para/><b>Why.</b> In the Dec 12 soak a militarist town on seed 99 sat at no food from about day 250 with
    /// 702 silver in its chest, and a trader town at day 360 with 3,000: nothing in the game let a town spend
    /// coin on bread except a caravan the storyteller happened to send, and none came. A real town did not wait
    /// for a merchant to wander by.
    ///
    /// <para/><b>Real-life analogue.</b> Medieval and early-modern town councils bought corn in dearth years:
    /// London's aldermen and the Bridge House bought abroad in the 1520s and 1590s, and the Book of Orders of
    /// 1586, reissued in 1594 and 1630, had justices survey the neighbours' barns and send the surplus to market.
    /// Rome's annona did the same at a city's scale. The grain came from places that had it to spare, at the
    /// dearth price, after a journey, and a district in dearth itself had none to sell. Each of those is in the
    /// rule: <see cref="GrainPurchaseTuning.DearthPriceFactor"/>, the route's own price premium and travel time,
    /// and <see cref="SurplusForSale"/>, which a drought cuts on the seller's land too.
    ///
    /// <para/><b>Why automatic, and not a lever.</b> The council's corn purchase was the town's own act, done
    /// because the town was hungry and had the means, not because a king told it to; this game's towns already
    /// hunt, sow and send for ore (<see cref="MetalImport"/>) on their own. What is the player's stays the
    /// player's: making peace opens a seller (a town at war, or hostile, sells nothing), and the silver spent on
    /// grain is silver (and goods) not spent on anything else. The forecast letter says which of those stands in the way.
    ///
    /// <para/><b>Nothing from nothing.</b> Every unit delivered is grain a neighbour held above its own reserve
    /// (debited from its ledger at the sale) or grew above its own eating (<see cref="SurplusForSale"/>, read off
    /// the same land model that feeds it, <see cref="SettlementSubsistence.NutritionPerDay"/>), and every unit is
    /// paid for in silver, or goods in kind, that move out of the buyer's ledger into the seller's.
    ///
    /// <para/><b>No roll.</b> The seller is the cheapest road, ties to the lower tile; the load is arithmetic.
    /// </summary>
    public static class GrainPurchase
    {
        /// <summary>Daily, on the forecast's pass: brings in every load whose carts have arrived and drops every
        /// delivered shipment whose seller's window has passed (or whose buyer is gone). Returns the loads
        /// delivered.</summary>
        public static int DeliverAndPrune()
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return 0;
            int now = Find.TickManager.TicksGame;
            List<WorldObject> objects = world.worldObjects;
            int delivered = 0;
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (!(objects[i] is GrainShipment s)) continue;
                Settlement? buyer = SettlementAt(world, s.BuyerTile);
                if (!s.Delivered && buyer != null && now >= s.ArrivalTick)
                {
                    if (s.DeliverTo(buyer))
                    {
                        delivered++;
                        SendArrivalLetter(buyer, s);
                    }
                }
                bool windowPast = now - s.OrderTick >= GrainPurchaseTuning.SellingWindowDays * GenDate.TicksPerDay;
                if (buyer == null || (s.Delivered && windowPast)) objects.RemoveAt(i);
            }
            return delivered;
        }

        /// <summary>
        /// One day for one town, after its forecast <paramref name="reading"/>: sends for grain when the town is in
        /// dearth, has silver or goods to pay with and nothing on the road, to as many neighbours as it takes, cheapest first, to see it
        /// to the harvest (<see cref="DaysWanted"/>). Returns the cheapest seller's load, or null when none was sent.
        /// </summary>
        public static GrainShipment? TryOrder(Settlement buyer, Map.Map map, FoodForecast.Reading reading)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (!Wants(reading)) return null;
            if (OnTheRoad(buyer.tile) != null) return null;
            if (!MetalImport.CanTrade()) return null;
            if (Means(buyer) <= 0f) return null;
            SimWorld.World.World? world = Find.World;
            if (world == null) return null;

            // The cheapest road first, then the next, until the order is filled or the silver is gone: a council in
            // dearth sent to every market that would sell, not only the nearest.
            List<(Settlement seller, GrainShipment load)> sent = Order(buyer, SellersByPrice(world, buyer),
                reading.BurnPerDay * DaysWanted(reading), reading.BurnPerDay * GrainPurchaseTuning.MinLoadDays);
            if (sent.Count == 0) return null;
            SendOrderLetter(buyer, sent, reading.BurnPerDay);
            return sent[0].load;
        }

        /// <summary>
        /// Days of the town's eating an order asks for, given today's <paramref name="reading"/>: enough to see the
        /// town to its next harvest with the larder it wants in hand (<see cref="TownIntake.WelcomeDays"/>), less what
        /// it holds, as a council bought to bridge the gap to the harvest; a season
        /// (<see cref="GrainPurchaseTuning.LoadDays"/>) when no harvest is in sight; never more than
        /// <see cref="GrainPurchaseTuning.MaxOrderDays"/> nor less than <see cref="GrainPurchaseTuning.MinLoadDays"/>.
        /// </summary>
        public static float DaysWanted(FoodForecast.Reading reading)
        {
            float held = float.IsInfinity(reading.DaysOfFood) ? 0f : reading.DaysOfFood;
            float days = float.IsInfinity(reading.DaysToHarvest) || float.IsNaN(reading.DaysToHarvest)
                ? GrainPurchaseTuning.LoadDays
                : Math.Max(0f, reading.DaysToHarvest) + TownIntake.WelcomeDays - held;
            return Math.Clamp(days, GrainPurchaseTuning.MinLoadDays, GrainPurchaseTuning.MaxOrderDays);
        }

        /// <summary>Whether a reading is dearth enough to send for grain: short, and nearly empty.</summary>
        public static bool Wants(FoodForecast.Reading reading) =>
            reading.BurnPerDay > 0f && reading.Short && reading.DaysOfFood < GrainPurchaseTuning.OrderBelowDays;

        /// <summary>The load bound for <paramref name="buyerTile"/> that has not come in yet, or null.</summary>
        public static GrainShipment? OnTheRoad(int buyerTile)
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return null;
            IReadOnlyList<WorldObject> objects = world.worldObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is GrainShipment s && s.BuyerTile == buyerTile && !s.Delivered) return s;
            }
            return null;
        }

        /// <summary>Every load bound for <paramref name="buyerTile"/> that has not come in yet, in the order sent.</summary>
        public static List<GrainShipment> AllOnTheRoad(int buyerTile)
        {
            var found = new List<GrainShipment>();
            SimWorld.World.World? world = Find.World;
            if (world == null) return found;
            IReadOnlyList<WorldObject> objects = world.worldObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is GrainShipment s && s.BuyerTile == buyerTile && !s.Delivered) found.Add(s);
            }
            return found;
        }

        /// <summary>
        /// Nutrition <paramref name="seller"/> can sell right now: what it holds above its own reserve
        /// (<see cref="MetalImport.SpareNutrition"/>, the figure it already sells food by for ore), plus
        /// <see cref="GrainPurchaseTuning.SurplusShare"/> of what its land grows beyond its own eating over a
        /// <see cref="GrainPurchaseTuning.SellingWindowDays"/> window, less what it has already sold from that
        /// surplus in the window. A drought (<c>AggregateGrowthFactor</c>) cuts its land as it cuts everybody's.
        /// </summary>
        public static float SpareForSale(Settlement seller)
        {
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            float stores = Math.Max(0f, MetalImport.SpareNutrition(seller, seller.InteriorMap));
            return SettlementSubsistence.SubsistenceFoodDef() != null ? stores + SurplusLeft(seller) : stores;
        }

        /// <summary>What <paramref name="seller"/>'s land grows in a selling window beyond its own eating, at the
        /// share it will sell: 0 on land that only just feeds its people, and for a town whose people all eat off a
        /// map (their fields are on the map, and their surplus is already in its stores).</summary>
        public static float SurplusForSale(Settlement seller)
        {
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            float condition = Find.World?.gameConditionManager.AggregateGrowthFactor() ?? 1f;
            float eaters = FarmersEatPerDay(seller);
            if (eaters <= 0f) return 0f;
            float perDay = eaters * SettlementSubsistenceTuning.YieldRatio * SettlementSubsistence.LandYieldFactor(seller) * condition - eaters;
            if (perDay <= 0f) return 0f;
            return perDay * GrainPurchaseTuning.SurplusShare * GrainPurchaseTuning.SellingWindowDays;
        }

        /// <summary>
        /// What the people who farm <paramref name="seller"/>'s land off any map eat in a day: its citizens off the map
        /// (<see cref="SettlementSubsistence.BurnPerDay"/>) and its statistical population, each at an adult's day.
        /// The statistical people were missing, and every settlement the world is generated with is nothing but
        /// statistical people (seeds 42, 99 and 101: 80 to 385 each, none with a roster), so no neighbour ever had
        /// grain to sell and a starving town's silver bought nothing. They farm the same land at the same yield as
        /// a citizen off the map does; they are only counted rather than named.
        /// </summary>
        public static float FarmersEatPerDay(Settlement seller)
        {
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            return SettlementSubsistence.BurnPerDay(seller)
                + Math.Max(0, seller.StatisticalPopulation) * HuntingTuning.NutritionPerEaterPerDay;
        }

        private static float SurplusLeft(Settlement seller)
        {
            float sold = 0f;
            SimWorld.World.World? world = Find.World;
            if (world != null)
            {
                IReadOnlyList<WorldObject> objects = world.worldObjects;
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i] is GrainShipment s && s.SupplierTile == seller.tile) sold += s.FromSurplus;
                }
            }
            return Math.Max(0f, SurplusForSale(seller) - sold);
        }

        /// <summary>
        /// The settlement with grain to spare that is not hostile to <paramref name="buyer"/> (at war, or in the
        /// hostile goodwill band: <see cref="TradeTrust.TierBetween"/>) and has a route to it, at the lowest price
        /// per unit (route premium times trust price); ties to the lower tile. Null when nobody can sell.
        /// </summary>
        public static Settlement? CheapestSeller(SimWorld.World.World world, Settlement buyer, out TradeRouteAccess route, out float priceFactor)
        {
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> all = SellersByPrice(world, buyer);
            route = all.Count > 0 ? all[0].route : TradeRouteAccess.None;
            priceFactor = all.Count > 0 ? all[0].priceFactor : 0f;
            return all.Count > 0 ? all[0].seller : null;
        }

        /// <summary>Every settlement that can sell <paramref name="buyer"/> grain (not hostile, a route, grain to
        /// spare), cheapest per unit first; ties to the lower tile.</summary>
        public static List<(Settlement seller, TradeRouteAccess route, float priceFactor)> SellersByPrice(SimWorld.World.World world, Settlement buyer)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            var found = new List<(Settlement seller, TradeRouteAccess route, float priceFactor)>();
            foreach (Settlement candidate in world.Settlements)
            {
                if (ReferenceEquals(candidate, buyer)) continue;
                TradeTrustTier tier = TradeTrust.TierBetween(buyer.faction, candidate.faction);
                if (tier == TradeTrustTier.Hostile) continue;
                if (SpareForSale(candidate) <= 0f) continue;
                TradeRouteAccess access = TradeRouteUtility.Evaluate(world.grid, buyer.tile, candidate.tile);
                if (!access.HasRoute) continue;
                found.Add((candidate, access, access.PriceMultiplier * TradeTrust.BuyPriceFactor(tier)));
            }
            found.Sort((a, b) => a.priceFactor != b.priceFactor ? a.priceFactor.CompareTo(b.priceFactor) : a.seller.tile.CompareTo(b.seller.tile));
            return found;
        }

        /// <summary>
        /// Silver one unit of <paramref name="food"/> costs a starving town over a road and a trust tier whose price
        /// factors multiply to <paramref name="priceFactor"/>: grain's ordinary market price, the dearth premium,
        /// the carriage (the route premium inside <paramref name="priceFactor"/>), and what the era's paths do to the
        /// cost of a haul (<see cref="God.EraPaths.ImportCostFactor"/>).
        ///
        /// <para/><b>Why not the trader's buy price (Dec 14).</b> It was <see cref="TradeUtility.GetPricePlayerBuy"/>
        /// times the dearth premium: RimWorld's markup for a colony buying retail from a passing merchant (x1.4), with
        /// the dearth (x1.5) on top. A council buying wholesale at a neighbour's market paid that market's dearth
        /// price and the carriage, not a merchant's margin as well, so the seller's margin was counted twice. A
        /// person's day of grain at the dearth price came to about 17 to 21 silver; it is now about 12 to 15
        /// (rice: 5 silver a unit of nutrition at market value, 1.6 a person a day, so 8 at the ordinary price,
        /// before the road). Against what a day's work makes in this game (a felled tree is some 27 logs, about 32
        /// silver, and a woodcutter fells several a day), that stands about where it stood in history: a labourer's
        /// day's wage bought a week of bread corn in an ordinary year and three or four days in a dearth.
        /// </summary>
        public static float UnitPrice(ThingDef food, float priceFactor) =>
            TradeUtility.BaseMarketValue(food) * priceFactor
            * GrainPurchaseTuning.DearthPriceFactor * (Find.God?.EraPaths.ImportCostFactor ?? 1f);

        /// <summary>Ticks from paying to the grain coming in: the carts' round trip over the route, at a caravan's
        /// own pace (<see cref="CaravanTicksPerMoveUtility.DefaultTicksPerMove"/> per unit of movement cost), and
        /// never under <see cref="GrainPurchaseTuning.MinTravelTicks"/>.</summary>
        public static int TravelTicks(TradeRouteAccess route) =>
            Math.Max(GrainPurchaseTuning.MinTravelTicks, (int)Math.Round(2f * route.RouteCost * CaravanTicksPerMoveUtility.DefaultTicksPerMove));

        /// <summary>
        /// Buys a load for <paramref name="buyer"/> from <paramref name="seller"/>: as much of a
        /// <see cref="GrainPurchaseTuning.LoadDays"/> load as the seller can spare and the buyer's silver and goods
        /// pay for, out of the seller's own stored food first and then its land's surplus. Pays at once; the load
        /// comes in <see cref="TravelTicks"/> later. Null when what the buyer can pay buys less than
        /// <see cref="GrainPurchaseTuning.MinLoadDays"/> of food.
        /// </summary>
        public static GrainShipment? Buy(Settlement buyer, Settlement seller, TradeRouteAccess route, float priceFactor, float burnPerDay)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            if (burnPerDay <= 0f) return null;
            List<(Settlement seller, GrainShipment load)> sent = Order(buyer,
                new List<(Settlement, TradeRouteAccess, float)> { (seller, route, priceFactor) },
                burnPerDay * GrainPurchaseTuning.LoadDays, burnPerDay * GrainPurchaseTuning.MinLoadDays);
            if (sent.Count == 0) return null;
            SendOrderLetter(buyer, sent, burnPerDay);
            return sent[0].load;
        }

        /// <summary>One seller's part of an order, planned and not yet paid: what it sells, out of its barns and then
        /// its land's surplus, up to <paramref name="wanted"/> nutrition and as far as <paramref name="purse"/> goes,
        /// and what the buyer will hand over for it.</summary>
        private sealed class Load
        {
            public readonly List<(ThingDef def, int count, bool fromStores)> Items = new List<(ThingDef, int, bool)>();
            public float Cost;
            public float Nutrition;
            public float FromSurplus;
            public Payment Payment = Payment.Nothing;
        }

        /// <summary>What the buyer hands one seller: silver, and goods in kind when the silver runs out.</summary>
        private sealed class Payment
        {
            public static readonly Payment Nothing = new Payment();

            public int Silver;
            public readonly List<(ThingDef def, int count)> Goods = new List<(ThingDef, int)>();
            public float GoodsValue;
        }

        /// <summary>
        /// What a town in dearth can pay with, as it stands before anything moves: its silver, then its goods in kind
        /// (<see cref="GoodsInKind"/>) at what the seller gives for them. Planning pays out of this copy, so the plan
        /// and the payment are the same arithmetic.
        /// </summary>
        private sealed class Purse
        {
            private int silver;
            private readonly List<(ThingDef def, int count, float price)> goods;

            private Purse(int silver, List<(ThingDef def, int count, float price)> goods)
            {
                this.silver = silver;
                this.goods = goods;
            }

            public static Purse Of(Settlement buyer) => new Purse(Math.Max(0, buyer.StoreCountOf(EconomyThingDefOf.Silver)), GoodsInKind(buyer));

            public int SilverLeft => silver;

            public float GoodsLeft
            {
                get
                {
                    float total = 0f;
                    foreach ((ThingDef _, int count, float price) in goods) total += count * price;
                    return total;
                }
            }

            public float Value => silver + GoodsLeft;

            /// <summary>
            /// Pays <paramref name="cost"/>: whole coins first, rounded up, as far as the silver goes; then goods for
            /// the rest, the dearest that fit under what is still owed first (plate and valuables before bulk), and the
            /// last sliver with the cheapest single thing that covers it, so the seller is never short and never handed
            /// a thing worth far more than the sliver when a smaller one would do. Never pays more than it holds.
            /// </summary>
            public Payment Pay(float cost)
            {
                var paid = new Payment();
                if (cost <= 0f) return paid;
                int coins = Math.Min(silver, (int)Math.Ceiling(cost - Epsilon));
                silver -= coins;
                paid.Silver = coins;
                float owed = cost - coins;
                if (owed <= Epsilon) return paid;

                for (int i = 0; i < goods.Count && owed > Epsilon; i++)
                {
                    (ThingDef def, int count, float price) = goods[i];
                    int n = Math.Min(count, (int)Math.Floor((owed + Epsilon) / price));
                    if (n <= 0) continue;
                    Take(paid, i, n);
                    owed -= n * price;
                }
                while (owed > Epsilon)
                {
                    int best = -1;
                    for (int i = 0; i < goods.Count; i++)
                    {
                        if (goods[i].count <= 0) continue;
                        bool covers = goods[i].price >= owed - Epsilon;
                        if (best < 0) { best = i; continue; }
                        bool bestCovers = goods[best].price >= owed - Epsilon;
                        if (covers && (!bestCovers || goods[i].price < goods[best].price)) best = i;
                        else if (!covers && !bestCovers && goods[i].price > goods[best].price) best = i;
                    }
                    if (best < 0) break;   // nothing left: the plan never asks for more than the purse holds
                    owed -= goods[best].price;
                    Take(paid, best, 1);
                }
                return paid;
            }

            private void Take(Payment paid, int index, int n)
            {
                (ThingDef def, int count, float price) = goods[index];
                goods[index] = (def, count - n, price);
                paid.GoodsValue += n * price;
                for (int j = 0; j < paid.Goods.Count; j++)
                {
                    if (!ReferenceEquals(paid.Goods[j].def, def)) continue;
                    paid.Goods[j] = (def, paid.Goods[j].count + n);
                    return;
                }
                paid.Goods.Add((def, n));
            }
        }

        private const float Epsilon = 0.0001f;

        /// <summary>
        /// The goods <paramref name="buyer"/> can hand a seller in kind when its silver runs short, out of its own
        /// stores (<see cref="Settlement.Stores"/>, where a town's goods rest once they are in its stockpiles, the
        /// same treasury a tribute or a raid takes from): every good with a market value but silver (paid as coin),
        /// food (what it is buying) and medicine (famine brings fever, and no council sold its physic for bread). Each
        /// at what the seller gives for it (<see cref="TradeUtility.GetPricePlayerSell"/>: under its value, as goods
        /// sold in a hurry fetched), the dearest unit first, ties by defName.
        /// </summary>
        public static List<(ThingDef def, int count, float price)> GoodsInKind(Settlement buyer)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            var goods = new List<(ThingDef def, int count, float price)>();
            foreach (KeyValuePair<ThingDef, int> entry in buyer.Stores)
            {
                if (entry.Value <= 0 || !TakenInKind(entry.Key)) continue;
                float price = TradeUtility.GetPricePlayerSell(entry.Key);
                if (price > 0f) goods.Add((entry.Key, entry.Value, price));
            }
            goods.Sort((a, b) => a.price != b.price ? b.price.CompareTo(a.price) : string.CompareOrdinal(a.def.defName, b.def.defName));
            return goods;
        }

        /// <summary>Whether a seller of grain takes <paramref name="def"/> in kind: see <see cref="GoodsInKind"/>.</summary>
        public static bool TakenInKind(ThingDef def)
        {
            if (def == null) return false;
            if (ReferenceEquals(def, EconomyThingDefOf.Silver)) return false;
            if (def.IsNutritionGivingIngestible || def.IsMedicine) return false;
            if (SimWorld.Things.CorpseDefGenerator.IsCorpseDef(def)) return false;
            return TradeUtility.BaseMarketValue(def) > 0f;
        }

        /// <summary>What <paramref name="buyer"/> could pay for grain with, in silver: its coin and what its goods
        /// would fetch in kind (<see cref="GoodsInKind"/>).</summary>
        public static float Means(Settlement buyer)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            return Purse.Of(buyer).Value;
        }

        private static Load PlanLoad(Settlement seller, float priceFactor, float wanted, float purse)
        {
            var load = new Load();
            if (wanted <= 0f || purse <= 0f) return load;

            // Out of the seller's barns first: grain already threshed and stored, above what it keeps back.
            float storeSpare = Math.Max(0f, MetalImport.SpareNutrition(seller, seller.InteriorMap));
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(seller))
            {
                if (wanted - load.Nutrition <= 0f || storeSpare <= 0f) break;
                float per = food.ingestible!.nutrition;
                float price = UnitPrice(food, priceFactor);
                if (per <= 0f || price <= 0f) continue;
                int units = Math.Min(count, (int)Math.Floor(Math.Min(wanted - load.Nutrition, storeSpare) / per));
                units = Math.Min(units, (int)Math.Floor((purse - load.Cost) / price));
                if (units <= 0) continue;
                load.Items.Add((food, units, true));
                load.Cost += units * price;
                load.Nutrition += units * per;
                storeSpare -= units * per;
            }

            // Then what its fields grow over its own eating this season.
            ThingDef? grain = SettlementSubsistence.SubsistenceFoodDef();
            if (grain?.ingestible != null && grain.ingestible.nutrition > 0f && wanted - load.Nutrition > 0f)
            {
                float per = grain.ingestible.nutrition;
                float price = UnitPrice(grain, priceFactor);
                float room = Math.Min(wanted - load.Nutrition, SurplusLeft(seller));
                int units = price > 0f ? Math.Min((int)Math.Floor(room / per), (int)Math.Floor((purse - load.Cost) / price)) : 0;
                if (units > 0)
                {
                    load.Items.Add((grain, units, false));
                    load.Cost += units * price;
                    load.Nutrition += units * per;
                    load.FromSurplus = units * per;
                }
            }
            return load;
        }

        /// <summary>Pays for a planned load, as planned, and puts it on the road.</summary>
        private static GrainShipment Commit(Settlement buyer, Settlement seller, TradeRouteAccess route, Load load)
        {
            int now = Find.TickManager.TicksGame;
            int silver = Math.Min(buyer.StoreCountOf(EconomyThingDefOf.Silver), load.Payment.Silver);
            buyer.AddStore(EconomyThingDefOf.Silver, -silver);
            seller.AddStore(EconomyThingDefOf.Silver, silver);

            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, buyer.tile, buyer.faction, seller,
                now, now + TravelTicks(route), silver, load.FromSurplus);
            foreach ((ThingDef def, int count) in load.Payment.Goods)
            {
                int n = Math.Min(buyer.StoreCountOf(def), count);
                if (n <= 0) continue;
                buyer.AddStore(def, -n);
                seller.AddStore(def, n);
                shipment.AddGoodsPaid(def, n, n * TradeUtility.GetPricePlayerSell(def));
            }
            foreach ((ThingDef def, int count, bool fromStores) in load.Items)
            {
                if (fromStores) seller.AddStore(def, -count);
                shipment.AddFood(def, count);
            }
            Find.World!.worldObjects.Add(shipment);
            return shipment;
        }

        /// <summary>
        /// An order across <paramref name="sellers"/>, cheapest first, planned and not paid: up to
        /// <paramref name="wanted"/> nutrition as far as the buyer's silver and then its goods go, a remainder under
        /// <paramref name="least"/> not sent for once some has been bought. Moves nothing.
        /// </summary>
        private static List<(Settlement seller, TradeRouteAccess route, Load load)> PlanOrder(Settlement buyer,
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers, float wanted, float least, out float got)
        {
            var planned = new List<(Settlement seller, TradeRouteAccess route, Load load)>();
            Purse purse = Purse.Of(buyer);
            got = 0f;
            foreach ((Settlement seller, TradeRouteAccess route, float priceFactor) in sellers)
            {
                float means = purse.Value;
                if (means <= 0f || wanted - got <= 0f) break;
                if (planned.Count > 0 && wanted - got < least) break;
                Load load = PlanLoad(seller, priceFactor, wanted - got, means);
                if (load.Nutrition <= 0f) continue;
                load.Payment = purse.Pay(load.Cost);
                planned.Add((seller, route, load));
                got += load.Nutrition;
            }
            return planned;
        }

        /// <summary>
        /// Plans an order (<see cref="PlanOrder"/>) and, when it comes to at least <paramref name="least"/>, pays for
        /// every part of it and puts it on the road. Planned in full before a coin moves, and nothing is bought when
        /// the whole order comes to less than <paramref name="least"/>.
        /// </summary>
        private static List<(Settlement seller, GrainShipment load)> Order(Settlement buyer,
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers, float wanted, float least)
        {
            List<(Settlement seller, TradeRouteAccess route, Load load)> planned = PlanOrder(buyer, sellers, wanted, least, out float got);
            var sent = new List<(Settlement seller, GrainShipment load)>();
            if (got <= 0f || got < least) return sent;
            foreach ((Settlement seller, TradeRouteAccess route, Load load) in planned) sent.Add((seller, Commit(buyer, seller, route, load)));
            return sent;
        }

        /// <summary>
        /// The forecast's lever line for grain, true to today: a load on the road, what it was paid with and when it
        /// is due; or why none can be sent (no pack animals to haul it, no neighbour at peace with grain to spare, or
        /// too little silver and goods to buy a load worth the carts). Null when there is nothing to say.
        /// </summary>
        public static string? LeverLine(Settlement buyer, float burnPerDay)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            List<GrainShipment> coming = AllOnTheRoad(buyer.tile);
            if (coming.Count > 0)
            {
                float nutrition = 0f;
                int next = int.MaxValue;
                int silverPaid = 0;
                var goodsPaid = new List<(ThingDef def, int count)>();
                var from = new List<string>();
                foreach (GrainShipment c in coming)
                {
                    nutrition += c.Nutrition;
                    next = Math.Min(next, c.ArrivalTick);
                    silverPaid += c.SilverPaid;
                    foreach ((ThingDef def, int count) in c.GoodsPaid) AddGood(goodsPaid, def, count);
                    if (!from.Contains(c.SupplierName)) from.Add(c.SupplierName);
                }
                string due = FoodForecast.AboutDays(Math.Max(0, next - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);
                string paid = PaidWith(silverPaid, goodsPaid);
                return "Grain bought from " + Names(from) + (paid.Length > 0 ? " for " + paid : "")
                    + " (" + FoodForecast.Days(burnPerDay > 0f ? nutrition / burnPerDay : 0f)
                    + " of food) comes in " + (coming.Count > 1 ? "from " + due + " on." : due + ".");
            }
            Purse purse = Purse.Of(buyer);
            if (purse.Value <= 0f) return null;
            string has = "The town has " + Holding(purse.SilverLeft, purse.GoodsLeft);
            if (!MetalImport.CanTrade()) return has + ", but no pack animals to bring grain from its neighbours.";
            SimWorld.World.World? world = Find.World;
            if (world == null) return null;
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers = SellersByPrice(world, buyer);
            if (sellers.Count == 0) return has + ", but no neighbour at peace with it and a road to it has grain to spare.";
            if (burnPerDay > 0f)
            {
                float least = burnPerDay * GrainPurchaseTuning.MinLoadDays;
                PlanOrder(buyer, sellers, least, least, out float got);
                if (got < least)
                {
                    return has + ", but at the dearth price that buys less than " + LeastWords()
                        + " of the town's eating from its neighbours, too little to send carts for.";
                }
            }
            return null;
        }

        /// <summary>The town's means in words: "332 silver", "332 silver and goods a neighbour would take for 95
        /// more", or "goods a neighbour would take for 95 silver".</summary>
        private static string Holding(int silver, float goodsValue)
        {
            int goods = (int)Math.Floor(goodsValue);
            if (goods <= 0) return Int(silver) + " silver";
            if (silver <= 0) return "goods a neighbour would take for " + Int(goods) + " silver";
            return Int(silver) + " silver and goods a neighbour would take for " + Int(goods) + " more";
        }

        private static string LeastWords() =>
            GrainPurchaseTuning.MinLoadDays == 0.5f ? "half a day" : FoodForecast.Days(GrainPurchaseTuning.MinLoadDays);

        private static void AddGood(List<(ThingDef def, int count)> goods, ThingDef def, int count)
        {
            for (int i = 0; i < goods.Count; i++)
            {
                if (!ReferenceEquals(goods[i].def, def)) continue;
                goods[i] = (def, goods[i].count + count);
                return;
            }
            goods.Add((def, count));
        }

        /// <summary>How many kinds of goods a line names before it counts the rest as "other goods".</summary>
        private const int MaxGoodsNamed = 4;

        /// <summary>What was handed over, in words: "332 silver", "332 silver, 40 cloth and 12 leather", "40 cloth and
        /// 3 other goods". The goods by count, most first, ties by defName.</summary>
        private static string PaidWith(int silver, List<(ThingDef def, int count)> goods)
        {
            var parts = new List<string>();
            if (silver > 0) parts.Add(Int(silver) + " silver");
            var sorted = new List<(ThingDef def, int count)>(goods);
            sorted.Sort((a, b) => a.count != b.count ? b.count.CompareTo(a.count) : string.CompareOrdinal(a.def.defName, b.def.defName));
            int shown = sorted.Count <= MaxGoodsNamed ? sorted.Count : MaxGoodsNamed - 1;
            for (int i = 0; i < shown; i++) parts.Add(Int(sorted[i].count) + " " + (sorted[i].def.label ?? sorted[i].def.defName));
            int more = sorted.Count - shown;
            if (more > 0) parts.Add(Int(more) + (more == 1 ? " other good" : " other goods"));
            return Names(parts);
        }

        // -----------------------------------------------------------------------------------------------
        // The letters.
        // -----------------------------------------------------------------------------------------------

        private static void SendOrderLetter(Settlement buyer, List<(Settlement seller, GrainShipment load)> sent, float burnPerDay)
        {
            float nutrition = 0f;
            int silver = 0;
            float goodsValue = 0f;
            var goods = new List<(ThingDef def, int count)>();
            int first = int.MaxValue, last = 0;
            var names = new List<string>();
            foreach ((Settlement seller, GrainShipment load) in sent)
            {
                nutrition += load.Nutrition;
                silver += load.SilverPaid;
                goodsValue += load.GoodsValue;
                foreach ((ThingDef def, int count) in load.GoodsPaid) AddGood(goods, def, count);
                first = Math.Min(first, load.ArrivalTick - load.OrderTick);
                last = Math.Max(last, load.ArrivalTick - load.OrderTick);
                names.Add(seller.name);
            }
            string days = FoodForecast.Days(nutrition / burnPerDay);
            string sellers = Names(names);
            string paid = PaidWith(silver, goods);
            string due = sent.Count == 1 || last - first < GenDate.TicksPerDay
                ? "The carts are due in " + FoodForecast.AboutDays(last / (float)GenDate.TicksPerDay)
                : "The first carts are due in " + FoodForecast.AboutDays(first / (float)GenDate.TicksPerDay)
                    + " and the last in " + FoodForecast.AboutDays(last / (float)GenDate.TicksPerDay);
            string inKind = goods.Count == 0 ? ""
                : (silver > 0 ? " Its silver did not cover it, so" : " It had no silver, so")
                    + " the sellers took goods in kind, at " + Int((int)Math.Round(goodsValue)) + " silver to them.";
            string text = buyer.name + " has sent to " + sellers + " for grain, and paid " + paid
                + " at the dearth price for " + days + " of food." + inKind + " " + due
                + ". Until they come, the town has only what it has.";
            Find.LetterStack?.ReceiveLetter("Grain bought: " + buyer.name, text, LetterDefOf.NeutralEvent);
            Find.Storyteller?.RecordChronicle("Dearth: " + buyer.name + " bought " + days + " of grain from " + sellers
                + " for " + paid + ".");
        }

        private static string Names(List<string> names) =>
            names.Count == 0 ? "" : names.Count == 1 ? names[0]
            : string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[names.Count - 1];

        private static void SendArrivalLetter(Settlement buyer, GrainShipment s)
        {
            float burn = HuntingInitiative.NutritionEatenPerDay(buyer, buyer.InteriorMap);
            string what = burn > 0f ? FoodForecast.Days(s.Nutrition / burn) + " of food" : "its load";
            Find.LetterStack?.ReceiveLetter("Grain arrives: " + buyer.name,
                "The carts from " + s.SupplierName + " have come in to " + buyer.name + " with " + what + ".",
                LetterDefOf.PositiveEvent);
        }

        private static Settlement? SettlementAt(SimWorld.World.World world, int tile)
        {
            foreach (Settlement s in world.Settlements)
            {
                if (s.tile == tile) return s;
            }
            return null;
        }

        private static string Int(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
