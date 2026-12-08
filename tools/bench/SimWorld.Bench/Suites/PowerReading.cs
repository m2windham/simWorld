using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// The town's grid (power lane): what stands and what is planned, what it makes against what it is asked, how
    /// many houses a powered heater carries, and, sampled every game hour, the hours the generators burned and the hours
    /// the grid was dark while a heater wanted heat (a blackout). Printed once per <see cref="ArcSuite"/> sample.
    /// </summary>
    internal sealed class PowerReading
    {
        public const int Every = 2500;

        private int firedHours;
        private int darkHours;
        private int darkColdHours;
        private bool wasDark;
        private int blackouts;
        private readonly List<string> events = new List<string>();

        public void Sample(SimWorld.World.Settlement settlement, int ticksGame)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            foreach (Thing g in map.listerThings.ThingsOfDef(PowerThingDefOf.WoodFiredGenerator))
            {
                if (((ThingWithComps)g).GetComp<CompPowerTrader>()!.DesiredPowerOutput > 0f) firedHours++;
            }
            int wanting = 0, dark = 0;
            foreach (Thing h in map.listerThings.ThingsOfDef(PowerThingDefOf.Heater))
            {
                var t = ((ThingWithComps)h).GetComp<CompPowerTrader>()!;
                if (!FlickUtility.WantsToBeOn(h)) continue;
                wanting++;
                if (!t.powerOn) dark++;
            }
            bool isDark = wanting > 0 && dark * 2 >= wanting;
            if (isDark)
            {
                darkHours++;
                if (SettlementClimate.Outlook(map).DailyMean < 10f) darkColdHours++;
                if (!wasDark)
                {
                    blackouts++;
                    if (events.Count < 12)
                    {
                        events.Add("d" + (ticksGame / 60000) + " " + dark + "/" + wanting + " heaters dark, mean "
                            + SettlementClimate.Outlook(map).DailyMean.ToString("0") + " C, logs " + Logs(map));
                    }
                }
            }
            wasDark = isDark;
        }

        private static int Logs(Map.Map map) =>
            map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("WoodLog")).Where(t => t.Spawned).Sum(t => t.stackCount);

        public string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "power: (settlement has no map)";
            string Count(ThingDef def)
            {
                int built = map.listerThings.ThingsOfDef(def).Count(t => t.Spawned);
                int planned = SettlementWorksInitiative.CountBuiltOrPlanned(map, def) - built;
                return built + (planned > 0 ? "+" + planned : "");
            }
            List<Thing> gens = map.listerThings.ThingsOfDef(PowerThingDefOf.WoodFiredGenerator).Where(t => t.Spawned).ToList();
            int gensOn = gens.Count(g => FlickUtility.WantsToBeOn(g));
            float fuel = gens.Sum(g => ((ThingWithComps)g).GetComp<CompRefuelable>()!.Fuel);
            float stored = map.powerNetManager.Nets.Sum(n => n.TotalStoredEnergy());
            float gen = map.powerNetManager.Nets.Sum(n => n.Generation());
            // A works with nothing to work is switched on but asks for no power: SettlementPower keeps its engine cold
            // (no ore, no bill, no boiler stoked). Counted apart, or an idle smelter reads as "0 W made / 700 W asked",
            // the false alarm that opened backlog item 17.
            float idle = map.powerNetManager.Nets.SelectMany(n => n.Traders())
                .Where(t => !t.IsProducer && FlickUtility.WantsToBeOn(t.parent) && PoweredBench.IsPoweredWorks(t.parent.def) && !PoweredBench.HasWork(t.parent))
                .Sum(t => Math.Max(0f, -t.DesiredPowerOutput));
            float demand = map.powerNetManager.Nets.Sum(n => n.Demand()) - idle;
            List<Thing> heaters = map.listerThings.ThingsOfDef(PowerThingDefOf.Heater).Where(t => t.Spawned).ToList();
            int heatersOn = heaters.Count(h => FlickUtility.WantsToBeOn(h));
            int heatersPowered = heaters.Count(h => ((ThingWithComps)h).GetComp<CompPowerTrader>()!.PowerOn);
            IReadOnlyList<Dwelling> homes = DwellingUtility.DwellingsOn(map);
            int lived = homes.Count(d => d.householdId != Pawns.Pawn_RelationsTracker.None && d.IsComplete(map));
            int withHeater = homes.Count(d => SettlementPower.HeaterOf(map, d) != null);
            int turbines = map.listerThings.ThingsOfDef(PowerThingDefOf.WindTurbine).Count(t => t.Spawned);
            string wind = turbines > 0
                ? " (wind " + CompPowerPlantWind.WindAt(map, Find.TickManager.TicksAbs).ToString("0.00") + ")"
                : "";
            return "power: generators " + Count(PowerThingDefOf.WoodFiredGenerator) + " (on " + gensOn + ", fuel " + fuel.ToString("0")
                + "/" + (gens.Count * 75) + "), turbines " + Count(PowerThingDefOf.WindTurbine) + wind
                + ", batteries " + Count(PowerThingDefOf.Battery) + " (" + stored.ToString("0") + " Wd), heaters " + Count(PowerThingDefOf.Heater)
                + " (on " + heatersOn + ", powered " + heatersPowered + "), conduits " + Count(PowerThingDefOf.PowerConduit)
                + "; houses with a heater " + withHeater + "/" + lived + "; now " + gen.ToString("0") + " W made / " + demand.ToString("0")
                + " W asked" + (idle > 0f ? " (" + idle.ToString("0") + " W of works idle)" : "") + "; since start: generator-hours " + firedHours + " (~" + (firedHours * 22 / 24) + " logs), dark hours " + darkHours
                + " (" + darkColdHours + " in the cold), blackouts " + blackouts + (events.Count > 0 ? " [" + string.Join("; ", events) + "]" : "");
        }
    }
}
