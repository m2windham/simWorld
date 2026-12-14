using System.Collections.Generic;
using System.Runtime.CompilerServices;

using SimWorld.Sim;

namespace SimWorld.Economy
{
    /// <summary>
    /// What the food forecast (<see cref="FoodForecast"/>) and the harvest reckoning
    /// remember between days: a few daily readings of each watched town's stores, whether the town has been told
    /// its food will not last, and which year's harvest it last reckoned.
    ///
    /// <para/><b>Why it is kept, and kept here.</b> A forecast that read only today's stores would cry famine on
    /// a band's first morning, when it carries a week of trail cake and forages the rest; the honest question is
    /// how fast the stores are actually falling, and that takes yesterday. It hangs off the game's
    /// <see cref="God.GodManager"/> (one per game, saved with it by a single line in its <c>ExposeData</c>), so a new
    /// game starts with nothing remembered and a loaded one carries on where the save left it.
    /// </summary>
    public sealed class FoodWatch : IExposable
    {
        private static readonly ConditionalWeakTable<God.GodManager, FoodWatch> ByGame = new ConditionalWeakTable<God.GodManager, FoodWatch>();

        private List<Entry> entries = new List<Entry>();

        /// <summary>The watch belonging to the current game.</summary>
        public static FoodWatch Current => ByGame.GetValue(Find.God, _ => new FoodWatch());

        /// <summary>The watched towns, by tile.</summary>
        public IReadOnlyList<Entry> Entries => entries;

