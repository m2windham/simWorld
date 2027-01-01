using System.Collections.Generic;

using SimWorld.Economy;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// The market family's buildings (buildings lane B5, <c>simworld/backlog.md</c> items 138-147): the market place
    /// and the market hall (<c>Plans_Market.xml</c>), and what a market does for the trade that comes to a town.
    ///
    /// <para/><b>What a market does.</b> A caravan that calls at a town with a finished market stays longer
    /// (<see cref="StayFactor"/>): a quarter longer for a market place, half as long again for a market hall. That is
    /// the history: a chartered market day fixed when merchants could sell, a fair ran for days, and a covered hall
    /// with lock-up stalls (the macellum, the medieval market hall, the fondaco where foreign merchants lodged with
    /// their goods) let them stay and sell out rather than move on. The effect is read from state that already exists
    /// (a finished building on the map) and applied to the one roll that already decides the stay
    /// (<see cref="TraderArrival.Land"/>), so it costs no random draw and changes nothing else about a caravan.
    /// Whether caravans come more often is the storyteller's, and is left alone.
    /// </summary>
    public static class MarketBuildings
    {
        /// <summary>The family every market form belongs to.</summary>
        public const string Family = "Market";

        /// <summary>How much longer a caravan stays for each rung of the market standing: a quarter for the market
        /// place, a half for the market hall. The port's own figure (UNSOURCED), pinned by tests as an ordering and a
        /// bound, not as the literal.</summary>
        public const float StayGainPerRung = 0.25f;

        /// <summary>No market makes a stay more than this many times as long: a market holds traders a little longer,
        /// it does not keep them.</summary>
        public const float MaxStayFactor = 1.5f;

        /// <summary>A town this size is a market town whether or not a caravan has come yet (the size
        /// <see cref="BuildingPlanDef.minPopulation"/> records as a market town).</summary>
        public const int MarketTownSize = 40;

        /// <summary>The newest finished market standing in <paramref name="map"/>'s town, or null.</summary>
        public static PublicBuilding? FinishedMarket(Map.Map? map)
        {
            if (map == null) return null;
            PublicBuilding? best = null;
            IReadOnlyList<PublicBuilding> all = CivicWorksInitiative.On(map);
            for (int i = 0; i < all.Count; i++)
            {
                PublicBuilding b = all[i];
                if (b.def.family != Family || !b.IsComplete || b.beingDemolished) continue;
                if (best == null || b.def.rung > best.def.rung) best = b;
            }
            return best;
        }

        /// <summary>How many times as long a caravan stays at <paramref name="host"/>: 1 with no finished market,
        /// more for each rung of the one that stands, never past <see cref="MaxStayFactor"/>.</summary>
        public static float StayFactor(Settlement? host)
        {
            PublicBuilding? market = FinishedMarket(host?.InteriorMap);
            if (market == null) return 1f;
            float factor = 1f + StayGainPerRung * market.def.rung;
            return factor > MaxStayFactor ? MaxStayFactor : factor;
        }

        /// <summary>A stay of <paramref name="ticks"/> at <paramref name="host"/>, lengthened by its market
        /// (<see cref="StayFactor"/>). At least one tick.</summary>
        public static int StayTicks(Settlement? host, int ticks)
        {
            int scaled = (int)(ticks * StayFactor(host));
            return scaled < 1 ? 1 : scaled;
        }
    }

    /// <summary>
    /// Whether the town wants a market (buildings lane B5): once a caravan has come to it, or once it is a market
    /// town (<see cref="MarketBuildings.MarketTownSize"/> living people) whether or not one has.
    ///
    /// <para/><b>Real-world reason.</b> Markets grew where trade came: the merchants' quarter outside a Near Eastern
    /// city gate, the fairs at river crossings and pilgrim towns. And every town big enough to be a market town held
    /// a market, for its own farmers if nobody else: the weekly market of the medieval charter towns. The caravan
    /// read is <see cref="TraderArrival.At"/>: a caravan standing at the town now. The sim keeps no record of caravans
    /// that have left (<see cref="TraderArrival.PruneDeparted"/>), and the daily pass runs while one stays (a stay is
    /// at least a day), so a town a caravan has called at notices it.
    /// </summary>
    public sealed class PlanWantWorker_Traders : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            if (TraderArrival.At(settlement.tile) != null) return true;
            int living = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) living++;
            }
            return living >= MarketBuildings.MarketTownSize;
        }
    }

    /// <summary>
    /// Keeps a market place open to the sky (buildings lane B5): the yard and its wall are painted no-roof, the way a player
    /// marks ground to stay open (<see cref="AutoBuildRoofAreaSetter"/> never marks a no-roof cell), and a roof the
    /// builders raised over it before the walls were noted finished is lifted. A market place is a square with a wall
    /// round it, not a hall. Places no blueprint, so it returns 0; draws nothing from <c>Rand</c>.
    /// </summary>
    public sealed class PlanFitOutWorker_OpenYard : PlanFitOutWorker
    {
        public override int FitOut(Settlement settlement, Map.Map map, PublicBuilding building)
        {
            foreach (IntVec3 c in building.footprint.Cells)
            {
                if (!GenGrid.InBounds(c, map)) continue;
                map.areaManager.NoRoof[c] = true;
                map.areaManager.BuildRoof[c] = false;
                if (map.roofGrid.RoofAt(c) is RoofDef roof && !roof.isNatural) map.roofGrid.SetRoof(c, null);
            }
            return 0;
        }
    }
}
