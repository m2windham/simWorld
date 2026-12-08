using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Work;
using SimWorld.World;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Director
{
    /// <summary>
    /// A town sends a war party at a raiders' camp (backlog 72, deferred from 68).
    ///
    /// <para/><b>What was missing.</b> Since <see cref="WarBand"/> a town could drive a band off by beating its
    /// raids until the camp was bled too small to hold, and that was the only way. History had another, and it was
    /// the commoner end of a raiding problem: the frontier went and burned the camp. RimWorld has no such thing in
    /// the abstract (its caravans can walk to a settlement and fight on its generated map, which this port does not
    /// do off-screen), so the shape here is this port's own, and every number below is too; the tests pin the
    /// behaviour (a strong party breaks a small camp, a weak one against a big camp loses more than it kills, losses
    /// fall on both sides), never the literals.
    ///
    /// <para/><b>The history it follows.</b> A punitive column mustered the able men of the frontier, marched on
    /// what it carried, fell on the camp and came home. In 1756 John Armstrong's three hundred Pennsylvania
    /// provincials marched on the Lenape town of Kittanning, the base of the raids on the Pennsylvania frontier,
    /// burned it and came home with about seventeen dead; its people moved away west and the raids from there
    /// slackened. Rome answered raids across the Rhine and the Han answered the Xiongnu the same way, at larger
    /// scale. And a column could be beaten off: Harmar's in 1790 lost some two hundred men to Little Turtle's
    /// confederacy and came home having burned empty villages. So:
    /// <list type="bullet">
    /// <item><b>Muster</b> (<see cref="AbleFighters"/>): the town's own people who can fight, as a militia law
    /// counted them (the Statute of Winchester's "every man between fifteen and sixty"): of fighting age
    /// (<see cref="MinFightingAge"/> to <see cref="MaxFightingAge"/>), not downed, not incapable of violence, not
    /// held prisoner, not already away. Best fighters first (<see cref="SettlementRaidResolver.FighterStrengthOf"/>,
    /// the same reading a raid's muster makes of them at home), no roll.</item>
    /// <item><b>March</b>: by the caravan reckoning every raid already uses
    /// (<see cref="RaidReach.TryTravelDaysBetween"/>), no farther than our own war parties go
    /// (<see cref="RaidReach.MaxTravelDays"/>), and carrying food for the round trip out of the town's granary
    /// (<see cref="NutritionPerHeadPerDay"/>). The party is away for all of it: suspended (needs frozen, the
    /// <see cref="Pawn.Suspended"/> RimWorld gives a caravan's pawns), off the map, eating none of the town's food,
    /// and neither working nor defending the town if it is raided meanwhile. They stay citizens throughout, so the
    /// town's head count does not move until somebody dies.</item>
    /// <item><b>Fight</b> (<see cref="StrikeParty"/> on arrival): the party's strength against the camp's fighting
    /// men (<see cref="FightingMenAt"/>, <see cref="WarBand.FieldableShare"/> of the camp) at a home-ground
    /// advantage (<see cref="HomeGroundAdvantage"/>). Who carries it is one roll on a seeded stream, at
    /// strength squared over the sum of the squares (<see cref="WinChance"/>, Lanchester's square law of 1916): an
    /// even fight is a coin toss, and a party half the camp's strength wins one time in five, not one in three. A
    /// hungry column fights worse (<see cref="UnfedStrengthFactor"/>). Losses fall both ways and scale with the
    /// enemy's strength, by the same fractions a raid uses (<see cref="RaidResolutionTuning.LoserLossFraction"/> and
    /// <see cref="RaidResolutionTuning.WinnerLossFraction"/>); a beaten column falls back and loses at most
    /// <see cref="BeatenColumnMaxLossShare"/> of itself.</item>
    /// <item><b>What it does to the band</b>: its dead come off its count (<see cref="WarBand.TakeLosses"/>). A
    /// party that carries the fight burns the camp and the band scatters (<see cref="WarBand.Abandon"/>), and no
    /// more raids come from there; a camp left below <see cref="WarBand.MinViableBand"/> breaks up whoever won. A
    /// band struck is not made friendlier: a truce it was paid for is broken, and a people that is not a permanent
    /// enemy loses goodwill (<see cref="GoodwillImpact"/>).</item>
    /// <item><b>Return</b>: the survivors come home after the march back, some of them wounded
    /// (<see cref="WoundedPerDeath"/>, field-dressed), and the player is told in a letter; the fight itself goes
    /// in the chronicle.</item>
    /// </list>
    ///
    /// <para/><b>What is refused: only the impossible</b> (<see cref="Refusal(CoreSettlement, CoreSettlement, Faction)"/>):
    /// a camp that is ours or not hostile, a non-aggression pact that forbids it, a camp out of reach, a town that
    /// already has a party out or nobody fit to fight, and a party of more than it has. A small party against a big
    /// band is never refused. That is the player's call to make and regret.
    /// </summary>
    public static class PunitiveStrike
    {
        /// <summary>The youngest who musters: <see cref="WarBand"/>'s own fighting age.</summary>
        public const int MinFightingAge = 16;

        /// <summary>The oldest who musters: the Statute of Winchester's sixty. Older men were not called.</summary>
        public const int MaxFightingAge = 60;

        /// <summary>The camp's men fight on their own ground, with their families behind them: their strength is
        /// counted this much higher. This port's own number; tests pin that it favours the camp, not its size.</summary>
        public const float HomeGroundAdvantage = 1.25f;

        /// <summary>Strength is raised to this power before the two sides are compared: Lanchester's square law,
        /// the larger force's advantage compounding because more of it can fight at once.</summary>
        public const float StrengthExponent = 2f;

        /// <summary>What one marcher eats in a day: RimWorld's base food fall (<see cref="Need_Food.BaseFoodFallPerTick"/>)
        /// over a day, 1.6 nutrition.</summary>
        public const float NutritionPerHeadPerDay = Need_Food.BaseFoodFallPerTick * GenDate.TicksPerDay;

        /// <summary>A column that marched with no food fights at this share of its strength; a fully provisioned one at
        /// all of it, and between in proportion. This port's own number.</summary>
        public const float UnfedStrengthFactor = 0.6f;

        /// <summary>A beaten column falls back rather than dying where it stands: it loses at most this share of
        /// itself (at least one). Harmar's 1790 column lost about one man in seven; St Clair's the next year more
        /// than half. This port's own bound.</summary>
        public const float BeatenColumnMaxLossShare = 0.5f;

        /// <summary>For every one of ours killed, this many of the survivors come home wounded. Pre-modern and
        /// gunpowder battles ran two to four wounded per dead; field-dressed and walked home, two. This port's own.</summary>
        public const int WoundedPerDeath = 2;

        /// <summary>The cut a wounded survivor carries home, before it was dressed on the march.</summary>
        public static readonly FloatRange WoundDamage = new FloatRange(3f, 8f);

        /// <summary>How well a wound was dressed in the field: a poor tend, but a tend, so it does not bleed.</summary>
        public const float FieldDressingQuality = 0.3f;

        /// <summary>Goodwill a people loses with us when we strike one of its camps, unless it is a permanent enemy
        /// already at the floor. This port's own number: enough to keep any people hostile that was hostile.</summary>
        public const int GoodwillImpact = -50;

        /// <summary>The march, in days, when there is no world grid to measure it on (a test pose).</summary>
        public const float UnmeasuredMarchDays = 1f;

        // ---- muster ----

        /// <summary>Whether <paramref name="pawn"/> would be called out of <paramref name="town"/> for a war party now.</summary>
        public static bool IsAbleFighter(CoreSettlement town, Pawn pawn)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (pawn == null || pawn.Dead || pawn.Suspended || pawn.Downed) return false;
            if (!pawn.RaceProps.Humanlike) return false;
            if (town.faction != null && pawn.Faction != null && !ReferenceEquals(pawn.Faction, town.faction)) return false;
            if (PawnUtility.IsPrisoner(pawn)) return false;
            if (pawn.WorkTagIsDisabled(WorkTags.Violent)) return false;
            int age = pawn.ageTracker?.AgeBiologicalYears ?? 30;
            return age >= MinFightingAge && age <= MaxFightingAge;
        }

        /// <summary>Every one of <paramref name="town"/>'s people fit to fight, best fighter first: strength, then
        /// thing id. No roll, so the same town musters the same party.</summary>
        public static List<Pawn> AbleFighters(CoreSettlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            var able = new List<(Pawn Pawn, float Strength)>();
            IReadOnlyList<Pawn> citizens = town.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (IsAbleFighter(town, p)) able.Add((p, SettlementRaidResolver.FighterStrengthOf(p)));
            }
            able.Sort((a, b) =>
            {
                int byStrength = b.Strength.CompareTo(a.Strength);
                return byStrength != 0 ? byStrength : a.Pawn.thingIDNumber.CompareTo(b.Pawn.thingIDNumber);
            });
            var result = new List<Pawn>(able.Count);
            for (int i = 0; i < able.Count; i++) result.Add(able[i].Pawn);
            return result;
        }

        /// <summary>How many fighting men hold <paramref name="camp"/>: <see cref="WarBand.FieldableShare"/> of its
        /// people, at least one while it has any, and never more than its whole people could field.</summary>
        public static int FightingMenAt(CoreSettlement camp)
        {
            if (camp == null) throw new ArgumentNullException(nameof(camp));
            if (camp.TotalPopulation <= 0) return 0;
            int men = Math.Max(1, (int)(camp.TotalPopulation * WarBand.FieldableShare));
            if (camp.faction != null) men = Math.Min(men, WarBand.MaxFielded(camp.faction));
            return men;
        }

        // ---- reach ----

        /// <summary>Days of march from <paramref name="town"/> to <paramref name="camp"/> for <paramref name="ours"/>,
        /// over water as far as its tech carries it; infinite when no route exists, and
        /// <see cref="UnmeasuredMarchDays"/> when there is no grid to measure on.</summary>
        public static float MarchDays(CoreSettlement town, CoreSettlement camp, Faction ours)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (camp == null) throw new ArgumentNullException(nameof(camp));
            if (ours == null) throw new ArgumentNullException(nameof(ours));
            return RaidReach.TryTravelDaysBetween(town.tile, camp.tile, RaidReach.SeaReachOf(ours), out float days)
                ? days
                : UnmeasuredMarchDays;
        }

        // ---- who has a party out ----

        /// <summary>The party from the town on <paramref name="townTile"/> that is still away, or null.</summary>
        public static StrikeParty? PartyFrom(int townTile)
        {
            CoreWorld? world = Find.World;
            if (world == null) return null;
            List<WorldObject> objects = world.worldObjects;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i] is StrikeParty party && !party.Finished && party.FromTile == townTile) return party;
            }
            return null;
        }

        /// <summary>Every party still away, in the order they set out.</summary>
        public static List<StrikeParty> Underway()
        {
            var list = new List<StrikeParty>();
            CoreWorld? world = Find.World;
            if (world == null) return list;
            List<WorldObject> objects = world.worldObjects;
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i] is StrikeParty party && !party.Finished) list.Add(party);
            }
            return list;
        }

        /// <summary>Takes parties that have come home out of the world. Called from the write path only, never from
        /// inside a world tick (see <see cref="StrikeParty"/> on why).</summary>
        public static int PruneFinished()
        {
            CoreWorld? world = Find.World;
            if (world == null) return 0;
            int removed = 0;
            List<WorldObject> objects = world.worldObjects;
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i] is StrikeParty party && party.Finished)
                {
                    objects.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        // ---- refusals: only the impossible ----

        /// <summary>Whether <paramref name="camp"/>'s people are ones a war party may be sent against: hostile to
        /// <paramref name="ours"/> or at war with it.</summary>
        public static bool IsEnemyCamp(CoreSettlement camp, Faction ours)
        {
            Faction? theirs = camp?.faction;
            if (theirs == null || ours == null || ReferenceEquals(theirs, ours) || theirs.defeated) return false;
            return theirs.HostileTo(ours) || ours.WarWith(theirs);
        }

        /// <summary>
        /// Why <paramref name="town"/> cannot send a war party at <paramref name="camp"/> now, whatever its size, or
        /// null when it can. The one place both the command and the god view's option read the answer from, so the
        /// view never offers a strike the command refuses.
        /// </summary>
        public static string? Refusal(CoreSettlement town, CoreSettlement camp, Faction ours)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (camp == null) throw new ArgumentNullException(nameof(camp));
            if (ours == null) throw new ArgumentNullException(nameof(ours));

            if (!ReferenceEquals(town.faction, ours))
            {
                return town.name + " is not one of ours: its people are " + (town.faction?.name ?? "nobody's") + " to send.";
            }
            if (ReferenceEquals(camp.faction, ours))
            {
                return camp.name + " is one of ours. There is no band there to strike.";
            }
            if (!IsEnemyCamp(camp, ours))
            {
                return (camp.faction?.name ?? "Nobody") + " at " + camp.name
                    + " are not our enemies. A war party marches only on a people hostile to us or at war with us.";
            }
            Faction theirs = camp.faction!;
            if (ours.HasNonAggressionPactWith(theirs))
            {
                return "A non-aggression pact with " + theirs.name + " forbids striking them while it holds.";
            }

            float days = MarchDays(town, camp, ours);
            float reach = RaidReach.MaxTravelDays(ours);
            if (float.IsInfinity(days))
            {
                return "There is no way from " + town.name + " to " + camp.name + " that our people can travel.";
            }
            if (days > reach)
            {
                return camp.name + " is " + Days(days) + " days' march from " + town.name + ", and our war parties march "
                    + Days(reach) + " days at most.";
            }

            StrikeParty? away = PartyFrom(town.tile);
            if (away != null)
            {
                return "Fighters from " + town.name + " are already away, marching on " + away.CampName + ".";
            }
            if (AbleFighters(town).Count == 0)
            {
                return town.name + " has nobody fit to fight.";
            }
            return null;
        }

        /// <summary>
        /// <see cref="Refusal(CoreSettlement, CoreSettlement, Faction)"/>, then the two refusals that depend on the
        /// party's size: none at all, and more than the town has. Never how the party compares with the camp.
        /// </summary>
        public static string? Refusal(CoreSettlement town, CoreSettlement camp, Faction ours, int fighters)
        {
            string? refusal = Refusal(town, camp, ours);
            if (refusal != null) return refusal;
            if (fighters < 1) return "A war party needs at least one fighter.";
            int able = AbleFighters(town).Count;
            if (fighters > able)
            {
                return town.name + " has only " + Num(able) + " fit to fight, not " + Num(fighters) + ".";
            }
            return null;
        }

        // ---- launch ----

        /// <summary>
        /// Musters <paramref name="fighters"/> of <paramref name="town"/>'s best fighters, takes food for the round
        /// trip from its granary, and sets them marching on <paramref name="camp"/>. Throws when
        /// <see cref="Refusal(CoreSettlement, CoreSettlement, Faction, int)"/> would refuse: the caller asks first.
        /// </summary>
        public static StrikeParty Launch(CoreSettlement town, CoreSettlement camp, Faction ours, int fighters)
        {
            string? refusal = Refusal(town, camp, ours, fighters);
            if (refusal != null) throw new InvalidOperationException(refusal);
            CoreWorld world = Find.World ?? throw new InvalidOperationException("No world is running.");

            PruneFinished();

            List<Pawn> able = AbleFighters(town);
            var party = new List<Pawn>(fighters);
            for (int i = 0; i < fighters; i++)
            {
                Pawn p = able[i];
                LeaveTown(p);
                party.Add(p);
            }

            float days = MarchDays(town, camp, ours);
            float wanted = party.Count * NutritionPerHeadPerDay * days * 2f;
            float carried = TakeProvisions(town, wanted);
            float provisioned = wanted <= 0f ? 1f : Math.Min(1f, carried / wanted);

            int now = Find.TickManager.TicksGame;
            int marchTicks = Math.Max(1, (int)Math.Ceiling(days * GenDate.TicksPerDay));
            var strike = new StrikeParty(StrikeWorldObjectDefOf.StrikeParty, ours, town, camp, party, now,
                now + marchTicks, now + marchTicks * 2, provisioned);

            // At the front of the list, not the back: a party resolves its fight from inside World.WorldTick and may
            // take the camp out of the world as it does. Removing an object after the one ticking skips nothing;
            // removing one before it would cost the next object its tick (see Economy.TraderCaravan's doc).
            world.worldObjects.Insert(0, strike);
            Find.Storyteller.raidGrievances.Notify_StrikeLaunched(town.tile, now);
            return strike;
        }

        private static void LeaveTown(Pawn p)
        {
            if (p.Spawned)
            {
                p.jobs?.EndCurrentJob(AI.JobCondition.InterruptForced, startNewJob: false);
                if (p.carryTracker?.CarriedThing != null) p.carryTracker.TryDropCarriedThing(p.Position, out _);
                p.Map?.reservationManager.ReleaseAllClaimedBy(p);
                p.DeSpawn();
            }
            p.Suspended = true;
        }

        /// <summary>Takes up to <paramref name="wanted"/> nutrition from the town's granary ledger, best food first
        /// (<see cref="SettlementLarder.BestStoredFood"/>), and returns how much it carried. Nothing is refused for
        /// want of it: a column with no food still marches, and fights the worse.</summary>
        private static float TakeProvisions(CoreSettlement town, float wanted)
        {
            float carried = 0f;
            int guard = 64;
            while (carried < wanted && guard-- > 0)
            {
                ThingDef? food = SettlementLarder.BestStoredFood(town);
                if (food?.ingestible == null || food.ingestible.nutrition <= 0f) break;
                int have = town.StoreCountOf(food);
                if (have <= 0) break;
                int units = Math.Min(have, (int)Math.Ceiling((wanted - carried) / food.ingestible.nutrition));
                if (units <= 0) break;
                town.AddStore(food, -units);
                carried += units * food.ingestible.nutrition;
            }
            return carried;
        }

        // ---- the fight ----

        /// <summary>The chance a party of <paramref name="party"/> strength carries the fight against a camp of
        /// <paramref name="camp"/> strength: the square law, so even is a coin toss and the stronger side's edge
        /// compounds. One when the camp has nobody to fight, zero when the party is nothing.</summary>
        public static float WinChance(float party, float camp)
        {
            if (camp <= 0f) return 1f;
            if (party <= 0f) return 0f;
            double p = Math.Pow(party, StrengthExponent);
            double c = Math.Pow(camp, StrengthExponent);
            return (float)(p / (p + c));
        }

        /// <summary>A party's strength in the field: each fighter's own (<see cref="SettlementRaidResolver.FighterStrengthOf"/>),
        /// at the share its provisions allow.</summary>
        public static float PartyStrength(IReadOnlyList<Pawn> fighters, float provisioned)
        {
            if (fighters == null) throw new ArgumentNullException(nameof(fighters));
            float strength = 0f;
            for (int i = 0; i < fighters.Count; i++)
            {
                if (fighters[i] != null && !fighters[i].Dead) strength += SettlementRaidResolver.FighterStrengthOf(fighters[i]);
            }
            float fed = Math.Max(0f, Math.Min(1f, provisioned));
            return strength * (UnfedStrengthFactor + (1f - UnfedStrengthFactor) * fed);
        }

        /// <summary>The camp's strength at home: its fighting men, each an ordinary armed man
        /// (<see cref="RaidResolutionTuning.DefaultDefenderCombatPower"/>), at <see cref="HomeGroundAdvantage"/>.</summary>
        public static float CampStrength(CoreSettlement camp) =>
            FightingMenAt(camp) * RaidResolutionTuning.DefaultDefenderCombatPower * HomeGroundAdvantage;

        /// <summary>Heads one side loses: the enemy's strength in armed men, times a fraction drawn from the loser's
        /// band or the winner's, at least one for the loser, at most <paramref name="cap"/>.</summary>
        internal static int Casualties(float enemyStrength, bool loser, int cap, RandomStream rand)
        {
            if (cap <= 0) return 0;
            float enemyMen = enemyStrength / RaidResolutionTuning.DefaultDefenderCombatPower;
            FloatRange band = loser ? RaidResolutionTuning.LoserLossFraction : RaidResolutionTuning.WinnerLossFraction;
            int deaths = (int)Math.Round(enemyMen * rand.Range(band), MidpointRounding.AwayFromZero);
            if (loser && deaths < 1) deaths = 1;
            return Math.Min(Math.Max(0, deaths), cap);
        }

        /// <summary>The most a column of <paramref name="heads"/> loses when it is beaten off.</summary>
        public static int BeatenColumnCap(int heads) => heads <= 0 ? 0 : Math.Max(1, (int)(heads * BeatenColumnMaxLossShare));

        internal static string Days(float days) =>
            days.ToString(days < 10f ? "0.#" : "0", CultureInfo.InvariantCulture);

        internal static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