        /// <summary>This town's record, made on first asking.</summary>
        public Entry For(int tile)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].tile == tile) return entries[i];
            }
            var made = new Entry { tile = tile };
            entries.Add(made);
            return made;
        }

        /// <summary>Saves or loads the watch belonging to <paramref name="owner"/>. Called from
        /// <see cref="God.GodManager.ExposeData"/> (lane L5's one line there).</summary>
        public static void ExposeData(God.GodManager owner)
        {
            FoodWatch? watch = Scribe.mode == LoadSaveMode.Saving ? ByGame.GetValue(owner, _ => new FoodWatch()) : null;
            Scribe_Deep.Look(ref watch, "foodWatch");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                ByGame.Remove(owner);
                ByGame.Add(owner, watch ?? new FoodWatch());
            }
        }

        public void ExposeData()
        {
            List<Entry>? list = entries;
            Scribe_Collections.Look(ref list, "entries", LookMode.Deep);
            entries = list ?? new List<Entry>();
        }

        /// <summary>One town's memory.</summary>
        public sealed class Entry : IExposable
        {
            /// <summary>The town's world tile.</summary>
            public int tile = -1;

            /// <summary>Nutrition held at each of the last few day-starts, oldest first.</summary>
            public List<float> readings = new List<float>();

            /// <summary>Nutrition that spoiled in the stores between each reading and the one before it, aligned
            /// with <see cref="readings"/>.</summary>
            public List<float> spoiled = new List<float>();

            /// <summary>Nutrition spoiled since the last reading (<see cref="StoreShrinkage"/> adds to it).</summary>
            public float spoiledSinceReading;

            /// <summary>Whether the town has been told its stores will not last and not yet that they hold.</summary>
            public bool warned;

            /// <summary>Tick of the last warning letter, -1 for none.</summary>
            public int lastWarnTick = -1;

            /// <summary>Days the stores had left when the last warning went out.</summary>
            public float warnedDaysLeft;

            /// <summary>Consecutive days the forecast has read safe since a warning.</summary>
            public int safeDays;

            /// <summary>Fewest days of food the stores held while warned, and the tick it was read.</summary>
            public float lowestDaysOfFood = float.MaxValue;

            /// <summary>See <see cref="lowestDaysOfFood"/>.</summary>
            public int lowestTick = -1;

            /// <summary>The year whose harvest was last reckoned, <see cref="int.MinValue"/> for none.</summary>
            public int reckonedYear = int.MinValue;

            /// <summary>Tick of the last short-harvest letter, -1 for none: a recovery the same day goes to the
            /// chronicle only, since the town has just been told the winter is the danger.</summary>
            public int shortReckoningTick = -1;

            /// <summary>Most of the town's people going hungry (malnourished) on any day while warned (backlog 131).</summary>
            public int mostHungry;

            /// <summary>Deaths of hunger on the ledger when the warning began, -1 when not warned (or a save from before
            /// this field), read as none since.</summary>
            public int hungerDeathsAtWarn = -1;

            /// <summary>Days of food the last warning letter told of: a later reading is "materially worse" only
            /// against what the town was last told, so an unchanged state is not told again every few days.</summary>
            public float warnedDaysOfFood = float.MaxValue;

            /// <summary>Whether the last warning letter said the stores run dry before the harvest.</summary>
            public bool warnedRunsDry;

            /// <summary>Tick of the last "the stores will hold" letter, -1 for none. A recovery is lettered only when
            /// a warning went out after it, so a store that dips and recovers by turns is told once.</summary>
            public int lastRecoveryLetterTick = -1;

            /// <summary>Tick by which the harvest was promised when this run of short readings began, -1 when the
            /// stores are not short or no harvest was in sight. A promise that passes with the stores still short
            /// means the field is eaten as it is cut.</summary>
            public int harvestDueTick = -1;

            /// <summary>Tick the town was told it lives hand to mouth off a field too small for it, -1 for never.</summary>
            public int handToMouthToldTick = -1;

            /// <summary>How many of the town's people were starving when the town was last told of it (0: not told,
            /// or told and since fed long enough to forget).</summary>
            public int starvingTold;

            /// <summary>Consecutive day-starts with nobody starving since the last starving letter.</summary>
            public int fedDays;

            /// <summary>The share (0-1) of about the last season the town held the larder it wants
            /// (<see cref="PreventiveCheck.Note"/>): a running average, 1 for a town that never ran low, a new
            /// town or a save from before this field.</summary>
            public float putByShare = 1f;

            public void ExposeData()
            {
                Scribe_Values.Look(ref tile, "tile", -1);
                List<float>? r = readings;
                Scribe_Collections.Look(ref r, "readings", LookMode.Value);
                readings = r ?? new List<float>();
                List<float>? sp = spoiled;
                Scribe_Collections.Look(ref sp, "spoiled", LookMode.Value);
                spoiled = sp ?? new List<float>();
                Scribe_Values.Look(ref spoiledSinceReading, "spoiledSinceReading");
                Scribe_Values.Look(ref warned, "warned");
                Scribe_Values.Look(ref lastWarnTick, "lastWarnTick", -1);
                Scribe_Values.Look(ref warnedDaysLeft, "warnedDaysLeft");
                Scribe_Values.Look(ref safeDays, "safeDays");
                Scribe_Values.Look(ref lowestDaysOfFood, "lowestDaysOfFood", float.MaxValue);
                Scribe_Values.Look(ref lowestTick, "lowestTick", -1);
                Scribe_Values.Look(ref reckonedYear, "reckonedYear", int.MinValue);
                Scribe_Values.Look(ref shortReckoningTick, "shortReckoningTick", -1);
                Scribe_Values.Look(ref mostHungry, "mostHungry");
                Scribe_Values.Look(ref hungerDeathsAtWarn, "hungerDeathsAtWarn", -1);
                Scribe_Values.Look(ref warnedDaysOfFood, "warnedDaysOfFood", float.MaxValue);
                Scribe_Values.Look(ref warnedRunsDry, "warnedRunsDry");
                Scribe_Values.Look(ref lastRecoveryLetterTick, "lastRecoveryLetterTick", -1);
                Scribe_Values.Look(ref harvestDueTick, "harvestDueTick", -1);
                Scribe_Values.Look(ref handToMouthToldTick, "handToMouthToldTick", -1);
                Scribe_Values.Look(ref starvingTold, "starvingTold");
                Scribe_Values.Look(ref fedDays, "fedDays");
                Scribe_Values.Look(ref putByShare, "putByShare", 1f);
            }
        }
    }
}
