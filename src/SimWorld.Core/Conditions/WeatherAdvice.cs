using System;
using System.Globalization;
using System.Text;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Conditions
{
    /// <summary>
    /// What a spell of weather's first letter adds to its description: what our people do about it by themselves, and
    /// the lever, if the town has one now (backlog 86: "storm and heat letters that name no lever"). A new player read
    /// "Unusual heat lies over the whole civilization" and had no way to tell whether to act, or how.
    ///
    /// <para/><b>Only what the simulation does.</b> Each sentence names behaviour that exists: grown-ups break off work
    /// out of doors for the shade in killing heat and keep small children cool (<c>AI.JobGiver_HeatBreak</c>,
    /// <c>AI.WorkGiver_CoolChild</c>), small children are kept in from the frost (<c>AI.ChildColdWork</c>), lightning
    /// does not strike through a roof (<see cref="GameCondition_Flashstorm"/>) and a fire in the town is beaten out by
    /// whoever is nearest (<c>AI.WorkGiver_FightFires</c>). The edict is named only when
    /// <see cref="GodManager.CanActivate"/> would take it and somebody is actually without a roof.
    ///
    /// <para/><b>Analogue.</b> The almanac's weather notes and the parish crier: what to expect, and what to do, in a
    /// line.
    /// </summary>
    public static class WeatherAdvice
    {
        /// <summary>The line to add after <paramref name="condition"/>'s description, or null when there is none.</summary>
        public static string? For(GameConditionDef condition)
        {
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            switch (condition.defName)
            {
                case "HeatWave":
                    return Join("In the worst of the heat our people leave work out of doors for the shade, and keep the small children cool.",
                        Roofs());
                case "ColdSnap":
                    return Join("Small children are kept in out of the frost.", Roofs());
                case "Flashstorm":
                    return "Lightning does not strike through a roof. A fire in the town is beaten out by whoever is nearest; "
                        + "one out on open ground burns until it burns itself out.";
                default:
                    return null;
            }
        }

        /// <summary>"3 of our people still sleep without a roof. Raise the roofs puts building first for 5 days.", the
        /// second sentence only when that edict can be issued now; null when everyone is housed or the count cannot be
        /// taken.</summary>
        internal static string? Roofs()
        {
            EraConditionContext ctx = EraConditionContext.Now();
            if (!ctx.Measurable || ctx.Citizens <= 0) return null;
            int open = ctx.Citizens - ctx.Housed;
            if (open <= 0) return null;
            var sb = new StringBuilder();
            sb.Append(open >= ctx.Citizens ? "Nobody has a roof yet."
                : open == 1 ? "1 of our people still sleeps without a roof."
                : Num(open) + " of our people still sleep without a roof.");
            EdictDef? edict = DefDatabase<EdictDef>.GetNamedSilentFail("RaiseTheRoofs");
            GodManager? god = Find.God;
            if (edict != null && god != null && god.CanActivate(edict))
            {
                sb.Append(' ').Append(edict.LabelCap).Append(" puts building first");
                if (edict.durationDays > 0f) sb.Append(" for ").Append(Num((int)Math.Round(edict.durationDays))).Append(" days");
                sb.Append('.');
            }
            return sb.ToString();
        }

        private static string Join(string first, string? second) => second == null ? first : first + " " + second;

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
