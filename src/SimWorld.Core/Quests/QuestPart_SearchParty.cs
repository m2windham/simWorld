using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>What a search party found.</summary>
    public enum SearchOutcome
    {
        /// <summary>Not yet back (or not yet sent).</summary>
        Pending,

        /// <summary>They found the caravan with people still alive.</summary>
        FoundAlive,

        /// <summary>They found the caravan too late: the dead, and what goods were left.</summary>
        FoundTooLate,

        /// <summary>They searched and found nothing.</summary>
        NotFound,

        /// <summary>Nobody was fit to go when the offer was accepted.</summary>
        NobodyWent,
    }

    /// <summary>
    /// A lost caravan, answered with a search party (backlog 85, decisions C2). The old lost-caravan offer asked
    /// nothing and paid 200 silver, which is not a decision. Here accepting sends real people: 2 to 4 of the town's
    /// able adults, picked by the sim when the player says yes, go out for a few days with food from the stores. They
    /// are suspended away from home (<see cref="AwayFromHome"/>, the war party's own state), so the town works and
    /// defends short-handed while they are gone. When they come back, a seeded roll says what they found: the
    /// caravan alive (silver from its grateful people, their goodwill, and sometimes a survivor who asks to stay),
    /// found too late (what goods could be salvaged, and smaller thanks for bringing the dead home), or nothing.
    /// Each searcher may come back hurt. Refusing, or never answering, costs a little goodwill with the caravan's
    /// people, and the chronicle says it was never found.
    /// <para/>
    /// Real-life analogue: frontier search parties and mountain rescue, and the four relief parties that went over
    /// the Sierra to the Donner Party in 1847. Speed mattered (the first relief brought out 21 of the 48 still
    /// alive), searchers were hurt or worse, and towns sent people when they could spare them. So the longer the
    /// offer waits for an answer, the fewer are found alive (<see cref="AliveChance"/>), and a bigger party covers
    /// more ground (<see cref="FindChance"/>).
    /// <para/>
    /// Not in RimWorld in this shape (its lost-caravan style quests are map sites with a fixed reward); the
    /// numbers below are this port's own, and the tests pin the behaviour, not the literals.
    /// </summary>
    public sealed class QuestPart_SearchParty : QuestPart, IQuestOfferTermsPart
    {
        /// <summary>The chronicle line's prefix.</summary>
        public const string ChroniclePrefix = "Search party: ";

        /// <summary>The chance each searcher comes back hurt: one in six. Falls, cold and exposure on days of rough
        /// travel.</summary>
        public const float WoundChance = 1f / 6f;

        /// <summary>The chance a party of two finds the caravan at all; each more searcher adds
        /// <see cref="FindChancePerExtraSearcher"/>, to at most <see cref="MaxFindChance"/>.</summary>
        public const float BaseFindChance = 0.55f;

        /// <summary>See <see cref="BaseFindChance"/>.</summary>
        public const float FindChancePerExtraSearcher = 0.12f;

        /// <summary>See <see cref="BaseFindChance"/>.</summary>
        public const float MaxFindChance = 0.85f;

        /// <summary>The chance a caravan found by a party sent the day it asked is found with people alive.</summary>
        public const float AliveChanceFresh = 0.7f;

        /// <summary>How much <see cref="AliveChanceFresh"/> falls for each day the offer waited for an answer.</summary>
        public const float AliveChanceLossPerDay = 0.15f;

        /// <summary>The least chance of finding anyone alive, however late.</summary>
        public const float MinAliveChance = 0.15f;

        /// <summary>The chance one survivor of a caravan found alive asks to stay with the town that saved them.</summary>
        public const float RecruitChance = 0.35f;

        /// <summary>The share of the reward a caravan found too late is worth: what the searchers could carry home.</summary>
        public const float SalvageShare = 0.4f;

        /// <summary>Goodwill with the caravan's people when it is found alive.</summary>
        public const int GoodwillFoundAlive = 12;

        /// <summary>Goodwill when the searchers bring the dead home.</summary>
        public const int GoodwillFoundTooLate = 6;

        /// <summary>Goodwill for searching and finding nothing: they tried.</summary>
        public const int GoodwillNotFound = 2;

        /// <summary>Goodwill lost when the town will not send anyone.</summary>
        public const int GoodwillRefused = -5;

        /// <summary>The wound a hurt searcher brings home, before it was dressed.</summary>
        public static readonly FloatRange WoundDamage = new FloatRange(3f, 8f);

        /// <summary>How many the town is asked to send.</summary>
        public int count;

        /// <summary>How long the search takes, there and back, in days.</summary>
        public int days;

        /// <summary>Drawn when the offer is made: every roll of the search comes from it.</summary>
        public int seed;

        /// <summary>What a caravan found alive pays in silver, already scaled by difficulty.</summary>
        public float rewardSilver;

        /// <summary>The caravan's people, by <see cref="Faction.loadID"/>, and their name when the offer was made.</summary>
        public string peopleLoadId = "";

        /// <summary>See <see cref="peopleLoadId"/>.</summary>
        public string peopleName = "";

        /// <summary>Where the party set out from.</summary>
        public int homeTile = -1;

        /// <summary>The name of the town the party set out from.</summary>
        public string homeName = "";

        /// <summary>The searchers, by thing id, and their names when they left.</summary>
        public List<int> memberIds = new List<int>();

        /// <summary>See <see cref="memberIds"/>.</summary>
        public List<string> memberNames = new List<string>();

        public int departTick = -1;
        public int returnTick = -1;
        public SearchOutcome outcome = SearchOutcome.Pending;
        public List<string> woundedNames = new List<string>();
        public string recruitName = "";

        /// <summary>True when a survivor asked to stay and went home instead, the town having too little put by to
        /// feed one more (only read by the return letter, written the same tick).</summary>
        public bool wentHome;
        public int silverPaid;
        public int goodwillGiven;

        /// <summary>The people was at war with us when the party came home (we turned on them while we searched for
        /// their caravan): nobody pays thanks to an enemy (round 4 militarist 101, day 64).</summary>
        public bool atWarOnReturn;

        /// <summary>The survivor who joined, for tests and the view. Not saved: the roster owns them.</summary>
        public Pawn? Recruit { get; private set; }

        /// <summary>Out and not yet home.</summary>
        public bool Away => departTick >= 0 && outcome == SearchOutcome.Pending;

        /// <summary>The chance a party of <paramref name="searchers"/> finds the caravan at all.</summary>
        public static float FindChance(int searchers) =>
            searchers <= 0 ? 0f : Math.Min(MaxFindChance, BaseFindChance + FindChancePerExtraSearcher * Math.Max(0, searchers - 2));

        /// <summary>The chance a caravan found is found alive, when the offer waited <paramref name="daysWaited"/>
        /// days for its answer.</summary>
        public static float AliveChance(float daysWaited) =>
            Math.Max(MinAliveChance, AliveChanceFresh - AliveChanceLossPerDay * Math.Max(0f, daysWaited));

        /// <summary>The caravan's people as they stand in this world, or null when they are gone.</summary>
        public Faction? People()
        {
            if (string.IsNullOrEmpty(peopleLoadId)) return null;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.loadID == peopleLoadId) return f.defeated ? null : f;
            }
            return null;
        }

        // ---- accepted: the party sets out ----

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            int now = Find.TickManager.TicksGame;
            if (town == null)
            {
                quest.End(QuestEndOutcome.Invalid);
                return;
            }

            var rand = new RandomStream(seed);
            List<Pawn> party = AwayFromHome.Draw(AwayFromHome.Able(town), count, rand);
            homeTile = town.tile;
            homeName = town.name;
            if (party.Count == 0)
            {
                outcome = SearchOutcome.NobodyWent;
                ApplyRefusal();
                Find.LetterStack.ReceiveLetter("Nobody to search", "Nobody in " + Place + " was fit to go looking for "
                    + PeopleLabel + "'s lost caravan, so it was not searched for. "
                    + GoodwillSentence(GoodwillRefused), LetterDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
                return;
            }

            for (int i = 0; i < party.Count; i++)
            {
                AwayFromHome.Leave(party[i]);
                memberIds.Add(party[i].thingIDNumber);
                memberNames.Add(party[i].Label);
            }
            AwayFromHome.TakeProvisions(town, party.Count * Director.PunitiveStrike.NutritionPerHeadPerDay * days);
            departTick = now;
            returnTick = now + days * GenDate.TicksPerDay;

            Find.Storyteller.RecordChronicle(ChroniclePrefix + AwayFromHome.Names(memberNames) + " set out from " + Place
                + " to look for " + PeopleLabel + "'s lost caravan.");
            Find.LetterStack.ReceiveLetter("Search party sets out",
                AwayFromHome.Names(memberNames) + " set out from " + Place + " to look for " + PeopleLabel
                + "'s lost caravan, with food for the trip. They should be back in about " + DaysText(days)
                + ", and do no work at home until then.", LetterDefOf.NeutralEvent);
        }

        public override void QuestPartTick()
        {
            if (!Away) return;
            if (Find.TickManager.TicksGame >= returnTick) ComeHome();
        }

        // ---- back home ----

        private void ComeHome()
        {
            Settlement? town = AwayFromHome.HomeOrRefuge(homeTile);
            List<Pawn> back = Members(town);

            // Every roll the return can take, drawn first and in a fixed order, so what is found does not move who
            // is hurt and the same search comes out the same on every machine.
            var rand = new RandomStream(MurmurHash.Combine(seed, departTick));
            float daysWaited = quest.acceptanceTick > quest.appearanceTick
                ? (quest.acceptanceTick - quest.appearanceTick) / (float)GenDate.TicksPerDay
                : 0f;
            bool found = rand.Chance(FindChance(memberIds.Count));
            bool survivors = rand.Chance(AliveChance(daysWaited));
            // The same single draw rand.Chance(RecruitChance) took, kept as a number so the town's stores can weigh it
            // below without moving anything drawn after it.
            float recruitRoll = rand.Value;
            float recruitAge = rand.Range(MigrationTuning.MinMigrantAgeYears, MigrationTuning.MaxMigrantAgeYears);
            int recruitSeed = rand.Int;
            var hurt = new bool[back.Count];
            var hurtSeeds = new int[back.Count];
            var hurtAmounts = new float[back.Count];
            for (int i = 0; i < back.Count; i++)
            {
                hurt[i] = rand.Chance(WoundChance);
                hurtSeeds[i] = rand.Int;
                hurtAmounts[i] = rand.Range(WoundDamage);
            }

            outcome = !found ? SearchOutcome.NotFound : survivors ? SearchOutcome.FoundAlive : SearchOutcome.FoundTooLate;

            for (int i = 0; i < back.Count; i++)
            {
                back[i].Suspended = false;
                if (hurt[i] && AwayFromHome.Wound(back[i], DamageDefOf.Blunt, hurtAmounts[i], new RandomStream(hurtSeeds[i])))
                {
                    woundedNames.Add(back[i].Label);
                }
            }

            float silver = outcome == SearchOutcome.FoundAlive ? rewardSilver
                : outcome == SearchOutcome.FoundTooLate ? rewardSilver * SalvageShare : 0f;
            int goodwill = outcome switch
            {
                SearchOutcome.FoundAlive => GoodwillFoundAlive,
                SearchOutcome.FoundTooLate => GoodwillFoundTooLate,
                _ => GoodwillNotFound,
            };
            // A people we went to war with while we searched for its caravan sends no silver: thanks are not paid to
            // an enemy. The goodwill of the rescue still counts, as a kindness remembered.
            Faction? owed = People();
            Faction? us = Find.FactionManager.OfPlayer;
            atWarOnReturn = owed != null && us != null && owed.HostileTo(us);
            if (atWarOnReturn) silver = 0f;
            Pay(town, silver, goodwill);

            // A survivor who asks to stay weighs the town's stores as a wanderer does (Economy.TownIntake, backlog
            // 123): with nothing put by in a farming town they mostly go home with their own people, who have bread
            // to give them. A foraging band, or a town with its larder in hand, keeps them as before.
            bool asks = outcome == SearchOutcome.FoundAlive && town != null && recruitRoll < RecruitChance;
            bool recruits = asks && recruitRoll < RecruitChance * TownIntake.WandererStayChance(town!);
            wentHome = asks && !recruits;

            if (recruits && town != null)
            {
                Rand.PushState(recruitSeed);
                try
                {
                    Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                        PawnKindDefOf.Tribesperson, fixedBiologicalAge: recruitAge, faction: town.faction));
                    Find.FamilyManager.FoundHousehold(p, null, Find.TickManager.TicksGame);
                    town.AddCitizen(p);
                    Recruit = p;
                    recruitName = p.Label;
                }
                finally
                {
                    Rand.PopState();
                }
            }
            town?.SyncCitizenSpawns();

            Find.Storyteller.RecordChronicle(ChronicleLine());
            Find.LetterStack.ReceiveLetter(ReturnLabel(), ReturnText(back.Count),
                outcome == SearchOutcome.NotFound ? LetterDefOf.NeutralEvent : LetterDefOf.PositiveEvent);
            quest.End(outcome == SearchOutcome.NotFound ? QuestEndOutcome.Fail : QuestEndOutcome.Success);
        }

        /// <summary>The searchers still among the living, wherever the roster now holds them.</summary>
        private List<Pawn> Members(Settlement? town)
        {
            var found = new List<Pawn>();
            var wanted = new HashSet<int>(memberIds);
            var places = new List<Settlement>();
            if (town != null) places.Add(town);
            if (Find.World != null) places.AddRange(Find.World.Settlements.Where(s => !ReferenceEquals(s, town)));
            foreach (Settlement s in places)
            {
                IReadOnlyList<Pawn> roster = s.Citizens;
                for (int i = 0; i < roster.Count; i++)
                {
                    Pawn p = roster[i];
                    if (p != null && !p.Dead && wanted.Remove(p.thingIDNumber)) found.Add(p);
                }
            }
            found.Sort((a, b) => memberIds.IndexOf(a.thingIDNumber).CompareTo(memberIds.IndexOf(b.thingIDNumber)));
            return found;
        }

        private void Pay(Settlement? town, float silver, int goodwill)
        {
            var given = new List<RewardRecord>();
            int coins = silver > 0f ? Math.Max(1, (int)Math.Round(silver, MidpointRounding.AwayFromZero)) : 0;
            if (coins > 0 && town != null && EconomyThingDefOf.Silver != null)
            {
                town.AddStore(EconomyThingDefOf.Silver, coins);
                silverPaid = coins;
                given.Add(new RewardRecord(QuestRewardSink.SilverKind, coins));
            }
            Faction? people = People();
            Faction? player = Find.FactionManager.OfPlayer;
            if (goodwill != 0 && people != null && player != null)
            {
                int before = people.GoodwillWith(player);
                people.TryAffectGoodwillWith(player, goodwill, canSendMessage: false, canSendHostilityLetter: false,
                    reason: "searched for their caravan");
                goodwillGiven = people.GoodwillWith(player) - before;
                given.Add(new RewardRecord(QuestRewardSink.GoodwillKind, goodwillGiven, people.def.defName));
            }
            if (given.Count > 0) quest.Notify_RewardsGiven(given);
        }

        // ---- refused, or left to lapse ----

        public override void Notify_OfferDeclined()
        {
            if (departTick >= 0) return;
            ApplyRefusal();
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "nobody from " + Place + " went to look for "
                + PeopleLabel + "'s lost caravan, and it was never found.");
        }

        private void ApplyRefusal()
        {
            Faction? people = People();
            Faction? player = Find.FactionManager.OfPlayer;
            if (people == null || player == null) return;
            people.TryAffectGoodwillWith(player, GoodwillRefused, canSendMessage: false, canSendHostilityLetter: false,
                reason: "would not search for their caravan");
        }

        // ---- the offer's words (IQuestOfferTermsPart) ----

        Faction? IQuestOfferTermsPart.OfferSender => People();

        string IQuestOfferTermsPart.OfferSenderText => peopleName;

        int IQuestOfferTermsPart.OfferSilverAsked => 0;

        string IQuestOfferTermsPart.OfferAsksText
        {
            get
            {
                Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
                int able = town != null ? AwayFromHome.Able(town).Count : -1;
                string text = HeadCount(count) + " of your able adults for about " + DaysText(days)
                    + ", picked when you accept and named when they set out, with food for the trip from your stores;"
                    + " they do no work at home while they are gone";
                if (able >= 0)
                {
                    text += able < count
                        ? "; only " + Num(able) + " in " + Place + " are fit to go now, so only they would"
                        : " (" + Num(able) + " in " + Place + " are fit to go)";
                }
                return text;
            }
        }

        string IQuestOfferTermsPart.OfferRewardText =>
            "if they find the caravan alive, " + Num(RoundedSilver(rewardSilver)) + " silver and " + Num(GoodwillFoundAlive)
            + " goodwill with " + PeopleLabel + ", and sometimes a survivor who asks to stay; found too late, about "
            + Num(RoundedSilver(rewardSilver * SalvageShare)) + " silver of salvage; they may find nothing. All of it when they"
            + " come back, about " + DaysText(days) + " after you accept. Each day the offer waits, fewer are found alive";

        string IQuestOfferTermsPart.OfferRiskText =>
            "each searcher has about a 1 in " + Num((int)Math.Round(1f / WoundChance)) + " chance of coming back hurt, and a bad"
            + " wound can fester; " + Place + " works and defends " + HeadCount(count) + (count == 1 ? " hand" : " hands") + " short while they are away";

        string IQuestOfferTermsPart.OfferIfRefusedText
        {
            get
            {
                string text = "goodwill with " + PeopleLabel + " falls by " + Num(-GoodwillRefused)
                    + " and the caravan is never found; ignoring the offer counts as refusing";
                float refire = quest?.root != null ? quest.root.declinedRefireDays : 0f;
                if (refire > 0f) text += "; no offer like it comes for " + GenDate.ToStringTicksToPeriod((int)(refire * GenDate.TicksPerDay));
                return text;
            }
        }

        // ---- narration ----

        private string Place => string.IsNullOrEmpty(homeName)
            ? RefugeeTerms.PlaceLabel(QuestCivilization.TreasuryOf(QuestCivilization.Current))
            : homeName;

        private string PeopleLabel => string.IsNullOrEmpty(peopleName) ? "a neighbouring people" : peopleName;

        private string ReturnLabel() => outcome switch
        {
            SearchOutcome.FoundAlive => "Caravan found alive",
            SearchOutcome.FoundTooLate => "Caravan found too late",
            _ => "Search party back empty-handed",
        };

        private string ReturnText(int cameBack)
        {
            string found = outcome switch
            {
                SearchOutcome.FoundAlive => "The search party found " + PeopleLabel + "'s lost caravan with people still alive and"
                    + " brought them through.",
                SearchOutcome.FoundTooLate => "The search party found " + PeopleLabel + "'s lost caravan too late: they brought"
                    + " home the dead and what goods they could carry.",
                _ => "The search party looked for " + PeopleLabel + "'s lost caravan for " + DaysText(days) + " and found no trace of it.",
            };
            string who = cameBack == memberIds.Count
                ? AwayFromHome.Names(memberNames) + " are back in " + Place + "."
                : Num(cameBack) + " of the " + Num(memberIds.Count) + " who went are back in " + Place + ".";
            string hurt = woundedNames.Count == 0 ? ""
                : " " + AwayFromHome.Names(woundedNames) + (woundedNames.Count == 1 ? " was" : " were") + " hurt on the way.";
            var gains = new List<string>();
            if (silverPaid > 0) gains.Add(Num(silverPaid) + " silver");
            if (goodwillGiven > 0) gains.Add(Num(goodwillGiven) + " goodwill with " + PeopleLabel);
            string paid = gains.Count == 0 ? "" : " " + PeopleLabel + " gave " + string.Join(" and ", gains) + " in thanks.";
            if (atWarOnReturn && outcome != SearchOutcome.NotFound)
            {
                paid = " " + PeopleLabel + " is at war with " + Place + " now, and sent no thanks"
                    + (goodwillGiven > 0 ? ", though the rescue softened them by " + Num(goodwillGiven) + " goodwill." : ".");
            }
            string joined = recruitName.Length > 0 ? " " + recruitName + ", one of the survivors, asked to stay and has joined " + Place + "."
                : wentHome ? " One of the survivors had thought to stay, but with so little food put by in " + Place
                    + " went home with " + PeopleLabel + " instead." : "";
            return found + " " + who + hurt + paid + joined;
        }

        private string ChronicleLine()
        {
            string head = outcome switch
            {
                SearchOutcome.FoundAlive => "found " + PeopleLabel + "'s lost caravan alive",
                SearchOutcome.FoundTooLate => "found " + PeopleLabel + "'s lost caravan too late",
                _ => "came back from searching for " + PeopleLabel + "'s lost caravan empty-handed",
            };
            string text = ChroniclePrefix + AwayFromHome.Names(memberNames) + " " + head;
            if (woundedNames.Count > 0) text += "; " + Num(woundedNames.Count) + " hurt";
            if (recruitName.Length > 0) text += "; " + recruitName + " joined " + Place;
            return text + ".";
        }

        private string GoodwillSentence(int change) =>
            People() == null ? "" : "Goodwill with " + PeopleLabel + " falls by " + Num(-change) + ".";

        private static int RoundedSilver(float silver) => silver <= 0f ? 0 : Math.Max(1, (int)Math.Round(silver, MidpointRounding.AwayFromZero));

        private static string HeadCount(int n) => n == 1 ? "1" : Num(n);

        private static string DaysText(int n) => n == 1 ? "1 day" : Num(n) + " days";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        // ---- Scribe ----

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref days, "days");
            Scribe_Values.Look(ref seed, "seed");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver");
            Scribe_Values.Look(ref peopleLoadId, "peopleLoadId", "");
            Scribe_Values.Look(ref peopleName, "peopleName", "");
            Scribe_Values.Look(ref homeTile, "homeTile", -1);
            Scribe_Values.Look(ref homeName, "homeName", "");
            List<int>? ids = memberIds;
            Scribe_Collections.Look(ref ids, "memberIds", LookMode.Value);
            memberIds = ids ?? new List<int>();
            List<string>? names = memberNames;
            Scribe_Collections.Look(ref names, "memberNames", LookMode.Value);
            memberNames = names ?? new List<string>();
            Scribe_Values.Look(ref departTick, "departTick", -1);
            Scribe_Values.Look(ref returnTick, "returnTick", -1);
            Scribe_Values.Look(ref outcome, "outcome", SearchOutcome.Pending);
            List<string>? wounded = woundedNames;
            Scribe_Collections.Look(ref wounded, "woundedNames", LookMode.Value);
            woundedNames = wounded ?? new List<string>();
            Scribe_Values.Look(ref recruitName, "recruitName", "");
            Scribe_Values.Look(ref wentHome, "wentHome");
            Scribe_Values.Look(ref silverPaid, "silverPaid");
            Scribe_Values.Look(ref goodwillGiven, "goodwillGiven");
            Scribe_Values.Look(ref atWarOnReturn, "atWarOnReturn");
        }
    }

    /// <summary>
    /// Builds <see cref="QuestPart_SearchParty"/>: whose caravan is lost, how many are asked for, for how long, and
    /// what finding it would pay, all drawn when the offer is made so the offer can say them.
    /// </summary>
    public sealed class QuestNode_SearchParty : QuestNode
    {
        /// <summary>How many the town is asked to send.</summary>
        public IntRange countRange = new IntRange(2, 4);

        /// <summary>How long the search takes, there and back, in days.</summary>
        public IntRange daysRange = new IntRange(3, 6);

        /// <summary>What a caravan found alive pays, in silver, before difficulty.</summary>
        public FloatRange silverRange = new FloatRange(150f, 300f);

        /// <summary>Whether there is a people to have lost a caravan, and anyone to send.</summary>
        protected override bool TestRunInt(Slate slate)
        {
            if (Candidates().Count == 0) return false;
            Settlement? town = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            return town != null && AwayFromHome.Able(town).Count >= countRange.min;
        }

        protected override void RunInt()
        {
            List<Faction> peoples = Candidates();
            Faction? people = peoples.Count > 0 ? peoples[Rand.Range(0, peoples.Count)] : null;
            var part = new QuestPart_SearchParty()
            {
                inSignal = CurrentInSignal,
                count = Rand.RangeInclusive(countRange.min, countRange.max),
                days = Rand.RangeInclusive(daysRange.min, daysRange.max),
                rewardSilver = Rand.Range(silverRange.min, silverRange.max) * Director.DifficultyUtility.QuestRewardValueFactor,
                seed = Rand.Int,
                peopleLoadId = people?.loadID ?? "",
                peopleName = people?.name ?? "",
            };
            QuestGen.AddPart(part);
            string who = people?.name ?? "A neighbouring people";
            QuestGen.quest.description = "A caravan of " + who + " is days overdue on the road, and " + who
                + " ask you to send people to look for it.";
        }

        /// <summary>The peoples that could have lost a caravan on our roads: real, not ours, not hostile, holding a
        /// settlement somewhere, in load-id order.</summary>
        public static List<Faction> Candidates()
        {
            var list = new List<Faction>();
            Faction? player = Find.FactionManager.OfPlayer;
            if (player == null) return list;
            World.World? world = Find.World;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (ReferenceEquals(f, player) || f.defeated || f.def.hidden || f.def.isPlayer) continue;
                if (f.HostileTo(player) || f.IsPermanentEnemy) continue;
                if (world != null && !world.Settlements.Any(s => ReferenceEquals(s.faction, f) && s.TotalPopulation > 0)) continue;
                list.Add(f);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.loadID, b.loadID));
            return list;
        }
    }
}
