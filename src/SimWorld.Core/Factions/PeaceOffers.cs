using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Letters;
using SimWorld.Sim;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Factions
{
    /// <summary>
    /// A rival worn down by a long war with us sends envoys to ask for peace, and the player answers (round 6 engagement
    /// review: "Dead war, AI never sues for peace in any r6 run": a militarist town fought one people for nine years, won
    /// every fight, and was never asked; and with every neighbour hostile no caravan came, so a town with no ore of its
    /// own stayed in the Bronze age all game).
    ///
    /// <para/><b>The RimWorld mechanic, and the problem it solves.</b> RimWorld's factions carry goodwill, and a hostile
    /// faction becomes an ally again through goodwill raised by gifts, trade and quests, or by peace talks (Royalty's
    /// "peace talks" quest: a faction's envoys meet the player's negotiator and the talks end the hostility). The problem
    /// it solves: a war that can only end on the player's own initiative never ends for a player who is winning, and an
    /// endless war shuts every door the other side kept (trade, its caravans, its ore). simWorld has an explicit war state
    /// (<see cref="WarState"/>), and the world's own pass (<see cref="DiplomacyAI"/>) only lets the side weaker by head
    /// count sue. A rival bigger than us by head count but losing every fight never did.
    ///
    /// <para/><b>Real life is the blueprint.</b> Wars end by exhaustion, not by a census: the side paying more for the war
    /// than it can bear asks for terms, whatever its size. Rome's enemies sued after losing armies; the Hundred Years' War
    /// stopped in truces when both treasuries ran dry; the Thirty Years' War ended when every party was spent. So a rival's
    /// war-weariness (<see cref="Exhaustion"/>) grows with:
    /// <list type="bullet">
    /// <item>its fighters fallen against us since the fighting began, against what it sends to this war: the war parties
    /// that raid us (<see cref="BloodLedger"/> counts each raid and its raiders, and their dead), not its whole people. A
    /// people of a thousand does not feel a war with one town in its census; it feels it in the bands that do not come
    /// home. Losing about <see cref="BandsToTire"/> whole war parties' worth of men is half of what an offer needs.
    /// Offset by ours fallen to them, against our own fighting men: a war they are winning does not tire them;</item>
    /// <item>failure: the share of their raids we beat off (<see cref="FailureWeight"/>). A war party that comes home
    /// beaten, again and again, is what turns a council against a war;</item>
    /// <item>the years the war has run;</item>
    /// <item>and our fighting men well outnumbering the war parties they send (<see cref="OutmatchedRatio"/>).</item>
    /// </list>
    /// Before this the dead were weighed against the fieldable share of their whole people (300 of a people of 1,000) and
    /// "outmatched" needed our town half again their size, which a town of 25 to 130 never was: envoys came after five or
    /// six years of war, or never, though tests with rivals of 40 passed. Now a long war in which we beat off most of
    /// their raids brings envoys in about one to two years, and a war they are winning brings none.
    /// A war that has run at least <see cref="MinConflictDays"/>, where at least <see cref="MinTheirDead"/> of theirs have
    /// fallen and the weariness reaches <see cref="ExhaustionToOffer"/>, may bring envoys on any day, about once in
    /// <see cref="OfferMTBDays"/> days, so it is earned and then arrives in its own time rather than on a timer.
    ///
    /// <para/><b>The offer</b> is a letter with two answers. <b>Make peace</b>: the war ends through the same path every
    /// peace takes (<see cref="DiplomacyActions.MakePeace"/>, so <see cref="PeaceTerms"/> gives the season of truce and
    /// lifts relations clear of enmity); a rival only hostile, raiding without a declared war, is brought to the same
    /// terms (<see cref="PeaceTerms.Apply"/>). With relations out of enmity their caravans come again, which is how a town
    /// without ore gets metal. <b>Fight on</b> (or no answer within <see cref="AnswerDays"/>): the war goes on, and they
    /// will not ask again for <see cref="RefusedGapDays"/> days, and then only wearier than before
    /// (<see cref="RefusalRaise"/>): nobody begs twice on the same terms.
    ///
    /// <para/>Every number is this port's own judgement (UNSOURCED), pinned by tests on behaviour. The daily roll is
    /// seeded from the rival and the tick, never the ambient stream.
    /// </summary>
    public sealed class PeaceOffers : IExposable
    {
        /// <summary>The least a war must have run before the other side asks for peace: one year.</summary>
        public const int MinConflictDays = GenDate.DaysPerYear;

        /// <summary>The least of their fighters fallen against us before the war has cost them anything worth ending it
        /// over: a war nobody fights in wears nobody down.</summary>
        public const int MinTheirDead = 3;

        /// <summary>The weariness at which a rival will ask for peace the first time.</summary>
        public const float ExhaustionToOffer = 0.5f;

        /// <summary>What weariness each refused offer adds to the next one's threshold.</summary>
        public const float RefusalRaise = 0.15f;

        /// <summary>Mean days between a rival becoming weary enough and its envoys arriving.</summary>
        public const float OfferMTBDays = 30f;

        /// <summary>Days the envoys wait for an answer; silence is a refusal.</summary>
        public const int AnswerDays = 10;

        /// <summary>Days after a refusal before the same rival asks again.</summary>
        public const int RefusedGapDays = 120;

        /// <summary>Weight of their fallen, against <see cref="BandsToTire"/> war parties' worth of men, in the weariness.</summary>
        public const float TheirLossWeight = 1.0f;

        /// <summary>How many whole war parties' worth of dead weigh as much as the rest of the war: their share of loss is
        /// their dead against their dead plus this many bands, so losing that many is half an offer's weariness.</summary>
        public const float BandsToTire = 2f;

        /// <summary>The war party a rival is reckoned to send while none has reached us yet: ten, a raiding crew (the
        /// same ten below which <see cref="Director.WarBand.MinViableBand"/> says a camp cannot hold its ground), never
        /// more than it can field.</summary>
        public const int ReckonedBand = 10;

        /// <summary>The smallest war party the weariness reckons with, so a string of two-man raids does not make a few
        /// dead weigh like an army lost.</summary>
        public const int MinBand = 4;

        /// <summary>Weariness from having every raid beaten off, over at least <see cref="FailuresForFull"/> raids.</summary>
        public const float FailureWeight = 0.25f;

        /// <summary>Raids beaten off before failure weighs in full: one beaten band is bad luck, three is a lesson.</summary>
        public const int FailuresForFull = 3;

        /// <summary>Weight of our fallen, as a share of our fighting men: a war they are winning does not tire them.</summary>
        public const float OurLossWeight = 1.0f;

        /// <summary>Weariness each year of war adds.</summary>
        public const float PerYear = 0.08f;

        /// <summary>Years past which the length of a war adds nothing more.</summary>
        public const float MaxYears = 6f;

        /// <summary>How many times their war party our fighting men must be for our strength alone to weigh on them.</summary>
        public const float OutmatchedRatio = 1.5f;

        /// <summary>Weariness from sending bands that a town's fighting men outnumber <see cref="OutmatchedRatio"/> times.</summary>
        public const float OutmatchedWeight = 0.1f;

        /// <summary>Answer index: make peace.</summary>
        public const int AcceptIndex = 0;

        /// <summary>Answer index: fight on.</summary>
        public const int RefuseIndex = 1;

        private List<RivalWar> wars = new List<RivalWar>();

        // Conflicts that ended without their offer being taken, kept for what they remember: refusals and the gap after
        // the last. A rival that sinks back into enmity asks again on the terms it was refused on, not on fresh ones.
        private List<RivalWar> remembered = new List<RivalWar>();
        private int lastDay = -1;
        private int offered;
        private int taken;
        private int refused;

        /// <summary>The conflicts being watched, one per rival at war with us or hostile to us.</summary>
        public IReadOnlyList<RivalWar> Wars => wars;

        /// <summary>Peace offers made to us, ever.</summary>
        public int Offered => offered;

        /// <summary>Peace offers we accepted, ever.</summary>
        public int Taken => taken;

        /// <summary>Peace offers we refused or let lapse, ever.</summary>
        public int Refused => refused;

        /// <summary>The conflict kept with <paramref name="rival"/>, or null.</summary>
        public RivalWar? Of(Faction? rival)
        {
            if (rival == null) return null;
            string id = rival.GetUniqueLoadID();
            for (int i = 0; i < wars.Count; i++)
            {
                if (wars[i].FactionId == id) return wars[i];
            }
            return null;
        }

        /// <summary>Whether <paramref name="rival"/> and the player are in a conflict a peace could end: at war, or
        /// hostile (raiding without a declared war). Never a permanent enemy (a raiding band is not talked to peace).</summary>
        public static bool InConflict(Faction rival, Faction player)
        {
            if (rival == null) throw new ArgumentNullException(nameof(rival));
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (ReferenceEquals(rival, player) || rival.def.isPlayer) return false;
            if (rival.IsPermanentEnemy || player.IsPermanentEnemy) return false;
            return rival.WarWith(player) || rival.HostileTo(player);
        }

        /// <summary>
        /// How weary <paramref name="rival"/> is of its conflict with <paramref name="player"/>: their fallen against the
        /// war parties they send, their raids beaten off, less ours fallen against our fighting men, plus the years it has
        /// run and our fighting men against their bands. 0 when no conflict is being kept. See the class doc.
        /// </summary>
        public float Exhaustion(Faction rival, Faction player, BloodLedger blood, int now)
        {
            if (rival == null) throw new ArgumentNullException(nameof(rival));
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (blood == null) throw new ArgumentNullException(nameof(blood));
            RivalWar? war = Of(rival);
            if (war == null) return 0f;
            CoreWorld? world = Find.World;
            int theirPeople = world == null ? 0 : DiplomacyAI.StrengthOf(rival, world);
            int ourPeople = world == null ? 0 : DiplomacyAI.StrengthOf(player, world);
            int raids = war.Raids(blood);
            int band = BandOf(raids, war.RaidersSent(blood), theirPeople);
            return Weariness(war.TheirDead(blood), band, war.OurDead(blood), ourPeople, raids, war.RaidsBeatenOff(blood),
                now - war.sinceTick);
        }

        /// <summary>The war party <paramref name="theirPeople"/> are reckoned to send against us: the mean of the
        /// <paramref name="raids"/> that have come this war, or <see cref="ReckonedBand"/> while none has, never fewer
        /// than <see cref="MinBand"/> nor more than they can field (<see cref="Director.WarBand.FieldableShare"/>).</summary>
        public static int BandOf(int raids, int raidersSent, int theirPeople)
        {
            int band = raids > 0 && raidersSent > 0
                ? (int)Math.Round(raidersSent / (float)raids, MidpointRounding.AwayFromZero)
                : ReckonedBand;
            if (theirPeople > 0) band = Math.Min(band, Fighters(theirPeople));
            return Math.Max(MinBand, band);
        }

        /// <summary>The weariness formula itself, on plain numbers (see the class doc). <paramref name="theirBand"/> is the
        /// war party they send (<see cref="BandOf"/>); <paramref name="ourPeople"/> is our whole people.</summary>
        public static float Weariness(int theirDead, int theirBand, int ourDead, int ourPeople, int raids, int raidsBeatenOff,
            int ticksAtWar)
        {
            int band = Math.Max(MinBand, theirBand);
            float theirShare = theirDead <= 0 ? 0f : theirDead / (theirDead + BandsToTire * band);
            int ourFighters = Fighters(ourPeople);
            float ourShare = ourDead <= 0 ? 0f : ourDead / (float)Math.Max(1, ourFighters + ourDead);
            int beaten = Math.Max(0, Math.Min(raidsBeatenOff, raids));
            float failure = beaten <= 0 ? 0f : FailureWeight * beaten / Math.Max(raids, FailuresForFull);
            float years = Math.Min(MaxYears, Math.Max(0, ticksAtWar) / (float)GenDate.TicksPerYear);
            float outmatched = ourPeople > 0 && ourFighters >= band * OutmatchedRatio ? OutmatchedWeight : 0f;
            return TheirLossWeight * theirShare + failure - OurLossWeight * ourShare + PerYear * years + outmatched;
        }

        private static int Fighters(int people) =>
            Math.Max(1, (int)Math.Round(people * Director.WarBand.FieldableShare, MidpointRounding.AwayFromZero));

        /// <summary>The weariness <paramref name="war"/> must reach before its rival asks (again).</summary>
        public static float Threshold(RivalWar war) => ExhaustionToOffer + RefusalRaise * (war?.refusals ?? 0);

        /// <summary>
        /// Whether <paramref name="rival"/> would send envoys now if the day's roll fell their way: the conflict has run
        /// long enough, cost them enough, wearied them enough, nobody is waiting on an earlier offer, and the gap after a
        /// refusal is past. Public so tests and the view can ask without rolling.
        /// </summary>
        public bool Eligible(Faction rival, Faction player, BloodLedger blood, int now)
        {
            RivalWar? war = Of(rival);
            if (war == null || war.letterID.Length > 0) return false;
            if (now < war.nextOfferTick) return false;
            if (now - war.sinceTick < MinConflictDays * GenDate.TicksPerDay) return false;
            if (war.TheirDead(blood) < MinTheirDead) return false;
            CoreWorld? world = Find.World;
            if (world == null || DiplomacyAI.StrengthOf(rival, world) <= 0) return false; // nobody left to send envoys.
            return Exhaustion(rival, player, blood, now) >= Threshold(war);
        }

        /// <summary>Once per storyteller interval; acts once a day. Keeps the list of conflicts in step with the world, lets
        /// a lapsed offer count as refused, and rolls for envoys from each rival that is eligible.</summary>
        public void PeaceTick(int now, BloodLedger blood)
        {
            if (blood == null) throw new ArgumentNullException(nameof(blood));
            int day = now / GenDate.TicksPerDay;
            if (day == lastDay) return;
            lastDay = day;

            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return;
            Track(player, blood, now);

            for (int i = 0; i < wars.Count; i++)
            {
                RivalWar war = wars[i];
                Faction? rival = war.faction;
                if (rival == null) continue;
                if (war.letterID.Length > 0)
                {
                    if (now >= war.deadlineTick) Refuse(war, rival, now, lapsed: true);
                    continue;
                }
                if (!Eligible(rival, player, blood, now)) continue;
                float daily = RandomStream.MTBEventProbability(OfferMTBDays, GenDate.TicksPerDay, GenDate.TicksPerDay);
                int seed = MurmurHash.Combine(SimWorld.World.GenText.StableStringHash(war.FactionId + "|PeaceOffer"), now);
                if (!RandomStream.ChanceSeeded(daily, seed)) continue;
                Offer(war, rival, player, blood, now);
            }
        }

        /// <summary>Starts keeping every new conflict with the player, and drops those that have ended (a peace made by
        /// any route, a treaty, a gift that lifted relations).</summary>
        private void Track(Faction player, BloodLedger blood, int now)
        {
            for (int i = wars.Count - 1; i >= 0; i--)
            {
                Faction? rival = wars[i].faction;
                if (rival == null || !InConflict(rival, player))
                {
                    RivalWar ended = wars[i];
                    if (ended.letterID.Length > 0) WithdrawLetter(ended.letterID);
                    wars.RemoveAt(i);
                    Remember(ended);
                }
            }
            IReadOnlyList<Faction> all = Find.FactionManager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Faction f = all[i];
                if (!InConflict(f, player) || Of(f) != null) continue;
                int? warStart = DiplomacyActions.WarStartTick(f, player);
                BloodDebt? debt = blood.Of(f);
                var war = new RivalWar
                {
                    faction = f,
                    sinceTick = warStart != null && warStart.Value <= now ? warStart.Value : now,
                    theirDeadAtStart = debt?.theirDeadEver ?? 0,
                    ourDeadAtStart = debt?.ourDeadEver ?? 0,
                    raidsAtStart = debt?.raidsEver ?? 0,
                    raidersSentAtStart = debt?.raidersSentEver ?? 0,
                    beatenOffAtStart = debt?.raidsBeatenOffEver ?? 0,
                };
                RivalWar? before = Recall(war.FactionId);
                if (before != null)
                {
                    war.refusals = before.refusals;
                    war.nextOfferTick = before.nextOfferTick;
                }
                wars.Add(war);
            }
        }

        /// <summary>Keeps what an ended conflict remembers of refused offers, when it remembers any.</summary>
        private void Remember(RivalWar ended)
        {
            if (ended.faction == null) return;
            remembered.RemoveAll(r => r.FactionId == ended.FactionId);
            if (ended.refusals <= 0 && ended.nextOfferTick < 0) return;
            remembered.Add(new RivalWar
            {
                faction = ended.faction,
                refusals = ended.refusals,
                nextOfferTick = ended.nextOfferTick,
            });
        }

        /// <summary>Takes what an earlier conflict with the rival <paramref name="factionId"/> remembers, or null.</summary>
        private RivalWar? Recall(string factionId)
        {
            for (int i = 0; i < remembered.Count; i++)
            {
                if (remembered[i].FactionId != factionId) continue;
                RivalWar r = remembered[i];
                remembered.RemoveAt(i);
                return r;
            }
            return null;
        }

        /// <summary>Refused offers <paramref name="rival"/> remembers from a conflict that has ended, 0 when none (for the
        /// view and tests: a conflict still running carries its own on <see cref="RivalWar.refusals"/>).</summary>
        public int RememberedRefusals(Faction? rival)
        {
            if (rival == null) return 0;
            string id = rival.GetUniqueLoadID();
            for (int i = 0; i < remembered.Count; i++)
            {
                if (remembered[i].FactionId == id) return remembered[i].refusals;
            }
            return 0;
        }

        /// <summary>The envoys arrive: a letter with the two answers, waiting <see cref="AnswerDays"/> days.</summary>
        private void Offer(RivalWar war, Faction rival, Faction player, BloodLedger blood, int now)
        {
            int theirDead = war.TheirDead(blood);
            int ourDead = war.OurDead(blood);
            int years = Math.Max(1, (now - war.sinceTick) / GenDate.TicksPerYear);
            bool atWar = rival.WarWith(player);
            string text = OfferText(rival.name, theirDead, ourDead, years, atWar);
            var letter = new ChoiceLetter
            {
                def = PeaceOfferDefOf.PeaceOffer,
                label = "Envoys from " + rival.name,
                text = text,
            };
            letter.choices.Add(new LetterChoice("Make peace",
                () => AnswerFromLetter(letter.letterID, AcceptIndex), LetterChoiceKind.PeaceOffer));
            letter.choices.Add(new LetterChoice("Fight on",
                () => AnswerFromLetter(letter.letterID, RefuseIndex), LetterChoiceKind.PeaceOffer));
            letter.SetTimeout(AnswerDays * GenDate.TicksPerDay, null);
            Find.LetterStack.ReceiveLetter(letter);
            war.letterID = letter.letterID;
            war.offeredTick = now;
            war.deadlineTick = now + AnswerDays * GenDate.TicksPerDay;
            war.offers++;
            offered++;
            Find.Storyteller.RecordChronicle("Envoys: " + rival.name + " asks for peace after " + Num(years)
                + (years == 1 ? " year" : " years") + " of " + (atWar ? "war" : "raiding") + ".");
        }

        /// <summary>The envoys' letter: what the fighting has cost each side, then what each answer does. Short sentences,
        /// one fact each (round 7 read: the old single sentence chained three "and"s).</summary>
        internal static string OfferText(string rival, int theirDead, int ourDead, int years, bool atWar)
        {
            string span = Num(years) + (years == 1 ? " year" : " years") + " of " + (atWar ? "war" : "raiding");
            string ours = ourDead > 0 ? Num(ourDead) + " of ours to them" : "none of ours to them";
            return rival + " has sent envoys to ask for peace. In " + span + ", " + Num(theirDead)
                + (theirDead == 1 ? " of their fighters has" : " of their fighters have") + " fallen to us, and " + ours
                + ". They cannot keep it up."
                + " If we make peace, " + (atWar ? "the war ends, " : "") + "their raiders stay away for a season, and their"
                + " caravans can come to trade again, with what ore and goods they carry."
                + " If we fight on, " + (atWar ? "the war goes on" : "the raiding goes on") + " and they will not ask again for"
                + " a long while. Silence counts as fighting on.";
        }

        /// <summary>The conflict whose open offer is the letter <paramref name="letterID"/>, or null.</summary>
        public RivalWar? ByLetter(string letterID)
        {
            if (string.IsNullOrEmpty(letterID)) return null;
            for (int i = 0; i < wars.Count; i++)
            {
                if (wars[i].letterID == letterID) return wars[i];
            }
            return null;
        }

        /// <summary>What the letter's choice at <paramref name="index"/> does. The action a loaded letter's choice is
        /// rebuilt to (<see cref="LetterChoiceKind.PeaceOffer"/>).</summary>
        public static void AnswerFromLetter(string letterID, int index)
        {
            PeaceOffers? self = Find.Storyteller?.raidAftermath.Peace;
            RivalWar? war = self?.ByLetter(letterID);
            Faction? rival = war?.faction;
            if (self == null || war == null || rival == null) return;
            if (index == AcceptIndex) self.Accept(war, rival);
            else if (index == RefuseIndex) self.Refuse(war, rival, Find.TickManager.TicksGame, lapsed: false);
        }

        /// <summary>Why the letter's choice at <paramref name="index"/> cannot be carried out now, or null when it can:
        /// <c>GodCommands.ResolveLetterChoice</c> asks before it runs the choice.</summary>
        public static string? LetterAnswerRefusal(string letterID, int index)
        {
            RivalWar? war = Find.Storyteller?.raidAftermath.Peace.ByLetter(letterID);
            if (war == null || war.faction == null) return "the envoys are no longer waiting";
            if (index != AcceptIndex && index != RefuseIndex) return "the envoys have no such answer";
            return null;
        }

        private void Accept(RivalWar war, Faction rival)
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return;
            war.letterID = "";
            bool atWar = rival.WarWith(player);
            if (atWar)
            {
                if (!DiplomacyActions.MakePeace(rival, player, rival.name + " sued for peace after a long war")) return;
            }
            else
            {
                PeaceTerms.Apply(rival, player);
                Find.Storyteller.RecordChronicle("Peace: " + rival.name + " and " + player.name + " — " + rival.name
                    + " asked for an end to the raiding.");
            }
            taken++;
            wars.Remove(war);
            // Their offer was taken: what they asked for they got, and a later war starts with nothing refused.
            remembered.RemoveAll(r => r.FactionId == war.FactionId);
            Find.LetterStack.ReceiveLetter("Peace with " + rival.name,
                "We have made peace with " + rival.name + ". Their raiders stay away for a season, and their caravans can"
                + " come to trade again.", LetterDefOf.PositiveEvent);
        }

        private void Refuse(RivalWar war, Faction rival, int now, bool lapsed)
        {
            if (lapsed) WithdrawLetter(war.letterID);
            war.letterID = "";
            war.refusals++;
            war.nextOfferTick = now + RefusedGapDays * GenDate.TicksPerDay;
            refused++;
            Find.Storyteller.RecordChronicle("Envoys sent away: " + rival.name + "'s offer of peace was "
                + (lapsed ? "left unanswered" : "refused") + ".");
        }

        private static void WithdrawLetter(string letterID)
        {
            if (string.IsNullOrEmpty(letterID)) return;
            LetterStack stack = Find.LetterStack;
            foreach (Letter l in stack.LettersListForReading)
            {
                if (l.letterID == letterID)
                {
                    stack.RemoveLetter(l);
                    return;
                }
            }
        }

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        public void ExposeData()
        {
            List<RivalWar>? w = wars;
            Scribe_Collections.Look(ref w, "wars", LookMode.Deep);
            wars = w ?? new List<RivalWar>();
            List<RivalWar>? m = remembered;
            Scribe_Collections.Look(ref m, "remembered", LookMode.Deep);
            remembered = m ?? new List<RivalWar>();
            Scribe_Values.Look(ref lastDay, "lastDay", -1);
            Scribe_Values.Look(ref offered, "offered");
            Scribe_Values.Look(ref taken, "taken");
            Scribe_Values.Look(ref refused, "refused");
        }
    }

    /// <summary>One rival's conflict with the player, as <see cref="PeaceOffers"/> keeps it: when it began, the dead on
    /// both sides at that moment (so only this war's dead count), and the offers made and refused.</summary>
    public sealed class RivalWar : IExposable
    {
        // Kept by load id, as BloodDebt keeps its people: the storyteller is saved and loaded on its own too.
        private string factionId = "";
        private Faction? factionCache;

        public int sinceTick;
        public int theirDeadAtStart;
        public int ourDeadAtStart;
        public int raidsAtStart;
        public int raidersSentAtStart;
        public int beatenOffAtStart;
        public int refusals;
        public int offers;
        public int nextOfferTick = -1;
        public string letterID = "";
        public int offeredTick = -1;
        public int deadlineTick = -1;

        public Faction? faction
        {
            get
            {
                if (factionCache == null && factionId.Length > 0)
                {
                    IReadOnlyList<Faction>? all = Find.FactionManager?.AllFactionsListForReading;
                    if (all != null)
                    {
                        for (int i = 0; i < all.Count; i++)
                        {
                            if (all[i].GetUniqueLoadID() == factionId)
                            {
                                factionCache = all[i];
                                break;
                            }
                        }
                    }
                }
                return factionCache;
            }
            set
            {
                factionCache = value;
                factionId = value?.GetUniqueLoadID() ?? "";
            }
        }

        public string FactionId => factionId;

        /// <summary>Their fighters fallen against us since this conflict began.</summary>
        public int TheirDead(BloodLedger blood) => Math.Max(0, (blood.Of(faction)?.theirDeadEver ?? 0) - theirDeadAtStart);

        /// <summary>Our people fallen to them since this conflict began.</summary>
        public int OurDead(BloodLedger blood) => Math.Max(0, (blood.Of(faction)?.ourDeadEver ?? 0) - ourDeadAtStart);

        /// <summary>Their raids that reached us since this conflict began.</summary>
        public int Raids(BloodLedger blood) => Math.Max(0, (blood.Of(faction)?.raidsEver ?? 0) - raidsAtStart);

        /// <summary>The raiders those raids brought.</summary>
        public int RaidersSent(BloodLedger blood) => Math.Max(0, (blood.Of(faction)?.raidersSentEver ?? 0) - raidersSentAtStart);

        /// <summary>Their raids we beat off since this conflict began.</summary>
        public int RaidsBeatenOff(BloodLedger blood) => Math.Max(0, (blood.Of(faction)?.raidsBeatenOffEver ?? 0) - beatenOffAtStart);

        /// <summary>Whether an offer is waiting on our answer.</summary>
        public bool OfferOpen => letterID.Length > 0;

        public void ExposeData()
        {
            Scribe_Values.Look(ref factionId, "factionId", "");
            Scribe_Values.Look(ref sinceTick, "sinceTick");
            Scribe_Values.Look(ref theirDeadAtStart, "theirDeadAtStart");
            Scribe_Values.Look(ref ourDeadAtStart, "ourDeadAtStart");
            Scribe_Values.Look(ref raidsAtStart, "raidsAtStart");
            Scribe_Values.Look(ref raidersSentAtStart, "raidersSentAtStart");
            Scribe_Values.Look(ref beatenOffAtStart, "beatenOffAtStart");
            Scribe_Values.Look(ref refusals, "refusals");
            Scribe_Values.Look(ref offers, "offers");
            Scribe_Values.Look(ref nextOfferTick, "nextOfferTick", -1);
            Scribe_Values.Look(ref letterID, "letterID", "");
            Scribe_Values.Look(ref offeredTick, "offeredTick", -1);
            Scribe_Values.Look(ref deadlineTick, "deadlineTick", -1);
            if (Scribe.mode == LoadSaveMode.LoadingVars) factionCache = null;
        }
    }
}
