using System.Globalization;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// A demand for tribute, answered (RimWorld: no direct equivalent — see the translation note below).
    ///
    /// <para/><b>What was wrong.</b> <c>Quest_Tribute</c> shipped as a script that set a slate variable
    /// <c>demandSilver</c> from the threat points, sent a letter reading "A rival civilization demands
    /// tribute", waited for the offer to expire, and ended <see cref="QuestEndOutcome.Fail"/> — always.
    /// Nothing read <c>demandSilver</c>. Nothing took a coin from anybody. Nothing happened if the tribute
    /// went unpaid, so the "or threatens reprisal" in the quest's own description was a sentence with no
    /// mechanism behind it. The quest could not be answered, could not be refused, and could not do anything
    /// but fail on a timer.
    ///
    /// <para/>It is the exact mirror of the defect <see cref="QuestRewardSink"/> was written for: rewards
    /// were computed and paid into nothing. Value could not enter the civilization. It could not leave it
    /// either.
    ///
    /// <para/><b>Where the silver comes from.</b> <see cref="QuestCivilization.TreasuryOf"/> — the same seat a
    /// reward is paid into. Symmetry is the point: a reward that lands in one ledger and a tribute taken from
    /// another would be two different civilizations wearing one name. Paid in silver first and then in goods
    /// worth carrying off, at market value (backlog 16, <see cref="TributeBurden"/>): tribute was paid in grain,
    /// cattle and cloth wherever there was no coin, and a town that never trades has none.
    ///
    /// <para/><b>All or nothing.</b> A civilization that cannot cover the demand in full refuses; it does not
    /// hand over what it has. Two reasons. A tribute part-paid is not a tribute — the demanding faction either
    /// got what it asked for or it did not — and a partial payment would need a rule for what fraction buys
    /// what fraction of goodwill, which is a number nobody could source. The binary keeps the branch honest.
    ///
    /// <para/><b>Who decides.</b> Pay if the treasury can cover it. This port has no player-input model at
    /// this seam — the god layer acts through standing edicts, not per-quest prompts — so "afford it, pay it"
    /// is the civilization's standing policy rather than a choice presented and taken. An
    /// <c>EdictDef</c> that refuses tribute on principle (buying the reprisal to keep the silver) is the
    /// natural place for the choice to live once someone wants it, and is deliberately not invented here.
    ///
    /// <para/><b>Why the reprisal is applied here and not through <see cref="QuestPart_Reward"/>.</b> A
    /// negative goodwill record would have worked mechanically — <see cref="QuestRewardSink"/> already rounds
    /// and applies a negative change. But <see cref="QuestPart_Reward"/> feeds
    /// <see cref="Quest.Notify_RewardsGiven"/>, and <see cref="Quest.RewardsSummary"/> is what a quest
    /// advertises it is worth. Routing a punishment through it would put "-10 goodwill" in the payoff line. A
    /// reprisal is not a reward.
    ///
    /// <para/><b>No roll, anywhere in here.</b> Same reason the reward sink takes none: this runs inside
    /// <see cref="QuestManager.QuestManagerTick"/>, so drawing from the ambient <see cref="Rand"/> stream
    /// would shift every subsequent roll in the game by the accident of when an offer happened to expire.
    ///
    /// <para/><b>The reprisal.</b> A demand that goes unmet — turned down, ignored until the offer lapsed
    /// (<see cref="Notify_OfferDeclined"/>), or accepted with a treasury too short when it fell due — gets one
    /// answer, sized to the demand and to how the demander already stands with the civilization:
    /// <list type="bullet">
    /// <item>goodwill with them falls by <see cref="goodwillOnRefusal"/>, every time; and</item>
    /// <item>if that leaves them hostile, and they are able to raid yet (<see cref="FactionRaidRules.CanRaidYet"/>),
    /// they raid once, <see cref="ReprisalRaidDelayTicks"/> later, at <see cref="ReprisalPoints"/> — the threat
    /// points the demand was set from, before it was held to what the town can bear, so a stronger demander
    /// brings a larger raid, held to a little more than an ordinary raid on the town as it stands
    /// (<see cref="ReprisalSize"/>, backlog 69). The raid is the
    /// ordinary <see cref="IncidentWorker_RaidEnemy"/> carried out by that faction, through the storyteller's
    /// own queue.</item>
    /// </list>
    /// A rival on good or middling terms only sulks; repeated refusals walk it toward hostility, and then the
    /// next refusal is answered with force. Nothing here makes a neutral rival hostile in one step or invents
    /// a war: that would be a punishment out of proportion to one unpaid demand.
    ///
    /// <para/><b>Translation, recorded.</b> RimWorld has nothing to port 1:1 here. Its equivalent demands are
    /// satisfied by physically loading goods onto a caravan and sending it to the quest giver, and this port
    /// has no caravan-to-quest-giver flow — one civilization, many settlements, and mostly no maps. So the
    /// payment is a ledger entry, the way a reward already is.
    /// </summary>
    public sealed class QuestPart_Tribute : QuestPart
    {
        /// <summary>Reason string carried on the goodwill change, for <see cref="Faction.GoodwillChanged"/>'s subscribers.</summary>
        public const string PaidReason = "TributePaid";

        /// <summary>Reason string carried on the reprisal, distinct from <see cref="PaidReason"/> so a
        /// subscriber can tell being shaken down from being punished for refusing.</summary>
        public const string RefusedReason = "TributeRefused";

        /// <summary>How much silver is demanded. Rounded away from zero; a demand that rounds to nothing is
        /// treated as no demand at all and paid for free.</summary>
        public float silverDemanded;

        /// <summary>The points a reprisal raid is sized to. 0 (a demand built without one, and saves from before
        /// backlog 16) sizes it to <see cref="silverDemanded"/>, as it always was. The shipped script sets it to
        /// what the demander could field, because the demand itself is now held to what the town can bear and a
        /// modest demand refused does not buy a modest punishment (<see cref="TributeBurden"/>).</summary>
        public float reprisalPoints;

        /// <summary>The faction doing the demanding, by <c>defName</c> (the shape
        /// <see cref="RewardRecord.factionDefName"/> already uses, and resolved the same deterministic way —
        /// <see cref="FactionManager.FirstFactionOfDef"/>, which answers in world-generation order).</summary>
        public string? factionDefName;

        /// <summary>The one faction making this demand, by <see cref="Faction.loadID"/>, chosen when the quest was
        /// generated (<see cref="QuestNode_GetTributeDemander"/>). Takes precedence over
        /// <see cref="factionDefName"/>: a world can hold six tribes of one kind, and "the first of its kind" is
        /// not who sent the envoys. Null on a demand built by kind alone (and on saves from before it existed),
        /// which then resolves by <see cref="factionDefName"/> as it always did.</summary>
        public string? factionLoadId;

        /// <summary>Goodwill applied when the tribute is paid. Zero by default: paying protection money buys
        /// the absence of a reprisal, not a friendship.</summary>
        public float goodwillOnPayment;

        /// <summary>Goodwill applied when the tribute is refused — the reprisal the quest's description
        /// promises. Negative, or the refusal costs nothing and the demand is theatre again.</summary>
        public float goodwillOnRefusal;

        /// <summary>How long after the refusal a reprisal raid arrives: two days. This port's own figure, with
        /// nothing in RimWorld to source it from — long enough to be warned and get ready, short enough that the
        /// raid reads as the answer to the refusal. Tests pin that it comes later, not this literal.</summary>
        public const int ReprisalRaidDelayTicks = 2 * GenDate.TicksPerDay;

        public string outSignalPaid = "";

        public string outSignalRefused = "";

        /// <summary>Sent instead of either answer when the demander is gone by the day the demand falls due
        /// (defeated, or no longer in the world): nobody is left to pay or to punish a refusal. Empty sends
        /// nothing.</summary>
        public string outSignalLapsed = "";

        /// <summary>What happened, for a test or the chronicle to read without re-deriving it. Null until the
        /// part has been enabled.</summary>
        public TributeOutcome? Outcome { get; private set; }

        public override void Enable(Signal signal)
        {
            base.Enable(signal);

            int demanded = Rounded(silverDemanded);
            if (DemanderGone())
            {
                // The demander was named when the demand was made and is no longer there to collect it. Handing
                // the silver to nobody would be a loss with no cause, and a reprisal from nobody is impossible;
                // in history a tributary whose overlord fell simply stopped paying.
                Outcome = new TributeOutcome(false, demanded, 0, 0, 0, "", -1, declined: false, lapsed: true);
                RecordChronicle(Outcome.Value);
                if (outSignalLapsed.Length > 0) quest.SendSignal(outSignalLapsed);
                return;
            }
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            int held = Held(treasury);

            bool paid = demanded <= held;
            int handedOver = 0;
            string handedText = "";

            if (paid && demanded > 0)
            {
                TributeHandOver handOver = TributeBurden.TryHandOver(treasury, demanded);
                handedOver = handOver.Total;
                handedText = handOver.Description;
            }

            int goodwill = ApplyGoodwill(paid ? goodwillOnPayment : goodwillOnRefusal,
                paid ? PaidReason : RefusedReason);
            int raidTick = paid ? -1 : QueueReprisalRaid();
            bool settled = paid && demanded > 0 && BuyTruce();

            Outcome = new TributeOutcome(paid, demanded, handedOver, held, goodwill, treasury?.name ?? "", raidTick, declined: false,
                handedOverText: handedText);
            RecordChronicle(Outcome.Value);
            if (paid && demanded > 0) SendReceipt(Outcome.Value, settled);
            if (raidTick >= 0) WarnOfRaid();

            string outSignal = paid ? outSignalPaid : outSignalRefused;
            if (outSignal.Length > 0) quest.SendSignal(outSignal);
        }

        /// <summary>The offer was turned down, or left until it lapsed: the demand went unmet, so the reprisal
        /// follows now — the same one an accepted demand the treasury could not cover brings. Before this an
        /// offer declined ended with the parts cleaned up and nothing else, so refusing was free and the
        /// "or threatens reprisal" in the quest's own description was not true of the one answer most players
        /// would give.</summary>
        public override void Notify_OfferDeclined()
        {
            if (Outcome.HasValue) return;
            if (DemanderGone()) return; // nobody left to take the refusal badly.
            int demanded = Rounded(silverDemanded);
            if (demanded <= 0) return;

            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            int held = Held(treasury);

            int goodwill = ApplyGoodwill(goodwillOnRefusal, RefusedReason);
            int raidTick = QueueReprisalRaid();

            Outcome = new TributeOutcome(false, demanded, 0, held, goodwill, treasury?.name ?? "", raidTick, declined: true);
            RecordChronicle(Outcome.Value);
            if (raidTick >= 0) WarnOfRaid();
        }

        /// <summary>What <paramref name="treasury"/> could hand over now, in silver and goods at market value,
        /// rounded down: the figure a demand is met or refused on (<see cref="TributeBurden.PayableValue"/>).</summary>
        private static int Held(Settlement? treasury) => (int)TributeBurden.PayableValue(treasury);

        /// <summary>The points a reprisal raid is sized to: <see cref="reprisalPoints"/>, or the demand without one.</summary>
        public int ReprisalPoints => Rounded(reprisalPoints > 0f ? reprisalPoints : silverDemanded);

        /// <summary>The faction making the demand as it stands in this world, or null with none of its kind (a
        /// solo start) or no player faction to be refused by.</summary>
        public Faction? DemandingFaction()
        {
            if (string.IsNullOrEmpty(factionLoadId)) return DemanderInWorld(factionDefName);
            FactionManager factions = Find.FactionManager;
            Faction? player = factions.OfPlayer;
            if (player == null) return null;
            foreach (Faction f in factions.AllFactionsListForReading)
            {
                if (f.loadID != factionLoadId) continue;
                return ReferenceEquals(f, player) || f.defeated ? null : f;
            }
            return null;
        }

        /// <summary>True when this demand named one faction and that faction is no longer there to make it.</summary>
        public bool DemanderGone() => !string.IsNullOrEmpty(factionLoadId) && DemandingFaction() == null;

        /// <summary>The faction of kind <paramref name="factionDefName"/> that would make a demand in this world
        /// now, or null with none of that kind (a solo start has no rivals until one emerges), no player faction
        /// to be refused by, or no kind named. The one lookup the demand's reprisal, its offer's words and its
        /// generation dry run (<see cref="QuestNode_Tribute"/>) all go by.</summary>
        public static Faction? DemanderInWorld(string? factionDefName)
        {
            if (string.IsNullOrEmpty(factionDefName)) return null;
            FactionManager factions = Find.FactionManager;
            Faction? player = factions.OfPlayer;
            if (player == null) return null;
            FactionDef? def = DefDatabase<FactionDef>.GetNamedSilentFail(factionDefName!);
            if (def == null) return null;
            Faction? other = factions.FirstFactionOfDef(def);
            return other == null || ReferenceEquals(other, player) ? null : other;
        }

        /// <summary>
        /// Whether refusing now would bring a raid as well as the goodwill loss: the demander would be hostile
        /// once <see cref="goodwillOnRefusal"/> is applied, can raid yet, and there is a civilization to raid
        /// and a demand to size it by. Read by the offer's own words (<see cref="QuestOfferTerms.IfRefusedText"/>)
        /// so the letter says what refusing does on the day it is read.
        /// </summary>
        public bool RefusalWouldBringRaid()
        {
            Faction? other = DemandingFaction();
            Faction? player = Find.FactionManager.OfPlayer;
            if (other == null || player == null) return false;
            if (Rounded(silverDemanded) <= 0 || QuestCivilization.Current == null) return false;
            int after = GenMath.Clamp(player.GoodwillWith(other) + Rounded(goodwillOnRefusal), -100, 100);
            bool hostileAfter = player.HostileTo(other) || Faction.KindFromGoodwill(after) == FactionRelationKind.Hostile;
            return hostileAfter && FactionRaidRules.CanRaidYet(other);
        }

        /// <summary>Queues the reprisal raid when the demander is hostile now (after the goodwill loss) and can
        /// raid yet; returns the tick it arrives, or -1 when no raid is coming. No roll here — the raid's own
        /// rolls happen when it fires, through <see cref="Storyteller.TryFire"/>, like any queued incident.</summary>
        private int QueueReprisalRaid()
        {
            Faction? other = DemandingFaction();
            Faction? player = Find.FactionManager.OfPlayer;
            CivilizationTarget? target = QuestCivilization.Current;
            // Held to what this town faces now, so a reprisal punishes and does not wipe out (backlog 69).
            int points = target == null ? 0 : ReprisalSize.Points(ReprisalPoints, target);
            if (other == null || player == null || target == null || points <= 0) return -1;
            if (!player.HostileTo(other) || !FactionRaidRules.CanRaidYet(other)) return -1;

            int fireTick = Find.TickManager.TicksGame + ReprisalRaidDelayTicks;
            var parms = new IncidentParms { target = target, points = points, forced = true, faction = other };
            Find.Storyteller.incidentQueue.Add(new FiringIncident(IncidentDefOf.RaidEnemy, null, parms), fireTick);
            return fireTick;
        }

        /// <summary>How long a paid tribute keeps the demander's raiders away: one year (backlog 68). Danegeld bought
        /// England a season or a few years at a time (991, 994, 1002, 1007, 1012), and the demand came round again;
        /// tribute to the steppe was paid yearly. This port's own figure; tests pin that a paid demander does not
        /// raid while it holds and may again once it lapses.</summary>
        public const int TruceTicks = GenDate.TicksPerYear;

        /// <summary>
        /// What paying buys, beyond no reprisal (backlog 68): a truce of <see cref="TruceTicks"/>, during which the
        /// demander's raiders stay away (<see cref="IncidentWorker_RaidEnemy.Sworn"/>), even a permanent enemy's; and,
        /// once a raiding band has been paid often enough, the band settles on its land as a neighbour
        /// (<see cref="Faction.TrySettleDown"/>). Before this a payment bought only the absence of the reprisal, and a
        /// reaver band paid in full was back two weeks later on the storyteller's schedule.
        /// </summary>
        private bool BuyTruce()
        {
            Faction? other = DemandingFaction();
            Faction? player = Find.FactionManager.OfPlayer;
            if (other == null || player == null) return false;
            other.GrantTruce(player, TruceTicks);
            if (!other.TrySettleDown(player)) return false;

            Find.Storyteller.RecordChronicle("Raiders settled: " + other.name + " took their tribute as their due and settled on their land as neighbours.");
            return true;
        }

        /// <summary>
        /// The receipt for a paid demand, one letter (lane L6, feedback E): what left whose stores, when the truce
        /// ends, and how far a raiding band is on the road to settling, or that this payment settled it. It replaces
        /// both the script's "The tribute was handed over. The threat passes." and the separate settling letter: a
        /// paymaster's receipt names the sum and the terms, and the news that the band has settled is the news of this
        /// payment, not a second event.
        /// </summary>
        private void SendReceipt(TributeOutcome outcome, bool settled)
        {
            Faction? other = DemandingFaction() ?? DemanderInWorld(factionDefName);
            Faction? player = Find.FactionManager.OfPlayer;
            if (other == null) return;
            int until = player != null ? other.TruceUntilWith(player) : -1;
            Find.LetterStack.ReceiveLetter(new StandardLetter
            {
                def = settled ? LetterDefOf.PositiveEvent : LetterDefOf.NeutralEvent,
                label = settled ? "Raiders settle down" : "Tribute paid",
                text = TributeOfferTerms.PaidText(other, outcome, until, settled),
            });
        }

        /// <summary>A raid that arrives unannounced two days after a refusal reads as the storyteller's, not as
        /// the answer to it. One letter says which it is.</summary>
        private void WarnOfRaid()
        {
            Faction? other = DemandingFaction();
            string who = other != null && other.name.Length > 0 ? other.name : "The rival";
            LetterDef def = DefDatabase<LetterDef>.GetNamedSilentFail("ThreatSmall") ?? LetterDefOf.NegativeEvent;
            Find.LetterStack.ReceiveLetter(new StandardLetter
            {
                def = def,
                label = "Reprisal coming",
                text = who + " takes the unpaid tribute as an insult. Their raiders will arrive in "
                       + GenDate.ToStringTicksToPeriod(ReprisalRaidDelayTicks) + ".",
            });
        }

        /// <summary>Moves the player civilization's relation with the demanding faction. Returns what actually
        /// moved, which is zero when the world has no such faction (a solo start has no rivals), when there is
        /// no player faction to hold the relation, or when the relation was already at the clamp
        /// <see cref="Faction.TryAffectGoodwillWith"/> holds it to.</summary>
        private int ApplyGoodwill(float amount, string reason)
        {
            int change = Rounded(amount);
            if (change == 0) return 0;
            Faction? player = Find.FactionManager.OfPlayer;
            Faction? other = DemandingFaction();
            if (player == null || other == null) return 0;
            return player.TryAffectGoodwillWith(other, change, reason: reason) ? change : 0;
        }

        /// <summary>One chronicle line, through the same <see cref="Director.Storyteller.RecordChronicle(string)"/>
        /// hook raids, births, edicts and quest rewards already use. A civilization that paid off a rival and
        /// has no record of it cannot have its own history read back to it.</summary>
        private static void RecordChronicle(TributeOutcome outcome)
        {
            if (outcome.Demanded <= 0) return;

            string line = outcome.Lapsed
                ? "Tribute lapsed: " + Num(outcome.Demanded) + " silver was demanded by a power that is no more."
                : outcome.Paid
                ? "Tribute paid: " + Num(outcome.HandedOver) + " silver's worth"
                  + (outcome.HandedOverText.Length > 0 ? " (" + outcome.HandedOverText + ")" : "") + " out of "
                  + (outcome.Recipient.Length > 0 ? outcome.Recipient + "'s stores" : "the treasury") + "."
                : "Tribute refused: " + Num(outcome.Demanded) + " silver's worth demanded, "
                  + (outcome.Declined ? "offer turned down" : Num(outcome.Held) + " held")
                  + (outcome.GoodwillApplied != 0 ? ", goodwill down " + Num(-outcome.GoodwillApplied) : "")
                  + (outcome.RaidArrivalTick >= 0 ? ", a reprisal raid coming" : "") + ".";

            Find.Storyteller.RecordChronicle(line);
        }

        private static int Rounded(float value) => (int)System.Math.Round(value, System.MidpointRounding.AwayFromZero);

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref silverDemanded, "silverDemanded");
            Scribe_Values.Look(ref reprisalPoints, "reprisalPoints");
            Scribe_Values.Look(ref factionDefName, "factionDefName");
            Scribe_Values.Look(ref factionLoadId, "factionLoadId");
            Scribe_Values.Look(ref goodwillOnPayment, "goodwillOnPayment");
            Scribe_Values.Look(ref goodwillOnRefusal, "goodwillOnRefusal");
            Scribe_Values.Look(ref outSignalPaid, "outSignalPaid", "");
            Scribe_Values.Look(ref outSignalRefused, "outSignalRefused", "");
            Scribe_Values.Look(ref outSignalLapsed, "outSignalLapsed", "");
        }
    }

    /// <summary>
    /// What one tribute demand did. Values only — no live settlement or faction a caller could reach the
    /// world through, the same shape <see cref="QuestRewardPayment"/> and <c>SettlementRaidOutcome</c> use for
    /// the same reason.
    /// </summary>
    public readonly struct TributeOutcome
    {
        internal TributeOutcome(bool paid, int demanded, int handedOver, int held, int goodwillApplied, string recipient,
            int raidArrivalTick = -1, bool declined = false, bool lapsed = false, string handedOverText = "")
        {
            HandedOverText = handedOverText;
            Lapsed = lapsed;
            RaidArrivalTick = raidArrivalTick;
            Declined = declined;
            Paid = paid;
            Demanded = demanded;
            HandedOver = handedOver;
            Held = held;
            GoodwillApplied = goodwillApplied;
            Recipient = recipient;
        }

        /// <summary>Whether the civilization met the demand in full. See the class doc on why there is no
        /// third answer.</summary>
        public bool Paid { get; }

        /// <summary>Silver asked for, after rounding.</summary>
        public int Demanded { get; }

        /// <summary>What actually left the treasury, silver and goods at market value: at least
        /// <see cref="Demanded"/> when paid (whole units of a good can overshoot by a sliver), zero otherwise.</summary>
        public int HandedOver { get; }

        /// <summary>What it was paid in, "120 silver, 40 rice and 2 other goods"; "" when nothing was paid.</summary>
        public string HandedOverText { get; }

        /// <summary>What the treasury could hand over when the demand fell due, silver and goods at market value
        /// (<see cref="TributeBurden.PayableValue"/>), which is what the decision was made on.</summary>
        public int Held { get; }

        /// <summary>Goodwill points that actually moved, in whichever direction. Zero when the demanding
        /// faction does not exist in this world or the relation was already clamped.</summary>
        public int GoodwillApplied { get; }

        /// <summary>The settlement that paid, or "" when the civilization had no settlement to pay from.</summary>
        public string Recipient { get; }

        /// <summary>The tick the reprisal raid arrives, or -1 when none is coming (the demand was paid, or the
        /// demander is not hostile, cannot raid yet, or is not in this world).</summary>
        public int RaidArrivalTick { get; }

        /// <summary>True when the offer itself was turned down or left to lapse, rather than accepted and then
        /// not covered when it fell due.</summary>
        public bool Declined { get; }

        /// <summary>True when the demander was gone by the day the demand fell due, so nothing was paid and
        /// nothing was punished.</summary>
        public bool Lapsed { get; }

        /// <summary>True when this demand left the civilization measurably different — the property the whole
        /// class exists to make true.</summary>
        public bool ChangedTheWorld => HandedOver > 0 || GoodwillApplied != 0 || RaidArrivalTick >= 0;
    }
}
