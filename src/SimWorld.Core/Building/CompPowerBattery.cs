using SimWorld.Sim;

namespace SimWorld.Building
{
    public class CompProperties_PowerBattery : CompProperties_Power
    {
        /// <summary>Watt-days of storage (RimWorld's own unit for a battery's <c>storedEnergyMax</c>). The wiki's
        /// battery (read, power lane): "up to 600 Wd".</summary>
        public float storedEnergyMax = 600f;

        /// <summary>Share of the energy put in that is kept (RimWorld: <c>CompProperties_Battery.efficiency</c>). The
        /// wiki's battery (read): "50% charge efficiency".</summary>
        public float efficiency = 0.5f;

        public CompProperties_PowerBattery()
        {
            compClass = typeof(CompPowerBattery);
        }
    }

    /// <summary>Stores and discharges energy for its net (RimWorld: <c>RimWorld.CompPowerBattery</c>).</summary>
    public class CompPowerBattery : CompPower
    {
        /// <summary>Watts a battery holding anything loses on its own (wiki, Battery, read: "5 Wd lost per day").</summary>
        public const float SelfDischargeWatts = 5f;

        public float storedEnergy;

        public CompProperties_PowerBattery Properties => (CompProperties_PowerBattery)props;

        public float StoredEnergyMax => Properties.storedEnergyMax;

        /// <summary>How much more input this battery can take before it is full: its room over its efficiency.</summary>
        public float AmountCanAccept => (StoredEnergyMax - storedEnergy) / Properties.efficiency;

        /// <summary>
        /// Adds (positive) or removes (negative) energy, clamped to [0, <see cref="StoredEnergyMax"/>], and
        /// returns how much was actually absorbed/drained — the rest is surplus overflow (charging) or an
        /// unmet deficit (discharging) the caller (<see cref="PowerNet"/>) still has to account for. Charging keeps
        /// only <see cref="CompProperties_PowerBattery.efficiency"/> of the input (RimWorld: <c>AddEnergy</c>), and the
        /// input it took is what is returned; a drain takes energy out one for one (RimWorld: <c>DrawPower</c>).
        /// </summary>
        public float AddEnergy(float amount)
        {
            if (amount > 0f)
            {
                float taken = System.Math.Min(amount, AmountCanAccept);
                storedEnergy = GenMath.Clamp(storedEnergy + taken * Properties.efficiency, 0f, StoredEnergyMax);
                return taken;
            }
            float before = storedEnergy;
            storedEnergy = GenMath.Clamp(storedEnergy + amount, 0f, StoredEnergyMax);
            return storedEnergy - before;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref storedEnergy, "storedEnergy");
        }

        public override string? CompInspectStringExtra() => $"Stored: {storedEnergy:0} / {StoredEnergyMax:0} Wd";
    }
}
