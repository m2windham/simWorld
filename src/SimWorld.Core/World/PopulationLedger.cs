using System;
using System.Collections.Generic;

using SimWorld.Sim;

namespace SimWorld.World
{
    /// <summary>How somebody came onto a settlement's roster.</summary>
    public enum Arrival
    {
        /// <summary>One of the band that founded it, or somebody already there when the count began (an old save).</summary>
        Founder,

        /// <summary>Born to its people.</summary>
        Born,

        /// <summary>A stranger who stayed: a wanderer, a migrant, a refugee taken in, a survivor who asked to stay.</summary>
        Newcomer,

        /// <summary>One of its own back on the roster: a captive come home, a war party's survivor whose own town was gone.</summary>
        CameHome,
    }

    /// <summary>How somebody went off a settlement's roster alive.</summary>
    public enum Departure
    {
        /// <summary>Carried off by another people (<see cref="Quests.CaptiveHold"/>).</summary>
        TakenCaptive,

        /// <summary>Walked away: a household that left, anyone else who went off the roster alive.</summary>
        Left,
    }

    /// <summary>
    /// The town clerk's count: every person who came onto a settlement's roster and every one who went off it, by how
    /// (backlog 104). The year's reckoning read births and newcomers off the chronicle and deaths off the death ledger,
    /// three sources none of which saw a captive carried off or a refugee taken in, and one of which counted a stranger
    /// who "passed through and did not stay" as a newcomer; a played chaotic run's year letters came out about two
    /// people a year short of their own head count. This is fed at the roster itself (<see cref="Settlement.AddCitizen(Pawns.Pawn, Arrival)"/>,
    /// <see cref="Settlement.RemoveCitizen(Pawns.Pawn, Departure)"/>, the births the demography sweep appends and the dead the
    /// sweep prunes), so what it counts and the head count it explains are one list read two ways:
    /// <c>living = arrivals - died - departed</c>, always.
    ///
    /// <para/><b>Real-life analogue:</b> a parish register and a manorial roll kept side by side: baptisms and burials in
    /// one, the people who came to and went from the manor in the other, so that a steward could say why the vill had
    /// fewer hearths than last Michaelmas.
    /// </summary>
    public sealed class PopulationLedger : IExposable
    {
        private int founders;
        private int born;
        private int newcomers;
        private int cameHome;
        private int died;
        private int takenCaptive;
        private int left;

        public int Founders => founders;
        public int Born => born;
        public int Newcomers => newcomers;
        public int CameHome => cameHome;

        /// <summary>Deaths counted so far: the dead already taken off the roster. The settlement adds the dead it still
        /// holds (<see cref="Settlement.LedgerTotals"/>).</summary>
        public int DiedPruned => died;

        public int TakenCaptive => takenCaptive;
        public int Left => left;

        public void NoteArrival(Arrival how, int count = 1)
        {
            if (count <= 0) return;
            switch (how)
            {
                case Arrival.Founder: founders += count; break;
                case Arrival.Born: born += count; break;
                case Arrival.Newcomer: newcomers += count; break;
                default: cameHome += count; break;
            }
        }

        public void NoteDeparture(Departure why, int count = 1)
        {
            if (count <= 0) return;
            if (why == Departure.TakenCaptive) takenCaptive += count;
            else left += count;
        }

        public void NoteDied(int count = 1)
        {
            if (count > 0) died += count;
        }

        /// <summary>For a save written before the ledger: everyone on the roster at load is counted as there from the start,
        /// so the count closes from here on.</summary>
        internal void StartFrom(int living)
        {
            founders = Math.Max(0, living);
            born = newcomers = cameHome = died = takenCaptive = left = 0;
        }

        /// <summary>Saves the ledger, writing <paramref name="unsavedDead"/> more deaths than it has counted: the dead the
        /// roster holds and will not write (their body is saved with the map), who would otherwise vanish uncounted on load.</summary>
        internal void Expose(int unsavedDead)
        {
            int d = Scribe.mode == LoadSaveMode.Saving ? died + Math.Max(0, unsavedDead) : died;
            Scribe_Values.Look(ref founders, "founders");
            Scribe_Values.Look(ref born, "born");
            Scribe_Values.Look(ref newcomers, "newcomers");
            Scribe_Values.Look(ref cameHome, "cameHome");
            Scribe_Values.Look(ref d, "died");
            Scribe_Values.Look(ref takenCaptive, "takenCaptive");
            Scribe_Values.Look(ref left, "left");
            if (Scribe.mode == LoadSaveMode.LoadingVars) died = d;
        }

        public void ExposeData() => Expose(0);
    }

    /// <summary>A settlement's ledger read at one moment, the dead still on its roster counted as dead; adds across
    /// settlements.</summary>
    public readonly struct PopulationTotals
    {
        public PopulationTotals(int founders, int born, int newcomers, int cameHome, int died, int takenCaptive, int left, int living)
        {
            Founders = founders;
            Born = born;
            Newcomers = newcomers;
            CameHome = cameHome;
            Died = died;
            TakenCaptive = takenCaptive;
            Left = left;
            Living = living;
        }

        public int Founders { get; }
        public int Born { get; }
        public int Newcomers { get; }
        public int CameHome { get; }
        public int Died { get; }
        public int TakenCaptive { get; }
        public int Left { get; }

        /// <summary>The living on the roster, counted, not derived: <see cref="Unexplained"/> compares the two.</summary>
        public int Living { get; }

        public int Arrivals => Founders + Born + Newcomers + CameHome;
        public int Departed => TakenCaptive + Left;

        /// <summary>The living the ledger cannot account for: 0 is the count closing. Anything else is a door onto or off
        /// the roster that nobody wrote down.</summary>
        public int Unexplained => Living - (Arrivals - Died - Departed);

        public static PopulationTotals operator +(PopulationTotals a, PopulationTotals b) =>
            new PopulationTotals(a.Founders + b.Founders, a.Born + b.Born, a.Newcomers + b.Newcomers, a.CameHome + b.CameHome,
                a.Died + b.Died, a.TakenCaptive + b.TakenCaptive, a.Left + b.Left, a.Living + b.Living);

        /// <summary>The totals summed over <paramref name="settlements"/>.</summary>
        public static PopulationTotals Of(IEnumerable<Settlement> settlements)
        {
            var sum = default(PopulationTotals);
            foreach (Settlement s in settlements) sum += s.LedgerTotals();
            return sum;
        }
    }
}
