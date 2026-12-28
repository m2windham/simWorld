using System;
using System.Globalization;

using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in player who deals with a loose outlaw band one way, short of a posse (<c>--outlaws pay|pardon|watch</c>).
    /// Without it no bench run ever pays a band off, offers a pardon or posts a watch, so those paths (PR 246, PR 249) are
    /// never exercised. Each day, when a band is loose, it reads the band's row off the god view
    /// (<see cref="GodViewSnapshot.Outlaws"/>) and uses its one answer through the god's own command, exactly as a player
    /// pressing the button would, whenever the view says it can:
    /// <list type="bullet">
    /// <item><c>pay</c>: pays the toll whenever the town can, in silver or, where the silver runs short, in food.</item>
    /// <item><c>pardon</c>: offers a pardon whenever one may be offered and the view says at least one outlaw would take it
    /// (a player reads "nobody would take it" on the button and does not press it).</item>
    /// <item><c>watch</c>: posts the watch whenever a band is loose and none is out, and brings it home once no band is
    /// loose (a player does not keep people off work guarding empty roads).</item>
    /// </list>
    /// It decides nothing else and reads no outcome before choosing. <see cref="InEffect"/> tells a playstyle player whose
    /// own habit is to send a posse that the answer is already working, so the two are not stacked.
    /// </summary>
    internal sealed class OutlawStandIn
    {
        public static readonly string[] Modes = { "none", "pay", "pardon", "watch" };

        private readonly string mode;

        public OutlawStandIn(string mode)
        {
            if (Array.IndexOf(Modes, mode) < 0) throw new ArgumentException("--outlaws takes " + string.Join(", ", Modes) + ", not " + mode);
            this.mode = mode;
        }

        public int Tolls { get; private set; }
        public int SilverPaid { get; private set; }
        public int FoodDaysPaid { get; private set; }
        public int Pardons { get; private set; }
        public int PardonTakers { get; private set; }
        public int WatchesPosted { get; private set; }
        public int WatchesEnded { get; private set; }

        /// <summary>Whether this answer is holding the band off now: the roads paid quiet, or a watch out.</summary>
        public bool InEffect
        {
            get
            {
                if (mode == "none") return false;
                RaidAftermath a = Find.Storyteller.raidAftermath;
                if (mode == "watch") return a.Watch.Posted;
                return Find.TickManager.TicksGame < a.Outlaws.QuietUntilTick;
            }
        }

        /// <summary>Acts once for the day; returns a line for the log when it did something, else null.</summary>
        public string? DayTick(int day, GodViewSnapshot? snap = null)
        {
            if (mode == "none") return null;
            RaidAftermath a = Find.Storyteller.raidAftermath;
            if (!a.Outlaws.BandLoose && !a.Watch.Posted) return null;
            OutlawBandView? band = (snap ?? GodViewSnapshot.Capture(0)).Outlaws;
            if (band == null) return null;
            switch (mode)
            {
                case "pay":
                    if (!band.CanPay) return null;
                    {
                        int silver = band.TollSilver;
                        int foodDays = band.TollFoodDays;
                        string words = band.TollWords;
                        GodCommandResult r = GodCommands.PayOutlaws(band.TownTile);
                        if (r.Outcome != GodCommandOutcome.Done) return null;
                        Tolls++;
                        SilverPaid += silver;
                        FoodDaysPaid += foodDays;
                        return Line(day, "pay " + words + " to a band of " + band.Band, r);
                    }
                case "pardon":
                    if (!band.CanPardon || band.PardonTakers <= 0) return null;
                    {
                        int takers = band.PardonTakers;
                        GodCommandResult r = GodCommands.PardonOutlaws(band.TownTile);
                        if (r.Outcome != GodCommandOutcome.Done) return null;
                        Pardons++;
                        PardonTakers += takers;
                        return Line(day, "pardon a band of " + band.Band + " (" + takers + " would take it)", r);
                    }
                case "watch":
                    if (band.WatchPosted && band.Band <= 0 && band.CanEndWatch)
                    {
                        GodCommandResult r = GodCommands.EndRoadWatch(band.TownTile);
                        if (r.Outcome != GodCommandOutcome.Done) return null;
                        WatchesEnded++;
                        return Line(day, "end the watch, no band loose", r);
                    }
                    if (!band.WatchPosted && band.Band > 0 && band.CanPostWatch)
                    {
                        GodCommandResult r = GodCommands.PostRoadWatch(band.TownTile);
                        if (r.Outcome != GodCommandOutcome.Done) return null;
                        WatchesPosted++;
                        return Line(day, "post a watch of " + band.WatchNeeded + " against a band of " + band.Band, r);
                    }
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>The stand-in's counters, as result tokens.</summary>
        public string[] Tokens() => new[]
        {
            "outlaw.tolls=" + Tolls.ToString(CultureInfo.InvariantCulture),
            "outlaw.silverPaid=" + SilverPaid.ToString(CultureInfo.InvariantCulture),
            "outlaw.foodDaysPaid=" + FoodDaysPaid.ToString(CultureInfo.InvariantCulture),
            "outlaw.pardons=" + Pardons.ToString(CultureInfo.InvariantCulture),
            "outlaw.pardonTakers=" + PardonTakers.ToString(CultureInfo.InvariantCulture),
            "outlaw.watchesPosted=" + WatchesPosted.ToString(CultureInfo.InvariantCulture),
        };

        private static string Line(int day, string what, GodCommandResult r) =>
            "t d" + day.ToString(CultureInfo.InvariantCulture) + " PLAYER outlaws: " + what + " => " + r.Outcome + " (" + r.Reason + ")";
    }
}
