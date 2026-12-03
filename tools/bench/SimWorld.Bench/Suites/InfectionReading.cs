using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.Health;
using SimWorld.Pawns;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// How often a wound turns septic, and why (backlog item 45 follow-up): every wound that reaches its infection
    /// check (<see cref="HediffComp_Infecter"/>, a quarter to three quarters of a day after it is taken) is counted,
    /// with whether it was dressed by then, by the era the town was in, and whether an infection followed on its
    /// part. Wounds that heal, are lost with their part or die with their bearer before the check are not counted,
    /// which is the point: a rule that keeps more wounds on a limb raises the checks, not the rate.
    /// Sampled every game hour by <see cref="ArcSuite"/>; reads only what RimWorld's own fields expose.
    /// </summary>
    internal sealed class InfectionReading
    {
        public const int Every = 2500;

        private sealed class Tally
        {
            public int Checks, Tended, Infected, InfectedTended;
            public double TendQuality;
        }

        private readonly Dictionary<Hediff, int> pending = new Dictionary<Hediff, int>();
        private readonly HashSet<Hediff> infectionsSeen = new HashSet<Hediff>();
        private readonly Dictionary<string, Tally> byEra = new Dictionary<string, Tally>();
        private readonly List<string> eraOrder = new List<string>();
        private readonly Dictionary<string, Tally> byKind = new Dictionary<string, Tally>();
        private int fatalInfections, undressedAtEnd;
        private readonly Dictionary<Hediff, int> dressedAge = new Dictionary<Hediff, int>();
        private readonly List<int> dressHours = new List<int>();
        private readonly HashSet<int> deadCounted = new HashSet<int>();

        public void Sample(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            string era = Sim.Find.ResearchManager.CurrentEra?.defName ?? "-";
            foreach (Pawn p in settlement.Citizens)
            {
                if (p.Dead)
                {
                    if (deadCounted.Add(p.thingIDNumber)) CountFatal(p);
                    continue;
                }
                if (!p.Spawned || p.Map != map) continue;
                List<Hediff> hediffs = p.health.hediffSet.hediffs;

                // Infections new since the last sample, by part, to be matched to the checks that bred them.
                var fresh = new List<Hediff>();
                foreach (Hediff h in hediffs)
                    if (h.def.defName == "WoundInfection" && infectionsSeen.Add(h)) fresh.Add(h);

                foreach (Hediff h in hediffs)
                {
                    if (!(h is Hediff_Injury)) continue;
                    HediffComp_Infecter? inf = h.TryGetComp<HediffComp_Infecter>();
                    if (inf == null) continue;
                    if (inf.TicksUntilInfect > 0)
                    {
                        if (h.IsTended && !dressedAge.ContainsKey(h)) dressedAge[h] = h.ageTicks;
                        pending[h] = h.IsTended ? 1 : 0;
                        continue;
                    }
                    if (!pending.TryGetValue(h, out int wasDressed)) continue;
                    pending.Remove(h);
                    // Dressed before the check if the hour before it already showed a dressing; an hour that
                    // shows none before and one after is counted as not dressed at the check (the conservative
                    // reading: the rate it reports for dressed wounds is never inflated by late dressings).
                    bool dressedAtCheck = wasDressed == 1;
                    if (dressedAge.TryGetValue(h, out int age)) { dressHours.Add(age / 2500); dressedAge.Remove(h); }
                    else if (h.IsTended) dressHours.Add(h.ageTicks / 2500);
                    else undressedAtEnd++;
                    // The check ran since the last sample.
                    bool infected = false;
                    for (int i = 0; i < fresh.Count; i++)
                    {
                        if (fresh[i].Part == h.Part)
                        {
                            infected = true;
                            fresh.RemoveAt(i);
                            break;
                        }
                    }
                    Add(era, h, infected, dressedAtCheck);
                }
            }
            // Wounds that healed or vanished with their part before the check.
            if (pending.Count > 4096)
            {
                var gone = new List<Hediff>();
                foreach (Hediff h in pending.Keys) if (h.pawn == null || h.pawn.Dead || !h.pawn.health.hediffSet.hediffs.Contains(h)) gone.Add(h);
                foreach (Hediff h in gone) { pending.Remove(h); dressedAge.Remove(h); }
            }
        }

        private void CountFatal(Pawn p)
        {
            foreach (Hediff h in p.health.hediffSet.hediffs)
            {
                if (h.def.defName == "WoundInfection" && h.CurStage != null && h.Severity >= h.def.lethalSeverity && h.def.lethalSeverity > 0f)
                {
                    fatalInfections++;
                    return;
                }
            }
        }

        private void Add(string era, Hediff wound, bool infected, bool dressed)
        {
            if (!byEra.TryGetValue(era, out Tally? t))
            {
                t = new Tally();
                byEra[era] = t;
                eraOrder.Add(era);
            }
            string kind = wound.def.defName;
            if (!byKind.TryGetValue(kind, out Tally? k))
            {
                k = new Tally();
                byKind[kind] = k;
            }
            foreach (Tally x in new[] { t, k })
            {
                x.Checks++;
                if (dressed)
                {
                    x.Tended++;
                    x.TendQuality += wound.TendQuality;
                    if (infected) x.InfectedTended++;
                }
                if (infected) x.Infected++;
            }
        }

        public string Line()
        {
            var sb = new StringBuilder("infection: ");
            int checks = 0, tended = 0, infected = 0, infectedTended = 0;
            foreach (Tally t in byEra.Values)
            {
                checks += t.Checks;
                tended += t.Tended;
                infected += t.Infected;
                infectedTended += t.InfectedTended;
            }
            var hours = new List<int>(dressHours);
            hours.Sort();
            string Q(double f) => hours.Count == 0 ? "-" : hours[(int)((hours.Count - 1) * f)].ToString(CultureInfo.InvariantCulture);
            sb.Append("wounds checked ").Append(checks).Append(", dressed before the check ").Append(Pct(tended, checks))
                .Append(", infected ").Append(infected).Append(" (").Append(Pct(infected, checks))
                .Append("; dressed ").Append(Pct(infectedTended, tended)).Append(", undressed ")
                .Append(Pct(infected - infectedTended, checks - tended)).Append("), died of infection ")
                .Append(fatalInfections).Append("; hours to dressing median ").Append(Q(0.5)).Append(" p90 ").Append(Q(0.9))
                .Append(", never dressed by the check ").Append(undressedAtEnd).Append("; tend factor now ")
                .Append(MedicalPractice.TendedWoundInfectionFactor().ToString("0.00", CultureInfo.InvariantCulture))
                .Append("; by era [");
            for (int i = 0; i < eraOrder.Count; i++)
            {
                Tally t = byEra[eraOrder[i]];
                if (i > 0) sb.Append(", ");
                sb.Append(eraOrder[i]).Append(' ').Append(t.Infected).Append('/').Append(t.Checks)
                    .Append(" dressed ").Append(t.InfectedTended).Append('/').Append(t.Tended)
                    .Append(" q").Append(t.Tended == 0 ? "-" : (t.TendQuality / t.Tended).ToString("0.00", CultureInfo.InvariantCulture));
            }
            sb.Append("]; by wound [");
            bool first = true;
            foreach (KeyValuePair<string, Tally> kv in byKind)
            {
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(kv.Key).Append(' ').Append(kv.Value.Infected).Append('/').Append(kv.Value.Checks);
            }
            return sb.Append(']').ToString();
        }

        private static string Pct(int part, int whole) =>
            whole == 0 ? "-" : (100.0 * part / whole).ToString("0", CultureInfo.InvariantCulture) + "%";
    }
}
