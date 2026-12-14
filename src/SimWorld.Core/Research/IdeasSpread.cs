using System;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// What a town still has to learn costs less once the world around it has moved on (backlog item 42, system:
    /// research, translation "ideas spread").
    ///
    /// <para/><b>The RimWorld mechanic.</b> None. A RimWorld colony prices a project by its tech level against the
    /// colony's own, and nothing anybody else knows makes it cheaper.
    ///
    /// <para/><b>The problem across the eras.</b> Each era's research is priced as a frontier
    /// (<see cref="EraDef.researchCostFactor"/>), the price of breaking new ground on the design ladder
    /// (<c>docs/design/era-progression.md</c>, Pricing). A town that falls behind that ladder, because a war, a
    /// plague or a missing ore held it, used to pay the frontier's price for knowledge its neighbours had held for
    /// years, and stayed behind: on the eight-seed baseline the last town entered Information 155 days after the
    /// first, and three of eight never reached Exotic in 900 days.
    ///
    /// <para/><b>What real towns did.</b> Learning what others already know is far cheaper than finding it.
    /// Late industrialisers took up the railway, the factory and the power loom in a fraction of the time the first
    /// had needed (Gerschenkron's advantage of backwardness), and the lag between a technology's first use and its
    /// arrival elsewhere shrank as trade and contact grew. The knowledge travels in traders' packs, in hired
    /// craftsmen and in the neighbours' own workshops, and it travels a little further every year.
    ///
    /// <para/><b>The rule.</b> A town is in an era while it learns that era's research
    /// (<see cref="ResearchManager.CurrentEra"/>), and the world's clock spends <see cref="EraDef.intendedYears"/>
    /// in each era before it moves on (<see cref="FactionAdvancement.DayReached"/>). Once the world has moved past
    /// an era, what is left of it costs less the longer the world has known it: from the era's full frontier price
    /// on the day the world left it, falling evenly to RimWorld's price over the era's own length again. A town on
    /// the ladder or ahead of it has left each era by the day the world does, so it pays the frontier price
    /// exactly as derived and the pacing is unchanged for it; only a town the world has outrun gets the help, and
    /// the further behind it is, the more. An era the town has left already costs RimWorld's price
    /// (<see cref="EraPacing.IsMastered"/>), so the two meet. An era ahead of the one the town lives in gets no help
    /// (<see cref="EraPacing.IsAheadOfPractice"/>, backlog 124): a neighbour's craft is cheap only to people who can put
    /// it to use, and on seed 99 the help let a Bronze-age town with no forge learn the whole Classical age in a year.
    ///
    /// <para/>Stateless: read off the game clock and the content, so there is nothing to save.
    /// </summary>
    public static class IdeasSpread
    {
        /// <summary>
        /// The era multiplier for a project of <paramref name="era"/> that the town has not yet left behind:
        /// <see cref="EraDef.researchCostFactor"/>, lowered toward 1 by <see cref="KnownShare"/>.
        /// </summary>
        public static float CostFactor(EraDef era)
        {
            if (era == null) throw new ArgumentNullException(nameof(era));
            float frontier = era.researchCostFactor;
            return frontier + (1f - frontier) * KnownShare(era);
        }

        /// <summary>
        /// How far <paramref name="era"/>'s knowledge has spread, from 0 to 1: 0 until the world has left the era,
        /// then the share of the era's length that has passed since.
        /// </summary>
        public static float KnownShare(EraDef era) => KnownShareAt(era, Find.TickManager?.TicksGame ?? 0);

        /// <summary><see cref="KnownShare"/> at <paramref name="ticksGame"/>.</summary>
        public static float KnownShareAt(EraDef era, int ticksGame)
        {
            if (era == null) throw new ArgumentNullException(nameof(era));
            double lengthDays = (double)era.intendedYears * GenDate.DaysPerYear;
            double sinceLeftDays = (double)ticksGame / GenDate.TicksPerDay - FactionAdvancement.DayReached(era) - lengthDays;
            if (sinceLeftDays <= 0d) return 0f;
            if (lengthDays <= 0d) return 1f;
            return (float)Math.Min(1d, sinceLeftDays / lengthDays);
        }
    }
}
