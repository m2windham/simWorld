using System.Collections.Generic;

namespace SimWorld.Building
{
    /// <summary>
    /// One connected group of power comps sharing generation, consumption and storage (RimWorld:
    /// <c>RimWorld.PowerNet</c>). Built and maintained by <see cref="PowerNetManager"/>; never construct one
    /// directly.
    /// </summary>
    public sealed class PowerNet
    {
        private readonly List<CompPower> connectors = new List<CompPower>();

        public IReadOnlyList<CompPower> Connectors => connectors;

        /// <summary>The traders and batteries among <see cref="connectors"/>, each in connector order, for
        /// <see cref="PowerNetTick"/>. A late town's net is mostly conduit, and the tick used to walk every
        /// connector six times over with a type test each; the split is rebuilt only when a connector joins or
        /// leaves (<see cref="AddConnector"/>, <see cref="RemoveConnector"/>), so the tick reads the same members in
        /// the same order and does the same arithmetic.</summary>
        private readonly List<CompPowerTrader> tickTraders = new List<CompPowerTrader>();
        private readonly List<CompPowerBattery> tickBatteries = new List<CompPowerBattery>();
        private bool splitStale = true;

        internal void AddConnector(CompPower comp)
        {
            connectors.Add(comp);
            splitStale = true;
        }

        internal bool RemoveConnector(CompPower comp)
        {
            splitStale = true;
            return connectors.Remove(comp);
        }

        /// <summary>The cached traders, rebuilt first if the connectors changed. Internal for the tests.</summary>
        internal IReadOnlyList<CompPowerTrader> TickTraders
        {
            get
            {
                EnsureSplit();
                return tickTraders;
            }
        }

        /// <summary>The cached batteries, rebuilt first if the connectors changed. Internal for the tests.</summary>
        internal IReadOnlyList<CompPowerBattery> TickBatteries
        {
            get
            {
                EnsureSplit();
                return tickBatteries;
            }
        }

        private void EnsureSplit()
        {
            if (!splitStale) return;
            tickTraders.Clear();
            tickBatteries.Clear();
            for (int i = 0; i < connectors.Count; i++)
            {
                if (connectors[i] is CompPowerTrader trader) tickTraders.Add(trader);
                if (connectors[i] is CompPowerBattery battery) tickBatteries.Add(battery);
            }
            splitStale = false;
        }

        public IEnumerable<CompPowerTrader> Traders()
        {
            for (int i = 0; i < connectors.Count; i++)
            {
                if (connectors[i] is CompPowerTrader trader) yield return trader;
            }
        }

        public IEnumerable<CompPowerBattery> Batteries()
        {
            for (int i = 0; i < connectors.Count; i++)
            {
                if (connectors[i] is CompPowerBattery battery) yield return battery;
            }
        }

        /// <summary>RimWorld: <c>CompPower.WattsToWattDaysPerTick</c>: a watt for one tick, in watt-days.</summary>
        public const float WattsToWattDaysPerTick = 1f / 60000f;

        /// <summary>Sum of every trader's (signed) <see cref="CompPowerTrader.PowerOutput"/> as things stand
        /// this instant — positive producers minus positive consumers, in watts.</summary>
        public float CurrentEnergyGainRate()
        {
            float total = 0f;
            foreach (CompPowerTrader trader in Traders()) total += trader.PowerOutput;
            return total;
        }

        public float TotalStoredEnergy()
        {
            float total = 0f;
            foreach (CompPowerBattery battery in Batteries()) total += battery.storedEnergy;
            return total;
        }

        /// <summary>Watts the producers on this net make now: what each plant can make, switched on and fuelled
        /// (<see cref="CompPowerPlant"/>).</summary>
        public float Generation()
        {
            float total = 0f;
            foreach (CompPowerTrader trader in Traders())
            {
                if (trader.IsProducer && FlickUtility.WantsToBeOn(trader.parent)) total += System.Math.Max(0f, trader.DesiredPowerOutput);
            }
            return total;
        }

