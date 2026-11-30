using System;
using System.Collections.Generic;

using SimWorld.AI.Group;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// When a raid is on the map, every armed grown citizen turns out against it, wherever on the map they are;
    /// a child does not take up a fight at range at all.
    /// <para/>
    /// <b>Why.</b> Who meets a raid was whoever happened to be within <see cref="CombatAITuning.TargetAcquireRadius"/>
    /// of a raider when it came: the woodcutters on one side of town met it, the farmers on the other went on
    /// farming. Measured on the metal lane's arc runs (seed 20/99, threats on, a probe of every raid): every
    /// citizen of fighting age was armed in all twenty-seven raids of the first 270 days, and in raid after raid
    /// eight to eighteen of twenty-five fought; in the raids that killed, seven or eight raiders met eight
    /// defenders at arm's length and the town lost two. A town of twenty-five against a band of eight should be
    /// the band's bad day.
    /// <para/>
    /// <b>Translated, not ported.</b> RimWorld's player drafts every fighter the moment the raid letter lands and
    /// marches them out together. Here nobody drafts, so the alarm is the raid itself: while a raiding lord
    /// (<see cref="LordJob_AssaultColony"/>) has a raider on the map still pressing its attack, an armed teenager
    /// or adult looks for it across the whole map. It ends when the raid does, or when the raid turns to leave:
    /// nobody chases a beaten band off the map, which is what keeps this a defence and not a pursuit. The unarmed
    /// stay as <see cref="CombatPostureUtility"/> has always had them, fighting only when cornered unless an edict
    /// calls them up; and children (the <c>HumanlikeChild</c> stage) fight only when cornered, armed or not, so the
    /// take-cover rule (<see cref="JobGiver_ChildTakeCover"/>) below the fight tier gets them indoors instead of
    /// letting a child with a bow stand and shoot.
    /// </summary>
    public static class TurnOut
    {
        /// <summary>Whether a raid on <paramref name="pawn"/>'s map is still pressing an attack on it: a raider
        /// of an assaulting lord, on its feet, not leaving, and hostile to this pawn.</summary>
        public static bool UnderRaid(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            Map.Map? map = pawn.Map;
            if (map == null) return false;
            List<Lord> lords = map.lordManager.lords;
            for (int l = 0; l < lords.Count; l++)
            {
                if (!(lords[l].LordJob is LordJob_AssaultColony)) continue;
                List<Pawn> raiders = lords[l].ownedPawns;
                for (int i = 0; i < raiders.Count; i++)
                {
                    Pawn raider = raiders[i];
                    if (!raider.Spawned || !ReferenceEquals(raider.Map, map) || AttackTargetsUtility.ThreatDisabled(raider)) continue;
                    if (LordUtility.IsLeaving(raider)) continue;
                    if (AttackTargetsUtility.HostileTo(raider, pawn)) return true;
                }
            }
            return false;
        }

        /// <summary>A child (the <c>HumanlikeChild</c> life stage): hides, and fights only when cornered.</summary>
        public static bool IsChild(Pawn pawn) =>
            ReferenceEquals(pawn.ageTracker?.CurLifeStage, LifeStageDefOf.HumanlikeChild);

        /// <summary>Far enough to reach anyone on <paramref name="map"/>.</summary>
        public static float WholeMap(Map.Map map) => map.Size.x + map.Size.z;
    }
}
