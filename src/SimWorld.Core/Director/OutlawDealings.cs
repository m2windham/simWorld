using System;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.Director
{
    /// <summary>
    /// Dealing with outlaws without fighting them (Doug, Dec 27: "Outlaws should become harder, but there should be
    /// methods of dealing without outright violence").
    ///
    /// <para/><b>What was missing.</b> A loose band (<see cref="OutlawRoads"/>) could only be hunted by a posse
    /// (<see cref="QuestPart_OutlawPosse"/>) or let be, and now that a band left be grows (<see cref="OutlawBoldness"/>)
    /// letting it be is not free. Real towns had two other answers, and both are here.
    ///
    /// <para/><b>Pay them off</b> (<see cref="Pay"/>). Towns and kingdoms bought off raiders and brigands again and
    /// again: Danegeld, the "black rent" border towns paid reivers, the protection money Calabrian villages paid the
    /// brigand bands. It worked for a while, and it taught the band that the town pays. So the toll is silver out of
    /// the town's stores, a share for every outlaw (<see cref="TollSilverPerOutlaw"/>), paid in food where the silver runs
    /// out (<see cref="OutlawTollInKind"/>), and buys a stretch of quiet
    /// (<see cref="QuietDays"/>). The catch: each toll paid raises the next one (<see cref="TollRisePerPayment"/>), and
    /// a band fed on the town's silver draws more to it, so when the quiet ends it comes back bigger
    /// (<see cref="OutlawBoldness.Notify_Paid"/>). A growing band asks more, so a small purse does not buy it.
    ///
    /// <para/><b>Offer a pardon</b> (<see cref="Pardon"/>). Amnesties ended banditry when there was bread and work to
    /// come in to: Rome's and China's amnesties settled brigands on land, early modern kings pardoned outlaws who came
    /// in, and Italian brigands surrendered in numbers when a pardon came with a living. They failed when the band was
    /// doing well and the town had little to offer. So the share who take it rises with the food the town has put by
    /// (<see cref="TownIntake.DaysPutBy"/>, counting the newcomers' mouths) and falls with every turn the band has got
    /// away with (<see cref="TakersShare"/>). Half the takers settle in the town as citizens, the rest go home; a band
    /// left too few to rob is broken. The catch: the town feeds them from then on, a pardon can only be offered so often
    /// (<see cref="PardonGapDays"/>), and a pardon nobody takes is laughed at and emboldens the band.
    ///
    /// <para/>Both are commands on the god seam (<c>GodCommands.Outlaws.cs</c>) and both read their refusal from
    /// <see cref="PayRefusal"/> and <see cref="PardonRefusal"/>, which the view reads too. Numbers are judgement
    /// (UNSOURCED), pinned by tests on behaviour. The pardon draws nothing from the ambient stream; the settlers are
    /// made under a named stream.
    /// </summary>
    public static class OutlawDealings
    {
        /// <summary>Silver asked for each outlaw in the band. About two and a half robberies' worth of silver
        /// (<see cref="OutlawRoads.SilverPerRobber"/>), for a quiet that spans about as many robberies.</summary>
        public const int TollSilverPerOutlaw = 30;

        /// <summary>How much more each toll already paid adds to the next: half again per payment.</summary>
        public const float TollRisePerPayment = 0.5f;

        /// <summary>Days a paid band stays off the roads.</summary>
        public const int QuietDays = 60;

        /// <summary>Days before the band will hear another pardon.</summary>
        public const int PardonGapDays = 30;

        /// <summary>The share of a band that takes a pardon from a town with nothing put by and a band that has never got
        /// away with anything.</summary>
        public const float PardonBaseShare = 0.1f;

        /// <summary>What a town with <see cref="PlentyDays"/> of food per head put by adds to that share.</summary>
        public const float PardonFoodShare = 0.5f;

        /// <summary>Days of food per head, newcomers counted, that count as plenty to a hungry outlaw: a season's
        /// eating (<see cref="GenDate.DaysPerQuadrum"/>). Measured against the town's own marks rather than a granary
        /// nobody keeps: a town calls itself well stocked at <see cref="SimWorld.AI.HuntingTuning.DaysOfFoodWanted"/> days and
        /// typically holds ten to forty, so a hungry man on the road who sees a season's bread in the town's stores
        /// sees enough. (It was 120 days, which no town in a run ever held, so the food term never counted and a band
        /// of three to nine never yielded a taker: Dec 28 code review.)</summary>
        public const float PlentyDays = GenDate.DaysPerQuadrum;

        /// <summary>What each turn the band has got away with takes off the share.</summary>
        public const float PardonLoosePenalty = 0.08f;

        /// <summary>The most of a band that ever takes a pardon: some outlaws are outlaws for good.</summary>
        public const float PardonMaxShare = 0.75f;

        private const string StreamName = "OutlawPardon";

        private static OutlawBoldness Boldness => Find.Storyteller.raidAftermath.Outlaws;

        /// <summary>The band as the town reckons it now: the band grown by being left loose
        /// (<see cref="OutlawBoldness.BandNow"/>), held to the most that would really come against the civilization it
        /// robs (<see cref="OutlawBand.BandCap(int, float)"/>, a fifth of its living people), exactly as the raid itself
        /// holds the band it sends. 0 when none is loose.
        /// <para/>Unheld, the growth alone set the toll, the watch, the pardon and the "big enough to attack the town"
        /// line, so a town of twenty was quoted a band of twelve while the letters said four robbed it (Dec 28 review).</para></summary>
        public static int Band()
        {
            OutlawBoldness b = Boldness;
            int grown = b.BandNow;
            if (grown <= 0) return 0;
            CivilizationTarget? civ = QuestCivilization.Current;
            if (civ == null) return grown;
            int people = 0;
            foreach (Pawn p in civ.PlayerPawnsForStoryteller)
            {
                if (p != null && !p.Dead) people++;
            }
            return Math.Min(grown, OutlawBand.BandCap(people, b.Factor));
        }

        /// <summary>The silver the band asks of the town now: <see cref="TollSilverPerOutlaw"/> for each outlaw of
        /// <see cref="Band"/>, raised by every toll already paid. 0 when no band is loose.</summary>
        public static int Toll()
        {
            OutlawBoldness b = Boldness;
            return (int)Math.Round(Band() * TollSilverPerOutlaw * (1f + TollRisePerPayment * b.TimesPaid));
        }

        /// <summary>The share of a band of <paramref name="looseTurns"/> turns got away with that takes a pardon from a
        /// town with <paramref name="daysPutBy"/> days of food per head, newcomers counted.</summary>
        public static float TakersShare(float daysPutBy, int looseTurns)
        {
            float food = PardonFoodShare * Math.Min(1f, Math.Max(0f, daysPutBy) / PlentyDays);
            float share = PardonBaseShare + food - PardonLoosePenalty * Math.Max(0, looseTurns);
            return Math.Max(0f, Math.Min(PardonMaxShare, share));
        }

        /// <summary>How many of the band would take a pardon from <paramref name="town"/> now, as the town would guess
        /// it: <see cref="ExpectedTakers"/> rounded, so half a man or more is one man. What a pardon actually draws is
        /// drawn around this (<see cref="DrawTakers"/>).</summary>
        public static int PardonTakers(CoreSettlement town)
        {
            int band = Band();
            float expected = ExpectedTakers(town);
            if (band <= 0 || expected <= 0f) return 0;
            return Math.Min(band, (int)Math.Round(expected, MidpointRounding.AwayFromZero));
        }

        /// <summary>How many of the band, on average, would take a pardon from <paramref name="town"/> now: the share
        /// who take it (<see cref="TakersShare"/>) of the band as the town reckons it (<see cref="Band"/>).</summary>
        public static float ExpectedTakers(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            int band = Band();
            if (band <= 0) return 0f;
            // Reckoned with the whole band at the table: the ones who come in eat from the same stores.
            return TakersShare(TownIntake.DaysPutBy(town, band), Boldness.LooseTurns) * band;
        }

        /// <summary>How many of a band of <paramref name="band"/> actually come in when <paramref name="expected"/> would
        /// on average: the whole men of it for certain, and one more on the fraction's chance.
        /// <para/><b>Why a draw.</b> Floored, a band of three needed a share of a third before anyone came in, so a share
        /// the pardon's own sum calls meaningful (a fifth, a quarter) read "none would take it" on every small band
        /// (Dec 28 review: no pardon was ever taken in a run). Rounded and certain, a pardon to a fresh band of three from
        /// any fed town always broke it, and the answer stopped being a decision. Real amnesties drew men in ones and twos,
        /// and nobody knew beforehand who would come: a band of three offered a pardon with an even chance of one coming
        /// in might lose a man or might laugh at the town. The draw keeps the average honest and the outcome a gamble.
        /// </para></summary>
        public static int DrawTakers(float expected, int band, RandomStream rand)
        {
            if (rand == null) throw new ArgumentNullException(nameof(rand));
            if (band <= 0 || expected <= 0f) return 0;
            float capped = Math.Min(band, expected);
            int whole = (int)Math.Floor(capped + 1e-4f);
            float fraction = capped - whole;
            if (whole < band && fraction > 1e-4f && rand.Chance(fraction)) whole++;
            return Math.Min(band, whole);
        }

        /// <summary>The refusal to pay while a posse rides: the town cannot be hunting the band and paying it at once.</summary>
        public const string PayWhilePosseRides =
            "A posse is out hunting the band. You can't pay off men you're hunting. Wait for it to come home.";

        /// <summary>The refusal to offer a pardon while a posse rides: hunted men do not come in to hear one.</summary>
        public const string PardonWhilePosseRides =
            "A posse is out hunting the band. Hunted men won't come in for a pardon. Wait for it to come home.";

        /// <summary>Whether a posse is out on the roads after the band now (accepted and not yet home).</summary>
        public static bool PosseRiding()
        {
            System.Collections.Generic.IReadOnlyList<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].State != QuestState.Ongoing) continue;
                System.Collections.Generic.IReadOnlyList<QuestPart> parts = quests[i].PartsListForReading;
                for (int j = 0; j < parts.Count; j++)
                {
                    if (parts[j] is QuestPart_OutlawPosse posse && posse.Away) return true;
                }
            }
            return false;
        }

        /// <summary>Why the outlaws cannot be paid from <paramref name="town"/> now; null when they can.
        /// <para/><b>Between the answers.</b> Paying while a posse rides is refused: a band being ridden down is not
        /// sitting at a table being paid, and the toll and the hunt cannot both be the town's answer. Paying while the
        /// watch is out is not refused; the watch stands down once the band is paid (<see cref="RoadWatch.StandDownWhy"/>).
        /// A posse offer still waiting is not refused either: hunting a band the town has paid is treachery, and the
        /// player's call.</para></summary>
        public static string? PayRefusal(CoreSettlement town)
        {
            string? common = CommonRefusal(town);
            if (common != null) return common;
            if (PosseRiding()) return PayWhilePosseRides;
            // Short of silver, the rest is paid in food the town can spare (OutlawTollInKind).
            return OutlawTollInKind.Refusal(town, TollSplit(town));
        }

        /// <summary>How the toll would be paid from <paramref name="town"/> now: its silver, and food for what it is
        /// short (<see cref="OutlawTollInKind"/>).</summary>
        public static OutlawTollInKind.Split TollSplit(CoreSettlement town) => OutlawTollInKind.SplitFor(town, Toll());

        /// <summary>Why a pardon cannot be offered from <paramref name="town"/> now; null when it can. Refused while a posse
        /// rides (<see cref="PardonWhilePosseRides"/>): men with riders on their trail do not come in to talk terms, and
        /// the offer would reach a band the posse is still counting. Not refused while the watch is out: guarding the
        /// carts and offering terms go together.</summary>
        public static string? PardonRefusal(CoreSettlement town)
        {
            string? common = CommonRefusal(town);
            if (common != null) return common;
            if (PosseRiding()) return PardonWhilePosseRides;
            int now = Find.TickManager.TicksGame;
            int last = Boldness.LastPardonTick;
            if (last >= 0)
            {
                int ready = last + PardonGapDays * GenDate.TicksPerDay;
                if (now < ready)
                {
                    return "A pardon was offered " + DaysText(now - last) + " ago. The band won't hear another for "
                        + DaysText(ready - now) + ".";
                }
            }
            if (TownIntake.Starving(town))
            {
                return town.name + " is starving. A pardon with no bread in it tempts nobody.";
            }
            return null;
        }

        /// <summary>Pays the band its toll out of <paramref name="town"/>'s silver, and food for whatever silver it is
        /// short (<see cref="OutlawTollInKind"/>). Returns what was paid; throws when <see cref="PayRefusal"/> would
        /// refuse.</summary>
        public static OutlawTollInKind.Split Pay(CoreSettlement town)
        {
            string? refusal = PayRefusal(town);
            if (refusal != null) throw new InvalidOperationException(refusal);
            OutlawTollInKind.Split split = TollSplit(town);
            int band = Band();
            OutlawTollInKind.Take(town, split);
            int now = Find.TickManager.TicksGame;
            Boldness.Notify_Paid(now + QuietDays * GenDate.TicksPerDay);

            string place = RefugeeTerms.PlaceLabel(town);
            string paid = OutlawTollInKind.Words(split);
            Find.Storyteller.RecordChronicle(OutlawRoads.ChroniclePrefix + place + " paid " + paid
                + " to a band of " + Num(band) + " to keep off the roads.");
            string share = split.FoodDays > 0
                ? OutlawRoads.TownShare(new OutlawRoads.Robbery(band, split.FoodNutrition, 0), town.TotalPopulation)
                : "";
            Find.LetterStack.ReceiveLetter("Outlaws paid off",
                place + " paid the band " + paid + share + ". They will keep off the roads for about "
                + Num(QuietDays) + " days. Paid outlaws come back, more of them, and ask more next time.",
                LetterDefOf.NeutralEvent);
            return split;
        }

        /// <summary>What a pardon came to: how many took it, how many of those settled, and whether the band broke.</summary>
        public readonly struct PardonResult
        {
            public PardonResult(int band, int takers, int settled, bool broken)
            {
                Band = band;
                Takers = takers;
                Settled = settled;
                Broken = broken;
            }

            /// <summary>The band's size when the pardon was offered.</summary>
            public int Band { get; }

            /// <summary>How many took it.</summary>
            public int Takers { get; }

            /// <summary>How many of those came to live in the town.</summary>
            public int Settled { get; }

            /// <summary>Whether the band was left too few to rob, and broke.</summary>
            public bool Broken { get; }
        }

        /// <summary>Offers the band a pardon from <paramref name="town"/>. Throws when <see cref="PardonRefusal"/> would
        /// refuse.</summary>
        public static PardonResult Pardon(CoreSettlement town)
        {
            string? refusal = PardonRefusal(town);
            if (refusal != null) throw new InvalidOperationException(refusal);
            OutlawBoldness b = Boldness;
            int band = Band();
            int now = Find.TickManager.TicksGame;
            // Under its own named stream, so the ambient stream does not move.
            int takers = DrawTakers(ExpectedTakers(town), band,
                NamedRand.For(StreamName + "|takers|" + now.ToString(CultureInfo.InvariantCulture)));
            int settled = (takers + 1) / 2;
            bool broken = b.Notify_Pardon(now, band, takers, now + QuestPart_OutlawPosse.ClearDays * GenDate.TicksPerDay);

            if (settled > 0) Settle(town, settled, now);

            string place = RefugeeTerms.PlaceLabel(town);
            string text;
            if (takers <= 0)
            {
                text = place + " offered the band a pardon. Not one of them took it, and they laughed about it on the roads."
                    + " A band doing well, or a town with little food put by, tempts nobody.";
            }
            else
            {
                text = place + " offered the band of about " + Num(band) + " a pardon. " + Num(takers)
                    + " took it: " + Num(settled) + " came to live in " + place
                    + (takers - settled > 0 ? ", the rest went home" : "") + ".";
                text += broken
                    ? " Too few are left to rob the roads. They should be clear for about " + Num(QuestPart_OutlawPosse.ClearDays) + " days."
                    : " About " + Num(Band()) + " are still loose.";
            }
            Find.Storyteller.RecordChronicle(OutlawRoads.ChroniclePrefix + place + " offered a pardon; "
                + Num(takers) + " of " + Num(band) + " took it" + (broken ? " and the band broke." : "."));
            Find.LetterStack.ReceiveLetter("Pardon for the outlaws", text,
                takers > 0 ? LetterDefOf.PositiveEvent : LetterDefOf.NeutralEvent);
            return new PardonResult(band, takers, settled, broken);
        }

        /// <summary>The one line a player reads about the band: how big it is, how it has grown, and what it means.
        /// "" when no band is loose and the roads are not being kept quiet.</summary>
        public static string Line(CoreSettlement? town)
        {
            OutlawBoldness b = Boldness;
            int now = Find.TickManager.TicksGame;
            if (now < b.QuietUntilTick)
            {
                string left = DaysText(b.QuietUntilTick - now);
                return b.QuietPaid
                    ? "The outlaws are paid to keep off the roads for " + left + " more."
                    : "No outlaws on the roads for " + left + " more.";
            }
            if (!b.BandLoose) return "";
            int band = Band();
            string where = town != null ? " into " + town.name : "";
            string line = "A band of about " + Num(band) + " outlaws is robbing the roads" + where + ".";
            if (b.FirstBand > 0 && band > b.FirstBand) line += " It has grown from about " + Num(b.FirstBand) + ".";
            if (town != null && OutlawNightTheft.AttacksTown(town, band)) line += " It is big enough to attack the town.";
            else if (town != null && !OutlawRoads.KeepToTheRoads(town, band)) line += " It steals into the town by night. Left alone, it grows.";
            else line += " Left alone, it grows.";
            return line;
        }

        private static string? CommonRefusal(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            OutlawBoldness b = Boldness;
            int now = Find.TickManager.TicksGame;
            if (now < b.QuietUntilTick)
            {
                return "The roads are already quiet for " + DaysText(b.QuietUntilTick - now) + " more.";
            }
            if (!b.BandLoose) return "No outlaw band is robbing the roads.";
            return null;
        }

        /// <summary>The settlers, made the way a wanderer who stays is made (<see cref="IncidentWorker_WandererJoin"/>)
        /// and under one pushed state, so the ambient stream does not move.
        /// <para/>Of the same kind as every other way a stranger joins a town (founders, wanderers, refugees, the search
        /// party's recruits): no newcomer path picks a kind by age, because the one kind's gear is held to the town's
        /// own tech level by the faction in the request, so a pardoned man settling in a late-age town carries that
        /// town's things, not the band's. A test pins that the settlers match the town's own people.</para></summary>
        private static void Settle(CoreSettlement town, int count, int now)
        {
            RandomStream rand = NamedRand.For(StreamName + "|" + now.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < count; i++)
            {
                float age = rand.Range(MigrationTuning.MinMigrantAgeYears, MigrationTuning.MaxMigrantAgeYears);
                int seed = rand.Int;
                Rand.PushState(seed);
                try
                {
                    Pawn settler = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                        PawnKindDefOf.Tribesperson, fixedBiologicalAge: age, faction: town.faction));
                    Find.FamilyManager.FoundHousehold(settler, null, now);
                    town.AddCitizen(settler);
                }
                finally
                {
                    Rand.PopState();
                }
            }
            town.SyncCitizenSpawns();
        }

        private static string DaysText(int ticks)
        {
            int days = Math.Max(1, (int)Math.Ceiling(ticks / (float)GenDate.TicksPerDay));
            return Num(days) + (days == 1 ? " day" : " days");
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
