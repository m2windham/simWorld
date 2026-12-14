using System;
using System.Collections.Generic;

using SimWorld.Caravans;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>The numbers <see cref="PaymentInKind"/> runs on. Neither is RimWorld's; each is pinned by behaviour in
    /// <c>PaymentInKindTests</c>, not by its value.</summary>
    public static class PaymentInKindTuning
    {
        /// <summary>
        /// The least share of a good's price a seller must still get for it once it has paid to cart it home, or it
        /// will not take the good at all. A third: under that, the carts, the drivers and the days on the road are
        /// most of what the good is worth, and a seller would rather have nothing than a yard of stone it must move.
        /// Judgement, not sourced; it is what makes a bulk good "only at a deep discount, only from near
        /// neighbours".
        /// </summary>
        public const float LeastNetShare = 1f / 3f;

        /// <summary>
        /// Malnutrition at which a town is in its last extremity and gives up what it kept back for its own use: the
        /// content's "severe" stage (<c>Hediffs_Global_Misc.xml</c>), from which, at the 0.113 a day it builds while
        /// starving, a person is three or four days from death. Before that the town goes hungry and keeps its tin.
        /// </summary>
        public const float LastExtremitySeverity = 0.6f;

        /// <summary>
        /// The share of its own price it costs to cart grain one day down a road: a twenty-fifth. Recalled, not
        /// checked from here: by ox cart, at some twelve miles a day, grain doubled in price over some three hundred
        /// miles, twenty-five days of road (the reading of Diocletian's price edict that A. H. M. Jones made famous).
        /// A good <see cref="CartageDef.bulk"/> times bulkier loses that many times as much: building stone, at 25,
        /// its whole price in a day's road, as it doubled in a dozen miles in Salzman's building accounts.
        ///
        /// <para/>Why not the road's trade premium (<see cref="TradeRouteUtility.RoutePremiumPerMovementCost"/>), as
        /// first written: that premium is 18% of the price a day's road, a merchant's whole markup for the journey
        /// and four and a half times grain's carting, so with bulk on top stone and logs lost their price in a fifth
        /// of a day and were refused from about three hours' road (2.7 movement). A town paid for ore in timber
        /// half a day off (seed 102's only neighbour, 8.6 movement) was turned away, which no forest town would have
        /// been. Pinned by behaviour in <c>PaymentInKindTests</c> and <c>TimberPaymentTests</c>.
        /// </summary>
        public const float GrainCartingPerDay = 1f / 25f;
    }

    /// <summary>
    /// <b>What a town pays a neighbour with in kind, and what it keeps back</b>, when its silver will not cover a
    /// purchase (<see cref="GrainPurchase"/>). Two questions, each the other side's:
    ///
    /// <para/><b>What the seller will take, and at what.</b> A neighbour selling grain in a famine takes what it can
    /// carry home and use or sell on: metal, tools, cloth, hides, worked goods, which are worth far more than their
    /// weight and ride home in the carts that brought the grain. A good that is heavy and cheap (building stone, raw
    /// coal, logs, ore; <see cref="CartageDef"/>) needs carts of its own, and the carting eats its worth: the seller
    /// takes it at its price less the carting (<see cref="Price"/>), and not at all once the carting would leave it
    /// under <see cref="PaymentInKindTuning.LeastNetShare"/> of its price. So a neighbour next door takes stone at a
    /// discount, and one a day's journey off takes none. The carting is what carting grain costs a day
    /// (<see cref="PaymentInKindTuning.GrainCartingPerDay"/>), times the days of road at a caravan's pace (by water
    /// as far as the town's sea lanes reach, which is why timber went far only by ship), times the good's bulk
    /// against grain, times what the era's paths do to the cost of a haul (<see cref="God.EraPaths.ImportCostFactor"/>):
    /// the canals that made coal worth moving are what let a neighbour take it.
    ///
    /// <para/><b>How much of it the seller takes: the back load.</b> A grain seller takes a bulky good only as far as
    /// the carts that brought the grain can carry it home (<see cref="GrainCartRoom"/>, <see cref="RoomPerUnit"/>,
    /// <see cref="Fits"/>). A farming village does not send a second train of carts for a famine town's stone; it
    /// loads what its own empty carts will hold, as much as its own building or a sale on will use. Bulk being what
    /// it is, a cart of grain comes home with a twenty-fifth of its worth in stone, so stone pays a little toward a
    /// load and never for a load on its own (2,245 limestone blocks bought fifteen days of grain for five people from
    /// a neighbour next door before this cap; with 100 silver beside them, two now go, for about a silver).
    ///
    /// <para/><b>One price for a log.</b> The same <see cref="Price"/> values the timber a town pays a neighbour for
    /// ore (<see cref="TimberPayment"/>), over the same road: overland, timber stayed local, and a log a day off is
    /// worth nothing to a buyer who must cart it. There the buyer's own pack train carries the logs out, so no back
    /// load caps it; the carting is charged in the price. A caravan at the town's gate
    /// (<see cref="CaravanOreTrade"/>) has no road to cart them down and takes them at its own price, up to its pack
    /// room.
    ///
    /// <para/><b>What the buyer keeps back.</b> A town in dearth sells what it can spare and keeps what its next step
    /// needs (<see cref="KeptBack"/>): the store of metal it keeps in use and in hand (<see cref="MetalStore"/>), the
    /// metal its age asks for in the making (the prospectors' reserve of every input to a smelting it knows,
    /// <see cref="AI.ProspectingTuning.ReserveBatches"/>: the tin and copper of its bronze), the woodpile its fires
    /// and sites are kept for (<see cref="TimberPayment.Spare"/>), and the coal its burners keep a season of
    /// (<see cref="SettlementFuelStock.MinedFuelWanted"/>). Those go only in its last extremity
    /// (<see cref="InLastExtremity"/>), after everything else.
    ///
    /// <para/><b>The problem.</b> The Dec 14 builder run on seed 99: a town of 42 in the Agrarian age, with copper
    /// found and bronze learned, paid for a day of grain with 159 silver, 374 coal, 8 tin and 4 knives (day 171), and
    /// for less than a day with 200 limestone blocks, 200 sandstone blocks and 92 granite blocks (day 179). It sold
    /// the tin its bronze needed, and its neighbour, a day's journey off, carted home some five hundred blocks of
    /// stone for less than a day's grain.
    ///
    /// <para/><b>Real-life analogue.</b> Famine sales in history went the way of worth against weight: plate, pewter,
    /// tools, cloth, cattle went to buy corn, and the corn dealers of the 1590s and the 1690s took them; nobody took a
    /// town's building stone or its coal heap. Overland carting doubled the price of stone in a dozen miles and of
    /// grain in some three hundred. And a household sold its seed corn, its plough team and its tools last, when
    /// there was nothing else.
    ///
    /// <para/>Stateless; nothing here draws from <see cref="Sim.Rand"/>. Translation, recorded in
    /// <c>docs/status.json</c> (economy): RimWorld's trader takes anything at its price.
    /// </summary>
    public static class PaymentInKind
    {
        [ThreadStatic] private static Dictionary<ThingDef, float>? bulkByThing;
        [ThreadStatic] private static DefDatabase? bulkFrom;

        /// <summary>How bulky <paramref name="def"/> is for its worth against grain (<see cref="CartageDef.bulk"/>); 0
        /// for a good no cartage names, which rides home with the grain carts.</summary>
        public static float BulkOf(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (bulkByThing == null || !ReferenceEquals(bulkFrom, DefDatabase.Global))
            {
                var map = new Dictionary<ThingDef, float>();
                IReadOnlyList<CartageDef> all = DefDatabase<CartageDef>.AllDefsListForReading;
                IReadOnlyList<ThingDef> things = DefDatabase<ThingDef>.AllDefsListForReading;
                for (int i = 0; i < all.Count; i++)
                {
                    CartageDef c = all[i];
                    for (int t = 0; t < c.things.Count; t++) map[c.things[t]] = Math.Max(c.bulk, map.TryGetValue(c.things[t], out float b) ? b : 0f);
                    if (c.thingCategories.Count == 0) continue;
                    for (int t = 0; t < things.Count; t++)
                    {
                        List<ThingCategoryDef>? cats = things[t].thingCategories;
                        if (cats == null) continue;
                        for (int k = 0; k < cats.Count; k++)
                        {
                            if (!c.thingCategories.Contains(cats[k])) continue;
                            map[things[t]] = Math.Max(c.bulk, map.TryGetValue(things[t], out float b) ? b : 0f);
                        }
                    }
                }
                bulkByThing = map;
                bulkFrom = DefDatabase.Global;
            }
            return bulkByThing.TryGetValue(def, out float bulk) ? bulk : 0f;
        }

        /// <summary>Whether <paramref name="def"/> is heavy and cheap: it needs carts of its own.</summary>
        public static bool IsBulk(ThingDef def) => BulkOf(def) > 0f;

        /// <summary>
        /// What a seller at the far end of <paramref name="route"/> gives for one <paramref name="def"/> in kind: what
        /// a buyer gives for it (<see cref="TradeUtility.GetPricePlayerSell"/>, under its value, as goods sold in a
        /// hurry fetched), less carting it home when it is bulky (<see cref="BulkOf"/>); 0 when the carting would leave
        /// the seller under <see cref="PaymentInKindTuning.LeastNetShare"/> of that, for it will not take it. With no
        /// route known (<paramref name="route"/> null), a bulky good is valued at nothing, since no seller is known to
        /// be near enough to want it.
        /// </summary>
        public static float Price(ThingDef def, TradeRouteAccess? route)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            float price = TradeUtility.GetPricePlayerSell(def);
            if (price <= 0f) return 0f;
            float share = NetShare(def, route);
            return share > 0f ? price * share : 0f;
        }

        /// <summary>The share of its price a seller over <paramref name="route"/> keeps of <paramref name="def"/> once it
        /// has carted it home: 1 for a good that rides with the grain, 0 for one the seller will not take.</summary>
        public static float NetShare(ThingDef def, TradeRouteAccess? route)
        {
            float bulk = BulkOf(def);
            if (bulk <= 0f) return 1f;
            if (route == null || !route.Value.HasRoute) return 0f;
            float days = Math.Max(0f, route.Value.RouteCost) * CaravanTicksPerMoveUtility.DefaultTicksPerMove / GenDate.TicksPerDay;
            float carting = days * PaymentInKindTuning.GrainCartingPerDay * bulk * (Find.God?.EraPaths.ImportCostFactor ?? 1f);
            float net = 1f - carting;
            return net >= PaymentInKindTuning.LeastNetShare - 0.0001f ? net : 0f;
        }

        /// <summary>
        /// The cart room one <paramref name="def"/> takes, in silver's worth of grain: its market value times its bulk
        /// against grain (<see cref="BulkOf"/>, never under grain's own 1). A cart that holds a hundred silver of grain
        /// holds a hundred of this. The game carries no weights, so room is reckoned from what
        /// <see cref="CartageDef.bulk"/> already says: carting a silver's worth of building stone costs what carting
        /// twenty-five silver's worth of grain does, because the stone fills twenty-five times the cart.
        /// </summary>
        public static float RoomPerUnit(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return TradeUtility.BaseMarketValue(def) * Math.Max(1f, BulkOf(def));
        }

        /// <summary>The cart room, in silver's worth of grain (<see cref="RoomPerUnit"/>), of the carts that bring
        /// <paramref name="nutrition"/> of grain: the subsistence grain's market value for that much nutrition. Food is
        /// near enough the same weight for its nutrition whatever it is, so the grain stands for all of it. 0 with no
        /// grain known.</summary>
        public static float GrainCartRoom(float nutrition)
        {
            if (nutrition <= 0f) return 0f;
            ThingDef? grain = SettlementSubsistence.SubsistenceFoodDef();
            if (grain?.ingestible == null || grain.ingestible.nutrition <= 0f) return 0f;
            return nutrition / grain.ingestible.nutrition * TradeUtility.BaseMarketValue(grain);
        }

        /// <summary>How many <paramref name="def"/> fit in <paramref name="room"/> of cart room
        /// (<see cref="RoomPerUnit"/>).</summary>
        public static int Fits(ThingDef def, float room)
        {
            if (room <= 0f) return 0;
            float per = RoomPerUnit(def);
            if (per <= 0f || float.IsPositiveInfinity(room)) return int.MaxValue;
            double fit = Math.Floor(room / per + 0.0001);
            return fit >= int.MaxValue ? int.MaxValue : (int)fit;
        }

        /// <summary>
        /// Units of each good <paramref name="settlement"/> keeps back for its own next step and sells only in its last
        /// extremity: its metal store (<see cref="MetalStore.Target"/>); the prospectors' reserve
        /// (<see cref="AI.ProspectingTuning.ReserveBatches"/> batches) of every input to a smelting it knows now (tin
        /// and copper for its bronze, ore for its iron); the logs its woodpile is kept for (all in the ledger but
        /// <see cref="TimberPayment.Spare"/>); and the coal its burners keep a season of
        /// (<see cref="SettlementFuelStock.MinedFuelWanted"/>). Where two of those keep the same good, the larger
        /// stands. Empty without a map: none of it can be read.
        /// </summary>
        public static Dictionary<ThingDef, int> KeptBack(Settlement settlement, Map.Map? map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            var keep = new Dictionary<ThingDef, int>();
            if (map == null) return keep;

            foreach (ThingDef metal in MetalStore.Kept(map)) Keep(keep, metal, MetalStore.Target(map, metal));

            IReadOnlyList<RecipeDef> recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
            for (int r = 0; r < recipes.Count; r++)
            {
                RecipeDef recipe = recipes[r];
                if (!MaterialLadder.IsMetallurgy(recipe) || !recipe.AvailableNow || recipe.ingredients == null) continue;
                foreach (IngredientCount ingredient in recipe.ingredients)
                {
                    ThingDef? input = Guild.FixedDefOf(ingredient);
                    if (input == null) continue;
                    Keep(keep, input, (int)Math.Ceiling(ingredient.count) * AI.ProspectingTuning.ReserveBatches);
                }
            }

            ThingDef wood = StuffDefOf.WoodLog;
            Keep(keep, wood, settlement.StoreCountOf(wood) - TimberPayment.Spare(settlement, map));

            foreach (KeyValuePair<ThingDef, int> fuel in SettlementFuelStock.MinedFuelWanted(map)) Keep(keep, fuel.Key, fuel.Value);
            return keep;
        }

        private static void Keep(Dictionary<ThingDef, int> keep, ThingDef def, int units)
        {
            if (def == null || units <= 0) return;
            keep[def] = Math.Max(units, keep.TryGetValue(def, out int had) ? had : 0);
        }

        /// <summary>Whether <paramref name="settlement"/> is in its last extremity: one of its living people is
        /// malnourished to <see cref="PaymentInKindTuning.LastExtremitySeverity"/> or worse.</summary>
        public static bool InLastExtremity(Settlement settlement)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            Health.HediffDef? malnutrition = Health.HediffDefOf.Malnutrition;
            if (malnutrition == null) return false;
            IReadOnlyList<Pawns.Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawns.Pawn p = citizens[i];
                if (p == null || p.Dead) continue;
                Health.Hediff? h = p.health?.hediffSet?.GetFirstHediffOfDef(malnutrition);
                if (h != null && h.Severity >= PaymentInKindTuning.LastExtremitySeverity) return true;
            }
            return false;
        }
    }
}
