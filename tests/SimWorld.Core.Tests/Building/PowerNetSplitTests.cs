using System.Collections.Generic;
using System.Linq;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// <see cref="PowerNet"/> keeps its traders and batteries split out of its connectors for the tick, rebuilt only
    /// when a connector joins or leaves. These tests hold the split to a plain filter of the connectors, written out
    /// here, after things are built, pulled down and nets merge and split; and hold the tick to the walk it replaced,
    /// also written out here, on a twin map given the same changes.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PowerNetSplitTests : ContentTestBase
    {
        public PowerNetSplitTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static readonly string[] Devices = { "WoodFiredGenerator", "Heater", "Battery", "ElectricSmelter", "PowerConduit" };

        private static ThingWithComps Spawn(CoreMap map, IntVec3 cell, string defName)
        {
            var thing = (ThingWithComps)ThingMaker.MakeThing(Def(defName));
            GenSpawn.Spawn(thing, cell, map);
            return thing;
        }

        private static void AssertSplitMatches(CoreMap map)
        {
            foreach (PowerNet net in map.powerNetManager.Nets)
            {
                Assert.Equal(net.Connectors.OfType<CompPowerTrader>().ToList(), net.TickTraders);
                Assert.Equal(net.Connectors.OfType<CompPowerBattery>().ToList(), net.TickBatteries);
            }
        }

        /// <summary>A device on a random cell of a 12x3 strip, or the one there pulled down.</summary>
        private static void RandomBuildOrPull(CoreMap map, RandomStream rand, List<string> log)
        {
            var cell = new IntVec3(rand.Range(0, map.Size.x), 0, rand.Range(0, map.Size.z));
            Thing? there = map.thingGrid.ThingsListAt(cell).FirstOrDefault(t => t is ThingWithComps twc && twc.GetComp<CompPower>() != null);
            if (there != null)
            {
                there.Destroy();
                log.Add("pull " + cell);
                return;
            }
            string def = Devices[rand.Range(0, Devices.Length)];
            Spawn(map, cell, def);
            log.Add("build " + def + " " + cell);
        }

        /// <summary>The split follows every build and pull, including a bridge that merges two nets and a pull that
        /// splits one, after it has already been read.</summary>
        [Fact]
        public void The_split_matches_a_filter_of_the_connectors_as_nets_change()
        {
            var map = new CoreMap(12, 3, TerrainDefOf.Soil);
            var rand = new RandomStream(20261231);
            var log = new List<string>();
            for (int step = 0; step < 400; step++)
            {
                RandomBuildOrPull(map, rand, log);
                AssertSplitMatches(map);
            }
            Assert.Contains(log, l => l.StartsWith("pull"));
        }

        /// <summary>A battery joining a net whose split was already read, and a merge through a conduit, both reach
        /// the split at once.</summary>
        [Fact]
        public void A_connector_added_after_the_split_was_read_is_in_it()
        {
            var map = new CoreMap(8, 3, TerrainDefOf.Soil);
            ThingWithComps generator = Spawn(map, new IntVec3(0, 0, 1), "WoodFiredGenerator");
            ThingWithComps heater = Spawn(map, new IntVec3(4, 0, 1), "Heater");
            PowerNet left = generator.GetComp<CompPower>()!.powerNet!;
            Assert.Single(left.TickTraders);
            Assert.Empty(left.TickBatteries);

            ThingWithComps battery = Spawn(map, new IntVec3(1, 0, 1), "Battery");
            Assert.Same(left, battery.GetComp<CompPower>()!.powerNet);
            Assert.Single(left.TickBatteries);

            Spawn(map, new IntVec3(2, 0, 1), "PowerConduit");
            Spawn(map, new IntVec3(3, 0, 1), "PowerConduit");
            PowerNet merged = heater.GetComp<CompPower>()!.powerNet!;
            Assert.Same(merged, generator.GetComp<CompPower>()!.powerNet);
            Assert.Equal(2, merged.TickTraders.Count);
            AssertSplitMatches(map);

            battery.Destroy();
            AssertSplitMatches(map);
            Assert.Empty(generator.GetComp<CompPower>()!.powerNet!.TickBatteries);
        }

        /// <summary>The net's own add and remove reach a split already read, whether or not the manager goes on to
        /// discard the net (as it does today after any removal).</summary>
        [Fact]
        public void Adding_and_removing_a_connector_directly_reaches_the_split()
        {
            var map = new CoreMap(8, 3, TerrainDefOf.Soil);
            CompPowerTrader heater = Spawn(map, new IntVec3(0, 0, 0), "Heater").GetComp<CompPowerTrader>()!;
            CompPowerTrader smelter = Spawn(map, new IntVec3(4, 0, 0), "ElectricSmelter").GetComp<CompPowerTrader>()!;
            CompPowerBattery battery = Spawn(map, new IntVec3(6, 0, 2), "Battery").GetComp<CompPowerBattery>()!;
            var net = new PowerNet();
            net.AddConnector(heater);
            Assert.Equal(new[] { heater }, net.TickTraders);
            net.AddConnector(battery);
            net.AddConnector(smelter);
            Assert.Equal(new[] { heater, smelter }, net.TickTraders);
            Assert.Equal(new[] { battery }, net.TickBatteries);
            Assert.True(net.RemoveConnector(heater));
            Assert.Equal(new[] { smelter }, net.TickTraders);
            Assert.True(net.RemoveConnector(battery));
            Assert.Empty(net.TickBatteries);
        }

        /// <summary>The walk <see cref="PowerNet.PowerNetTick"/> made before the split, on the net's own live
        /// enumerations, with each sum taken in its own pass.</summary>
        private static void PlainTick(PowerNet net)
        {
            foreach (CompPowerBattery battery in net.Batteries())
            {
                if (battery.storedEnergy > 0f) battery.AddEnergy(-System.Math.Min(CompPowerBattery.SelfDischargeWatts * PowerNet.WattsToWattDaysPerTick, battery.storedEnergy));
            }
            float n = (net.Generation() - net.Demand()) * PowerNet.WattsToWattDaysPerTick;
            bool on;
            if (n >= 0f)
            {
                float surplus = n;
                foreach (CompPowerBattery battery in net.Batteries())
                {
                    if (surplus <= 0f) break;
                    surplus -= battery.AddEnergy(surplus);
                }
                on = true;
            }
            else if (net.TotalStoredEnergy() < -n - 1e-9f)
            {
                on = false;
            }
            else
            {
                float amount = -n, drained = 0f;
                foreach (CompPowerBattery battery in net.Batteries())
                {
                    if (drained >= amount) break;
                    drained += -battery.AddEnergy(-(amount - drained));
                }
                on = true;
            }
            foreach (CompPowerTrader trader in net.Traders())
            {
                if (!trader.IsProducer) trader.powerOn = on;
            }
        }

        /// <summary>The same random fuel, switch, draw and build changes on two maps, one ticked by the net and one by
        /// the plain walk: every battery's charge and every trader's power stay exactly equal, tick for tick.</summary>
        [Fact]
        public void The_tick_gives_exactly_what_the_plain_walk_gives()
        {
            var a = new CoreMap(12, 3, TerrainDefOf.Soil);
            var b = new CoreMap(12, 3, TerrainDefOf.Soil);
            var randA = new RandomStream(7);
            var randB = new RandomStream(7);
            var logA = new List<string>();
            var logB = new List<string>();
            int browned = 0, drained = 0;
            for (int step = 0; step < 3000; step++)
            {
                if (step % 10 == 0)
                {
                    RandomBuildOrPull(a, randA, logA);
                    RandomBuildOrPull(b, randB, logB);
                }
                int roll = randA.Range(0, 100);
                Assert.Equal(roll, randB.Range(0, 100));
                Nudge(a, roll);
                Nudge(b, roll);

                a.powerNetManager.PowerNetManagerTick();
                foreach (PowerNet net in b.powerNetManager.Nets) PlainTick(net);

                List<ThingWithComps> ta = Powered(a), tb = Powered(b);
                Assert.Equal(ta.Count, tb.Count);
                for (int i = 0; i < ta.Count; i++)
                {
                    Assert.Equal(ta[i].Position, tb[i].Position);
                    CompPowerBattery? ba = ta[i].GetComp<CompPowerBattery>(), bb = tb[i].GetComp<CompPowerBattery>();
                    if (ba != null)
                    {
                        Assert.Equal(bb!.storedEnergy, ba.storedEnergy);
                        if (ba.storedEnergy > 0f && ba.storedEnergy < ba.StoredEnergyMax) drained++;
                    }
                    CompPowerTrader? pa = ta[i].GetComp<CompPowerTrader>(), pb = tb[i].GetComp<CompPowerTrader>();
                    if (pa != null)
                    {
                        Assert.Equal(pb!.powerOn, pa.powerOn);
                        if (!pa.powerOn) browned++;
                    }
                }
            }
            Assert.Equal(logA, logB);
            // The random walk reached the brownout and the part-charged battery, not only the easy branch.
            Assert.True(browned > 0, "never browned out");
            Assert.True(drained > 0, "no battery ever held a part charge");
        }

        /// <summary>Every powered building on the map, by cell.</summary>
        private static List<ThingWithComps> Powered(CoreMap map) => map.listerThings.AllThings
            .OfType<ThingWithComps>().Where(t => t.GetComp<CompPower>() != null)
            .OrderBy(t => t.Position.x).ThenBy(t => t.Position.z).ToList();

        /// <summary>One small change chosen by <paramref name="roll"/>, made the same on either map.</summary>
        private static void Nudge(CoreMap map, int roll)
        {
            List<ThingWithComps> powered = Powered(map);
            if (powered.Count == 0) return;
            ThingWithComps t = powered[roll % powered.Count];
            if (roll < 20)
            {
                CompFlickable? flick = t.GetComp<CompFlickable>();
                if (flick != null) flick.SwitchIsOn = !flick.SwitchIsOn;
            }
            else if (roll < 40)
            {
                CompRefuelable? fuel = t.GetComp<CompRefuelable>();
                if (fuel == null) return;
                if (fuel.HasFuel) fuel.ConsumeFuel(fuel.Fuel);
                else fuel.Refuel(10f);
            }
            else if (roll < 55)
            {
                CompPowerTrader? trader = t.GetComp<CompPowerTrader>();
                if (trader != null && !trader.IsProducer) trader.DesiredPowerOutput = -(roll % 7) * 150f;
            }
        }
    }
}
