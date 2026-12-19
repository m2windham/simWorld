using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// One of the town's people, out beyond the fields, is seized by a small band of a hostile people, who send to
    /// ask a ransom (backlog 85). The capture is this incident; the ransom is the choice letter that follows it at
    /// once (<see cref="QuestPart_Ransom"/>), and the captive is held in a <see cref="CaptiveHold"/> until it is
    /// answered.
    ///
    /// <para/><b>Who takes people.</b> Only a people that raids us now: hostile, able to reach one of our towns
    /// (<see cref="RaidReach.CanRaid"/>), past its own first raiding day, not held off by a truce we paid for, with a
    /// camp to take a captive back to. And only in the raiding season (<see cref="RaidingSeason.InLull(IIncidentTarget)"/>):
    /// the bands that raid are the bands that take captives, and the roads that close to one close to the other.
    /// It does not go through the raid itself: a small party snatching a herder or a wood-gatherer is how most
    /// captives were taken (the Shawnee and Lenape frontier captives, the Viking strandhogg, the corsairs' shore
    /// landings), not the sack of a town.
    ///
    /// <para/><b>Who is taken.</b> An adult of the town who is up and about (<see cref="MinAge"/> to
    /// <see cref="MaxAge"/>), drawn on the incident's own stream. A town smaller than <see cref="MinTownSize"/> is
    /// left alone: a band of three is not worth the risk to a raider, and losing one would end it. One ransom offer
    /// stands at a time.
    /// </summary>
    public sealed class IncidentWorker_CaptiveTaken : IncidentWorker
    {
        private const string StreamName = "CaptiveTaken";

        /// <summary>The youngest taken.</summary>
        public const int MinAge = 14;

        /// <summary>The oldest taken.</summary>
        public const int MaxAge = 60;

        /// <summary>A town with fewer people than this is not worth the raiders' risk.</summary>
        public const int MinTownSize = 4;

        /// <summary>The road from the camp, in days, when nothing can be measured (a test pose without a world grid).</summary>
        public const float UnmeasuredTravelDays = 2f;

        /// <summary>The longest a ransomed captive is on the road home, in days.</summary>
        public const float MaxTravelDays = 6f;

        /// <summary>The hold the last firing made, for tests.</summary>
        public CaptiveHold? LastHold { get; private set; }

        /// <summary>The ransom offer the last firing made, for tests.</summary>
        public Quest? LastQuest { get; private set; }

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!(parms.target is CivilizationTarget civ)) return false;
            if (RaidingSeason.InLull(civ) || RansomTerms.AnyOpenOffer()) return false;
            foreach (Faction captor in Captors(civ))
            {
                if (TownFor(civ, captor) != null) return true;
            }
            return false;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!(parms.target is CivilizationTarget civ)) return false;
            int now = Find.TickManager.TicksGame;
            RandomStream rand = NamedRand.For(StreamName + "|" + now.ToString(CultureInfo.InvariantCulture));

            var pairs = new List<(Faction Captor, Settlement Town)>();
            foreach (Faction captor in Captors(civ))
            {
                Settlement? town = TownFor(civ, captor);
                if (town != null) pairs.Add((captor, town));
            }
            if (pairs.Count == 0) return false;
            (Faction who, Settlement where) = pairs[rand.Range(0, pairs.Count)];
            List<Pawn> victims = Victims(where);
            if (victims.Count == 0) return false;
            Pawn victim = victims[rand.Range(0, victims.Count)];

            int camp = NearestCamp(who, where.tile);
            float days = UnmeasuredTravelDays;
            if (RaidReach.TryTravelDays(who, where.tile, out float measured) && !float.IsInfinity(measured)) days = measured;
            days = Math.Max(0.5f, Math.Min(MaxTravelDays, days));
            int travel = (int)Math.Ceiling(days * GenDate.TicksPerDay);

            int age = victim.ageTracker?.AgeBiologicalYears ?? 0;
            int paidBefore = RansomTerms.PaidTo(who);
            int price = RansomTerms.Price(victim, paidBefore);
            CaptiveHold hold = CaptiveHold.Take(where, victim, who, camp >= 0 ? camp : where.tile, travel);

            var slate = new Slate();
            slate.Set("points", parms.points);
            slate.Set(RansomTerms.CaptiveIdKey, victim.thingIDNumber);
            slate.Set(RansomTerms.CaptiveNameKey, victim.Label);
            slate.Set(RansomTerms.CaptiveAgeKey, age);
            slate.Set(RansomTerms.CaptorIdKey, who.loadID);
            slate.Set(RansomTerms.CaptorNameKey, who.name);
            slate.Set(RansomTerms.HomeNameKey, where.name);
            slate.Set(RansomTerms.RansomKey, price);
            slate.Set(RansomTerms.TravelTicksKey, travel);
            slate.Set(RansomTerms.PaidBeforeKey, paidBefore);
            Quest quest = QuestGen.Generate(ChoiceQuestDefOf.Quest_Ransom, slate);
            Find.QuestManager.Add(quest);
            Find.QuestManager.Notify_QuestScriptFired(quest.root, now);
            Find.Storyteller.RecordChronicle(RansomTerms.ChroniclePrefix + victim.Label + " seized outside " + where.name
                + " by " + who.name + ", who ask " + price.ToString(CultureInfo.InvariantCulture) + " silver's worth for them.");
            Offer(quest);

            LastHold = hold;
            LastQuest = quest;
            return true;
        }

        /// <summary>Puts the ransom before the player: a choice letter whose two answers say what they do.</summary>
        public static void Offer(Quest quest)
        {
            if (quest == null) throw new ArgumentNullException(nameof(quest));
            LetterDef def = LetterDefOf.AcceptQuest;
            var letter = (ChoiceLetter)Activator.CreateInstance(def.letterClass)!;
            letter.def = def;
            letter.label = quest.name;
            letter.text = QuestOfferText.For(quest);
            letter.quest = quest;
            // The kind survives a save and rebuilds the delegate on load (IncidentWorker_GiveQuest does the same).
            letter.choices.Add(new LetterChoice("Pay the ransom", () => quest.Accept(), LetterChoiceKind.AcceptQuest));
            letter.choices.Add(new LetterChoice("Refuse", () => quest.Reject(), LetterChoiceKind.RejectQuest));
            if (quest.ticksUntilAcceptanceExpiry >= 0) letter.SetTimeout(quest.ticksUntilAcceptanceExpiry, null);
            Find.LetterStack.ReceiveLetter(letter);
        }

        /// <summary>The peoples that could take one of ours now, in load-id order.</summary>
        public static List<Faction> Captors(CivilizationTarget civ)
        {
            var list = new List<Faction>();
            Faction? player = Find.FactionManager.OfPlayer;
            World.World? world = Find.World;
            if (player == null || world == null) return list;
            int now = Find.TickManager.TicksGame;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (ReferenceEquals(f, player) || f.defeated || !f.def.humanlikeFaction) continue;
                if (!f.HostileTo(player) || f.InTruceWith(player)) continue;
                if (now < f.def.earliestRaidDays * GenDate.TicksPerDay) continue;
                if (NearestCamp(f, -1) < 0) continue;
                if (!RaidReach.CanRaid(f, civ)) continue;
                list.Add(f);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.loadID, b.loadID));
            return list;
        }

        /// <summary>The first of the civilization's towns (in tile order) that <paramref name="captor"/> reaches and
        /// that has someone to take; null with none.</summary>
        public static Settlement? TownFor(CivilizationTarget civ, Faction captor)
        {
            var towns = new List<Settlement>(civ.Settlements);
            towns.Sort((a, b) => a.tile.CompareTo(b.tile));
            foreach (Settlement s in towns)
            {
                if (s.Citizens.Count < MinTownSize) continue;
                if (!RaidReach.Reaches(captor, s)) continue;
                if (Victims(s).Count > 0) return s;
            }
            return null;
        }

        /// <summary>The people of <paramref name="town"/> who could be taken, in thing-id order.</summary>
        public static List<Pawn> Victims(Settlement town)
        {
            var list = new List<Pawn>();
            foreach (Pawn p in town.Citizens)
            {
                if (p == null || p.Dead || p.Suspended || p.Downed || !p.RaceProps.Humanlike) continue;
                if (PawnUtility.IsPrisoner(p)) continue;
                int age = p.ageTracker?.AgeBiologicalYears ?? 30;
                if (age < MinAge || age > MaxAge) continue;
                list.Add(p);
            }
            list.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
            return list;
        }

        /// <summary>The tile of <paramref name="captor"/>'s camp nearest <paramref name="tile"/> (any, when
        /// <paramref name="tile"/> is -1 or there is no grid), or -1 with none.</summary>
        public static int NearestCamp(Faction captor, int tile)
        {
            World.World? world = Find.World;
            if (world == null) return -1;
            int best = -1;
            float bestDist = float.MaxValue;
            foreach (Settlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, captor) || s.TotalPopulation <= 0) continue;
                float d = tile >= 0 && world.grid != null ? world.grid.ApproxDistanceInTiles(tile, s.tile) : 0f;
                if (best < 0 || d < bestDist || (d == bestDist && s.tile < best))
                {
                    best = s.tile;
                    bestDist = d;
                }
            }
            return best;
        }
    }
}
