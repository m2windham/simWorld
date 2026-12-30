using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Thoughts;
using SimWorld.World;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Quests
{
    /// <summary>What becomes of a captive, and what has.</summary>
    public enum CaptiveFate
    {
        /// <summary>Held while the ransom offer waits for its answer.</summary>
        AwaitingAnswer,

        /// <summary>The ransom was paid; on the road home.</summary>
        Ransomed,

        /// <summary>Not ransomed; will slip away and come home on their own.</summary>
        WillEscape,

        /// <summary>Not ransomed; will be sold far away.</summary>
        WillBeSold,

        /// <summary>Not ransomed; sold or kept, and will come home only after years.</summary>
        WillComeBackYearsLater,

        /// <summary>The captors scattered or were destroyed; on the road home.</summary>
        Freed,

        /// <summary>Back on the town's roster.</summary>
        Home,

        /// <summary>Sold far away and lost to the town.</summary>
        Sold,

        /// <summary>Came back to find no town of ours standing.</summary>
        Lost,
    }

    /// <summary>
    /// One of the town's people held by a hostile people (backlog 85, the ransom choice). The hold is a
    /// <see cref="WorldObject"/> at the captors' camp, as a war party on the march is (<see cref="Director.StrikeParty"/>):
    /// it has a tile, a faction and a save, and it ticks. The captive is taken off the town's roster
    /// (<see cref="Settlement.RemoveCitizen"/>) and kept here, deep-saved, suspended: they do not eat the town's food,
    /// work, marry or count as one of its people while they are held. They come back onto the roster when they come
    /// home.
    ///
    /// <para/><b>What becomes of them</b>, from history. Paid for, they come home after the road from the camp
    /// (<see cref="Ransomed"/>). Not paid for (<see cref="Refused"/>), a seeded draw on the hold's own stream decides:
    /// most were sold on and never seen again (<see cref="SoldChance"/>, the Barbary bagnios and the Viking thrall
    /// markets), about one in four slipped away within weeks (<see cref="EscapeChance"/>), and a few walked home after
    /// years (<see cref="YearsLaterChance"/>, as some Barbary captives and frontier captives such as Mary Jemison's
    /// kin did). A camp that scatters or is destroyed while they are held sets them free (<see cref="CaptiveFate.Freed"/>):
    /// a burned camp's captives came home with the column.
    ///
    /// <para/>Not in RimWorld in this shape (its kidnapped colonists wait as world pawns until rescued); the shape and
    /// every number here are this port's own, pinned by tests on behaviour.
    /// </summary>
    public sealed class CaptiveHold : WorldObject
    {
        /// <summary>The chance a captive nobody ransoms slips away within weeks.</summary>
        public const float EscapeChance = 0.25f;

        /// <summary>The chance a captive nobody ransoms comes home only after years.</summary>
        public const float YearsLaterChance = 0.15f;

        /// <summary>The chance a captive nobody ransoms is sold far away for good: the rest.</summary>
        public const float SoldChance = 1f - EscapeChance - YearsLaterChance;

        /// <summary>Days held before an escape, counted from the refusal.</summary>
        public static readonly IntRange EscapeDays = new IntRange(10, 40);

        /// <summary>Days before an unransomed captive is sold on.</summary>
        public static readonly IntRange SoldDays = new IntRange(3, 10);

        /// <summary>Years before the few who come home after years do.</summary>
        public static readonly IntRange YearsLater = new IntRange(2, 5);

        /// <summary>The chance one who escapes is hurt getting away.</summary>
        public const float EscapeWoundChance = 0.5f;

        /// <summary>The cut an escape costs, before it was dressed.</summary>
        public static readonly FloatRange EscapeWoundDamage = new FloatRange(3f, 7f);

        /// <summary>How often a hold checks that its captors still hold a camp.</summary>
        public const int CheckIntervalTicks = 2500;

        private Pawn? captive;
        private int captiveId = -1;
        private string captiveName = "";
        private int homeTile = -1;
        private string homeName = "";
        private Faction? captor;
        private string captorName = "";
        private int takenTick;
        private int travelTicks = GenDate.TicksPerDay;
        private CaptiveFate fate = CaptiveFate.AwaitingAnswer;
        private int fateTick = -1;
        private bool woundOnEscape;
        private int woundSeed;
        private float woundAmount;
        private bool wounded;

        /// <summary>For Scribe's deep-load construction.</summary>
        public CaptiveHold()
        {
        }

        private CaptiveHold(int tile, Faction captor, Settlement town, Pawn victim, int travelTicks)
            : base(ChoiceQuestDefOf.CaptiveHold, tile, captor)
        {
            this.captor = captor;
            captorName = captor.name;
            homeTile = town.tile;
            homeName = town.name;
            captive = victim;
            captiveId = victim.thingIDNumber;
            captiveName = victim.Label;
            takenTick = Find.TickManager.TicksGame;
            this.travelTicks = Math.Max(1, travelTicks);
        }

        /// <summary>The person held, while held (and kept after a sale, so nothing that remembers them loses them);
        /// null once home, where the town's roster holds them.</summary>
        public Pawn? Captive => captive;

        /// <summary>The captive while still held, so nobody at home is named for them meanwhile (backlog 105).</summary>
        public override IEnumerable<Pawn> PeopleHeldHere
        {
            get
            {
                if (captive != null && !Finished && !captive.Dead) yield return captive;
            }
        }

        /// <summary>The person who came home, in the tick they did; not saved.</summary>
        public Pawn? Returned { get; private set; }

        public int CaptiveId => captiveId;

        public string CaptiveName => captiveName;

        public int HomeTile => homeTile;

        public string HomeName => homeName;

        public Faction? Captor => captor;

        public string CaptorName => captorName;

        public int TakenTick => takenTick;

        /// <summary>The road from the camp to the town, in ticks: what a paid ransom waits on.</summary>
        public int TravelTicks => travelTicks;

        public CaptiveFate Fate => fate;

        /// <summary>The tick the pending fate comes due; -1 while the offer waits.</summary>
        public int FateTick => fateTick;

        /// <summary>True once nothing more will happen: home, sold, or lost.</summary>
        public bool Finished => fate == CaptiveFate.Home || fate == CaptiveFate.Sold || fate == CaptiveFate.Lost;

        /// <summary>Whether the one who escaped was hurt getting away.</summary>
        public bool Wounded => wounded;

        /// <summary>
        /// Takes <paramref name="victim"/> from <paramref name="town"/>: off its map and roster, suspended, held at
        /// <paramref name="captorTile"/>. The hold is placed in the world and returned.
        /// </summary>
        public static CaptiveHold Take(Settlement town, Pawn victim, Faction captor, int captorTile, int travelTicks)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (victim == null) throw new ArgumentNullException(nameof(victim));
            if (captor == null) throw new ArgumentNullException(nameof(captor));
            CoreWorld world = Find.World ?? throw new InvalidOperationException("No world is running.");

            AwayFromHome.Leave(victim);
            town.RemoveCitizen(victim, Departure.TakenCaptive);
            var hold = new CaptiveHold(captorTile, captor, town, victim, travelTicks);
            world.worldObjects.Add(hold);
            CaptiveKin.Give(victim, ChoiceQuestDefOf.KinTakenCaptive);
            return hold;
        }

        /// <summary>The ransom is paid: the captive sets out for home and arrives after the road.</summary>
        public void Ransom()
        {
            if (fate != CaptiveFate.AwaitingAnswer) return;
            fate = CaptiveFate.Ransomed;
            fateTick = Find.TickManager.TicksGame + travelTicks;
        }

        /// <summary>
        /// Nobody pays: what becomes of the captive is drawn now, on the hold's own stream, and the captive's close
        /// kin take it hard.
        /// </summary>
        public void Refused()
        {
            if (fate != CaptiveFate.AwaitingAnswer) return;
            int now = Find.TickManager.TicksGame;
            var rand = new RandomStream(MurmurHash.Combine(captiveId, takenTick, 0x52414e53));
            float roll = rand.Value;
            int escapeDays = rand.Range(EscapeDays);
            int soldDays = rand.Range(SoldDays);
            int years = rand.Range(YearsLater);
            woundOnEscape = rand.Chance(EscapeWoundChance);
            woundSeed = rand.Int;
            woundAmount = rand.Range(EscapeWoundDamage);

            if (roll < EscapeChance)
            {
                fate = CaptiveFate.WillEscape;
                fateTick = now + escapeDays * GenDate.TicksPerDay + travelTicks;
            }
            else if (roll < EscapeChance + YearsLaterChance)
            {
                fate = CaptiveFate.WillComeBackYearsLater;
                fateTick = now + years * GenDate.TicksPerYear;
            }
            else
            {
                fate = CaptiveFate.WillBeSold;
                fateTick = now + soldDays * GenDate.TicksPerDay;
            }
            if (captive != null) CaptiveKin.Give(captive, ChoiceQuestDefOf.KinLeftInCaptivity);
        }

        public override void Tick(CoreWorld world)
        {
            if (Finished) return;
            int now = Find.TickManager.TicksGame;
            if (fate != CaptiveFate.Ransomed && fate != CaptiveFate.Freed && now % CheckIntervalTicks == 0 && CaptorsGone(world))
            {
                fate = CaptiveFate.Freed;
                fateTick = now + travelTicks;
                return;
            }
            if (fate == CaptiveFate.AwaitingAnswer || fateTick < 0 || now < fateTick) return;
            if (fate == CaptiveFate.WillBeSold) SellAway();
            else ComeHome();
        }

        /// <summary>Whether the captors hold no camp any more: scattered, destroyed or gone from the world.</summary>
        public bool CaptorsGone(CoreWorld world)
        {
            if (captor == null || captor.defeated) return true;
            foreach (Settlement s in world.Settlements)
            {
                if (ReferenceEquals(s.faction, captor) && s.TotalPopulation > 0) return false;
            }
            return true;
        }

        private void ComeHome()
        {
            CaptiveFate how = fate;
            Pawn? p = captive;
            if (p == null)
            {
                fate = CaptiveFate.Lost;
                return;
            }
            int now = Find.TickManager.TicksGame;
            Settlement? town = AwayFromHome.HomeOrRefuge(homeTile);
            if (town == null)
            {
                fate = CaptiveFate.Lost;
                Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + captiveName + " came back from " + captorName
                    + " to find no town of ours standing.");
                return;
            }

            // They lived the days they were held; the body was not ticking, so the years are added here.
            p.ageTracker.AgeTickMothballed(Math.Max(0, now - takenTick));
            p.Suspended = false;
            if (how == CaptiveFate.WillEscape && woundOnEscape)
            {
                wounded = AwayFromHome.Wound(p, DamageDefOf.Cut, woundAmount, new RandomStream(woundSeed));
            }
            town.AddCitizen(p, Arrival.CameHome);
            town.SyncCitizenSpawns();
            captive = null;
            Returned = p;
            fate = CaptiveFate.Home;
            CaptiveKin.Give(p, ChoiceQuestDefOf.KinHomeFromCaptivity);

            string held = RansomTerms.Period(now - takenTick);
            string label;
            string text;
            switch (how)
            {
                case CaptiveFate.Ransomed:
                    label = "Ransomed home: " + captiveName;
                    text = captiveName + " is home in " + town.name + ", ransomed from " + captorName + " after " + held + " in their hands.";
                    break;
                case CaptiveFate.WillEscape:
                    label = "Escaped: " + captiveName;
                    text = captiveName + " slipped away from " + captorName + " and found the way home to " + town.name + " after "
                        + held + " in their hands." + (wounded ? " They were hurt getting away." : "");
                    break;
                case CaptiveFate.WillComeBackYearsLater:
                    label = "Home after years: " + captiveName;
                    text = captiveName + ", taken by " + captorName + " " + held + " ago and given up for lost, has walked back into "
                        + town.name + ".";
                    break;
                default:
                    label = "Freed: " + captiveName;
                    text = "With " + captorName + "'s camp gone, " + captiveName + " made the way home to " + town.name + " after "
                        + held + " in their hands.";
                    break;
            }
            Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + text);
            Find.LetterStack.ReceiveLetter(label, text, LetterDefOf.PositiveEvent);
        }

        private void SellAway()
        {
            fate = CaptiveFate.Sold;
            string text = captorName + " have sold " + captiveName + " to traders from far away. Nobody in " + homeName
                + " expects to see them again.";
            Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + text);
            Find.LetterStack.ReceiveLetter("Sold away: " + captiveName, text, LetterDefOf.NegativeEvent);
        }

        /// <summary>The unfinished hold of the captive with thing id <paramref name="id"/>, or null.</summary>
        public static CaptiveHold? Of(int id)
        {
            CoreWorld? world = Find.World;
            if (world == null) return null;
            foreach (WorldObject obj in world.worldObjects)
            {
                if (obj is CaptiveHold h && h.captiveId == id && !h.Finished) return h;
            }
            return null;
        }

        /// <summary>Every captive still held from the player's towns.</summary>
        public static IEnumerable<CaptiveHold> Held()
        {
            CoreWorld? world = Find.World;
            if (world == null) yield break;
            foreach (WorldObject obj in world.worldObjects)
            {
                if (obj is CaptiveHold h && !h.Finished) yield return h;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            // Deep while held or after a sale: the roster no longer saves them, so this does. Once home the roster
            // owns them again and this writes nothing.
            Scribe_Deep.Look(ref captive, "captive");
            Scribe_Values.Look(ref captiveId, "captiveId", -1);
            Scribe_Values.Look(ref captiveName, "captiveName", "");
            Scribe_Values.Look(ref homeTile, "homeTile", -1);
            Scribe_Values.Look(ref homeName, "homeName", "");
            Scribe_References.Look(ref captor, "captor");
            Scribe_Values.Look(ref captorName, "captorName", "");
            Scribe_Values.Look(ref takenTick, "takenTick", 0);
            Scribe_Values.Look(ref travelTicks, "travelTicks", GenDate.TicksPerDay);
            Scribe_Values.Look(ref fate, "fate", CaptiveFate.AwaitingAnswer);
            Scribe_Values.Look(ref fateTick, "fateTick", -1);
            Scribe_Values.Look(ref woundOnEscape, "woundOnEscape", false);
            Scribe_Values.Look(ref woundSeed, "woundSeed", 0);
            Scribe_Values.Look(ref woundAmount, "woundAmount", 0f);
            Scribe_Values.Look(ref wounded, "wounded", false);
        }
    }

    /// <summary>The captive's close kin (spouse, parents, children) among the player's people, and what they feel.</summary>
    public static class CaptiveKin
    {
        /// <summary>Every living citizen of the player's towns who is <paramref name="about"/>'s spouse, parent or
        /// child, in thing-id order.</summary>
        public static List<Pawn> Of(Pawn about)
        {
            var kin = new List<Pawn>();
            if (about?.relations == null) return kin;
            var ids = new HashSet<int>();
            if (about.relations.spouseId != Pawn_RelationsTracker.None) ids.Add(about.relations.spouseId);
            if (about.relations.parentIdA != Pawn_RelationsTracker.None) ids.Add(about.relations.parentIdA);
            if (about.relations.parentIdB != Pawn_RelationsTracker.None) ids.Add(about.relations.parentIdB);
            foreach (int c in about.relations.childIds) ids.Add(c);
            Faction? ours = Find.FactionManager.OfPlayer;
            IEnumerable<Settlement> towns = Find.World != null
                ? Find.World.Settlements
                : (IEnumerable<Settlement>?)QuestCivilization.Current?.Settlements ?? Array.Empty<Settlement>();
            foreach (Settlement s in towns)
            {
                if (ours != null && s.faction != null && !ReferenceEquals(s.faction, ours)) continue;
                foreach (Pawn p in s.Citizens)
                {
                    if (p != null && !p.Dead && !ReferenceEquals(p, about) && ids.Contains(p.thingIDNumber)) kin.Add(p);
                }
            }
            kin.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
            return kin;
        }

        /// <summary>Gives each of <paramref name="about"/>'s close kin the memory <paramref name="def"/>.</summary>
        public static void Give(Pawn about, ThoughtDef def)
        {
            if (def == null) return;
            foreach (Pawn p in Of(about))
            {
                p.needs?.mood?.thoughts.memories.TryGainMemory(def);
            }
        }
    }
}
