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
        public void A_town_without_silver_pays_in_goods_close_to_the_sum_and_its_food_last()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("RawRice"), 2000);
            seat.AddStore(Def("Cloth"), 100);
            float clothValue = 100 * Value("Cloth");
            int owed = (int)(clothValue * 0.6f);

            TributeHandOver paid = TributeBurden.TryHandOver(seat, owed);

            Assert.Equal(0, paid.Silver);
            Assert.True(paid.Total >= owed, "the collector is never short");
            Assert.True(paid.Total - owed < Value("Cloth"), "and is handed no more than one unit over");
            int rice = 2000 - seat.StoreCountOf(Def("RawRice"));
            int cloth = 100 - seat.StoreCountOf(Def("Cloth"));
            Assert.True(cloth > 0);
            Assert.True(rice * Value("RawRice") < Value("Cloth"), "the town's food goes only to make up a sliver while it has cloth");

            // Asked more than the cloth is worth, the rice makes up the rest.
            Settlement second = Seat();
            second.AddStore(Def("RawRice"), 2000);
            second.AddStore(Def("Cloth"), 100);
            TributeHandOver more = TributeBurden.TryHandOver(second, (int)(clothValue + 50));
            Assert.Equal(0, second.StoreCountOf(Def("Cloth")));
            Assert.True(second.StoreCountOf(Def("RawRice")) < 2000);
            Assert.Contains("rice", more.Description, System.StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void A_small_sum_is_made_up_in_small_goods_not_a_dear_one()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("MeleeWeapon_Knife"), 3);
            seat.AddStore(Def("Cloth"), 100);
            int owed = (int)(Value("Cloth") * 4); // a few lengths of cloth, a fifth of a knife

            TributeHandOver paid = TributeBurden.TryHandOver(seat, owed);

            Assert.Equal(3, seat.StoreCountOf(Def("MeleeWeapon_Knife")));
            Assert.Equal(owed, paid.Total);
            Assert.False(paid.OverpaidForWantOfSmaller);
            Assert.DoesNotContain("knife", paid.Description);
        }

        [Fact]
        public void When_only_a_dear_good_covers_the_sum_it_goes_and_the_words_say_so()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("MeleeWeapon_Knife"), 2);
            int knife = (int)Value("MeleeWeapon_Knife");
            int owed = knife / 5; // a 6-silver tribute against a 30-silver knife (chaotic seed 99, day 362)

            string preview = TributeBurden.PreviewText(seat, owed);
            TributeHandOver paid = TributeBurden.TryHandOver(seat, owed);

            Assert.Equal(1, seat.StoreCountOf(Def("MeleeWeapon_Knife")));
            Assert.Equal(knife, paid.Total);
            Assert.True(paid.OverpaidForWantOfSmaller);
            Assert.Contains("1 knife", preview);
            Assert.Contains("nothing smaller is in store", preview);
            string receipt = TributeBurden.ReceiptText(paid.Description, owed, paid.Total);
            Assert.Contains("against the " + owed + " asked", receipt);
            Assert.Contains("nothing smaller was in store", receipt);
            Assert.Equal(paid.Description, TributeBurden.ReceiptText(paid.Description, paid.Total, paid.Total));
        }

        [Fact]
        public void One_dear_good_is_handed_over_rather_than_several_that_overshoot_further()
        {
            Settlement seat = Seat();
            seat.AddStore(Def("MeleeWeapon_Club"), 3);
            seat.AddStore(Def("Bow_Short"), 1);
            int club = (int)Value("MeleeWeapon_Club");
            int bow = (int)Value("Bow_Short");
            int owed = bow - 2; // two clubs fall short, three run well past the bow
            Assert.True(2 * club < owed && 3 * club > bow, "the case this pins: the bow alone comes closest");

            TributeHandOver paid = TributeBurden.TryHandOver(seat, owed);

            Assert.Equal(bow, paid.Total);
            Assert.Equal(0, seat.StoreCountOf(Def("Bow_Short")));
            Assert.Equal(3, seat.StoreCountOf(Def("MeleeWeapon_Club")));
        }

        [Fact]
        public void The_plan_is_what_is_handed_over_and_agrees_on_what_can_be_paid()
        {
            Settlement Stocked()
            {
                Settlement s = Seat();
                s.AddStore(Silver, 12);
                s.AddStore(Def("RawRice"), 300);
                s.AddStore(Def("Cloth"), 40);
                s.AddStore(Def("MeleeWeapon_Knife"), 2);
                return s;
            }
            int all = (int)TributeBurden.PayableValue(Stocked());
            foreach (int value in new[] { 1, 6, 13, 40, 77, all - 1, all, all + 1 })
            {
                Settlement seat = Stocked();
                TributeHandOver plan = TributeBurden.Plan(seat, value);
                Assert.Equal(TributeBurden.PayableValue(seat) >= value, plan.Covered);
                Assert.Equal(all, (int)TributeBurden.PayableValue(seat)); // planning takes nothing

                TributeHandOver paid = TributeBurden.TryHandOver(seat, value);
                Assert.Equal(plan.Covered, paid.Total > 0);
                Assert.Equal(plan.Description, paid.Description);
                Assert.Equal(plan.Total, paid.Total);
                if (!plan.Covered) continue;
                Assert.Equal(12 - plan.Silver, seat.StoreCountOf(Silver));
                foreach (var g in plan.Goods) Assert.Equal(Stocked().StoreCountOf(g.Key) - g.Value, seat.StoreCountOf(g.Key));
            }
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
