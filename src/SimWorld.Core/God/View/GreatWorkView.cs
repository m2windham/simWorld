namespace SimWorld.God.View
{
    /// <summary>Where the great work stands, for the god view (<see cref="GodViewSnapshot.GreatWork"/>).</summary>
    public enum GreatWorkStatus
    {
        /// <summary>Not begun. <see cref="GreatWorkView.CanStart"/> says whether it may be.</summary>
        NotStarted,

        /// <summary>Work went on at the last hourly read.</summary>
        Building,

        /// <summary>Begun, but held up (<see cref="GreatWorkView.WaitingOn"/> says by what).</summary>
        Waiting,

        /// <summary>Raised.</summary>
        Finished,
    }

    /// <summary>
    /// The town's great work as values: which one, which stage, how far along, and what it waits on in one short
    /// line. Every handle is a defName; the host draws <see cref="SiteDefName"/> on the map like any building.
    /// </summary>
    public sealed class GreatWorkView
    {
        internal GreatWorkView(string defName, string label, GreatWorkStatus status, bool canStart, string startReason,
            int stage, int stageCount, string stageLabel, float stagePercent, float percent, string waitingOn,
            string siteDefName, int startedDay, int finishedDay)
        {
            DefName = defName;
            Label = label;
            Status = status;
            CanStart = canStart;
            StartReason = startReason;
            Stage = stage;
            StageCount = stageCount;
            StageLabel = stageLabel;
            StagePercent = stagePercent;
            Percent = percent;
            WaitingOn = waitingOn;
            SiteDefName = siteDefName;
            StartedDay = startedDay;
            FinishedDay = finishedDay;
        }

        /// <summary>The great work's defName ("Monument").</summary>
        public string DefName { get; }

        /// <summary>Its name as the player reads it: "Monument".</summary>
        public string Label { get; }

        public GreatWorkStatus Status { get; }

        /// <summary>True when <see cref="GodCommands.StartGreatWork"/> would begin it now.</summary>
        public bool CanStart { get; }

        /// <summary>Why it cannot be begun, or a line for beside the button when it can. Show it verbatim.</summary>
        public string StartReason { get; }

        /// <summary>The stage under way, counted from 1; <see cref="StageCount"/> once finished, 0 before it starts.</summary>
        public int Stage { get; }

        public int StageCount { get; }

        /// <summary>The stage under way: "Foundations", "Walls", "Crown"; empty before it starts.</summary>
        public string StageLabel { get; }

        /// <summary>How far the stage under way is, 0 to 1 (its builder-hours).</summary>
        public float StagePercent { get; }

        /// <summary>How far the whole work is, 0 to 1, by builder-hours across every stage.</summary>
        public float Percent { get; }

        /// <summary>One short line on what holds it up ("Needs stone, wood", "No spare builders", "Frost: mortar
        /// won't set"), or what it is doing ("Builders at work"). Empty before it starts.</summary>
        public string WaitingOn { get; }

        /// <summary>What stands on the site now (a ThingDef's defName), empty before it starts.</summary>
        public string SiteDefName { get; }

        /// <summary>The day it was begun, counted from 1; 0 before.</summary>
        public int StartedDay { get; }

        /// <summary>The day it was finished, counted from 1; 0 before.</summary>
        public int FinishedDay { get; }
    }
}
