using System.Globalization;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>
    /// The write half of the strike seam: sending a war party from one of our towns at a raiders' camp
    /// (backlog 72). See <c>GodViewSnapshot.Strike.cs</c> for the read half and <see cref="PunitiveStrike"/> for the
    /// rule and the history behind it.
    ///
    /// <para/><b>It passes the lever test because the path is the simulation's own.</b> The command names a town, a
    /// camp and a number, and nothing else: the town's own best fighters muster, its own granary provisions them, the
    /// march takes the days a raid between the same two places takes, the fight is resolved against the camp's real
    /// head count, and the dead on both sides are real deaths (<see cref="StrikeParty"/>). No value is set from here.
    ///
    /// <para/><b>Refusals, as for every command on this seam: only the impossible</b>, in the simulation's words
    /// (<see cref="PunitiveStrike.Refusal(World.Settlement, World.Settlement, Faction, int)"/>, which the view's option
    /// reads too). A party of three against a band of forty is not refused. Diplomacy is not refused for being unwise
    /// either (<c>GodCommands.Diplomacy.cs</c>), and a strike is diplomacy by other means.
    /// </summary>
    public static partial class GodCommands
    {
        /// <summary>
        /// Sends <paramref name="fighters"/> of the best fighters of the town on <paramref name="fromSettlementTile"/>
        /// against the camp on <paramref name="campTile"/>. Both tiles come off <see cref="StrikeOptionView"/>; the
        /// most the town can send is its <see cref="StrikeOptionView.AbleFighters"/>.
        /// </summary>
        public static GodCommandResult StrikeCamp(int fromSettlementTile, int campTile, int fighters)
        {
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null) return GodCommandResult.Refused("No player civilization exists yet.");

            World.Settlement? town = AttentionManager.SettlementAt(fromSettlementTile);
            if (town == null) return GodCommandResult.UnknownSettlement(fromSettlementTile);
            World.Settlement? camp = AttentionManager.SettlementAt(campTile);
            if (camp == null) return GodCommandResult.UnknownSettlement(campTile);

            string? refusal = PunitiveStrike.Refusal(town, camp, player, fighters);
            if (refusal != null) return GodCommandResult.Refused(refusal);

            StrikeParty party = PunitiveStrike.Launch(town, camp, player, fighters);
            float days = (party.ArriveTick - party.DepartTick) / (float)GenDate.TicksPerDay;
            string food = party.Provisioned >= 0.999f
                ? "carrying food for the whole march"
                : party.Provisioned <= 0.001f
                    ? "with no food from the granary to carry"
                    : "carrying food for " + (party.Provisioned * 100f).ToString("0", CultureInfo.InvariantCulture) + "% of the march";
            return GodCommandResult.Done(
                PunitiveStrike.Num(party.Sent) + (party.Sent == 1 ? " fighter" : " fighters") + " left " + town.name
                + " to strike " + (camp.faction?.name ?? "the band") + " at " + camp.name + ": "
                + PunitiveStrike.Days(days) + " days' march each way, " + food + ".");
        }
    }
}
