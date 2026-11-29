namespace SimWorld.Building
{
    /// <summary>XML-Class-only distinction from <see cref="CompPowerTrader"/> so content reads clearly
    /// (RimWorld: <c>RimWorld.CompProperties_Power</c> again, same story as <see cref="CompProperties_PowerTrader"/>).</summary>
    public class CompProperties_PowerPlant : CompProperties_PowerTrader
    {
        public CompProperties_PowerPlant()
        {
            compClass = typeof(CompPowerPlant);
        }
    }

    /// <summary>
    /// A power producer (RimWorld: <c>RimWorld.CompPowerPlant : CompPowerTrader</c>). It makes its rated output
    /// only while it can (RimWorld: <c>CompPowerPlant.UpdateDesiredPowerOutput</c>): a sibling
    /// <see cref="CompRefuelable"/> with an empty tank, or a <see cref="CompFlickable"/> switched off, and it makes
    /// nothing. Breakdowns (<c>CompBreakdownable</c>) are not ported. The fuel itself burns in the refuelable's own
    /// tick, which RimWorld also stops while the switch is off (the wood-fired generator's wiki page: "in the off
    /// state it will neither consume fuel nor produce power").
    /// <para/>
    /// Before the power lane it had no fuel at all: the wood-fired generator gave 3400 W forever from nothing.
    /// </summary>
    public class CompPowerPlant : CompPowerTrader
    {
        public override float DesiredPowerOutput
        {
            get
            {
                if (!FlickUtility.WantsToBeOn(parent)) return 0f;
                CompRefuelable? fuel = parent.GetComp<CompRefuelable>();
                if (fuel != null && !fuel.HasFuel) return 0f;
                return RatedOutput;
            }
            set { }
        }

        /// <summary>What this plant makes when it runs: its authored consumption, sign flipped.</summary>
        protected virtual float RatedOutput => -BasePowerConsumption;
    }
}
