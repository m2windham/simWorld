using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.AI;
using SimWorld.Caravans;
using SimWorld.Crafting;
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

        /// <summary>The first era order in which a town buys grain at the market as a matter of course, not only in a
        /// dearth: the Industrial age (5). See <see cref="GrainPurchase.MarketAge"/>.</summary>
        public const int MarketEraOrder = 5;

        /// <summary>Days of eating a market order adds over the stock it keeps and what the carts' journey eats: one,
        /// so that a load lands at the stock and not just under it. Judgement, not sourced.</summary>
        public const float MarketMarginDays = 1f;

        /// <summary>The premium under which a letter calls the price the market's own: a tenth over grain's value.
        /// Judgement; pinned by the letter bands in <c>GrainMarketTests</c>.</summary>
        public const float OrdinaryPriceUpTo = 1.1f;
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
    /// <para/><b>What a seller takes in kind, and what a town keeps (third follow-up, Dec 14).</b> Paid in kind,
    /// the seed 99 builder town (42 people, Agrarian age, bronze learned) handed its neighbour a day's journey off 374
    /// coal and the 8 tin its bronze needed for a day of grain (day 171), and some five hundred stone blocks for less
    /// than a day (day 179). A seller in a famine takes what it can carry home and use or sell on, and a heavy, cheap
    /// good is worth little once it has been carted; a town sells what it can spare and keeps what its next step
    /// needs. Both are <see cref="PaymentInKind"/>'s: each seller values the goods over its own road, bulk goods at
    /// their price less the carting or not at all, and the goods the town keeps back go only in its last extremity.
    /// The letters say what a seller would not take, and what the town gave up that it had kept.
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
                        if (!s.Routine) SendArrivalLetter(buyer, s);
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
            bool dearth = Wants(reading);
            bool market = MarketAge();
            if (!dearth && !(market && reading.BurnPerDay > 0f)) return null;
            if (OnTheRoad(buyer.tile) != null) return null;
            if (!MetalImport.CanTrade()) return null;
            bool routineBuy = market && !dearth;
            if (Purse.Of(buyer, map, tradeOnly: routineBuy).Value(AtTheDoor, 0f) <= 0f) return null;
            SimWorld.World.World? world = Find.World;
            if (world == null) return null;

            // The cheapest road first, then the next, until the order is filled or the silver is gone: a council in
            // dearth sent to every market that would sell, not only the nearest.
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers = SellersByPrice(world, buyer);
            float least = reading.BurnPerDay * GrainPurchaseTuning.MinLoadDays;
            // A dearth is answered as it always was, in any age: to the harvest, at the dearth price, with its letter.
            if (!market || dearth)
            {
                List<(Settlement seller, GrainShipment load)> sent = Order(buyer, map, sellers,
                    reading.BurnPerDay * DaysWanted(reading), least, reading.BurnPerDay);
                return sent.Count == 0 ? null : sent[0].load;
            }

            // From the Industrial age the town buys at the market, to keep its stores toward the age's ask, at a price
            // that rises as the order takes more of what its neighbours can spare. A routine top-up pays in silver and
            // trade goods only (never what the town keeps back, nor its arms), writes no letter, and does not buy from
            // the town's own people's other settlements (their grain is already the people's); a dearth keeps every
            // answer it had, its last extremity and its letter included.
            sellers = sellers.FindAll(s => !ReferenceEquals(s.seller.faction, buyer.faction) || buyer.faction == null);
            if (sellers.Count == 0) return null;
            float travelDays = TravelTicks(sellers[0].route) / (float)GenDate.TicksPerDay;
            if (!WantsFromMarket(buyer, reading, travelDays)) return null;
            float wanted = reading.BurnPerDay * MarketDaysWanted(buyer, reading, travelDays);
            float premium = MarketPremium(wanted, SpareInReach(sellers));
            List<(Settlement seller, GrainShipment load)> bought = Order(buyer, map, sellers, wanted, least,
                reading.BurnPerDay, premium, routine: true);
            return bought.Count == 0 ? null : bought[0].load;
        }

        /// <summary>
        /// Whether the town buys its grain at the market as a matter of course: from the Industrial age
        /// (<see cref="GrainPurchaseTuning.MarketEraOrder"/>). Backlog 137: an Industrial town grew from 86 to 134 on seed
        /// 99 while its stores fell from 2,200 to nothing, held a whole age by "Food in store for 20 days", and then
        /// sold its armoury for 8 days of grain at the dearth price. Real industrial towns did not live off their own
        /// granaries: railways and steamships brought grain from wherever it was cheapest, and a town's growth answered
        /// its wages, not its barns (England fed a population that doubled in the nineteenth century largely on bought
        /// grain after 1846). Before then a town buys only in a dearth, as councils did.
        /// </summary>
        public static bool MarketAge()
        {
            EraDef? era = Find.ResearchManager?.CurrentEra;
            return era != null && era.order >= GrainPurchaseTuning.MarketEraOrder;
        }

        /// <summary>
        /// Days of food a market-fed town keeps in store: the most any age up to the current one has asked for before
        /// opening the next (<see cref="EraCondition_FoodStores"/>, 20 days from the Industrial age), and never less than
        /// the larder every town wants in hand (<see cref="TownIntake.WelcomeDays"/>). Read over every age so far, not
        /// the current one's alone: a later age that asks for nothing would otherwise drop the stock to four days, and
        /// with the carts a day or more out each top-up would land in a dearth.
        /// </summary>
        public static float MarketStockDays()
        {
            EraDef? era = Find.ResearchManager?.CurrentEra;
            float days = TownIntake.WelcomeDays;
            if (era == null) return days;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading)
            {
                if (e.order > era.order) continue;
                foreach (EraCondition c in e.conditions)
                {
                    if (c is EraCondition_FoodStores stores) days = Math.Max(days, stores.days);
                }
            }
            return days;
        }

        /// <summary>
        /// The food a town with a map keeps back from giving or selling away (as a toll, to a neighbour's plea, or to
        /// another buyer; <see cref="MetalImport.SpareOverStock"/>): in a market age, at least the stock it buys toward
        /// (<see cref="MarketStockDays"/>), so that grain bought at the market is not handed on and bought again.
        /// Ore is the exception and is paid over the usual reserve (<see cref="MetalImport.FoodReserve(Settlement, Map.Map)"/>).
        /// <paramref name="usual"/> is the reserve it would keep otherwise.
        /// </summary>
        public static float MarketReserve(Settlement town, Map.Map map, float usual)
        {
            if (!MarketAge()) return usual;
            float burn = HuntingInitiative.NutritionEatenPerDay(town, map);
            return Math.Max(usual, burn * MarketStockDays());
        }

        /// <summary>Whether a market-fed town should send for grain today: its stores are not rising on their own
        /// (its fields and hunts are not already filling them), and it holds less than the stock it keeps
        /// (<see cref="MarketStockDays"/>) and what it will eat while the carts make the <paramref name="travelDays"/>
        /// journey, the reorder point of any buyer who means never to fall under its stock. A town whose harvest is
        /// coming in does not pay for grain it is about to reap: on the 4-seed arc a town that buys whenever it is under
        /// that point spent a quarter of its wealth on food its own fields would have brought in.</summary>
        public static bool WantsFromMarket(Settlement buyer, FoodForecast.Reading reading, float travelDays)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (reading.BurnPerDay <= 0f) return false;
            float held = float.IsInfinity(reading.DaysOfFood) || float.IsNaN(reading.DaysOfFood) ? 0f : reading.DaysOfFood;
            // Rising on its own: the trend less the grain the carts brought in over the same days (a delivery is not
            // the fields filling the store), and only while the town has a few days in hand; one living on a trickle
            // is short however it trends.
            if (reading.HasTrend && held >= FoodForecastTuning.CriticalDays)
            {
                int since = Find.TickManager.TicksGame - FoodForecastTuning.TrendDays * GenDate.TicksPerDay;
                if (reading.Stock - DeliveredSince(buyer.tile, since) > reading.StockThen) return false;
            }
            return held < MarketStockDays() + Math.Max(0f, travelDays);
        }

        /// <summary>Nutrition the grain carts have brought in to <paramref name="buyerTile"/> since tick
        /// <paramref name="since"/>, of the loads still on record (kept for a selling window after each order).</summary>
        public static float DeliveredSince(int buyerTile, int since)
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return 0f;
            float total = 0f;
            IReadOnlyList<WorldObject> objects = world.worldObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is GrainShipment s && s.BuyerTile == buyerTile && s.Delivered && s.ArrivalTick > since) total += s.Nutrition;
            }
            return total;
        }

        /// <summary>
        /// Days of eating a market-fed town buys: what brings its stores back to <see cref="MarketStockDays"/> once the
        /// <paramref name="travelDays"/> the carts take have been eaten, and <see cref="GrainPurchaseTuning.MarketMarginDays"/>
        /// over, as a buyer orders for the stock and for what is eaten before delivery; at least
        /// <see cref="GrainPurchaseTuning.MinLoadDays"/> and never more than <see cref="GrainPurchaseTuning.MaxOrderDays"/>.
        /// </summary>
        public static float MarketDaysWanted(Settlement buyer, FoodForecast.Reading reading, float travelDays)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            float held = float.IsInfinity(reading.DaysOfFood) || float.IsNaN(reading.DaysOfFood) ? 0f : reading.DaysOfFood;
            float days = MarketStockDays() + Math.Max(0f, travelDays) + GrainPurchaseTuning.MarketMarginDays - held;
            return Math.Clamp(days, GrainPurchaseTuning.MinLoadDays, GrainPurchaseTuning.MaxOrderDays);
        }

        /// <summary>
        /// What grain costs over its market value at the market, for an order of <paramref name="wanted"/> nutrition
        /// against <paramref name="spare"/>, what every neighbour in reach can sell: the ordinary price when the order
        /// is a small part of what is on offer, rising in proportion to the dearth price
        /// (<see cref="GrainPurchaseTuning.DearthPriceFactor"/>) as the order takes all of it. A grain market in a short
        /// year bid itself up as the buyers outran the sellers; when nothing is spare the price is the dearth's.
        /// </summary>
        public static float MarketPremium(float wanted, float spare)
        {
            if (spare <= 0f) return GrainPurchaseTuning.DearthPriceFactor;
            float share = Math.Clamp(wanted / spare, 0f, 1f);
            return 1f + (GrainPurchaseTuning.DearthPriceFactor - 1f) * share;
        }

        private static float SpareInReach(List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers)
        {
            float total = 0f;
            foreach ((Settlement seller, TradeRouteAccess _, float _) in sellers) total += SpareForSale(seller);
            return total;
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
        /// (<see cref="MetalImport.SpareOverStock"/>: in a market age, over the stock it buys toward), plus
        /// <see cref="GrainPurchaseTuning.SurplusShare"/> of what its land grows beyond its own eating over a
        /// <see cref="GrainPurchaseTuning.SellingWindowDays"/> window, less what it has already sold from that
        /// surplus in the window. A drought (<c>AggregateGrowthFactor</c>) cuts its land as it cuts everybody's.
        /// </summary>
        public static float SpareForSale(Settlement seller)
        {
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            float stores = Math.Max(0f, MetalImport.SpareOverStock(seller, seller.InteriorMap));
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
            UnitPrice(food, priceFactor, GrainPurchaseTuning.DearthPriceFactor);

        /// <summary>As <see cref="UnitPrice(ThingDef, float)"/>, at <paramref name="premium"/> over grain's market value
        /// in place of the dearth's (<see cref="MarketPremium"/>).</summary>
        public static float UnitPrice(ThingDef food, float priceFactor, float premium) =>
            TradeUtility.BaseMarketValue(food) * priceFactor * premium * (Find.God?.EraPaths.ImportCostFactor ?? 1f);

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
            List<(Settlement seller, GrainShipment load)> sent = Order(buyer, buyer.InteriorMap,
                new List<(Settlement, TradeRouteAccess, float)> { (seller, route, priceFactor) },
                burnPerDay * GrainPurchaseTuning.LoadDays, burnPerDay * GrainPurchaseTuning.MinLoadDays, burnPerDay);
            return sent.Count == 0 ? null : sent[0].load;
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
            /// <summary>Whether what the buyer could pay, not what the seller had, cut this load short.</summary>
            public bool ShortOfMeans;
            public Payment Payment = Payment.Nothing;
        }

        /// <summary>What the buyer hands one seller: silver, and goods in kind when the silver runs out, each good at
        /// what that seller gives for it (<see cref="PaymentInKind.Price"/>), and whether the town had kept it back.</summary>
        private sealed class Payment
        {
            public static readonly Payment Nothing = new Payment();

            public int Silver;
            public readonly List<(ThingDef def, int count, float value, bool kept)> Goods = new List<(ThingDef, int, float, bool)>();
            public float GoodsValue;

            /// <summary>Bulky goods the seller takes and the town still holds, with no room left for another in the
            /// carts that brought the grain (<see cref="PaymentInKind.GrainCartRoom"/>).</summary>
            public readonly List<ThingDef> CartsFull = new List<ThingDef>();
        }

        /// <summary>One good the buyer can pay with: free to sell, or kept back for the town's own use
        /// (<see cref="PaymentInKind.KeptBack"/>), which is offered only in its last extremity.</summary>
        private sealed class Good
        {
            public readonly ThingDef Def;
            public int Count;
            public readonly bool Kept;

            public Good(ThingDef def, int count, bool kept)
            {
                Def = def;
                Count = count;
                Kept = kept;
            }
        }

        /// <summary>
        /// What a town in dearth can pay with, as it stands before anything moves: its silver, then its goods in kind
        /// (<see cref="GoodsInKind(Settlement, Map.Map, TradeRouteAccess?)"/>) at what each seller gives for them over
        /// its road, free goods before anything the town keeps back. Planning pays out of this copy, so the plan and
        /// the payment are the same arithmetic.
        /// </summary>
        private sealed class Purse
        {
            private int silver;
            private readonly List<Good> goods;

            /// <summary>What the town holds and keeps back for its own use, whether or not it is offered.</summary>
            public readonly List<(ThingDef def, int count)> KeptHeld;

            /// <summary>Whether the town is in its last extremity, so its kept goods are offered too.</summary>
            public readonly bool Extremity;

            private Purse(int silver, List<Good> goods, List<(ThingDef def, int count)> keptHeld, bool extremity)
            {
                this.silver = silver;
                this.goods = goods;
                KeptHeld = keptHeld;
                Extremity = extremity;
            }

            /// <summary>What <paramref name="buyer"/> can pay with. <paramref name="tradeOnly"/>, for a routine purchase
            /// at the market: silver and the goods the town trades, never what it keeps back, its arms and armour, nor the
            /// stock of its works (<see cref="WorksStock"/>): an industrial town paid for its bread with its wares, not by
            /// emptying its armoury or its foundry.</summary>
            public static Purse Of(Settlement buyer, Map.Map? map, bool tradeOnly = false)
            {
                // A routine purchase keeps back, too, whatever a blueprint or a frame on the town's map still needs: the
                // steel for the age's generator is not the town's to trade for bread (trader seed 99, Dec 30: the
                // generator waited on 24 steel while the town bought grain).
                Dictionary<ThingDef, int>? building = tradeOnly && map != null ? SettlementStockInitiative.ConstructionMaterialsStillNeeded(map) : null;
                Dictionary<ThingDef, int> keep = PaymentInKind.KeptBack(buyer, map);
                if (building != null)
                {
                    foreach (KeyValuePair<ThingDef, int> need in building)
                        keep[need.Key] = Math.Max(keep.TryGetValue(need.Key, out int k0) ? k0 : 0, need.Value);
                }
                HashSet<ThingDef>? works = tradeOnly ? WorksStock(map) : null;
                var held = new List<KeyValuePair<ThingDef, int>>(buyer.Stores);
                held.Sort((a, b) => string.CompareOrdinal(a.Key.defName, b.Key.defName));
                var goods = new List<Good>();
                var keptHeld = new List<(ThingDef def, int count)>();
                foreach (KeyValuePair<ThingDef, int> entry in held)
                {
                    if (entry.Value <= 0 || !TakenInKind(entry.Key)) continue;
                    if (tradeOnly && (entry.Key.IsWeapon || Crafting.Armoury.IsArmour(entry.Key) || works!.Contains(entry.Key))) continue;

                    int kept = Math.Min(entry.Value, keep.TryGetValue(entry.Key, out int k) ? k : 0);
                    if (entry.Value - kept > 0) goods.Add(new Good(entry.Key, entry.Value - kept, false));
                    if (kept > 0) keptHeld.Add((entry.Key, kept));
                }
                bool extremity = !tradeOnly && keptHeld.Count > 0 && PaymentInKind.InLastExtremity(buyer);
                if (extremity)
                {
                    foreach ((ThingDef def, int count) in keptHeld) goods.Add(new Good(def, count, true));
                }
                return new Purse(Math.Max(0, buyer.StoreCountOf(EconomyThingDefOf.Silver)), goods, keptHeld, extremity);
            }

            /// <summary>What the town's works run on and turn out, which a routine purchase does not pay with: every
            /// metal, every ore or other input of a smelting recipe, the mined fuel the town keeps
            /// (<see cref="SettlementFuelStock.MinedFuelWanted"/>), and its timber, which its stoves and works burn and
            /// which, with its spare food, pays for its ore (<see cref="MetalImport.Purse"/>). An industrial town bought
            /// its bread with cloth and wares, and kept its iron, steel, coal and wood for the mills. Paid for in steel,
            /// then in the logs its ore was bought with, the trader and builder towns (seed 99, Dec 30) waited a month
            /// longer for their first generator.</summary>
            internal static HashSet<ThingDef> WorksStock(Map.Map? map)
            {
                var works = new HashSet<ThingDef>();
                foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefsListForReading)
                {
                    if (!Crafting.MaterialLadder.IsMetallurgy(recipe)) continue;
                    foreach (ThingDefCountClass product in recipe.products!)
                    {
                        if (product.thingDef != null) works.Add(product.thingDef);
                    }
                    if (recipe.ingredients == null) continue;
                    foreach (IngredientCount ingredient in recipe.ingredients)
                    {
                        ThingDef? input = Crafting.Guild.FixedDefOf(ingredient);
                        if (input != null) works.Add(input);
                    }
                }
                if (map != null)
                {
                    foreach (KeyValuePair<ThingDef, int> fuel in SettlementFuelStock.MinedFuelWanted(map)) works.Add(fuel.Key);
                }
                works.Add(StuffDefOf.WoodLog);
                return works;
            }

            public int SilverLeft => silver;

            /// <summary>The goods on offer to a seller over <paramref name="route"/>, in the order they are handed
            /// over: free before kept; within each, the goods that fetch the most of their price first (a good that
            /// rides with the grain before one the seller discounts for carting); then the dearest unit; ties by
            /// defName. A good the seller will not take is left out.</summary>
            public List<(Good good, float price)> Offered(TradeRouteAccess? route)
            {
                var offered = new List<(Good good, float price, float share)>();
                foreach (Good g in goods)
                {
                    if (g.Count <= 0) continue;
                    float price = PaymentInKind.Price(g.Def, route);
                    if (price <= 0f) continue;
                    offered.Add((g, price, PaymentInKind.NetShare(g.Def, route)));
                }
                offered.Sort((a, b) =>
                {
                    if (a.good.Kept != b.good.Kept) return a.good.Kept ? 1 : -1;
                    if (a.share != b.share) return b.share.CompareTo(a.share);
                    if (a.price != b.price) return b.price.CompareTo(a.price);
                    return string.CompareOrdinal(a.good.Def.defName, b.good.Def.defName);
                });
                return offered.ConvertAll(o => (o.good, o.price));
            }

            /// <summary>The goods a seller over <paramref name="route"/> will not take at all, by defName.</summary>
            public List<ThingDef> Refused(TradeRouteAccess? route)
            {
                var refused = new List<ThingDef>();
                foreach (Good g in goods)
                {
                    if (g.Count > 0 && PaymentInKind.Price(g.Def, route) <= 0f && !refused.Contains(g.Def)) refused.Add(g.Def);
                }
                return refused;
            }

            /// <summary>What the goods would fetch from a seller over <paramref name="route"/> whose carts have
            /// <paramref name="room"/> to carry bulky goods home (<see cref="PaymentInKind.GrainCartRoom"/>): every good
            /// that rides with the grain, and of the bulky ones as many as fit, in <see cref="Offered"/>'s order.</summary>
            public float GoodsLeft(TradeRouteAccess? route, float room)
            {
                float total = 0f;
                foreach ((Good good, float price) in Offered(route))
                {
                    int n = good.Count;
                    if (PaymentInKind.IsBulk(good.Def))
                    {
                        n = Math.Min(n, PaymentInKind.Fits(good.Def, room));
                        room -= n * PaymentInKind.RoomPerUnit(good.Def);
                    }
                    total += n * price;
                }
                return total;
            }

            public float Value(TradeRouteAccess? route, float room) => silver + GoodsLeft(route, room);

            /// <summary>The bulky goods a seller over <paramref name="route"/> takes, but only as its carts' back load
            /// allows, by defName.</summary>
            public List<ThingDef> BackLoadOnly(TradeRouteAccess? route)
            {
                var bulk = new List<ThingDef>();
                foreach ((Good good, float _) in Offered(route))
                {
                    if (PaymentInKind.IsBulk(good.Def) && !bulk.Contains(good.Def)) bulk.Add(good.Def);
                }
                return bulk;
            }

            /// <summary>
            /// Pays <paramref name="cost"/> to a seller over <paramref name="route"/>: whole coins first, rounded up, as
            /// far as the silver goes; then goods for the rest, in <see cref="Offered"/>'s order, each as many as fit
            /// under what is still owed; and the last sliver with the cheapest single thing that covers it, out of the
            /// first tier (free, then kept) that has anything left, so the seller is never short and never handed a
            /// thing worth far more than the sliver when a smaller one would do. Never pays more than it holds. A bulky
            /// good goes only as far as <paramref name="room"/>, the room left in the carts that brought the grain
            /// (<see cref="PaymentInKind.GrainCartRoom"/>); where that stops it, the payment says so
            /// (<see cref="Payment.CartsFull"/>).
            /// </summary>
            public Payment Pay(float cost, TradeRouteAccess? route, float room)
            {
                var paid = new Payment();
                if (cost <= 0f) return paid;
                int coins = Math.Min(silver, (int)Math.Ceiling(cost - Epsilon));
                silver -= coins;
                paid.Silver = coins;
                float owed = cost - coins;
                if (owed <= Epsilon) return paid;

                List<(Good good, float price)> offered = Offered(route);
                foreach ((Good good, float price) in offered)
                {
                    if (owed <= Epsilon) break;
                    int n = Math.Min(good.Count, (int)Math.Floor((owed + Epsilon) / price));
                    if (PaymentInKind.IsBulk(good.Def))
                    {
                        n = Math.Min(n, PaymentInKind.Fits(good.Def, room));
                        room -= Math.Max(0, n) * PaymentInKind.RoomPerUnit(good.Def);
                    }
                    if (n <= 0) continue;
                    Take(paid, good, n, price);
                    owed -= n * price;
                }
                while (owed > Epsilon)
                {
                    (Good good, float price)? best = null;
                    bool? tier = null;
                    foreach ((Good good, float price) in offered)
                    {
                        if (good.Count <= 0) continue;
                        if (PaymentInKind.IsBulk(good.Def) && PaymentInKind.Fits(good.Def, room) < 1) continue;
                        tier ??= good.Kept;
                        if (good.Kept != tier) continue;
                        if (best == null) { best = (good, price); continue; }
                        bool covers = price >= owed - Epsilon;
                        bool bestCovers = best.Value.price >= owed - Epsilon;
                        if (covers && (!bestCovers || price < best.Value.price)) best = (good, price);
                        else if (!covers && !bestCovers && price > best.Value.price) best = (good, price);
                    }
                    if (best == null) break;   // nothing left: the plan never asks for more than the purse holds
                    owed -= best.Value.price;
                    if (PaymentInKind.IsBulk(best.Value.good.Def)) room -= PaymentInKind.RoomPerUnit(best.Value.good.Def);
                    Take(paid, best.Value.good, 1, best.Value.price);
                }
                foreach ((Good good, float _) in offered)
                {
                    if (good.Count > 0 && PaymentInKind.IsBulk(good.Def) && PaymentInKind.Fits(good.Def, room) < 1
                        && !paid.CartsFull.Contains(good.Def)) paid.CartsFull.Add(good.Def);
                }
                return paid;
            }

            private static void Take(Payment paid, Good good, int n, float price)
            {
                good.Count -= n;
                paid.GoodsValue += n * price;
                for (int j = 0; j < paid.Goods.Count; j++)
                {
                    (ThingDef def, int count, float value, bool kept) = paid.Goods[j];
                    if (!ReferenceEquals(def, good.Def) || kept != good.Kept) continue;
                    paid.Goods[j] = (def, count + n, value + n * price, kept);
                    return;
                }
                paid.Goods.Add((good.Def, n, n * price, good.Kept));
            }
        }

        private const float Epsilon = 0.0001f;

        /// <summary>A route to a seller on the buyer's own tile: no carting, so a bulky good is taken at its price.</summary>
        private static readonly TradeRouteAccess AtTheDoor = TradeRouteAccess.Connected(0f, 1f);

        /// <summary>
        /// The goods <paramref name="buyer"/> can hand a seller in kind when its silver runs short, at a seller on its
        /// own doorstep (no carting): see <see cref="GoodsInKind(Settlement, Map.Map, TradeRouteAccess?)"/>.
        /// </summary>
        public static List<(ThingDef def, int count, float price)> GoodsInKind(Settlement buyer)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            return GoodsInKind(buyer, buyer.InteriorMap, AtTheDoor);
        }

        /// <summary>
        /// The goods <paramref name="buyer"/> can hand a seller over <paramref name="route"/> in kind when its silver
        /// runs short, out of its own stores (<see cref="Settlement.Stores"/>, where a town's goods rest once they are
        /// in its stockpiles, the same treasury a tribute or a raid takes from): every good with a market value but
        /// silver (paid as coin), food (what it is buying), medicine (famine brings fever, and no council sold its
        /// physic for bread) and corpses; less what the town keeps back for its own use
        /// (<see cref="PaymentInKind.KeptBack"/>) unless it is in its last extremity; each at what the seller gives for
        /// it (<see cref="PaymentInKind.Price"/>: under its value, as goods sold in a hurry fetched, and less the
        /// carting for a bulky good, which a seller too far off will not take), in the order it would be handed over.
        /// </summary>
        public static List<(ThingDef def, int count, float price)> GoodsInKind(Settlement buyer, Map.Map? map, TradeRouteAccess? route)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            return Purse.Of(buyer, map).Offered(route).ConvertAll(o => (o.good.Def, o.good.Count, o.price));
        }

        /// <summary>Whether a seller of grain takes <paramref name="def"/> in kind at all, near enough: see
        /// <see cref="GoodsInKind(Settlement, Map.Map, TradeRouteAccess?)"/>.</summary>
        public static bool TakenInKind(ThingDef def)
        {
            if (def == null) return false;
            if (ReferenceEquals(def, EconomyThingDefOf.Silver)) return false;
            if (def.IsNutritionGivingIngestible || def.IsMedicine) return false;
            if (SimWorld.Things.CorpseDefGenerator.IsCorpseDef(def)) return false;
            return TradeUtility.BaseMarketValue(def) > 0f;
        }

        /// <summary>What <paramref name="buyer"/> could pay for grain with, in silver: its coin and what the goods
        /// that ride home with the grain would fetch from a seller on its own doorstep. Bulky goods are left out: they
        /// pay only as the carts' back load, which depends on the load (<see cref="PaymentInKind.GrainCartRoom"/>).</summary>
        public static float Means(Settlement buyer)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            return Purse.Of(buyer, buyer.InteriorMap).Value(AtTheDoor, 0f);
        }

        private static Load PlanLoad(Settlement seller, float priceFactor, float wanted, float purse,
            float premium = GrainPurchaseTuning.DearthPriceFactor)
        {
            var load = new Load();
            if (wanted <= 0f || purse <= 0f) return load;

            // Out of the seller's barns first: grain already threshed and stored, above what it keeps back.
            float storeSpare = Math.Max(0f, MetalImport.SpareOverStock(seller, seller.InteriorMap));
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(seller))
            {
                if (wanted - load.Nutrition <= 0f || storeSpare <= 0f) break;
                float per = food.ingestible!.nutrition;
                float price = UnitPrice(food, priceFactor, premium);
                if (per <= 0f || price <= 0f) continue;
                int units = Math.Min(count, (int)Math.Floor(Math.Min(wanted - load.Nutrition, storeSpare) / per));
                int affordable = (int)Math.Floor((purse - load.Cost) / price);
                if (affordable < units) load.ShortOfMeans = true;
                units = Math.Min(units, affordable);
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
                float price = UnitPrice(grain, priceFactor, premium);
                float room = Math.Min(wanted - load.Nutrition, SurplusLeft(seller));
                int affordable = price > 0f ? (int)Math.Floor((purse - load.Cost) / price) : 0;
                int units = price > 0f ? Math.Min((int)Math.Floor(room / per), affordable) : 0;
                if (price > 0f && affordable < (int)Math.Floor(room / per)) load.ShortOfMeans = true;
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
        private static GrainShipment Commit(Settlement buyer, Settlement seller, TradeRouteAccess route, Load load, bool routine = false)
        {
            int now = Find.TickManager.TicksGame;
            int silver = Math.Min(buyer.StoreCountOf(EconomyThingDefOf.Silver), load.Payment.Silver);
            buyer.AddStore(EconomyThingDefOf.Silver, -silver);
            seller.AddStore(EconomyThingDefOf.Silver, silver);

            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, buyer.tile, buyer.faction, seller,
                now, now + TravelTicks(route), silver, load.FromSurplus) { Routine = routine };
            foreach ((ThingDef def, int count, float value, bool _) in load.Payment.Goods)
            {
                int n = Math.Min(buyer.StoreCountOf(def), count);
                if (n <= 0) continue;
                buyer.AddStore(def, -n);
                seller.AddStore(def, n);
                shipment.AddGoodsPaid(def, n, value * n / count);
            }
            foreach ((ThingDef def, int count, bool fromStores) in load.Items)
            {
                if (fromStores) seller.AddStore(def, -count);
                shipment.AddFood(def, count);
            }
            Find.World!.worldObjects.Add(shipment);
            return shipment;
        }

        /// <summary>An order planned across its sellers, and what the town's purse looks like once it is paid.</summary>
        private sealed class Plan
        {
            public readonly List<(Settlement seller, TradeRouteAccess route, Load load)> Parts = new List<(Settlement, TradeRouteAccess, Load)>();
            public float Got;
            /// <summary>Whether the order stopped short of what was wanted because the town could pay no more.</summary>
            public bool ShortOfMeans;
            public Purse Purse = null!;
        }

        /// <summary>
        /// An order across <paramref name="sellers"/>, cheapest first, planned and not paid: up to
        /// <paramref name="wanted"/> nutrition as far as the buyer's silver and then its goods go, each seller valuing
        /// the goods over its own road, a remainder under <paramref name="least"/> not sent for once some has been
        /// bought. Moves nothing.
        /// </summary>
        private static Plan PlanOrder(Settlement buyer, Map.Map? map,
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers, float wanted, float least,
            float premium = GrainPurchaseTuning.DearthPriceFactor, bool routine = false)
        {
            var plan = new Plan { Purse = Purse.Of(buyer, map, tradeOnly: routine) };
            foreach ((Settlement seller, TradeRouteAccess route, float priceFactor) in sellers)
            {
                if (wanted - plan.Got <= 0f) break;
                if (plan.Parts.Count > 0 && wanted - plan.Got < least) break;
                float wantedHere = wanted - plan.Got;
                // Bulky goods pay only as the back load of the carts that bring the grain, so what the town can pay
                // depends on how much it buys: start from the room a whole load would leave, and shrink to fit. Bulk
                // pays at most a twenty-fifth or so of a load, so two or three passes settle it.
                float means = plan.Purse.Value(route, PaymentInKind.GrainCartRoom(wantedHere));
                if (means <= 0f) { plan.ShortOfMeans = true; continue; }
                Load load = PlanLoad(seller, priceFactor, wantedHere, means, premium);
                for (int pass = 0; pass < 8; pass++)
                {
                    float can = plan.Purse.Value(route, PaymentInKind.GrainCartRoom(load.Nutrition));
                    if (load.Cost <= can + Epsilon) break;
                    load = PlanLoad(seller, priceFactor, wantedHere, can, premium);
                }
                if (load.Cost > plan.Purse.Value(route, PaymentInKind.GrainCartRoom(load.Nutrition)) + Epsilon)
                    load = PlanLoad(seller, priceFactor, wantedHere, plan.Purse.Value(route, 0f), premium);
                if (load.ShortOfMeans) plan.ShortOfMeans = true;
                if (load.Nutrition <= 0f) continue;
                load.Payment = plan.Purse.Pay(load.Cost, route, PaymentInKind.GrainCartRoom(load.Nutrition));
                plan.Parts.Add((seller, route, load));
                plan.Got += load.Nutrition;
            }
            return plan;
        }

        /// <summary>
        /// Plans an order (<see cref="PlanOrder"/>) and, when it comes to at least <paramref name="least"/>, pays for
        /// every part of it, puts it on the road and sends the town its letter. Planned in full before a coin moves,
        /// and nothing is bought when the whole order comes to less than <paramref name="least"/>.
        /// </summary>
        private static List<(Settlement seller, GrainShipment load)> Order(Settlement buyer, Map.Map? map,
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers, float wanted, float least, float burnPerDay,
            float premium = GrainPurchaseTuning.DearthPriceFactor, bool routine = false)
        {
            Plan plan = PlanOrder(buyer, map, sellers, wanted, least, premium, routine);
            var sent = new List<(Settlement seller, GrainShipment load)>();
            if (plan.Got <= 0f || plan.Got < least) return sent;
            foreach ((Settlement seller, TradeRouteAccess route, Load load) in plan.Parts) sent.Add((seller, Commit(buyer, seller, route, load, routine)));
            // A routine top-up at the market is how an industrial town is fed, not news: no letter. The forecast's
            // lever line still says what is on the road.
            if (!routine) SendOrderLetter(buyer, sent, plan, burnPerDay, premium);
            return sent;
        }

        /// <summary>The goods none of <paramref name="routes"/>' sellers would take, though the town still holds them.</summary>
        private static List<ThingDef> RefusedByAll(Purse purse, IEnumerable<TradeRouteAccess> routes)
        {
            List<ThingDef>? refused = null;
            foreach (TradeRouteAccess route in routes)
            {
                List<ThingDef> here = purse.Refused(route);
                refused = refused == null ? here : refused.FindAll(d => here.Contains(d));
            }
            return refused ?? new List<ThingDef>();
        }

        /// <summary>
        /// The forecast's lever line for grain, true to today: a load on the road, what it was paid with and when it
        /// is due; or why none can be sent (no pack animals to haul it, no neighbour at peace with grain to spare, or
        /// too little silver and goods to buy a load worth the carts, with the goods the neighbours will not take and
        /// those the town keeps back for itself). Null when there is nothing to say.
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
            Map.Map? map = buyer.InteriorMap;
            Purse purse = Purse.Of(buyer, map);
            SimWorld.World.World? world = Find.World;
            List<(Settlement seller, TradeRouteAccess route, float priceFactor)> sellers =
                world != null && MetalImport.CanTrade() ? SellersByPrice(world, buyer) : new List<(Settlement, TradeRouteAccess, float)>();
            TradeRouteAccess? nearest = null;
            foreach ((Settlement _, TradeRouteAccess route, float _) in sellers)
            {
                if (nearest == null || route.PriceMultiplier < nearest.Value.PriceMultiplier) nearest = route;
            }
            // Bulky goods pay only as the back load of the carts that bring the grain: never a load on their own, so
            // they are not counted in what the town "has" and are named on their own.
            List<ThingDef> backLoad = purse.BackLoadOnly(nearest);
            if (purse.Value(nearest, 0f) <= 0f)
            {
                // Nothing a neighbour would take on its own: say so when it holds goods they refuse or take only as
                // a back load, or goods it keeps back.
                if (sellers.Count == 0) return null;
                string nothing = "The town has no silver";
                List<ThingDef> refusedAll = RefusedByAll(purse, sellers.ConvertAll(s => s.route));
                if (refusedAll.Count > 0) nothing += ", and no neighbour would take its " + DefNames(refusedAll) + ": not worth the carting";
                if (backLoad.Count > 0)
                    nothing += (refusedAll.Count > 0 ? ". Its" : ", and its") + BackLoadWords(backLoad) + ", too little to pay for grain on its own";
                if (purse.KeptHeld.Count > 0 && !purse.Extremity) nothing += KeptWords(purse.KeptHeld, refusedAll.Count > 0 || backLoad.Count > 0 ? ". It" : ", and it");
                return refusedAll.Count > 0 || backLoad.Count > 0 || (purse.KeptHeld.Count > 0 && !purse.Extremity) ? nothing + "." : null;
            }
            string has = "The town has " + Holding(purse.SilverLeft, purse.GoodsLeft(nearest, 0f));
            if (!MetalImport.CanTrade()) return has + ", but no pack animals to bring grain from its neighbours.";
            if (world == null) return null;
            if (sellers.Count == 0) return has + ", but no neighbour at peace with it and a road to it has grain to spare.";
            if (burnPerDay > 0f)
            {
                float least = burnPerDay * GrainPurchaseTuning.MinLoadDays;
                Plan plan = PlanOrder(buyer, map, sellers, least, least);
                if (plan.Got < least)
                {
                    string line = has + ", but at the dearth price that buys less than " + LeastWords()
                        + " of the town's eating from its neighbours, too little to send carts for.";
                    List<ThingDef> refused = RefusedByAll(Purse.Of(buyer, map), sellers.ConvertAll(s => s.route));
                    if (refused.Count > 0) line += " No neighbour would take its " + DefNames(refused) + ": not worth the carting.";
                    if (backLoad.Count > 0) line += " Its" + BackLoadWords(backLoad) + ".";
                    if (purse.KeptHeld.Count > 0 && !purse.Extremity) line += KeptWords(purse.KeptHeld, " It") + ".";
                    return line;
                }
            }
            return null;
        }

        /// <summary>What the town keeps back, after <paramref name="lead"/>: " It keeps back 5 tin for its own use, and
        /// parts with it only if its people are close to starving to death" (no closing stop).</summary>
        private static string KeptWords(List<(ThingDef def, int count)> kept, string lead) =>
            lead + " keeps back " + Counted(kept) + " for its own use, and parts with " + (kept.Count == 1 ? "it" : "them")
            + " only if its people are close to starving to death";

        /// <summary>After "Its": " neighbours would take its limestone blocks only as far as the carts that bring the
        /// grain can carry them home" (no closing stop).</summary>
        private static string BackLoadWords(List<ThingDef> bulk) =>
            " neighbours would take its " + DefNames(bulk) + " only as far as the carts that bring the grain can carry "
            + (bulk.Count == 1 && !Label(bulk[0]).EndsWith("s", StringComparison.Ordinal) ? "it" : "them") + " home";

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
            for (int i = 0; i < shown; i++) parts.Add(Int(sorted[i].count) + " " + sorted[i].def.LabelFor(sorted[i].count));
            int more = sorted.Count - shown;
            if (more > 0) parts.Add(Int(more) + (more == 1 ? " other good" : " other goods"));
            return Names(parts);
        }

        /// <summary>Goods by count in words, most first: "8 tin and 84 bronze" sorted, "8 tin".</summary>
        private static string Counted(List<(ThingDef def, int count)> goods) => PaidWith(0, goods);

        /// <summary>Goods by name in words, by defName: "coal and limestone blocks".</summary>
        private static string DefNames(List<ThingDef> defs)
        {
            var sorted = new List<ThingDef>(defs);
            sorted.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            return Names(sorted.ConvertAll(Label));
        }

        private static string Label(ThingDef def) => def.label ?? def.defName;

        // -----------------------------------------------------------------------------------------------
        // The letters.
        // -----------------------------------------------------------------------------------------------

        private static void SendOrderLetter(Settlement buyer, List<(Settlement seller, GrainShipment load)> sent, Plan plan, float burnPerDay,
            float premium = GrainPurchaseTuning.DearthPriceFactor)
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
            var discounted = new List<ThingDef>();
            var cartsFull = new List<ThingDef>();
            var keptGiven = new List<(ThingDef def, int count)>();
            foreach ((Settlement _, TradeRouteAccess route, Load load) in plan.Parts)
            {
                foreach (ThingDef def in load.Payment.CartsFull)
                {
                    if (!cartsFull.Contains(def)) cartsFull.Add(def);
                }
                foreach ((ThingDef def, int count, float _, bool kept) in load.Payment.Goods)
                {
                    if (kept) AddGood(keptGiven, def, count);
                    if (PaymentInKind.NetShare(def, route) < 1f && !discounted.Contains(def)) discounted.Add(def);
                }
            }
            List<ThingDef> refused = plan.ShortOfMeans
                ? RefusedByAll(plan.Purse, plan.Parts.ConvertAll(p => p.route))
                : new List<ThingDef>();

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
            if (discounted.Count > 0) inKind += " They took its " + DefNames(discounted) + " at a discount, for the carting.";
            if (cartsFull.Count > 0 && plan.ShortOfMeans)
                inKind += " " + (sent.Count == 1 ? sellers : "The sellers") + " would take only as much of its " + DefNames(cartsFull)
                    + " as the carts that brought the grain could carry home.";
            if (refused.Count > 0) inKind += " " + (sent.Count == 1 ? sellers + " would not take" : "None of the sellers would take") + " its " + DefNames(refused) + ": not worth the carting.";
            if (keptGiven.Count > 0) inKind += " With its people close to starving to death, it gave up what it had kept back for its own use: " + Counted(keptGiven) + ".";
            string text = buyer.name + " has sent to " + sellers + " for grain, and paid " + paid
                + " " + PriceWords(premium) + " for " + days + " of food." + inKind + " " + due
                + ". Until they come, the town has only what it has.";
            Find.LetterStack?.ReceiveLetter("Grain bought: " + buyer.name, text, LetterDefOf.NeutralEvent);
            Find.Storyteller?.RecordChronicle((premium >= GrainPurchaseTuning.DearthPriceFactor - 0.01f ? "Dearth: " : "Bought grain: ")
                + buyer.name + " bought " + days + " of grain from " + sellers + " for " + paid + ".");
        }

        /// <summary>How a letter names the price paid: the dearth's, or, at the market, how far scarcity raised it.</summary>
        internal static string PriceWords(float premium)
        {
            if (premium >= GrainPurchaseTuning.DearthPriceFactor - 0.01f) return "at the dearth price";
            if (premium <= GrainPurchaseTuning.OrdinaryPriceUpTo) return "at the market price";
            return "at a high market price";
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
