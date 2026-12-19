using System;
using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// The enemy dead give up their arms and metal armour before they are covered or burned (system:
    /// crafting.materialladder).
    ///
    /// <para/><b>Why.</b> A stranger's body went into the dump pit or onto the pyre with its spear in its hand and
    /// its mail on its back, so every raid a town beat off left it no richer in the one thing a town at war cannot
    /// trade for: metal. Victors have always stripped the fallen. The arms of the beaten were spoils, carried by the
    /// winners or melted down for their bronze and iron, from the founders' hoards of the bronze age to the iron
    /// a medieval army's smiths reworked.
    ///
    /// <para/><b>What is taken.</b> Every weapon, and each worn piece that holds metal (<see cref="Salvage.MetalContent"/>).
    /// Clothes stay on the dead. The pieces are laid on the cell where the body lies, as RimWorld drops a pawn's gear
    /// where it falls; a citizen who would fight better with one takes it up, haulers carry the rest to the stores,
    /// and <see cref="SalvageInitiative"/> melts down what nobody needs when the town wants its metal. Only a stranger's
    /// body is stripped: the town's own dead are buried in what they wore.
    ///
    /// <para/>Not RimWorld's: its player strips bodies by hand. Stateless.
    /// </summary>
    public static class SpoilsOfBattle
    {
        /// <summary>Takes the arms and metal armour off <paramref name="body"/>'s pawn and lays them at
        /// <paramref name="cell"/>. Returns the pieces laid down.</summary>
        public static int Strip(Corpse body, IntVec3 cell, Map.Map map)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            if (map == null) throw new ArgumentNullException(nameof(map));
            Pawn? dead = body.InnerPawn;
            if (dead == null || !dead.RaceProps.Humanlike || PawnUtility.IsColonist(dead)) return 0;

            int laid = 0;
            if (dead.equipment != null)
            {
                var held = new List<ThingWithComps>(dead.equipment.AllEquipmentListForReading);
                for (int i = 0; i < held.Count; i++)
                {
                    if (!dead.equipment.RemoveEquipment(held[i])) continue;
                    GenSpawn.Spawn(held[i], cell, map);
                    laid++;
                }
            }
            if (dead.apparel != null)
            {
                var worn = new List<ThingWithComps>(dead.apparel.WornApparel);
                for (int i = 0; i < worn.Count; i++)
                {
                    if (Salvage.MetalContent(worn[i].def, worn[i].Stuff).Count == 0) continue;
                    if (!dead.apparel.RemoveApparel(worn[i])) continue;
                    GenSpawn.Spawn(worn[i], cell, map);
                    laid++;
                }
            }
            return laid;
        }
    }
}
