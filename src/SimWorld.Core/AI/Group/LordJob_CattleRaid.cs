using System;
using System.Collections.Generic;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// A cattle raid (backlog 82, tension blueprint C3; SimWorld's own). The band has not come to fight the town: it
    /// lies up where it came in until the town is asleep, goes among the herd, rounds up what it can and drives it
    /// off the map, leaving in good order. It finally exercises the drive-off that a band leaving in good order was
    /// always meant to carry out (<see cref="LordJob_AssaultColony.Notify_PawnExitedMap"/>), which in eleven runs of
    /// head-on assaults that broke the same day had never happened once.
    /// <para/>
    /// <b>The real-world shape.</b> The Irish cattle raid (<i>táin bó</i>) and the Anglo-Scottish border reivers:
    /// small parties riding by night for the herd, gone by morning, and fought only by those who caught them at it.
    /// The town turns out once the band moves on the herd (the hue and cry); a band that loses half its number
    /// still breaks and runs (<see cref="Lord.SetJob"/>), and a band that breaks drops the herd it was driving: the
    /// beasts scatter and stay the town's, the way a "hot trod" pursuit won back stolen cattle.
    /// <para/>
    /// Phases: <see cref="LordToil_Lurk"/> until the town is asleep (or it is found, or it has waited
    /// <see cref="MaxLurkTicks"/>); <see cref="RaidShapeDutyDefOf.RaidRoundUpHerd"/> until half the band stands
    /// among the herd (or <see cref="RoundUpTicks"/> pass, or the herd is gone); then <see cref="LordToil_ExitMap"/>,
    /// driving off what it has in hand.
    /// </summary>
    public sealed class LordJob_CattleRaid : LordJob_RaidShape
    {
        /// <summary>A band that came by day waits at most this long for dark: from early morning to the next night,
        /// with an hour to spare, so a night always comes before it gives up waiting.</summary>
        public const int MaxLurkTicks = 18 * GenDate.TicksPerHour;

        /// <summary>How long the band spends getting among the herd before it goes with whatever it has.</summary>
        public const int RoundUpTicks = 3 * GenDate.TicksPerHour;

        /// <summary>A raider this close to a beast is among the herd.</summary>
        public const float AmongHerdCells = 3f;

        /// <summary>Beasts this close to a raider when the band turns for home are in hand and go with it.</summary>
        public const float InHandCells = 10f;

        /// <summary>
        /// Head each raider drives off. More than an assaulting band's (<see cref="Director.RaidSpoils.HeadsDrivenPerRaider"/>):
        /// this band came for the herd, with goads and dogs, and keeping beasts together on the road home was the whole
        /// of its plan. SimWorld's own number, pinned by behaviour tests; the raid still never takes more than
        /// <see cref="Director.RaidSpoils.MaxShareOfHerdTaken"/> of the herd.
        /// </summary>
        public const int HeadsPerReiver = 3;

        /// <summary>
        /// On a dark night a band among the herd is seen only by someone awake within this many cells of one of them,
        /// the boy with the herd or a man up with a sick child. SimWorld's own figure: about the reach of a voice or a
        /// barking dog, well short of a day's sight, pinned by behaviour tests rather than sourced.
        /// </summary>
        public const float SeenCells = 12f;

        private int livestockTaken;

        /// <summary>The beasts in hand when the band turned for home, driven off as the raiders leave.</summary>
        private List<Pawn> inHand = new List<Pawn>();

        /// <summary>How many were in hand when it turned for home (the list drops those taken).</summary>
        private int roundedUp;

        /// <summary>Whether it got as far as the herd.</summary>
        private bool wentForHerd;

        /// <summary>Whether the town has seen it at the herd: from then on it raises the alarm.</summary>
        private bool seen;

        /// <summary>For Scribe.</summary>
        public LordJob_CattleRaid()
        {
        }

        public LordJob_CattleRaid(Faction raiders, Faction? town) : base(raiders, town)
        {
        }

        public override int LivestockTaken => livestockTaken;

        /// <summary>
        /// Who a fighter may go for while a cattle raid is on its map (<see cref="JobGiver_AIFightEnemies"/>): reivers
        /// do not cut down the herd they came to drive off, and the herd does not charge the men quietly driving it.
        /// Null, which changes nothing, for anyone else and on any map with no cattle raid on it. A beast gone
        /// manhunting is fought like any other.
        /// </summary>
        public static Func<Pawn, bool>? FightValidator(Pawn searcher)
        {
            Map.Map? map = searcher?.Map;
            if (map == null) return null;
            List<Lord> lords = map.lordManager.lords;
            bool any = false;
            for (int i = 0; i < lords.Count && !any; i++) any = lords[i].LordJob is LordJob_CattleRaid;
            if (!any) return null;
            // A guard dog goes for the cattle thieves, and they fight it: that is the raid dogs were kept for (lane L4).
            if (searcher!.RaceProps.Animal && searcher.faction != null)
                return AttackTargetsUtility.IsGuardAnimal(searcher) ? null : target => !IsCattleRaider(target);
            if (IsCattleRaider(searcher))
                return target => !(target.RaceProps.Animal && target.faction != null && !AttackTargetsUtility.IsManhunting(target)
                    && !AttackTargetsUtility.IsGuardAnimal(target));
            return null;
        }

        private static bool IsCattleRaider(Pawn pawn) => pawn.GetLord()?.LordJob is LordJob_CattleRaid;

        /// <summary>Whether <paramref name="pawn"/> is one of a cattle raid's band. The herd does not run from the men
        /// quietly driving it (<see cref="JobGiver_AnimalFlee"/>), any more than it charges them.</summary>
        public static bool IsReiver(Pawn pawn) => pawn != null && IsCattleRaider(pawn);

        /// <summary>
        /// A cattle raid moving on the herd by day is seen at once, and the town turns out. By night it is not: the town
        /// sleeps on until someone awake comes within <see cref="SeenCells"/> of a raider, or a raider is hurt or lost,
        /// which only happens to a band that was found. Then the hue and cry goes up and stays up. This is the whole
        /// of why reivers rode by night; a band that raised the town the moment it stirred would never be worth sending.
        /// </summary>
        public override bool RaisesTheAlarm(Lord lord)
        {
            if (!base.RaisesTheAlarm(lord)) return false;
            if (seen) return true;
            if (!ThinkNode_ConditionalTired.IsSleepHour() || Found(lord)) seen = true;
            return seen;
        }

        private bool Found(Lord lord)
        {
            if (lord.numPawnsLostViolently > 0) return true;
            Map.Map? map = lord.Map;
            if (map == null) return false;
            List<Pawn> standing = Standing(lord);
            for (int r = 0; r < standing.Count; r++)
            {
                if (standing[r].health.summaryHealth.SummaryHealthPercent < 1f) return true;
            }
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                Pawn p = all[i];
                if (!p.RaceProps.Humanlike || p.Downed || p.Asleep || !ReferenceEquals(p.faction, town)) continue;
                if (Nearest(standing, p.Position, SeenCells) != null) return true;
            }
            return false;
        }

        /// <summary>Head rounded up when the band turned for home.</summary>
        public int RoundedUp => roundedUp;

        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            var lurk = new LordToil_Lurk();
            graph.AddToil(lurk);
            var roundUp = new LordToil_RaidDuty(RaidShapeDutyDefOf.RaidRoundUpHerd);
            graph.AddToil(roundUp);
            var exit = new LordToil_ExitMap();
            graph.AddToil(exit);

            var go = new Transition(lurk, roundUp);
            go.AddTrigger(new Trigger_TownAsleep());
            go.AddTrigger(new Trigger_Discovered());
            go.AddTrigger(new Trigger_TicksPassed(MaxLurkTicks));
            go.AddPreAction(new TransitionAction_Do(() => wentForHerd = true));
            graph.AddTransition(go);

            var home = new Transition(roundUp, exit);
            home.AddTrigger(new Trigger_Check(AmongTheHerd));
            home.AddTrigger(new Trigger_TicksPassed(RoundUpTicks));
            home.AddPreAction(new TransitionAction_Do(() => { if (lord != null) RoundUp(lord); }));
            graph.AddTransition(home);
            return graph;
        }

        private List<Pawn> Herd(Map.Map map) => Director.RaidSpoils.HerdWithinReach(map, town, raiders);

        private static List<Pawn> Standing(Lord lord)
        {
            var standing = new List<Pawn>();
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn p = lord.ownedPawns[i];
                if (p.Spawned && !p.Dead && !p.Downed) standing.Add(p);
            }
            return standing;
        }

        /// <summary>Half the band is among the herd, or there is no herd left to go among.</summary>
        internal bool AmongTheHerd(Lord lord)
        {
            Map.Map? map = lord.Map;
            if (map == null) return true;
            List<Pawn> herd = Herd(map);
            if (herd.Count == 0) return true;
            List<Pawn> standing = Standing(lord);
            if (standing.Count == 0) return false;
            int among = 0;
            for (int i = 0; i < standing.Count; i++)
            {
                if (Nearest(herd, standing[i].Position, AmongHerdCells) != null) among++;
            }
            return among * 2 >= standing.Count;
        }

        private static Pawn? Nearest(List<Pawn> pawns, IntVec3 from, float within)
        {
            Pawn? best = null;
            float bestD = within * within;
            for (int i = 0; i < pawns.Count; i++)
            {
                float d = (pawns[i].Position - from).LengthHorizontalSquared;
                if (d <= bestD)
                {
                    bestD = d;
                    best = pawns[i];
                }
            }
            return best;
        }

        /// <summary>
        /// The band turns for home: the beasts within <see cref="InHandCells"/> of a raider are in hand, best first,
        /// up to what the band can drive and never more than <see cref="Director.RaidSpoils.MaxShareOfHerdTaken"/> of
        /// the herd. Each is started walking for the edge its driver makes for, so the herd is seen to go with them.
        /// </summary>
        internal void RoundUp(Lord lord)
        {
            wentForHerd = true;
            Map.Map? map = lord.Map;
            if (map == null) return;
            List<Pawn> herd = Herd(map);
            List<Pawn> standing = Standing(lord);
            if (herd.Count == 0 || standing.Count == 0) return;
            var near = new List<Pawn>();
            for (int i = 0; i < herd.Count; i++)
            {
                for (int r = 0; r < standing.Count; r++)
                {
                    if ((herd[i].Position - standing[r].Position).LengthHorizontalSquared <= InHandCells * InHandCells)
                    {
                        near.Add(herd[i]);
                        break;
                    }
                }
            }
            // Most valuable first, ties by id: the oxen, not the hens, and the same choice from the same seed.
            near.Sort((a, b) =>
            {
                int byValue = Director.RaidSpoils.ValueOfHead(b).CompareTo(Director.RaidSpoils.ValueOfHead(a));
                return byValue != 0 ? byValue : a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            int cap = Math.Min(standing.Count * HeadsPerReiver, (int)(herd.Count * Director.RaidSpoils.MaxShareOfHerdTaken));
            inHand.Clear();
            for (int i = 0; i < near.Count && inHand.Count < cap; i++) inHand.Add(near[i]);
            roundedUp = inHand.Count;

            for (int i = 0; i < inHand.Count; i++)
            {
                Pawn beast = inHand[i];
                Pawn driver = standing[i % standing.Count];
                IntVec3 edge = ApproachUtility.BestExitCell(driver, map, 40);
                if (!edge.IsValid || beast.jobs == null) continue;
                beast.jobs.StartJob(new Job(DutyJobDefOf.Goto, edge) { expiryInterval = RoundUpTicks });
            }
        }

        /// <summary>A raider leaving with the herd takes his share of what is in hand with him.</summary>
        public override void Notify_PawnExitedMap(Lord lord, Pawn pawn)
        {
            if (!(lord.CurLordToil is LordToil_ExitMap) || raiders == null) return;
            int taken = 0;
            for (int i = 0; i < inHand.Count && taken < HeadsPerReiver; i++)
            {
                Pawn beast = inHand[i];
                if (!StillOurs(beast)) continue;
                beast.jobs?.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
                beast.SetFaction(raiders);
                beast.DeSpawn();
                taken++;
            }
            inHand.RemoveAll(b => b == null || !b.Spawned);
            livestockTaken += taken;
        }

        private bool StillOurs(Pawn beast) =>
            beast != null && !beast.Dead && beast.Spawned && !beast.Downed && ReferenceEquals(beast.faction, town);

        public override void Notify_LordDissolving(Lord lord)
        {
            // A band that broke drops the herd it was driving: the beasts stop where they are and stay ours.
            if (LordJob_AssaultColony.WasRepulsed(lord))
            {
                for (int i = 0; i < inHand.Count; i++)
                {
                    if (StillOurs(inHand[i])) inHand[i].jobs?.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
            base.Notify_LordDissolving(lord);
        }

        protected override string? TakenSentence(Lord lord)
        {
            int left = 0;
            for (int i = 0; i < inHand.Count; i++)
            {
                if (StillOurs(inHand[i])) left++;
            }
            if (livestockTaken > 0)
                return left == 0 ? null : left == 1 ? "One more head they had rounded up was left behind." : left + " more head they had rounded up were left behind.";
            if (roundedUp > 0) return "They had " + (roundedUp == 1 ? "one head" : roundedUp + " head") + " rounded up when they broke, and the herd was saved.";
            return wentForHerd ? "They came for the herd and never got it away." : "They were found before dark and never got near the herd.";
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref livestockTaken, "livestockTaken");
            Scribe_Values.Look(ref roundedUp, "roundedUp");
            Scribe_Values.Look(ref wentForHerd, "wentForHerd");
            Scribe_Values.Look(ref seen, "seen");
            List<Pawn>? list = Scribe.mode == LoadSaveMode.Saving ? inHand.FindAll(p => p != null && p.Spawned) : inHand;
            Scribe_Collections.Look(ref list, "inHand", LookMode.Reference);
            inHand = list ?? new List<Pawn>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) inHand.RemoveAll(p => p == null);
        }
    }
}
