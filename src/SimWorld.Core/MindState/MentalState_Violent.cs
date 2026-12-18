using System;
using System.Collections.Generic;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.MindState
{
    /// <summary>
    /// The breaks that are a danger to the town and not only to the person: a blood frenzy, a killing grudge, a
    /// cruel streak and a fire-setting frenzy (RimWorld: <c>MentalState_Berserk</c>,
    /// <c>MentalState_MurderousRage</c>, <c>MentalState_SadisticRage</c>, <c>MentalState_FireStartingSpree</c>).
    ///
    /// <para/><b>Why these exist.</b> Until now all four were the plain <see cref="MentalState"/>: the letter said
    /// "attacking everyone in reach" or "setting fires" and the person wandered about. Round 4 review, militarist
    /// seed 99: 125 blood frenzies, 56 killing grudges and 242 fire-setting frenzies over 350 days, and not one
    /// wound or fire among them ("the threat in the letters is false"). A riot that hurts nobody is not a cost,
    /// and an order the people hate enough to riot over has to cost something.
    ///
    /// <para/><b>The letter.</b> The first of these in a spell is a threat, as the def says. Once one has gone
    /// out in the last <see cref="SpellDays"/> days, the next is news about trouble the town already knows of and
    /// arrives as plain bad news, which the letter stack folds into its list of breaks (LetterFolds_Core.xml).
    /// Real-life analogue: the first night of a riot is a telegram; the arrests on the nights after are a column.
    /// </summary>
    public abstract class MentalState_ViolentBreak : MentalState
    {
        /// <summary>How long after a violent break's threat letter the next one is told as plain news; the same
        /// span as the break fold's window, so the quieter letters land in the list that is already open.</summary>
        public const float SpellDays = 5f;

        protected MentalState_ViolentBreak()
        {
        }

        protected MentalState_ViolentBreak(Pawn pawn) : base(pawn)
        {
        }

        /// <summary>The tick this state lapses at the latest; the deadline any hostility it sets carries, so a state
        /// cleared without <see cref="MentalState.PostEnd"/> (a death) leaves nothing behind for long.</summary>
        protected int LatestEndTick => Find.TickManager.TicksGame + Math.Max(1, def.maxTicksBeforeRecovery - age) + 1;

        protected override LetterDef BeginLetterDef()
        {
            LetterDef loud = base.BeginLetterDef();
            return ThreatSentWithin(loud, Find.TickManager.TicksGame) ? LetterDefOf.NegativeEvent : loud;
        }

        /// <summary>Whether a violent break's threat letter of kind <paramref name="threat"/> arrived in the last
        /// <see cref="SpellDays"/> days.</summary>
        public static bool ThreatSentWithin(LetterDef threat, int now)
        {
            if (threat == null || ReferenceEquals(threat, LetterDefOf.NegativeEvent)) return false;
            int since = now - (int)(SpellDays * GenDate.TicksPerDay);
            HashSet<string> labels = ViolentLabels();
            IReadOnlyList<Letter> letters = Find.LetterStack.LettersListForReading;
            for (int i = letters.Count - 1; i >= 0; i--)
            {
                Letter l = letters[i];
                if (l.arrivalTick < since) continue;
                if (!ReferenceEquals(l.def, threat)) continue;
                if (labels.Contains(LetterFoldDef.Prefix(l.label))) return true;
            }
            return false;
        }

        private static HashSet<string> ViolentLabels()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MentalStateDef state in Defs.DefDatabase<MentalStateDef>.AllDefsListForReading)
            {
                if (state.stateClass == null || !typeof(MentalState_ViolentBreak).IsAssignableFrom(state.stateClass)) continue;
                string label = string.IsNullOrEmpty(state.beginLetterLabel) ? state.LabelCap : state.beginLetterLabel!;
                if (!string.IsNullOrEmpty(label)) set.Add(label.Trim());
            }
            return set;
        }
    }

    /// <summary>
    /// A blood frenzy (RimWorld: <c>MentalState_Berserk</c>): the person attacks whoever is nearest, and is fair
    /// game to everyone until it passes. Expressed through <see cref="Pawn_MindState.manhunterUntilTick"/>,
    /// which already means "hostile to people generally" to every reader of hostility
    /// (<c>AI.AttackTargetsUtility.HostileTo</c>, the attack-target index), so the people around a frenzied
    /// neighbour defend themselves and, under a call to arms, go and stop them, with no second notion of
    /// hostility. Being knocked down ends the frenzy (<see cref="MentalStateDef.recoverFromDowned"/>).
    /// The attacking itself is <c>AI.JobGiver_Berserk</c>, in the think tree's mental-state tier.
    /// </summary>
    public class MentalState_Berserk : MentalState_ViolentBreak
    {
        public MentalState_Berserk()
        {
        }

        public MentalState_Berserk(Pawn pawn) : base(pawn)
        {
        }

        public override void PostStart(string? startReason)
        {
            pawn.mindState.manhunterUntilTick = LatestEndTick;
            base.PostStart(startReason);
        }

        public override void PostEnd()
        {
            pawn.mindState.manhunterUntilTick = -1;
            base.PostEnd();
        }
    }

    /// <summary>
    /// A killing grudge or a cruel streak (RimWorld: <c>MentalState_MurderousRage</c> and
    /// <c>MentalState_SadisticRage</c>): the person goes after one neighbour, the grown one they like least, and
    /// the letter names them. Expressed through <see cref="Pawn_MindState.angryAt"/>, the personal grudge the
    /// animals lane built, which is symmetric: the one being hunted fights back, and nobody else is drawn in. It
    /// ends when either of them is down, or when the state passes.
    ///
    /// <para/>Children are never the target. RimWorld's murderous rage picks among all colonists; a grudge in a
    /// real town is between grown people, and a child killed by one is a story this port does not need to tell.
    /// </summary>
    public class MentalState_Grudge : MentalState_ViolentBreak
    {
        /// <summary>Who the grudge is against, or null when there was nobody to hold one against.</summary>
        public Pawn? target;

        public MentalState_Grudge()
        {
        }

        public MentalState_Grudge(Pawn pawn) : base(pawn)
        {
        }

        public override void PostStart(string? startReason)
        {
            target = PickTarget(pawn);
            if (target != null)
            {
                pawn.mindState.angryAt = target;
                pawn.mindState.angryUntilTick = LatestEndTick;
            }
            base.PostStart(startReason);
        }

        protected override string? BeginLetterMore() =>
            target == null ? null : "It is " + target.Label + " they have gone after.";

        public override void PostEnd()
        {
            if (target != null && ReferenceEquals(pawn.mindState.angryAt, target))
            {
                pawn.mindState.angryAt = null;
                pawn.mindState.angryUntilTick = -1;
            }
            base.PostEnd();
        }

        /// <summary>The grown neighbour on the same map, of the same people, standing and reachable by nobody's
        /// leave but their own, whom <paramref name="pawn"/> likes least; ties to the lower thing id.</summary>
        public static Pawn? PickTarget(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return null;
            Pawn? best = null;
            int bestOpinion = int.MaxValue;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn other = all[i];
                if (ReferenceEquals(other, pawn) || !other.RaceProps.Humanlike) continue;
                if (other.Dead || other.Downed || !ReferenceEquals(other.faction, pawn.faction)) continue;
                if (AI.TurnOut.IsChild(other)) continue;
                int opinion = pawn.relations?.OpinionOf(other) ?? 0;
                if (best == null || opinion < bestOpinion || (opinion == bestOpinion && other.thingIDNumber < best.thingIDNumber))
                {
                    best = other;
                    bestOpinion = opinion;
                }
            }
            return best;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref target, "target");
        }
    }

    /// <summary>
    /// A fire-setting frenzy (RimWorld: <c>MentalState_FireStartingSpree</c>): between bouts of wandering, the
    /// person walks up to something built and sets it alight. <see cref="nextFireTick"/> spaces the fires
    /// <see cref="TicksBetweenFires"/> apart, so a frenzy sets one to three before it passes; the people who fight
    /// fires go and put them out (<c>AI.WorkGiver_FightFires</c>). RimWorld's spree lights fires more often than
    /// that; the spacing here is this port's own, unsourced, chosen so one frenzy is a fire or two and a town
    /// riots its way into ruin only over many of them.
    /// </summary>
    public class MentalState_FireStartingSpree : MentalState_ViolentBreak
    {
        /// <summary>The fewest ticks between two fires one person sets (about four hours).</summary>
        public const int TicksBetweenFires = 10000;

        /// <summary>The tick before which this person sets no new fire.</summary>
        public int nextFireTick;

        public MentalState_FireStartingSpree()
        {
        }

        public MentalState_FireStartingSpree(Pawn pawn) : base(pawn)
        {
        }

        public bool ReadyToSetFire(int now) => now >= nextFireTick;

        public void Notify_FireSet(int now) => nextFireTick = now + TicksBetweenFires;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextFireTick, "nextFireTick");
        }
    }
}
