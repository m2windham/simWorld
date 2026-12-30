using System.Collections.Generic;
using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>Think tree, jobs, reservations and pathing (RimWorld's AI / Job / Pathing layer, system 9).</summary>
    public class AITests : ContentTestBase
    {
        public AITests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap(int sizeX, int sizeZ, TerrainDef? fill = null) =>
            new CoreMap(sizeX, sizeZ, fill ?? TerrainDefOf.Soil);

        private static Pawn SpawnHuman(CoreMap map, IntVec3 cell, string name = "Test")
        {
            Pawn p = NewHuman(name);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Thing SpawnRock(CoreMap map, IntVec3 cell, string defName = "Sandstone")
        {
            Thing rock = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            GenSpawn.Spawn(rock, cell, map);
            return rock;
        }

        private static Thing SpawnFood(CoreMap map, IntVec3 cell, string defName = "RawPotatoes")
        {
            Thing food = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName));
            GenSpawn.Spawn(food, cell, map);
            return food;
        }

        // ---- content ----

        [Fact]
        public void AI_content_loads_with_no_errors_and_DefOfs_bound()
        {
            Assert.Empty(Content.Result.Errors);
            Assert.NotNull(JobDefOf.Ingest);
            Assert.NotNull(JobDefOf.LayDown);
            Assert.NotNull(JobDefOf.GotoWander);
            Assert.NotNull(JobDefOf.Mine);
            Assert.NotNull(ThinkTreeDefOf.Humanlike);
            Assert.NotNull(ThinkTreeDefOf.Humanlike.thinkRoot);
            Assert.IsType<ThinkNode_Priority>(ThinkTreeDefOf.Humanlike.thinkRoot);
        }

        [Fact]
        public void Humanlike_think_tree_orders_danger_over_needs_over_orders_over_edicts_over_work()
        {
            // The edict tier (system 12: the god layer) was inserted between directed orders and routine work
            // — see JobGiver_Edicts's own doc for why that position is §10's "citizens keep full agency"
            // clause made concrete: a need or a queued order still pre-empts a standing edict, and an edict
            // still only ever pre-empts routine work, never the other way around.
            // The combat tier (system 9: AI — combat) was then inserted above needs, filling the "danger"
            // slot this test's own name has always claimed and the tree file's header comment always
            // promised — see JobGiver_AIFightEnemies and CombatPostureUtility.
            // The duty tier (system 9: AI — duties) came next, between the two: a pawn that arrived here to
            // do something does it before it eats and after it defends itself. It contributes nothing for a
            // pawn with no duty, which is everyone who lives here — see SimWorld.AI.DutyDef for what it
            // replaces (RimWorld's Lord) and Tests.AI.RaidApproachTests for why this slot rather than another.
            // The recreation tier (system 9: AI — joy) is the third need tier, below food and rest and above
            // directed orders, for the reason this file's header gives the other two ("needs override
            // directed orders"). Before it, nothing in src/ could raise Need_Joy at all except CompDrug and
            // every citizen sat at the need's worst stage from day two onward — docs/WORK-REGISTER.md §9a.
            // An idle-recreation tier sits below work and above the wander, which is RimWorld's own slot for
            // JobGiver_IdleJoy.
            // Emergency work (fires, a colonist bleeding to death) then went in above the needs, behind a
            // starving-eats-first tier, as in RimWorld's own colonist block — see Tests.AI.EmergencyWorkTests.
            // Seeking safe air then went in above both, where RimWorld 1.0's Humanlike.xml has it: the colonist
            // block opens with SeekAllowedArea and SeekSafeTemperature, ahead of DropUnusedInventory, emergency
            // work and starving-eats (none of SeekAllowedArea and DropUnusedInventory is ported).
            var root = (ThinkNode_Priority)ThinkTreeDefOf.Humanlike.thinkRoot;
            // On fire comes before everything (RimWorld's BurningResponse) - see Tests.AI.BurningResponseTests.
            Assert.IsType<ThinkNode_ConditionalBurning>(root.subNodes[0]);
            Assert.IsType<ThinkNode_ConditionalInMentalState>(root.subNodes[1]);
            Assert.IsType<JobGiver_AIFightEnemies>(root.subNodes[2]);
            Assert.IsType<ThinkNode_Duty>(root.subNodes[3]);
            Assert.IsType<JobGiver_SeekSafeTemperature>(root.subNodes[4]);
            Assert.IsType<ThinkNode_ConditionalStarving>(root.subNodes[5]);
            // A child gets indoors while raiders are on the map (Tests.AI.ChildTakeCoverTests).
            Assert.IsType<JobGiver_ChildTakeCover>(root.subNodes[6]);
            Assert.True(Assert.IsType<JobGiver_Work>(root.subNodes[7]).emergency);
            // The helpless are fed above everyone's own hunger (backlog 98, 106; Tests.AI.FeedTheHelplessTests).
            Assert.IsType<JobGiver_FeedTheHelpless>(root.subNodes[8]);
            Assert.IsType<ThinkNode_ConditionalHungry>(root.subNodes[9]);
            Assert.IsType<ThinkNode_ConditionalTired>(root.subNodes[10]);
            // Out of the heat after sleep and before recreation (backlog 107, Tests.Health.HeatReliefTests).
            Assert.IsType<JobGiver_SeekShade>(root.subNodes[11]);
            Assert.IsType<ThinkNode_ConditionalLowJoy>(root.subNodes[12]);
            Assert.IsType<JobGiver_DirectedOrder>(root.subNodes[13]);
            // A child under 13 puts down a weapon or armour it still holds, just above dressing (backlog 94,
            // Tests.AI.LayDownArmsTests).
            Assert.IsType<JobGiver_LayDownArms>(root.subNodes[14]);
            // Dressing and arming between the directed order and the edicts (crafting.billcreators).
            Assert.IsType<JobGiver_OptimizeApparel>(root.subNodes[15]);
            // Mending (backlog item 34) just under dressing: change into a sound spare first, patch the old piece if none.
            Assert.IsType<global::SimWorld.Crafting.JobGiver_MendApparel>(root.subNodes[16]);
            Assert.IsType<JobGiver_PickUpOpportunisticWeapon>(root.subNodes[17]);
            Assert.IsType<global::SimWorld.AI.JobGiver_Edicts>(root.subNodes[18]);
            Assert.False(Assert.IsType<JobGiver_Work>(root.subNodes[19]).emergency);
            Assert.IsType<JobGiver_IdleJoy>(root.subNodes[20]);
            Assert.IsType<JobGiver_WanderAnywhere>(root.subNodes[21]);
            Assert.Equal(22, root.subNodes.Count);

            // And the mental-state tier hands a brawling pawn a job rather than leaving the mental state to
            // swing a verb out of its own tick at range zero — see MentalState_SocialFighting.
            var inMentalState = (ThinkNode_ConditionalInMentalState)root.subNodes[1];
            Assert.IsType<JobGiver_SocialFighting>(inMentalState.subNodes[0]);
            // A starving pawn in any other state of mind still eats (Tests.AI.BrokenStillEatTests).
            // The violent breaks act on their letters (Tests.MindState.ViolentBreakTests).
            Assert.IsType<JobGiver_Berserk>(inMentalState.subNodes[1]);
            Assert.IsType<JobGiver_Grudge>(inMentalState.subNodes[2]);
            Assert.IsType<JobGiver_FireStartingSpree>(inMentalState.subNodes[3]);
            Assert.IsType<ThinkNode_ConditionalStarving>(inMentalState.subNodes[4]);
            // Nor does a dazed pawn wander about in killing heat (Tests.AI.HeatBreakTests).
            Assert.IsType<JobGiver_SeekShade>(inMentalState.subNodes[5]);
            Assert.IsType<JobGiver_WanderAnywhere>(inMentalState.subNodes[6]);
        }

        [Fact]
        public void Mine_WorkGiverDef_is_wired_to_a_real_scanner()
        {
            WorkGiverDef mine = DefDatabase<WorkGiverDef>.GetNamed("Mine");
            Assert.IsType<WorkGiver_Miner>(mine.Worker);
        }

        // ---- LocalTargetInfo ----

        [Fact]
        public void LocalTargetInfo_default_is_invalid_and_targets_compare_by_identity_or_cell()
        {
            Assert.False(default(LocalTargetInfo).IsValid);
            Assert.False(LocalTargetInfo.Invalid.IsValid);

            var a = new LocalTargetInfo(new IntVec3(1, 0, 1));
            var b = new LocalTargetInfo(new IntVec3(1, 0, 1));
            var c = new LocalTargetInfo(new IntVec3(2, 0, 1));
            Assert.True(a.IsValid);
            Assert.Equal(a, b);
            Assert.NotEqual(a, c);

            CoreMap map = NewMap(3, 3);
            Thing rock = SpawnRock(map, new IntVec3(0, 0, 0));
            LocalTargetInfo t1 = rock;
            LocalTargetInfo t2 = rock;
            Assert.True(t1.HasThing);
            Assert.Equal(t1, t2);
            Assert.Equal(new IntVec3(0, 0, 0), t1.Cell);
        }

        // ---- Reservations ----

        [Fact]
        public void ReservationManager_blocks_a_second_claimant_and_frees_on_release()
        {
            CoreMap map = NewMap(5, 5);
            Pawn a = SpawnHuman(map, new IntVec3(0, 0, 0), "A");
            Pawn b = SpawnHuman(map, new IntVec3(4, 0, 4), "B");
            Thing rock = SpawnRock(map, new IntVec3(2, 0, 2));

            Assert.True(map.reservationManager.CanReserve(a, rock));
            Assert.True(map.reservationManager.Reserve(a, rock));
            Assert.True(map.reservationManager.IsReservedBy(a, rock));

            // A second pawn cannot claim the same target while A holds it.
            Assert.False(map.reservationManager.CanReserve(b, rock));
            Assert.False(map.reservationManager.Reserve(b, rock));

            // Reserving again for the same pawn is a harmless no-op, not a second claim.
            Assert.True(map.reservationManager.Reserve(a, rock));

            map.reservationManager.Release(a, rock);
            Assert.False(map.reservationManager.IsReservedBy(a, rock));
            Assert.True(map.reservationManager.CanReserve(b, rock));
        }

        [Fact]
        public void ReservationManager_ReleaseAllClaimedBy_drops_every_claim_for_that_pawn()
        {
            CoreMap map = NewMap(5, 5);
            Pawn a = SpawnHuman(map, new IntVec3(0, 0, 0));
            Thing rock1 = SpawnRock(map, new IntVec3(1, 0, 1));
            Thing rock2 = SpawnRock(map, new IntVec3(2, 0, 2), "Granite");

            map.reservationManager.Reserve(a, rock1);
            map.reservationManager.Reserve(a, rock2);
            map.reservationManager.ReleaseAllClaimedBy(a);

            Assert.False(map.reservationManager.IsReserved(rock1));
            Assert.False(map.reservationManager.IsReserved(rock2));
        }

        // ---- Pathing ----

        [Fact]
        public void PathFinder_finds_a_direct_diagonal_path_on_open_ground()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));

            PawnPath path = map.pathFinder.FindPath(pawn, pawn.Position, new IntVec3(2, 0, 2), PathEndMode.OnCell);
            Assert.True(path.Found);
            Assert.Equal(2, path.NodesLeftCount);
            path.ReleaseToPool();
        }

        [Fact]
        public void PathFinder_reports_NotFound_for_a_fully_enclosed_target_instead_of_throwing()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));

            var trapped = new IntVec3(3, 0, 3);
            foreach (IntVec3 n in GenAdj.CellsAdjacent8Way(trapped))
            {
                SpawnRock(map, n);
            }

            PawnPath path = map.pathFinder.FindPath(pawn, pawn.Position, trapped, PathEndMode.OnCell);
            Assert.False(path.Found);
        }

        [Fact]
        public void PathFinder_does_not_cut_a_diagonal_corner_between_two_impassable_cells()
        {
            CoreMap map = NewMap(3, 3);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            // Blocks both cardinal approaches to (1,0,1) from (0,0,0); only the diagonal step remains, and
            // it must be refused since neither flanking cardinal cell is walkable.
            SpawnRock(map, new IntVec3(1, 0, 0));
            SpawnRock(map, new IntVec3(0, 0, 1));

            PawnPath blocked = map.pathFinder.FindPath(pawn, pawn.Position, new IntVec3(1, 0, 1), PathEndMode.OnCell);
            Assert.False(blocked.Found);
        }

        [Fact]
        public void PathFinder_takes_the_cardinal_detour_when_only_one_flank_is_blocked()
        {
            CoreMap map = NewMap(3, 3);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            // Only the east flank is blocked; the corner still can't be cut (both flanks must be walkable),
            // so the pawn must go north then east — two cardinal steps, not one diagonal step.
            SpawnRock(map, new IntVec3(1, 0, 0));

            PawnPath path = map.pathFinder.FindPath(pawn, pawn.Position, new IntVec3(1, 0, 1), PathEndMode.OnCell);
            Assert.True(path.Found);
            Assert.Equal(2, path.NodesLeftCount);
            path.ReleaseToPool();
        }

        [Fact]
        public void PathFinder_Touch_mode_paths_adjacent_to_an_impassable_thing()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            Thing rock = SpawnRock(map, new IntVec3(3, 0, 3));

            PawnPath path = map.pathFinder.FindPath(pawn, pawn.Position, rock, PathEndMode.Touch);
            Assert.True(path.Found);
            Assert.True(path.Peek(int.MaxValue).AdjacentTo8Way(rock.Position));
            path.ReleaseToPool();
        }

        [Fact]
        public void Reachability_matches_PathFinder_and_updates_when_the_grid_changes()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            var dest = new IntVec3(4, 0, 4);

            Assert.True(Reachability.CanReach(pawn, dest));

            // Wall off the whole map from that corner; reachability must notice without a full map's worth
            // of TerrainDef churn required to prove it — a single edifice change is enough.
            for (int z = 0; z < 5; z++)
            {
                SpawnRock(map, new IntVec3(3, 0, z));
            }
            Assert.False(Reachability.CanReach(pawn, dest));

            PawnPath path = map.pathFinder.FindPath(pawn, pawn.Position, dest, PathEndMode.OnCell);
            Assert.False(path.Found);
        }

        [Fact]
        public void Pathing_is_deterministic_for_the_same_map_and_target()
        {
            CoreMap map = NewMap(8, 8);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            SpawnRock(map, new IntVec3(3, 0, 1));
            SpawnRock(map, new IntVec3(3, 0, 2));
            SpawnRock(map, new IntVec3(3, 0, 3));
            var dest = new IntVec3(6, 0, 2);

            PawnPath first = map.pathFinder.FindPath(pawn, pawn.Position, dest, PathEndMode.OnCell);
            var firstCells = new List<IntVec3>();
            while (!first.Finished) firstCells.Add(first.ConsumeNextNode());
            first.ReleaseToPool();

            PawnPath second = map.pathFinder.FindPath(pawn, pawn.Position, dest, PathEndMode.OnCell);
            var secondCells = new List<IntVec3>();
            while (!second.Finished) secondCells.Add(second.ConsumeNextNode());
            second.ReleaseToPool();

            Assert.Equal(firstCells, secondCells);
        }

        [Fact]
        public void Job_choice_is_deterministic_for_the_same_seed_and_map()
        {
            CoreMap map = NewMap(10, 10);
            Pawn pawn = SpawnHuman(map, new IntVec3(5, 0, 5));
            var wander = new JobGiver_WanderAnywhere();

            Rand.Current = new RandomStream(999);
            Job? first = wander.TryIssueJobPackage(pawn).Job;

            Rand.Current = new RandomStream(999);
            Job? second = wander.TryIssueJobPackage(pawn).Job;

            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(first!.GetTarget(TargetIndex.A).Cell, second!.GetTarget(TargetIndex.A).Cell);
        }

        [Fact]
        public void MoveSpeed_stat_matches_the_documented_vanilla_default_and_drives_move_ticks()
        {
            CoreMap map = NewMap(3, 3);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));

            Assert.Equal(4.6f, pawn.GetStatValue(StatDefOf.MoveSpeed), 2);
            // 60 ticks/second ÷ 4.6 cells/second, rounded.
            Assert.Equal(13, pawn.pather.TicksPerMoveCardinal);
        }

        [Fact]
        public void A_pawn_moving_does_not_perturb_the_path_grid_or_the_reachability_cache()
        {
            // A pawn's own cell never contributes to path cost (PathGrid skips ThingCategory.Pawn), so
            // walking must not churn PathGrid.Version — if it did, every step by every pawn on the map would
            // force AI.Reachability's whole flood-fill cache to recompute, defeating the point of caching it.
            CoreMap map = NewMap(20, 20);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            var dest = new IntVec3(19, 0, 19);
            Assert.True(Reachability.CanReach(pawn, dest)); // forces the first flood-fill
            int versionBeforeMoving = map.pathGrid.Version;

            // Driven through the job system (not a bare pather.StartPath call) so nothing else — in
            // particular the idle-wander fallback — starts a competing job on top of it.
            pawn.jobs.StartJob(new Job(JobDefOf.GotoWander, dest));
            RunTicks(400, pawn);

            Assert.NotEqual(new IntVec3(0, 0, 0), pawn.Position);
            Assert.Equal(versionBeforeMoving, map.pathGrid.Version);
        }

        [Fact]
        public void A_wall_raised_on_the_next_cell_stops_a_walker_within_one_capped_step()
        {
            // The host's default game: a ring wall went up on the cell a hauler was about to step into, and
            // the impassable cost (10000) was charged as walking time, so the hauler stood still with its
            // wood for most of a day. RimWorld caps one cell's move at 450 ticks
            // (Pawn_PathFollower.CostToMoveIntoCell), so the walker finds the wall and gives up quickly.
            CoreMap map = NewMap(10, 1);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            pawn.pather.StartPath(new IntVec3(9, 0, 0), PathEndMode.OnCell);
            for (int i = 0; i < 200 && pawn.Position.x < 1; i++) pawn.pather.PatherTick();
            Assert.Equal(new IntVec3(1, 0, 0), pawn.Position);

            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Wall")), new IntVec3(3, 0, 0), map);
            for (int i = 0; i < 500 && pawn.pather.Moving; i++) pawn.pather.PatherTick();

            Assert.Equal(new IntVec3(2, 0, 0), pawn.Position);
            Assert.False(pawn.pather.Moving, "The walker should have found the wall within one capped step.");
            Assert.True(pawn.pather.Failed);
        }

        [Fact]
        public void A_wall_raised_a_few_cells_ahead_makes_the_walker_replan_round_it_instead_of_walking_up_to_it()
        {
            // RimWorld's Pawn_PathFollower.NeedNewPath looks along the next cells of the path on every cell it
            // enters and replans (TrySetNewPath) as soon as one has gone solid. Without it the walker walked
            // straight up to the new wall, found it on the next cell and gave up, though a way round was open.
            CoreMap map = NewMap(12, 3);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 1));
            var goal = new IntVec3(11, 0, 1);
            pawn.pather.StartPath(goal, PathEndMode.OnCell);
            for (int i = 0; i < 200 && pawn.Position.x < 1; i++) pawn.pather.PatherTick();
            Assert.Equal(new IntVec3(1, 0, 1), pawn.Position);

            var wall = new IntVec3(5, 0, 1);
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Wall")), wall, map);

            // The cell in front of the wall is a dead end: no diagonal step out of it clears the wall's corner,
            // so a walker that replanned early never sets foot on it.
            var deadEnd = new IntVec3(4, 0, 1);
            bool stoodInFrontOfTheWall = false;
            for (int i = 0; i < 2000 && pawn.pather.Moving; i++)
            {
                pawn.pather.PatherTick();
                if (pawn.Position == deadEnd) stoodInFrontOfTheWall = true;
            }

            Assert.False(pawn.pather.Failed, "A route round the wall was open; the walker should have taken it.");
            Assert.False(stoodInFrontOfTheWall, "The walker walked up to the wall before replanning.");
            Assert.Equal(goal, pawn.Position);
        }

        [Fact]
        public void Steady_state_pather_ticking_allocates_nothing()
        {
            CoreMap map = NewMap(300, 300);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            pawn.pather.StartPath(new IntVec3(299, 0, 299), PathEndMode.OnCell);
            // Generous warm-up: JIT tiering settling in the test host is otherwise indistinguishable from a
            // real regression in the measurement below.
            for (int i = 0; i < 2000; i++) pawn.pather.PatherTick();

            // MEASURED AS THE BEST OF SEVERAL WINDOWS, NOT ONE. A fixed warm-up count cannot guarantee tiered
            // JIT has finished promoting: it guarantees a number of iterations, not a settled state. Under the
            // full suite, where xUnit runs collections in parallel and the machine is loaded, a tier-1 rejit
            // can land inside the measurement window and charge its allocations to this thread. That is
            // exactly how this test failed in CI on a commit whose entire diff was one markdown file, while
            // passing five for five locally in isolation.
            //
            // Taking the minimum is strictly stronger than widening the tolerance, which was the tempting fix
            // and the wrong one -- the noise seen (8120 bytes) is most of the way to the ~24 bytes/tick this
            // test exists to catch, so a tolerance loose enough to absorb it would no longer catch the
            // regression. JIT noise only ever adds, and it does not recur in every window; a real per-tick
            // allocation is in all of them. So the smallest window is the honest reading, and the per-window
            // budget stays as tight as the original per-tick one.
            const int windows = 5;
            const int ticksPerWindow = 100;
            long leastAllocated = long.MaxValue;
            for (int w = 0; w < windows; w++)
            {
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < ticksPerWindow; i++) pawn.pather.PatherTick();
                long after = System.GC.GetAllocatedBytesForCurrentThread();
                leastAllocated = System.Math.Min(leastAllocated, after - before);
            }

            // Unchanged from the single-window version: the same 500 ticks are spent in total, so the claim
            // that the path is still in progress this far in on a 300x300 map is the same claim as before.
            Assert.True(pawn.pather.Moving, "The path should still be in progress this far in on a 300x300 map.");
            // A standalone (non-test-host) run of this exact scenario measures exactly 0 bytes. The ~24
            // bytes/tick this caught before ThingGrid.MoveSingleCell existed (a CellRect.Cells iterator
            // allocation on every move) would be 2400 bytes in every window, against a budget of 400.
            Assert.True(
                leastAllocated < ticksPerWindow * 4,
                $"Expected near-zero allocation, got {leastAllocated} bytes in the quietest of {windows} "
                + $"windows of {ticksPerWindow} ticks. A per-tick allocation shows up in every window; "
                + "JIT noise does not.");
        }

        // ---- Toils / JobDriver state machine ----

        [Fact]
        public void JobDriver_fails_cleanly_when_its_target_is_destroyed_mid_job()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            Thing food = SpawnFood(map, new IntVec3(0, 0, 0));

            pawn.jobs.StartJob(new Job(JobDefOf.Ingest, food));
            Assert.NotNull(pawn.jobs.curJob);

            food.Destroy();

            // Must end the job, not throw, the next time the driver ticks — whatever the pawn does next
            // (including immediately picking up a fresh idle-wander job) is not the point here.
            RunTicks(1, pawn);
            Assert.NotEqual(JobDefOf.Ingest, pawn.jobs.curJob?.def);
        }

        [Fact]
        public void Toils_Reserve_ends_the_job_immediately_if_the_target_is_already_claimed()
        {
            CoreMap map = NewMap(5, 5);
            Pawn a = SpawnHuman(map, new IntVec3(0, 0, 0), "A");
            Pawn b = SpawnHuman(map, new IntVec3(4, 0, 4), "B");
            Thing rock = SpawnRock(map, new IntVec3(2, 0, 2));

            map.reservationManager.Reserve(a, rock);

            b.jobs.StartJob(new Job(JobDefOf.Mine, rock));

            // The refused job ends at once; whatever the tree hands out next (an idle wander, which turns on
            // the seeded stream) is not the point.
            Assert.NotEqual(JobDefOf.Mine, b.jobs.curJob?.def);
        }

        // ---- End-to-end: the point of the whole module ----

        [Fact]
        public void Hungry_pawn_finds_food_paths_to_it_eats_and_hunger_falls()
        {
            CoreMap map = NewMap(10, 10);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            SpawnFood(map, new IntVec3(9, 0, 9));

            pawn.needs.food!.CurLevelPercentage = 0.1f;
            float hungerBefore = pawn.needs.food.CurLevel;

            RunTicks(3000, pawn);

            Assert.True(pawn.needs.food.CurLevel > hungerBefore, "Eating should have raised the food need.");
        }

        [Fact]
        public void Two_hungry_pawns_do_not_both_claim_the_only_food_item()
        {
            CoreMap map = NewMap(10, 10);
            Pawn a = SpawnHuman(map, new IntVec3(0, 0, 0), "A");
            Pawn b = SpawnHuman(map, new IntVec3(9, 0, 9), "B");
            a.needs.food!.CurLevelPercentage = 0.1f;
            b.needs.food!.CurLevelPercentage = 0.1f;
            Thing food = SpawnFood(map, new IntVec3(5, 0, 5));

            a.jobs.TryFindAndStartJob();
            b.jobs.TryFindAndStartJob();

            bool aHasIt = a.jobs.curJob != null && a.jobs.curJob.GetTarget(TargetIndex.A).Thing == food;
            bool bHasIt = b.jobs.curJob != null && b.jobs.curJob.GetTarget(TargetIndex.A).Thing == food;
            Assert.True(aHasIt ^ bHasIt, "Exactly one pawn should have claimed the only food item.");
        }

        [Fact]
        public void Idle_colonist_mines_a_reachable_designated_rock()
        {
            CoreMap map = NewMap(6, 6);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0));
            Thing rock = SpawnRock(map, new IntVec3(2, 0, 0));
            map.designationManager.AddDesignation(new global::SimWorld.Designations.Designation(new global::SimWorld.AI.LocalTargetInfo(rock.Position), global::SimWorld.Designations.DesignationDefOf.Mine));

            RunTicks(2000, pawn);

            Assert.True(rock.Destroyed);
        }

        [Fact]
        public void Tired_pawn_lies_down_and_rests()
        {
            CoreMap map = NewMap(5, 5);
            Pawn pawn = SpawnHuman(map, new IntVec3(2, 0, 2));
            pawn.needs.rest!.CurLevel = 0.05f;

            RunTicks(10, pawn);

            Assert.True(pawn.Asleep);
            Assert.Equal(JobDefOf.LayDown, pawn.jobs.curJob?.def);
        }

        [Fact]
        public void Tired_pawn_with_a_bed_available_claims_it_and_rests_faster_than_the_ground()
        {
            CoreMap map = NewMap(5, 5);
            var cell = new IntVec3(2, 0, 2);
            Pawn pawn = SpawnHuman(map, cell);
            Thing bed = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Bed"));
            GenSpawn.Spawn(bed, cell, map);
            pawn.needs.rest!.CurLevel = 0.05f;

            RunTicks(10, pawn);

            Assert.True(pawn.Asleep);
            Assert.Equal(JobDefOf.LayDown, pawn.jobs.curJob?.def);
            Assert.Same(bed, pawn.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            Assert.True(map.reservationManager.IsReservedBy(pawn, bed));
            Assert.True(pawn.needs.rest!.lastRestEffectiveness > 1f, "A bed should rest a pawn faster than the bare ground.");
        }

        [Fact]
        public void Only_one_tired_pawn_claims_a_single_bed_the_other_sleeps_on_the_ground()
        {
            CoreMap map = NewMap(5, 5);
            var bedCell = new IntVec3(2, 0, 2);
            Thing bed = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Bed"));
            GenSpawn.Spawn(bed, bedCell, map);

            Pawn first = SpawnHuman(map, bedCell, "First");
            Pawn second = SpawnHuman(map, bedCell, "Second");
            first.needs.rest!.CurLevel = 0.05f;
            second.needs.rest!.CurLevel = 0.05f;

            RunTicks(50, first, second);

            bool firstHasBed = map.reservationManager.IsReservedBy(first, bed);
            bool secondHasBed = map.reservationManager.IsReservedBy(second, bed);
            Assert.True(firstHasBed ^ secondHasBed, "Exactly one of the two tired pawns should hold the only bed's reservation.");
            Assert.True(first.Asleep && second.Asleep, "Both pawns should be resting — one in the bed, the other on the ground.");
        }

        // ---- Scribe round trip ----

        [Fact]
        public void Job_tracker_current_job_queue_and_reservations_round_trip_through_Scribe()
        {
            CoreMap map = NewMap(6, 6);
            Pawn pawn = SpawnHuman(map, new IntVec3(0, 0, 0), "Miner");
            Thing rock = SpawnRock(map, new IntVec3(2, 0, 0));
            // Marked, as a settlement or a player would: a mining job ends once its cell carries no mark.
            map.designationManager.AddDesignation(new global::SimWorld.Designations.Designation(
                new LocalTargetInfo(rock.Position), global::SimWorld.Designations.DesignationDefOf.Mine));

            pawn.jobs.StartJob(new Job(JobDefOf.Mine, rock));
            Assert.NotNull(pawn.jobs.curJob);
            Assert.True(map.reservationManager.IsReservedBy(pawn, rock));

            var orderedWait = new Job(JobDefOf.GotoWander, new IntVec3(1, 0, 1)) { playerForced = true };
            pawn.jobs.QueueJob(orderedWait);

            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Pawn loadedPawn = (Pawn)loaded.mapPawns.AllPawns[0];
            Thing loadedRock = loaded.listerThings.ThingsOfDef(rock.def)[0];

            Assert.NotNull(loadedPawn.jobs.curJob);
            Assert.Equal(JobDefOf.Mine, loadedPawn.jobs.curJob!.def);
            Assert.Same(loadedRock, loadedPawn.jobs.curJob.GetTarget(TargetIndex.A).Thing);
            Assert.True(loaded.reservationManager.IsReservedBy(loadedPawn, loadedRock));

            Job? dequeued = loadedPawn.jobs.DequeueDirectedOrder();
            Assert.NotNull(dequeued);
            Assert.Equal(JobDefOf.GotoWander, dequeued!.def);
            Assert.Equal(new IntVec3(1, 0, 1), dequeued.GetTarget(TargetIndex.A).Cell);
            Assert.True(dequeued.playerForced);

            // The loaded job resumes (via a freshly rebuilt driver) rather than sitting inert: ticking it
            // eventually mines the rock out, same as a never-saved job would.
            RunTicks(2000, loadedPawn);
            Assert.True(loadedRock.Destroyed);
        }
    }
}