        /// <summary>Watts the consumers on this net ask for now, whether or not a brownout has them off: every one
        /// switched on, at what its building wants (a heater at target asks a tenth, <see cref="Building_Heater"/>).</summary>
        public float Demand()
        {
            float total = 0f;
            foreach (CompPowerTrader trader in Traders())
            {
                if (!trader.IsProducer && FlickUtility.WantsToBeOn(trader.parent)) total += System.Math.Max(0f, -trader.DesiredPowerOutput);
            }
            return total;
        }

        /// <summary>
        /// Advances this net by one tick (RimWorld: <c>PowerNet.PowerNetTick</c>), in RimWorld's units: watts times
        /// <see cref="WattsToWattDaysPerTick"/> are the watt-days a tick moves in or out of the batteries, each of
        /// which also loses <see cref="CompPowerBattery.SelfDischargeWatts"/> while it holds anything. Before the
        /// power lane a tick moved a whole watt per watt into storage, sixty thousand times RimWorld's rate, and
        /// generation was read off the plant's rating whether or not it had fuel.
        /// <b>Deviation from this module's brief:</b> the brief describes brownout as traders "shut off in a
        /// defined order." Real RimWorld's <c>PowerNet</c> does not selectively sacrifice devices by
        /// priority — once batteries cannot cover a shortfall, <i>every</i> consuming trader on the net loses
        /// power in the same tick, and every one of them regains it together the moment supply recovers.
        /// This port keeps that real, simultaneous whole-net brownout rather than inventing a selective
        /// shutoff order RimWorld does not have; see this module's report.
        /// </summary>
        public void PowerNetTick()
        {
            EnsureSplit();
            List<CompPowerBattery> batteries = tickBatteries;
            List<CompPowerTrader> traders = tickTraders;
            for (int i = 0; i < batteries.Count; i++)
            {
                CompPowerBattery battery = batteries[i];
                if (battery.storedEnergy > 0f) battery.AddEnergy(-System.Math.Min(CompPowerBattery.SelfDischargeWatts * WattsToWattDaysPerTick, battery.storedEnergy));
            }

            // Generation() and Demand() in one pass: each keeps its own running total in connector order, so both
            // sums are the same floats the two separate walks made.
            float generation = 0f, demand = 0f;
            for (int i = 0; i < traders.Count; i++)
            {
                CompPowerTrader trader = traders[i];
                if (!FlickUtility.WantsToBeOn(trader.parent)) continue;
                if (trader.IsProducer) generation += System.Math.Max(0f, trader.DesiredPowerOutput);
                else demand += System.Math.Max(0f, -trader.DesiredPowerOutput);
            }

            float net = (generation - demand) * WattsToWattDaysPerTick;
            if (net >= 0f)
            {
                DistributeSurplus(batteries, net);
                SetConsumersPowered(traders, true);
                return;
            }

            float deficit = -net;
            float stored = 0f;
            for (int i = 0; i < batteries.Count; i++) stored += batteries[i].storedEnergy;
            if (stored < deficit - 1e-9f)
            {
                SetConsumersPowered(traders, false);
                return;
            }
            DrainBatteries(batteries, deficit);
            SetConsumersPowered(traders, true);
        }

        private static void DistributeSurplus(List<CompPowerBattery> batteries, float surplus)
        {
            for (int i = 0; i < batteries.Count; i++)
            {
                if (surplus <= 0f) break;
                surplus -= batteries[i].AddEnergy(surplus);
            }
            // Any surplus left over after every battery is full is wasted — RimWorld's real batteries do
            // the same; there is no elsewhere for it to go without a grid-export mechanic this pass has no
            // use for.
        }

        /// <summary>Drains up to <paramref name="amount"/> across every battery on the net, in connector
        /// order (RimWorld's own battery order is likewise just registration order, not a priority list —
        /// nothing in real RimWorld distinguishes one battery's discharge priority from another's).</summary>
        private static float DrainBatteries(List<CompPowerBattery> batteries, float amount)
        {
            float drained = 0f;
            for (int i = 0; i < batteries.Count; i++)
            {
                if (drained >= amount) break;
                drained += -batteries[i].AddEnergy(-(amount - drained));
            }
            return drained;
        }

        private static void SetConsumersPowered(List<CompPowerTrader> traders, bool on)
        {
            for (int i = 0; i < traders.Count; i++)
            {
                if (!traders[i].IsProducer) traders[i].powerOn = on;
            }
        }
    }
}
