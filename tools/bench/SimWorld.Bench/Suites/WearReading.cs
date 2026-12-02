using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Whether gear wears out and gets replaced (backlog item 8): the condition of what the settlement's
    /// citizens have on, how much is worn (under half its hit points) or ragged (under a fifth), what the
    /// tailors and smiths have made since the run began, and how many worn pieces were changed out of and cut
    /// up. Read once a day by <see cref="Daily"/> so a change between samples is not missed, printed once per
    /// <see cref="ArcSuite"/> sample. Reads hit points directly rather than through the core's wear helpers,
    /// so the same instrument reads a build from before wear existed.
    /// </summary>
    internal sealed class WearReading
    {
        private readonly Dictionary<int, (int Owner, bool Armour)> wornYesterday = new Dictionary<int, (int, bool)>();
        private readonly Dictionary<int, ThingWithComps> wornThings = new Dictionary<int, ThingWithComps>();
        private readonly HashSet<int> seen = new HashSet<int>();
        private readonly HashSet<int> knownCitizens = new HashSet<int>();
        private bool started;
        private int madeClothes, madeArmour, cutUpClothes, cutUpArmour, droppedSound;
        private double conditionSum;
        private int conditionDays;

        private static float Condition(Thing t) =>
            !t.def.useHitPoints || t.MaxHitPoints <= 0 ? 1f : t.HitPoints / (float)t.MaxHitPoints;

        public void Daily(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            List<Pawn> citizens = settlement.Citizens.Where(p => !p.Dead && p.Spawned && p.Map == map).ToList();
            var aliveIds = new HashSet<int>(citizens.Select(p => p.thingIDNumber));

            var wornToday = new Dictionary<int, (int Owner, bool Armour)>();
            double sum = 0;
            int count = 0;
            foreach (Pawn p in citizens)
            {
                bool newcomer = started && !knownCitizens.Contains(p.thingIDNumber);
                knownCitizens.Add(p.thingIDNumber);
                foreach (ThingWithComps a in p.apparel.WornApparel)
                {
                    bool armour = Armoury.IsArmour(a.def);
                    wornToday[a.thingIDNumber] = (p.thingIDNumber, armour);
                    wornThings[a.thingIDNumber] = a;
                    sum += Condition(a);
                    count++;
                    if (seen.Add(a.thingIDNumber) && started && !newcomer)
                    {
                        if (armour) madeArmour++; else madeClothes++;
                    }
                }
            }
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Item))
            {
                if (!t.Spawned || !t.def.IsApparel) continue;
                if (seen.Add(t.thingIDNumber) && started)
                {
                    if (Armoury.IsArmour(t.def)) madeArmour++; else madeClothes++;
                }
            }

            foreach (KeyValuePair<int, (int Owner, bool Armour)> kv in wornYesterday)
            {
                if (wornToday.ContainsKey(kv.Key) || !aliveIds.Contains(kv.Value.Owner)) continue;
                if (!wornThings.TryGetValue(kv.Key, out ThingWithComps? thing)) continue;
                if (thing.Destroyed)
                {
                    if (kv.Value.Armour) cutUpArmour++; else cutUpClothes++;
                }
                else
                {
                    droppedSound++;
                }
            }
            foreach (int id in wornYesterday.Keys.Where(id => !wornToday.ContainsKey(id)).ToList()) wornThings.Remove(id);
            wornYesterday.Clear();
            foreach (KeyValuePair<int, (int, bool)> kv in wornToday) wornYesterday[kv.Key] = kv.Value;

            if (count > 0)
            {
                conditionSum += sum / count;
                conditionDays++;
            }
            started = true;
        }

        public string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "wear: (settlement has no map)";
            List<Pawn> citizens = settlement.Citizens.Where(p => !p.Dead && p.Spawned && p.Map == map).ToList();
            List<ThingWithComps> worn = citizens.SelectMany(p => p.apparel.WornApparel).ToList();
            List<ThingWithComps> armour = worn.Where(a => Armoury.IsArmour(a.def)).ToList();
            List<ThingWithComps> clothes = worn.Where(a => !Armoury.IsArmour(a.def)).ToList();
            string Avg(List<ThingWithComps> l) => l.Count == 0 ? "-" : Pct(l.Average(a => Condition(a)));
            int wornOut = worn.Count(a => Condition(a) < 0.5f);
            int ragged = worn.Count(a => Condition(a) < 0.2f);
            int raggedPeople = citizens.Count(p => p.apparel.WornApparel.Any(a => Condition(a) < 0.2f));
            string runAvg = conditionDays == 0 ? "-" : Pct(conditionSum / conditionDays);
            return "wear: " + worn.Count + " pieces on " + citizens.Count + " citizens, condition clothes " + Avg(clothes)
                + " armour " + Avg(armour) + " (run average " + runAvg + "), under half " + wornOut
                + ", ragged " + ragged + " on " + raggedPeople + " citizens; since start made clothes " + madeClothes
                + " armour " + madeArmour + ", worn pieces cut up clothes " + cutUpClothes + " armour " + cutUpArmour
                + ", sound pieces changed out of " + droppedSound
                + "; ragged by kind [" + ByKind(worn.Where(a => Condition(a) < 0.2f).Select(a => (Thing)a)) + "]"
                + ", spare on the map [" + ByKind(map.listerThings.ThingsInGroup(ThingRequestGroup.Item)
                    .Where(t => t.Spawned && t.def.IsApparel).Select(t => (Thing)t), spare: true) + "]";
        }

        private static string ByKind(IEnumerable<Thing> things, bool spare = false) =>
            string.Join(", ", things.GroupBy(t => t.def.defName).OrderBy(g => g.Key, System.StringComparer.Ordinal)
                .Select(g => g.Key.Replace("Apparel_", "") + " " + g.Count()
                    + (spare ? " (" + g.Count(t => Condition(t) >= 0.5f) + " sound)" : "")));

        private static string Pct(double v) => (v * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
    }
}
