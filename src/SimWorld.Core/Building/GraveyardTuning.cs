using SimWorld.Sim;

namespace SimWorld.Building
{
    /// <summary>
    /// Tuning for <see cref="GraveyardInitiative"/> (translation: the settlement plays the RimWorld player who
    /// digs graves for the colony's dead and lays a dumping stockpile for everyone else's). RimWorld has
    /// nothing to port here — its player places every grave and zone by hand — so every figure below is
    /// SimWorld's own, documented at its declaration and pinned by <c>GraveyardInitiativeTests</c> as a relation
    /// (rows, clearance, one dump) rather than trusted as a bare literal, per CLAUDE.md's rule for untraceable
    /// numbers.
    /// </summary>
    public static class GraveyardTuning
    {
        /// <summary>Self-gate cadence: the rare bucket, like every other settlement initiative. A body is not
        /// an emergency measured in ticks, and a settlement with none to bury pays one modulo.</summary>
        public const int IntervalTicks = GenTicks.TickRareInterval;

        /// <summary>Graves one gated pass may place, so a battle that left a dozen citizens dead does not queue
        /// a dozen blueprints in one instant. The remainder waits for the next pass.</summary>
        public const int MaxGravesPerPass = 2;

        /// <summary>How many free slots the first grave's neighbourhood (the block of slots two either side) must
        /// have for a graveyard to be begun there: a graveyard started in a one-slot nook has nowhere to grow.
        /// A cramped valley that cannot offer this many anywhere falls back to the best nook there is.</summary>
        public const int RoomToGrow = 6;

        /// <summary>Cells between one grave slot and the next in a row: a grave is one cell wide, so this
        /// leaves a one-cell lane between graves that a person can walk down.</summary>
        public const int ColumnPitch = 2;

        /// <summary>Cells between one row of slots and the next: a grave is two cells deep (<c>Grave</c> is 1x2),
        /// so this leaves a one-cell lane between rows.</summary>
        public const int RowPitch = 3;

        /// <summary>Nearest a grave may be to any bed, built or planned. "Near the settlement but not among its
        /// beds": close enough to be the settlement's, far enough that nobody sleeps beside the dead.</summary>
        public const int BedClearance = 6;

        /// <summary>Nearest the dump may be to any bed. Much further than a grave: a body in the dump is a body in
        /// plain view of anyone who looks (<c>Corpse.GiveObservedThought</c>), and a grave is not. <b>Measured, not
        /// guessed:</b> at 10 the dump sat in the gap just outside the beds, ten cells from the road hub, and on a
        /// 30-person settlement the people who had walked past it were still carrying the memory of a body
        /// when they were eighty cells away at the far fields, day after day (this lane's evidence run, seed
        /// <c>graves-777</c>, four to seven holders a day for a week with nobody left to bury). Sixteen puts it
        /// beyond the lanes between the beds and the places they walk to, which is as far as "away from where
        /// people live" can be said without a model of where they go.</summary>
        public const int DumpBedClearance = 16;

        /// <summary>Nearest the dump may be to the road hub — where the founders stand and the streets meet, the
        /// nearest thing a settlement has to a main walking area (the granary, the benches and the bed cluster
        /// all gather round it). See <see cref="DumpBedClearance"/> for why it is as far as it is.</summary>
        public const int HubClearance = 24;

        /// <summary>Nearest the dump may be to the graveyard.</summary>
        public const int DumpGraveClearance = 4;

        /// <summary>Cells of the dump when it is first laid (four wide, three deep). It grows by whole rows as
        /// strangers fall, up to <see cref="MaxDumpCells"/>.</summary>
        public const int DumpWidth = 4;

        public const int DumpHeight = 3;

        /// <summary>Most cells the dump will grow to. A bound, so a settlement that is raided to death over and
        /// over does not pave its map with bodies it has nowhere better to put.</summary>
        public const int MaxDumpCells = 48;

        /// <summary>Half-width of the first square a site is searched in, round the settlement's middle; it
        /// doubles until it covers the map.</summary>
        public const int SearchRadius = 24;

        /// <summary>How long a stranger's body may lie in the dump, counted from death, before the settlement pass
        /// fills the pit in over it with nobody's hands on a shovel (<c>GraveyardInitiative</c>). Citizens cover a
        /// body the moment it lies in the dump (<c>WorkGiver_CoverDumpedBody</c>, backlog item 63); this is only the
        /// backstop for a town with no hands free, a town of one, or one laid up after a fight, where a body left
        /// for good cost most of the town a rotting-body memory for the rest of the game (backlog item 50). Two
        /// days: the next day a village has got its dead into the ground, and if it has not by the day after, the
        /// body is not going to wait for it. SimWorld's own figure (RimWorld leaves this to its player); pinned by
        /// <c>GraveyardPitTests</c> as "covered after, not before", not as the literal. It was half a day while the
        /// pass did all of the covering (PR 133).</summary>
        public const int CoverDumpedBodiesAfterTicks = GenDate.TicksPerDay * 2;

        /// <summary>The dump zone's label, which the player reads: strangers' bodies are laid in it and covered over,
        /// so it is a mass grave. How the settlement recognises its own (the granary is found the same
        /// way, by <c>SettlementStockTuning.GranaryLabel</c>).</summary>
        public const string DumpLabel = "Mass grave";

        /// <summary>The label the dump had before its bodies were covered by hand and it was named for what it is: a
        /// save from then keeps its dump.</summary>
        public const string LegacyDumpLabel = "Dumping stockpile";
    }
}
