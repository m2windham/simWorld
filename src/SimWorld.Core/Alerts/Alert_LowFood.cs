using System;
using System.Globalization;

using SimWorld.AI;

namespace SimWorld.Alerts
{
    /// <summary>
    /// "Low food" (RimWorld: <c>RimWorld.Alert_LowFood</c>): the map holds less than
    /// <see cref="NutritionThresholdPerColonist"/> nutrition per colonist.
    ///
    /// <para/>RimWorld reads <c>map.resourceCounter.TotalHumanEdibleNutrition</c>. This port has no resource
    /// counter; the figure here is <see cref="HuntingInitiative.NutritionAvailable"/>, everything edible
    /// lying on the map plus what the settlement's stores hold, the same number the hunters and the stock
    /// initiative gate on (<see cref="HuntingInitiative.ShortOfFood(World.Settlement?, Map.Map)"/>), so the
    /// alert and the settlement's own reaction to hunger cannot disagree about how much food there is. Map
    /// food alone read "Food 0" on the first screen while the stores held ten days of trail cake (play
    /// harness, seed 7, 2027-01-01). It does not separate food only an animal would eat; RimWorld's does.
    /// </summary>
    public sealed class Alert_LowFood : Alert
    {
        /// <summary>RimWorld: <c>Alert_LowFood.NutritionThresholdPerColonist</c>.</summary>
        public const float NutritionThresholdPerColonist = 4f;

        public override AlertPriority Priority => AlertPriority.High;

        public override string DefaultLabel => "Low food";

        public override AlertReport GetReport(AlertContext context)
        {
            int colonists = context.Colonists.Count;
            if (colonists == 0) return AlertReport.Inactive;
            return Nutrition(context) < NutritionThresholdPerColonist * colonists
                ? AlertReport.ActiveWithoutCulprits
                : AlertReport.Inactive;
        }

        private static float Nutrition(AlertContext context) =>
            HuntingInitiative.NutritionAvailable(HuntingInitiative.SettlementFor(context.Map), context.Map);

        public override string GetExplanation(AlertContext context, AlertReport report)
        {
            float nutrition = Nutrition(context);
            int colonists = Math.Max(1, context.Colonists.Count);
            int perHead = (int)Math.Floor(nutrition / colonists);
            return "Food " + nutrition.ToString("F0", CultureInfo.InvariantCulture) +
                " for " + colonists.ToString(CultureInfo.InvariantCulture) +
                " people (" + perHead.ToString(CultureInfo.InvariantCulture) +
                " each). Hunt, harvest, gather or trade.";
        }
    }
}
