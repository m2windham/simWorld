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
    /// </summary>
    public static class ArmsBearers
    {
        /// <summary>Whether <paramref name="pawn"/> is past the baby stage: one the armoury would arm or armour.</summary>
        public static bool OldEnough(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            LifeStageDef? stage = pawn.ageTracker?.CurLifeStage;
            return stage == null || (stage.developmentalStage != DevelopmentalStage.Baby && !stage.alwaysDowned);
        }
    }
}
