using System.Collections.Generic;

using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Defs;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Walks to a piece of apparel, takes a moment to put it on, drops whatever worn piece it conflicts with
    /// where the pawn stands, and wears it (RimWorld: <c>RimWorld.JobDriver_Wear</c>).
    ///
    /// <para/><b>Recalled:</b> RimWorld's wait is the apparel's <c>EquipDelay</c> stat in seconds. This port
    /// has no <c>EquipDelay</c> stat, so every piece takes <see cref="WearDurationTicks"/>; the tests pin that
    /// dressing takes time and ends dressed, not the number.
    /// </summary>
    public sealed class JobDriver_Wear : JobDriver
    {
        /// <summary>Stand-in for <c>EquipDelay</c> x 60 ticks (recalled, unsourced).</summary>
        public const int WearDurationTicks = 120;

        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        /// <summary>
        /// True when the target is not loose apparel. The giver only ever picks some, but a player's order can name
        /// anything (<c>MapCommands.OrderJob</c> leaves a wrong target to the driver), and the last toil despawns
        /// whatever it is handed: ordered at a person or a building, it lifted the target off the map and then
        /// threw because it had no apparel properties, leaving the thing gone from the world.
        /// </summary>
        private bool NotApparel()
        {
            Thing? t = job.GetTarget(TargetIndex.A).Thing;
            return t == null || t == pawn || t.def.category != ThingCategory.Item || !t.def.IsApparel;
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            Toil gotoApparel = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell);
            gotoApparel.FailOnDespawnedOrNull(TargetIndex.A);
            gotoApparel.FailOn(NotApparel);
            yield return gotoApparel;
            Toil wait = Toils_General.Wait(WearDurationTicks);
            wait.FailOnDespawnedOrNull(TargetIndex.A);
            wait.FailOn(NotApparel);
            yield return wait;
            yield return Toils_General.Do(() =>
            {
                if (NotApparel() || job.GetTarget(TargetIndex.A).Thing is not ThingWithComps apparel || !apparel.Spawned) return;
                Map.Map map = apparel.Map!;
                apparel.DeSpawn();
                DropConflicting(pawn, apparel, map);
                pawn.apparel.Wear(apparel);
            });
        }

        /// <summary>Takes off and drops every worn piece the new one conflicts with (RimWorld: the
        /// <c>pawn.apparel.TryDrop</c> loop in <c>JobDriver_Wear</c>'s finishing toil). Shared with
        /// <see cref="JobDriver_DressPatient"/>, where the wearer is somebody else's patient.</summary>
        internal static void DropConflicting(Pawn wearer, ThingWithComps apparel, Map.Map map)
        {
            IReadOnlyList<ThingWithComps> worn = wearer.apparel.WornApparel;
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                ThingWithComps old = worn[i];
                if (old.def.apparel == null || !old.def.apparel.ConflictsWith(apparel.def.apparel!)) continue;
                wearer.apparel.RemoveApparel(old);
                // A worn-out piece is cut up for rags, not left lying: nobody puts it back on, and lying about it
                // would count as stock against the very bill that made its replacement (Pawns.ApparelWear).
                if (Pawns.ApparelWear.IsWorn(old)) old.Destroy(DestroyMode.Vanish);
                else GenSpawn.Spawn(old, wearer.Position, map);
            }
        }
    }
}
