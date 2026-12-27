using System.Globalization;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// The write half of the outlaw seam: dealing with a loose band without fighting it (<see cref="OutlawDealings"/>).
    /// See <see cref="OutlawBandView"/> for the read half.
    ///
    /// <para/><b>Both pass the lever test because the path is the simulation's own.</b> A toll is silver out of the
    /// town's own stores, and the band's own count of turns got away with carries what it teaches them; a pardon is
    /// answered by as many as the town's own larder and the band's own record would tempt, and those who settle are
    /// generated and housed the way any newcomer is. No value is set from here.
    ///
    /// <para/><b>Refusals: only the impossible</b>, in the simulation's words: no band loose, roads already quiet, not
    /// silver enough for the toll, a pardon offered too lately to be heard, a starving town. A toll that teaches the band
    /// to come back bigger, and a pardon nobody will take, are unwise, and are not refused.
    /// </summary>
    public static partial class GodCommands
    {
        /// <summary>Pays the outlaw band its toll (<see cref="OutlawBandView.Toll"/>) from the town on
        /// <paramref name="settlementTile"/> to keep off the roads for <see cref="OutlawDealings.QuietDays"/> days.</summary>
        public static GodCommandResult PayOutlaws(int settlementTile)
        {
            World.Settlement? town = OurTown(settlementTile, out GodCommandResult? failure);
            if (town == null) return failure!;
            string? refusal = OutlawDealings.PayRefusal(town);
            if (refusal != null) return GodCommandResult.Refused(refusal);
            int paid = OutlawDealings.Pay(town);
            return GodCommandResult.Done(town.name + " paid the outlaws " + paid.ToString(CultureInfo.InvariantCulture)
                + " silver. They keep off the roads for " + OutlawDealings.QuietDays.ToString(CultureInfo.InvariantCulture)
                + " days.");
        }

        /// <summary>Offers the outlaw band a pardon from the town on <paramref name="settlementTile"/>: as many as
        /// <see cref="OutlawBandView.PardonTakers"/> take it, half of them settle in the town, the rest go home.</summary>
        public static GodCommandResult PardonOutlaws(int settlementTile)
        {
            World.Settlement? town = OurTown(settlementTile, out GodCommandResult? failure);
            if (town == null) return failure!;
            string? refusal = OutlawDealings.PardonRefusal(town);
            if (refusal != null) return GodCommandResult.Refused(refusal);
            OutlawDealings.PardonResult r = OutlawDealings.Pardon(town);
            if (r.Takers <= 0) return GodCommandResult.Done("Nobody took the pardon.");
            return GodCommandResult.Done(r.Takers.ToString(CultureInfo.InvariantCulture) + " of "
                + r.Band.ToString(CultureInfo.InvariantCulture) + " outlaws took the pardon; "
                + r.Settled.ToString(CultureInfo.InvariantCulture) + " settled in " + town.name + "."
                + (r.Broken ? " The band is broken." : ""));
        }

        private static World.Settlement? OurTown(int tile, out GodCommandResult? failure)
        {
            failure = null;
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null)
            {
                failure = GodCommandResult.Refused("No player civilization exists yet.");
                return null;
            }
            World.Settlement? town = AttentionManager.SettlementAt(tile);
            if (town == null)
            {
                failure = GodCommandResult.UnknownSettlement(tile);
                return null;
            }
            if (!ReferenceEquals(town.faction, player))
            {
                failure = GodCommandResult.Refused(town.name + " is not ours.");
                return null;
            }
            return town;
        }
    }
}
