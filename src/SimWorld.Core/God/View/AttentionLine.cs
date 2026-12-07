using System;
using System.Collections.Generic;

using SimWorld.MindState;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Work;

namespace SimWorld.God.View
{
    /// <summary>Why a citizen is on the "Needs you" list. Declared most urgent first: a citizen with several
    /// reasons is listed under the earliest.</summary>
    public enum AttentionReason
    {
        /// <summary>Down and unable to get up (not a baby lying down because it cannot walk yet).</summary>
        Downed,

        /// <summary>In a mental break now.</summary>
        MentalBreak,

        /// <summary>Starving (<see cref="HungerCategory.Starving"/>).</summary>
        Starving,

        /// <summary>Mood low enough that a break can come (<see cref="CitizenLine.MoodBand"/> is not None).</summary>
        BreakRisk,

        /// <summary>Has a condition that makes them sick.</summary>
        Sick,

        /// <summary>Urgently hungry, short of starving.</summary>
        Hungry,

        /// <summary>Standing about with every kind of work they could do switched off — the one idle reason only
        /// the player can fix.</summary>
        NoWorkAllowed,
    }

    /// <summary>How soon a <see cref="AttentionLine"/> needs the player.</summary>
    public enum AttentionSeverity
    {
        Low,
        Medium,
        High,
    }

    /// <summary>
    /// One citizen the player should look at, and why: a row of the host's "Needs you" list (ux-plan, the first
    /// tester's "red break-risk rows, no cause"). The reasons are the ones the roster already shows piecemeal
    /// (<see cref="CitizenLine.Downed"/>, <see cref="CitizenLine.MoodBand"/>, <see cref="CitizenLine.Sick"/>,
    /// <see cref="CitizenLine.CriticalNeedDefNames"/>) plus idleness with no work allowed, gathered and ranked
    /// here so every host ranks them the same way.
    ///
    /// <para/>Severity bands are SimWorld's own, not RimWorld's: down, in a break, starving or at risk of an
    /// extreme break are <see cref="AttentionSeverity.High"/>; a major break risk, sickness, urgent hunger and
    /// no work allowed are <see cref="AttentionSeverity.Medium"/>; a minor break risk is
    /// <see cref="AttentionSeverity.Low"/>.
    /// </summary>
    public sealed class AttentionLine
    {
        internal AttentionLine(int thingId, string name, IReadOnlyList<AttentionReason> reasons,
            AttentionSeverity severity, string text)
        {
            ThingId = thingId;
            Name = name;
            Reasons = reasons;
            Severity = severity;
            Text = text;
        }

        /// <summary>The same handle as <see cref="CitizenLine.ThingId"/>, for <see cref="GodViewSnapshot.Citizen"/>
        /// and for selecting them on the map.</summary>
        public int ThingId { get; }

        public string Name { get; }

        /// <summary>The most urgent reason: <see cref="Reasons"/>[0].</summary>
        public AttentionReason Reason => Reasons[0];

        /// <summary>Every reason that holds, most urgent first. Never empty.</summary>
        public IReadOnlyList<AttentionReason> Reasons { get; }

        /// <summary>The highest severity among <see cref="Reasons"/>.</summary>
        public AttentionSeverity Severity { get; }

        /// <summary>The most urgent reason as a sentence: "Tam is starving."</summary>
        public string Text { get; }

        /// <summary>The line for <paramref name="pawn"/>, or null when nothing about them needs the player.
        /// Statistical-tier citizens are skipped: their mood and health are cohort samples, not readings, and a
        /// "Needs you" row built from a sample would send the player to somebody who may be fine.</summary>
        internal static AttentionLine? Of(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (pawn.Dead) return null;
            if ((pawn.tier?.Tier ?? PawnTier.Full) == PawnTier.Statistical) return null;

            var reasons = new List<AttentionReason>(2);
            var severity = AttentionSeverity.Low;
            MentalBreakIntensity breakRisk = MentalBreakIntensity.None;

            if (CitizenLine.DownedOf(pawn)) Add(reasons, AttentionReason.Downed, AttentionSeverity.High, ref severity);
            if (pawn.MentalStateDef != null) Add(reasons, AttentionReason.MentalBreak, AttentionSeverity.High, ref severity);

            HungerCategory? hunger = pawn.needs?.food?.CurCategory;
            if (hunger == HungerCategory.Starving) Add(reasons, AttentionReason.Starving, AttentionSeverity.High, ref severity);

            if (pawn.MentalStateDef == null && pawn.needs?.mood != null)
            {
                breakRisk = pawn.mindState?.mentalBreaker?.CurMoodBreakIntensity ?? MentalBreakIntensity.None;
                if (breakRisk != MentalBreakIntensity.None)
                {
                    AttentionSeverity s = breakRisk switch
                    {
                        MentalBreakIntensity.Extreme => AttentionSeverity.High,
                        MentalBreakIntensity.Major => AttentionSeverity.Medium,
                        _ => AttentionSeverity.Low,
                    };
                    Add(reasons, AttentionReason.BreakRisk, s, ref severity);
                }
            }

            if (pawn.health?.hediffSet?.AnyHediffMakesSickThought ?? false)
                Add(reasons, AttentionReason.Sick, AttentionSeverity.Medium, ref severity);
            if (hunger == HungerCategory.UrgentlyHungry)
                Add(reasons, AttentionReason.Hungry, AttentionSeverity.Medium, ref severity);
            if (NoWorkAllowed(pawn))
                Add(reasons, AttentionReason.NoWorkAllowed, AttentionSeverity.Medium, ref severity);

            if (reasons.Count == 0) return null;
            reasons.Sort();
            return new AttentionLine(pawn.thingIDNumber, pawn.Label, reasons, severity, TextFor(pawn, reasons[0], breakRisk));
        }

