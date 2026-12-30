using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// Grain a hungry town has bought from a neighbour and is waiting on: what is coming, from whom, what it cost,
    /// and when the carts are due (<see cref="GrainPurchase"/>, backlog 122).
    ///
    /// <para/><b>Why a world object.</b> A load on the road is state that has to survive a save, and the world's
    /// own object list is already saved whole. Kept there, the shipment needs no field on a shared manager and no
    /// line in anybody's <c>ExposeData</c>: it is saved because it exists, exactly as a visiting
    /// <see cref="TraderCaravan"/> is. It stands on the buyer's tile, its destination.
    ///
    /// <para/><b>Kept after it arrives</b>, marked <see cref="Delivered"/>, until its seller's selling window has
    /// passed (<see cref="GrainPurchaseTuning.SellingWindowDays"/>): what a neighbour has already sold in the
    /// window is read off the shipments still on the list, so a neighbour cannot sell the same season's surplus
    /// twice. Then <see cref="GrainPurchase.DeliverAndPrune"/> drops it.
    /// </summary>
    public sealed class GrainShipment : WorldObject
    {
        private int supplierTile = -1;
        private string supplierName = "";
        private List<ThingDef> foodDefs = new List<ThingDef>();
        private List<int> foodCounts = new List<int>();
        private float fromSurplus;
        private int silverPaid;
        private List<ThingDef> goodsDefs = new List<ThingDef>();
        private List<int> goodsCounts = new List<int>();
        private float goodsValue;
        private int orderTick;
        private int arrivalTick;
        private bool delivered;
        private bool routine;

        /// <summary>For Scribe's deep-load construction.</summary>
        public GrainShipment()
        {
        }

        public GrainShipment(WorldObjectDef def, int buyerTile, Faction? buyerFaction, Settlement supplier,
            int orderTick, int arrivalTick, int silverPaid, float fromSurplus)
            : base(def, buyerTile, buyerFaction)
        {
            if (supplier == null) throw new ArgumentNullException(nameof(supplier));
            supplierTile = supplier.tile;
            supplierName = supplier.name ?? "";
            this.orderTick = orderTick;
            this.arrivalTick = arrivalTick;
            this.silverPaid = silverPaid;
            this.fromSurplus = fromSurplus;
        }

        /// <summary>The buying town's tile (the shipment's own).</summary>
        public int BuyerTile => tile;

        /// <summary>The selling settlement's tile.</summary>
        public int SupplierTile => supplierTile;

        /// <summary>The seller's name as it was when the grain was bought, for the letters.</summary>
        public string SupplierName => supplierName;

        /// <summary>Tick the grain was bought and paid for.</summary>
        public int OrderTick => orderTick;

        /// <summary>Tick the carts reach the buyer.</summary>
        public int ArrivalTick => arrivalTick;

        /// <summary>Silver the buyer paid, at the order.</summary>
        public int SilverPaid => silverPaid;

        /// <summary>Goods the buyer paid in kind when its silver did not cover the load, by kind
        /// (<see cref="GrainPurchase"/>: a council short of coin sold its goods to the seller).</summary>
        public IEnumerable<(ThingDef def, int count)> GoodsPaid
        {
            get
            {
                for (int i = 0; i < goodsDefs.Count && i < goodsCounts.Count; i++)
                {
                    if (goodsCounts[i] > 0) yield return (goodsDefs[i], goodsCounts[i]);
                }
            }
        }

        /// <summary>What the seller took <see cref="GoodsPaid"/> for, in silver: its own buy price for them.</summary>
        public float GoodsValue => goodsValue;

        /// <summary>Records <paramref name="count"/> of <paramref name="def"/> paid in kind, worth
        /// <paramref name="value"/> silver to the seller.</summary>
        public void AddGoodsPaid(ThingDef def, int count, float value)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count <= 0) return;
            int i = goodsDefs.IndexOf(def);
            if (i >= 0) goodsCounts[i] += count;
            else
            {
                goodsDefs.Add(def);
                goodsCounts.Add(count);
            }
            goodsValue += Math.Max(0f, value);
        }

        /// <summary>Nutrition of this load the seller's fields grew for it beyond its own eating (as against grain
        /// out of its barns): what counts against its <see cref="GrainPurchase.SurplusForSale"/> in the window.</summary>
        public float FromSurplus => fromSurplus;

        /// <summary>Whether the carts have come in.</summary>
        public bool Delivered => delivered;

        /// <summary>Whether this load is a market-fed town's routine top-up (<see cref="GrainPurchase.MarketAge"/>)
        /// rather than grain bought in a dearth: it comes in without a letter.</summary>
        public bool Routine
        {
            get => routine;
            internal set => routine = value;
        }

        /// <summary>The load, by food.</summary>
        public IEnumerable<(ThingDef def, int count)> Load
        {
            get
            {
                for (int i = 0; i < foodDefs.Count && i < foodCounts.Count; i++)
                {
                    if (foodCounts[i] > 0) yield return (foodDefs[i], foodCounts[i]);
                }
            }
        }

        /// <summary>Nutrition in the load.</summary>
        public float Nutrition
        {
            get
            {
                float total = 0f;
                foreach ((ThingDef def, int count) in Load) total += (def.ingestible?.nutrition ?? 0f) * count;
                return total;
            }
        }

        /// <summary>Adds <paramref name="count"/> of <paramref name="def"/> to the load.</summary>
        public void AddFood(ThingDef def, int count)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count <= 0) return;
            int i = foodDefs.IndexOf(def);
            if (i >= 0) foodCounts[i] += count;
            else
            {
                foodDefs.Add(def);
                foodCounts.Add(count);
            }
        }

        /// <summary>Puts the load into <paramref name="buyer"/>'s stores and marks the shipment delivered. Once only.</summary>
        internal bool DeliverTo(Settlement buyer)
        {
            if (buyer == null) throw new ArgumentNullException(nameof(buyer));
            if (delivered) return false;
            foreach ((ThingDef def, int count) in Load) buyer.AddStore(def, count);
            delivered = true;
            return true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref supplierTile, "supplierTile", -1);
            string? n = supplierName;
            Scribe_Values.Look(ref n, "supplierName");
            supplierName = n ?? "";
            List<ThingDef>? defs = foodDefs;
            Scribe_Collections.Look(ref defs, "foodDefs", LookMode.Def);
            foodDefs = defs ?? new List<ThingDef>();
            List<int>? counts = foodCounts;
            Scribe_Collections.Look(ref counts, "foodCounts", LookMode.Value);
            foodCounts = counts ?? new List<int>();
            while (foodDefs.Count > foodCounts.Count) foodDefs.RemoveAt(foodDefs.Count - 1);
            while (foodCounts.Count > foodDefs.Count) foodCounts.RemoveAt(foodCounts.Count - 1);
            Scribe_Values.Look(ref fromSurplus, "fromSurplus");
            Scribe_Values.Look(ref silverPaid, "silverPaid");
            List<ThingDef>? gDefs = goodsDefs;
            Scribe_Collections.Look(ref gDefs, "goodsDefs", LookMode.Def);
            goodsDefs = gDefs ?? new List<ThingDef>();
            List<int>? gCounts = goodsCounts;
            Scribe_Collections.Look(ref gCounts, "goodsCounts", LookMode.Value);
            goodsCounts = gCounts ?? new List<int>();
            while (goodsDefs.Count > goodsCounts.Count) goodsDefs.RemoveAt(goodsDefs.Count - 1);
            while (goodsCounts.Count > goodsDefs.Count) goodsCounts.RemoveAt(goodsCounts.Count - 1);
            Scribe_Values.Look(ref goodsValue, "goodsValue");
            Scribe_Values.Look(ref orderTick, "orderTick");
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
            Scribe_Values.Look(ref delivered, "delivered");
            Scribe_Values.Look(ref routine, "routine");
        }

        public override string ToString() => "GrainShipment@" + tile + "<-" + supplierTile;
    }
}
