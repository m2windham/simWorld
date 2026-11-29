using System.Collections.Generic;

using SimWorld.Map;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// Walks to a weapon and takes it up as primary, dropping any primary already carried where the pawn
    /// stands (RimWorld: <c>RimWorld.JobDriver_Equip</c>; the drop is RimWorld's
    /// <c>Pawn_EquipmentTracker.MakeRoomFor</c>). RimWorld's equip is instant once there, and so is this.
    /// </summary>
    public sealed class JobDriver_Equip : JobDriver
    {
        public override bool TryMakePreToilReservations() =>
            pawn.Map != null && pawn.Map.reservationManager.CanReserve(pawn, job.GetTarget(TargetIndex.A));

        /// <summary>
        /// True when the target is not a weapon lying loose. The givers only ever pick one, but a player's order
        /// can name anything (<c>MapCommands.OrderJob</c> leaves a wrong target to the driver), and the hand-over
        /// below despawns whatever it is handed: ordered at a person, it lifted that person off the map and then
        /// threw trying to drop the old weapon at the cell they no longer had.
        /// </summary>
        private bool NotAWeapon()
        {
            Thing? t = job.GetTarget(TargetIndex.A).Thing;
            return t == null || t == pawn || !t.def.IsWeapon;
        }

        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Reserve.Reserve(TargetIndex.A);
            Toil gotoWeapon = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell);
            gotoWeapon.FailOnDespawnedOrNull(TargetIndex.A);
            gotoWeapon.FailOn(NotAWeapon);
            yield return gotoWeapon;
            yield return Toils_General.Do(() =>
            {
                if (NotAWeapon() || job.GetTarget(TargetIndex.A).Thing is not ThingWithComps weapon || !weapon.Spawned) return;
                Map.Map map = weapon.Map!;
                weapon.DeSpawn();
                ThingWithComps? old = pawn.equipment.Primary;
                if (old != null)
                {
                    pawn.equipment.RemoveEquipment(old);
                    GenSpawn.Spawn(old, pawn.Position, map);
                }
                pawn.equipment.AddEquipment(weapon);
            });
        }
    }
}
