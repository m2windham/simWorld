using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Quests;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A tribute asks what the town could bear and is paid in what the town has (<see cref="TributeBurden"/>,
    /// backlog 16). Seed 101 was asked 255 silver on day 1 when everything it owned was worth 260, and a town
    /// that never traded had no silver to pay with at all, so every demand ended in the reprisal.
    ///
    /// <para/>Figures are read off <see cref="TributeBurden"/> and the defs' own market values, never a tuned
    /// literal.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeBurdenTests : ContentTestBase
    {
        public TributeBurdenTests(CoreContentFixture content) : base(content) { }

        private static ThingDef Silver => EconomyThingDefOf.Silver;
        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);
        private static float Value(string name) => TradeUtility.BaseMarketValue(Def(name));

        private static Settlement Seat() => new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);

        [Fact]
        public void A_demand_is_held_to_a_share_of_what_the_stores_could_hand_over()
        {
            const float payable = 260f; // seed 101 on day 1
            float points = 170f;        // a band of twenty
            float factor = 1.5f;        // a rival somewhat stronger

            float demand = TributeBurden.Demand(points, factor, payable);

            Assert.Equal(TributeBurden.Ceiling(payable, factor), demand);
            Assert.True(demand < payable * 0.25f, "a demand must leave the town most of what it has");
            Assert.True(demand < points * factor);
        }

        [Fact]
        public void A_rich_town_is_never_asked_more_than_the_threat_figure()
        {
            float demand = TributeBurden.Demand(100f, 1f, 1_000_000f);
            Assert.Equal(100f, demand);
        }

        [Fact]
        public void A_stronger_demander_asks_a_larger_share()
        {
            Assert.True(TributeBurden.Ceiling(1000f, 1.5f) > TributeBurden.Ceiling(1000f, 0.5f));
        }

        [Fact]
        public void A_town_with_nothing_to_hand_over_is_asked_nothing()
        {
            Assert.Equal(0f, TributeBurden.Demand(500f, 1.5f, 0f));
            Assert.Equal(0f, TributeBurden.PayableValue(Seat()));
            Assert.Equal(0f, TributeBurden.PayableValue(null));
        }

        [Fact]
        public void Bulk_goods_are_neither_counted_nor_taken()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("WoodLog"), 500);
            Assert.False(TributeBurden.Payable(Def("WoodLog")));
            Assert.Equal(0f, TributeBurden.PayableValue(seat));
            Assert.Equal(0, TributeBurden.TryHandOver(seat, 1).Total);
            Assert.Equal(500, seat.StoreCountOf(Def("WoodLog")));
        }

        [Fact]
        public void Silver_is_handed_over_first()
        {
            Settlement seat = Seat();
            seat.AddStore(Silver, 100);
            seat.AddStore(Def("Cloth"), 50);

            TributeHandOver paid = TributeBurden.TryHandOver(seat, 60);

            Assert.Equal(60, paid.Silver);
            Assert.Equal(0, paid.GoodsValue);
            Assert.Equal(40, seat.StoreCountOf(Silver));
            Assert.Equal(50, seat.StoreCountOf(Def("Cloth")));
            Assert.Equal("60 silver", paid.Description);
        }

        [Fact]
        public void A_town_without_silver_pays_in_goods_a_like_share_of_each()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("RawRice"), 400);
            seat.AddStore(Def("Cloth"), 100);
            float before = TributeBurden.PayableValue(seat);
            int owed = (int)(before * 0.2f);

            TributeHandOver paid = TributeBurden.TryHandOver(seat, owed);

            Assert.Equal(0, paid.Silver);
            Assert.True(paid.Total >= owed, "the collector is never short");
            Assert.True(paid.Total <= owed + Value("Cloth") + Value("RawRice"), "and takes at most one unit over of each");
            int rice = 400 - seat.StoreCountOf(Def("RawRice"));
            int cloth = 100 - seat.StoreCountOf(Def("Cloth"));
            Assert.True(rice > 0 && cloth > 0, "a like share of each good, not one good emptied");
            float riceShare = rice / 400f, clothShare = cloth / 100f;
            Assert.InRange(riceShare - clothShare, -0.05f, 0.05f);
            Assert.Contains("rice", paid.Description, System.StringComparison.OrdinalIgnoreCase);
            Assert.Equal(before - paid.GoodsValue, TributeBurden.PayableValue(seat), 0);
        }

        [Fact]
        public void Nothing_moves_when_the_stores_cannot_cover_the_whole()
        {
            Settlement seat = Seat();
            seat.AddStore(Silver, 30);
            seat.AddStore(Def("Cloth"), 2);
            int all = (int)TributeBurden.PayableValue(seat);

            TributeHandOver paid = TributeBurden.TryHandOver(seat, all + 1);

            Assert.Equal(0, paid.Total);
            Assert.Equal("", paid.Description ?? "");
            Assert.Equal(30, seat.StoreCountOf(Silver));
            Assert.Equal(2, seat.StoreCountOf(Def("Cloth")));
        }

        [Fact]
        public void Handing_over_is_deterministic()
        {
            string Run()
            {
                Settlement seat = Seat();
                seat.AddStore(Silver, 7);
                seat.AddStore(Def("RawRice"), 333);
                seat.AddStore(Def("Cloth"), 41);
                TributeHandOver paid = TributeBurden.TryHandOver(seat, 150);
                return paid.Description + "|" + string.Join(",", seat.Stores.OrderBy(e => e.Key.defName).Select(e => e.Key.defName + "=" + e.Value));
            }
            Assert.Equal(Run(), Run());
        }
    }
}
