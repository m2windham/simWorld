using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Map;
using SimWorld.Pawns;

namespace SimWorld.Building
{
    /// <summary>
    /// In an earthquake, a grown-up within reach of a baby or a downed small child covers it, and what falls on the
    /// child falls on them instead (backlog 94, the Dec 28 reading).
    /// <para/>
    /// <b>Why.</b> The Dec 18 round-6 playtest (eleven 600-day runs on seeds 99 and 101) lost 17 babies; 14 of them
    /// were crushed in earthquakes, and quakes killed almost nobody else. A baby always lies down, so a falling wall is
    /// likelier to strike it (<c>IncidentWorker_Earthquake.MasonryLyingFactor</c>), and a falling roof or wall that would
    /// crack an adult's rib kills a body that small. So every quake took the town's babies first, one or two a time.
    /// <para/>
    /// <b>The blueprint is real life.</b> Earthquake death tolls fall heaviest on the old, not on infants (the 1995
    /// Kobe dead were mostly over sixty), because in the seconds of shaking the grown-ups nearest a small child throw
    /// themselves over it: the parent across the cot, the mother under the table with the baby beneath her. The child
    /// lives and the adult carries the bruises. So, for the length of one shake, each baby or downed child with a
    /// keeper (<see cref="KeptCloseUtility.CanKeep"/>) in the same closed room or within <see cref="Reach"/> cells is
    /// covered by the nearest one, kin first, one child to a keeper; a roof that falls on the child
    /// (<see cref="RoofCollapserImmediate"/>) or a wall that falls beside it strikes the keeper instead. A child alone in
    /// the house is still struck, as an unattended infant would be.
    /// <para/>
    /// <b>Era.</b> None changes it: a pit house or a brick tenement, the arms over the child are the same.
    /// <para/>
    /// <b>Unsourced.</b> The reach is this port's judgement of how far a grown-up gets in the few seconds before the
    /// walls go; the tests pin that the covered child is spared and the keeper struck, not the number.
    /// </summary>
    public static class FallingCover
    {
        /// <summary>Cells a keeper can cross to a child before what falls lands.</summary>
        public const int Reach = 2;

        [ThreadStatic] private static Dictionary<Pawn, Pawn>? coveredBy;

        /// <summary>Restores what was covered before it, so scopes nest.</summary>
        public readonly struct Scope : IDisposable
        {
            private readonly Dictionary<Pawn, Pawn>? saved;

            internal Scope(Dictionary<Pawn, Pawn>? saved) => this.saved = saved;

            public void Dispose() => coveredBy = saved;
        }

        /// <summary>
        /// Pairs each baby or downed small child among <paramref name="people"/> on <paramref name="map"/> with the
        /// keeper who covers it, for as long as the returned scope lives.
        /// </summary>
        public static Scope During(Map.Map map, IReadOnlyList<Pawn> people)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (people == null) throw new ArgumentNullException(nameof(people));
            Dictionary<Pawn, Pawn>? before = coveredBy;
            var pairs = new Dictionary<Pawn, Pawn>();
            var keeping = new HashSet<Pawn>();
            for (int i = 0; i < people.Count; i++)
            {
                Pawn ward = people[i];
                if (ward == null || ward.Map != map || !KeptCloseUtility.IsWard(ward)) continue;
                Pawn? keeper = NearestKeeper(map, ward, people, keeping);
                if (keeper == null) continue;
                pairs[ward] = keeper;
                keeping.Add(keeper);
            }
            coveredBy = pairs;
            return new Scope(before);
        }

        /// <summary>Who takes a blow aimed at <paramref name="pawn"/>: the keeper covering it, or itself.</summary>
        public static Pawn Takes(Pawn pawn)
        {
            if (coveredBy != null && coveredBy.TryGetValue(pawn, out Pawn? keeper) && !keeper.Dead && keeper.Spawned)
                return keeper;
            return pawn;
        }

        private static Pawn? NearestKeeper(Map.Map map, Pawn ward, IReadOnlyList<Pawn> people, HashSet<Pawn> keeping)
        {
            Room? room = map.roomTracker.RoomAt(ward.Position);
            bool closed = room != null && !room.Group.UsesOutdoorTemperature;
            Pawn? best = null;
            bool bestKin = false;
            int bestDist = int.MaxValue;
            for (int i = 0; i < people.Count; i++)
            {
                Pawn k = people[i];
                if (k == null || keeping.Contains(k) || KeptCloseUtility.IsWard(k) || !KeptCloseUtility.CanKeep(k, ward)) continue;
                int dx = Math.Abs(k.Position.x - ward.Position.x), dz = Math.Abs(k.Position.z - ward.Position.z);
                int dist = Math.Max(dx, dz);
                bool inReach = dist <= Reach || (closed && ReferenceEquals(map.roomTracker.RoomAt(k.Position), room));
                if (!inReach) continue;
                bool kin = KeptCloseUtility.IsKin(k, ward);
                if (best != null && (bestKin && !kin || bestKin == kin && dist >= bestDist)) continue;
                best = k;
                bestKin = kin;
                bestDist = dist;
            }
            return best;
        }
    }
}
