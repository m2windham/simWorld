using SimWorld.Defs;
using SimWorld.Sim;
using SimWorld.Thoughts;

namespace SimWorld.God
{
    /// <summary>
    /// A standing order wears on the people the longer it stands (lane L6, decisions C4, backlog 91).
    ///
    /// <para/><b>What was wrong.</b> An edict with no <see cref="EdictDef.durationDays"/> cost the same mood on its
    /// first day and its six-hundredth. One militarist run left Take up arms on from day 14 to day 600 (mean mood
    /// 0.47, 168 breaks), and nothing ever asked the player to look at it again: an order issued once was a setting,
    /// not a decision.
    ///
    /// <para/><b>Now.</b> Its mood cost grows with time in force: half as much again after a year
    /// (<see cref="FirstWearDays"/>), twice the cost after three (<see cref="SecondWearDays"/>). People bear an
    /// emergency measure while the emergency lasts and resent it once it has become the way things are: the Roman
    /// dictatorship was limited to six months; wartime rationing in Britain, borne through the war, was the most
    /// resented thing about the peace and was lifted by 1954. Only a cost wears: a measure people like does not grow
    /// more pleasant for standing, and an edict that runs a fixed course (a festival, a five-day push) never wears.
    ///
    /// <para/><b>Without cause it wears faster</b> (backlog 91). An emergency measure (<see cref="EdictDef.reason"/>)
    /// whose crisis has gone (<see cref="EdictNeed"/>) is resented by the month, not the year: half as much again a month
    /// past its grace, twice after three months, two and a half times after six (<see cref="IdleFactorForDays"/>). The
    /// two readings do not add: the cost is the larger of the two, so a long war is borne as a long war and a long peace
    /// under arms as a grievance.
    ///
    /// <para/>The thresholds and factors are this port's own reading of that history, not sourced numbers; tests pin
    /// that the cost grows and stays bounded, not the literals.
    /// </summary>
    public static class EdictWear
    {
        /// <summary>Days in force before the cost first grows: a year (<see cref="GenDate.DaysPerYear"/>).</summary>
        public const int FirstWearDays = GenDate.DaysPerYear;

        /// <summary>The cost's multiplier after <see cref="FirstWearDays"/>.</summary>
        public const float FirstWearFactor = 1.5f;

        /// <summary>Days in force before the cost grows again: three years.</summary>
        public const int SecondWearDays = 3 * GenDate.DaysPerYear;

        /// <summary>The cost's multiplier after <see cref="SecondWearDays"/>; it grows no further.</summary>
        public const float SecondWearFactor = 2f;

        /// <summary>Days past its grace an emergency edict may run without cause before its cost first grows: none, it
        /// grows at once (the grace itself is <see cref="EdictNeed.GraceDays"/>).</summary>
        public const int FirstIdleDays = 0;

        /// <summary>The cost's multiplier once an emergency edict runs without cause.</summary>
        public const float FirstIdleFactor = 1.5f;

        /// <summary>Days without cause, past the grace, before the cost grows again: two months more.</summary>
        public const int SecondIdleDays = 60;

        public const float SecondIdleFactor = 2f;

        /// <summary>Days without cause, past the grace, before it grows a last time: five months more.</summary>
        public const int ThirdIdleDays = 150;

        /// <summary>The largest multiplier without cause; it grows no further.</summary>
        public const float ThirdIdleFactor = 2.5f;

        /// <summary>The multiplier for an emergency edict that has run <paramref name="daysWithoutCause"/> days without
        /// its crisis past the grace (<see cref="EdictNeed.DaysWithoutCause"/>); 1 for a negative count (no reason, or the
        /// crisis is there).</summary>
        public static float IdleFactorForDays(int daysWithoutCause, bool reasonGone) =>
            !reasonGone || daysWithoutCause < FirstIdleDays ? 1f
            : daysWithoutCause >= ThirdIdleDays ? ThirdIdleFactor
            : daysWithoutCause >= SecondIdleDays ? SecondIdleFactor
            : FirstIdleFactor;

        /// <summary>The multiplier on an emergency edict's cost for running without its crisis now.</summary>
        public static float IdleFactor(EdictDef edict)
        {
            if (edict == null || edict.reason == EdictReason.None || Find.God == null || !Find.God.IsActive(edict)) return 1f;
            int now = Find.TickManager.TicksGame;
            return IdleFactorForDays(EdictNeed.DaysWithoutCause(edict, now), EdictNeed.ReasonGone(edict, now));
        }

        /// <summary>Whole days <paramref name="edict"/> has stood since it was issued, or -1 when it is not issued.</summary>
        public static int DaysInForce(EdictDef edict)
        {
            GodManager? god = Find.God;
            if (god == null || edict == null || !god.IsIssued(edict)) return -1;
            int at = god.IssuedAtTick(edict);
            if (at < 0) return -1;
            return System.Math.Max(0, (Find.TickManager.TicksGame - at) / GenDate.TicksPerDay);
        }

        /// <summary>The multiplier for an order that has stood <paramref name="days"/> days.</summary>
        public static float FactorForDays(int days) =>
            days >= SecondWearDays ? SecondWearFactor : days >= FirstWearDays ? FirstWearFactor : 1f;

        /// <summary>Whether <paramref name="edict"/> wears at all: it stands until rescinded.</summary>
        public static bool Wears(EdictDef edict) => edict != null && edict.durationDays <= 0f;

        /// <summary>The multiplier on <paramref name="edict"/>'s mood cost now: 1 for one not in force, one that runs a
        /// fixed course, or one too new to wear.</summary>
        public static float Factor(EdictDef edict)
        {
            if (!Wears(edict)) return 1f;
            if (Find.God == null || !Find.God.IsActive(edict)) return 1f;
            int days = DaysInForce(edict);
            float byTime = days < 0 ? 1f : FactorForDays(days);
            return System.Math.Max(byTime, IdleFactor(edict));
        }

        /// <summary>The largest wear among the edicts in force that carry <paramref name="thought"/> as their mood.</summary>
        public static float FactorFor(ThoughtDef thought)
        {
            float factor = 1f;
            var edicts = DefDatabase<EdictDef>.AllDefsListForReading;
            for (int i = 0; i < edicts.Count; i++)
            {
                if (edicts[i].moodThought != thought) continue;
                float f = Factor(edicts[i]);
                if (f > factor) factor = f;
            }
            return factor;
        }

        /// <summary>The edict in force that carries <paramref name="thought"/> as its mood, or null when none does.</summary>
        public static EdictDef? SourceOf(ThoughtDef thought)
        {
            if (thought == null || Find.God == null) return null;
            var edicts = DefDatabase<EdictDef>.AllDefsListForReading;
            for (int i = 0; i < edicts.Count; i++)
            {
                if (edicts[i].moodThought == thought && Find.God.IsActive(edicts[i])) return edicts[i];
            }
            return null;
        }
    }

    /// <summary>
    /// The thought an edict in force lays on a citizen (<see cref="ThoughtWorker_UnderEdict"/>), whose cost grows with
    /// how long the edict has stood (<see cref="EdictWear"/>). A gain is left as it is; only a cost wears.
    /// </summary>
    public class Thought_UnderEdict : Thought_Situational
    {
        public override float BaseMoodOffset
        {
            get
            {
                float offset = base.BaseMoodOffset;
                return offset < 0f ? offset * EdictWear.FactorFor(def) : offset;
            }
        }
    }
}
