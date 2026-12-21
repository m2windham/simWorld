using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Pawns
{
    /// <summary>
    /// The illnesses that took small children (round 6 blind review: builder seed 99 had 53 births and not one death
    /// in ten years; "the smallest and the weakest go first" was written and never happened).
    ///
    /// <para/><b>What was wrong.</b> Every life drew its length from 65 to 95 years (<see cref="Pawn_AgeTracker"/>),
    /// so a child who escaped a raid, a famine and the cold was sure to grow old. No town before the twentieth century
    /// worked that way. Before clean water and vaccines a quarter to a third of children died before five, most of
    /// them in their first year, of fevers, the flux and coughs (England 1550-1750: about 150-200 infant deaths per
    /// 1,000 births and 250-300 under five, Wrigley and Schofield; most pre-modern populations similar or worse).
    ///
    /// <para/><b>The rule.</b> Over a year, a day at a time (<see cref="DailyChance"/>), a child in its first year dies with
    /// <see cref="FirstYearDeathChance"/> and a child of one to four with <see cref="LaterChildhoodDeathChance"/>,
    /// together about 29% before five, times what the civilization knows (<see cref="KnowledgeFactor"/>), and twice
    /// that for a child already wasting from hunger. What brought it down is a well-recorded sequence, read here as:
    /// trained midwives (fewer newborns lost), latrines and clean water (the flux), vaccination (smallpox), city
    /// sewers (cholera and typhoid), germ theory (clean milk, washed hands) and antibiotics. All of it together comes
    /// to about 3% before five, the post-war West, never zero. The factors are this port's reading of that record,
    /// not measured numbers; <c>ChildhoodRiskTests</c> pins the shape (most deaths in the first year, each advance
    /// safer, never safe, hunger worse) rather than the literals.
    ///
    /// <para/>Not RimWorld's, which has no childhood mortality: the arc's. The player's levers are the ones history
    /// had: research, and children who are fed.
    /// </summary>
    public static class ChildhoodRisk
    {
        /// <summary>A child in its first year dies of an illness of the cradle with this chance a year, nothing known.</summary>
        public const float FirstYearDeathChance = 0.20f;

        /// <summary>A child of one to four, the same, per year.</summary>
        public const float LaterChildhoodDeathChance = 0.03f;

        /// <summary>From this age a child is past the years when illness took so many.</summary>
        public const float UnderYears = 5f;

        /// <summary>A child wasting from hunger falls ill and dies more easily: this many times the chance.</summary>
        public const float HungryFactor = 2f;

        /// <summary>Each research that took children's deaths down, and by how much. The labels of the record above.</summary>
        public static readonly IReadOnlyList<(string Research, float Factor)> Advances = new (string, float)[]
        {
            ("Midwifery", 0.85f),
            ("Sanitation", 0.8f),
            ("Vaccination", 0.8f),
            ("UrbanSanitation", 0.6f),
            ("GermTheory", 0.8f),
            ("Biochemistry", 0.3f),
        };

        /// <summary>The product of every known advance's factor; 1 with none known.</summary>
        public static float KnowledgeFactor()
        {
            float f = 1f;
            for (int i = 0; i < Advances.Count; i++)
            {
                ResearchProjectDef? def = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(Advances[i].Research);
                if (def != null && Find.ResearchManager != null && Find.ResearchManager.IsFinished(def)) f *= Advances[i].Factor;
            }
            return f;
        }

        /// <summary>This year's chance <paramref name="child"/> dies of a childhood illness; 0 past
        /// <see cref="UnderYears"/>, for the dead, and for anything not humanlike.</summary>
        public static float DeathChance(Pawn child)
        {
            if (child == null) throw new ArgumentNullException(nameof(child));
            if (child.Dead || !child.RaceProps.Humanlike) return 0f;
            float age = child.ageTracker.AgeBiologicalYearsFloat;
            if (age >= UnderYears) return 0f;
            float chance = (age < 1f ? FirstYearDeathChance : LaterChildhoodDeathChance) * KnowledgeFactor();
            if (HediffDefOf.Malnutrition != null && child.health.hediffSet.HasHediff(HediffDefOf.Malnutrition)) chance *= HungryFactor;
            return Math.Min(1f, chance);
        }

        /// <summary>One day's share of <see cref="DeathChance"/>: the chance that compounded over a year's days gives
        /// the year's chance, so the risk is spread through the year.</summary>
        public static float DailyChance(Pawn child)
        {
            float year = DeathChance(child);
            if (year <= 0f) return 0f;
            if (year >= 1f) return 1f;
            return 1f - (float)Math.Pow(1.0 - year, 1.0 / GenDate.DaysPerYear);
        }
    }

    /// <summary>The illness a child's death names. Its own <c>[DefOf]</c> class, per <c>CLAUDE.md</c>.</summary>
    [DefOf]
    public static class ChildhoodRiskDefOf
    {
        /// <summary>A childhood fever (<see cref="ChildhoodRisk"/>).</summary>
        public static HediffDef ChildhoodFever = null!;
    }
}
