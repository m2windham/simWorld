using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.AI
{
    /// <summary>
    /// A child under the arms-bearing age who still holds a weapon, or wears armour, puts it down where it stands, and
    /// the haulers carry it to the stores (backlog 94, after PR 254).
    /// <para/>
    /// <b>Why.</b> PR 254 stopped the armoury arming children under 13 (<see cref="Crafting.ArmsBearers.OldEnough"/>):
    /// no weapon pickup, no armour counted, no salvage. A child who already held a bow from before that (a save from an
    /// older build), or a hide coat it put on from the floor, kept it, and went on carrying it to the gate. A village
    /// that did not arm its children did not leave a spear in a five year old's hands either: a grown-up took it off
    /// them and put it back with the rest. This is that, done by the child: it lays the weapon and any armour at its
    /// feet, and the things go back into the town's stock for a grown-up to take up.
    /// <para/>
    /// Everyday clothes stay on: only a weapon and armour (<see cref="Crafting.Armoury.IsArmour"/>) are put down.
    /// </summary>
    public sealed class JobGiver_LayDownArms : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (pawn.Map == null || !pawn.RaceProps.Humanlike || pawn.Downed) return null;
            // The town's own children; a stranger's gear is their own people's business.
            if (pawn.Faction != null && !PawnUtility.IsColonist(pawn)) return null;
            if (Crafting.ArmsBearers.OldEnough(pawn) || !HoldsArms(pawn)) return null;
            return new Job(LayDownArmsJobDefOf.LayDownArms);
        }

        /// <summary>Whether <paramref name="pawn"/> holds a weapon or wears a piece of armour.</summary>
        public static bool HoldsArms(Pawn pawn)
        {
            if (pawn.equipment != null && pawn.equipment.AllEquipmentListForReading.Count > 0) return true;
            if (pawn.apparel == null) return false;
            IReadOnlyList<ThingWithComps> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++) if (Crafting.Armoury.IsArmour(worn[i].def)) return true;
            return false;
        }
    }

    /// <summary>Lays every weapon and piece of armour the pawn has at its feet (<see cref="JobGiver_LayDownArms"/>).
    /// Instant, as RimWorld's own drop of equipment is.</summary>
    public sealed class JobDriver_LayDownArms : JobDriver
    {
        public override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_General.Do(() => LayDown(pawn));
        }

        /// <summary>Puts <paramref name="pawn"/>'s weapons and armour on its cell. Returns how many things it put down.</summary>
        public static int LayDown(Pawn pawn)
        {
            Map.Map? map = pawn.Map;
            if (map == null) return 0;
            int laid = 0;
            if (pawn.equipment != null)
            {
                var held = new List<ThingWithComps>(pawn.equipment.AllEquipmentListForReading);
                for (int i = 0; i < held.Count; i++)
                {
                    if (!pawn.equipment.RemoveEquipment(held[i])) continue;
                    GenSpawn.Spawn(held[i], pawn.Position, map);
                    laid++;
                }
            }
            if (pawn.apparel != null)
            {
                var worn = new List<ThingWithComps>(pawn.apparel.WornApparel);
                for (int i = 0; i < worn.Count; i++)
                {
                    if (!Crafting.Armoury.IsArmour(worn[i].def) || !pawn.apparel.RemoveApparel(worn[i])) continue;
                    // Worn-out armour is scrapped, as JobDriver_Wear does when it takes a piece off, so it never counts as stock.
                    if (Pawns.ApparelWear.IsWorn(worn[i])) worn[i].Destroy(DestroyMode.Vanish);
                    else GenSpawn.Spawn(worn[i], pawn.Position, map);
                    laid++;
                }
            }
            return laid;
        }
    }

    /// <summary>The job <see cref="JobGiver_LayDownArms"/> issues, in its own <c>[DefOf]</c> class (CLAUDE.md).</summary>
    [DefOf]
    public static class LayDownArmsJobDefOf
    {
        /// <summary>A child puts down a weapon or armour (<see cref="JobDriver_LayDownArms"/>).</summary>
        public static JobDef LayDownArms = null!;
    }
}
