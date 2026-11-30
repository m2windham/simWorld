using System.Collections.Generic;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Reserves a mineable edifice, walks adjacent to it, digs for a while, then mines it out (RimWorld:
    /// <c>RimWorld.JobDriver_Mine</c>, trimmed — the dig is a flat wait rather than
    /// <c>MiningSpeed</c>-scaled progress against the rock's hit points).
    /// <para/>
    /// <b>The yield goes through <see cref="Mineable.DestroyMined"/></b> — the single path that turns a
    /// mined-out edifice into items, the way <see cref="Building.Plant.Harvest"/> is the single path for a
    /// crop. Until this module that call did not exist: the toil below called <c>rock.Destroy(KillFinalize)</c>
    /// and spawned nothing at all, while this comment claimed the opposite ("no mining yield spawned yet since
    /// no mined-resource ThingDefs exist in content"). That claim was false when it was written —
    /// <c>Buildings_Natural.xml</c> already declared <c>MineableSteel</c> dropping 60 <c>Steel</c>, and
    /// <c>Steel</c> already had construction and crafting recipes waiting on it — so a citizen mined for
    /// hundreds of ticks and the settlement gained nothing.
    /// </summary>
    public sealed class JobDriver_Mine : JobDriver
    {
        /// <summary>RimWorld's real duration scales with the Mining skill and a MiningSpeed stat; simplified
        /// to a flat constant, pinned by this module's own tests rather than by a sourced number.</summary>
        public const int MineDurationTicks = 300;

        /// <summary>
        /// Only rock is mined. The work givers only ever hand this job out for a mineable edifice, but a player's
        /// direct order (<c>Map.View.MapCommands.OrderJob</c>) takes any target and leaves it to the job to fail
        /// when it cannot be done, and the host aims an order at whoever stands on the clicked cell. Without this,
        /// "mine" aimed at a neighbour, a muffalo, a berry bush or the miner themselves ran to the end and removed
        /// the target outright with <see cref="DestroyMode.KillFinalize"/>: a person erased, not killed, left on the
        /// roster and on the map as a destroyed thing. RimWorld cannot get there, because its order menu offers
        /// mining only on a cell that holds a mineable rock; this is the same rule, held by the job instead of the
        /// menu. A rock that is already gone is the existing despawn check's case.
        /// </summary>
        private bool NotMineable()
        {
            Thing? target = job.GetTarget(TargetIndex.A).Thing;
            return target == null || !target.def.mineable;
        }

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        public override IEnumerable<Toil> MakeNewToils()
        {
            Toil reserve = Toils_Reserve.Reserve(TargetIndex.A);
            reserve.FailOn(NotMineable);
            yield return reserve;

            Toil gotoRock = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoRock.FailOn(NotMineable);
            yield return gotoRock;

            Toil dig = Toils_General.Wait(MineDurationTicks);
            dig.FailOnDespawnedOrNull(TargetIndex.A);
            dig.FailOn(NotMineable);
            yield return dig;

            yield return Toils_General.Do(() =>
            {
                Thing? rock = job.GetTarget(TargetIndex.A).Thing;
                if (rock == null || rock.Destroyed || NotMineable()) return;
                // Asked again, here, where the map is the one the collapse would actually see. The gate
                // WorkGiver_Miner applies when it hands this job out goes stale while the miner walks: a
                // settlement mines with twenty-five people at once on the same seam, and one neighbour taken
                // in the meantime is all it takes to leave this cell holding a ceiling up. Measured across
                // three seeds and eight days with the gate only at hand-out: twelve thousand cells mined,
                // fifty-two of them still brought a roof down. Refusing here simply ends the job with the
                // rock still standing; the giver then declines it too, so the miner picks another and there
                // is no loop. See Building.RoofCollapseUtility.WouldCollapseRoofIfRemoved for the rule.
                if (Building.RoofCollapseUtility.WouldCollapseRoofIfRemoved(rock)) return;
                // Mining removes the rock outright rather than damaging it through TakeDamage/HitPoints —
                // matching Buildings_Natural.xml's own comment that useHitPoints/destroyable model ordinary
                // damage, and mining is deliberately not that.
                if (rock is Mineable mineable)
                {
                    mineable.DestroyMined(pawn);
                }
                else
                {
                    // A mineable Def whose thingClass is not Mineable: no yield to give, so the old
                    // behaviour (remove it and move on) is still the right one. Content cannot reach this
                    // today — a test asserts every mineable Def in content is a Mineable — and it stays
                    // rather than throwing, because a job driver is the wrong place to fail a content bug.
                    rock.Destroy(DestroyMode.KillFinalize);
                }
            });
        }
    }
}
