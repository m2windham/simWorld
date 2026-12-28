using System.Collections.Generic;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>How two factions stand with each other (RimWorld: <c>RimWorld.FactionRelationKind</c>), moved by goodwill through <see cref="Faction.KindAfterGoodwillChange"/> (hostility holds until goodwill is back to 0).</summary>
    public enum FactionRelationKind
    {
        Hostile,
        Neutral,
        Ally,
    }

    /// <summary>
    /// One faction's side of a relation with another (RimWorld: <c>RimWorld.FactionRelation</c>). Each of
    /// the two factions involved holds its own instance; <see cref="Faction.TryAffectGoodwillWith"/> and
    /// <see cref="Faction.SetRelationDirect"/> keep both sides' <see cref="baseGoodwill"/>/<see cref="kind"/>
    /// in sync so the relation reads the same from either side — <see cref="Faction.DeclareWar"/>,
    /// <see cref="Faction.MakePeace"/> and <see cref="Faction.SignTreaty"/> do the same for
    /// <see cref="warState"/>/<see cref="treaties"/>.
    /// </summary>
    public sealed class FactionRelation : IExposable
    {
        public Faction? other;

        public int baseGoodwill;

        public FactionRelationKind kind = FactionRelationKind.Neutral;

        /// <summary>SimWorld's own explicit war/peace state for this relation — see <see cref="WarState"/>'s own doc for why it is kept separate from <see cref="kind"/>.</summary>
        public WarState warState = WarState.Peace;

        /// <summary>
        /// <see cref="Sim.TickManager.TicksGame"/> the current war began, or null while at peace (or before any
        /// war has ever been declared on this relation). Not touched by <see cref="Faction.DeclareWar"/>/
        /// <see cref="Faction.MakePeace"/> themselves — SimWorld's core diplomacy machinery has no notion of
        /// "how long" a war has run, see those methods' own docs — every real caller in this codebase goes
        /// through <see cref="DiplomacyActions"/> instead, which is what actually stamps and clears this field.
        /// A relation forced straight to <see cref="WarState.War"/> outside that path (a permanent-enemy pair
        /// at world generation, <see cref="Faction.TryMakeInitialRelationsWith"/>) simply never gets one, which
        /// is why <see cref="DiplomacyAI"/> treats a null here as "never assess this war for exhaustion" rather
        /// than "just started" — that pair can never make peace anyway (<see cref="Faction.MakePeace"/> refuses
        /// a permanent enemy outright), so there is nothing to assess.
        /// </summary>
        public int? warStartTick;

        /// <summary>Every treaty ever signed between these two factions, expired ones included (see <see cref="Treaty.IsActive"/> — this list is never pruned, so it also doubles as this relation's own treaty history).</summary>
        public List<Treaty> treaties = new List<Treaty>();

        /// <summary>The in-game day (<c>TicksGame / Economy.TradeTrustTuning.TradeDayTicks</c>) that
        /// <see cref="tradeTrustValue"/> is pooling, or -1 before any trade. Kept on the trading civilization's
        /// own side of the relation only — see <c>Economy.TradeTrust.RecordTrade</c>.</summary>
        public int tradeTrustDay = -1;

        /// <summary>Silver of completed trade booked with <see cref="other"/> on <see cref="tradeTrustDay"/>, the
        /// pool <c>Economy.TradeTrustTuning.TradeGoodwillDailyCap</c> is measured against (simWorld's own;
        /// RimWorld: trading moves no goodwill).</summary>
        public float tradeTrustValue;

        /// <summary>The tick of the last gift this civilization gave <see cref="other"/>, or -1 for none. Kept on the
        /// giver's side, like <see cref="tradeTrustDay"/>, by <c>Economy.TradeTrust.RecordGift</c>: a gift is contact,
        /// and contact is what keeps close neighbours from souring (<see cref="BorderFriction"/>).</summary>
        public int lastGiftTick = -1;

        /// <summary>How the land quarrels with <see cref="other"/> stand (<see cref="BorderFriction"/>), or null while
        /// there have been none. Kept on the player's side of a relation only.</summary>
        public BorderFrictionRecord? border;

        /// <summary>What turned this civilization against the player, or null: kept only on a relation between
        /// the player and another civilization (see <see cref="FactionGrievance"/> for what counts and when it
        /// is forgotten). Kept the same on both sides, like <see cref="baseGoodwill"/>.</summary>
        public FactionGrievance? grievance;

        /// <summary>The tick a truce bought with tribute runs until, or -1 for none (backlog 68): while it holds
        /// neither side raids the other, even a permanent enemy. Kept the same on both sides, like
        /// <see cref="baseGoodwill"/>. See <see cref="Faction.GrantTruce"/>.</summary>
        public int truceUntilTick = -1;

        /// <summary>For Scribe's deep-load construction.</summary>
        public FactionRelation()
        {
        }

        public FactionRelation(Faction other, int baseGoodwill, FactionRelationKind kind)
        {
            this.other = other;
            this.baseGoodwill = baseGoodwill;
            this.kind = kind;
        }

        public void ExposeData()
        {
            Faction? o = other;
            Scribe_References.Look(ref o, "other");
            other = o;
            Scribe_Values.Look(ref baseGoodwill, "baseGoodwill");
            Scribe_Values.Look(ref kind, "kind", FactionRelationKind.Neutral);
            Scribe_Values.Look(ref warState, "warState", WarState.Peace);
            Scribe_Values.Look(ref warStartTick, "warStartTick");
            Scribe_Values.Look(ref tradeTrustDay, "tradeTrustDay", -1);
            Scribe_Values.Look(ref tradeTrustValue, "tradeTrustValue");
            Scribe_Values.Look(ref lastGiftTick, "lastGiftTick", -1);
            Scribe_Deep.Look(ref border, "border");
            Scribe_Deep.Look(ref grievance, "grievance");
            Scribe_Values.Look(ref truceUntilTick, "truceUntilTick", -1);

            List<Treaty>? t = new List<Treaty>(treaties);
            Scribe_Collections.Look(ref t, "treaties", LookMode.Deep);
            treaties.Clear();
            if (t != null) treaties.AddRange(t);
        }

        public override string ToString() => (other?.name ?? "?") + ": " + kind + " (" + baseGoodwill + ")" + (warState == WarState.War ? " [war]" : "");
    }
}
