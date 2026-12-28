using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

using SimWorld.Director;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Every raid between two <see cref="ArcSuite"/> samples, one entry each: the day it came, the points it was
    /// built from, how many raiders that bought, the head count and adaptation factor it was sized against, and
    /// the people the town lost in the three days after it. The per-sample threat column reads the curve once a
    /// month, which says nothing about whether a town that has just lost half its people is still being hit at
    /// full size; this does. It hooks <see cref="Storyteller.IncidentFired"/> and reads, never writes.
    /// </summary>
    internal sealed class RaidReading
    {
        private const int DeathWindowTicks = 3 * GenDate.TicksPerDay;

        private sealed class Raid
        {
            public int Tick;
            public float Points;
            public int Raiders;
            public int Population;
            public float Adaptation;
            public int DeathsBefore;
            public int? DeathsAfter;
            public string Source = "";
            public bool OutlawRaid;
        }

        private readonly List<Raid> pending = new List<Raid>();
        private readonly List<Raid> all = new List<Raid>();
        private int printedThrough;
        private int wanderers;
        private int wanderersTotal;
        private object? lastWanderer;
        private object? lastSquad;

        /// <summary>Outlaw bands that kept to the roads and robbed the carts.</summary>
        public int Robberies { get; private set; }

        /// <summary>Outlaw bands that attacked the town itself.</summary>
        public int OutlawRaids { get; private set; }

        /// <summary>The largest outlaw band, robbing or attacking.</summary>
        public int OutlawLargest { get; private set; }

        /// <summary>Citizens dead in the three days after an outlaw attack on the town.</summary>
        public int OutlawRaidDeaths => all.Where(r => r.OutlawRaid).Sum(r => r.DeathsAfter ?? 0);

        public RaidReading(Game game)
        {
            game.Storyteller.IncidentFired += fi =>
            {
                if (fi?.def != null && fi.def.defName == "WandererJoin" && fi.def.Worker is IncidentWorker_WandererJoin w
                    && w.LastWanderer != null && w.LastWanderer != lastWanderer)
                {
                    lastWanderer = w.LastWanderer;
                    wanderers++;
                    wanderersTotal++;
                }
                if (fi?.def == null || fi.def.defName != "RaidEnemy") return;
                if (fi.def.Worker is not IncidentWorker_RaidEnemy worker) return;
                // A band that kept to the roads robbed the carts and put nobody on the map, so it hands back no squad
                // (LastRaidPawns is null) and was never counted here: every playstyle and arc log read
                // outlaw.robberies=0 while its chronicle told of robberies. The worker clears LastRoadRobbery at the
                // start of every firing, so a value here is this firing's.
                if (worker.LastOutlaws && worker.LastRoadRobbery is OutlawRoads.Robbery robbed)
                {
                    Robberies++;
                    OutlawLargest = Math.Max(OutlawLargest, robbed.Band);
                    return;
                }
                if (worker.LastRaidPawns == null) return;
                // IncidentFired is raised for a refused firing too, and the worker's LastRaidPawns still names the
                // previous raid's squad then (a sworn raider kept home, backlog 68). Each raid that happens hands
                // back a squad list of its own, so a list already counted is a firing that raided nobody.
                if (ReferenceEquals(worker.LastRaidPawns, lastSquad)) return;
                lastSquad = worker.LastRaidPawns;
                // Outlaws that did not keep to the roads attacked the town: counted as raids, and split out here. A band
                // the watch saw coming lands later as a queued raid that names its faction, so LastOutlaws (set only when
                // the outlaw roll is made) is false then; the faction says who came.
                bool outlaw = worker.LastOutlaws || OutlawBand.Is(worker.LastRaidFaction);
                if (outlaw) OutlawRaids++;
                if (outlaw) OutlawLargest = Math.Max(OutlawLargest, worker.LastRaidPawns.Count);
                var raid = new Raid
                {
                    Tick = Find.TickManager.TicksGame,
                    Points = fi.parms.points,
                    Raiders = worker.LastRaidPawns.Count,
                    Population = fi.parms.target?.PlayerPawnsForStoryteller.Count(p => !p.Dead) ?? 0,
                    Adaptation = Find.Storyteller.adaptation.TotalThreatPointsFactor(Find.Storyteller.difficulty),
                    DeathsBefore = CitizenDeaths(),
                    Source = fi.source == null ? "queued" : fi.source.GetType().Name.Replace("StorytellerComp_", ""),
                    OutlawRaid = outlaw,
                };
                pending.Add(raid);
                all.Add(raid);
            };
        }

        /// <summary>Call once a game day: closes the three-day death window of any raid old enough.</summary>
        public void DayTick()
        {
            int now = Find.TickManager.TicksGame;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (now - pending[i].Tick < DeathWindowTicks) continue;
                pending[i].DeathsAfter = CitizenDeaths() - pending[i].DeathsBefore;
                pending.RemoveAt(i);
            }
        }

        /// <summary>The raids since the last call, oldest first.</summary>
        public string Line()
        {
            var sb = new StringBuilder("raids:");
            int n = 0;
            for (int i = printedThrough; i < all.Count; i++)
            {
                Raid r = all[i];
                if (r.DeathsAfter == null && pending.Contains(r)) break;
                sb.Append(n == 0 ? " " : "; ")
                    .Append("d").Append(r.Tick / GenDate.TicksPerDay)
                    .Append(" pts ").Append(r.Points.ToString("0", CultureInfo.InvariantCulture))
                    .Append(" x").Append(r.Raiders)
                    .Append(" pop ").Append(r.Population)
                    .Append(" adapt ").Append(r.Adaptation.ToString("0.00", CultureInfo.InvariantCulture))
                    .Append(" lost ").Append(r.DeathsAfter ?? 0)
                    .Append(" by ").Append(r.Source);
                n++;
                printedThrough = i + 1;
            }
            if (n == 0) sb.Append(" none");
            sb.Append(" (total ").Append(all.Count).Append("); wanderers joined ").Append(wanderers)
                .Append(" (total ").Append(wanderersTotal).Append(")");
            wanderers = 0;
            return sb.ToString();
        }

        /// <summary>One line over the whole run: raids, the deaths in their windows, the largest.</summary>
        public string Summary()
        {
            int lost = DeathsAfterRaids;
            Raid? biggest = all.OrderByDescending(r => r.Points).FirstOrDefault();
            int afterBigLoss = 0;
            for (int i = 0; i < all.Count; i++)
            {
                // A raid that came within 20 days of one that killed a fifth of the town.
                for (int j = 0; j < i; j++)
                {
                    Raid prior = all[j];
                    if ((prior.DeathsAfter ?? 0) * 5 >= prior.Population && prior.Population > 0
                        && all[i].Tick - prior.Tick <= 20 * GenDate.TicksPerDay)
                    {
                        afterBigLoss++;
                        break;
                    }
                }
            }
            return "raid summary: " + all.Count + " raids, " + wanderersTotal + " wanderers joined, " + lost + " citizens dead within 3 days of one, "
                + afterBigLoss + " came within 20 days of a raid that killed a fifth of the town; largest "
                + (biggest == null ? "-" : biggest.Points.ToString("0", CultureInfo.InvariantCulture) + " pts on day "
                    + (biggest.Tick / GenDate.TicksPerDay));
        }

        /// <summary>Raids seen so far (<c>arc-result</c>'s <c>raids</c>).</summary>
        public int Count => all.Count;

        /// <summary>Citizens dead within three days of a raid, the same sum <see cref="Summary"/> prints. A raid whose
        /// three days had not run out when the run ended counts none, as it always has, so a log from before this
        /// property and one from after it pool together.</summary>
        public int DeathsAfterRaids => all.Sum(r => r.DeathsAfter ?? 0);

        /// <summary>The points of the largest raid so far, 0 when none came.</summary>
        public float LargestPoints => all.Count == 0 ? 0f : all.Max(r => r.Points);

        private static int CitizenDeaths() => Find.Storyteller.deaths.Total;
    }
}
