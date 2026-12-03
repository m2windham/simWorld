using System;
using System.Collections.Generic;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Stats;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.AI
{
    /// <summary>
    /// Reserves a marked rock, walks adjacent to it, swings a pick at it until its hit points run out, and
    /// mines it out (RimWorld: <c>RimWorld.JobDriver_Mine</c>).
    ///
    /// <para/><b>The dig is the rock's hit points, not a timer.</b> This used to wait a flat 300 ticks and
    /// then remove the rock, so a granite wall and a thin vein cost the same and a master miner was no
    /// quicker than a beginner. Now, as in RimWorld, every <c>round(100 ÷ MiningSpeed)</c> ticks the miner
    /// lands one pick hit (<see cref="BaseTicksBetweenPickHits"/>), a hit deals 80 damage to plain rock and
    /// 40 to anything else, and the hit that finds no more than a hit's worth left mines the rock out through
    /// <see cref="Mineable.DestroyMined"/>. Granite (900 hit points) is twelve hits, sandstone five, an iron
    /// vein (300) eight: 500 to 1,200 ticks for an average miner where the timer was 300. The damage stays
    /// on the rock, and is saved with it, so a dig that is interrupted is picked up where it was left.
    ///
    /// <para/><b>Each miner is credited with what they dug.</b> The hit is <see cref="MiningDamageDefOf.Mining"/>
    /// damage with the miner as instigator, which <see cref="Mineable.TakeDamage"/> turns into a share of the
    /// vein's yield scaled by that miner's MiningYield; the last hit credits exactly what was left.
    ///
    /// <para/><b>Experience is continuous.</b> RimWorld teaches mining one tick at a time while the pick
    /// swings (<see cref="LearnXpPerTick"/>), not in a lump when the rock gives way.
    ///
    /// <para/><b>The job needs its mark.</b> The job ends the moment its cell stops carrying a
    /// <see cref="DesignationDefOf.Mine"/> mark, exactly as RimWorld's <c>FailOnCellMissingDesignation</c>
    /// does: someone cancelled it, or the settlement withdrew it. A player's direct order
    /// (<see cref="Job.playerForced"/>, "you, dig that rock") carries its choice of rock in the order itself
    /// and needs no mark.
    ///
    /// <para/><b>Only rock is mined.</b> A direct order takes any target, and the host aims an order at
    /// whoever stands on the clicked cell; without the guard, "mine" aimed at a neighbour removed them
    /// outright. RimWorld's order menu offers mining only on rock; this is the same rule, held by the job.
    ///
    /// <para/><b>The roof guard is asked at every hit</b> (<see cref="Building.RoofCollapseUtility.WouldCollapseRoofIfRemoved"/>).
    /// A dig is hundreds of ticks now, and a neighbour taken in the meantime can leave this cell holding a
    /// ceiling up; refusing ends the job with the rock standing and still marked, and the giver then
    /// declines it too, so there is no loop.
    ///
    /// <para/><b>Not ported:</b> the effecter and progress bar (the host draws from state), struck-ore
    /// letters (no fog), records and tales, and <c>ticksToPickHit</c> on save (no driver here is saved; a
    /// miner loaded mid-swing starts the swing over, at most one hit's delay).
    /// </summary>
    public sealed class JobDriver_Mine : JobDriver
    {
        /// <summary>Ticks between pick hits at a <c>MiningSpeed</c> of 1 (RimWorld: <c>JobDriver_Mine.BaseTicksBetweenPickHits</c>).</summary>
        public const int BaseTicksBetweenPickHits = 100;

        /// <summary>Damage one pick hit does to plain rock (RimWorld: <c>BaseDamagePerPickHit_NaturalRock</c>).</summary>
        public const int BaseDamagePerPickHit_NaturalRock = 80;

        /// <summary>Damage one pick hit does to anything else, an ore vein or collapsed rock (RimWorld:
        /// <c>BaseDamagePerPickHit_NotNaturalRock</c>).</summary>
        public const int BaseDamagePerPickHit_NotNaturalRock = 40;

        /// <summary>Mining experience per tick of swinging (RimWorld: the literal <c>0.07f</c> in the mine toil).</summary>
        public const float LearnXpPerTick = 0.07f;

        private int ticksToPickHit = -1000;

        private Thing? Rock => job.GetTarget(TargetIndex.A).Thing;

        private bool NotMineable()
        {
            Thing? target = Rock;
            return target == null || !target.def.mineable;
        }

        /// <summary>RimWorld's <c>FailOnCellMissingDesignation(TargetIndex.A, DesignationDefOf.Mine)</c>,
        /// except for a player's direct order (see the class doc).</summary>
        private bool MarkGone()
        {
            if (job.playerForced) return false;
            Map.Map? map = pawn.Map;
            if (map == null) return true;
            return map.designationManager.DesignationAt(job.GetTarget(TargetIndex.A).Cell, DesignationDefOf.Mine) == null;
        }

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil reserve = Toils_Reserve.Reserve(TargetIndex.A);
            reserve.FailOn(NotMineable);
            reserve.FailOn(MarkGone);
            yield return reserve;

            Toil gotoRock = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoRock.FailOn(NotMineable);
            gotoRock.FailOn(MarkGone);
            yield return gotoRock;

            Toil mine = new Toil { defaultCompleteMode = ToilCompleteMode.Never };
            mine.tickAction = MineTick;
            mine.FailOnDespawnedOrNull(TargetIndex.A);
            mine.FailOn(NotMineable);
            mine.FailOn(MarkGone);
            // RimWorld's FailOnCannotTouch: still standing next to it. Eight-way adjacency is what reaching a
            // rock with PathEndMode.Touch means, and checking it is two subtractions a tick.
            mine.FailOn(() =>
            {
                Thing? rock = Rock;
                if (rock == null) return true;
                IntVec3 d = rock.Position - pawn.Position;
                return Math.Abs(d.x) > 1 || Math.Abs(d.z) > 1;
            });
            yield return mine;
        }

        /// <summary>One tick of swinging: learn, count down to the next hit, land it.</summary>
        private void MineTick()
        {
            Thing? rock = Rock;
            if (rock == null || rock.Destroyed) return;

            if (ticksToPickHit < -100) ResetTicksToPickHit();

            pawn.skills?.Learn(SkillDefOf.Mining, LearnXpPerTick);

            ticksToPickHit--;
            if (ticksToPickHit > 0) return;

            if (Building.RoofCollapseUtility.WouldCollapseRoofIfRemoved(rock))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int damage = DamagePerPickHit(rock.def);
            if (rock.HitPoints > damage)
            {
                rock.TakeDamage(new DamageInfo(MiningDamageDefOf.Mining, damage, instigator: pawn));
            }
            else if (rock is Mineable mineable)
            {
                // The last hit: whatever is left is what it does, and the miner is credited for exactly that.
                if (mineable.def.mineableYieldWasteable) mineable.Notify_TookMiningDamage(mineable.HitPoints, pawn);
                mineable.HitPoints = 0;
                mineable.DestroyMined(pawn);
            }
            else
            {
                // A mineable def whose thingClass is not Mineable: content cannot reach it (a test asserts every
                // mineable def is a Mineable), and ordinary damage cannot destroy it, so remove it rather than
                // swing at it forever.
                rock.Destroy(DestroyMode.KillFinalize);
            }

            if (rock.Destroyed)
            {
                ReadyForNextToil();
                return;
            }
            ResetTicksToPickHit();
        }

        private void ResetTicksToPickHit() => ticksToPickHit = TicksBetweenPickHits(pawn);

        /// <summary>Damage one hit does to <paramref name="def"/>: 80 for plain rock, 40 otherwise.</summary>
        public static int DamagePerPickHit(ThingDef def) =>
            def.isNaturalRock ? BaseDamagePerPickHit_NaturalRock : BaseDamagePerPickHit_NotNaturalRock;

        /// <summary>Ticks between this miner's pick hits: <c>round(100 ÷ MiningSpeed)</c> (RimWorld:
        /// <c>JobDriver_Mine.ResetTicksToPickHit</c>). The stat is floored by its own <c>minValue</c>.</summary>
        public static int TicksBetweenPickHits(Pawn miner) =>
            Math.Max(1, (int)Math.Round(BaseTicksBetweenPickHits / miner.GetStatValue(StatDefOf.MiningSpeed)));

        /// <summary>Hits a fresh rock of <paramref name="def"/> takes to dig out.</summary>
        public static int PickHitsToMine(ThingDef def) =>
            (def.BaseMaxHitPoints + DamagePerPickHit(def) - 1) / DamagePerPickHit(def);
    }
}
