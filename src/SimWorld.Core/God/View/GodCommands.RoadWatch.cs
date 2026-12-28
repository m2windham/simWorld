using System.Globalization;

using SimWorld.Director;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// The road watch half of the outlaw seam (<see cref="RoadWatch"/>): post watchmen on the roads, or bring them home.
    /// Read on <see cref="OutlawBandView"/> beside paying and pardoning.
    ///
    /// <para/><b>The lever test.</b> The watchmen are the town's own fighters, taken off the map the way a posse is, fed
    /// from the town's own stores, and the band meets them through the raid director's own robbery path. No value is set
    /// from here. <b>Refusals: only the impossible</b>: a watch already out, too few fit to go, none out to end. Posting a
    /// watch with no band loose costs hands for nothing, and is the player's call.
    /// </summary>
    public static partial class GodCommands
    {
        /// <summary>Posts a watch on the roads from the town on <paramref name="settlementTile"/>: as many as
        /// <see cref="OutlawBandView.WatchNeeded"/>, taken off work in turns until the watch is ended.</summary>
        public static GodCommandResult PostRoadWatch(int settlementTile)
        {
            World.Settlement? town = OurTown(settlementTile, out GodCommandResult? failure);
            if (town == null) return failure!;
            RoadWatch watch = Find.Storyteller.raidAftermath.Watch;
            if (watch.Posted) return GodCommandResult.NoChange("A watch is already out on the roads.");
            int wanted = OutlawBandView.WatchNeededFor(town);
            string? refusal = watch.PostRefusal(town, wanted);
            if (refusal != null) return GodCommandResult.Refused(refusal);
            watch.Post(town, wanted);
            return GodCommandResult.Done(wanted.ToString(CultureInfo.InvariantCulture) + " from " + town.name
                + " went out to watch the roads.");
        }

        /// <summary>Ends the watch on the roads of the town on <paramref name="settlementTile"/> and brings the watchmen
        /// home to work.</summary>
        public static GodCommandResult EndRoadWatch(int settlementTile)
        {
            World.Settlement? town = OurTown(settlementTile, out GodCommandResult? failure);
            if (town == null) return failure!;
            RoadWatch watch = Find.Storyteller.raidAftermath.Watch;
            if (!watch.Posted || watch.TownTile != town.tile) return GodCommandResult.NoChange("No watch is out on the roads into " + town.name + ".");
            int back = watch.Watchmen;
            watch.End();
            return GodCommandResult.Done(back.ToString(CultureInfo.InvariantCulture) + " watchmen came home to " + town.name + ".");
        }
    }
}
