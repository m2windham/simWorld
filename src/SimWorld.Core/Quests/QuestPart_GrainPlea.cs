using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// A hungry neighbour (round 4 engagement review, Decisions): a people at peace with the town, whose harvest
    /// failed, asks for food. Giving takes about a week of the town's own eating out of its stores and carts it to
    /// them; refusing keeps the barns shut and costs goodwill. Every era has the question, from a tribe sharing a
    /// kill to a state sending relief grain, and the town answers it with something it actually needs.
    /// <para/>
    /// Real-life analogues: the grain Egypt and Sicily shipped to famine-struck Greek cities, the 1847 Choctaw gift
    /// to Ireland, the relief shipments of the Russian famine of 1921. Each cost the giver, and each was remembered.
    /// <para/>
    /// Not in RimWorld in this shape. The food goes from the town's ledger to the neighbour's, the way a food
    /// payment for ore goes (<see cref="MetalImport"/>), so it is never made or destroyed.
    /// </summary>
    public sealed class QuestPart_GrainPlea : QuestPart, IQuestOfferTermsPart
    {
        /// <summary>The chronicle line's prefix.</summary>
        public const string ChroniclePrefix = "Hungry neighbour: ";

        /// <summary>Goodwill when the town gives. More than a search party found alive (12): feeding a people
        /// through a bad year was the larger kindness. SimWorld's own figure; tests pin it above the search party's.</summary>
        public const int GoodwillGiven = 15;

        /// <summary>Goodwill lost when the town refuses or lets the plea lapse. SimWorld's own figure.</summary>
        public const int GoodwillRefused = -6;

        /// <summary>Days of the town's own eating it is asked for: about a week. SimWorld's own figure.</summary>
        public const float AskDays = 7f;

        /// <summary>How much food is asked, in nutrition, fixed when the plea is made so the offer can say it.</summary>
        public float nutrition;

        public string peopleLoadId = "";

        public string peopleName = "";

        /// <summary>Whether the food was given (for the view and tests).</summary>
        public bool given;

        /// <summary>Units given, by def name, once given. Not saved: the letter has said it.</summary>
        public List<(string defName, int count)> Sent { get; } = new List<(string, int)>();

        public Faction? People() =>
            string.IsNullOrEmpty(peopleLoadId)
                ? null
                : Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.loadID == peopleLoadId);

        public string PeopleLabel => string.IsNullOrEmpty(peopleName) ? "the neighbours" : peopleName;

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (town == null || given) return;
            Give(town);
        }

        private void Give(Settlement town)
        {
            int daysBefore = GrainPleaTerms.DaysOfFood(town);
            Settlement? theirs = TheirTown();
            float spare = MetalImport.SpareNutrition(town, town.InteriorMap);
            float owed = Math.Min(nutrition, Math.Max(0f, spare));
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(town))
            {
                if (owed <= 0f) break;
                float each = food.ingestible!.nutrition;
                int units = Math.Min(count, (int)Math.Ceiling(owed / each));
                if (units <= 0) continue;
                town.AddStore(food, -units);
                theirs?.AddStore(food, units);
                Sent.Add((food.defName, units));
                owed -= units * each;
            }
            given = true;

            Faction? people = People();
            Faction? player = Find.FactionManager.OfPlayer;
            int goodwill = 0;
            if (people != null && player != null)
            {
                int before = people.GoodwillWith(player);
                people.TryAffectGoodwillWith(player, GoodwillGiven, canSendMessage: false, canSendHostilityLetter: false,
                    reason: "fed them in a hungry year");
                goodwill = people.GoodwillWith(player) - before;
            }

            int daysAfter = GrainPleaTerms.DaysOfFood(town);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + RefugeeTerms.PlaceLabel(town) + " sent food to "
                + PeopleLabel + " in their hungry year.");
            string text = "Carts of food leave " + RefugeeTerms.PlaceLabel(town) + " for " + PeopleLabel + ".";
            if (daysBefore >= 0 && daysAfter >= 0)
            {
                text += " The stores fed the town for " + GrainPleaTerms.Days(daysBefore) + "; now "
                    + GrainPleaTerms.Days(daysAfter) + ".";
            }
            if (goodwill > 0) text += " Goodwill with " + PeopleLabel + " rises by " + goodwill.ToString(CultureInfo.InvariantCulture) + ".";
            Find.LetterStack.ReceiveLetter(new StandardLetter
            {
                def = LetterDefOf.NeutralEvent,
                label = "Food sent to " + PeopleLabel,
                text = text,
            });
        }

        public override void Notify_OfferDeclined()
        {
            if (given) return;
            Faction? people = People();
            Faction? player = Find.FactionManager.OfPlayer;
            if (people != null && player != null)
            {
                people.TryAffectGoodwillWith(player, GoodwillRefused, canSendMessage: false, canSendHostilityLetter: false,
                    reason: "kept their barns shut in our hungry year");
            }
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + RefugeeTerms.PlaceLabel(town) + " sent nothing to "
                + PeopleLabel + " in their hungry year.");
        }

        private Settlement? TheirTown()
        {
            Faction? people = People();
            World.World? world = Find.World;
            if (people == null || world == null) return null;
            return world.Settlements.FirstOrDefault(s => ReferenceEquals(s.faction, people));
        }

        // ---- the offer's words ----

        Faction? IQuestOfferTermsPart.OfferSender => People();

        string IQuestOfferTermsPart.OfferSenderText => peopleName;

        int IQuestOfferTermsPart.OfferSilverAsked => 0;

        string IQuestOfferTermsPart.OfferAsksText => GrainPleaTerms.AsksText(this);

        string IQuestOfferTermsPart.OfferRewardText =>
            "goodwill with " + PeopleLabel + " rises by " + GoodwillGiven.ToString(CultureInfo.InvariantCulture);

        string IQuestOfferTermsPart.OfferRiskText => GrainPleaTerms.RiskText(this);

        string IQuestOfferTermsPart.OfferIfRefusedText
        {
            get
            {
                string text = "goodwill with " + PeopleLabel + " falls by " + (-GoodwillRefused).ToString(CultureInfo.InvariantCulture)
                    + "; ignoring the plea counts as refusing";
                float days = quest?.root != null ? quest.root.declinedRefireDays : 0f;
                if (days > 0f) text += "; no plea like it comes for " + GenDate.ToStringTicksToPeriod((int)(days * GenDate.TicksPerDay));
                return text;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nutrition, "nutrition");
            Scribe_Values.Look(ref peopleLoadId, "peopleLoadId", "");
            Scribe_Values.Look(ref peopleName, "peopleName", "");
            Scribe_Values.Look(ref given, "given");
        }
    }

    /// <summary>Builds <see cref="QuestPart_GrainPlea"/>: who asks and how much, fixed when the plea is made.</summary>
    public sealed class QuestNode_GrainPlea : QuestNode
    {
        /// <summary>Whether a people at peace with the town could ask, and the town has the food to give without
        /// eating into what it keeps back. A town with nothing to spare is not asked: there is no choice to make.</summary>
        protected override bool TestRunInt(Slate slate)
        {
            if (QuestNode_SearchParty.Candidates().Count == 0) return false;
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (town == null) return false;
            float ask = GrainPleaTerms.Ask(town);
            return ask > 0f && MetalImport.SpareNutrition(town, town.InteriorMap) >= ask;
        }

        protected override void RunInt()
        {
            List<Faction> peoples = QuestNode_SearchParty.Candidates();
            Faction? people = peoples.Count > 0 ? peoples[Rand.Range(0, peoples.Count)] : null;
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            var part = new QuestPart_GrainPlea
            {
                inSignal = CurrentInSignal,
                nutrition = town != null ? GrainPleaTerms.Ask(town) : 0f,
                peopleLoadId = people?.loadID ?? "",
                peopleName = people?.name ?? "",
            };
            QuestGen.AddPart(part);
            string who = people?.name ?? "A neighbouring people";
            QuestGen.quest.description = "The harvest of " + who + " has failed, and " + who
                + " ask for food to carry them to the next one.";
        }
    }

    /// <summary>The words of a hungry neighbour's plea, read off the town's stores as they stand.</summary>
    public static class GrainPleaTerms
    {
        /// <summary>Nutrition asked of <paramref name="town"/>: <see cref="QuestPart_GrainPlea.AskDays"/> of its eating.</summary>
        public static float Ask(Settlement town) =>
            QuestPart_GrainPlea.AskDays * HuntingInitiative.NutritionEatenPerDay(town, town.InteriorMap);

        /// <summary>Whole days of food put by (<see cref="TownIntake.DaysPutBy"/>), -1 with no town or nobody to feed.</summary>
        public static int DaysOfFood(Settlement? town) => RefugeeTerms.DaysOfFood(town, 0);

        /// <summary>Whole days the food put by would last after giving <paramref name="nutrition"/>.</summary>
        public static int DaysAfterGiving(Settlement town, float nutrition)
        {
            float burn = HuntingInitiative.NutritionEatenPerDay(town, town.InteriorMap);
            if (burn <= 0f) return -1;
            float days = TownIntake.DaysPutBy(town) - nutrition / burn;
            if (float.IsInfinity(days) || float.IsNaN(days)) return -1;
            return Math.Max(0, (int)Math.Floor(days));
        }

        public static string AsksText(QuestPart_GrainPlea p)
        {
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            string text = "about " + Days((int)QuestPart_GrainPlea.AskDays) + " of your town's eating, from the stores";
            if (town == null) return text;
            int now = DaysOfFood(town);
            int after = DaysAfterGiving(town, p.nutrition);
            if (now >= 0 && after >= 0)
            {
                text += "; " + RefugeeTerms.PlaceLabel(town) + "'s stores feed its people for " + Days(now)
                    + " now, and would for " + Days(after) + " after";
            }
            return text;
        }

        public static string RiskText(QuestPart_GrainPlea p)
        {
            string text = "a bad harvest of your own before the stores fill again";
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (town == null) return text;
            int after = DaysAfterGiving(town, p.nutrition);
            if (after >= 0 && after < TownIntake.WelcomeDays)
            {
                text += "; " + RefugeeTerms.PlaceLabel(town) + " would have " + Days(after) + " of food put by, short of the "
                    + Days((int)TownIntake.WelcomeDays) + " a town wants in hand";
            }
            return text;
        }

        internal static string Days(int n) =>
            n == 1 ? "1 day" : n.ToString(CultureInfo.InvariantCulture) + " days";
    }
}
