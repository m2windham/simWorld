using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.Map;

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

        /// <summary>One infection from first sight to its end (backlog 65): how soon it was tended, how well, how
        /// high it climbed and how it ended. Outcome 0 open, 1 beaten, 2 died of it, 3 died of something else.</summary>
        private sealed class Course
        {
            public string Era = "-";
            public int FirstTendHours = -1, BedSamples, Samples, Outcome;
            public float QSum, Peak, ImmunityAtPeak, Speed;
            public int QN;
            public float Age;
            // Samples with no medicine of any kind on the map, and the best Medicine skill standing when it began.
            public int NoMedicineSamples;
            public int BestHealerSkill = -1;
            // Severity and immunity at the last hourly sample: an infection that leaves a living patient while it
            // was still ahead of their immunity was cut out (backlog 67), not beaten by the body.
            public float LastSeverity, LastImmunity;
            public bool Excised;
        }

        // Medicine on the map at every hourly sample (units of anything a healer could tend with).
        private long medicineUnits;
        private int medicineSamples, medicineEmptySamples;

        private readonly Dictionary<Hediff, Course> courses = new Dictionary<Hediff, Course>();
        private int currentMedicine, currentBestSkill;

        public void Sample(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            string era = Sim.Find.ResearchManager.CurrentEra?.defName ?? "-";
            int medicine = 0;
            IReadOnlyList<Thing> items = map.listerThings.ThingsInGroup(ThingRequestGroup.Item);
            for (int i = 0; i < items.Count; i++)
                if (items[i].Spawned && items[i].def.IsMedicine) medicine += items[i].stackCount;
            medicineUnits += medicine;
            medicineSamples++;
            if (medicine == 0) medicineEmptySamples++;
            currentMedicine = medicine;
            int best = 0;
            foreach (Pawn c in settlement.Citizens)
                if (!c.Dead && c.Spawned) best = System.Math.Max(best, c.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0);
            currentBestSkill = best;
            foreach (Pawn p in settlement.Citizens)
            {
                if (p.Dead)
                {
                    if (deadCounted.Add(p.thingIDNumber)) CountFatal(p);
                    continue;
                }
                if (!p.Spawned || p.Map != map) continue;
                List<Hediff> hediffs = p.health.hediffSet.hediffs;
                FollowCourses(p, hediffs, era);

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

        private void FollowCourses(Pawn p, List<Hediff> hediffs, string era)
        {
            foreach (Hediff h in hediffs)
            {
                if (h.def.defName != "WoundInfection") continue;
                if (!courses.TryGetValue(h, out Course? c))
                {
                    c = new Course { Era = era, Speed = p.ImmunityGainSpeed, Age = p.ageTracker.AgeBiologicalYearsFloat, BestHealerSkill = currentBestSkill };
                    courses[h] = c;
                }
                c.Samples++;
                c.LastSeverity = h.Severity;
                c.LastImmunity = p.health.immunity.GetImmunity(h.def);
                if (currentMedicine == 0) c.NoMedicineSamples++;
                if (SimWorld.AI.RestUtility.InBed(p)) c.BedSamples++;
                if (h.IsTended)
                {
                    if (c.FirstTendHours < 0) c.FirstTendHours = h.ageTicks / 2500;
                    c.QSum += h.TendQuality;
                    c.QN++;
                }
                if (h.Severity > c.Peak)
                {
                    c.Peak = h.Severity;
                    c.ImmunityAtPeak = p.health.immunity.GetImmunity(h.def);
                }
            }
        }

        /// <summary>Settles every open course whose infection is no longer on a living citizen.</summary>
        private void SettleCourses()
        {
            foreach (KeyValuePair<Hediff, Course> kv in courses)
            {
                Course c = kv.Value;
                if (c.Outcome != 0) continue;
                Hediff h = kv.Key;
                Pawn? who = h.pawn;
                if (who == null) { c.Outcome = 1; continue; }
                if (who.Dead)
                {
                    bool fatal = who.health.hediffSet.hediffs.Contains(h) && h.Severity >= h.def.lethalSeverity;
                    c.Outcome = fatal ? 2 : 3;
                    if (fatal && h.Severity > c.Peak) c.Peak = h.Severity;
                    continue;
                }
                if (!who.health.hediffSet.hediffs.Contains(h))
                {
                    c.Outcome = 1;
                    c.Excised = c.LastImmunity < 1f && c.LastSeverity > c.LastImmunity;
                }
            }
        }

        public string CourseLine()
        {
            SettleCourses();
            var all = new List<Course>(courses.Values);
            int beaten = 0, excised = 0, died = 0, other = 0, open = 0, never = 0, extreme = 0, inBed = 0, samples = 0, qn = 0, noMed = 0, skillN = 0;
            double skillSum = 0;
            double q = 0, speed = 0;
            var first = new List<int>();
            var eraDeaths = new Dictionary<string, int[]>();
            var eraSeen = new List<string>();
            foreach (Course c in all)
            {
                if (c.Excised) excised++;
                switch (c.Outcome) { case 1: beaten++; break; case 2: died++; break; case 3: other++; break; default: open++; break; }
                if (c.FirstTendHours < 0) never++; else first.Add(c.FirstTendHours);
                if (c.Peak >= 0.78f) extreme++;
                inBed += c.BedSamples;
                samples += c.Samples;
                q += c.QSum;
                qn += c.QN;
                noMed += c.NoMedicineSamples;
                if (c.BestHealerSkill >= 0) { skillSum += c.BestHealerSkill; skillN++; }
                speed += c.Speed;
                if (!eraDeaths.TryGetValue(c.Era, out int[]? e)) { e = new int[2]; eraDeaths[c.Era] = e; eraSeen.Add(c.Era); }
                e[0]++;
                if (c.Outcome == 2) e[1]++;
            }
            first.Sort();
            string F(double f) => first.Count == 0 ? "-" : first[(int)((first.Count - 1) * f)].ToString(CultureInfo.InvariantCulture);
            var peaks = new List<float>();
            foreach (Course c in all) if (c.Outcome == 1) peaks.Add(c.Peak);
            peaks.Sort();
            string P(double f) => peaks.Count == 0 ? "-" : peaks[(int)((peaks.Count - 1) * f)].ToString("0.00", CultureInfo.InvariantCulture);
            var sb = new StringBuilder("infection courses: ").Append(all.Count).Append(" (beaten ").Append(beaten).Append(" of which cut out ").Append(excised)
                .Append(", died of it ").Append(died).Append(", died otherwise ").Append(other).Append(", open ").Append(open)
                .Append("); first tend h median ").Append(F(0.5)).Append(" p90 ").Append(F(0.9)).Append(", never tended ").Append(never)
                .Append("; tend q ").Append(qn == 0 ? "-" : (q / qn).ToString("0.00", CultureInfo.InvariantCulture))
                .Append(", tended ").Append(Pct(qn, samples)).Append(" of hours")
                .Append(", no medicine on the map ").Append(Pct(noMed, samples)).Append(" of hours")
                .Append(", best healer skill ").Append(skillN == 0 ? "-" : (skillSum / skillN).ToString("0.0", CultureInfo.InvariantCulture))
                .Append("; in bed ").Append(Pct(inBed, samples))
                .Append("; immunity speed ").Append(all.Count == 0 ? "-" : (speed / all.Count).ToString("0.00", CultureInfo.InvariantCulture))
                .Append("; beaten peak median ").Append(P(0.5)).Append(" p90 ").Append(P(0.9)).Append(", reached extreme ").Append(extreme)
                .Append("; medicine on hand mean ").Append(medicineSamples == 0 ? "-" : ((double)medicineUnits / medicineSamples).ToString("0", CultureInfo.InvariantCulture))
                .Append(", none ").Append(Pct(medicineEmptySamples, medicineSamples)).Append(" of hours")
                .Append("; by era [");
            for (int i = 0; i < eraSeen.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                int[] e = eraDeaths[eraSeen[i]];
                sb.Append(eraSeen[i]).Append(' ').Append(e[1]).Append('/').Append(e[0]);
            }
            return sb.Append(']').ToString();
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
