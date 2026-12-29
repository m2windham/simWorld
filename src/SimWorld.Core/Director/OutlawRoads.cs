using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// Outlaws keep to the roads when the town is too strong to rob at home (round 4 engagement review: Boredom,
    /// Tension, Decisions).
    ///
    /// <para/><b>What was wrong.</b> Outlaws (<see cref="OutlawBand"/>) are a robber band sized off the town's
    /// wealth, and nothing asked whether they could win. Late in a run a town of eighty with forty-five fighters was
    /// raided every few weeks by four or five outlaws, seen coming, every one of them killed, nobody of ours hurt.
    /// The blind reviewers named it the dullest stretch of four of the eleven runs: "240 days of near-identical 4-5
    /// raider outlaw raids against 45 fighters", "repeated bands of 3 that do nothing".
    ///
    /// <para/><b>The real-world shape.</b> Highwaymen did not storm walled towns. They robbed what moved between
    /// places: carters, drovers, market-goers and travellers on the roads outside, where the town's numbers did not
    /// reach (Dick Turpin's Essex gang, the brigands of the Papal States, the road agents of the American West). A
    /// town answered with a posse or the hue and cry: able men sent out to hunt them down, which took them from their
    /// work for days, often found nothing, and sometimes cost a man. So when the town's able fighters outnumber the
    /// band <see cref="OutnumberedBy"/> to one or more, the band does not come at the town. It robs the carts on the
    /// road instead (<see cref="Rob"/>): food, and silver if there is any, a load each robber can carry
    /// (<see cref="DaysOfFoodPerRobber"/>, <see cref="SilverPerRobber"/>), held to what the town actually has. The
    /// town is told, and is offered the choice of sending a posse after them (<see cref="QuestPart_OutlawPosse"/>).
    /// A posse that breaks the band clears the roads for a while (<see cref="Cleared"/>), and no outlaws come then.
    ///
    /// <para/>A town that cannot outnumber the band two to one, as a grown band or a town short of fighters, is raided as
    /// before; a small town is stolen from by night instead (<see cref="OutlawNightTheft"/>). SimWorld's own rule, not
    /// RimWorld's; the numbers are judgement (UNSOURCED), pinned by tests on behaviour.
    /// </summary>
    public static class OutlawRoads
    {
        /// <summary>
        /// The band keeps to the roads when the town's able fighters are at least this many times its number: a band
        /// outnumbered two to one does not storm the town.
        ///
        /// <para/>Why two. A fresh band is about a fifth of the town (<see cref="OutlawBand.ShareOfTown"/>) and the
        /// town's able fighters are a little over half of it, so the fighters run about three to one against a fresh
        /// band at any size up to <see cref="OutlawBand.MaxBand"/>. At the old four to one nearly every town of fifteen
        /// to sixty was stormed by its band of three to twelve, and a town of twenty met four outlaws walking in against
        /// a dozen fighters. Robber bands did not do that: the gangs that tried it against a roused town, the James-Younger
        /// gang at Northfield (eight men, 1876) and the Daltons at Coffeyville (five, 1892), were shot to pieces in the
        /// street. The soldier's rule of thumb wants three attackers to every defender, not a third of one. Under the
        /// square law the town's war parties fight by (<see cref="PunitiveStrike.WinChance"/>, with
        /// <see cref="PunitiveStrike.HomeGroundAdvantage"/>), a band outnumbered two to one wins about one time in seven.
        /// So a fresh band robs the roads, or steals by night from a small town (<see cref="OutlawNightTheft"/>), and
        /// what comes at the town is a band that has grown while it was left loose (<see cref="OutlawBoldness"/>), or
        /// a town caught short of fighters: the sick, the old, the posse away. The figure is judgement (UNSOURCED),
        /// pinned by tests on behaviour.
        /// </summary>
        public const float OutnumberedBy = 2f;

        /// <summary>Days of one person's eating each robber carries off from the carts.</summary>
        public const float DaysOfFoodPerRobber = 6f;

        /// <summary>Silver each robber takes from the market-goers, when the town has any.</summary>
        public const int SilverPerRobber = 12;

        /// <summary>The chronicle line's prefix.</summary>
        public const string ChroniclePrefix = "Outlaws on the road: ";

        /// <summary>The slate key the posse quest reads the band's size from.</summary>
        public const string BandKey = "outlawBand";

        /// <summary>The slate key the posse quest reads the robbed town's name from.</summary>
        public const string TownKey = "outlawTown";

        /// <summary>The slate key that says the band stole into the town by night (<see cref="OutlawNightTheft"/>)
        /// rather than robbed the carts on the roads, so the posse's offer tells what actually happened.</summary>
        public const string ByNightKey = "outlawByNight";

        /// <summary>Whether a band of <paramref name="band"/> keeps to the roads rather than come at
        /// <paramref name="town"/>: its able fighters outnumber the band <see cref="OutnumberedBy"/> to one.</summary>
        public static bool KeepToTheRoads(CoreSettlement town, int band)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (band <= 0) return true;
            // The watch on the roads (RoadWatch) is out where the band would meet it: it counts with the fighters at home.
            int watch = Find.Storyteller?.raidAftermath.Watch.WatchmenFor(town) ?? 0;
            return PunitiveStrike.AbleFighters(town).Count + watch >= OutnumberedBy * band;
        }

        /// <summary>The tick until which a posse has cleared the roads; -1 when none has.</summary>
        public static int ClearedUntil()
        {
            // Paid to stay away, or broken by a pardon (OutlawDealings): the roads are as clear as a posse leaves them.
            int until = Find.Storyteller.raidAftermath.Outlaws.QuietUntilTick;
            IReadOnlyList<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                IReadOnlyList<QuestPart> parts = quests[i].PartsListForReading;
                for (int j = 0; j < parts.Count; j++)
                {
                    if (parts[j] is QuestPart_OutlawPosse posse && posse.clearedUntilTick > until) until = posse.clearedUntilTick;
                }
            }
            return until;
        }

        /// <summary>Whether a posse has broken the outlaws and the roads are still clear at <paramref name="now"/>.</summary>
        public static bool Cleared(int now) => now < ClearedUntil();

        /// <summary>Whether a posse is out, or its offer is waiting on the town's answer.</summary>
        public static bool PosseOpen()
        {
            IReadOnlyList<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                QuestState state = quests[i].State;
                if (state != QuestState.NotYetAccepted && state != QuestState.Ongoing) continue;
                IReadOnlyList<QuestPart> parts = quests[i].PartsListForReading;
                for (int j = 0; j < parts.Count; j++)
                {
                    if (parts[j] is QuestPart_OutlawPosse) return true;
                }
            }
            return false;
        }

        /// <summary>What a band of <paramref name="band"/> robbed from <paramref name="town"/>'s carts.</summary>
        public readonly struct Robbery
        {
            public Robbery(int band, float nutrition, int silver)
            {
                Band = band;
                Nutrition = nutrition;
                Silver = silver;
            }

            /// <summary>How many outlaws robbed the carts.</summary>
            public int Band { get; }

            /// <summary>Food taken, in nutrition.</summary>
            public float Nutrition { get; }

            /// <summary>Silver taken.</summary>
            public int Silver { get; }

            /// <summary>Food taken, in days of one person's eating.</summary>
            public float PersonDays => Nutrition / PunitiveStrike.NutritionPerHeadPerDay;
        }

        /// <summary>
        /// A band of <paramref name="band"/> robs <paramref name="town"/>'s carts and travellers: takes what it can
        /// carry from the stores (food first, by def name, then silver), tells the town, and offers a posse unless one
        /// is already out or waiting. Costs no random draw.
        /// </summary>
        public static Robbery Rob(CoreSettlement town, int band)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            float wanted = band * DaysOfFoodPerRobber * PunitiveStrike.NutritionPerHeadPerDay;
            float took = 0f;
            foreach ((ThingDef food, int count) in MetalImport.FoodsByDefName(town))
            {
                if (took >= wanted) break;
                float each = food.ingestible!.nutrition;
                if (each <= 0f) continue;
                int units = Math.Min(count, (int)Math.Ceiling((wanted - took) / each));
                if (units <= 0) continue;
                town.AddStore(food, -units);
                took += units * each;
            }
            int silver = 0;
            ThingDef? silverDef = EconomyThingDefOf.Silver;
            if (silverDef != null)
            {
                silver = Math.Min(town.StoreCountOf(silverDef), band * SilverPerRobber);
                if (silver > 0) town.AddStore(silverDef, -silver);
            }
            var robbery = new Robbery(band, took, silver);

            int fighters = PunitiveStrike.AbleFighters(town).Count;
            string place = RefugeeTerms.PlaceLabel(town);
            // Read before this robbery is counted: the band it is measured against is the one that first robbed.
            OutlawBoldness boldness = Find.Storyteller.raidAftermath.Outlaws;
            string grown = boldness.GrownSentence(band);
            boldness.Notify_Robbed(band, town.tile);
            Find.Storyteller.RecordChronicle(ChroniclePrefix + "a band of " + Num(band) + " robbed the carts coming into "
                + place + (Lost(robbery).Length > 0 ? " and made off with " + Lost(robbery) : "") + ".");
            string text = "A band of about " + Num(band) + " outlaws would not face " + place + "'s " + Num(fighters)
                + " fighters, and kept to the roads instead. They robbed the carts and travellers coming in"
                + (Lost(robbery).Length > 0 ? " and made off with " + Lost(robbery) + TownShare(robbery, town.TotalPopulation) : ", but found little worth taking")
                + "." + grown + " They will be back while they are loose, and more of them."
                + " You can send a posse after them, post a watch on the roads, pay them to stay away, or offer them a pardon.";
            Find.LetterStack.ReceiveLetter("Outlaws on the road", text, LetterDefOf.NegativeEvent);

            OfferPosse(town, band);
            return robbery;
        }

        /// <summary>What a robbery took, in words: "about 30 days of food and 40 silver"; "" when nothing.</summary>
        public static string Lost(Robbery robbery)
        {
            var parts = new List<string>();
            int days = (int)Math.Round(robbery.PersonDays, MidpointRounding.AwayFromZero);
            if (days > 0) parts.Add("about " + Num(days) + (days == 1 ? " day" : " days") + " of one person's food");
            if (robbery.Silver > 0) parts.Add(Num(robbery.Silver) + " silver");
            return string.Join(" and ", parts);
        }

        /// <summary>
        /// What the food taken means to the whole town: ", less than a day's eating for the town" or ", about 2 days'
        /// eating for the town"; "" when no food was taken or the town has nobody. Round 5 blind review: "about 60 days
        /// of one person's food" read as a crippling loss that then had no visible effect, when it was a day of eating
        /// for a town of sixty. A carter's loss told against the larder, as a town would have counted it.
        /// </summary>
        public static string TownShare(Robbery robbery, int people)
        {
            if (people <= 0 || robbery.PersonDays < 0.5f) return "";
            float townDays = robbery.PersonDays / people;
            if (townDays < 1f) return ", less than a day's eating for the town";
            int days = (int)Math.Round(townDays, MidpointRounding.AwayFromZero);
            return ", about " + Num(days) + (days == 1 ? " day's" : " days'") + " eating for the town";
        }

        /// <summary>Offers the posse after a robbery, unless one is already out or waiting, or the offer's own spacing
        /// holds it back. A night theft offers it the same way (<see cref="OutlawNightTheft"/>), with
        /// <paramref name="byNight"/> set so the offer says the band stole into the town rather than robbed the carts.</summary>
        internal static void OfferPosse(CoreSettlement town, int band, bool byNight = false)
        {
            QuestScriptDef? def = OutlawPosseQuestDefOf.Quest_OutlawPosse;
            if (def == null || PosseOpen()) return;
            int now = Find.TickManager.TicksGame;
            if (!Find.QuestManager.CanFire(def, now)) return;
            var slate = new Slate();
            slate.Set(BandKey, band);
            slate.Set(TownKey, town.name);
            slate.Set(ByNightKey, byNight);
            if (!def.CanRun(slate)) return;
            Quest quest = QuestGen.Generate(def, slate);
            Find.QuestManager.Add(quest);
            Find.QuestManager.Notify_QuestScriptFired(def, now);
            Find.Storyteller.RecordChronicle("Quest offered: " + quest.name);
            IncidentWorker_GiveQuest.Offer(quest);
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
