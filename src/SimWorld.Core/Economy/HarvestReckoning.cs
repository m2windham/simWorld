using System;
using System.Collections.Generic;
using System.Text;

using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Weather;
using SimWorld.World;

namespace SimWorld.Economy
{
    /// <summary>
    /// <b>The harvest reckoning.</b> On the last day of a town's growing season, once a year, it sets what the barns
    /// hold against what the winter will eat: the days until the first crop after the cold, plus a lean month. When
    /// the barns hold enough (or at least reach the next crop), one line of news goes into the chronicle. When they
    /// will run dry before the next crop, a letter asks what the town
    /// will do about it, offering only remedies the simulation already carries out (edicts the era allows and a slot
    /// is free for: lean rations, a hunt, or the harvest feast anyway), or leaving things as they are.
    ///
    /// <para/><b>Real-life analogue.</b> The manorial year closed at Michaelmas (29 September), after the harvest:
    /// the reeve's account set the grain in the barn against the household's needs until the next one, and the lord
    /// decided then whether to sell, to stint, or to feast. Harvest Home was held whether the year was good or not.
    ///
    /// <para/>Never refuses the unwise: the feast is on offer however short the barns are. Never pulls a lever by
    /// itself: unanswered, the letter lapses and nothing changes.
    /// </summary>
    public static class HarvestReckoning
    {
        /// <summary>A lean month past the first harvest after the winter: what a town wants in its barns when the
        /// fields stop (the same lean month <see cref="FarmingInitiative.DaysOfFoodWantedNow"/> keeps).</summary>
        public const float LeanMonthDays = FarmingTuning.LeanMonthDays;

        /// <summary>Days a reckoning letter waits for an answer before it lapses with nothing done.</summary>
        public const float AnswerDays = 3f;

        /// <summary>
        /// Whether the day starting at <paramref name="ticksAbs"/> is the town's reckoning day: the last day of a
        /// growing twelfth that the next twelfth does not grow in; or, where every twelfth grows, the last day of
        /// the year's ninth twelfth (the end of the reaping season).
        /// </summary>
        public static bool IsReckoningDay(MapClimate? climate, long ticksAbs)
        {
            int today = HarvestCalendar.TwelfthAt(ticksAbs);
            int tomorrow = HarvestCalendar.TwelfthAt(ticksAbs + GenDate.TicksPerDay);
            if (today == tomorrow) return false;
            bool anyGap = false;
            for (int t = 0; t < GenDate.TwelfthsPerYear && !anyGap; t++) anyGap = !HarvestCalendar.GrowsIn(climate, t);
            if (!anyGap) return today == 8;
            return HarvestCalendar.GrowsIn(climate, today) && !HarvestCalendar.GrowsIn(climate, tomorrow);
        }

        /// <summary>Runs the reckoning if today is the day and this year's has not been held. Returns whether it ran.</summary>
        public static bool RunDay(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            long now = Find.TickManager.TicksAbs;
            MapClimate? climate = MapClimate.TryResolve(map);
            if (!IsReckoningDay(climate, now)) return false;

            FoodWatch.Entry entry = FoodWatch.Current.For(settlement.tile);
            int year = (int)(now / ((long)GenDate.TicksPerDay * GenDate.DaysPerYear));
            if (entry.reckonedYear == year) return false;
            entry.reckonedYear = year;
            Reckon(settlement, map, climate);
            return true;
        }

        /// <summary>Nutrition standing ripe (harvestable now) in <paramref name="crop"/> on <paramref name="map"/>.</summary>
        public static float RipeInField(Map.Map map, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef? harvested = crop?.plant?.harvestedThingDef;
            if (crop?.plant == null || harvested?.ingestible == null) return 0f;
            float perPlant = crop.plant.harvestYield * harvested.ingestible.nutrition;
            float total = 0f;
            IReadOnlyList<Thing> standing = map.listerThings.ThingsOfDef(crop);
            for (int i = 0; i < standing.Count; i++)
            {
                if (standing[i] is Plant plant && plant.Spawned && plant.HarvestableNow) total += perPlant;
            }
            return total;
        }

