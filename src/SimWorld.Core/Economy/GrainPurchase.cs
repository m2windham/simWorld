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

        /// <summary>Days of the town's eating one order asks for: a season (a quadrum), the stretch a council's corn
        /// purchase was meant to bridge, to the next harvest or the next purchase. What the town can pay for and
        /// what the neighbour can spare usually cut it well short of this.</summary>
        public const float LoadDays = GenDate.DaysPerQuadrum;

        /// <summary>
        /// The dearth price: how much over an ordinary buy price grain costs when it is bought because a town is
        /// starving. Not sourced as one figure. English wheat in the dearth years of the 1590s and 1630s ran at
        /// about half again to twice its ordinary price, and a council buying in a hurry paid the top of the
        /// market; this sits inside that band. The tests pin only that a dearth purchase costs more silver per
        /// unit of food than the same grain bought over the same road from a visiting trader would.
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

        /// <summary>The least a load is worth sending for, in days of the buying town's eating. Under this the
        /// silver buys less than a day, the carts would cost more than they carry, and nothing is sent.</summary>
        public const float MinLoadDays = 1f;

        /// <summary>The shortest a purchase takes, buying to bread: a day, for word to go next door and the carts
        /// to be loaded, even from a town on the same tile.</summary>
        public const int MinTravelTicks = GenDate.TicksPerDay;
    }

    /// <summary>
    /// <b>A town in dearth buys grain from its neighbours</b> (backlog 122). Once a day, a town of the player's
    /// whose stores are nearly empty and still short (<see cref="FoodForecast.Reading.Short"/> under
    /// <see cref="GrainPurchaseTuning.OrderBelowDays"/>) and which has silver sends to the nearest settlement at
    /// peace with it that has grain to spare, pays for a load at a dearth price, and the grain comes in when the
    /// carts have made the round trip (<see cref="GrainShipment"/>). One load on the road at a time; when it is in
    /// and the town is still short, it sends again.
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
    /// grain is silver not spent on anything else. The forecast letter says which of those stands in the way.
    ///
    /// <para/><b>Nothing from nothing.</b> Every unit delivered is grain a neighbour held above its own reserve
    /// (debited from its ledger at the sale) or grew above its own eating (<see cref="SurplusForSale"/>, read off
    /// the same land model that feeds it, <see cref="SettlementSubsistence.NutritionPerDay"/>), and every unit is
    /// paid for in silver that moves into the seller's ledger.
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
        /// dearth, has silver and nothing on the road. Returns the shipment sent, or null.
        /// </summary>
        public static GrainShipment? TryOrder(Settlement buyer, Map.Map map, FoodForecast.Reading reading)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (!Wants(reading)) return null;
            if (OnTheRoad(buyer.tile) != null) return null;
            if (!MetalImport.CanTrade()) return null;
            int silver = buyer.StoreCountOf(EconomyThingDefOf.Silver);
            if (silver <= 0) return null;
            SimWorld.World.World? world = Find.World;
            if (world == null) return null;

            Settlement? seller = CheapestSeller(world, buyer, out TradeRouteAccess route, out float priceFactor);
            if (seller == null) return null;
            return Buy(buyer, seller, route, priceFactor, reading.BurnPerDay);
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
            float perDay = SettlementSubsistence.NutritionPerDay(seller) * condition - SettlementSubsistence.BurnPerDay(seller);
            if (perDay <= 0f) return 0f;
            return perDay * GrainPurchaseTuning.SurplusShare * GrainPurchaseTuning.SellingWindowDays;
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
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            route = TradeRouteAccess.None;
            priceFactor = 0f;
            Settlement? best = null;
            foreach (Settlement candidate in world.Settlements)
            {
                if (ReferenceEquals(candidate, buyer)) continue;
                TradeTrustTier tier = TradeTrust.TierBetween(buyer.faction, candidate.faction);
                if (tier == TradeTrustTier.Hostile) continue;
                if (SpareForSale(candidate) <= 0f) continue;
                TradeRouteAccess access = TradeRouteUtility.Evaluate(world.grid, buyer.tile, candidate.tile);
                if (!access.HasRoute) continue;
                float factor = access.PriceMultiplier * TradeTrust.BuyPriceFactor(tier);
                if (best == null || factor < priceFactor || (factor == priceFactor && candidate.tile < best.tile))
                {
                    best = candidate;
                    route = access;
                    priceFactor = factor;
                }
            }
            return best;
        }

        /// <summary>Silver one unit of <paramref name="food"/> costs a starving town over a road and a trust tier
        /// whose price factors multiply to <paramref name="priceFactor"/>: the ordinary buy price, the dearth
        /// premium, and what the era's paths do to the cost of a haul (<see cref="God.EraPaths.ImportCostFactor"/>).</summary>
        public static float UnitPrice(ThingDef food, float priceFactor) =>
            TradeUtility.GetPricePlayerBuy(food, PriceType.Normal, priceFactor) * GrainPurchaseTuning.DearthPriceFactor
            * (Find.God?.EraPaths.ImportCostFactor ?? 1f);

        /// <summary>Ticks from paying to the grain coming in: the carts' round trip over the route, at a caravan's
        /// own pace (<see cref="CaravanTicksPerMoveUtility.DefaultTicksPerMove"/> per unit of movement cost), and
        /// never under <see cref="GrainPurchaseTuning.MinTravelTicks"/>.</summary>
        public static int TravelTicks(TradeRouteAccess route) =>
            Math.Max(GrainPurchaseTuning.MinTravelTicks, (int)Math.Round(2f * route.RouteCost * CaravanTicksPerMoveUtility.DefaultTicksPerMove));

        /// <summary>
        /// Buys a load for <paramref name="buyer"/> from <paramref name="seller"/>: as much of a
        /// <see cref="GrainPurchaseTuning.LoadDays"/> load as the seller can spare and the buyer's silver pays for,
        /// out of the seller's own stored food first and then its land's surplus. Pays at once; the load comes in
        /// <see cref="TravelTicks"/> later. Null when the silver buys less than
        /// <see cref="GrainPurchaseTuning.MinLoadDays"/> of food.
        /// </summary>
        public static GrainShipment? Buy(Settlement buyer, Settlement seller, TradeRouteAccess route, float priceFactor, float burnPerDay)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (seller == null) throw new ArgumentNullException(nameof(seller));
            if (burnPerDay <= 0f) return null;

            float wanted = burnPerDay * GrainPurchaseTuning.LoadDays;
            float purse = buyer.StoreCountOf(EconomyThingDefOf.Silver);
            int now = Find.TickManager.TicksGame;
            var plan = new List<(ThingDef def, int count, bool fromStores)>();
            float cost = 0f;
            float nutrition = 0f;

            // Out of the seller's barns first: grain already threshed and stored, above what it keeps back.
            float storeSpare = Math.Max(0f, MetalImport.SpareNutrition(seller, seller.InteriorMap));
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(seller))
            {
                if (wanted - nutrition <= 0f || storeSpare <= 0f) break;
                float per = food.ingestible!.nutrition;
                float price = UnitPrice(food, priceFactor);
                if (per <= 0f || price <= 0f) continue;
                int units = Math.Min(count, (int)Math.Floor(Math.Min(wanted - nutrition, storeSpare) / per));
                units = Math.Min(units, (int)Math.Floor((purse - cost) / price));
                if (units <= 0) continue;
                plan.Add((food, units, true));
                cost += units * price;
                nutrition += units * per;
                storeSpare -= units * per;
            }

            // Then what its fields grow over its own eating this season.
            float fromSurplus = 0f;
            ThingDef? grain = SettlementSubsistence.SubsistenceFoodDef();
            if (grain?.ingestible != null && grain.ingestible.nutrition > 0f && wanted - nutrition > 0f)
            {
                float per = grain.ingestible.nutrition;
                float price = UnitPrice(grain, priceFactor);
                float room = Math.Min(wanted - nutrition, SurplusLeft(seller));
                int units = price > 0f ? Math.Min((int)Math.Floor(room / per), (int)Math.Floor((purse - cost) / price)) : 0;
                if (units > 0)
                {
                    plan.Add((grain, units, false));
                    cost += units * price;
                    nutrition += units * per;
                    fromSurplus = units * per;
                }
            }

            if (nutrition < burnPerDay * GrainPurchaseTuning.MinLoadDays) return null;

            int silver = Math.Min(buyer.StoreCountOf(EconomyThingDefOf.Silver), (int)Math.Ceiling(cost));
            buyer.AddStore(EconomyThingDefOf.Silver, -silver);
            seller.AddStore(EconomyThingDefOf.Silver, silver);

            var shipment = new GrainShipment(GrainWorldObjectDefOf.GrainShipment, buyer.tile, buyer.faction, seller,
                now, now + TravelTicks(route), silver, fromSurplus);
            foreach ((ThingDef def, int count, bool fromStores) in plan)
            {
                if (fromStores) seller.AddStore(def, -count);
                shipment.AddFood(def, count);
            }
            Find.World!.worldObjects.Add(shipment);
            SendOrderLetter(buyer, seller, shipment, burnPerDay);
            return shipment;
        }

        /// <summary>
        /// The forecast's lever line for grain, true to today: a load on the road and when it is due; or why none
        /// can be sent (no silver, no neighbour at peace with grain to spare, no pack animals to haul it). Null when
        /// there is nothing to say.
        /// </summary>
        public static string? LeverLine(Settlement buyer, float burnPerDay)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            GrainShipment? coming = OnTheRoad(buyer.tile);
            if (coming != null)
            {
                return "Grain bought from " + coming.SupplierName + " (" + FoodForecast.Days(burnPerDay > 0f ? coming.Nutrition / burnPerDay : 0f)
                    + " of food) comes in " + FoodForecast.AboutDays(Math.Max(0, coming.ArrivalTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay) + ".";
            }
            int silver = buyer.StoreCountOf(EconomyThingDefOf.Silver);
            if (silver <= 0) return null;
            if (!MetalImport.CanTrade()) return "The town has " + Int(silver) + " silver, but no pack animals to bring grain from its neighbours.";
            SimWorld.World.World? world = Find.World;
            if (world != null && CheapestSeller(world, buyer, out _, out _) == null)
            {
                return "The town has " + Int(silver) + " silver, but no neighbour at peace with it and a road to it has grain to spare.";
            }
            return null;
        }

        // -----------------------------------------------------------------------------------------------
        // The letters.
        // -----------------------------------------------------------------------------------------------

        private static void SendOrderLetter(Settlement buyer, Settlement seller, GrainShipment s, float burnPerDay)
        {
            string days = FoodForecast.Days(s.Nutrition / burnPerDay);
            string due = FoodForecast.AboutDays((s.ArrivalTick - s.OrderTick) / (float)GenDate.TicksPerDay);
            string text = buyer.name + " has sent to " + seller.name + " for grain, and paid " + Int(s.SilverPaid)
                + " silver at the dearth price for " + days + " of food. The carts are due in " + due
                + ". Until they come, the town has only what it has.";
            Find.LetterStack?.ReceiveLetter("Grain bought: " + buyer.name, text, LetterDefOf.NeutralEvent);
            Find.Storyteller?.RecordChronicle("Dearth: " + buyer.name + " bought " + days + " of grain from " + seller.name
                + " for " + Int(s.SilverPaid) + " silver.");
        }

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
