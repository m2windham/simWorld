using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Director;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Things
{
    /// <summary>
    /// Mining wears rock down hit by hit (backlog item 52; RimWorld's <c>JobDriver_Mine</c> pick-hit loop).
    /// The dig used to be a flat 300-tick wait whatever the rock and whoever held the pick. These pin the four
    /// things real digging does: tougher rock and worse miners take longer, the wear stays on the rock
    /// (through an interruption and through a save), each miner is credited with the part they dug, and a
    /// mark taken off the rock stops the dig. Assertions are orderings, bands and exact relations between
    /// stat values, never the tuned literals.
    /// </summary>
    public class MiningWearTests : ContentTestBase
    {
        public MiningWearTests(CoreContentFixture content) : base(content)
        {
        }

        private static readonly IntVec3 RockCell = new IntVec3(3, 0, 3);

        private static CoreMap NewMap() => new CoreMap(8, 8, TerrainDefOf.Soil);

        private static ThingDef Def(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

        private static Pawn SpawnMiner(CoreMap map, int miningLevel, string name = "Miner", int x = 0)
        {
            Pawn p = NewHuman(name);
            SkillRecord? mining = p.skills?.GetSkill(SkillDefOf.Mining);
            if (mining != null)
            {
                mining.Level = miningLevel;
                // Halfway into the level, so the decay that unused skills of 10 and up take every few hundred
                // ticks does not drop a level mid-test and move the stats these tests compare.
                mining.xpSinceLastLevel = mining.XpRequiredForLevelUp / 2f;
            }
            GenSpawn.Spawn(p, new IntVec3(x, 0, 2), map);
            return p;
        }

        private static Mineable SpawnRock(CoreMap map, string defName)
        {
            var rock = (Mineable)ThingMaker.MakeThing(Def(defName));
            GenSpawn.Spawn(rock, RockCell, map);
            return rock;
        }

        private static Designation Mark(CoreMap map, Thing rock, DesignationSource source = DesignationSource.Settlement)
        {
            var des = new Designation(new LocalTargetInfo(rock.Position), DesignationDefOf.Mine, source);
            map.designationManager.AddDesignation(des);
            return des;
        }

        private static void Dig(Pawn miner, Thing rock) => miner.jobs.StartJob(new Job(JobDefOf.Mine, rock));

        /// <summary>Ticks until <paramref name="rock"/> is mined out, or -1 if it is still standing after the cap.</summary>
        private static int TicksToMineOut(Pawn miner, Thing rock, int cap = 6000)
        {
            for (int t = 1; t <= cap; t++)
            {
                RunTicks(1, miner);
                if (rock.Destroyed) return t;
            }
            return -1;
        }

        /// <summary>Runs until the rock has taken <paramref name="hits"/> pick hits, counted as drops in its hit points.</summary>
        private static void RunUntilHits(Pawn miner, Thing rock, int hits, int cap = 6000)
        {
            int seen = 0;
            int last = rock.HitPoints;
            for (int t = 0; t < cap && seen < hits && !rock.Destroyed; t++)
            {
                RunTicks(1, miner);
                if (rock.HitPoints < last)
                {
                    seen++;
                    last = rock.HitPoints;
                }
            }
            Assert.Equal(hits, seen);
        }

        // ---- the dig is the rock's toughness and the miner's speed ----

        [Fact]
        public void Granite_takes_longer_to_dig_than_sandstone_and_both_longer_than_the_old_flat_timer()
        {
            CoreMap soft = NewMap();
            Pawn a = SpawnMiner(soft, miningLevel: 10);
            Mineable sandstone = SpawnRock(soft, "Sandstone");
            Mark(soft, sandstone);
            Dig(a, sandstone);
            int sandstoneTicks = TicksToMineOut(a, sandstone);

            CoreMap hard = NewMap();
            Pawn b = SpawnMiner(hard, miningLevel: 10);
            Mineable granite = SpawnRock(hard, "Granite");
            Mark(hard, granite);
            Dig(b, granite);
            int graniteTicks = TicksToMineOut(b, granite);

            Assert.True(sandstoneTicks > 0 && graniteTicks > 0, $"Both should be dug out (sandstone {sandstoneTicks}, granite {graniteTicks}).");
            Assert.True(graniteTicks > sandstoneTicks, $"Granite ({graniteTicks} ticks) should take longer than sandstone ({sandstoneTicks}).");
            Assert.True(sandstoneTicks > 300, $"Even soft rock ({sandstoneTicks} ticks) is more than the old flat 300-tick wait.");
        }

        [Fact]
        public void A_better_miner_digs_the_same_rock_faster()
        {
            CoreMap m1 = NewMap();
            Pawn novice = SpawnMiner(m1, miningLevel: 0, name: "Novice");
            Mineable r1 = SpawnRock(m1, "Granite");
            Mark(m1, r1);
            Dig(novice, r1);
            int noviceTicks = TicksToMineOut(novice, r1);

            CoreMap m2 = NewMap();
            Pawn expert = SpawnMiner(m2, miningLevel: 20, name: "Expert");
            Mineable r2 = SpawnRock(m2, "Granite");
            Mark(m2, r2);
            Dig(expert, r2);
            int expertTicks = TicksToMineOut(expert, r2);

            Assert.True(JobDriver_Mine.TicksBetweenPickHits(expert) < JobDriver_Mine.TicksBetweenPickHits(novice));
            Assert.True(noviceTicks > 0 && expertTicks > 0);
            Assert.True(expertTicks < noviceTicks, $"A level-20 miner ({expertTicks}) should beat a level-0 one ({noviceTicks}).");
        }

        [Fact]
        public void Each_hit_wears_the_rock_down_and_the_last_one_brings_it_down()
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, miningLevel: 10);
            Mineable granite = SpawnRock(map, "Granite");
            Mark(map, granite);
            int full = granite.HitPoints;
            Assert.Equal(granite.MaxHitPoints, full);

            Dig(miner, granite);
            var seen = new List<int>();
            int last = full;
            for (int t = 0; t < 6000 && !granite.Destroyed; t++)
            {
                RunTicks(1, miner);
                if (!granite.Destroyed && granite.HitPoints < last)
                {
                    seen.Add(last - granite.HitPoints);
                    last = granite.HitPoints;
                }
            }

            Assert.True(granite.Destroyed);
            // Every hit but the last left the rock standing and took the same bite out of it.
            Assert.Equal(JobDriver_Mine.PickHitsToMine(granite.def) - 1, seen.Count);
            Assert.All(seen, d => Assert.Equal(JobDriver_Mine.DamagePerPickHit(granite.def), d));
        }

        [Fact]
        public void Plain_rock_gives_way_faster_per_hit_point_than_an_ore_vein()
        {
            Assert.True(JobDriver_Mine.DamagePerPickHit(Def("Granite")) > JobDriver_Mine.DamagePerPickHit(Def("MineableSteel")));
            // Every rock that drops a chunk is plain rock; every vein and collapsed rock is not.
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.mineable))
            {
                bool plain = def.mineableThing != null && def.mineableThing.defName.StartsWith("Chunk", StringComparison.Ordinal);
                Assert.True(plain == def.isNaturalRock, $"{def.defName}: isNaturalRock should be {plain}.");
            }
        }

        // ---- the wear stays ----

        [Fact]
        public void An_interrupted_dig_leaves_the_rock_worn_and_the_next_miner_finishes_it_sooner()
        {
            CoreMap fresh = NewMap();
            Pawn control = SpawnMiner(fresh, miningLevel: 10);
            Mineable untouched = SpawnRock(fresh, "Granite");
            Mark(fresh, untouched);
            Dig(control, untouched);
            int fromFresh = TicksToMineOut(control, untouched);

            CoreMap map = NewMap();
            Pawn first = SpawnMiner(map, miningLevel: 10, name: "First");
            Mineable granite = SpawnRock(map, "Granite");
            Mark(map, granite);
            Dig(first, granite);
            RunUntilHits(first, granite, 6);
            first.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            int worn = granite.HitPoints;
            // Unmarked while it waits, so nobody's ordinary work takes it up again in the meantime.
            map.designationManager.TryRemoveDesignation(RockCell, DesignationDefOf.Mine);
            RunTicks(500, first);

            Assert.False(granite.Destroyed);
            Assert.True(worn < granite.MaxHitPoints);
            Assert.Equal(worn, granite.HitPoints);

            Mark(map, granite);
            Dig(first, granite);
            int fromWorn = TicksToMineOut(first, granite);
            Assert.True(fromFresh > 0 && fromWorn > 0);
            Assert.True(fromWorn < fromFresh, $"Picking up a worn rock ({fromWorn} ticks) should be quicker than a fresh one ({fromFresh}).");
        }

        [Fact]
        public void An_interrupted_miner_still_learned_from_the_swinging()
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, miningLevel: 0);
            SkillRecord mining = miner.skills!.GetSkill(SkillDefOf.Mining)!;
            float before = mining.xpSinceLastLevel;
            Mineable granite = SpawnRock(map, "Granite");
            Mark(map, granite);

            Dig(miner, granite);
            RunUntilHits(miner, granite, 2);
            miner.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);

            Assert.False(granite.Destroyed);
            Assert.True(mining.xpSinceLastLevel > before, "Mining is learned while the pick swings, not only when the rock falls.");
        }

        [Fact]
        public void Wear_and_credit_are_kept_through_a_save()
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, miningLevel: 8);
            Mineable vein = SpawnRock(map, "MineableSteel");
            Mark(map, vein);
            Dig(miner, vein);
            RunUntilHits(miner, vein, 3);
            int hp = vein.HitPoints;
            float credit = vein.YieldPct;
            Assert.True(hp < vein.MaxHitPoints);
            Assert.True(credit > 0f);

            string xml = Scribe.SaveToString(map, "map");
            Pawn.ResetThingIdCounter();
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            var loadedVein = (Mineable)loaded.listerThings.ThingsOfDef(Def("MineableSteel"))[0];
            Assert.Equal(hp, loadedVein.HitPoints);
            Assert.Equal(credit, loadedVein.YieldPct, 5);
            Assert.NotNull(loaded.designationManager.DesignationAt(loadedVein.Position, DesignationDefOf.Mine));

            var loadedMiner = (Pawn)loaded.mapPawns.AllPawns[0];
            RunTicks(4000, loadedMiner);
            Assert.True(loadedVein.Destroyed, "The miner should finish the vein after the load.");
            Assert.True(loaded.listerThings.ThingsOfDef(Def("IronOre")).Sum(t => t.stackCount) > 0);
        }

        // ---- each miner is credited with what they dug ----

        [Fact]
        public void Two_miners_are_each_credited_with_the_part_they_dug()
        {
            CoreMap map = NewMap();
            Pawn novice = SpawnMiner(map, miningLevel: 0, name: "Novice", x: 0);
            Pawn expert = SpawnMiner(map, miningLevel: 20, name: "Expert", x: 1);
            Mineable vein = SpawnRock(map, "MineableSteel");
            Mark(map, vein);
            int max = vein.MaxHitPoints;
            float noviceYield = novice.GetStatValue(MiningStatDefOf.MiningYield);
            float expertYield = expert.GetStatValue(MiningStatDefOf.MiningYield);
            Assert.True(expertYield > noviceYield);

            Dig(novice, vein);
            RunUntilHits(novice, vein, 3);
            novice.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
            int dugByNovice = max - vein.HitPoints;
            Assert.Equal((float)dugByNovice / max * noviceYield, vein.YieldPct, 4);

            // Run the expert to the second-to-last hit, so the credit can be read before the vein is gone.
            Dig(expert, vein);
            int hitsLeft = (vein.HitPoints + JobDriver_Mine.DamagePerPickHit(vein.def) - 1) / JobDriver_Mine.DamagePerPickHit(vein.def);
            RunUntilHits(expert, vein, hitsLeft - 1);
            int dugByExpert = max - dugByNovice - vein.HitPoints;
            float expected = (float)dugByNovice / max * noviceYield + (float)dugByExpert / max * expertYield;
            Assert.Equal(expected, vein.YieldPct, 4);
            // Mixed credit sits strictly between what either would have earned alone for the dug part.
            Assert.InRange(vein.YieldPct, (float)(dugByNovice + dugByExpert) / max * noviceYield, (float)(dugByNovice + dugByExpert) / max * expertYield);
        }

        [Fact]
        public void A_whole_vein_dug_by_one_miner_pays_that_miners_share_of_it()
        {
            // Over many veins, a beginner's take is about their MiningYield times the vein, an expert's all of it.
            UseMedium();
            int byNovice = 0, byExpert = 0;
            const int Veins = 40;
            for (int i = 0; i < Veins; i++)
            {
                byNovice += MineOneVein(0);
                byExpert += MineOneVein(20);
            }
            ThingDef def = Def("MineableSteel");
            Assert.True(byExpert > byNovice);
            Assert.InRange(byExpert, (int)(Veins * def.mineableYield * 0.9f), Veins * def.mineableYield);
        }

        private static void UseMedium() =>
            Find.Storyteller = new Storyteller(StorytellerDefOf.Cassandra_Classic, DefDatabase<DifficultyDef>.GetNamed("Medium"));

        private static int MineOneVein(int level)
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, level);
            Mineable vein = SpawnRock(map, "MineableSteel");
            Mark(map, vein);
            Dig(miner, vein);
            Assert.True(TicksToMineOut(miner, vein) > 0);
            return map.listerThings.ThingsOfDef(Def("IronOre")).Sum(t => t.stackCount);
        }

        // ---- a cancelled mark stops the dig ----

        [Fact]
        public void Taking_the_mark_off_stops_the_dig_and_leaves_the_rock_as_worn_as_it_was()
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, miningLevel: 10);
            Mineable granite = SpawnRock(map, "Granite");
            Designation mark = Mark(map, granite);

            Dig(miner, granite);
            RunUntilHits(miner, granite, 2);
            Assert.Equal(JobDefOf.Mine, miner.jobs.curJob?.def);

            map.designationManager.RemoveDesignation(mark);
            RunTicks(2, miner);
            int worn = granite.HitPoints;
            RunTicks(1000, miner);

            Assert.NotEqual(JobDefOf.Mine, miner.jobs.curJob?.def);
            Assert.False(granite.Destroyed, "With its mark gone, nobody should finish the rock.");
            Assert.Equal(worn, granite.HitPoints);
            Assert.True(worn < granite.MaxHitPoints);
        }

        [Fact]
        public void An_unmarked_rock_is_not_dug_unless_the_player_ordered_it()
        {
            CoreMap map = NewMap();
            Pawn miner = SpawnMiner(map, miningLevel: 10);
            Mineable sandstone = SpawnRock(map, "Sandstone");

            Dig(miner, sandstone);
            RunTicks(1500, miner);
            Assert.False(sandstone.Destroyed, "A job on an unmarked rock should end without digging it.");
            Assert.Equal(sandstone.MaxHitPoints, sandstone.HitPoints);

            miner.jobs.StartJob(new Job(JobDefOf.Mine, sandstone) { playerForced = true });
            Assert.True(TicksToMineOut(miner, sandstone) > 0, "A player's direct order names the rock itself and needs no mark.");
        }
    }
}