        /// <summary>The reckoning itself, whatever the day. Returns the letter sent, or null when the barns hold
        /// enough (news only) or nothing is grown here.</summary>
        public static ChoiceLetter? Reckon(Settlement settlement, Map.Map map, MapClimate? climate)
        {
            ThingDef? crop = FarmingInitiative.CropFor(map);
            float burn = HuntingInitiative.NutritionEatenPerDay(settlement, map);
            if (crop == null || burn <= 0f) return null;

            // What stands ripe in the field is as good as in the barn: the reapers cut it in the next days.
            float stock = HuntingInitiative.NutritionAvailable(settlement, map) + RipeInField(map, crop);
            float daysOfFood = stock / burn;
            float winter = HarvestCalendar.DaysToHarvestAfterNextGap(climate, crop, HarvestCalendar.FieldFertility(map, crop),
                Find.TickManager.TicksAbs + GenDate.TicksPerDay);
            if (float.IsInfinity(winter)) return null;
            float need = winter + LeanMonthDays;
            string cropWord = HarvestCalendar.CropWord(crop);

            if (daysOfFood >= need)
            {
                Find.Storyteller?.RecordChronicle("Harvest home: the barns at " + settlement.name + " hold " + FoodForecast.Days(daysOfFood)
                    + " of food, and " + cropWord + " comes in again in " + FoodForecast.AboutDays(winter) + ".");
                return null;
            }
            // Enough to reach the next crop, but not the lean month over it: news, not a question. A town that
            // sows to its target sits about here most autumns, and asking every year would teach the player to
            // stop reading the letter that matters.
            if (daysOfFood >= winter)
            {
                Find.Storyteller?.RecordChronicle("Harvest home, a thin one: the barns at " + settlement.name + " hold " + FoodForecast.Days(daysOfFood)
                    + " of food, enough to reach " + cropWord + " in " + FoodForecast.AboutDays(winter) + " with little over.");
                return null;
            }

            var text = new StringBuilder();
            text.Append("The harvest is in at ").Append(settlement.name).Append(", and it is short. The barns hold ")
                .Append(FoodForecast.Days(daysOfFood)).Append(" of food. Nothing more will be cut until ").Append(cropWord)
                .Append(" comes in again, ").Append(FoodForecast.AboutDays(winter)).Append(" from now: the barns run dry ")
                .Append(FoodForecast.Days(winter - daysOfFood)).Append(" before it, unless the hunters, a caravan or lean rations make up the difference.");
            text.Append("\n\nA caravan that comes through the winter may sell food, if the town has silver for it.");

            var letter = new HarvestReckoningLetter
            {
                def = LetterDefOf.NegativeEvent,
                label = "Short harvest: " + settlement.name,
            };
            letter.AddEdictChoice("LeanRations", "Lean rations through the winter");
            letter.AddEdictChoice("HuntersMandate", "Send every hand hunting");
            letter.AddEdictChoice("HarvestFeast", "Hold the harvest feast anyway");
            bool anyLever = letter.choices.Count > 0;
            letter.AddLeave("Leave things as they are");
            text.Append(anyLever ? "\n\nWhat will the town do?" : "\n\nNo edict the town has can help now; it will have to manage.");
            letter.text = text.ToString();
            if (!anyLever)
            {
                Find.LetterStack?.ReceiveLetter(letter.label, letter.text, LetterDefOf.NegativeEvent);
                FoodWatch.Current.For(settlement.tile).shortReckoningTick = Find.TickManager.TicksGame;
                return null;
            }
            letter.SetTimeout((int)(AnswerDays * GenDate.TicksPerDay), null);
            Find.LetterStack?.ReceiveLetter(letter);
            FoodWatch.Current.For(settlement.tile).shortReckoningTick = Find.TickManager.TicksGame;
            return letter;
        }
    }

    /// <summary>
    /// The reckoning's question, whose answers are edicts. A <see cref="ChoiceLetter"/>'s actions are live delegates
    /// and are not saved, so this keeps the edict each choice issues by name and rebuilds the actions on load:
    /// a reckoning answered after a save does what it says.
    /// </summary>
    public sealed class HarvestReckoningLetter : ChoiceLetter
    {
        /// <summary>The edict each choice issues, by defName, "" for a choice that issues none; one per choice.</summary>
        private List<string> edicts = new List<string>();

        /// <summary>The edicts behind the choices, in order ("" for none).</summary>
        public IReadOnlyList<string> Edicts => edicts;

        /// <summary>Adds a choice that issues <paramref name="defName"/>, if that edict exists and could be issued now.</summary>
        public void AddEdictChoice(string defName, string label)
        {
            God.EdictDef? def = DefDatabase<God.EdictDef>.GetNamedSilentFail(defName);
            if (def == null || !Find.God.CanActivate(def)) return;
            choices.Add(new LetterChoice(label, ActionFor(defName)));
            edicts.Add(defName);
        }

        /// <summary>Adds the choice that does nothing.</summary>
        public void AddLeave(string label)
        {
            choices.Add(new LetterChoice(label));
            edicts.Add("");
        }

        private static Action? ActionFor(string defName)
        {
            if (string.IsNullOrEmpty(defName)) return null;
            return () =>
            {
                God.EdictDef? def = DefDatabase<God.EdictDef>.GetNamedSilentFail(defName);
                if (def == null) return;
                if (!Find.God.Activate(def))
                {
                    // Something took the slot (or the era moved on) while the letter waited: say so rather than
                    // let the answer read as carried out.
                    Find.Storyteller?.RecordChronicle(def.LabelCap + " could not be issued in answer to the harvest reckoning: no edict slot was free or its time had passed.");
                }
            };
        }

        public override void ExposeData()
        {
            base.ExposeData();
            List<string>? list = edicts;
            Scribe_Collections.Look(ref list, "reckoningEdicts", LookMode.Value);
            edicts = list ?? new List<string>();
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                for (int i = 0; i < choices.Count && i < edicts.Count; i++) choices[i].action = ActionFor(edicts[i]);
            }
        }
    }
}
