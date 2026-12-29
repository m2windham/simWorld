using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Factions
{
    /// <summary>
    /// Bad blood between close neighbours (backlog 102 and 112): two peoples living within a few days' walk compete
    /// for the same grazing, game, water and fields, and unless they keep in touch the quarrels sour them into
    /// enemies.
    ///
    /// <para/><b>What was wrong.</b> A solo start's first neighbours are tribal peoples whose goodwill only ever drifts
    /// up (<see cref="Faction.FactionTick"/> pulls it toward <see cref="FactionDef.naturalColonyGoodwill"/>, 0~40), so
    /// none of them ever turned hostile and nobody raided the town until a reaver band emerged in the Medieval age.
    /// The Dec 11 playtest's builder, trader, rusher, militarist and hands-off styles saw no raid in 200 days, and a
    /// blind reviewer found that doing nothing did as well as playing.
    ///
    /// <para/><b>The rule now, from history.</b> No farming village lived for generations beside neighbours whose
    /// goodwill only rose. Neolithic and Bronze Age neighbours fought over grazing, hunting grounds, water and cattle:
    /// the Talheim and Schöneck-Kilianstädten mass graves are neighbours' killings, the cattle raid is the oldest story
    /// in Irish and Greek tradition, and the Anglo-Scottish border reivers raided peoples their crowns were not at war
    /// with. What kept neighbours at peace was contact: markets, gifts, marriages, feasts, and, on the Border, the
    /// wardens' Days of Truce where complaints were heard and paid for. So:
    /// <list type="bullet">
    /// <item><b>Who.</b> The player's people and every civilization within <see cref="FrictionReachDays"/> of one of
    /// its towns, by the caravan reckoning raids use (<see cref="RaidReach.TryTravelDays"/>): full within
    /// <see cref="FullFrictionDays"/>, fading to none at the edge. Far peoples feel none. A permanent enemy is already
    /// an enemy; a people at war is past quarrelling.</item>
    /// <item><b>How much.</b> <see cref="BaseDailyFriction"/> goodwill a day, times closeness, times how crowded the
    /// land between them is (<see cref="Crowding"/>: the more people, herds and fields on both sides, the more they
    /// meet), times how much their ways of life overlap (<see cref="Overlap"/>: fixed per pair, so two herding peoples
    /// on the same grass quarrel more than herders beside fishers, and not every neighbour sours).</item>
    /// <item><b>What calms it.</b> Contact (<see cref="Calm"/>): an alliance ends it, a non-aggression pact or a truce
    /// cuts it to a quarter (the Days of Truce), a trade agreement halves it, and any trade or gift stops it for
    /// <see cref="ContactGraceDays"/> and lets it come back only over <see cref="ContactFadeDays"/> more. A town that
    /// trades with every caravan that comes keeps the peace; one that never does, does not.</item>
    /// <item><b>What the player sees.</b> Two letters at most on a slide (<see cref="WarnGoodwill"/>,
    /// <see cref="LastWarnGoodwill"/>), each saying what is going wrong, how many days it is from open enmity, and what
    /// would stop it. The second offers to pay for the harm done when the stores can bear it
    /// (<see cref="QuestPart_BorderCompensation"/>: the wergild of Germanic law, the éraic of Irish law), through the
    /// gift machinery that already moves goods and goodwill.</item>
    /// <item><b>And then.</b> At <see cref="HostileGoodwill"/> the existing raid machinery takes over, and the raid
    /// letter says why (<see cref="GrievanceKind.BorderQuarrels"/>).</item>
    /// </list>
    ///
    /// <para/><b>Across the eras.</b> The pressure is land shared on foot, so it is strongest while a town's neighbours
    /// are a few days' walk away: from the first age to the Medieval march. The wording follows the age (herders and
    /// hunters, then shepherds and woodcutters, then fences and mill-races). The levers grow with the eras: caravans
    /// and gifts from the start, pacts and trade agreements as diplomacy opens up.
    ///
    /// <para/><b>Only the player's relations.</b> Civilizations of the world have no drift and record no trade or gifts
    /// with each other, so friction between them would only ever fall, and every close pair would end at war. Until
    /// those relations have something that keeps them up, they feel none.
    ///
    /// <para/>Every number here is SimWorld's own (RimWorld has nothing like it: its goodwill never sours on its own).
    /// <c>BorderFrictionTests</c> pins the behaviour as bands and trends: a close, untended neighbour sours in a band
    /// of days; contact holds it; far peoples feel nothing.
    /// </summary>
    public static class BorderFriction
    {
        /// <summary>The reason a goodwill loss from friction carries, which <see cref="Grievances"/> names.</summary>
        public const string Reason = "BorderFriction";

        /// <summary>How often friction is reckoned: daily.</summary>
        public const int CheckIntervalTicks = GenDate.TicksPerDay;

        /// <summary>
        /// Goodwill a day a close neighbour of a founding band's size, whose way of life overlaps ours an average
        /// amount, loses with us while nobody keeps in touch: one and a half points. Set against the tribal peoples'
        /// own upward drift of half a point a day (<c>Factions.xml</c> <c>goodwillDailyGain</c>), it leaves an untended
        /// neighbour souring by about a point a day, so one met at the usual starting goodwill (-30 to 30) turns hostile
        /// some 60 to 150 days after it settles: within the first age or two, with the warnings weeks ahead. A
        /// neighbour whose way of life overlaps ours little barely outruns the drift and sours over years, not
        /// months, unless both peoples grow. SimWorld's own number; the tests pin the band of days, not this literal.
        /// </summary>
        public const float BaseDailyFriction = 1.5f;

        /// <summary>Within this many days' travel the two peoples share the same land: full friction. A day's walk is
        /// as far as herds graze from a village and back.</summary>
        public const float FullFrictionDays = 1f;

        /// <summary>Beyond this many days' travel their herds and hunters never meet: no friction. The same six days a
        /// Neolithic war party marches (<see cref="RaidReach.NeolithicMaxTravelDays"/>), so a people too far to quarrel
        /// with us is also too far to raid us.</summary>
        public const float FrictionReachDays = RaidReach.NeolithicMaxTravelDays;

        /// <summary>The people on each side at which <see cref="Crowding"/> is one: about a founding band
        /// (<see cref="World.SettlementTuning.FoundingBandRange"/>, 20 to 40).</summary>
        public const float ReferencePopulation = 30f;

        /// <summary>The most crowding counts for, so two great towns are not driven to war in a week.</summary>
        public const float MaxCrowding = 2f;

        /// <summary>The least and most a pair's ways of life overlap (<see cref="Overlap"/>).</summary>
        public const float MinOverlap = 0.5f;

        /// <summary>See <see cref="MinOverlap"/>.</summary>
        public const float MaxOverlap = 1.5f;

        /// <summary>What a non-aggression pact or a truce leaves of the friction: a quarter. On the Anglo-Scottish
        /// border the wardens' Days of Truce heard complaints and made the guilty pay, and the reiving went on, less.</summary>
        public const float PactFactor = 0.25f;

        /// <summary>What a trade agreement leaves of the friction: half. Regular markets are regular meetings.</summary>
        public const float TradeAgreementFactor = 0.5f;

        /// <summary>Days after a trade or a gift with no friction at all.</summary>
        public const float ContactGraceDays = 10f;

        /// <summary>Days over which friction comes back to full after <see cref="ContactGraceDays"/>. A caravan comes
        /// every month or so; a town that trades with each one is never far from its last contact.</summary>
        public const float ContactFadeDays = 30f;

        /// <summary>Goodwill at which falling relations turn hostile (<see cref="Faction.KindFromGoodwill"/>'s line).</summary>
        public const int HostileGoodwill = Faction.HostileGoodwill;

        /// <summary>The first warning, on a slide toward enmity.</summary>
        public const int WarnGoodwill = -35;

        /// <summary>The last warning, with an offer to pay for the harm when the stores can bear one.</summary>
        public const int LastWarnGoodwill = -60;

        /// <summary>How far past a warning relations must recover before a later slide is warned again.</summary>
        public const int RewarnMargin = 15;

        /// <summary>The share of what the stores could hand over that paying for the harm costs: about a seventh,
        /// half again the tenth a tribute asks (<see cref="TributeBurden.BearableShare"/>), because it buys back
        /// goodwill rather than a season's respite.</summary>
        public const float CompensationShare = 0.15f;

        /// <summary>The least an offer to pay for the harm asks, in silver's worth.</summary>
        public const int MinCompensation = 40;

        /// <summary>The most it asks: what buys back 25 goodwill as a gift (<see cref="TradeTrustTuning.GiftValuePerGoodwill"/>).</summary>
        public const int MaxCompensation = (int)(25 * TradeTrustTuning.GiftValuePerGoodwill);

        /// <summary><see cref="BorderFrictionRecord.warned"/> once the slide has reached open enmity and the chronicle
        /// has said so.</summary>
        public const int EnmityNoted = 3;

        /// <summary>At most one offer to pay for the harm per neighbour in this many days.</summary>
        public const int CompensationCooldownDays = 30;

        /// <summary>
        /// How many neighbours a town quarrels with at once, a people already at war with it (other than a permanent
        /// enemy) taking a place. A village's border trouble is with the one or two peoples whose grazing and water
        /// it actually shares, not with every people within a day's walk: the reivers' feuds ran along one border, and
        /// a Neolithic valley's quarrels were with the next valley. Before this every close people soured at once,
        /// and in a populated world a town left alone ended at war with the whole region, its wanderers gone and its
        /// growth halved (seed 102: 44 people and the Industrial age before, 22 and Medieval after). The places go to
        /// the quarrels already running, then to the nearest; ties by name, so the choice is draw-free.
        /// </summary>
        public const int MaxQuarrels = 2;

        /// <summary>Call once per game tick (from <see cref="FactionManager.FactionManagerTick"/>, before the world's
        /// own diplomacy). Acts once a day, and only once a world exists with the player's people settled in it.</summary>
        public static void Tick(FactionManager manager)
        {
            if (manager == null) throw new ArgumentNullException(nameof(manager));
            int now = Find.TickManager.TicksGame;
            if (now <= 0 || now % CheckIntervalTicks != 0) return;
            CoreWorld? world = Find.World;
            Faction? player = manager.OfPlayer;
            if (world == null || player == null || player.IsPermanentEnemy) return;
            List<CoreSettlement> ours = SettlementsOf(player, world);
            if (ours.Count == 0) return;

            IReadOnlyList<Faction> all = manager.AllFactionsListForReading;
            var quarrels = new List<(Faction them, BorderFrictionReading reading)>();
            int wars = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Faction them = all[i];
                if (OccupiesAQuarrel(player, them)) wars++;
                if (!Eligible(player, them)) continue;
                BorderFrictionReading? reading = Read(player, them, world, ours);
                if (reading == null || reading.Value.DailyFall <= 0f)
                {
                    BorderFrictionRecord? quiet = player.RelationWith(them, allowNull: true)?.border;
                    if (quiet != null) Recover(quiet, player.GoodwillWith(them), them.HostileTo(player));
                    continue;
                }
                quarrels.Add((them, reading.Value));
            }

            quarrels.Sort((a, b) => QuarrelOrder(player, a.them, a.reading, b.them, b.reading));
            int places = Math.Max(0, MaxQuarrels - wars);
            for (int i = 0; i < quarrels.Count; i++)
            {
                (Faction them, BorderFrictionReading reading) = quarrels[i];
                FactionRelation rel = player.GetOrAddRelation(them);
                if (i < places) Apply(player, them, rel, reading);
                else if (rel.border != null) Recover(rel.border, player.GoodwillWith(them), them.HostileTo(player));
            }
        }

        /// <summary>A people at war with <paramref name="player"/> that is not its permanent enemy: that war is one of
        /// the town's quarrels (<see cref="MaxQuarrels"/>).</summary>
        private static bool OccupiesAQuarrel(Faction player, Faction them)
        {
            if (them == null || ReferenceEquals(player, them) || them.def.isPlayer || them.defeated) return false;
            return !them.IsPermanentEnemy && them.WarWith(player);
        }

        /// <summary>Quarrels already under way first (at or past the first warning), then the nearest, then the most
        /// soured, then by name.</summary>
        private static int QuarrelOrder(Faction player, Faction a, BorderFrictionReading ra, Faction b, BorderFrictionReading rb)
        {
            int ga = player.GoodwillWith(a), gb = player.GoodwillWith(b);
            int runningA = ga <= WarnGoodwill ? 0 : 1, runningB = gb <= WarnGoodwill ? 0 : 1;
            if (runningA != runningB) return runningA.CompareTo(runningB);
            float da = ra.TravelDays < 0f ? 0f : ra.TravelDays, db = rb.TravelDays < 0f ? 0f : rb.TravelDays;
            if (da != db) return da.CompareTo(db);
            if (ga != gb) return ga.CompareTo(gb);
            return string.CompareOrdinal(a.loadID, b.loadID);
        }

        /// <summary>Whether <paramref name="them"/> can quarrel with <paramref name="player"/> at all: another living,
        /// visible people that is neither a permanent enemy nor already at war with us.</summary>
        public static bool Eligible(Faction player, Faction them)
        {
            if (player == null || them == null || ReferenceEquals(player, them)) return false;
            if (them.def.isPlayer || them.defeated || them.def.hidden || !them.def.humanlikeFaction) return false;
            if (them.IsPermanentEnemy || player.IsPermanentEnemy) return false;
            return !them.WarWith(player);
        }

        /// <summary>
        /// How the land between <paramref name="player"/>'s towns and <paramref name="them"/> stands today, or null when
        /// <paramref name="them"/> holds no town (nothing to quarrel over). Read-only and draw-free.
        /// </summary>
        public static BorderFrictionReading? Read(Faction player, Faction them, CoreWorld world)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (world == null) throw new ArgumentNullException(nameof(world));
            return Read(player, them, world, SettlementsOf(player, world));
        }

        private static BorderFrictionReading? Read(Faction player, Faction them, CoreWorld world, List<CoreSettlement> ours)
        {
            if (them == null) throw new ArgumentNullException(nameof(them));
            if (ours.Count == 0 || SettlementsOf(them, world).Count == 0) return null;

            float days = float.PositiveInfinity;
            bool measured = false;
            for (int i = 0; i < ours.Count; i++)
            {
                if (!RaidReach.TryTravelDays(them, ours[i].tile, out float d)) continue;
                measured = true;
                if (d < days) days = d;
            }
            // No grid to measure on (a test pose): the two are neighbours, as RaidReach also reads it.
            if (!measured) days = 0f;

            int now = Find.TickManager.TicksGame;
            float closeness = Closeness(days);
            float crowding = Crowding(DiplomacyAI.StrengthOf(player, world), DiplomacyAI.StrengthOf(them, world));
            float overlap = Overlap(player, them);
            float calm = Calm(player, them, now);
            float fall = BaseDailyFriction * closeness * crowding * overlap * calm;
            float drift = DriftTowardFriendship(player, them);
            return new BorderFrictionReading(measured ? days : -1f, closeness, crowding, overlap, calm, fall, drift);
        }

        /// <summary>One where the two live within <see cref="FullFrictionDays"/>, none at or past
        /// <see cref="FrictionReachDays"/>, straight between.</summary>
        public static float Closeness(float days)
        {
            if (float.IsNaN(days) || days >= FrictionReachDays) return 0f;
            if (days <= FullFrictionDays) return 1f;
            return (FrictionReachDays - days) / (FrictionReachDays - FullFrictionDays);
        }

        /// <summary>How crowded the land between them is: the geometric mean of the two peoples over
        /// <see cref="ReferencePopulation"/>, held to <see cref="MaxCrowding"/>. Zero when either side is empty.</summary>
        public static float Crowding(int ourPeople, int theirPeople)
        {
            if (ourPeople <= 0 || theirPeople <= 0) return 0f;
            float c = (float)Math.Sqrt((double)ourPeople * theirPeople) / ReferencePopulation;
            return Math.Min(MaxCrowding, c);
        }

        /// <summary>
        /// How much the two peoples' ways of life overlap, between <see cref="MinOverlap"/> and <see cref="MaxOverlap"/>:
        /// fixed for the pair (hashed from both load ids, so the same in every run of a seed and across a save) and drawn
        /// from no random stream. Two herding peoples on the same grass quarrel more than herders beside fishers; this
        /// port does not model what each people lives on, so the pair's fortune stands in for it.
        /// </summary>
        public static float Overlap(Faction player, Faction them)
        {
            int hash = SimWorld.World.GenText.StableStringHash(player.loadID + "|BorderOverlap|" + them.loadID);
            float unit = (uint)hash % 10000u / 10000f;
            return MinOverlap + (MaxOverlap - MinOverlap) * unit;
        }

        /// <summary>What contact leaves of the friction, from 0 (none) to 1 (none of it calmed): see the class doc.</summary>
        public static float Calm(Faction player, Faction them, int now)
        {
            if (AllianceObligation.Allied(player, them)) return 0f;
            float calm = 1f;
            if (them.InTruceWith(player) || them.HasNonAggressionPactWith(player) || player.HasNonAggressionPactWith(them))
            {
                calm *= PactFactor;
            }
            if (player.HasActiveTreaty(them, d => d.tradeAccess)) calm *= TradeAgreementFactor;
            int last = LastContactTick(player, them);
            if (last >= 0) calm *= ContactFactor((now - last) / (float)GenDate.TicksPerDay);
            return calm;
        }

        /// <summary>What a trade or gift <paramref name="daysSince"/> days ago leaves of the friction.</summary>
        public static float ContactFactor(float daysSince)
        {
            if (daysSince <= ContactGraceDays) return 0f;
            return Math.Min(1f, (daysSince - ContactGraceDays) / ContactFadeDays);
        }

        /// <summary>The tick of the player's last trade or gift with <paramref name="them"/>, or -1: read off the
        /// records trade and gifts already keep (<see cref="FactionRelation.tradeTrustDay"/>,
        /// <see cref="FactionRelation.lastGiftTick"/>).</summary>
        public static int LastContactTick(Faction player, Faction them)
        {
            FactionRelation? rel = player.RelationWith(them, allowNull: true);
            if (rel == null) return -1;
            int traded = rel.tradeTrustDay >= 0 ? rel.tradeTrustDay * TradeTrustTuning.TradeDayTicks : -1;
            return Math.Max(traded, rel.lastGiftTick);
        }

        /// <summary>The goodwill a day <paramref name="them"/>'s own natural drift moves the relation by, from where it
        /// stands (<see cref="Faction.FactionTick"/>): up while below their natural level, down while above it, none at
        /// war or at the level.</summary>
        public static float DriftTowardFriendship(Faction player, Faction them)
        {
            float target = them.def.naturalColonyGoodwill.Average;
            float diff = target - them.GoodwillWith(player);
            if (diff > 0.5f) return them.WarWith(player) ? 0f : them.def.goodwillDailyGain;
            if (diff < -0.5f) return -them.def.goodwillDailyFall;
            return 0f;
        }

        /// <summary>Whole days until relations at <paramref name="goodwill"/>, falling <paramref name="netFall"/> a day,
        /// reach <see cref="HostileGoodwill"/>; -1 when they are not falling.</summary>
        public static int DaysToHostile(int goodwill, float netFall)
        {
            if (netFall <= 0f) return -1;
            if (goodwill <= HostileGoodwill) return 0;
            return (int)Math.Ceiling((goodwill - HostileGoodwill) / netFall);
        }

        // ---- applying a day's friction ----

        private static void Apply(Faction player, Faction them, FactionRelation rel, BorderFrictionReading reading)
        {
            BorderFrictionRecord rec = rel.border ??= new BorderFrictionRecord();
            rec.carry += reading.DailyFall * CheckIntervalTicks / GenDate.TicksPerDay;
            int step = (int)rec.carry;
            if (step > 0)
            {
                rec.carry -= step;
                // Quarrels over grazing make enemies, not wars of extermination: friction takes relations to the line
                // where raiding starts and no further. Below it, what happens is the raids' and the wars' own doing
                // (the blood they leave, a war declared); before this a neighbour left alone slid on to -100 and the
                // stronger side, judging us weak, went to war, which a town that never sues for peace never left.
                int room = player.GoodwillWith(them) - HostileGoodwill;
                if (room < step) step = Math.Max(0, room);
                if (step > 0)
                    player.TryAffectGoodwillWith(them, -step, canSendMessage: false, canSendHostilityLetter: false, reason: Reason);
            }

            int goodwill = player.GoodwillWith(them);
            Recover(rec, goodwill, them.HostileTo(player));
            if (rec.warned < EnmityNoted && them.HostileTo(player))
            {
                // Once per slide: a relation sitting on the line flickers across it as the day's friction and the
                // drift take turns, and the chronicle should say it once.
                rec.warned = EnmityNoted;
                Find.Storyteller?.RecordChronicle("Feud: the quarrels with " + them.name
                    + " over the land between us have turned to open enmity.");
            }
            if (reading.NetFall <= 0f || goodwill <= HostileGoodwill) return;
            if (rec.warned < 2 && goodwill <= LastWarnGoodwill)
            {
                rec.warned = 2;
                LastWarning(player, them, rec, reading, goodwill);
            }
            else if (rec.warned < 1 && goodwill <= WarnGoodwill)
            {
                rec.warned = 1;
                FirstWarning(player, them, reading, goodwill);
            }
        }

        /// <summary>Lets a warning be given again once relations have climbed back past it by
        /// <see cref="RewarnMargin"/>. Open enmity is only behind us once they are no longer hostile: a hostile people
        /// stays hostile until goodwill is back to 0 (<see cref="Faction.KindAfterGoodwillChange"/>), and a feud still
        /// running must not be announced as newly begun each time goodwill wanders above the line.</summary>
        private static void Recover(BorderFrictionRecord rec, int goodwill, bool hostile)
        {
            if (rec.warned >= EnmityNoted && !hostile && goodwill > HostileGoodwill + RewarnMargin) rec.warned = 2;
            if (rec.warned >= 2 && goodwill > LastWarnGoodwill + RewarnMargin) rec.warned = 1;
            if (rec.warned >= 1 && goodwill > WarnGoodwill + RewarnMargin) rec.warned = 0;
        }

        // ---- letters ----

        /// <summary>The label of the first warning; the last is <see cref="LastWarningLabel"/>.</summary>
        public static string FirstWarningLabel(Faction them) => "Bad blood with " + them.name;

        /// <summary>The label of the last warning, with or without an offer to pay for the harm.</summary>
        public static string LastWarningLabel(Faction them) => "Feud brewing with " + them.name;

        private static void FirstWarning(Faction player, Faction them, BorderFrictionReading reading, int goodwill)
        {
            string text = Situation(player, them, reading, goodwill)
                + " Neighbours kept the peace by keeping in touch: trade with their caravans when they come, send them"
                + " gifts, or seek a non-aggression pact.";
            Find.LetterStack?.ReceiveLetter(FirstWarningLabel(them), text, LetterDefOf.NegativeEvent);
            Find.Storyteller?.RecordChronicle("Bad blood: quarrels with " + them.name + " over the land between us.");
        }

        private static void LastWarning(Faction player, Faction them, BorderFrictionRecord rec, BorderFrictionReading reading, int goodwill)
        {
            int now = Find.TickManager.TicksGame;
            bool offerDue = rec.lastOfferTick < 0 || now - rec.lastOfferTick >= CompensationCooldownDays * GenDate.TicksPerDay;
            CoreSettlement? treasury = QuestCivilization.TreasuryOf(QuestCivilization.Current);
            int price = CompensationFor(treasury);
            if (offerDue && price > 0 && !BorderCompensationTerms.AnyOpenOffer(them))
            {
                rec.lastOfferTick = now;
                QuestPart_BorderCompensation.Offer(player, them, price, Situation(player, them, reading, goodwill)
                    + " Between neighbours, harm like this was paid for before it became a feud.",
                    DaysToHostile(goodwill, reading.NetFall));
                return;
            }
            string text = Situation(player, them, reading, goodwill)
                + " Trade with their caravans, gifts, or a non-aggression pact would still keep the peace.";
            Find.LetterStack?.ReceiveLetter(LastWarningLabel(them), text, LetterDefOf.NegativeEvent);
        }

        /// <summary>What paying for the harm would ask of <paramref name="treasury"/>: <see cref="CompensationShare"/> of
        /// what it could hand over, rounded to tens, between <see cref="MinCompensation"/> and
        /// <see cref="MaxCompensation"/>. 0 when the stores could not cover even the least.</summary>
        public static int CompensationFor(CoreSettlement? treasury)
        {
            float payable = TributeBurden.PayableValue(treasury);
            float raw = Math.Max(MinCompensation, Math.Min(MaxCompensation, payable * CompensationShare));
            int price = (int)(Math.Round(raw / 10.0, MidpointRounding.AwayFromZero) * 10);
            return payable >= price ? price : 0;
        }

        /// <summary>
        /// The situation in plain words: what the quarrels are, how far apart the two peoples live, where goodwill
        /// stands, how fast it falls and how many days that leaves before open enmity.
        /// </summary>
        public static string Situation(Faction player, Faction them, BorderFrictionReading reading, int goodwill)
        {
            CoreWorld? world = Find.World;
            int ours = world == null ? 0 : DiplomacyAI.StrengthOf(player, world);
            int theirs = world == null ? 0 : DiplomacyAI.StrengthOf(them, world);
            int days = DaysToHostile(goodwill, reading.NetFall);
            string when = days < 0
                ? "For now their own goodwill holds it"
                : "At this rate they will count us enemies in about " + DaysWord(days) + ", and a people that counts you"
                  + " enemies raids: cattle, fields and people";
            return Quarrel(them, reading.TravelDays) + ". With " + Num(ours) + " of ours and " + Num(theirs) + " of theirs on"
                + " the land, they meet more often every season. " + them.name + " hold us at " + Num(goodwill)
                + " goodwill now, falling by about " + reading.NetFall.ToString("0.0", CultureInfo.InvariantCulture)
                + " a day. " + when + ".";
        }

        /// <summary>What the quarrels are, worded for the age, and how far apart the two peoples live.</summary>
        private static string Quarrel(Faction them, float travelDays)
        {
            TechLevel age = Find.ResearchManager?.CurrentEra?.techLevel ?? TechLevel.Neolithic;
            TechLevel theirs = FactionAdvancement.TechLevelOf(them);
            if (theirs < age) age = theirs;
            string apart = travelDays < 0f ? ""
                : travelDays < 1f ? ", less than a day's walk away,"
                : travelDays < 1.5f ? ", about a day's walk away,"
                : ", about " + Num((int)Math.Round(travelDays)) + " days' walk away,";
            if (age <= TechLevel.Neolithic)
            {
                return "Our herders and hunters keep meeting those of " + them.name + apart + " on the same grazing and game"
                    + " trails, and the meetings have turned to quarrels: a strayed cow kept, a beating at the water hole";
            }
            if (age <= TechLevel.Medieval)
            {
                return "Our shepherds and woodcutters keep crossing those of " + them.name + apart + " on the pasture and"
                    + " woods between both lands, and the crossings have turned to quarrels: sheep driven off, a hut burned,"
                    + " a man beaten";
            }
            return "Our people and those of " + them.name + apart + " keep running into each other over land, water and"
                + " roads along the border, and the disputes are turning ugly: fences cut, a mill-race turned, fights at market";
        }

        private static string DaysWord(int days) => days == 1 ? "a day" : Num(days) + " days";

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        private static List<CoreSettlement> SettlementsOf(Faction faction, CoreWorld world)
        {
            var list = new List<CoreSettlement>();
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ReferenceEquals(s.faction, faction)) list.Add(s);
            }
            return list;
        }
    }

    /// <summary>One day's reading of the friction between the player's people and a neighbour
    /// (<see cref="BorderFriction.Read(Faction, Faction, SimWorld.World.World)"/>). Values only.</summary>
    public readonly struct BorderFrictionReading
    {
        public BorderFrictionReading(float travelDays, float closeness, float crowding, float overlap, float calm, float dailyFall, float drift)
        {
            TravelDays = travelDays;
            Closeness = closeness;
            Crowding = crowding;
            Overlap = overlap;
            Calm = calm;
            DailyFall = dailyFall;
            Drift = drift;
        }

        /// <summary>Days of travel between the nearest towns; -1 when there was nothing to measure on.</summary>
        public float TravelDays { get; }

        public float Closeness { get; }

        public float Crowding { get; }

        public float Overlap { get; }

        /// <summary>What contact leaves of the friction (<see cref="BorderFriction.Calm"/>).</summary>
        public float Calm { get; }

        /// <summary>Goodwill a day the quarrels wear away.</summary>
        public float DailyFall { get; }

        /// <summary>Goodwill a day the neighbour's own drift moves the relation by, up positive.</summary>
        public float Drift { get; }

        /// <summary>How fast relations are actually falling: the friction less the drift. Not falling at or below 0.</summary>
        public float NetFall => DailyFall - Drift;
    }
}
