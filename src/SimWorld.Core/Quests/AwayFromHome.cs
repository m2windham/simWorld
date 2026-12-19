using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Quests
{
    /// <summary>
    /// Taking a citizen out of the town for a journey and bringing them back: the same steps a war party's march
    /// takes (<see cref="Director.PunitiveStrike"/>), for the people a choice letter sends or loses. Away, a
    /// citizen is off the map and suspended (<see cref="Pawn.Suspended"/>: needs frozen, the state RimWorld gives a
    /// caravan's pawns), so they neither work nor eat from the town's stores, and the town's own ledger
    /// (<see cref="SettlementSubsistence"/>, <see cref="SettlementLarder"/>) already skips them.
    /// </summary>
    public static class AwayFromHome
    {
        /// <summary>The youngest sent on a search: <see cref="Director.PunitiveStrike.MinFightingAge"/>.</summary>
        public const int MinAge = Director.PunitiveStrike.MinFightingAge;

        /// <summary>The oldest sent on a search: younger than a militia's sixty, because a search is days on foot
        /// over rough ground (the Donner relief parties of 1847 were young men). This port's own number.</summary>
        public const int MaxAge = 55;

        /// <summary>Whether <paramref name="pawn"/> could be sent away from <paramref name="town"/> on foot now: one
        /// of the town's own adults, standing, not held, not already away.</summary>
        public static bool CanGo(Settlement town, Pawn pawn)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            if (pawn == null || pawn.Dead || pawn.Suspended || pawn.Downed || pawn.InMentalState) return false;
            if (!pawn.RaceProps.Humanlike) return false;
            if (town.faction != null && pawn.Faction != null && !ReferenceEquals(pawn.Faction, town.faction)) return false;
            if (PawnUtility.IsPrisoner(pawn)) return false;
            int age = pawn.ageTracker?.AgeBiologicalYears ?? 30;
            return age >= MinAge && age <= MaxAge;
        }

        /// <summary>Everyone in <paramref name="town"/> who <see cref="CanGo"/>, in thing-id order, so a seeded draw
        /// over the list is the same draw on every machine.</summary>
        public static List<Pawn> Able(Settlement town)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
            var able = new List<Pawn>();
            IReadOnlyList<Pawn> roster = town.Citizens;
            for (int i = 0; i < roster.Count; i++)
            {
                if (CanGo(town, roster[i])) able.Add(roster[i]);
            }
            able.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
            return able;
        }

        /// <summary>Draws up to <paramref name="count"/> of <paramref name="from"/> on <paramref name="rand"/>, without
        /// repeats, in the order drawn.</summary>
        public static List<Pawn> Draw(List<Pawn> from, int count, RandomStream rand)
        {
            var pool = new List<Pawn>(from);
            var picked = new List<Pawn>();
            while (picked.Count < count && pool.Count > 0)
            {
                int index = rand.Range(0, pool.Count);
                picked.Add(pool[index]);
                pool.RemoveAt(index);
            }
            return picked;
        }

        /// <summary>Takes <paramref name="p"/> off the map, ends what they were doing, and suspends them.</summary>
        public static void Leave(Pawn p)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            if (p.Spawned)
            {
                p.jobs?.EndCurrentJob(AI.JobCondition.InterruptForced, startNewJob: false);
                if (p.carryTracker?.CarriedThing != null) p.carryTracker.TryDropCarriedThing(p.Position, out _);
                p.Map?.reservationManager.ReleaseAllClaimedBy(p);
                p.DeSpawn();
            }
            p.Suspended = true;
        }

        /// <summary>Takes up to <paramref name="wanted"/> nutrition from the town's stores, best food first, and
        /// returns how much was carried. Nothing is refused for want of it.</summary>
        public static float TakeProvisions(Settlement town, float wanted)
        {
            if (town == null) throw new ArgumentNullException(nameof(town));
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

        /// <summary>The player's town on <paramref name="tile"/>, else the player's nearest other town (the one a
        /// returning party falls back on, as a war party does), else null.</summary>
        public static Settlement? HomeOrRefuge(int tile)
        {
            World.World? world = Find.World;
            Faction? ours = Find.FactionManager.OfPlayer;
            if (world == null || ours == null) return QuestCivilization.TreasuryOf(QuestCivilization.Current);
            Settlement? refuge = null;
            float best = float.MaxValue;
            foreach (Settlement s in world.Settlements)
            {
                if (!ReferenceEquals(s.faction, ours)) continue;
                if (s.tile == tile) return s;
                float d = world.grid != null && tile >= 0 ? world.grid.ApproxDistanceInTiles(tile, s.tile) : 0f;
                if (refuge == null || d < best)
                {
                    refuge = s;
                    best = d;
                }
            }
            return refuge ?? QuestCivilization.TreasuryOf(QuestCivilization.Current);
        }

        /// <summary>
        /// Gives <paramref name="p"/> one wound of <paramref name="damage"/> to the body, dressed on the way home so
        /// it does not bleed, through the health system's own damage and tend: it heals, or festers, as any other
        /// wound does. True when it landed. The damage worker reads the ambient stream (armour); it reads
        /// <paramref name="rand"/>'s instead here, as a war party's wounds do, so nothing far away moves the town's
        /// own draws.
        /// </summary>
        public static bool Wound(Pawn p, DamageDef damage, float amount, RandomStream rand)
        {
            if (p == null || p.Dead) return false;
            BodyPartRecord? torso = p.RaceProps.body?.corePart;
            if (torso == null) return false;
            var hit = new DamageInfo(damage, amount, hitPart: torso);
            DamageResult result;
            Rand.PushState(rand.Int);
            try
            {
                result = damage.Worker.Apply(hit, p);
            }
            finally
            {
                Rand.PopState();
            }
            if (p.Dead || result.totalDamageDealt <= 0f) return false;
            TendUtility.DoTend(p, Director.PunitiveStrike.FieldDressingQuality);
            return true;
        }

        /// <summary>"Ana", "Ana and Bo", "Ana, Bo and Cy".</summary>
        public static string Names(IReadOnlyList<string> names)
        {
            if (names.Count == 0) return "";
            if (names.Count == 1) return names[0];
            return string.Join(", ", ToArray(names, names.Count - 1)) + " and " + names[names.Count - 1];
        }

        private static string[] ToArray(IReadOnlyList<string> names, int count)
        {
            var arr = new string[count];
            for (int i = 0; i < count; i++) arr[i] = names[i];
            return arr;
        }
    }
}
