using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// What a <see cref="Lord"/> is on this map to do, as a graph of toils (RimWorld:
    /// <c>Verse.AI.Group.LordJob</c>). Saved with the lord; the graph it builds is not, and is rebuilt on load.
    /// </summary>
    public abstract class LordJob : IExposable
    {
        public Lord? lord;

        /// <summary>Whether <see cref="Lord.SetJob"/> may add the panic-flee toil to this job's graph.
        /// RimWorld's default, and true for every job this port has.</summary>
        public virtual bool AddFleeToil => true;

        /// <summary>Builds the graph. Runs inside <see cref="Rand.PushState(int)"/> seeded from the lord, as
        /// RimWorld's runs inside <c>Rand.Seed = loadID * 193</c>, so any roll made here is the same on every
        /// load and moves nobody else's dice.</summary>
        public abstract StateGraph CreateGraph();

        /// <summary>A member walked off the map (<see cref="PawnLostCondition.ExitedMap"/>), told before the lord
        /// decides whether it is now empty. Nothing by default.</summary>
        public virtual void Notify_PawnExitedMap(Lord lord, Pawn pawn)
        {
        }

        /// <summary>The last member is gone and the lord is about to dissolve. Nothing by default.</summary>
        public virtual void Notify_LordDissolving(Lord lord)
        {
        }

        public virtual void ExposeData()
        {
        }
    }

    /// <summary>
    /// A raid (RimWorld: <c>RimWorld.LordJob_AssaultColony</c>). Read from two decompiles: RimWorld 1.0
    /// (josh-m/RW-Decompile, <c>RimWorld/LordJob_AssaultColony.cs</c>) and 1.6
    /// (32bitx64bit/RW-Decompiled-1.6, same path). The part ported is identical in both:
    /// <list type="bullet">
    /// <item>Toils: <see cref="LordToil_AssaultColony"/> (the start) and <see cref="LordToil_ExitMap"/>.</item>
    /// <item>For a <see cref="FactionDef.humanlikeFaction"/> with <see cref="canTimeoutOrFlee"/>:
    /// assault → exit on <see cref="Trigger_TicksPassed"/> after <see cref="AssaultTimeBeforeGiveUp"/>, with
    /// the message <c>MessageRaidersGivenUpLeaving</c>, "{0} from {1} have given up and are leaving."</item>
    /// <item>The flee — any toil → <see cref="LordToil_PanicFlee"/> on <see cref="Trigger_FractionPawnsLost"/>
    /// — is not in this graph in RimWorld either; <see cref="Lord.SetJob"/> adds it to every lord job.</item>
    /// </list>
    /// <b>Not ported, and why.</b> The second timeout-or-flee transition, assault → exit on
    /// <c>Trigger_FractionColonyDamageTaken(0.25~0.35, 900)</c> ("satisfied with the damage done"), measures
    /// the colony's buildings' hit points against their total when the raid arrived; this port has no
    /// per-faction building ownership to total (see <c>Duties_Assault.xml</c> on why a raid cannot trash the
    /// colony either), so there is nothing for it to read. The kidnap and steal subgraphs need carrying a pawn
    /// or an item off the map, which nothing here does. The sapper toil and its timeout
    /// (<c>SapTimeBeforeGiveUp</c>) need digging. <c>Trigger_BecameNonHostileToPlayer</c> needs faction
    /// relation changes to signal lords, and nothing does yet; a raid whose faction makes peace mid-fight
    /// still leaves when the timeout comes.
    /// <para/>
    /// <b>Added, and why (backlog 135).</b> assault → exit once no defender has stood against the band for
    /// <see cref="RaidResistance.HoldTicks"/> (<see cref="RaidResistance.Broken"/>). RimWorld's raid that has put the
    /// colony down turns to kidnapping and stealing and then leaves; with neither subgraph here it held the field
    /// until the timeout, hunting the children and the hurt in cover while the downed bled. Real raiders took what
    /// they could drive and went once resistance broke, so this band does the same, and the town can tend its own.
    /// </summary>
    public sealed class LordJob_AssaultColony : LordJob
    {
        /// <summary>RimWorld's <c>AssaultTimeBeforeGiveUp</c>, the same in 1.0 and 1.6: how long a raid
        /// assaults before it gives up and goes home, in ticks (about 10 to 15 in-game hours).</summary>
        public static readonly IntRange AssaultTimeBeforeGiveUp = new IntRange(26000, 38000);

        private Faction? assaulterFaction;

        /// <summary>Head of livestock this raid has driven off so far (backlog 61).</summary>
        private int livestockTaken;

        /// <summary>Head of livestock this raid has driven off so far.</summary>
        public int LivestockTaken => livestockTaken;

        /// <summary>RimWorld's flag of the same name. Every raid strategy RimWorld makes a
        /// <c>LordJob_AssaultColony</c> for passes true.</summary>
        public bool canTimeoutOrFlee = true;

        /// <summary>For Scribe.</summary>
        public LordJob_AssaultColony()
        {
        }

        public LordJob_AssaultColony(Faction assaulterFaction, bool canTimeoutOrFlee = true)
        {
            this.assaulterFaction = assaulterFaction;
            this.canTimeoutOrFlee = canTimeoutOrFlee;
            raidDeathsAtStart = RaidDeathsSoFar();
        }

        /// <summary>Raid deaths in the ledger when this raid began, so its own toll can be told apart.</summary>
        private int raidDeathsAtStart = -1;

        /// <summary>Whether the band left because nobody stood against it any more (backlog 135,
        /// <see cref="RaidResistance"/>), not because it gave up: its account says it was in and gone.</summary>
        private bool tookTheField;

        /// <summary>Whether the band left because nobody stood against it any more (backlog 135).</summary>
        public bool TookTheField => tookTheField;

        /// <summary>The town's people this raid has killed so far, by the raid ledger.</summary>
        private int DefendersKilledSoFar() =>
            raidDeathsAtStart >= 0 ? System.Math.Max(0, RaidDeathsSoFar() - raidDeathsAtStart) : 0;

        private static int RaidDeathsSoFar() =>
            Find.Storyteller?.deaths.AttributedTo(Director.IncidentDefOf.RaidEnemy?.defName) ?? 0;

        /// <summary>
        /// The defenders this raid put down: the people it has killed so far, and those of the map's own people still
        /// lying wounded (not babies, who are always down). Read as the band leaves.
        /// </summary>
        internal int DefendersFallen(Lord lord)
        {
            int dead = DefendersKilledSoFar();
            int wounded = 0;
            var map = lord.Map;
            if (map != null)
            {
                Factions.Faction? home = Find.FactionManager?.OfPlayer;
                System.Collections.Generic.IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn p = pawns[i];
                    if (p.Dead || !p.RaceProps.Humanlike || home == null || p.Faction != home) continue;
                    if (p.health.DownedOtherThanByAge) wounded++;
                }
            }
            return dead + wounded;
        }

        /// <summary>
        /// Whether word of this raid spreads as a defeat for the raiders. They broke or were wiped out
        /// (<see cref="WasRepulsed"/>), and they did not leave more of the town's people dead or on the ground than
        /// they lost themselves. A band that ran with three men down after cutting down twenty of twenty-six
        /// defenders did not "go home beaten": every neighbour hears that the place is there for the taking. A
        /// playtest's town lost 21 of 26 to one raid and the same day was told "3 raids beaten off this year;
        /// raiders keep away".
        /// </summary>
        internal bool BeatenOff(Lord lord) =>
            WasRepulsed(lord) && DefendersFallen(lord) <= lord.numPawnsLostViolently;

        public Faction? AssaulterFaction => assaulterFaction;

        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            var assault = new LordToil_AssaultColony();
            graph.AddToil(assault);
            var exit = new LordToil_ExitMap();
            graph.AddToil(exit);

            if (assaulterFaction != null && assaulterFaction.def.humanlikeFaction && canTimeoutOrFlee)
            {
                var giveUp = new Transition(assault, exit);
                giveUp.AddTrigger(new Trigger_TicksPassed(Rand.Range(AssaultTimeBeforeGiveUp)));
                // Chronicle only: the raid's account letter says they gave up (lane L3, RaidAccounts).
                giveUp.AddPreAction(new TransitionAction_Chronicle(
                    "Raiders leaving",
                    TransitionAction_Message.PawnsPluralCap(assaulterFaction) + " from " + assaulterFaction.name
                    + " have given up and are leaving."));
                graph.AddTransition(giveUp);

                // Backlog 135: once nobody stands against it, the band takes what it came for and goes, in good
                // order, instead of holding the field until the timeout while the downed bleed (RaidResistance).
                // Added after the give-up so a save made before it still finds that trigger's count at its index.
                var withdraw = new Transition(assault, exit);
                withdraw.AddTrigger(new Trigger_HeldFor(l => RaidResistance.Broken(l, DefendersKilledSoFar()), RaidResistance.HoldTicks));
                withdraw.AddPreAction(new TransitionAction_Do(() => tookTheField = true));
                withdraw.AddPreAction(new TransitionAction_Chronicle(
                    "Raiders leaving",
                    TransitionAction_Message.PawnsPluralCap(assaulterFaction) + " from " + assaulterFaction.name
                    + " have nobody left standing against them and are leaving with what they came for."));
                graph.AddTransition(withdraw);
            }
            return graph;
        }

        /// <summary>
        /// A raider leaving in good order drives off livestock (backlog 61; SimWorld's own, RimWorld's raiders
        /// never take animals). Real raids went for the herds first, and a band that held the field until it chose
        /// to go home had hours to round them up; a band that broke and ran (<see cref="LordToil_PanicFlee"/>)
        /// drove nothing. Each raider who walks off the map from <see cref="LordToil_ExitMap"/> takes up to
        /// <see cref="Director.RaidSpoils.HeadsDrivenPerRaider"/> head of the people's livestock, and the raid
        /// as a whole never more than <see cref="Director.RaidSpoils.MaxShareOfHerdTaken"/> of the herd.
        /// </summary>
        public override void Notify_PawnExitedMap(Lord lord, Pawn pawn)
        {
            if (!(lord.CurLordToil is LordToil_ExitMap)) return;
            var map = lord.Map;
            if (map == null || assaulterFaction == null) return;
            int herd = Director.RaidSpoils.HerdWithinReach(map, null, assaulterFaction).Count;
            int allowed = (int)((herd + livestockTaken) * Director.RaidSpoils.MaxShareOfHerdTaken) - livestockTaken;
            int heads = System.Math.Min(Director.RaidSpoils.HeadsDrivenPerRaider, allowed);
            if (heads <= 0) return;
            livestockTaken += Director.RaidSpoils.DriveOffLivestock(map, null, assaulterFaction, heads);
        }

        /// <summary>
        /// Whether the band was beaten off (backlog 46, <see cref="Director.RaidReputation"/>): it broke and ran
        /// (<see cref="LordToil_PanicFlee"/>) or fell to the last man. A band that gave up and walked home in good
        /// order held the field for half a day, and that is not a defeat anyone tells stories about.
        /// </summary>
        public static bool WasRepulsed(Lord lord) =>
            lord.CurLordToil is LordToil_PanicFlee
            || (lord.numPawnsEverGained > 0 && lord.numPawnsLostViolently >= lord.numPawnsEverGained);

        /// <summary>
        /// As the last raider goes: the raid's account is handed how it ended (lane L3, <see cref="Director.RaidAccounts"/>),
        /// which tells the town once, with the renown and the livestock in it. A raid with no account (posed on a map with
        /// no settlement) tells the town as before, in letters of their own.
        /// </summary>
        public override void Notify_LordDissolving(Lord lord)
        {
            Director.Storyteller? st = Find.Storyteller;
            Director.RaidAccounts? accounts = st?.raidAftermath.Accounts;
            bool accounted = accounts?.For(lord) != null;
            bool beatenOff = assaulterFaction != null && assaulterFaction.def.humanlikeFaction && BeatenOff(lord);
            string? renown = beatenOff
                ? st?.raidReputation.Notify_RaidRepulsed(Find.TickManager.TicksGame, assaulterFaction!.name, sendLetter: !accounted)
                : null;
            if (accounted)
            {
                Director.RaidEnding ending = EndingOf(lord);
                if (ending == Director.RaidEnding.GaveUp && tookTheField) ending = Director.RaidEnding.Withdrew;
                accounts!.Notify_BandGone(lord, ending, lord.numPawnsLostViolently, livestockTaken, beatenOff, renown);
                if (livestockTaken > 0 && assaulterFaction != null)
                {
                    string drove = string.IsNullOrEmpty(assaulterFaction.name) ? "The raiders" : "The raiders from " + assaulterFaction.name;
                    st!.RecordChronicle("Raid: " + drove + " drove off " + (livestockTaken == 1 ? "one head" : livestockTaken + " head") + " of livestock.");
                }
                return;
            }
            if (livestockTaken <= 0 || assaulterFaction == null) return;
            string who = string.IsNullOrEmpty(assaulterFaction.name) ? "The raiders" : "The raiders from " + assaulterFaction.name;
            string heads = livestockTaken == 1 ? "one head" : livestockTaken + " head";
            Find.LetterStack?.ReceiveLetter("Livestock driven off",
                who + " drove off " + heads + " of livestock as they left.", Letters.LetterDefOf.NegativeEvent);
            Find.Storyteller?.RecordChronicle("Raid: " + who + " drove off " + heads + " of livestock.");
        }

        /// <summary>How the band's raid ended, read as the last of them goes.</summary>
        internal static Director.RaidEnding EndingOf(Lord lord)
        {
            if (lord.numPawnsEverGained > 0 && lord.numPawnsLostViolently >= lord.numPawnsEverGained) return Director.RaidEnding.AllFell;
            if (lord.CurLordToil is LordToil_PanicFlee) return Director.RaidEnding.Broke;
            if (lord.CurLordToil is LordToil_ExitMap) return Director.RaidEnding.GaveUp;
            return Director.RaidEnding.Unknown;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref assaulterFaction, "assaulterFaction");
            Scribe_Values.Look(ref canTimeoutOrFlee, "canTimeoutOrFlee", true);
            Scribe_Values.Look(ref livestockTaken, "livestockTaken");
            Scribe_Values.Look(ref raidDeathsAtStart, "raidDeathsAtStart", -1);
            Scribe_Values.Look(ref tookTheField, "tookTheField");
        }
    }
}