        private static void Add(List<AttentionReason> reasons, AttentionReason reason, AttentionSeverity s,
            ref AttentionSeverity highest)
        {
            reasons.Add(reason);
            if (s > highest) highest = s;
        }

        /// <summary>Idle (<see cref="IdleReason.IsIdle"/>) with at least one kind of work they could do and none
        /// of it switched on — <see cref="IdleReason.Of"/>'s "every kind of work is switched off" case. A day of
        /// rest by decree is not this: the player chose it.</summary>
        private static bool NoWorkAllowed(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Downed || pawn.MentalStateDef != null) return false;
            if (!pawn.RaceProps.Humanlike || !PawnUtility.IsColonist(pawn)) return false;
            Pawn_WorkSettings? work = pawn.workSettings;
            if (work == null || !work.EverWork || !IdleReason.IsIdle(pawn)) return false;
            if (EdictWorkUtility.OnRestDay(pawn)) return false;

            bool able = false;
            IReadOnlyList<WorkTypeDef> types = Defs.DefDatabase<WorkTypeDef>.AllDefsListForReading;
            for (int i = 0; i < types.Count; i++)
            {
                if (pawn.WorkTypeIsDisabled(types[i])) continue;
                able = true;
                if (work.WorkIsActive(types[i])) return false;
            }
            return able;
        }

        private static string TextFor(Pawn pawn, AttentionReason reason, MentalBreakIntensity breakRisk)
        {
            string who = pawn.Label;
            switch (reason)
            {
                case AttentionReason.Downed: return who + " is down and can't get up.";
                case AttentionReason.MentalBreak:
                    MentalStateDef? m = pawn.MentalStateDef;
                    return who + " is having a break (" + (m?.label ?? m?.defName ?? "break") + ").";
                case AttentionReason.Starving: return who + " is starving.";
                case AttentionReason.BreakRisk:
                    string kind = breakRisk switch
                    {
                        MentalBreakIntensity.Extreme => "an extreme",
                        MentalBreakIntensity.Major => "a major",
                        _ => "a minor",
                    };
                    return who + "'s mood is low enough for " + kind + " break.";
                case AttentionReason.Sick: return who + " is sick.";
                case AttentionReason.Hungry: return who + " is very hungry.";
                default: return "Every kind of work is switched off for " + who + ".";
            }
        }
    }

    public sealed partial class GodViewSnapshot
    {
        /// <summary>
        /// The citizens of one settlement who need the player now, most severe first (then by
        /// <see cref="AttentionLine.Reason"/>, then by name). Empty when nobody does; null when no settlement
        /// sits on <paramref name="settlementTile"/>, as <see cref="CitizensOf"/> answers. A query taken when it
        /// is called, like <see cref="CitizensOf"/>, and as cheap: it walks the same roster and reads field
        /// values and the one mood-band stat per person. Reads only; nobody's tier changes.
        /// </summary>
        public static IReadOnlyList<AttentionLine>? NeedsYou(int settlementTile)
        {
            World.Settlement? settlement = AttentionManager.SettlementAt(settlementTile);
            if (settlement == null) return null;

            IReadOnlyList<Pawn> roster = settlement.Citizens;
            var lines = new List<AttentionLine>();
            for (int i = 0; i < roster.Count; i++)
            {
                AttentionLine? line = AttentionLine.Of(roster[i]);
                if (line != null) lines.Add(line);
            }
            lines.Sort(static (a, b) =>
            {
                int c = b.Severity.CompareTo(a.Severity);
                if (c != 0) return c;
                c = a.Reason.CompareTo(b.Reason);
                return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
            });
            return lines;
        }
    }
}
