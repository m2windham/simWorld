using System;
using System.Collections.Generic;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// A hit-and-run (backlog 82, tension blueprint C3; SimWorld's own). Too few to take the town, the band goes to
    /// ground beyond the houses and falls on whoever of the town is working away from them (the woodcutters, the
    /// foragers, the hunters, the herders), strikes, and withdraws before the town can gather against it.
    /// <para/>
    /// <b>The real-world shape.</b> Viking landing parties and steppe horsemen did not storm a burh or a walled town
    /// with a boat crew; they fell on the people in the fields and on the shore, took what and whom they could, and
    /// were gone before the levy arrived. A town kept its people within call of the walls when such bands were about,
    /// which is a decision the player gets to make here: anyone who works far out is the band's mark.
    /// <para/>
    /// Phases: <see cref="RaidShapeDutyDefOf.RaidAmbush"/> (stalk the nearest of the town outside its home area, or
    /// lie hidden while nobody is out) until it has put down <see cref="StrikeQuota"/> of the town or waited
    /// <see cref="PatienceTicks"/>; then <see cref="LordToil_ExitMap"/>. A band that loses half its number still breaks
    /// and runs (<see cref="Lord.SetJob"/>).
    /// </summary>
    public sealed class LordJob_Ambush : LordJob_RaidShape
    {
        /// <summary>How long the band lies in wait for someone to come out before it gives up: half a day. SimWorld's own.</summary>
        public const int PatienceTicks = GenDate.TicksPerDay / 2;

        /// <summary>The town's people on the map when the band arrived, still on their feet; each is moved to
        /// <see cref="caught"/> as the band puts them down.</summary>
        private List<Pawn> watched = new List<Pawn>();

        /// <summary>Names of those the band put down, wounded or killed.</summary>
        private List<string> caught = new List<string>();

        /// <summary>How many of <see cref="caught"/> were caught outside the home area.</summary>
        private int caughtOutside;

        /// <summary>For Scribe.</summary>
        public LordJob_Ambush()
        {
        }

        public LordJob_Ambush(Faction raiders, Faction? town, Map.Map map) : base(raiders, town)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (town != null && ReferenceEquals(p.Faction, town) && p.RaceProps.Humanlike && !p.Dead && !p.Downed) watched.Add(p);
            }
        }

        /// <summary>The names of the town's people this band put down.</summary>
        public IReadOnlyList<string> Caught => caught;

        /// <summary>
        /// How many of the town the band means to put down before it goes: one for every three of them, at least one.
        /// A hit-and-run takes what it can carry off in the first moments and does not stay to be caught.
        /// </summary>
        public static int StrikeQuota(int came) => Math.Max(1, (came + 2) / 3);

        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            var ambush = new LordToil_RaidDuty(RaidShapeDutyDefOf.RaidAmbush);
            graph.AddToil(ambush);
            var exit = new LordToil_ExitMap();
            graph.AddToil(exit);

            var away = new Transition(ambush, exit);
            away.AddTrigger(new Trigger_Check(StruckHome));
            away.AddTrigger(new Trigger_TicksPassed(PatienceTicks));
            graph.AddTransition(away);
            return graph;
        }

        /// <summary>Takes note of who has been put down, and whether that is enough.</summary>
        internal bool StruckHome(Lord lord)
        {
            TakeTheFallen(lord.Map);
            return caught.Count >= StrikeQuota(lord.numPawnsEverGained);
        }

        /// <summary>Moves those of <see cref="watched"/> the band has put down into <see cref="caught"/>.</summary>
        internal void TakeTheFallen(Map.Map? map)
        {
            for (int i = watched.Count - 1; i >= 0; i--)
            {
                Pawn p = watched[i];
                if (p == null)
                {
                    watched.RemoveAt(i);
                    continue;
                }
                if (!p.Dead && !p.Downed) continue;
                watched.RemoveAt(i);
                if (!Director.RaidAccounts.CarriesRaidWound(p)) continue;
                caught.Add(p.Label);
                if (map != null && GenGrid.InBounds(p.Position, map) && !map.areaManager.Home[p.Position]) caughtOutside++;
            }
        }

        public override void Notify_LordDissolving(Lord lord)
        {
            TakeTheFallen(lord.Map);
            base.Notify_LordDissolving(lord);
        }

        protected override string? TakenSentence(Lord lord)
        {
            // A band that was cut down where it lay did not slip away: only one that left whole did.
            if (caught.Count == 0)
                return lord.numPawnsLostViolently > 0
                    ? "They lay in wait for anyone working out alone and caught nobody."
                    : "They lay in wait for anyone working out alone, caught nobody, and slipped away.";
            // "Caught", not "fell on": the account says "one of them fell" for a death a sentence earlier, and "they fell
            // on Petra" beside "we lost nobody" read as Petra killed (round 4, builder seed 101 day 23).
            string names = JoinNames(caught);
            if (caughtOutside == caught.Count) return "They caught " + names + " out beyond the houses.";
            return "They caught " + names + " on their own.";
        }

        public override void ExposeData()
        {
            base.ExposeData();
            List<Pawn>? list = Scribe.mode == LoadSaveMode.Saving ? watched.FindAll(p => p != null && !p.Dead && p.Spawned) : watched;
            Scribe_Collections.Look(ref list, "watched", LookMode.Reference);
            watched = list ?? new List<Pawn>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) watched.RemoveAll(p => p == null);
            List<string>? names = caught;
            Scribe_Collections.Look(ref names, "caught", LookMode.Value);
            caught = names ?? new List<string>();
            Scribe_Values.Look(ref caughtOutside, "caughtOutside");
        }
    }
}
