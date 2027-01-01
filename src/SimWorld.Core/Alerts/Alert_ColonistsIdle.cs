using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.AI;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Alerts
{
    /// <summary>
    /// "Colonists idle" (RimWorld: <c>RimWorld.Alert_ColonistsIdle</c>): colonists with nothing to do.
    ///
    /// <para/>RimWorld reads <c>Pawn_MindState.IsIdle</c>, which tracks the <c>JobTag.Idle</c> of the last job
    /// taken. This port's <see cref="JobTag"/> is carried but never set, so idleness is read from the job
    /// itself: wandering (<see cref="JobDefOf.GotoWander"/>, what the bottom of the humanlike think tree hands
    /// a pawn with nothing better) while sane and on their feet. A wander inside a mental state is a break,
    /// not idleness, and is left to the break alerts. RimWorld's own alert also stays quiet for the first
    /// day of a game; that gate is not ported.
    ///
    /// <para/><b>The explanation says why, not RimWorld's "check work priorities".</b> RimWorld's advice assumes a
    /// player who has not yet designated the work. Here the settlement's own initiatives place the work, so a
    /// citizen wandering almost always has work switched on and nothing of it to do: measured on seed 7 (play
    /// harness, days 40 to 143, a sample every two daylight hours), every routine work giver an idle citizen had
    /// was asked whether it had a job for them, and 2,788 of 3,207 samples found none, the rest being jobs that
    /// appeared inside the few hundred ticks of a wander. Pointing that player at the priorities table sent a beta
    /// tester looking for a setting that was not wrong ("What am I supposed to prioritise when there's nothing to
    /// do?"). So the culprits are grouped by <see cref="IdleReason.KindOf"/>, the same reading the citizen panel
    /// gives one at a time, and each group says its own cause and its own lever. Wording is SimWorld's own.
    /// </summary>
    public sealed class Alert_ColonistsIdle : Alert
    {
        public override AlertPriority Priority => AlertPriority.Medium;

        public override string DefaultLabel => "Citizens idle";

        internal static bool IsIdle(Pawn p) =>
            !p.Downed && !p.InMentalState && p.jobs?.curJob?.def == JobDefOf.GotoWander;

        public override AlertReport GetReport(AlertContext context) => ColonistsWhere(context, IsIdle);

        public override string GetLabel(AlertContext context, AlertReport report) =>
            report.Culprits.Count.ToString(CultureInfo.InvariantCulture)
            + (report.Culprits.Count == 1 ? " citizen idle" : " citizens idle");

        /// <summary>The heading for citizens whose work is caught up.</summary>
        internal const string CaughtUpHeading =
            "Work is caught up: nothing these citizens are set to do needs doing right now. They take on whatever you build, order or decree next:";

        /// <summary>The heading for citizens with every kind of work switched off: the one case the priorities fix.</summary>
        internal const string AllOffHeading = "Every kind of work is switched off for these citizens. Check work priorities:";

        internal const string RestDayHeading = "A day of rest by your decree, so no routine work:";

        internal const string ColdHeading = "Too cold out for these children, so they are kept off outdoor work:";

        internal const string OtherHeading = "Not taking on work:";

        public override string GetExplanation(AlertContext context, AlertReport report)
        {
            var groups = new Dictionary<string, List<Thing>>();
            var order = new List<string>();
            bool builderCaughtUp = false;
            for (int i = 0; i < report.Culprits.Count; i++)
            {
                Thing culprit = report.Culprits[i];
                IdleKind kind = culprit is Pawn pawn ? IdleReason.KindOf(pawn) : IdleKind.CaughtUp;
                string heading = kind switch
                {
                    IdleKind.AllWorkOff => AllOffHeading,
                    IdleKind.RestDay => RestDayHeading,
                    IdleKind.KeptInFromCold => ColdHeading,
                    IdleKind.TakesNoWork or IdleKind.WillDoNoWork => OtherHeading,
                    _ => CaughtUpHeading,
                };
                if (heading == CaughtUpHeading && culprit is Pawn builder
                    && builder.workSettings != null && builder.workSettings.WorkIsActive(WorkTypeDefOf.Construction))
                {
                    builderCaughtUp = true;
                }
                if (!groups.TryGetValue(heading, out List<Thing>? list))
                {
                    groups[heading] = list = new List<Thing>();
                    order.Add(heading);
                }
                list.Add(culprit);
            }

            var text = new StringBuilder();
            for (int g = 0; g < order.Count; g++)
            {
                if (g > 0) text.Append("\n\n");
                text.Append(order[g]).Append(CulpritList(AlertReport.CulpritsAre(groups[order[g]])));
                if (order[g] == CaughtUpHeading && builderCaughtUp)
                {
                    // A site held for want of material or research is work the builders would have, so name it.
                    string? held = IdleReason.HeldBuildingOn(context.Map);
                    if (held != null) text.Append("\nBuilding is held up: ").Append(held);
                }
            }
            return text.ToString();
        }
    }
}
