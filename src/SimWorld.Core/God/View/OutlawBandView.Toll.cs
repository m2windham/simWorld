using System.Globalization;

using SimWorld.Director;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.God.View
{
    /// <summary>What the toll comes to for this town (<see cref="OutlawTollInKind"/>): the silver it would pay, and the
    /// food it would pay for the silver it is short.</summary>
    public sealed partial class OutlawBandView
    {
        /// <summary>Silver the town would pay now: all it holds, up to <see cref="Toll"/>.</summary>
        public int TollSilver { get; private set; }

        /// <summary>Days of one person's food the town would pay for the silver it is short; 0 when its silver covers
        /// the toll.</summary>
        public int TollFoodDays { get; private set; }

        /// <summary>Days of one person's food the town can spare above its reserve; only read when it is short of silver.</summary>
        public int SpareFoodDays { get; private set; }

        /// <summary>The toll in words: "240 silver", or "120 silver and about 40 days of one person's food".</summary>
        public string TollWords { get; private set; } = "";

        private void AttachToll(CoreSettlement town)
        {
            OutlawTollInKind.Split split = OutlawDealings.TollSplit(town);
            TollSilver = split.Silver;
            TollFoodDays = split.FoodDays;
            SpareFoodDays = split.SpareDays;
            TollWords = Toll > 0 ? OutlawTollInKind.Words(split) : Toll.ToString(CultureInfo.InvariantCulture) + " silver";
        }
    }
}
