using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Whether two living people the player can meet answer to the same name (backlog 89, 105, 133). Once a day it
    /// reads every living humanlike person the town's letters can name: the seat's citizens and everyone on the seat's
    /// map, raiders, captives, visitors and refugees included. Two different people with the same short name
    /// (<see cref="Name.ToStringShort"/>) are a clash; each pair is counted once, the first day it is seen, and printed
    /// as an <c>x dN name clash:</c> line. It also counts a newcomer or newborn who joins under the name of one of the
    /// town's dead from the last <see cref="TownNames.RemembranceYears"/> years, unless the birth line says the child
    /// was named for them (<c>names.deadReused=</c>). Read-only: no draw from the seeded stream, so a run with it is the
    /// same run without it.
    /// </summary>
    internal sealed class NameReading
    {
        private readonly HashSet<(int, int)> pairs = new HashSet<(int, int)>();
        private readonly Dictionary<int, Pawn> citizensYesterday = new Dictionary<int, Pawn>();
        private readonly Dictionary<string, int> deadOn = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<int> deadSeen = new HashSet<int>();
        private bool first = true;

        public int Clashes => pairs.Count;

        public int ClashesWithOurs { get; private set; }

        public int ClashDays { get; private set; }

        public int DeadReused { get; private set; }

        /// <summary>One day's look. Returns the lines to print (may be empty).</summary>
        public List<string> Daily(SimWorld.World.Settlement seat, int day)
        {
            var lines = new List<string>();
            var byName = new Dictionary<string, List<Pawn>>(StringComparer.Ordinal);
            var seen = new HashSet<int>();
            void Add(Pawn p)
            {
                if (p == null || p.Dead || !p.RaceProps.Humanlike || !seen.Add(p.thingIDNumber)) return;
                string? nick = p.Name?.ToStringShort;
                if (string.IsNullOrEmpty(nick)) return;
                if (!byName.TryGetValue(nick!, out List<Pawn>? list)) byName[nick!] = list = new List<Pawn>();
                list.Add(p);
            }

            IReadOnlyList<Pawn> citizens = seat.Citizens;
            var citizensToday = new Dictionary<int, Pawn>();
            for (int i = 0; i < citizens.Count; i++)
            {
                Add(citizens[i]);
                citizensToday[citizens[i].thingIDNumber] = citizens[i];
            }
            Map.Map? map = seat.InteriorMap;
            if (map != null)
            {
                IReadOnlyList<Pawn> all = map.mapPawns.AllPawns;
                for (int i = 0; i < all.Count; i++) Add(all[i]);
            }

            bool any = false;
            foreach (KeyValuePair<string, List<Pawn>> kv in byName)
            {
                if (kv.Value.Count < 2) continue;
                any = true;
                for (int a = 0; a < kv.Value.Count; a++)
                {
                    for (int b = a + 1; b < kv.Value.Count; b++)
                    {
                        Pawn pa = kv.Value[a], pb = kv.Value[b];
                        var key = (Math.Min(pa.thingIDNumber, pb.thingIDNumber), Math.Max(pa.thingIDNumber, pb.thingIDNumber));
                        if (!pairs.Add(key)) continue;
                        bool ours = citizensToday.ContainsKey(pa.thingIDNumber) || citizensToday.ContainsKey(pb.thingIDNumber);
                        if (ours) ClashesWithOurs++;
                        lines.Add("x d" + day.ToString(CultureInfo.InvariantCulture) + " name clash: " + kv.Key
                            + " (" + Who(pa, citizensToday) + ") and " + kv.Key + " (" + Who(pb, citizensToday) + ")");
                    }
                }
            }
            if (any) ClashDays++;

            // The town's dead, by name, with the day they died (kept from the citizens who left the roster dead).
            foreach (KeyValuePair<int, Pawn> kv in citizensYesterday)
            {
                if (citizensToday.ContainsKey(kv.Key) || !kv.Value.Dead || !deadSeen.Add(kv.Key)) continue;
                string? nick = kv.Value.Name?.ToStringShort;
                if (!string.IsNullOrEmpty(nick)) deadOn[nick!] = day;
            }
            if (!first)
            {
                int remembranceDays = TownNames.RemembranceYears * GenDate.DaysPerYear;
                foreach (KeyValuePair<int, Pawn> kv in citizensToday)
                {
                    if (citizensYesterday.ContainsKey(kv.Key)) continue;
                    string? nick = kv.Value.Name?.ToStringShort;
                    if (string.IsNullOrEmpty(nick) || !deadOn.TryGetValue(nick!, out int diedOn) || day - diedOn > remembranceDays) continue;
                    if (NamedForTheDead(kv.Value)) continue;
                    DeadReused++;
                    lines.Add("x d" + day.ToString(CultureInfo.InvariantCulture) + " name of the dead: " + nick
                        + " joins (age " + kv.Value.ageTracker.AgeBiologicalYears.ToString(CultureInfo.InvariantCulture)
                        + "), a " + nick + " of ours died on day " + diedOn.ToString(CultureInfo.InvariantCulture));
                }
            }
            first = false;
            citizensYesterday.Clear();
            foreach (KeyValuePair<int, Pawn> kv in citizensToday) citizensYesterday[kv.Key] = kv.Value;
            return lines;
        }

        /// <summary>Whether the chronicle's birth line for <paramref name="baby"/> says whom it was named for.</summary>
        private static bool NamedForTheDead(Pawn baby)
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            string? nick = baby.Name?.ToStringShort;
            for (int i = chronicle.Count - 1; i >= 0 && i >= chronicle.Count - 200; i--)
            {
                string text = chronicle[i].incidentDefName;
                if (!text.StartsWith("Birth: ", StringComparison.Ordinal) || nick == null || text.IndexOf(nick, StringComparison.Ordinal) < 0) continue;
                return text.IndexOf("named for", StringComparison.Ordinal) >= 0;
            }
            return false;
        }

        private static string Who(Pawn p, Dictionary<int, Pawn> citizens)
        {
            string side = citizens.ContainsKey(p.thingIDNumber) ? "ours" : (p.Faction?.name ?? "no people");
            return side + ", age " + p.ageTracker.AgeBiologicalYears.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>The <c>key=value</c> pairs for a run's closing result line.</summary>
        public string ResultPairs() =>
            "names.clashes=" + Clashes.ToString(CultureInfo.InvariantCulture)
            + " names.clashesWithOurs=" + ClashesWithOurs.ToString(CultureInfo.InvariantCulture)
            + " names.clashDays=" + ClashDays.ToString(CultureInfo.InvariantCulture)
            + " names.deadReused=" + DeadReused.ToString(CultureInfo.InvariantCulture);
    }
}
