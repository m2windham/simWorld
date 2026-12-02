using System;

using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Pawns
{
    /// <summary>
    /// Worn clothes and armour wear out (RimWorld: <c>Pawn_ApparelTracker.TakeWearoutDamageForDay</c> and the
    /// armour-takes-damage half of <c>ArmorUtility.ApplyArmor</c>; translation recorded in
    /// <c>docs/status.json</c>). Before this, nothing ever took a hit point off a worn piece, and every coat in a
    /// Bronze-age save sat at 100% (backlog item 8).
    ///
    /// <para/><b>Daily wear.</b> Each piece loses <see cref="Defs.ApparelProperties.wearPerDay"/> hit points per
    /// day it is worn. A fractional rate is spread across days by a fixed per-piece phase, not a random roll, so
    /// a rate of 0.5 is one hit point every other day and adds no draw to the seeded stream (RimWorld rounds
    /// randomly; this port keeps tick paths free of draws that would shift every later roll).
    ///
    /// <para/><b>Combat wear.</b> A piece that rolls against a hit takes <see cref="CombatWearFactor"/> of the
    /// hit's pre-armour damage, whether it stopped the blow or not: a parried sword still gouges the mail.
    /// Recalled from RimWorld as "about a quarter", not read; tests pin that a hit wears the piece that took it
    /// and spares one that did not, not the fraction.
    ///
    /// <para/><b>Rags, not nakedness.</b> Wear never takes a piece that is being worn below
    /// <see cref="FloorFraction"/> of its hit points. A worn-out coat stays on as a ragged coat, keeping some of
    /// its warmth and armour (<see cref="Stats.StatPart_ApparelCondition"/>), until a replacement is made. Where
    /// the town has no hide or cloth to make one, nobody is left bare in winter because a garment fell apart.
    ///
    /// <para/><b>Thresholds.</b> Under <see cref="WornFraction"/> a piece is worn: it protects and insulates
    /// less, the settlement starts a replacement (<see cref="Crafting.OutfittingInitiative"/>,
    /// <see cref="Crafting.Armoury"/>), and when it comes off it is cut up for rags rather than left lying as
    /// stock. Under <see cref="RaggedFraction"/> its wearer minds (<see cref="ThoughtWorker_ApparelThreadbare"/>).
    /// </summary>
    public static class ApparelWear
    {
        /// <summary>Under this share of its hit points a piece is worn out and due for replacing. It is also the
        /// knee of <see cref="AI.JobGiver_OptimizeApparel.HitPointsPercentScoreFactorCurve"/>, so the town's idea
        /// of "worn" and a wearer's idea of "worth changing" agree.</summary>
        public const float WornFraction = 0.5f;

        /// <summary>Under this share a piece is threadbare and its wearer minds.</summary>
        public const float RaggedFraction = 0.2f;

        /// <summary>Wear never takes a worn piece below this share of its hit points.</summary>
        public const float FloorFraction = 0.1f;

        /// <summary>Share of a hit's pre-armour damage that each piece rolling against it takes.</summary>
        public const float CombatWearFactor = 0.25f;

        /// <summary>How much of its hit points <paramref name="thing"/> has left, 0..1. A thing that does not use
        /// hit points is always whole.</summary>
        public static float Condition(Thing thing)
        {
            if (thing == null) throw new ArgumentNullException(nameof(thing));
            if (!thing.def.useHitPoints) return 1f;
            int max = thing.MaxHitPoints;
            if (max <= 0) return 1f;
            return Math.Clamp(thing.HitPoints / (float)max, 0f, 1f);
        }

        public static bool IsWorn(Thing thing) => thing?.def?.apparel != null && Condition(thing) < WornFraction;

        public static bool IsRagged(Thing thing) => thing?.def?.apparel != null && Condition(thing) < RaggedFraction;

        /// <summary>The lowest hit points wear can leave <paramref name="apparel"/> at while it is worn.</summary>
        public static int FloorHitPoints(Thing apparel)
        {
            if (apparel == null) throw new ArgumentNullException(nameof(apparel));
            return Math.Max(1, (int)Math.Ceiling(apparel.MaxHitPoints * FloorFraction));
        }

        /// <summary>Hit points <paramref name="apparel"/> loses on day <paramref name="day"/>: the whole part of
        /// its rate every day, and the fractional part on the days a fixed per-piece phase carries over a whole
        /// number. Over any run of days it sums to the rate times the days, give or take one.</summary>
        public static int WearForDay(Thing apparel, int day)
        {
            if (apparel == null) throw new ArgumentNullException(nameof(apparel));
            float rate = apparel.def.apparel?.wearPerDay ?? 0f;
            if (rate <= 0f) return 0;
            double phase = HashInterval.OffsetTicks(apparel.thingIDNumber) % 1000 / 1000.0;
            return (int)(Math.Floor(rate * (day + 1L) + phase) - Math.Floor(rate * (double)day + phase));
        }

        /// <summary>Takes up to <paramref name="amount"/> hit points off a piece being worn, never below
        /// <see cref="FloorHitPoints"/> and never destroying it. Returns the hit points actually taken.</summary>
        public static int Wear(Thing apparel, int amount)
        {
            if (apparel == null) throw new ArgumentNullException(nameof(apparel));
            if (amount <= 0 || !apparel.def.useHitPoints || apparel.Destroyed) return 0;
            int floor = FloorHitPoints(apparel);
            if (apparel.HitPoints <= floor) return 0;
            int taken = Math.Min(amount, apparel.HitPoints - floor);
            apparel.HitPoints -= taken;
            return taken;
        }

        /// <summary>Combat wear on <paramref name="apparel"/> from a hit of <paramref name="damageBeforeArmour"/>
        /// that it rolled against. Rounded half away from zero, without a draw.</summary>
        public static int WearFromHit(Thing apparel, float damageBeforeArmour)
        {
            if (apparel == null) throw new ArgumentNullException(nameof(apparel));
            int amount = (int)Math.Round(damageBeforeArmour * CombatWearFactor, MidpointRounding.AwayFromZero);
            return Wear(apparel, amount);
        }
    }
}
