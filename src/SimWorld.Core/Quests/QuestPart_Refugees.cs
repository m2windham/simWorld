using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Refugees at the gate (decisions change 2): a band of people driven from their homes asks to be taken in.
    /// Taking them in puts them on the roster through the same three calls a wanderer or a migrant joins by
    /// (<see cref="PawnGenerator"/>, <see cref="FamilyManager.FoundHousehold"/>, <see cref="Settlement.AddCitizen"/>),
    /// so they eat from the same stores, work, marry and die like anyone else: more hands next season, more
    /// mouths this one. Turning them away, or letting the offer lapse, does nothing but write one line in the
    /// chronicle; they go on down the road. That is the do-nothing outcome a player who never answers gets.
    /// <para/>
    /// Real-life analogue: the Huguenots who reached England and Prussia after 1685, the Palatines camped outside
    /// London in 1709, towns that took in famine refugees from Ireland in 1847. Each was a bet on hands against
    /// bread, and towns made it both ways.
    /// <para/>
    /// Not in RimWorld in this shape (its refugee quests are hospitality with a payout); the shape is the arc's: a
    /// town that grows by choosing whom to feed.
    /// </summary>
    public sealed class QuestPart_Refugees : QuestPart, IQuestOfferTermsPart
    {
        /// <summary>The chronicle line's prefix, so a reader can find every answer to such an offer.</summary>
        public const string ChroniclePrefix = "Refugees: ";

        /// <summary>The youngest and oldest a refugee is, in years. Wider than a migrant's
        /// (<see cref="MigrationTuning.MaxMigrantAgeYears"/>), because whole families flee, not only the young who
        /// choose to move. Unsourced as literals; the test pins that some may be past their working prime.</summary>
        public const float MinAgeYears = MigrationTuning.MinMigrantAgeYears;

        /// <summary>See <see cref="MinAgeYears"/>.</summary>
        public const float MaxAgeYears = 65f;

        /// <summary>How many people ask to be taken in.</summary>
        public int count;

        /// <summary>The seed every refugee is generated from, drawn when the offer is made so the offer and its
        /// answer are one deterministic event.</summary>
        public int seed;

        /// <summary>Whether they were taken in (for the view and tests; not read by the simulation).</summary>
        public bool takenIn;

        /// <summary>The refugees the answer produced. Not saved: the roster owns them.</summary>
        public List<Pawn> Arrived { get; } = new List<Pawn>();

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (town == null || count <= 0) return;
            TakeIn(town);
        }

        public override void Notify_OfferDeclined()
        {
            if (takenIn) return;
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + count.ToString(CultureInfo.InvariantCulture)
                + " turned away from " + RefugeeTerms.PlaceLabel(town) + ".");
        }

        private void TakeIn(Settlement town)
        {
            int now = Find.TickManager.TicksGame;
            int daysBefore = RefugeeTerms.DaysOfFood(town, 0);
            // Every age and every generator seed is drawn first, from the offer's own seed, so how many draws the
            // generator takes for one person (a name retried against those in use) cannot move the next one.
            var ages = new float[count];
            var seeds = new int[count];
            Rand.PushState(seed);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    ages[i] = Rand.Range(MinAgeYears, MaxAgeYears);
                    seeds[i] = Rand.Int;
                }
            }
            finally
            {
                Rand.PopState();
            }
            for (int i = 0; i < count; i++)
            {
                Rand.PushState(seeds[i]);
                try
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                        PawnKindDefOf.Tribesperson, fixedBiologicalAge: ages[i], faction: town.faction));
                    Find.FamilyManager.FoundHousehold(p, null, now);
                    town.AddCitizen(p);
                    Arrived.Add(p);
                }
                finally
                {
                    Rand.PopState();
                }
            }
            town.SyncCitizenSpawns();
            takenIn = true;
            int daysAfter = RefugeeTerms.DaysOfFood(town, 0);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + count.ToString(CultureInfo.InvariantCulture)
                + " taken in at " + RefugeeTerms.PlaceLabel(town) + ".");
            Find.LetterStack.ReceiveLetter(new StandardLetter
            {
                def = LetterDefOf.NeutralEvent,
                label = "Refugees taken in",
                text = RefugeeTerms.TakenInText(town, Arrived, daysBefore, daysAfter),
            });
        }

        // The offer's terms (IQuestOfferTermsPart), read off the town's stores as they stand (RefugeeTerms).
        Factions.Faction? IQuestOfferTermsPart.OfferSender => null;

        string IQuestOfferTermsPart.OfferSenderText => "";

        int IQuestOfferTermsPart.OfferSilverAsked => 0;

        string IQuestOfferTermsPart.OfferAsksText => RefugeeTerms.AsksText(this);

        string IQuestOfferTermsPart.OfferRewardText => RefugeeTerms.RewardText(this);

        string IQuestOfferTermsPart.OfferRiskText => RefugeeTerms.RiskText(this);

        string IQuestOfferTermsPart.OfferIfRefusedText => RefugeeTerms.IfRefusedText(this);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref seed, "seed");
            Scribe_Values.Look(ref takenIn, "takenIn");
        }
    }

    /// <summary>Builds <see cref="QuestPart_Refugees"/>: how many come is drawn when the offer is made, so the
    /// offer can say it.</summary>
    public sealed class QuestNode_Refugees : QuestNode
    {
        /// <summary>How many ask to be taken in. A family or two: enough to feel at the table, few enough that a
        /// town of a dozen can say yes.</summary>
        public IntRange countRange = new IntRange(2, 4);

        protected override void RunInt()
        {
            var part = new QuestPart_Refugees
            {
                inSignal = CurrentInSignal,
                count = Rand.RangeInclusive(countRange.min, countRange.max),
                seed = Rand.Int,
            };
            QuestGen.AddPart(part);
            QuestGen.quest.description = RefugeeCause.Describe();
        }
    }

    /// <summary>The words of a refugee offer and its answer, read off the quest and the town as they stand.</summary>
    public static class RefugeeTerms
    {
        /// <summary>The refugee part of <paramref name="quest"/>, or null for any other offer.</summary>
        public static QuestPart_Refugees? Of(Quest quest)
        {
            if (quest == null) return null;
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_Refugees r) return r;
            }
            return null;
        }

        /// <summary>Whole days the food the town has put by would feed its citizens and <paramref name="extra"/> more,
        /// counted as the Agrarian gate counts it: on the map and in the ledger, each at their own hunger rate
        /// (<see cref="Economy.TownIntake.DaysPutBy"/>). -1 when there is no town or nobody to feed.
        /// <para/>It used to read the ledger alone at a flat ration a head, so a town with its food in a granary on
        /// its map was told its stores fed it for 0 days, before and after, whatever the granary held (backlog 123).</summary>
        public static int DaysOfFood(Settlement? town, int extra)
        {
            if (town == null) return -1;
            if (town.Citizens.Count + Math.Max(0, extra) <= 0) return -1;
            float days = Economy.TownIntake.DaysPutBy(town, extra);
            if (float.IsInfinity(days) || float.IsNaN(days)) return -1;
            return (int)Math.Floor(days);
        }

        public static string PlaceLabel(Settlement? town) =>
            town == null || string.IsNullOrEmpty(town.name) ? "the town" : town.name;

        /// <summary>"Asks:" for a refugee offer.</summary>
        public static string AsksText(QuestPart_Refugees r)
        {
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            string text = "room and food for " + People(r.count) + ", for good";
            int now = DaysOfFood(town, 0);
            int then = DaysOfFood(town, r.count);
            // Bare stores are said as bare, not as "0 days now and 0 days with them" (round 4 review, handsoff-99 d11):
            // a town with nothing put by feeds newcomers from each day's gathering, as it feeds its own.
            if (now == 0 && then == 0)
            {
                text += "; " + PlaceLabel(town) + " has no food put by, so they would eat from each day's gathering";
            }
            else if (now >= 0 && then >= 0)
            {
                text += "; " + PlaceLabel(town) + "'s stores feed its people for " + Days(now)
                    + " now, and would feed everyone for " + Days(then) + " with them";
                if (now > then) text += ": they cost " + Days(now - then) + " of food put by";
            }
            return text;
        }

        /// <summary>"Reward:" for a refugee offer.</summary>
        public static string RewardText(QuestPart_Refugees r) =>
            People(r.count) + " who stay, work and raise families with yours; some may be old";

        /// <summary>"Risk:" for a refugee offer.</summary>
        public static string RiskText(QuestPart_Refugees r)
        {
            string text = "more mouths at every meal from the day they arrive, before their work pays for it";
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            int then = DaysOfFood(town, r.count);
            // Said plainly when it bites (backlog 123): a town short of the larder it wants in hand eats its harvests
            // as they come, and every mouth more puts off the surplus the next age asks for. Informed, never refused.
            if (then >= 0 && then < Economy.TownIntake.WelcomeDays)
            {
                text += "; with them " + PlaceLabel(town) + " would have " + Days(then) + " of food put by, short of the "
                    + Days((int)Economy.TownIntake.WelcomeDays) + " a town wants in hand: the hunger comes before the hands";
            }
            return text;
        }

        /// <summary>Days of food put by now and with them, for an offer the view lays out as numbers; both -1 with
        /// no town or nobody to feed.</summary>
        public static (int Now, int WithThem) FoodDays(QuestPart_Refugees r)
        {
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            return (DaysOfFood(town, 0), DaysOfFood(town, r.count));
        }

        /// <summary>"If you refuse:" for a refugee offer. Ignoring it is the same.</summary>
        public static string IfRefusedText(QuestPart_Refugees r)
        {
            string text = "they go on down the road and nothing else happens; ignoring the offer counts as refusing";
            float days = r.quest?.root != null ? r.quest.root.declinedRefireDays : 0f;
            if (days > 0f) text += "; no offer like it comes for " + GenDate.ToStringTicksToPeriod((int)(days * GenDate.TicksPerDay));
            return text;
        }

        /// <summary>The letter when they are taken in: who came, and what it does to the stores.</summary>
        public static string TakenInText(Settlement town, IReadOnlyList<Pawn> arrived, int daysBefore, int daysAfter)
        {
            var names = new List<string>();
            for (int i = 0; i < arrived.Count; i++)
            {
                Pawn p = arrived[i];
                names.Add(p.Label + " (" + ((int)p.ageTracker.AgeBiologicalYearsFloat).ToString(CultureInfo.InvariantCulture) + ")");
            }
            string text = People(arrived.Count) + " join " + PlaceLabel(town) + ": " + string.Join(", ", names) + ".";
            if (daysBefore >= 0 && daysAfter >= 0)
            {
                text += " The stores fed the town for " + Days(daysBefore) + "; with them, " + Days(daysAfter) + ".";
            }
            return text;
        }

        private static string People(int n) =>
            n == 1 ? "1 person" : n.ToString(CultureInfo.InvariantCulture) + " people";

        private static string Days(int n) =>
            n == 1 ? "1 day" : n.ToString(CultureInfo.InvariantCulture) + " days";
    }
}
