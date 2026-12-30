using System.Collections.Generic;
using System.Linq;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// <see cref="ReservationManager"/> files its claims by target (backlog 120: a late town's job search asked it
    /// about one target at a time while it walked every claim on the map). The index must answer exactly what the
    /// walk answered, so these tests replay seeded random sequences of claims and releases against the walk itself,
    /// written out here as it stood, and compare every answer; then save a map mid-sequence and ask again after
    /// loading, when the index has to be rebuilt from the loaded claims.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ReservationIndexTests : ContentTestBase
    {
        public ReservationIndexTests(CoreContentFixture content) : base(content)
        {
        }

        /// <summary>The manager as it was before the index: one list, walked for every question.</summary>
        private sealed class Walk
        {
            private sealed class Claim
            {
                public Pawn claimant = null!;
                public LocalTargetInfo target;
                public int max;
                public int count;
            }

            private readonly List<Claim> claims = new List<Claim>();

            private static int Available(LocalTargetInfo t) => t.HasThing ? t.Thing!.stackCount : 1;

            private bool Already(Pawn p, LocalTargetInfo t, int wanted)
            {
                foreach (Claim c in claims)
                {
                    if (!ReferenceEquals(c.claimant, p) || !c.target.Equals(t)) continue;
                    if (c.count == ReservationManager.StackCount_All || c.count >= wanted) return true;
                }
                return false;
            }

            public bool CanReserve(Pawn p, LocalTargetInfo t, int max, int count)
            {
                if (!t.IsValid) return false;
                int available = Available(t);
                int wanted = count == ReservationManager.StackCount_All ? available : count;
                if (wanted > available) return false;
                if (Already(p, t, wanted)) return true;
                int others = 0, claimed = 0;
                foreach (Claim c in claims)
                {
                    if (!c.target.Equals(t) || ReferenceEquals(c.claimant, p)) continue;
                    if (c.max != max) return false;
                    others++;
                    claimed += c.count == ReservationManager.StackCount_All ? available : c.count;
                    if (others >= max) return false;
                    if (wanted + claimed > available) return false;
                }
                return true;
            }

            public bool Reserve(Pawn p, LocalTargetInfo t, int max, int count)
            {
                if (!t.IsValid) return false;
                int wanted = count == ReservationManager.StackCount_All ? Available(t) : count;
                if (Already(p, t, wanted)) return true;
                if (!CanReserve(p, t, max, count)) return false;
                claims.Add(new Claim { claimant = p, target = t, max = max, count = count });
                return true;
            }

            public bool IsReservedBy(Pawn p, LocalTargetInfo t) => claims.Any(c => ReferenceEquals(c.claimant, p) && c.target.Equals(t));

            public bool IsReserved(LocalTargetInfo t) => claims.Any(c => c.target.Equals(t));

            public void Release(Pawn p, LocalTargetInfo t) => claims.RemoveAll(c => ReferenceEquals(c.claimant, p) && c.target.Equals(t));

            public void ReleaseAll(Pawn p) => claims.RemoveAll(c => ReferenceEquals(c.claimant, p));
        }

        private static Thing SpawnStack(CoreMap map, IntVec3 cell, string defName, int count)
        {
            Thing t = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            t.stackCount = count;
            GenSpawn.Spawn(t, cell, map);
            return t;
        }

        private sealed class World
        {
            public CoreMap map = null!;
            public List<Pawn> pawns = new List<Pawn>();
            public List<LocalTargetInfo> targets = new List<LocalTargetInfo>();
        }

        private World Build()
        {
            var w = new World { map = new CoreMap(12, 12, TerrainDefOf.Soil) };
            for (int i = 0; i < 4; i++)
            {
                Pawn p = NewHuman("P" + i);
                GenSpawn.Spawn(p, new IntVec3(i, 0, 0), w.map);
                w.pawns.Add(p);
            }
            w.targets.Add(SpawnStack(w.map, new IntVec3(3, 0, 5), "WoodLog", 10));
            w.targets.Add(SpawnStack(w.map, new IntVec3(4, 0, 5), "WoodLog", 3));
            w.targets.Add(SpawnStack(w.map, new IntVec3(5, 0, 5), "Steel", 1));
            w.targets.Add(new LocalTargetInfo(new IntVec3(7, 0, 7)));
            w.targets.Add(new LocalTargetInfo(new IntVec3(8, 0, 7)));
            w.targets.Add(LocalTargetInfo.Invalid);
            return w;
        }

        private static readonly int[] Counts = { ReservationManager.StackCount_All, 1, 2, 4, 11 };

        /// <summary>One random step on both; every question on every pawn and target is then asked of both.</summary>
        private static void Step(RandomStream rand, World w, ReservationManager index, Walk walk, int step)
        {
            Pawn p = w.pawns[rand.Range(0, w.pawns.Count)];
            LocalTargetInfo t = w.targets[rand.Range(0, w.targets.Count)];
            int max = rand.Range(1, 4);
            int count = Counts[rand.Range(0, Counts.Length)];
            int op = rand.Range(0, 10);
            if (op < 6)
            {
                Assert.True(walk.Reserve(p, t, max, count) == index.Reserve(p, t, max, count), "Reserve at step " + step);
            }
            else if (op < 8) { walk.Release(p, t); index.Release(p, t); }
            else if (op < 9) { walk.ReleaseAll(p); index.ReleaseAllClaimedBy(p); }

            foreach (Pawn q in w.pawns)
            {
                foreach (LocalTargetInfo u in w.targets)
                {
                    Assert.True(walk.IsReservedBy(q, u) == index.IsReservedBy(q, u), "IsReservedBy at step " + step);
                    for (int m = 1; m <= 3; m++)
                    {
                        foreach (int c in Counts)
                        {
                            Assert.True(walk.CanReserve(q, u, m, c) == index.CanReserve(q, u, m, c), "CanReserve at step " + step);
                        }
                    }
                }
            }
            foreach (LocalTargetInfo u in w.targets) Assert.True(walk.IsReserved(u) == index.IsReserved(u), "IsReserved at step " + step);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void Filed_by_target_the_claims_answer_every_question_the_walk_answered(int seed)
        {
            World w = Build();
            ReservationManager index = w.map.reservationManager;
            var walk = new Walk();
            var rand = new RandomStream(seed);
            for (int step = 0; step < 600; step++) Step(rand, w, index, walk, step);
        }

        [Fact]
        public void Claims_loaded_from_a_save_are_filed_again_and_answer_as_before()
        {
            World w = Build();
            var walk = new Walk();
            var rand = new RandomStream(7);
            for (int step = 0; step < 80; step++) Step(rand, w, w.map.reservationManager, walk, step);
            // Ask once before saving, so the index exists and must be thrown away by the load rather than carried.
            Assert.False(w.map.reservationManager.IsReserved(new LocalTargetInfo(new IntVec3(11, 0, 11))));

            string xml = Scribe.SaveToString(w.map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            var lw = new World { map = loaded };
            foreach (Pawn p in w.pawns) lw.pawns.Add(loaded.mapPawns.AllPawns.Single(q => q.Label == p.Label));
            foreach (LocalTargetInfo t in w.targets)
            {
                lw.targets.Add(t.HasThing
                    ? new LocalTargetInfo(loaded.listerThings.AllThings.Single(x => x.Position == t.Thing!.Position && x.def == t.Thing.def))
                    : t);
            }
            for (int i = 0; i < w.pawns.Count; i++)
            {
                for (int j = 0; j < w.targets.Count; j++)
                {
                    Assert.Equal(w.map.reservationManager.IsReservedBy(w.pawns[i], w.targets[j]),
                        loaded.reservationManager.IsReservedBy(lw.pawns[i], lw.targets[j]));
                    Assert.Equal(w.map.reservationManager.CanReserve(w.pawns[i], w.targets[j], 2, 2),
                        loaded.reservationManager.CanReserve(lw.pawns[i], lw.targets[j], 2, 2));
                }
            }
        }
    }
}
