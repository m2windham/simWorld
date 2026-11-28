using SimWorld.Defs;
using SimWorld.Sim;

namespace SimWorld.Building
{
    /// <summary>
    /// Data half of <see cref="CompPowerTrader"/> (RimWorld: <c>RimWorld.CompProperties_Power</c> as a trader
    /// actually uses it — the one comp-properties class RimWorld shares between transmitter/trader/plant;
    /// this port splits transmitter's own properties out, see <see cref="CompProperties_PowerTransmitter"/>,
    /// so a non-transmitting comp's XML never has to carry a meaningless <c>basePowerConsumption</c>).
    /// </summary>
    public class CompProperties_PowerTrader : CompProperties_Power
    {
        /// <summary>
        /// Watts drawn from the net while <see cref="CompPowerTrader.PowerOn"/> — RimWorld's real convention,
        /// kept here: a <b>negative</b> value means this Thing produces that much instead of consuming it
        /// (<see cref="CompPowerPlant"/> content authors it negative). One signed field covers both, exactly
        /// like RimWorld's <c>CompPowerPlant : CompPowerTrader</c> inheritance.
        /// </summary>
        public float basePowerConsumption;

        public CompProperties_PowerTrader()
        {
            compClass = typeof(CompPowerTrader);
        }
    }

    /// <summary>
    /// A power consumer that can be switched off by the net's brownout policy (RimWorld: <c>RimWorld.CompPowerTrader</c>).
    /// A negative <see cref="CompProperties_PowerTrader.basePowerConsumption"/> makes this a producer instead —
    /// see <see cref="CompPowerPlant"/>, which is nothing more than this same comp under a distinct XML Class
    /// name for readability, matching RimWorld's own <c>CompPowerPlant : CompPowerTrader</c>.
    /// </summary>
    public class CompPowerTrader : CompPower
    {
        /// <summary>
        /// Whether this comp is actually drawing/producing right now. True by default; a consumer
        /// (<c>basePowerConsumption &gt; 0</c>) is the only kind <see cref="PowerNet.PowerNetTick"/> ever
        /// flips false, on a whole-net brownout — see that method's remarks for why that is a deliberate
        /// deviation from this module's brief, not an oversight.
        /// </summary>
        public bool powerOn = true;

        private float desiredOutput;

        public CompProperties_PowerTrader Properties => (CompProperties_PowerTrader)props;

        public float BasePowerConsumption => Properties.basePowerConsumption;

        /// <summary>Whether this trader makes power rather than drawing it: a plant authors its consumption
        /// negative.</summary>
        public bool IsProducer => BasePowerConsumption < 0f;

        /// <summary>
        /// The signed output this trader asks of its net while it is switched on (RimWorld: the
        /// <c>CompPowerTrader.PowerOutput</c> field its owner sets). A consumer starts at its full draw,
        /// <c>-basePowerConsumption</c>; its building may lower it, as the heater drops to a tenth of its draw
        /// once its room is at target (<see cref="Building_Heater"/>). A plant overrides it with what it can make
        /// now (<see cref="CompPowerPlant"/>). Not saved: RimWorld's owners set it again on their next tick.
        /// </summary>
        public virtual float DesiredPowerOutput
        {
            get => desiredOutput;
            set => desiredOutput = value;
        }

        /// <summary>Positive while producing, negative while consuming, zero while switched off or browned out
        /// (RimWorld: <c>CompPowerTrader.PowerOutput</c> read through <c>PowerOn</c>).</summary>
        public float PowerOutput => powerOn && FlickUtility.WantsToBeOn(parent) ? DesiredPowerOutput : 0f;

        /// <summary>Whether this trader is drawing or making power now: switched on and not browned out
        /// (RimWorld: <c>CompPowerTrader.PowerOn</c>, which a flick switch also clears).</summary>
        public bool PowerOn => powerOn && FlickUtility.WantsToBeOn(parent);

        public override void Initialize(CompProperties props)
        {
            base.Initialize(props);
            desiredOutput = -((CompProperties_PowerTrader)props).basePowerConsumption;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref powerOn, "powerOn", true);
        }
    }
}
