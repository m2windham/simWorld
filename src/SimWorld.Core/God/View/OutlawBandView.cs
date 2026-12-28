using System.Collections.Generic;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.God.View
{
    /// <summary>
    /// The outlaw band, as the player reads it, and the two ways of dealing with it short of a posse
    /// (<see cref="OutlawDealings"/>): pay them off (<see cref="GodCommands.PayOutlaws"/>) or offer a pardon
    /// (<see cref="GodCommands.PardonOutlaws"/>). The posse itself is a quest offer and is read where quests are.
    ///
    /// <para/><b>The view offers what the commands would do and nothing else.</b> <see cref="CanPay"/> and
    /// <see cref="CanPardon"/> are true exactly when the command does it; when false, <see cref="PayReason"/> and
    /// <see cref="PardonReason"/> are the command's own refusal, word for word, read from the one place both read it.
    /// </summary>
    public sealed partial class OutlawBandView
    {
        internal OutlawBandView(
            int townTile, string townName, int band, int firstBand, bool attacksTown, int quietDaysLeft, bool quietPaid,
            int timesPaid, string line, int toll, bool canPay, string payReason, int pardonTakers, bool canPardon,
            string pardonReason)
        {
            TownTile = townTile;
            TownName = townName;
            Band = band;
            FirstBand = firstBand;
            AttacksTown = attacksTown;
            QuietDaysLeft = quietDaysLeft;
            QuietPaid = quietPaid;
            TimesPaid = timesPaid;
            Line = line;
            Toll = toll;
            CanPay = canPay;
            PayReason = payReason;
            PardonTakers = pardonTakers;
            CanPardon = canPardon;
            PardonReason = pardonReason;
        }

        /// <summary>The town the band robs: the handle both commands take.</summary>
        public int TownTile { get; }

        public string TownName { get; }

        /// <summary>About how many outlaws are in the band now; 0 when none is loose.</summary>
        public int Band { get; }

        /// <summary>How many robbed the first time, before it grew; 0 when none is loose.</summary>
        public int FirstBand { get; }

        /// <summary>True when the band is now big enough to attack the town rather than keep to the roads.</summary>
        public bool AttacksTown { get; }

        /// <summary>Days the roads stay quiet (paid off, or a pardon broke the band); 0 when they are not.</summary>
        public int QuietDaysLeft { get; }

        /// <summary>True when that quiet was paid for.</summary>
        public bool QuietPaid { get; }

        /// <summary>How many times the town has paid outlaws off. Each one raises the next toll.</summary>
        public int TimesPaid { get; }

        /// <summary>One plain line: the band's size, how it has grown, and what it means. Empty when there is nothing to tell.</summary>
        public string Line { get; }

        /// <summary>Silver the band asks to keep off the roads.</summary>
        public int Toll { get; }

        public bool CanPay { get; }

        /// <summary>Why the band cannot be paid now, in the simulation's words; empty when it can.</summary>
        public string PayReason { get; }

        /// <summary>A short label for the pay choice, with its cost and its catch.</summary>
        public string PayLabel => "Pay them off: " + TollWords + ". They stay away " + OutlawDealings.QuietDays.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " days, then come back bigger and ask more.";

        /// <summary>How many of the band would take a pardon now.</summary>
        public int PardonTakers { get; }

        /// <summary>True when a pardon has some chance of a taker though <see cref="PardonTakers"/> rounds to none:
        /// who comes in is drawn (<see cref="OutlawDealings.DrawTakers"/>), so "none would take it" would be untrue.</summary>
        public bool PardonMightTake { get; private set; }

        public bool CanPardon { get; }

        /// <summary>Why a pardon cannot be offered now, in the simulation's words; empty when it can.</summary>
        public string PardonReason { get; }

        /// <summary>A short label for the pardon choice, with what it would come to and its catch.</summary>
        public string PardonLabel => PardonTakers <= 0
            ? (PardonMightTake
                ? "Offer a pardon: perhaps one would take it. More take it when food is plentiful."
                : "Offer a pardon: none would take it now. More take it when food is plentiful.")
            : "Offer a pardon: about " + PardonTakers.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of "
              + Band.ToString(System.Globalization.CultureInfo.InvariantCulture)
              + " would take it. Half settle here, and the town feeds them.";

        /// <summary>The band's row, or null when no band has robbed the roads, none is being kept off them and no watch is
        /// out.</summary>
        internal static OutlawBandView? Now()
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null || Find.World == null) return null;
            OutlawBoldness b = Find.Storyteller.raidAftermath.Outlaws;
            int now = Find.TickManager.TicksGame;
            bool quiet = now < b.QuietUntilTick;
            RoadWatch watch = Find.Storyteller.raidAftermath.Watch;
            if (!b.BandLoose && !quiet && !watch.Posted) return null;

            CoreSettlement? town = Town(player, watch.Posted ? watch.TownTile : b.TownTile);
            if (town == null) return null;
            string? payRefusal = OutlawDealings.PayRefusal(town);
            string? pardonRefusal = OutlawDealings.PardonRefusal(town);
            int quietDays = quiet ? (int)System.Math.Ceiling((b.QuietUntilTick - now) / (float)GenDate.TicksPerDay) : 0;
            var view = new OutlawBandView(
                town.tile, town.name, OutlawDealings.Band(), b.BandLoose ? b.FirstBand : 0,
                b.BandLoose && OutlawNightTheft.AttacksTown(town, OutlawDealings.Band()), quietDays, quiet && b.QuietPaid, b.TimesPaid,
                OutlawDealings.Line(town), OutlawDealings.Toll(), payRefusal == null, payRefusal ?? "",
                OutlawDealings.PardonTakers(town), pardonRefusal == null, pardonRefusal ?? "");
            view.PardonMightTake = OutlawDealings.ExpectedTakers(town) > 0f;
            view.AttachWatch(town);
            view.AttachToll(town);
            return view;
        }

        /// <summary>The town the band last robbed when it is still ours; otherwise our first town.</summary>
        internal static CoreSettlement? Town(Faction player, int tile)
        {
            CoreSettlement? first = null;
            IEnumerable<CoreSettlement> all = Find.World!.Settlements;
            foreach (CoreSettlement s in all)
            {
                if (!ReferenceEquals(s.faction, player)) continue;
                if (s.tile == tile) return s;
                first ??= s;
            }
            return first;
        }
    }
}
