using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Whether the town makes its own medicine (backlog 19): whether the apothecary's recipe can be worked yet,
    /// apothecary's benches standing and planned, the medicine bill's target and whether it is paused, how much
    /// herbal salve and medicine lie on the map, and how much medicine the town has made since the run began.
    /// "Made" is <see cref="SimWorld.Research.IndustryRecord.MadeCount"/>: units a bill put on the floor at the
    /// civilization's own benches, so medicine a trader brought is not counted. Printed once per
    /// <see cref="ArcSuite"/> sample.
    /// </summary>
    internal static class MedicineReading
    {
        public static string Line(SimWorld.World.Settlement settlement)
        {
            ThingDef medicine = MedicineDefOf.MedicineIndustrial;
            int made = Find.ResearchManager.Industry.MadeCount(medicine);
            string known = ApothecaryDefOf.Make_MedicineIndustrial.AvailableNow ? "known" : "not known";

            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "medicine: recipe " + known + "; made since start " + made + "; (settlement has no map)";

            int built = map.listerThings.ThingsOfDef(ApothecaryDefOf.Apothecary).Count(t => t.Spawned);
            int planned = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>()
                .Count(bp => ReferenceEquals(bp.EntityToBuild, ApothecaryDefOf.Apothecary))
                + map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).OfType<Frame>()
                .Count(f => ReferenceEquals(f.EntityToBuild, ApothecaryDefOf.Apothecary));

            var bills = new List<string>();
            foreach (Thing bench in map.listerThings.ThingsOfDef(ApothecaryDefOf.Apothecary))
            {
                CompBillGiver? comp = (bench as ThingWithComps)?.GetComp<CompBillGiver>();
                if (comp == null) continue;
                foreach (Bill_Production b in comp.BillStack.Bills.OfType<Bill_Production>())
                {
                    bills.Add(b.targetCount + (b.ShouldDoNow() ? "" : " (paused)"));
                }
            }

            int herbal = OnMap(map, MedicineDefOf.MedicineHerbal);
            int doses = OnMap(map, medicine);
            int citizens = settlement.Citizens.Count(p => !p.Dead);
            return "medicine: recipe " + known + "; apothecary benches " + built + " (planned " + planned + "); bill target ["
                + string.Join(", ", bills) + "]; on the map salve " + herbal + ", medicine " + doses + " for " + citizens
                + " citizens; made since start " + made;
        }

        private static int OnMap(Map.Map map, ThingDef def) =>
            map.listerThings.ThingsOfDef(def).Where(t => t.Spawned).Sum(t => t.stackCount);
    }
}
