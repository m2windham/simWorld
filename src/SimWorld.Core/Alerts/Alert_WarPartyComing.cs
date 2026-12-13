using System.Collections.Generic;
using System.Text;

using SimWorld.Director;
using SimWorld.Map;
using SimWorld.Sim;

namespace SimWorld.Alerts
{
    /// <summary>
    /// "War party coming": a band the watch has sighted (<see cref="RaidForewarning"/>) is on the road to this town
    /// and has not arrived. The warning letter is read once and then sits in the stack; a real town kept the threat in
    /// front of everyone until it came (the beacon stayed lit, the bell kept ringing, the radio kept reporting). So the
    /// alert stays up from the sighting until the band arrives or turns back, with what the town was told: who, how
    /// many, from where, and when they should come. Only the told estimate is shown, never the true count or arrival.
    /// </summary>
    public sealed class Alert_WarPartyComing : Alert
    {
        public override AlertPriority Priority => AlertPriority.High;

        public override string DefaultLabel => "War party coming";

        /// <summary>Up while any band is coming, pointing at the middle of each edge the watch named (one cell per
        /// side, in the order the bands were sighted) so the host can show where to look and where to stand.</summary>
        public override AlertReport GetReport(AlertContext context)
        {
            List<PendingWarParty> coming = Coming(context.SettlementTile, Find.TickManager.TicksGame);
            if (coming.Count == 0) return AlertReport.Inactive;
            List<IntVec3> cells = EdgeCells(coming, context.Map);
            return cells.Count > 0 ? AlertReport.AtCells(cells) : AlertReport.ActiveWithoutCulprits;
        }

        /// <summary>The middle of each map edge these bands were seen coming from, each side once; none for a band
        /// whose side is not known.</summary>
        public static List<IntVec3> EdgeCells(IReadOnlyList<PendingWarParty> coming, Map.Map? map)
        {
            var cells = new List<IntVec3>();
            foreach (PendingWarParty p in coming)
            {
                IntVec3? cell = RaidForewarning.EdgeMiddle(p.side, map);
                if (cell.HasValue && !cells.Contains(cell.Value)) cells.Add(cell.Value);
            }
            return cells;
        }

        public override string GetLabel(AlertContext context, AlertReport report)
        {
            int count = Coming(context.SettlementTile, Find.TickManager.TicksGame).Count;
            return count > 1 ? count + " war parties coming" : DefaultLabel;
        }

        public override string GetExplanation(AlertContext context, AlertReport report)
        {
            int now = Find.TickManager.TicksGame;
            List<PendingWarParty> coming = Coming(context.SettlementTile, now);
            var text = new StringBuilder();
            foreach (PendingWarParty p in coming)
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(Line(p, now));
            }
            text.Append(RaidForewarning.UnderArms()
                ? "\nThe town is under arms."
                : "\nTake up arms would put a weapon in every hand before they come.");
            return text.ToString();
        }

        /// <summary>One band as the watch reported it: "Steel Vale: about 25, maybe more, from the west, expected in
        /// about a day." An army on campaign says so; a band past its told hour is "expected any hour now".</summary>
        public static string Line(PendingWarParty p, int now)
        {
            string who = p.faction == null || string.IsNullOrEmpty(p.faction.name) ? "Raiders" : p.faction.name;
            int left = p.ToldArriveTick - now;
            string when = left > 0 ? "expected " + RaidForewarning.WhenText(left) : "expected any hour now";
            return who + (p.campaign ? " (an army on campaign)" : "") + ": " + RaidForewarning.RoughSize(p.toldSize)
                + ", from the " + RaidForewarning.SideName(p.side) + ", " + when + ".";
        }

        /// <summary>The bands on the road to the town on <paramref name="settlementTile"/>: sighted, not yet arrived,
        /// and not turned back by a truce or a peace made since.</summary>
        public static List<PendingWarParty> Coming(int settlementTile, int now)
        {
            var coming = new List<PendingWarParty>();
            IReadOnlyList<PendingWarParty>? pending = Find.Storyteller?.raidAftermath?.Forewarning?.Pending;
            if (pending == null) return coming;
            for (int i = 0; i < pending.Count; i++)
            {
                PendingWarParty p = pending[i];
                if (p.settlementTile != settlementTile || p.faction == null) continue;
                if (now >= p.arriveTick) continue;
                if (RaidForewarning.WhyTurnedBack(p.faction) != null) continue;
                coming.Add(p);
            }
            return coming;
        }
    }
}
