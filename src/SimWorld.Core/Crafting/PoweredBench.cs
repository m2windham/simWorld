using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.Crafting
{
    /// <summary>
    /// A bench that runs on electricity works only while it has power (RimWorld: <c>Building_WorkTable</c>'s
    /// <c>CurrentlyUsableForBills</c> / <c>UsableForBillsAfterFueling</c>, which refuse a bench whose
    /// <c>CompPowerTrader</c> is not <c>PowerOn</c>, and <c>JobDriver_DoBill</c>'s fail condition, which stops the work
    /// when it goes off). Until backlog item 44 this port had no such check, so the electric smelter smelted with no
    /// grid at all and nothing a town did ever needed power but a house heater.
    /// <para/>
    /// Read by <see cref="WorkGiver_DoBill"/> (whether a bench can be worked now), <see cref="MaterialLadder.BenchFor"/>
    /// and <see cref="SmeltingInitiative"/> (whether a standing bench counts as the town's furnace yet), and
    /// <c>Building.SettlementPower</c> (whether a bench is asking for power). Stateless.
    /// </summary>
    public static class PoweredBench
    {
        /// <summary>Whether <paramref name="def"/> is a bench that draws power to work: a bill giver with a power
        /// consumer comp (the electric smelter).</summary>
        public static bool IsPoweredWorks(ThingDef? def)
        {
            if (def?.comps == null) return false;
            bool bills = false, draws = false;
            foreach (CompProperties c in def.comps)
            {
                if (c is CompProperties_BillGiver) bills = true;
                else if (c is CompProperties_PowerTrader t && t.basePowerConsumption > 0f) draws = true;
            }
            return bills && draws;
        }

        /// <summary>Whether <paramref name="bench"/> can be worked this moment: it draws no power, or its power is on.</summary>
        public static bool UsableNow(Thing bench)
        {
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            CompPowerTrader? power = (bench as ThingWithComps)?.GetComp<CompPowerTrader>();
            return power == null || power.IsProducer || power.PowerOn;
        }

        /// <summary>
        /// Whether <paramref name="bench"/> has a grid that can run it: it draws no power, or it is wired to a net with
        /// a plant that could make power (fuel in the tank, or no tank) or a battery holding charge. A generator
        /// switched off between jobs still counts: it is lit when the bench has work (<c>SettlementPower</c>). A
        /// smelter standing with no grid, or a grid gone cold with every log burned, does not.
        /// </summary>
        public static bool CanBePowered(Thing bench)
        {
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            CompPowerTrader? power = (bench as ThingWithComps)?.GetComp<CompPowerTrader>();
            if (power == null || power.IsProducer || power.BasePowerConsumption <= 0f) return true;
            return power.powerNet != null && CanMakePower(power.powerNet);
        }

        /// <summary>A plant on <paramref name="net"/> that could make power now, or a battery with charge in it.</summary>
        public static bool CanMakePower(PowerNet net)
        {
            if (net == null) throw new ArgumentNullException(nameof(net));
            foreach (CompPowerTrader trader in net.Traders())
            {
                if (!trader.IsProducer) continue;
                CompRefuelable? fuel = trader.parent.GetComp<CompRefuelable>();
                if (fuel == null || fuel.HasFuel) return true;
            }
            return net.TotalStoredEnergy() > 0f;
        }

        /// <summary>Whether <paramref name="bench"/> has a bill somebody should work now: the only time a bench asks for
        /// power, so the town's boiler is not stoked for a smelter with nothing to smelt.</summary>
        public static bool HasWork(Thing bench)
        {
            if (bench == null) throw new ArgumentNullException(nameof(bench));
            CompBillGiver? giver = (bench as ThingWithComps)?.GetComp<CompBillGiver>();
            if (giver == null) return false;
            IReadOnlyList<Bill> bills = giver.BillStack.Bills;
            for (int i = 0; i < bills.Count; i++)
            {
                if (bills[i] is Bill_Production bill && bill.recipe.AvailableNow && bill.ShouldDoNow()) return true;
            }
            return false;
        }
    }
}
