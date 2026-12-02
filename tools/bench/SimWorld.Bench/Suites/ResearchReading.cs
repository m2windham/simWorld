using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Research pace (backlog item 33): who studies, for how long, at what speed, and the points that buys, against
    /// what the era pricing assumed (<c>Eras.xml</c>: about 600 a day with one bench and 390 a bench beyond). Sampled
    /// every <see cref="Every"/> ticks: a citizen counts as studying while a research job holds them standing at a
    /// bench, and the points are their research speed over the interval at RimWorld's rate per work tick. The
    /// effective column is the progress the projects actually gained, after the cost factors. Printed once per
    /// <see cref="ArcSuite"/> sample, and per era at the end.
    /// </summary>
    internal sealed class ResearchReading
    {
        public const int Every = 250;

        private sealed class Window
        {
            public int Samples;
            public int Studying;
            public float Speed;
            public float Intellect;
            public int Benches;
            public int Citizens;
            public float Effective;
            public readonly HashSet<int> Who = new HashSet<int>();
        }

        private Window period = new Window();
        private readonly Dictionary<string, Window> byEra = new Dictionary<string, Window>();
        private readonly List<string> eraOrder = new List<string>();
        private float lastProgress = -1f;

        public void Sample(SimWorld.World.Settlement settlement)
        {
            ResearchManager research = Find.ResearchManager;
            string era = research.CurrentEra?.defName ?? "-";
            if (!byEra.TryGetValue(era, out Window? eraWindow))
            {
                eraWindow = new Window();
                byEra[era] = eraWindow;
                eraOrder.Add(era);
            }

            float progress = 0f;
            foreach (ResearchProjectDef p in research.AllProjects) progress += System.Math.Min(research.GetProgress(p), p.baseCost);
            float gained = lastProgress < 0f ? 0f : System.Math.Max(0f, progress - lastProgress);
            lastProgress = progress;

            int studying = 0;
            float speed = 0f, intellect = 0f;
            var who = new List<int>();
            foreach (Pawn pawn in settlement.Citizens)
            {
                if (!pawn.Spawned || pawn.jobs?.curDriver is not JobDriver_Research) continue;
                if (pawn.pather != null && pawn.pather.Moving) continue;
                studying++;
                speed += pawn.GetStatValue(StatDefOf.ResearchSpeed);
                intellect += pawn.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
                who.Add(pawn.thingIDNumber);
            }

            int benches = settlement.InteriorMap?.listerThings.ThingsOfDef(ResearchWorkDefOf.ResearchBench).Count ?? 0;
            foreach (Window w in new[] { period, eraWindow })
            {
                w.Samples++;
                w.Studying += studying;
                w.Speed += speed;
                w.Intellect += intellect;
                w.Benches += benches;
                w.Citizens += settlement.Citizens.Count;
                w.Effective += gained;
                foreach (int id in who) w.Who.Add(id);
            }
        }

        private static float SamplesPerDay => GenDate.TicksPerDay / (float)Every;

        /// <summary>Raw points a day: research speed summed over the studying samples, over the window's days.</summary>
        private static float RawPerDay(Window w) =>
            w.Samples == 0 ? 0f : w.Speed * Every * ResearchManager.ResearchPointsPerWorkTick / (w.Samples / SamplesPerDay);

        private static string Describe(Window w)
        {
            if (w.Samples == 0) return "no samples";
            float days = w.Samples / SamplesPerDay;
            float hoursPerDay = w.Studying / (float)w.Samples * 24f;
            return "study " + Report.Num(hoursPerDay, 1) + " h/day"
                + " (" + Report.Num(w.Studying / (float)w.Samples, 2) + " at a time, " + w.Who.Count + " people)"
                + ", speed " + (w.Studying == 0 ? "-" : Report.Num(w.Speed / w.Studying, 2))
                + ", intellect " + (w.Studying == 0 ? "-" : Report.Num(w.Intellect / w.Studying, 1))
                + ", benches " + Report.Num(w.Benches / (float)w.Samples, 1)
                + ", citizens " + Report.Num(w.Citizens / (float)w.Samples, 0)
                + ", raw " + Report.Num(RawPerDay(w), 0) + "/day"
                + ", effective " + Report.Num(w.Effective / days, 0) + "/day";
        }

        public string Line()
        {
            string line = "research: " + Describe(period);
            period = new Window();
            return line;
        }

        public string Summary()
        {
            var sb = new StringBuilder("research pace by era (assumed: 600/day with one bench, 390 a bench beyond):");
            foreach (string era in eraOrder)
            {
                Window w = byEra[era];
                sb.Append("\n  ").Append(era).Append(", ").Append(Report.Num(w.Samples / SamplesPerDay, 0)).Append(" days: ")
                    .Append(Describe(w));
            }
            return sb.ToString();
        }
    }
}
