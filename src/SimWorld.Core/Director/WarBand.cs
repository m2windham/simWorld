using System;
using System.Collections.Generic;

using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

using CoreSettlement = SimWorld.World.Settlement;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Director
{
    /// <summary>
    /// A war party is people from somewhere, and the ones who do not come home are gone from there (backlog 68).
    ///
    /// <para/><b>What was wrong.</b> RimWorld sizes a raid from the target alone: the storyteller's threat points
    /// grow with the colony's wealth, and the squad is generated fresh from them. That was ported 1:1, and in a
    /// RimWorld game the raiders come from a faction of whole bases off the edge of the map, so nobody counts. Here
    /// the raiders have a home on the same map as everyone else. Since PR 144 a lone town meets its neighbours,
    /// and on three of four seeds one of them was a reaver band of twenty to forty people that settled half a day
    /// away and sent raid after raid at whatever size the town's wealth called for, for the rest of the game,
    /// never short of men however many it lost: 45 raids in 600 days across four seeds, and the band's own head
    /// count never moved.
    ///
    /// <para/><b>The rule now, from history.</b> A raiding people sends its fighting men, and only them: in a
    /// pre-modern people about a quarter to a third of all heads are men of fighting age, and a war band sends
    /// most of them (<see cref="FieldableShare"/>). A Viking crew was thirty to sixty men from a district; a border
    /// reiver's riding was a surname's worth of men. So a raid is held to what its people can field
    /// (<see cref="MaxFielded"/>), and every raider killed is a man that people no longer has
    /// (<see cref="ChargeLosses"/>), taken from its settlement nearest the fight. A band bled below
    /// <see cref="MinViableBand"/> can no longer hold its camp and breaks up (<see cref="BreakUp"/>): what was left
    /// of it scattered or joined others. Raiding bands that kept losing did exactly that, which is how a frontier
    /// town that "got better at defending itself" (Doug's words, Nov 30) actually ended a raiding problem.
    ///
    /// <para/>Large peoples are not held back by any of this: a civilization of three hundred can field ninety, more
    /// than any raid the storyteller sizes for a town. It binds on small bands, which is where it was missing.
    /// Every number here is this port's own; tests pin the behaviour (a band of N never fields more than a third
    /// of N, losses come off its count, a band bled small breaks up), not the literals.
    /// </summary>
    public static class WarBand
    {
        /// <summary>Share of a people's heads it can send raiding: men of fighting age are a quarter to a third of a
        /// pre-modern population, and a raiding society sends most of them.</summary>
        public const float FieldableShare = 0.3f;

        /// <summary>A camp brought below this many people by losses in raids can no longer hold its ground and is
        /// abandoned: half the smallest founding band (<see cref="World.SettlementTuning.FoundingBandRange"/>).</summary>
        public const int MinViableBand = 10;

        /// <summary>
        /// The most raiders <paramref name="raider"/> can field: <see cref="FieldableShare"/> of the people in all its
        /// settlements, at least one. <see cref="int.MaxValue"/> for a faction holding no settlement with people in it
        /// (a test pose, or a people this world does not place), which has no head count to hold a raid to.
        /// </summary>
        public static int MaxFielded(Faction raider)
        {
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            CoreWorld? world = Find.World;
            if (world == null) return int.MaxValue;
            int people = 0;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ReferenceEquals(s.faction, raider)) people += s.TotalPopulation;
            }
            if (people <= 0) return int.MaxValue;
            return Math.Max(1, (int)(people * FieldableShare));
        }

        /// <summary>
        /// Holds a generated squad to what <paramref name="raider"/> can field (<see cref="MaxFielded"/>): the extra
        /// raiders are dropped before anyone is spawned. Returns how many were dropped. The squad's composition is the
        /// group maker's, in the order it made them, so trimming the tail keeps whatever mix it chose.
        /// </summary>
        public static int HoldToBand(List<Pawn> squad, Faction raider)
        {
            if (squad == null) throw new ArgumentNullException(nameof(squad));
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            int cap = MaxFielded(raider);
            if (squad.Count <= cap) return 0;
            int dropped = squad.Count - cap;
            squad.RemoveRange(cap, dropped);
            return dropped;
        }

        /// <summary>
        /// A raider fell on a watched settlement's interior. Called from the one death funnel
        /// (<c>Pawn_HealthTracker.Kill</c>) for every death; acts only on a raider that a raid put on a map
        /// (<see cref="Pawn.spawnedByIncident"/> names the raid) and that belongs to a faction other than the
        /// player's. A raider killed off any map is charged by the raid itself (<see cref="IncidentWorker_RaidEnemy"/>
        /// passes <see cref="SettlementRaidOutcome.RaidersKilled"/> to <see cref="ChargeLosses"/>), so it is not
        /// counted twice.
        /// </summary>
        public static void Notify_PawnDied(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned) return;
            if (pawn.spawnedByIncident != IncidentDefOf.RaidEnemy?.defName) return;
            Faction? faction = pawn.Faction;
            if (faction == null || faction.def.isPlayer) return;
            CoreWorld? world = Find.World;
            if (world == null) return;
            int tile = -1;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ReferenceEquals(s.InteriorMap, pawn.Map)) { tile = s.tile; break; }
            }
            ChargeLosses(faction, tile, 1);
        }

        /// <summary>
        /// Takes <paramref name="killed"/> people from <paramref name="raider"/>'s settlement nearest
        /// <paramref name="fightTile"/> (any of its settlements when the tile is unknown): from the anonymous cohort
        /// first, then from the named roster. A camp left below <see cref="MinViableBand"/> breaks up. Returns how
        /// many were taken.
        /// </summary>
        public static int ChargeLosses(Faction raider, int fightTile, int killed)
        {
            if (raider == null) throw new ArgumentNullException(nameof(raider));
            if (killed <= 0) return 0;
            CoreSettlement? home = HomeOf(raider, fightTile);
            if (home == null) return 0;

            int taken = TakeLosses(home, killed);
            if (home.TotalPopulation < MinViableBand) BreakUp(home);
            return taken;
        }

        /// <summary>
        /// Takes <paramref name="killed"/> people from <paramref name="home"/> itself, the anonymous cohort first and
        /// then the named roster's fighting men, without deciding whether the camp can still be held: the half of
        /// <see cref="ChargeLosses"/> a caller that names the camp and narrates its own end uses
        /// (<see cref="PunitiveStrike"/>, whose column is at that camp and nowhere else). Returns how many were taken.
        /// </summary>
        internal static int TakeLosses(CoreSettlement home, int killed)
        {
            if (home == null) throw new ArgumentNullException(nameof(home));
            if (killed <= 0) return 0;
            int taken = home.RemoveStatisticalPeople(killed);
            int fromRoster = killed - taken;
            if (fromRoster > 0) taken += TakeFromRoster(home, fromRoster);
            return taken;
        }

        /// <summary>The settlement of <paramref name="raider"/> nearest <paramref name="tile"/>, or its first with people
        /// when there is no tile or no grid to measure on; null when it holds none.</summary>
        public static CoreSettlement? HomeOf(Faction raider, int tile)
        {
            CoreWorld? world = Find.World;
            if (world == null) return null;
            CoreSettlement? best = null;
            float bestDistance = float.MaxValue;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, raider) || s.TotalPopulation <= 0) continue;
                float d = tile >= 0 && world.grid != null ? world.grid.ApproxDistanceInTiles(tile, s.tile) : 0f;
                if (best == null || d < bestDistance)
                {
                    best = s;
                    bestDistance = d;
                }
            }
            return best;
        }

        private static int TakeFromRoster(CoreSettlement home, int count)
        {
            // Fighting men first: a war band is not the camp's children and grandmothers. Oldest of the young adults
            // is as good an order as any and needs no roll, so the ambient stream is left alone.
            var candidates = new List<Pawn>();
            IReadOnlyList<Pawn> citizens = home.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn c = citizens[i];
                if (c != null && !c.Dead && c.RaceProps.Humanlike) candidates.Add(c);
            }
            candidates.Sort((a, b) => FightingOrder(a).CompareTo(FightingOrder(b)));

            var byId = new Dictionary<int, Pawn>();
            for (int i = 0; i < candidates.Count; i++) byId[candidates[i].thingIDNumber] = candidates[i];

            int taken = 0;
            for (int i = 0; i < candidates.Count && taken < count; i++)
            {
                Find.FamilyManager.HandleDeath(candidates[i], DeathCause.Injury, byId);
                taken++;
            }
            if (taken > 0) home.SyncCitizenSpawns();
            return taken;
        }

        /// <summary>
        /// Takes the camp out of the world, and marks its people defeated when it was the last of theirs with anybody
        /// in it. False when it was already gone. No letter and no chronicle: <see cref="BreakUp"/> narrates a band
        /// bled away by its own raids, and <see cref="PunitiveStrike"/> a camp burned by a war party, and the two are
        /// told differently.
        /// </summary>
        internal static bool Abandon(CoreSettlement home)
        {
            if (home == null) throw new ArgumentNullException(nameof(home));
            CoreWorld? world = Find.World;
            if (world == null || !world.worldObjects.Contains(home)) return false;
            Faction? faction = home.faction;
            world.worldObjects.Remove(home);

            bool anyLeft = false;
            foreach (CoreSettlement s in world.Settlements)
            {
                if (ReferenceEquals(s.faction, faction) && s.TotalPopulation > 0) { anyLeft = true; break; }
            }
            if (faction != null && !anyLeft) faction.defeated = true;
            return true;
        }

        /// <summary>Lower goes first: adults of fighting age (16 to 50), then everyone else, each by age.</summary>
        private static int FightingOrder(Pawn p)
        {
            int age = p.ageTracker?.AgeBiologicalYears ?? 30;
            bool fighting = age >= 16 && age <= 50;
            return (fighting ? 0 : 1000) + age;
        }

        /// <summary>
        /// The camp is abandoned: the settlement leaves the world, and a faction left with none is defeated. The player
        /// is told when the band was one that raided them, because it is the end of a threat they planned around.
        /// </summary>
        public static void BreakUp(CoreSettlement home)
        {
            if (home == null) throw new ArgumentNullException(nameof(home));
            if (!Abandon(home)) return;
            Faction? faction = home.faction;

            string who = faction?.name ?? "A band";
            Find.Storyteller?.RecordChronicle("Camp abandoned: " + who + " left " + home.name + ", too few to hold it after their losses.");

            Faction? player = Find.FactionManager?.OfPlayer;
            if (faction != null && player != null && !ReferenceEquals(faction, player) && faction.HostileTo(player))
            {
                Find.LetterStack?.ReceiveLetter("Raiders gone from " + home.name,
                    who + " lost too many of their fighters in raids to hold their camp at " + home.name
                    + ". " + RaidForewarning.NoMoreRaidsLine("The survivors have scattered", RaidForewarning.WarPartyOut(faction)),
                    LetterDefOf.PositiveEvent);
            }
        }
    }
}
