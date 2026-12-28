using System.Globalization;

using SimWorld.Director;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.God.View
{
    /// <summary>The road watch on the outlaw row (<see cref="RoadWatch"/>): whether one is out, what posting one would
    /// take, and the commands' own answers (<see cref="GodCommands.PostRoadWatch"/>, <see cref="GodCommands.EndRoadWatch"/>).</summary>
    public sealed partial class OutlawBandView
    {
        /// <summary>True while a watch is out on the roads.</summary>
        public bool WatchPosted { get; private set; }

        /// <summary>How many are out on the roads now; 0 when no watch is.</summary>
        public int Watchmen { get; private set; }

        /// <summary>How many a watch against this band takes off work: one for every two outlaws, 2 to 8.</summary>
        public int WatchNeeded { get; private set; }

        /// <summary>The chance in a hundred that the watch (posted, or as it would be posted) turns the band back.</summary>
        public int WatchTurnBackPercent { get; private set; }

        /// <summary>Bands the watch has turned back, ever.</summary>
        public int WatchTurnedBack { get; private set; }

        public bool CanPostWatch { get; private set; }

        /// <summary>Why a watch cannot be posted now, in the simulation's words; empty when it can.</summary>
        public string PostWatchReason { get; private set; } = "";

        public bool CanEndWatch { get; private set; }

        /// <summary>Why the watch cannot be ended now; empty when it can.</summary>
        public string EndWatchReason { get; private set; } = "";

        /// <summary>A short label for posting a watch, with its cost.</summary>
        public string PostWatchLabel => "Watch the roads: " + WatchNeeded.ToString(CultureInfo.InvariantCulture)
            + " off work in turns, fed from our stores. Turns back about " + WatchTurnBackPercent.ToString(CultureInfo.InvariantCulture)
            + " in 100 bands.";

        /// <summary>A short label for ending the watch.</summary>
        public string EndWatchLabel => "End the watch: " + Watchmen.ToString(CultureInfo.InvariantCulture) + " come home to work.";

        /// <summary>How many a watch from <paramref name="town"/> needs against the band as it stands.</summary>
        internal static int WatchNeededFor(CoreSettlement town) => RoadWatch.SizeFor(Find.Storyteller.raidAftermath.Outlaws.BandNow);

        internal void AttachWatch(CoreSettlement town)
        {
            RoadWatch w = Find.Storyteller.raidAftermath.Watch;
            int band = Find.Storyteller.raidAftermath.Outlaws.BandNow;
            WatchPosted = w.Posted;
            Watchmen = w.WatchmenFor(town);
            WatchNeeded = WatchNeededFor(town);
            WatchTurnBackPercent = (int)System.Math.Round(100f * RoadWatch.TurnBackChance(w.Posted ? w.Watchmen : WatchNeeded, band));
            WatchTurnedBack = w.TimesTurnedBack;
            string? post = w.PostRefusal(town, WatchNeeded);
            CanPostWatch = post == null;
            PostWatchReason = post ?? "";
            string? end = w.Posted && w.TownTile != town.tile ? "The watch is out on another town's roads." : w.EndRefusal();
            CanEndWatch = end == null;
            EndWatchReason = end ?? "";
        }
    }
}
