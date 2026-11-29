using System;

using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// RimWorld's electric heater (<c>RimWorld.Building_Heater</c>, recalled from the 1.0 decompile, not re-read;
    /// power lane). Every rare tick, while powered and switched on, it puts up to its
    /// <see cref="CompProperties_TempControl.energyPerSecond"/> of heat into its room, spread over the room's cells,
    /// and no further than its target (<see cref="Building_Cooler.ControlTemperatureTempChange"/>, the cooler's own
    /// port of <c>GenTemperature.ControlTemperatureTempChange</c>). Its output fades from full below 20 C ambient to
    /// nothing at 120 C, as RimWorld's does. While it heats it draws its full rating; while its room is at target,
    /// or open to the outdoors, it idles at <see cref="CompProperties_TempControl.lowPowerConsumptionFactor"/> of it.
    /// The numbers are the wiki's (Heater, read): 175 W heating, 17 W idle, 21 heat per second, a 21 C default target.
    /// <para/>
    /// Before the power lane the heater was this port's own: a flat 0.5 C a tick toward 23 C for 120 W, unsourced,
    /// whatever the size of its room.
    /// </summary>
    public class Building_Heater : Building
    {
        /// <summary>RimWorld's <c>4.16666651f</c>: a TickRare's 250 ticks of a per-second figure at 60 ticks a second.</summary>
        private const float RareTickSeconds = 4.16666651f;

        public override void TickRare()
        {
            base.TickRare();
            CompPowerTrader? power = GetComp<CompPowerTrader>();
            CompTempControl? control = GetComp<CompTempControl>();
            Map.Map? map = Map;
            if (power == null || control == null || map == null) return;
            if (!power.PowerOn)
            {
                control.operatingAtHighPower = false;
                return;
            }

            RoomGroup? group = map.roomTracker.RoomAt(Position)?.Group;
            float ambient = group?.Temperature ?? map.outdoorTemperature;
            float factor = ambient < 20f ? 1f : ambient > 120f ? 0f : (120f - ambient) / 100f;
            float energyLimit = control.Props.energyPerSecond * factor * RareTickSeconds;
            float change = Building_Cooler.ControlTemperatureTempChange(group, energyLimit, control.targetTemperature);
            bool working = Math.Abs(change) > 1e-5f;
            if (working) group!.temperature += change;
            power.DesiredPowerOutput = -power.BasePowerConsumption * (working ? 1f : control.Props.lowPowerConsumptionFactor);
            control.operatingAtHighPower = working;
        }
    }
}
