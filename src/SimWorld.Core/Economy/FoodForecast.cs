using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Weather;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>Tuning for <see cref="FoodForecast"/>. All this port's own; pinned by behaviour in
    /// <c>FoodForecastTests</c> (a falling store short of the harvest warns once, a rising one never does, a
    /// recovered one says so), never by these literals.</summary>
    public static class FoodForecastTuning
    {
        /// <summary>Days of readings the trend is taken over: the fall from five day-starts ago to today. Long
        /// enough that one good hunt does not hide a falling store, short enough to see a drought bite.</summary>
        public const int TrendDays = 5;

        /// <summary>With no harvest in sight (nothing grows here, or not within two years), how near running dry
        /// the stores must come before the town is warned: a season.</summary>
        public const float NoHarvestHorizonDays = GenDate.DaysPerQuadrum;

        /// <summary>Days of food (if nothing more came in) below which a falling store is always announced,
        /// whatever the harvest looks like: the floor under "starvation is always announced first".</summary>
        public const float CriticalDays = 3f;

        /// <summary>Days of food under which a town lives hand to mouth: announced even when the stores are not
        /// falling, because nothing stands between it and a hungry day but tomorrow's hunt.</summary>
        public const float HandToMouthDays = 1f;

        /// <summary>Days past the harvest the stores must reach, three days running, before the town is told
        /// they hold again (so a good hunt on one day does not end the warning).</summary>
        public const float RecoveryMarginDays = 5f;

        /// <summary>Consecutive safe readings before the recovery line.</summary>
        public const int RecoveryDays = 3;

        /// <summary>Least gap between two warnings, unless the second is the critical one.</summary>
        public const float WarnCooldownDays = 10f;

        /// <summary>Days of food at the low point at or under which a recovery also goes down in the chronicle
        /// as a close call.</summary>
        public const float CloseCallDays = 5f;

        /// <summary>
        /// A store falling by less than this share of what the town eats in a day is "barely falling": the town
        /// brings in nearly all it eats. Its trend is not turned into a date: four days of food falling by a
        /// hundredth of a day's eating a day reads, as "they last about 530 days" (handsoff-99 day 480), as a
        /// promise nobody could make, when what the five days showed is that the stores held about level.
        /// </summary>
        public const float BarelyFallingShare = 0.1f;
    }

    /// <summary>
    /// <b>The hungry gap, seen coming.</b> Once a day, for each town the player has opened, compares how fast its
    /// stores are falling with how long it is until the next harvest. When the food will run out first, a letter
    /// says so in numbers (mouths, days of food, days to the crop) and names the levers the town has now; once the
    /// stores will hold again, a second letter says so, and if the town came close the chronicle keeps it as a
    /// close call.
    ///
    /// <para/><b>Real-life analogue.</b> The "hungry months" before harvest in pre-modern England, June and July,
    /// when last year's grain ran low and the new crop was not yet cut; and the dearth orders of 1586, under which
    /// justices surveyed the barns and markets and reported how long the grain would last, so that the council
    /// could buy abroad and order restraint before people starved rather than after. A town in this game is told
    /// the same three things those surveys counted: mouths, stock, and time to harvest.
    ///
    /// <para/><b>Why the trend and not today's stock.</b> A founding band carries about a week of trail cake and
    /// lives off foraging and the hunt; read against today's stock alone, every game would open with a famine
    /// warning that never came true. The forecast reads how far the stores actually fell over the last
    /// <see cref="FoodForecastTuning.TrendDays"/> days, so income the town already has (berries, game, a field
    /// coming in) counts, and a store that is rising never warns.
    ///
    /// <para/><b>No roll, and no lever pulled.</b> It only writes letters and chronicle lines; every remedy it
    /// names is the player's to take.
    /// </summary>
    public static class FoodForecast
    {
        /// <summary>Daily entry point, on the larder's cadence (<see cref="SettlementLarder.Tick"/>): runs on the
        /// pass that starts each day, for every town of the player's civilization that has a map.</summary>
        public static void Tick()
        {
            if (Find.TickManager.TicksGame % GenDate.TicksPerDay != 0) return;
            Game? game = Find.CurrentGame;
            if (game == null) return;
            IReadOnlyList<Settlement> towns = game.CivilizationTarget.Settlements;
            for (int i = 0; i < towns.Count; i++)
            {
                Map.Map? map = towns[i].InteriorMap;
                if (map == null) continue;
                // The reckoning first: a short harvest found today keeps the day's recovery out of the letters.
                HarvestReckoning.RunDay(towns[i], map);
                RunDay(towns[i], map);
            }
        }

        /// <summary>What one day's reading found, for tests and for the reckoning.</summary>
        public readonly struct Reading
        {
            public Reading(float stock, float burnPerDay, float fallPerDay, float daysToHarvest, bool hasTrend, float stockThen = 0f, float spoiledInWindow = 0f)
            {
                SpoiledInWindow = spoiledInWindow;
                Stock = stock;
                StockThen = stockThen;
                BurnPerDay = burnPerDay;
                FallPerDay = fallPerDay;
                DaysToHarvest = daysToHarvest;
                HasTrend = hasTrend;
            }

            /// <summary>Nutrition held on the map and in the ledger.</summary>
            public float Stock { get; }

            /// <summary>Nutrition that spoiled in the stores over the trend window.</summary>
            public float SpoiledInWindow { get; }

            /// <summary>Nutrition held at the start of the trend window.</summary>
            public float StockThen { get; }

            /// <summary>Nutrition the town's people eat in a day.</summary>
            public float BurnPerDay { get; }

            /// <summary>How much the stores fell per day over the trend window (0 when they held or rose).</summary>
            public float FallPerDay { get; }

            /// <summary>Days until the next harvest (infinite when none is in sight).</summary>
            public float DaysToHarvest { get; }

            /// <summary>Whether there were enough days of readings to have a trend at all.</summary>
            public bool HasTrend { get; }

            /// <summary>Days the stock feeds everyone if nothing more came in.</summary>
            public float DaysOfFood => BurnPerDay > 0f ? Stock / BurnPerDay : float.PositiveInfinity;

            /// <summary>Days until the stores run dry at the rate they are falling.</summary>
            public float DaysLeft => FallPerDay > 0f ? Stock / FallPerDay : float.PositiveInfinity;

            /// <summary>Falling, but by less than <see cref="FoodForecastTuning.BarelyFallingShare"/> of a day's
            /// eating a day: the town brings in nearly all it eats, and the trend names no date worth telling.</summary>
            public bool BarelyFalling => FallPerDay > 0f && FallPerDay < FoodForecastTuning.BarelyFallingShare * BurnPerDay;

            /// <summary>The harvest, or with none in sight a season (<see cref="FoodForecastTuning.NoHarvestHorizonDays"/>):
            /// what the stores must last to.</summary>
            public float Horizon => float.IsInfinity(DaysToHarvest) ? FoodForecastTuning.NoHarvestHorizonDays : DaysToHarvest;

            /// <summary>Whether, at the rate they are falling, the stores run dry before <see cref="Horizon"/>.</summary>
            public bool RunsDryFirst => FallPerDay > 0f && DaysLeft < Horizon;

            /// <summary>Whether, on this reading, the stores run dry before the harvest (or, with none in sight,
            /// within a season), or are nearly empty and still falling.</summary>
            public bool Short
            {
                get
                {
                    if (!HasTrend) return false;
                    // Hand to mouth: under a day in store, even if not falling, is one bad hunt from hunger.
                    if (DaysOfFood < FoodForecastTuning.HandToMouthDays) return true;
                    if (FallPerDay <= 0f) return false;
                    if (DaysOfFood < FoodForecastTuning.CriticalDays) return true;
                    return RunsDryFirst;
                }
            }

            /// <summary>Whether the stores clearly hold to the harvest: not falling, or falling slowly enough to
            /// last past it by <see cref="FoodForecastTuning.RecoveryMarginDays"/>.</summary>
            public bool Holds
            {
                get
                {
                    if (FallPerDay <= 0f) return DaysOfFood >= FoodForecastTuning.CriticalDays;
                    return DaysLeft >= Horizon + FoodForecastTuning.RecoveryMarginDays;
                }
            }
        }

        /// <summary>Takes today's reading of <paramref name="settlement"/>, records it, and returns it.</summary>
        public static Reading Read(Settlement settlement, Map.Map map, FoodWatch.Entry entry)
        {
            float stock = HuntingInitiative.NutritionAvailable(settlement, map);
            float burn = HuntingInitiative.NutritionEatenPerDay(settlement, map);

            entry.readings.Add(stock);
            entry.spoiled.Add(entry.spoiledSinceReading);
            entry.spoiledSinceReading = 0f;
            while (entry.readings.Count > FoodForecastTuning.TrendDays + 1) entry.readings.RemoveAt(0);
            while (entry.spoiled.Count > entry.readings.Count) entry.spoiled.RemoveAt(0);
            bool hasTrend = entry.readings.Count > FoodForecastTuning.TrendDays;
            float fall = hasTrend ? Math.Max(0f, (entry.readings[0] - stock) / FoodForecastTuning.TrendDays) : 0f;

            ThingDef? crop = FarmingInitiative.CropFor(map);
            float toHarvest = HarvestCalendar.DaysToNextHarvest(map, crop, MapClimate.TryResolve(map));
            float spoiled = 0f;
            for (int i = 1; i < entry.spoiled.Count; i++) spoiled += entry.spoiled[i];
            return new Reading(stock, burn, fall, toHarvest, hasTrend, entry.readings[0], spoiled);
        }

        /// <summary>One day for one town: read, and write the letter the reading calls for, if any. Returns the
        /// reading. Public so a test can drive a day without arranging the clock.</summary>
        public static Reading RunDay(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            FoodWatch.Entry entry = FoodWatch.Current.For(settlement.tile);
            Reading r = Read(settlement, map, entry);
            if (r.BurnPerDay <= 0f) return r;
            int now = Find.TickManager.TicksGame;

            if (r.Short)
            {
                entry.safeDays = 0;
                if (r.DaysOfFood < entry.lowestDaysOfFood)
                {
                    entry.lowestDaysOfFood = r.DaysOfFood;
                    entry.lowestTick = now;
                }

                float sinceLast = entry.lastWarnTick < 0 ? float.PositiveInfinity : (now - entry.lastWarnTick) / (float)GenDate.TicksPerDay;
                bool critical = r.DaysOfFood < FoodForecastTuning.CriticalDays;
                bool first = !entry.warned && sinceLast >= FoodForecastTuning.WarnCooldownDays;
                // Still short and much worse than when last told (or now nearly empty): say so again, so the
                // last letter before an empty store is never a week old.
                // (Only while falling: a town living hand to mouth for weeks is told once, not every third day.)
                bool worse = entry.warned && sinceLast >= FoodForecastTuning.CriticalDays && r.FallPerDay > 0f
                    && (critical || r.DaysLeft < entry.warnedDaysLeft * 0.5f);
                if (first || worse || (!entry.warned && critical))
                {
                    SendWarning(settlement, map, r, followUp: entry.warned, entry.warned ? entry.warnedDaysLeft : float.PositiveInfinity);
                    entry.lastWarnTick = now;
                    entry.warnedDaysLeft = r.DaysLeft;
                }
                if (!entry.warned)
                {
                    entry.warned = true;
                    if (entry.lastWarnTick != now)
                    {
                        // Short again within the cooldown of the last warning: the earlier letter still stands.
                        entry.warnedDaysLeft = r.DaysLeft;
                    }
                }
                return r;
            }

            if (!entry.warned) return r;
            if (r.DaysOfFood < entry.lowestDaysOfFood)
            {
                entry.lowestDaysOfFood = r.DaysOfFood;
                entry.lowestTick = now;
            }
            entry.safeDays = r.Holds ? entry.safeDays + 1 : 0;
            if (entry.safeDays < FoodForecastTuning.RecoveryDays) return r;

            SendRecovery(settlement, map, r, entry);
            entry.warned = false;
            entry.safeDays = 0;
            entry.lowestDaysOfFood = float.MaxValue;
            entry.lowestTick = -1;
            return r;
        }

        // -----------------------------------------------------------------------------------------------
        // The letters.
        // -----------------------------------------------------------------------------------------------

        /// <summary>
        /// The warning letter. Every sentence in it is the same reading's: the opening says the stores run dry before
        /// the harvest only when the trend it then quotes does, a follow-up says the stores fall faster only when
        /// they run dry sooner than the last letter said (<paramref name="lastDaysLeft"/>), and a store that is barely
        /// falling is not given a date. Before, a store under three days was always told it "will not last to the
        /// harvest", then in the next sentence that it ran dry in 18 days with the crop 4 days off
        /// (handsoff-99 day 543), and every follow-up said "faster than they were" though the fall had slowed.
        /// </summary>
        private static void SendWarning(Settlement settlement, Map.Map map, Reading r, bool followUp, float lastDaysLeft)
        {
            int mouths = Mouths(settlement);
            ThingDef? crop = FarmingInitiative.CropFor(map);
            var text = new StringBuilder();
            bool handToMouth = r.FallPerDay <= 0f || r.BarelyFalling;
            text.Append(Opening(r, followUp, lastDaysLeft));
            text.Append(settlement.name).Append(" has ").Append(Int(mouths)).Append(mouths == 1 ? " mouth" : " mouths")
                .Append(" and ").Append(Days(r.DaysOfFood)).Append(" of food if nothing more came in. ");
            if (handToMouth)
            {
                text.Append("One poor day of hunting or foraging and people go hungry, ");
            }
            else
            {
                text.Append(Int(FoodForecastTuning.TrendDays)).Append(" days ago the stores held ")
                    .Append(Days(r.BurnPerDay > 0f ? r.StockThen / r.BurnPerDay : 0f)).Append(" of food; at the rate they have fallen since,")
                    .Append(r.RunsDryFirst ? " they run dry in " : " they would last ").Append(AboutDays(r.DaysLeft)).Append(", ");
            }
            text.Append(float.IsInfinity(r.DaysToHarvest)
                ? "and no harvest is in sight."
                : "and " + HarvestCalendar.CropWord(crop) + " is " + AboutDays(r.DaysToHarvest) + " off.");

            float fellBy = r.StockThen - r.Stock;
            if (r.SpoiledInWindow > 0f && fellBy > 0f && r.SpoiledInWindow >= 0.1f * fellBy)
            {
                text.Append(" About ").Append(Days(r.SpoiledInWindow / r.BurnPerDay))
                    .Append(" of what was lost went bad in the stores rather than being eaten: fresh meat and cooked food keep only days unless it freezes, or they are dried into trail cake.");
            }

            List<string> levers = Levers(settlement, map);
            if (levers.Count > 0)
            {
                text.Append("\n\nWhat can be done:");
                for (int i = 0; i < levers.Count; i++) text.Append("\n- ").Append(levers[i]);
            }

            string label = (r.DaysOfFood < FoodForecastTuning.CriticalDays ? "Stores nearly empty: " : "Food will run short: ") + settlement.name;
            LetterDef kind = r.DaysOfFood < FoodForecastTuning.CriticalDays ? LetterDefOf.ThreatBig : LetterDefOf.NegativeEvent;
            Find.LetterStack?.ReceiveLetter(label, text.ToString(), kind);
            Find.Storyteller?.RecordChronicle("Food short: " + settlement.name + " has " + Days(r.DaysOfFood) + " of food, "
                + (float.IsInfinity(r.DaysToHarvest) ? "with no harvest in sight." : Days(r.DaysToHarvest) + " before " + HarvestCalendar.CropWord(crop) + " comes in."));
        }

        /// <summary>The warning's first sentence, true to the reading it opens.</summary>
        internal static string Opening(Reading r, bool followUp, float lastDaysLeft)
        {
            if (r.FallPerDay <= 0f) return "The stores are all but empty, and the town eats what it brings in each day. ";
            if (r.BarelyFalling) return "The stores are all but empty, and the town brings in barely less than it eats each day. ";
            if (!r.RunsDryFirst)
            {
                return float.IsInfinity(r.DaysToHarvest)
                    ? "The stores are nearly empty, though at the rate they are falling they should last the season. "
                    : "The stores are nearly empty, though at the rate they are falling they should reach the harvest. ";
            }
            if (!followUp) return "The stores will not last to the harvest. ";
            return r.DaysLeft < lastDaysLeft ? "The stores are still falling, faster than they were. " : "The stores are still falling. ";
        }

        private static void SendRecovery(Settlement settlement, Map.Map map, Reading r, FoodWatch.Entry entry)
        {
            ThingDef? crop = FarmingInitiative.CropFor(map);
            string holds = r.FallPerDay <= 0f
                ? "the stores are no longer falling"
                : r.BarelyFalling ? "the stores have all but stopped falling"
                : "at the rate they are falling they last " + AboutDays(r.DaysLeft);
            string text = "Recovery: the stores at " + settlement.name + " hold to the harvest. They stand at "
                + Days(r.DaysOfFood) + " of food, " + holds
                + (float.IsInfinity(r.DaysToHarvest) ? "." : ", and " + HarvestCalendar.CropWord(crop) + " is " + AboutDays(r.DaysToHarvest) + " off.");
            // The near harvest is safe, but if the reckoning has just said the winter is not, a cheerful letter
            // beside it would read as a contradiction: the chronicle keeps the recovery instead.
            bool shortToday = entry.shortReckoningTick >= 0 && Find.TickManager.TicksGame - entry.shortReckoningTick < GenDate.TicksPerDay;
            if (!shortToday) Find.LetterStack?.ReceiveLetter("The stores will hold: " + settlement.name, text, LetterDefOf.PositiveEvent);
            Find.Storyteller?.RecordChronicle("Recovery: the stores at " + settlement.name + " hold to the harvest.");

            if (entry.lowestTick >= 0 && entry.lowestDaysOfFood <= FoodForecastTuning.CloseCallDays)
            {
                int day = entry.lowestTick / GenDate.TicksPerDay;
                SimWorld.Director.CloseCalls.Note("FewestDaysOfFood", -entry.lowestDaysOfFood, settlement.name + " was down to " + Days(entry.lowestDaysOfFood)
                    + " of food on day " + Int(day) + ", and came through without going hungry.");
            }
        }

        /// <summary>
        /// The remedies a town in want can reach for now, in words: the food edicts its era allows (with a note
        /// when one is already in force, resting, or waiting on a free slot), a caravan at the gate with food to
        /// sell, and the hunters. Only what the simulation carries out: every edict named is one
        /// <c>GodCommands.IssueEdict</c> would take in this era.
        /// </summary>
        public static List<string> Levers(Settlement settlement, Map.Map map)
        {
            var levers = new List<string>();
            bool growing = HarvestCalendar.GrowsIn(MapClimate.TryResolve(map), HarvestCalendar.TwelfthAt(Find.TickManager.TicksAbs));

            AddEdict(levers, "LeanRations", "grown folk eat only when truly hungry, so the stores last longer; everyone feels it");
            if (growing) AddEdict(levers, "BreakTheSod", "every hand to the fields for ten days and the field doubled; the crop it sows is a growing time away");
            AddEdict(levers, "HuntersMandate", "every able hand goes after game for three days");

            TraderCaravan? caravan = TraderArrival.At(settlement.tile);
            float onSale = 0f;
            if (caravan != null)
            {
                foreach ((ThingDef def, int count) in caravan.Goods)
                {
                    if (def.IsNutritionGivingIngestible) onSale += def.ingestible!.nutrition * count;
                }
            }
            if (onSale > 0f)
            {
                levers.Add("Buy food: the " + caravan!.TraderKind.label + " at the gate has " + AboutDays(onSale / Math.Max(0.01f, HuntingInitiative.NutritionEatenPerDay(settlement, map)))
                    + " of food for sale, and leaves in " + Days(caravan.TicksUntilDeparture / (float)GenDate.TicksPerDay) + ".");
            }
            else
            {
                levers.Add("Buy food from the next caravan that comes, if the town has silver for it.");
            }
            levers.Add("The hunters already go out on their own once the stores fall under " + Days(HuntingTuning.DaysOfFoodWanted) + ".");
            return levers;
        }

        private static void AddEdict(List<string> levers, string defName, string what)
        {
            God.EdictDef? def = DefDatabase<God.EdictDef>.GetNamedSilentFail(defName);
            if (def == null) return;
            God.GodManager god = Find.God;
            Research.EraDef? era = Find.ResearchManager.CurrentEra;
            if (def.requiredEra != null && (era == null || era.order < def.requiredEra.order)) return;
            if (def.obsoleteEra != null && era != null && era.order >= def.obsoleteEra.order) return;

            string line = def.LabelCap + ": " + what;
            if (god.IsActive(def)) line += " (already in force)";
            else if (god.CooldownTicksLeft(def) > 0) line += " (not for another " + Days(god.CooldownTicksLeft(def) / (float)GenDate.TicksPerDay) + ")";
            else if (!god.IsIssued(def) && god.IssuedEdicts.Count >= god.EdictSlots) line += " (every edict slot is taken: rescind one first)";
            levers.Add(line + ".");
        }

        private static int Mouths(Settlement settlement)
        {
            int n = 0;
            IReadOnlyList<Pawns.Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) n++;
            }
            return n;
        }

        internal static string Int(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>"1 day", "12 days", "half a day".</summary>
        /// <summary>"about N days", or "less than a day" (never "about less than a day").</summary>
        internal static string AboutDays(float days) => days < 1f ? "less than a day" : "about " + Days(days);

        internal static string Days(float days)
        {
            if (float.IsInfinity(days) || days > 999f) return "more than a year";
            if (days < 0.75f) return "less than a day";
            int n = (int)Math.Round(days);
            return n == 1 ? "1 day" : Int(n) + " days";
        }
    }
}
