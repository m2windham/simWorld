using SimWorld.Defs;
using SimWorld.GreatWorks;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    public sealed partial class GodViewSnapshot
    {
        private GreatWorkView? greatWork;

        /// <summary>
        /// The town's great work (<see cref="GreatWorkProject"/>): whether it may be begun and why not, or its stage,
        /// how far along it is and what it waits on. Read once and kept on this snapshot. Null with no game running.
        /// </summary>
        public GreatWorkView? GreatWork
        {
            get
            {
                if (greatWork == null) greatWork = BuildGreatWork();
                return greatWork;
            }
        }

        private static GreatWorkView? BuildGreatWork()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return null;
            GreatWorkProject work = game.GreatWork;
            GreatWorkDef? def = work.Def ?? DefDatabase<GreatWorkDef>.GetNamedSilentFail(GreatWorkCommandDefName);
            if (def == null) return null;

            string label = GreatWorkProject.RecapLabel(def);
            int count = def.stages.Count;
            if (work.State == GreatWorkState.NotStarted)
            {
                string? refusal = work.StartRefusal(def, game.HomeSettlement()?.InteriorMap);
                return new GreatWorkView(def.defName, label, GreatWorkStatus.NotStarted, refusal == null,
                    refusal ?? "Begin the " + GreatWorkProject.LabelOf(def) + ". It will take many seasons.",
                    0, count, "", 0f, 0f, "", "", 0, 0);
            }

            float total = 0f;
            float done = 0f;
            for (int i = 0; i < count; i++)
            {
                float h = def.stages[i].builderDays * GreatWorkTuning.HoursPerBuilderDay;
                total += h;
                if (i < work.Stage) done += h;
            }
            if (work.State == GreatWorkState.Finished)
            {
                string site = count > 0 && def.stages[count - 1].building != null ? def.stages[count - 1].building!.defName : "";
                return new GreatWorkView(def.defName, label, GreatWorkStatus.Finished, false, "Your town has raised the "
                    + GreatWorkProject.LabelOf(def) + ".", count, count, "", 1f, 1f, "Finished",
                    site, GameDay.Number(work.StartedTick), GameDay.Number(work.FinishedTick));
            }

            GreatWorkStage stage = def.stages[work.Stage];
            float needed = work.HoursNeeded;
            float stagePct = needed > 0f ? System.Math.Min(1f, work.HoursDone / needed) : 0f;
            done += System.Math.Min(work.HoursDone, needed);
            string now = work.Stage > 0 && def.stages[work.Stage - 1].building != null
                ? def.stages[work.Stage - 1].building!.defName
                : def.siteDef?.defName ?? "";
            bool waiting = work.Wait != GreatWorkWait.None;
            return new GreatWorkView(def.defName, label, waiting ? GreatWorkStatus.Waiting : GreatWorkStatus.Building, false,
                "The " + GreatWorkProject.LabelOf(def) + " is under way.", work.Stage + 1, count, Cap(stage.label), stagePct,
                total > 0f ? done / total : 0f, WaitLine(work), now, GameDay.Number(work.StartedTick), 0);
        }

        /// <summary>The one great work content ships today; the command begins it.</summary>
        internal const string GreatWorkCommandDefName = "Monument";

        private static string WaitLine(GreatWorkProject work)
        {
            switch (work.Wait)
            {
                case GreatWorkWait.Materials: return "Needs " + work.WaitingOn;
                case GreatWorkWait.Builders: return "No spare builders";
                case GreatWorkWait.Hunger: return "Paused: the town is hungry";
                case GreatWorkWait.Frost: return "Paused: frost, mortar won't set";
                case GreatWorkWait.War: return "Paused: raiders near";
                case GreatWorkWait.NoTown: return "No town to build in";
                case GreatWorkWait.Reserve: return "Waiting for spare " + work.WaitingOn + ": the rest is kept for fires and building";
                default: return "Builders at work";
            }
        }

        private static string Cap(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
