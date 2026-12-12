using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// A raid that came for something other than the town itself (backlog 82, tension blueprint C3): the herd, a
    /// straggler caught working away from the houses, the standing crops. SimWorld's own; RimWorld's raids are all
    /// variations on an assault. Chosen by the odds on arrival (<see cref="Director.RaidShapes"/>): a band
    /// outnumbered by the town it came to goes for a soft target, as real raiders did. Border reivers and the Irish
    /// cattle raids came by night for the herd; Viking and steppe raiders fell on people working beyond the walls;
    /// the chevauchées of 1346 and 1355 burned standing crops and moved on.
    /// <para/>
    /// What every shape shares lives here: who raided whom, the break-and-run the lord adds to every graph (a band
    /// hurt badly still flees, <see cref="Lord.SetJob"/>), and the end of the raid, told through the raid's one
    /// account (<see cref="Director.RaidAccounts"/>) exactly as <see cref="LordJob_AssaultColony"/> tells it, with a
    /// sentence of what the shape took or burned (<see cref="TakenSentence"/>).
    /// </summary>
    public abstract class LordJob_RaidShape : LordJob
    {
        protected Faction? raiders;

        /// <summary>The people whose town this band came to: the owner of the herd, the stragglers and the fields.</summary>
        protected Faction? town;

        /// <summary>Raid deaths in the ledger when this raid began, so its own toll can be told apart.</summary>
        private int raidDeathsAtStart = -1;

        /// <summary>For Scribe.</summary>
        protected LordJob_RaidShape()
        {
        }

        protected LordJob_RaidShape(Faction raiders, Faction? town)
        {
            this.raiders = raiders ?? throw new ArgumentNullException(nameof(raiders));
            this.town = town;
            raidDeathsAtStart = RaidDeathsSoFar();
        }

        public Faction? Raiders => raiders;

        public Faction? Town => town;

        /// <summary>Head of livestock this band has driven off the map.</summary>
        public virtual int LivestockTaken => 0;

        /// <summary>
        /// Whether the town turns out against this band now (<see cref="TurnOut.UnderRaid"/>). A band lying hidden
        /// at the edge of the map waiting for dark has not shown itself; once it moves, the alarm goes up.
        /// </summary>
        public virtual bool RaisesTheAlarm(Lord lord) => !(lord.CurLordToil is LordToil_Lurk);

        /// <summary>What the band took, burned or failed to take, as one sentence of the account; null for nothing to say.</summary>
        protected abstract string? TakenSentence(Lord lord);

        private static int RaidDeathsSoFar() =>
            Find.Storyteller?.deaths.AttributedTo(Director.IncidentDefOf.RaidEnemy?.defName) ?? 0;

        /// <summary>The town's people this raid put down: killed since it began, and lying wounded on the map now.</summary>
        internal int DefendersFallen(Lord lord)
        {
            int dead = raidDeathsAtStart >= 0 ? Math.Max(0, RaidDeathsSoFar() - raidDeathsAtStart) : 0;
            int wounded = 0;
            Map.Map? map = lord.Map;
            Faction? home = town ?? Find.FactionManager?.OfPlayer;
            if (map != null && home != null)
            {
                IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn p = pawns[i];
                    if (!p.Dead && p.RaceProps.Humanlike && ReferenceEquals(p.Faction, home) && p.health.DownedOtherThanByAge) wounded++;
                }
            }
            return dead + wounded;
        }

        /// <summary>Beaten off, by <see cref="LordJob_AssaultColony.BeatenOff"/>'s rule: it broke or fell, and did not
        /// leave more of the town down than it lost itself.</summary>
        internal bool BeatenOff(Lord lord) =>
            LordJob_AssaultColony.WasRepulsed(lord) && DefendersFallen(lord) <= lord.numPawnsLostViolently;

        /// <summary>
        /// As the last of the band goes: the raid's account is handed how it ended and what was taken, as
        /// <see cref="LordJob_AssaultColony.Notify_LordDissolving"/> does. A shape that left in good order
        /// <see cref="Director.RaidEnding.Withdrew"/>: it did what it came for, or gave up on it, and went.
        /// </summary>
        public override void Notify_LordDissolving(Lord lord)
        {
            Director.Storyteller? st = Find.Storyteller;
            Director.RaidAccounts? accounts = st?.raidAftermath.Accounts;
            bool accounted = accounts?.For(lord) != null;
            bool beatenOff = raiders != null && raiders.def.humanlikeFaction && BeatenOff(lord);
            string? renown = beatenOff
                ? st?.raidReputation.Notify_RaidRepulsed(Find.TickManager.TicksGame, raiders!.name, sendLetter: !accounted)
                : null;
            Director.RaidEnding ending = LordJob_AssaultColony.EndingOf(lord);
            if (ending == Director.RaidEnding.GaveUp) ending = Director.RaidEnding.Withdrew;
            string? taken = TakenSentence(lord);
            string who = raiders == null || string.IsNullOrEmpty(raiders.name) ? "The raiders" : "The raiders from " + raiders.name;

            if (LivestockTaken > 0)
                st?.RecordChronicle("Raid: " + who + " drove off " + (LivestockTaken == 1 ? "one head" : LivestockTaken + " head") + " of livestock.");
            if (!string.IsNullOrEmpty(taken)) st?.RecordChronicle("Raid: " + taken);

            if (accounted)
            {
                accounts!.Notify_BandGone(lord, ending, lord.numPawnsLostViolently, LivestockTaken, beatenOff, renown, taken);
                return;
            }
            // Posed without a settlement: no account to carry it, so the town is told in a letter of its own.
            if (LivestockTaken <= 0 && string.IsNullOrEmpty(taken)) return;
            string text = (LivestockTaken > 0
                ? who + " drove off " + (LivestockTaken == 1 ? "one head" : LivestockTaken + " head") + " of livestock. "
                : "") + (taken ?? "");
            Find.LetterStack?.ReceiveLetter("After the raid", text.Trim(), Letters.LetterDefOf.NegativeEvent);
        }

        /// <summary>"Ana", "Ana and Bo", "Ana, Bo and Cal".</summary>
        internal static string JoinNames(IReadOnlyList<string> names)
        {
            if (names.Count == 0) return "";
            if (names.Count == 1) return names[0];
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0) sb.Append(i == names.Count - 1 ? " and " : ", ");
                sb.Append(names[i]);
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref raiders, "raiders");
            Scribe_References.Look(ref town, "town");
            Scribe_Values.Look(ref raidDeathsAtStart, "raidDeathsAtStart", -1);
        }
    }

    /// <summary>Hands every member one duty, named when the graph is built (a raid shape's phases).</summary>
    public class LordToil_RaidDuty : LordToil
    {
        public readonly DutyDef duty;

        public LordToil_RaidDuty(DutyDef duty)
        {
            this.duty = duty ?? throw new ArgumentNullException(nameof(duty));
        }

        public override void UpdateAllDuties()
        {
            if (lord == null) return;
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn pawn = lord.ownedPawns[i];
                if (pawn.mindState != null) pawn.mindState.duty = duty;
            }
        }

        public override string ToString() => GetType().Name + "(" + duty.defName + ")";
    }

    /// <summary>
    /// Lie hidden where the band came in and wait: for dark, for a straggler, for the moment. The town does not turn
    /// out against a band it has not seen (<see cref="LordJob_RaidShape.RaisesTheAlarm"/>), though anyone who walks
    /// into it still meets it.
    /// </summary>
    public sealed class LordToil_Lurk : LordToil_RaidDuty
    {
        public LordToil_Lurk() : base(RaidShapeDutyDefOf.RaidLurk)
        {
        }
    }

    /// <summary>Fires on a tick while the town sleeps (<see cref="ThinkNode_ConditionalTired.IsSleepHour"/>): when
    /// reivers moved, in the dark hours when a town's herd is watched by one boy and a dog.</summary>
    public sealed class Trigger_TownAsleep : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal) =>
            signal.type == TriggerSignalType.Tick && ThinkNode_ConditionalTired.IsSleepHour();
    }

    /// <summary>
    /// Fires on a tick when <see cref="predicate"/> holds, asked once every <see cref="Interval"/> ticks so a scan of
    /// the map is not made every tick. Holds no state of its own: the graph and its predicate are rebuilt on load.
    /// </summary>
    public sealed class Trigger_Check : Trigger
    {
        /// <summary>Ticks between asks: a game minute or so, ample for a raid's phases, which last hours.</summary>
        public const int Interval = 60;

        private readonly Func<Lord, bool> predicate;

        public Trigger_Check(Func<Lord, bool> predicate)
        {
            this.predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
        }

        public override bool ActivateOn(Lord lord, TriggerSignal signal) =>
            signal.type == TriggerSignalType.Tick && Find.TickManager.TicksGame % Interval == 0 && predicate(lord);
    }

    /// <summary>Fires when the band has lost a member downed or dead: it has been found, and hiding is over.</summary>
    public sealed class Trigger_Discovered : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal) =>
            signal.type == TriggerSignalType.PawnLost && lord.numPawnsLostViolently > 0;
    }

    /// <summary>Runs a callback as the transition is taken.</summary>
    public sealed class TransitionAction_Do : TransitionAction
    {
        private readonly Action action;

        public TransitionAction_Do(Action action)
        {
            this.action = action ?? throw new ArgumentNullException(nameof(action));
        }

        public override void DoAction(Transition trans) => action();
    }

    /// <summary>The duties of the raid shapes (<c>DutyDefs/Duties_RaidShapes.xml</c>). Its own class (CLAUDE.md).</summary>
    [DefOf]
    public static class RaidShapeDutyDefOf
    {
        /// <summary>Wait where you stand, hidden.</summary>
        public static DutyDef RaidLurk = null!;

        /// <summary>Go among the town's herd.</summary>
        public static DutyDef RaidRoundUpHerd = null!;

        /// <summary>Fall on whoever of the town is working away from the houses.</summary>
        public static DutyDef RaidAmbush = null!;

        /// <summary>Put a torch to the standing crops.</summary>
        public static DutyDef RaidBurnFields = null!;
    }
}
