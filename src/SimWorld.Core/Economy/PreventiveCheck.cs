using System;

using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>Fewer children in a town with nothing put by</b>, though nobody in it is hungry yet: the birth roll's second
    /// food reading, beside how fed each couple has been (<c>Needs.Need_Food.WellFedShare</c>, backlog 134).
    ///
    /// <para/><b>The problem it solves.</b> After backlog 134 the birth roll follows a season of each couple's eating.
    /// A town living hand to mouth, fed today off yesterday's hunt and with nothing in the barns, therefore bred at
    /// the full rate, and every child ate the surplus the Agrarian age's "Food in store" condition was waiting on
    /// (builder seed 99, Agrarian from day 260 to day 505 at 0 days held, 54 to 74 people). In RimWorld births are not
    /// a colony matter at all; across the eras a town's growth has to answer its harvests.
    ///
    /// <para/><b>Real-life analogue.</b> Malthus's "preventive check". In the English parish registers (Wrigley and
    /// Schofield, <i>The Population History of England</i>, and Lee's analysis of short-run variation in the same
    /// series) baptisms fell, and marriages were put off, in the year after a harvest failure and with high grain
    /// prices, in parishes where nobody was yet starving: couples who could see the barns were empty waited. It is
    /// distinct from famine amenorrhoea, which the well-fed share already models, and much milder: Lee put a doubling
    /// of the grain price at something over a tenth fewer births, and the worst crisis years at a fifth to a
    /// quarter. A foraging band shares the day's take and puts little by, so it has no barns to look at
    /// (<see cref="TownIntake.ForagersShare"/>): the check starts with farming, as the wanderer rule does.
    ///
    /// <para/><b>Read over a season, not at the roll.</b> The yearly birth roll falls on one tick; a store that dips
    /// for a day between hunts says nothing about the year. So the forecast's daily reading of food put by
    /// (<see cref="FoodForecast.Reading.DaysOfFood"/>, the same reading <see cref="TownIntake.DaysPutBy"/> takes for
    /// a town with a map) feeds a running share of time the town held the larder it wants
    /// (<see cref="TownIntake.WelcomeDays"/>), remembered over a season like the body's own
    /// (<see cref="MemoryTicks"/>), and the roll reads that.
    ///
    /// <para/><b>A well-fed town is untouched.</b> A town that held its larder every day of the season reads exactly 1
    /// and its birth chance is the same float it was. The roll's dice are drawn either way, so the stream does not
    /// move: only a birth whose roll falls inside the lost share changes.
    /// </summary>
    public static class PreventiveCheck
    {
        /// <summary>
        /// The birth chance, against the full one, of a town that held nothing put by for the whole of the last
        /// season. Gentle by design: a quarter fewer births, about the worst year in the English registers, never
        /// none. Not sourced as one figure; tests pin it between a half and certainty.
        /// </summary>
        public const float BareStoresBirthFactor = 0.75f;

        /// <summary>How long the town remembers its stores, for <see cref="Note"/>: a season, the span the body's own
        /// memory of being fed has (<c>Need_Food.WellFedMemoryTicks</c>). Not sourced as a number.</summary>
        public const int MemoryTicks = GenDate.TicksPerQuadrum;

        /// <summary>
        /// One day's reading for one town: moves its running share of time with the larder in hand toward today's
        /// share (<see cref="StoresShare"/>). While the town is a foraging band the share is held at 1, so the first
        /// farming season starts from a clean slate rather than from a band's empty larder.
        /// </summary>
        public static void Note(FoodWatch.Entry entry, FoodForecast.Reading reading)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (TownIntake.ForagersShare())
            {
                entry.putByShare = 1f;
                return;
            }
            float sample = StoresShare(reading.DaysOfFood);
            if (sample >= 1f && entry.putByShare >= 1f) return;
            float weight = 1f - (float)Math.Exp(-GenDate.TicksPerDay / (double)MemoryTicks);
            entry.putByShare = Math.Clamp(entry.putByShare + (sample - entry.putByShare) * weight, 0f, 1f);
        }

        /// <summary>How much of the larder a town wants (<see cref="TownIntake.WelcomeDays"/>) <paramref name="daysPutBy"/>
        /// days of food is, from 0 to 1. Nobody to feed (infinite days) is a full larder.</summary>
        public static float StoresShare(float daysPutBy)
        {
            if (float.IsNaN(daysPutBy)) return 0f;
            if (daysPutBy >= TownIntake.WelcomeDays) return 1f;
            return Math.Clamp(daysPutBy / TownIntake.WelcomeDays, 0f, 1f);
        }

        /// <summary>
        /// The factor on <paramref name="town"/>'s birth chance this year: 1 for a foraging band, for a town with no
        /// forecast kept (one nobody has opened; its people are a ledger, not a larder), and for a town that held its
        /// larder all season; down to <see cref="BareStoresBirthFactor"/> for one that held nothing all season.
        /// </summary>
        public static float BirthFactor(Settlement? town)
        {
            if (town == null || TownIntake.ForagersShare()) return 1f;
            FoodWatch watch = FoodWatch.Current;
            for (int i = 0; i < watch.Entries.Count; i++)
            {
                if (watch.Entries[i].tile == town.tile) return Factor(watch.Entries[i].putByShare);
            }
            return 1f;
        }

        /// <summary>The factor for a season's share <paramref name="putByShare"/> (0-1) of time with the larder in hand.</summary>
        public static float Factor(float putByShare)
        {
            if (putByShare >= 1f) return 1f;
            float share = Math.Clamp(putByShare, 0f, 1f);
            return BareStoresBirthFactor + (1f - BareStoresBirthFactor) * share;
        }
    }
}
