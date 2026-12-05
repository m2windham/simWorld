using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Who the town shares its world with (backlog 13) and what their caravans brought (backlog 41): every
    /// civilization besides the player's own, with its age, the day it appeared, its standing with the town,
    /// how many days its nearest settlement is from the town and whether its war parties reach it; then the
    /// caravans that landed since the last sample, by kind, and any ore a caravan carried away less of than it
    /// came with while standing at the town. Hooks <see cref="Storyteller.IncidentFired"/> and reads, never
    /// writes.
    /// </summary>
    internal sealed class NeighbourReading
    {
        private readonly Dictionary<Faction, int> firstSeen = new Dictionary<Faction, int>();
        private readonly Dictionary<string, int> caravans = new Dictionary<string, int>();
        private readonly List<(TraderCaravan Caravan, Dictionary<string, int> Ore)> landed = new List<(TraderCaravan, Dictionary<string, int>)>();
        private readonly Dictionary<string, int> oreBought = new Dictionary<string, int>();
        private int caravansTotal;
        private static readonly string[] Ores = { "Tin", "CopperOre", "IronOre", "Coal" };

        public NeighbourReading(Game game)
        {
            game.Storyteller.IncidentFired += fi =>
            {
                if (fi?.def == null || fi.def.defName != "TraderCaravanArrival") return;
                if (fi.def.Worker is not IncidentWorker_TraderCaravanArrival w || w.LastArrival == null) return;
                string kind = w.LastArrival.TraderKind.defName;
                caravans[kind] = (caravans.TryGetValue(kind, out int n) ? n : 0) + 1;
                caravansTotal++;
                var ore = new Dictionary<string, int>();
                foreach (string o in Ores)
                {
                    ThingDef? def = DefDatabase<ThingDef>.GetNamedSilentFail(o);
                    if (def != null) ore[o] = w.LastArrival.StockOf(def);
                }
                landed.Add((w.LastArrival, ore));
            };
        }

        private static int People(Faction f)
        {
            int n = 0;
            foreach (SimWorld.World.Settlement s in Find.World!.Settlements)
            {
                if (ReferenceEquals(s.faction, f)) n += s.TotalPopulation;
            }
            return n;
        }

        public string Line(SimWorld.World.Settlement home)
        {
            int now = Find.TickManager.TicksGame;
            Faction? player = Find.FactionManager.OfPlayer;
            var sb = new StringBuilder("neighbours:");
            int count = 0;
            if (player != null && Find.World != null)
            {
                foreach (Faction f in Find.World.factions)
                {
                    if (f.def.isPlayer || f.def.hidden) continue;
                    if (!firstSeen.ContainsKey(f)) firstSeen[f] = now;
                    count++;
                    string days = RaidReach.TryTravelDays(f, home.tile, out float d)
                        ? (float.IsPositiveInfinity(d) ? "no route" : d.ToString("0.0", CultureInfo.InvariantCulture) + " d")
                        : "no town";
                    sb.Append(' ').Append(f.def.techLevel).Append(" (seen by d")
                        .Append((firstSeen[f] / GenDate.TicksPerDay).ToString(CultureInfo.InvariantCulture))
                        .Append(", ").Append(f.RelationKindWith(player)).Append(' ').Append(f.GoodwillWith(player))
                        .Append(f.WarWith(player) ? " war" : "")
                        .Append(f.InTruceWith(player) ? " truce" : "")
                        .Append(f.settledDown ? " settled" : "")
                        .Append(f.defeated ? " gone" : ", " + People(f).ToString(CultureInfo.InvariantCulture) + " people")
                        .Append(", ").Append(days).Append(RaidReach.Reaches(f, home) ? ", raids reach" : "").Append(");");
                }
            }
            if (count == 0) sb.Append(" none;");

            // Ore a caravan left with less of than it came with, once it has gone.
            for (int i = landed.Count - 1; i >= 0; i--)
            {
                (TraderCaravan c, Dictionary<string, int> came) = landed[i];
                if (c.PresentAt(now)) continue;
                foreach (KeyValuePair<string, int> kv in came)
                {
                    ThingDef? def = DefDatabase<ThingDef>.GetNamedSilentFail(kv.Key);
                    int left = def != null ? c.StockOf(def) : kv.Value;
                    if (kv.Value > left) oreBought[kv.Key] = (oreBought.TryGetValue(kv.Key, out int b) ? b : 0) + kv.Value - left;
                }
                landed.RemoveAt(i);
            }

            sb.Append(" caravans ").Append(caravans.Values.Sum()).Append(" (total ").Append(caravansTotal).Append(')');
            if (caravans.Count > 0)
            {
                sb.Append(" [").Append(string.Join(", ", caravans.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value))).Append(']');
            }
            sb.Append("; ore bought from caravans so far ")
                .Append(oreBought.Count == 0 ? "none" : string.Join(", ", oreBought.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value)));
            caravans.Clear();
            return sb.ToString();
        }
    }
}
