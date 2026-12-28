using System;

using SimWorld.Pawns;

namespace SimWorld.Crafting
{
    /// <summary>
    /// Who the armoury arms: a baby takes up no weapon and wears no armour, so the armoury makes none for one.
    /// <para/>
    /// <b>Why.</b> Every count the armoury sized a bill by (<see cref="Armoury.WouldTakeUpRanged"/>,
    /// <see cref="Armoury.WouldWear"/>, <see cref="MaterialLadder.WouldTradeUp"/> and
    /// <see cref="OutfittingInitiative"/>'s own) took an empty-handed citizen able to do violence as one who would
    /// take up a weapon, and a baby is both. Measured on the metal lane's arc run, seed 40/202 from the day-180
    /// save: nine babies and toddlers held the great bow bill at nine, the nine bows lay in the stockpile with
    /// nobody to take them, and each time a musket or rifle took over the bench the bill was dropped and the nine
    /// were banked, to be made again when it came back. The ledger stood at 130 great bows by day 510 against 37
    /// with no metal coming in, and the storyteller prices a raid on the ledger's wealth.
    /// <para/>
    /// <b>Ported.</b> RimWorld's baby (Biotech, <c>DevelopmentalStage.Baby</c>) cannot equip a weapon; children and
    /// teenagers can. The stage is read off the race's own life stage, as <c>OfficeSelectionWorker</c> reads
    /// adulthood, so a race whose babies are a different stage needs no code here.
    /// <para/>
    /// <b>No arms for small children either (backlog 94, Dec 28).</b> This used to arm everyone past the baby stage,
    /// so the smith made a bow or a club for every three year old and the child carried it to the gate. Real villages
    /// did not arm small children: boys were trained to arms from their early teens, and a child of five with a spear
    /// was a burden to the defence, not a defender. So the armoury arms and armours only from the teenager stage
    /// (13), the same line <c>AI.SparedChildren</c> draws for whom a raider will pick as a target and
    /// <c>AI.TurnOut</c> draws for who hides. A child under 13 picks up no weapon and is counted for no bow, blade or
    /// armour. Everyday clothes are not armour, and children are still counted for those
    /// (<see cref="OutfittingInitiative"/>).
    /// </summary>
    public static class ArmsBearers
    {
        /// <summary>Whether <paramref name="pawn"/> is old enough to bear arms: a teenager or older, one the armoury
        /// would arm or armour. Babies and children under the teenager stage are not.</summary>
        public static bool OldEnough(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            LifeStageDef? stage = pawn.ageTracker?.CurLifeStage;
            if (stage == null) return true;
            if (stage.developmentalStage == DevelopmentalStage.Baby || stage.alwaysDowned) return false;
            return !AI.SparedChildren.IsSmallChild(pawn);
        }
    }
}
