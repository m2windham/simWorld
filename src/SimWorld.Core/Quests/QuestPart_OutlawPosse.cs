using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>What a posse came back with.</summary>
    public enum PosseOutcome
    {
        /// <summary>Not yet back (or not yet sent).</summary>
        Pending,

        /// <summary>They found the band and broke it: the roads are clear for a while.</summary>
        Broke,

        /// <summary>They found the band and were beaten off.</summary>
        BeatenOff,

        /// <summary>They found no trace of the band.</summary>
        NotFound,

        /// <summary>Nobody was fit to go when the offer was accepted.</summary>
        NobodyWent,
    }

    /// <summary>
    /// A posse after the outlaws who robbed the town's carts (<see cref="Director.OutlawRoads"/>; round 4 engagement
    /// review, Decisions and Tension). Accepting sends the town's best fighters out for a few days, with food from the
    /// stores, suspended away from home as a search party is (<see cref="AwayFromHome"/>), so the town works and keeps
    /// watch short-handed. When they come back, a seeded roll says whether they found the band, and if they did,
    /// whether they broke it (<see cref="Director.PunitiveStrike.WinChance"/>, the square law the town's war parties
    /// already fight by). A broken band clears the roads for <see cref="ClearDays"/>; a posse that finds nothing, or
    /// is beaten off, leaves the band loose. Riders can come back hurt either way, more often from a fight lost.
    /// Refusing, or never answering, leaves the band on the roads.
    /// <para/>
    /// Real-life analogues: the English hue and cry and the county posse comitatus, the Bow Street horse patrols
    /// sent after highwaymen, the sheriff's posses of the American West. They took men from their work for days,
    /// often came home with nothing, and now and then lost a man.
    /// <para/>
    /// Not in RimWorld in this shape. The numbers are SimWorld's own (UNSOURCED); the tests pin behaviour.
    /// </summary>
    public sealed class QuestPart_OutlawPosse : QuestPart, IQuestOfferTermsPart
    {
        public const string ChroniclePrefix = "Posse: ";

        /// <summary>How long the hunt takes, there and back, in days.</summary>
        public const int Days = 3;

        /// <summary>A posse is twice the band, at least <see cref="MinRiders"/> and at most <see cref="MaxRiders"/>.</summary>
        public const int MinRiders = 4;

        /// <summary>See <see cref="MinRiders"/>.</summary>
        public const int MaxRiders = 10;

        /// <summary>The chance a posse of <see cref="MinRiders"/> finds the band; more riders cover more ground.</summary>
        public const float BaseFindChance = 0.5f;

        /// <summary>Added to <see cref="BaseFindChance"/> for each rider past <see cref="MinRiders"/>.</summary>
        public const float FindChancePerExtraRider = 0.05f;

        /// <summary>The most a posse can hope to find the band: outlaws knew the country.</summary>
        public const float MaxFindChance = 0.8f;

        /// <summary>The chance each rider comes back hurt from a fight won, or a hunt that found nothing.</summary>
        public const float WoundChance = 1f / 6f;

        /// <summary>The chance each rider comes back hurt from a fight lost.</summary>
        public const float WoundChanceBeaten = 0.5f;

        /// <summary>How long a broken band leaves the roads clear, in days.</summary>
        public const int ClearDays = 120;

        public static readonly FloatRange WoundDamage = new FloatRange(4f, 12f);

        /// <summary>The band's size when it robbed the carts, or stole into the town by night.</summary>
        public int band;

        /// <summary>Whether the band stole into the town by night (<see cref="Director.OutlawNightTheft"/>) rather than
        /// robbed the carts on the roads (<see cref="Director.OutlawRoads.Rob"/>). Only the wording reads it.</summary>
        public bool byNight;

        /// <summary>How many riders the town is asked to send.</summary>
        public int count;

        /// <summary>Drawn when the offer is made: every roll of the hunt comes from it.</summary>
        public int seed;

        public int homeTile = -1;
        public string homeName = "";
        public List<int> memberIds = new List<int>();
        public List<string> memberNames = new List<string>();
        public int departTick = -1;
        public int returnTick = -1;
        public PosseOutcome outcome = PosseOutcome.Pending;
        public List<string> woundedNames = new List<string>();

        /// <summary>The tick until which the roads are clear, once a posse has broken the band; -1 before.</summary>
        public int clearedUntilTick = -1;

        public bool Away => departTick >= 0 && outcome == PosseOutcome.Pending;

        /// <summary>The chance a posse of <paramref name="riders"/> finds the band at all.</summary>
        public static float FindChance(int riders) =>
            riders <= 0 ? 0f : Math.Min(MaxFindChance, BaseFindChance + FindChancePerExtraRider * Math.Max(0, riders - MinRiders));

        /// <summary>How many riders are asked for against a band of <paramref name="band"/>. A band grown past the dozen
        /// a fresh one is held to (<see cref="Director.OutlawBoldness"/>) is met by at least as many: nobody sends ten
        /// men after thirty.</summary>
        public static int RidersFor(int band) =>
            Math.Max(MinRiders, Math.Min(band > Director.OutlawBand.MaxBand ? band : MaxRiders, band * 2));

        /// <summary>The riders <paramref name="town"/> would send, best fighters first, as many as
        /// <paramref name="count"/>: of the town's able fighters, those fit to go on foot.</summary>
        public static List<Pawn> Riders(Settlement town, int count)
        {
            var riders = new List<Pawn>();
            foreach (Pawn p in Director.PunitiveStrike.AbleFighters(town))
            {
                if (riders.Count >= count) break;
                if (AwayFromHome.CanGo(town, p)) riders.Add(p);
            }
            return riders;
        }

        // ---- accepted: the posse rides out ----

        public override void Enable(Signal signal)
        {
            base.Enable(signal);
            Settlement? town = Town();
            int now = Find.TickManager.TicksGame;
            if (town == null)
            {
                quest.End(QuestEndOutcome.Invalid);
                return;
            }
            List<Pawn> party = Riders(town, count);
            homeTile = town.tile;
            homeName = town.name;
            if (party.Count == 0)
            {
                outcome = PosseOutcome.NobodyWent;
                Find.LetterStack.ReceiveLetter("Nobody to send", "Nobody in " + Place + " was fit to ride after the outlaws, so"
                    + " they are still loose" + (byNight ? "." : " on the roads."), LetterDefOf.NegativeEvent);
                quest.End(QuestEndOutcome.Fail);
                return;
            }
            for (int i = 0; i < party.Count; i++)
            {
                AwayFromHome.Leave(party[i]);
                memberIds.Add(party[i].thingIDNumber);
                memberNames.Add(party[i].Label);
            }
            AwayFromHome.TakeProvisions(town, party.Count * Director.PunitiveStrike.NutritionPerHeadPerDay * Days);
            departTick = now;
            returnTick = now + Days * GenDate.TicksPerDay;
            Find.Storyteller.RecordChronicle(ChroniclePrefix + AwayFromHome.Names(memberNames) + " rode out of " + Place
                + " after the outlaws.");
            Find.LetterStack.ReceiveLetter("A posse rides out",
                AwayFromHome.Names(memberNames) + " rode out of " + Place + " after the outlaws who " + WhatTheyDid() + ", with food"
                + " for the hunt. They should be back in about " + Days.ToString(CultureInfo.InvariantCulture)
                + " days, and neither work nor keep watch at home until then.", LetterDefOf.NeutralEvent);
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

            // Every roll the return can take, drawn first and in a fixed order.
            var rand = new RandomStream(MurmurHash.Combine(seed, departTick));
            bool found = rand.Chance(FindChance(memberIds.Count));
            bool won = rand.Chance(Director.PunitiveStrike.WinChance(memberIds.Count, band));
            var hurtRolls = new float[back.Count];
            var hurtSeeds = new int[back.Count];
            var hurtAmounts = new float[back.Count];
            for (int i = 0; i < back.Count; i++)
            {
                hurtRolls[i] = rand.Value;
                hurtSeeds[i] = rand.Int;
                hurtAmounts[i] = rand.Range(WoundDamage);
            }

            outcome = !found ? PosseOutcome.NotFound : won ? PosseOutcome.Broke : PosseOutcome.BeatenOff;
            float woundChance = outcome == PosseOutcome.BeatenOff ? WoundChanceBeaten : found ? WoundChance : WoundChance / 2f;
            for (int i = 0; i < back.Count; i++)
            {
                back[i].Suspended = false;
                if (hurtRolls[i] < woundChance
                    && AwayFromHome.Wound(back[i], DamageDefOf.Cut, hurtAmounts[i], new RandomStream(hurtSeeds[i])))
                {
                    woundedNames.Add(back[i].Label);
                }
            }
            if (outcome == PosseOutcome.Broke) clearedUntilTick = Find.TickManager.TicksGame + ClearDays * GenDate.TicksPerDay;
            Find.Storyteller.raidAftermath.Outlaws.Notify_PosseBack(outcome == PosseOutcome.Broke, outcome == PosseOutcome.BeatenOff);
            town?.SyncCitizenSpawns();

            Find.Storyteller.RecordChronicle(ChronicleLine());
            Find.LetterStack.ReceiveLetter(ReturnLabel(), ReturnText(back.Count),
                outcome == PosseOutcome.Broke ? LetterDefOf.PositiveEvent
                : outcome == PosseOutcome.BeatenOff ? LetterDefOf.NegativeEvent : LetterDefOf.NeutralEvent);
            quest.End(outcome == PosseOutcome.Broke ? QuestEndOutcome.Success : QuestEndOutcome.Fail);
        }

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

        // ---- refused, or left to lapse ----

        public override void Notify_OfferDeclined()
        {
            if (departTick >= 0) return;
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "nobody rode out of " + Place + " after the outlaws, and they stayed"
                + (byNight ? " loose." : " loose on the roads."));
        }

        // ---- the offer's words (IQuestOfferTermsPart) ----

        Factions.Faction? IQuestOfferTermsPart.OfferSender => null;

        string IQuestOfferTermsPart.OfferSenderText => "";

        int IQuestOfferTermsPart.OfferSilverAsked => 0;

        string IQuestOfferTermsPart.OfferAsksText
        {
            get
            {
                Settlement? town = Town();
                int fit = town != null ? Riders(town, count).Count : -1;
                string text = Num(count) + " of your best fighters for about " + Num(Days) + " days, named when they ride out,"
                    + " with food for the hunt from your stores; they neither work nor keep watch at home while they are gone";
                if (fit >= 0 && fit < count) text += "; only " + Num(fit) + " in " + Place + " are fit to go now, so only they would";
                return text;
            }
        }

        string IQuestOfferTermsPart.OfferRewardText =>
            "if they find the band of about " + Num(band) + " and break it, no outlaws trouble " + Place + " for about "
            + Num(ClearDays) + " days; a posse this size finds them about " + Tenths(FindChance(count)) + " times in 10";

        string IQuestOfferTermsPart.OfferRiskText =>
            "they may find nothing; if the band fights them off, about half come back hurt, and a bad wound can fester; "
            + Place + " is " + Num(count) + " hands short while they are away";

        string IQuestOfferTermsPart.OfferIfRefusedText
        {
            get
            {
                string text = "the band stays loose, " + (byNight ? "steals from " + Place + " again" : "robs the carts again")
                    + " when it comes back, and grows while nobody breaks it;"
                    + " ignoring the offer counts as refusing";
                float refire = quest?.root != null ? quest.root.declinedRefireDays : 0f;
                if (refire > 0f) text += "; no offer like it comes for " + GenDate.ToStringTicksToPeriod((int)(refire * GenDate.TicksPerDay));
                return text;
            }
        }

        // ---- narration ----

        private Settlement? Town()
        {
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (string.IsNullOrEmpty(homeName) || Find.World == null) return treasury;
            return Find.World.Settlements.FirstOrDefault(s => s.name == homeName && ReferenceEquals(s.faction, treasury?.faction))
                ?? treasury;
        }

        private string Place => string.IsNullOrEmpty(homeName) ? RefugeeTerms.PlaceLabel(Town()) : homeName;

        /// <summary>After "the outlaws who": what the band did to call the posse out.</summary>
        private string WhatTheyDid() => byNight ? "stole into " + Place + " by night" : "robbed the carts";

        /// <summary>The offer's description: what the band did, and that a posse can go after it.</summary>
        public static string Description(string place, bool byNight) =>
            (byNight
                ? "Outlaws stole into " + place + " by night and got away. They will be back while they are loose."
                : "Outlaws are robbing the carts on the roads around " + place + ".")
            + " The town can send a posse after them.";

        private string ReturnLabel() => outcome switch
        {
            PosseOutcome.Broke => "The posse broke the outlaws",
            PosseOutcome.BeatenOff => "The posse was beaten off",
            _ => "The posse found nothing",
        };

        private string ReturnText(int cameBack)
        {
            string what = outcome switch
            {
                PosseOutcome.Broke => "The posse ran the outlaws to ground and broke the band. The roads into " + Place
                    + " should be clear for about " + Num(ClearDays) + " days.",
                PosseOutcome.BeatenOff => "The posse found the outlaws' camp and was beaten off. The band is still loose, and"
                    + " the word of it will draw more to them.",
                _ => "The posse hunted the roads for " + Num(Days) + " days and found no trace of the outlaws. The band is still loose.",
            };
            string who = cameBack == memberIds.Count
                ? AwayFromHome.Names(memberNames) + " are back in " + Place + "."
                : Num(cameBack) + " of the " + Num(memberIds.Count) + " who rode out are back in " + Place + ".";
            string hurt = woundedNames.Count == 0 ? ""
                : " " + AwayFromHome.Names(woundedNames) + (woundedNames.Count == 1 ? " was" : " were") + " hurt.";
            return what + " " + who + hurt;
        }

        private string ChronicleLine()
        {
            string head = outcome switch
            {
                PosseOutcome.Broke => "broke the outlaws on the roads around " + Place,
                PosseOutcome.BeatenOff => "were beaten off by the outlaws",
                _ => "came back from hunting the outlaws empty-handed",
            };
            string text = ChroniclePrefix + AwayFromHome.Names(memberNames) + " " + head;
            if (woundedNames.Count > 0) text += "; " + Num(woundedNames.Count) + " hurt";
            return text + ".";
        }

        private static string Tenths(float chance) => Num((int)Math.Round(chance * 10f, MidpointRounding.AwayFromZero));

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        // ---- Scribe ----

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref band, "band");
            Scribe_Values.Look(ref byNight, "byNight", false);
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref seed, "seed");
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
            Scribe_Values.Look(ref outcome, "outcome", PosseOutcome.Pending);
            List<string>? wounded = woundedNames;
            Scribe_Collections.Look(ref wounded, "woundedNames", LookMode.Value);
            woundedNames = wounded ?? new List<string>();
            Scribe_Values.Look(ref clearedUntilTick, "clearedUntilTick", -1);
        }
    }

    /// <summary>Builds <see cref="QuestPart_OutlawPosse"/> from the robbery that called for it: the band's size and
    /// the robbed town come on the slate (<see cref="Director.OutlawRoads.BandKey"/>,
    /// <see cref="Director.OutlawRoads.TownKey"/>). Never drawn at random: only a robbery offers it.</summary>
    public sealed class QuestNode_OutlawPosse : QuestNode
    {
        /// <summary>The offer's name after a night theft; the def's name template tells of the roads, and the theft's own
        /// letter is already called "Thieves in the night".</summary>
        public const string NightName = "After the thieves";

        protected override bool TestRunInt(Slate slate)
        {
            int band = slate.Get(Director.OutlawRoads.BandKey, 0);
            if (band <= 0) return false;
            Settlement? town = TownOn(slate);
            return town != null && QuestPart_OutlawPosse.Riders(town, QuestPart_OutlawPosse.MinRiders).Count >= 2;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            int band = slate.Get(Director.OutlawRoads.BandKey, 0);
            bool byNight = slate.Get(Director.OutlawRoads.ByNightKey, false);
            Settlement? town = TownOn(slate);
            var part = new QuestPart_OutlawPosse
            {
                inSignal = CurrentInSignal,
                band = band,
                byNight = byNight,
                count = QuestPart_OutlawPosse.RidersFor(band),
                seed = Rand.Int,
                homeName = town?.name ?? "",
                homeTile = town?.tile ?? -1,
            };
            QuestGen.AddPart(part);
            QuestGen.quest.description = QuestPart_OutlawPosse.Description(town?.name ?? "the town", byNight);
            if (byNight) QuestGen.quest.name = NightName;
        }

        private static Settlement? TownOn(Slate slate)
        {
            string name = slate.Get(Director.OutlawRoads.TownKey, "") ?? "";
            Settlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            if (name.Length == 0 || Find.World == null) return treasury;
            return Find.World.Settlements.FirstOrDefault(s => s.name == name && ReferenceEquals(s.faction, treasury?.faction))
                ?? treasury;
        }
    }

    /// <summary>The posse quest, which <see cref="Director.OutlawRoads"/> offers outside the random quest draw.</summary>
    [DefOf]
    public static class OutlawPosseQuestDefOf
    {
        public static QuestScriptDef Quest_OutlawPosse = null!;
    }
}
