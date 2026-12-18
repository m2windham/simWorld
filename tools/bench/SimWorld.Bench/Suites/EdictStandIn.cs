using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Sim;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// A stand-in for the player's hand on the edicts, for <c>--suite arc --edicts auto</c>. Nothing in a headless
    /// game issues an edict (only the god does), so without this an arc run says nothing about which edicts a
    /// town would use or what they change. It is a plain, deterministic policy, not a recommendation and not a
    /// target: it issues standing institutions, prefers the newest age's, trades an old one for a new one when
    /// the slots are full, and rescinds the edict that costs most mood when the town is miserable.
    ///
    /// <para/>An emergency measure (<see cref="EdictDef.reason"/>) it issues only while its crisis is there, and lifts
    /// once the town says its reason is gone (<see cref="EdictNeed.ReasonGone"/>), before any other change (backlog 91).
    ///
    /// <para/>It leaves alone what needs a reason the stand-in cannot read: bursts and calls to arms
    /// (<see cref="EdictDef.durationDays"/>, <see cref="EdictDef.exclusiveWork"/>, take up arms), lean rations
    /// and feasts. It decides every <see cref="Every"/> days and makes at most one change a decision, so a
    /// trade-off has time to show before it is reversed. It writes through <see cref="GodManager"/>'s own
    /// <c>Activate</c>/<c>Deactivate</c>, the same calls the god view's commands make.
    /// </summary>
    internal sealed class EdictStandIn
    {
        public const int Every = 5;

        /// <summary>Below this mean mood (0-1) the stand-in rescinds the edict that costs most mood.</summary>
        public const float MiserableBelow = 0.4f;

        /// <summary>At or above this it is content to fill a free slot with an edict that costs mood.</summary>
        public const float ContentAbove = 0.5f;

        private readonly List<string> log = new List<string>();
        private int printedThrough;

        public void DayTick(int day, float meanMood)
        {
            if (day % Every != 0) return;
            GodManager god = Find.God;

            // An emergency measure whose emergency has passed is lifted, as a sensible player lifts it on the town's
            // letter (backlog 91): a mobilization does not stand through years of peace.
            int now = Find.TickManager.TicksGame;
            EdictDef? spent = god.IssuedEdicts.Where(e => e.reason != EdictReason.None && EdictNeed.ReasonGone(e, now))
                .OrderBy(e => e.defName).FirstOrDefault();
            if (spent != null)
            {
                int quiet = EdictNeed.QuietDays(spent, now);
                if (god.Deactivate(spent)) log.Add("d" + day + " lift " + spent.defName + " (no need for it in " + quiet + " days)");
                return;
            }

            if (meanMood < MiserableBelow)
            {
                EdictDef? worst = god.IssuedEdicts.Where(e => Mood(e) < 0f).OrderBy(Mood).ThenBy(e => e.defName).FirstOrDefault();
                if (worst != null && god.Deactivate(worst)) log.Add("d" + day + " rescind " + worst.defName + " (mood " + meanMood.ToString("0.00") + ")");
                return;
            }

            // Only what this age offers: an edict of a later age, or one this age has outgrown, is no candidate.
            // Trying one anyway would trade an institution away for nothing every decision.
            int era = Find.ResearchManager.CurrentEra?.order ?? 0;
            List<EdictDef> candidates = DefDatabase<EdictDef>.AllDefsListForReading
                .Where(Standing)
                .Where(e => e.reason == EdictReason.None || EdictNeed.CrisisNow(e.reason, now))
                .Where(e => e.requiredEra!.order <= era && (e.obsoleteEra == null || e.obsoleteEra.order > era))
                .Where(e => !god.IsIssued(e))
                .Where(e => meanMood >= ContentAbove || Mood(e) >= 0f)
                .OrderByDescending(e => e.requiredEra!.order).ThenByDescending(Mood).ThenBy(e => e.defName)
                .ToList();

            foreach (EdictDef next in candidates)
            {
                if (god.CanActivate(next))
                {
                    if (god.Activate(next)) log.Add("d" + day + " issue " + next.defName);
                    return;
                }
            }

            // The slots are full: trade the oldest age's institution for a newer one, if there is one to have.
            if (god.IssuedEdicts.Count < god.EdictSlots) return;
            EdictDef? oldest = god.IssuedEdicts.Where(Standing).OrderBy(e => e.requiredEra!.order).ThenBy(e => e.defName).FirstOrDefault();
            if (oldest == null) return;
            EdictDef? newer = candidates.FirstOrDefault(e => e.requiredEra!.order > oldest.requiredEra!.order);
            if (newer == null) return;
            god.Deactivate(oldest);
            if (god.Activate(newer)) log.Add("d" + day + " replace " + oldest.defName + " with " + newer.defName);
            else
            {
                god.Activate(oldest);
                log.Add("d" + day + " could not issue " + newer.defName + "; kept " + oldest.defName);
            }
        }

        /// <summary>The edicts in force and the slots, then every change since the last line.</summary>
        public string Line()
        {
            GodManager god = Find.God;
            var sb = new StringBuilder();
            sb.Append("edicts ").Append(god.IssuedEdicts.Count).Append('/').Append(god.EdictSlots).Append(": ");
            sb.Append(god.IssuedEdicts.Count == 0 ? "none" : string.Join(", ", god.IssuedEdicts.Select(e => e.defName)));
            if (printedThrough < log.Count)
            {
                sb.Append(" | ").Append(string.Join("; ", log.Skip(printedThrough)));
                printedThrough = log.Count;
            }
            return sb.ToString();
        }

        public string Summary() => "Edict stand-in, every change:\n" + (log.Count == 0 ? "  none" : "  " + string.Join("\n  ", log));

        private static bool Standing(EdictDef e) =>
            e.requiredEra != null && e.durationDays <= 0f && !e.exclusiveWork && !e.rationFood && !e.restDay;

        private static float Mood(EdictDef e) =>
            e.moodThought?.stages == null || e.moodThought.stages.Count == 0 || e.moodThought.stages[0] == null
                ? 0f
                : e.moodThought.stages[0]!.baseMoodEffect;
    }
}
