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
        private int madeClothes, madeArmour, cutUpClothes, cutUpArmour, droppedSound, mended;
        private readonly Dictionary<int, float> conditionYesterday = new Dictionary<int, float>();
        private readonly Dictionary<string, int> madeByKind = new Dictionary<string, int>();
        private readonly Dictionary<string, int> droppedSoundByKind = new Dictionary<string, int>();
        private readonly Dictionary<int, string> kindOf = new Dictionary<int, string>();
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
                    // Mended (backlog item 34): the same piece, worn yesterday under half, whole today. Wear only
                    // ever lowers hit points, so a rise that large is a mend, read without the core's helpers.
                    float now = Condition(a);
                    if (conditionYesterday.TryGetValue(a.thingIDNumber, out float before) && before < 0.5f && now > 0.9f) mended++;
                    conditionYesterday[a.thingIDNumber] = now;
                    sum += Condition(a);
                    count++;
                    kindOf[a.thingIDNumber] = a.def.defName;
                    if (seen.Add(a.thingIDNumber) && started && !newcomer)
                    {
                        if (armour) madeArmour++; else madeClothes++;
                        Tally(madeByKind, a.def.defName);
                    }
                }
            }
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Item))
            {
                if (!t.Spawned || !t.def.IsApparel) continue;
                if (seen.Add(t.thingIDNumber) && started)
                {
                    if (Armoury.IsArmour(t.def)) madeArmour++; else madeClothes++;
                    Tally(madeByKind, t.def.defName);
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
                    if (kindOf.TryGetValue(kv.Key, out string? kind)) Tally(droppedSoundByKind, kind);
                }
            }
            foreach (int id in wornYesterday.Keys.Where(id => !wornToday.ContainsKey(id)).ToList())
            {
                wornThings.Remove(id);
                conditionYesterday.Remove(id);
                kindOf.Remove(id);
            }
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
                + ", sound pieces changed out of " + droppedSound + ", mended " + mended
                + "; made by kind [" + Tallies(madeByKind) + "], changed out of sound by kind [" + Tallies(droppedSoundByKind) + "]"
                + "; ragged by kind [" + ByKind(worn.Where(a => Condition(a) < 0.2f).Select(a => (Thing)a)) + "]"
                + ", ragged why [" + RaggedWhy(citizens, map) + "]"
                + ", spare on the map [" + ByKind(map.listerThings.ThingsInGroup(ThingRequestGroup.Item)
                    .Where(t => t.Spawned && t.def.IsApparel).Select(t => (Thing)t), spare: true) + "]";
        }

        /// <summary>
        /// For each citizen wearing a ragged piece, why they have not changed out of it (backlog item 48): their
        /// life stage, and the best sound spare lying on the map that would replace it, or why none would be
        /// taken: none of that kind, every one reserved, none reachable, or none worth the change.
        /// </summary>
        private static string RaggedWhy(List<Pawn> citizens, Map.Map map)
        {
            var reasons = new List<string>();
            List<ThingWithComps> spares = map.listerThings.ThingsInGroup(ThingRequestGroup.Item)
                .OfType<ThingWithComps>().Where(t => t.Spawned && t.def.IsApparel && Condition(t) >= 0.5f).ToList();
            foreach (Pawn p in citizens)
            {
                foreach (ThingWithComps rag in p.apparel.WornApparel.Where(a => Condition(a) < 0.2f))
                {
                    string stage = p.ageTracker.CurLifeStage?.defName ?? "?";
                    List<ThingWithComps> fits = spares.Where(s => s.def.apparel != null && rag.def.apparel != null
                        && rag.def.apparel.ConflictsWith(s.def.apparel)).ToList();
                    string why;
                    if (fits.Count == 0) why = "no sound spare";
                    else if (fits.All(s => !map.reservationManager.CanReserve(p, s))) why = "spares reserved";
                    else if (fits.All(s => !SimWorld.AI.Reachability.CanReach(p, s, SimWorld.AI.PathEndMode.OnCell))) why = "spares unreachable";
                    else if (fits.All(s => SimWorld.AI.JobGiver_OptimizeApparel.ApparelScoreGain(p, s)
                        < SimWorld.AI.JobGiver_OptimizeApparel.MinScoreGainToCare)) why = "not worth it";
                    else why = "would change (" + fits.Count + ")";
                    reasons.Add(rag.def.defName.Replace("Apparel_", "") + "/" + stage + "/" + why
                        + (p.Downed ? "/downed (" + DownedWhy(p) + ")" : "") + (p.InMentalState ? "/mental" : ""));
                }
            }
            return string.Join("; ", reasons);
        }

        /// <summary>What keeps a downed citizen down: their capacities and the conditions they carry.</summary>
        private static string DownedWhy(Pawn p) =>
            "age " + p.ageTracker.AgeBiologicalYearsFloat.ToString("0.0", CultureInfo.InvariantCulture)
            + " moving " + Pct(p.health.capacities.GetLevel(SimWorld.Health.PawnCapacityDefOf.Moving))
            + " conscious " + Pct(p.health.capacities.GetLevel(SimWorld.Health.PawnCapacityDefOf.Consciousness))
            + " [" + string.Join(", ", p.health.hediffSet.hediffs.Select(h => h.def.defName + (h.Part != null ? "@" + h.Part.def.defName : ""))) + "]";

        private static string ByKind(IEnumerable<Thing> things, bool spare = false) =>
            string.Join(", ", things.GroupBy(t => t.def.defName).OrderBy(g => g.Key, System.StringComparer.Ordinal)
                .Select(g => g.Key.Replace("Apparel_", "") + " " + g.Count()
                    + (spare ? " (" + g.Count(t => Condition(t) >= 0.5f) + " sound)" : "")));

        private static void Tally(Dictionary<string, int> tally, string kind) =>
            tally[kind] = tally.TryGetValue(kind, out int n) ? n + 1 : 1;

        private static string Tallies(Dictionary<string, int> tally) =>
            string.Join(", ", tally.OrderBy(kv => kv.Key, System.StringComparer.Ordinal)
                .Select(kv => kv.Key.Replace("Apparel_", "") + " " + kv.Value));

        private static string Pct(double v) => (v * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
    }
}
