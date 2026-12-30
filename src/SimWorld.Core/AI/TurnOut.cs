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
    /// nobody chases a beaten band off the map, which is what keeps this a defence and not a pursuit. Against a raid
    /// the unarmed stay as <see cref="CombatPostureUtility"/> has always had them, fighting only when cornered unless
    /// an edict calls them up (against a maddened pack they go out too: <see cref="TurnsOutAgainstPack"/>); and children (the <c>HumanlikeChild</c> stage) fight only when cornered, armed or not, so the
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
                // A raid shape (RaidShapes) raises the alarm once it shows itself, not while it lies hidden waiting for dark.
                if (!(lords[l].LordJob is LordJob_AssaultColony) && !(lords[l].LordJob is LordJob_RaidShape shape && shape.RaisesTheAlarm(lords[l]))) continue;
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

        /// <summary>
        /// Below this share of its health a grown defender falls back from a raid, or from a maddened beast near it
        /// (<see cref="FallsBack"/>): it stops looking for raiders
        /// across the map, gets indoors as a child does (<see cref="JobGiver_ChildTakeCover"/>), and fights only
        /// when cornered. This port's own figure, not RimWorld's, which leaves the call to its player: half.
        /// </summary>
        public const float FallBackHealth = 0.5f;

        /// <summary>
        /// Whether <paramref name="pawn"/> is a grown humanlike on its feet, hurt below
        /// <see cref="FallBackHealth"/>, with a raid still pressing on its map or, for the town's own people, a
        /// maddened beast within <see cref="CombatAITuning.TargetAcquireRadius"/>.
        /// <para/>
        /// <b>Why.</b> Measured on the metal lane's arc runs with the town turned out (seed 20/99, 600 days): 48
        /// raids, about half of each band downed and the rest sent off, and still 18 defenders killed, 7 of them
        /// already at half health or less a second before, still trading blows (seed 20/101: 9 of 22). A RimWorld
        /// player pulls a badly hurt colonist back from the line; nobody drafts here, so the wounded pull
        /// themselves back.
        /// </summary>
        public static bool FallsBack(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (!pawn.Spawned || pawn.Dead || pawn.Downed || !pawn.RaceProps.Humanlike || IsChild(pawn)) return false;
            if (pawn.health.summaryHealth.SummaryHealthPercent >= FallBackHealth) return false;
            if (UnderRaid(pawn)) return true;
            // A pack too, for the town's own people with a beast near: a defender badly bitten gets indoors rather
            // than wade back in, and is free again to tend a bleeding child once the beasts are away at the far end of
            // the map (a pack has no withdrawal to end the hold the way a raid does). Raiders and visitors are left
            // to their own rules: a husky loose somewhere is not their fight.
            return PawnUtility.IsColonist(pawn) && UnderPack(pawn, CombatAITuning.TargetAcquireRadius);
        }

        /// <summary>Whether a maddened beast is loose on <paramref name="pawn"/>'s map (within <paramref name="within"/>
        /// cells, when given): one on its feet, manhunting and hostile to this pawn. Read off the target index's grudge
        /// list, which files every manhunter, so it costs nothing while no beast is loose.</summary>
        public static bool UnderPack(Pawn pawn, float within = float.PositiveInfinity)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            Map.Map? map = pawn.Map;
            if (map == null) return false;
            IReadOnlyList<Pawn> holders = map.mapPawns.AttackTargets.GrudgeHolders;
            float withinSq = within * within;
            for (int i = 0; i < holders.Count; i++)
            {
                Pawn beast = holders[i];
                if (!AttackTargetsUtility.IsManhunting(beast)) continue;
                if (!beast.Spawned || !ReferenceEquals(beast.Map, map) || AttackTargetsUtility.ThreatDisabled(beast)) continue;
                if (!float.IsPositiveInfinity(within) && (beast.Position - pawn.Position).LengthHorizontalSquared > withinSq) continue;
                if (AttackTargetsUtility.HostileTo(beast, pawn)) return true;
            }
            return false;
        }

        /// <summary>
        /// Whether <paramref name="pawn"/>, unarmed, goes out against a maddened pack (backlog 119 follow-up, lane L4):
        /// one of the town's own grown people (a teenager or adult), on their feet, not falling back hurt, with a beast
        /// loose on the map.
        /// <para/>
        /// <b>Why.</b> The unarmed fought a pack only when a beast reached them, so a pack turned among the town was
        /// met by the few who carried weapons while everyone else went on working beside it. Villagers did not wait
        /// to be bitten one by one: a mad dog or wolf in the village brought people out with whatever was to hand,
        /// staves, pitchforks, flails, to drive it off or kill it, and the children were shut indoors. A raid is
        /// different, and the unarmed stay out of that one: grown men with spears are not driven off with a stick.
        /// So the unarmed look for a beast (and only a beast) within <see cref="CombatAITuning.TargetAcquireRadius"/>;
        /// they still fight anything else only when cornered. Somebody in a mental state is in no state to join in.
        /// The cheap test (no beast loose) comes first: this is asked of every unarmed citizen with nothing in reach.
        /// </summary>
        public static bool TurnsOutAgainstPack(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (!pawn.Spawned || pawn.Dead || pawn.Downed || !pawn.RaceProps.Humanlike) return false;
            if (!UnderPack(pawn)) return false;
            // Babies are downed by their life stage, so not a child is grown here, as for the raid and falling back.
            if (IsChild(pawn) || pawn.InMentalState) return false;
            if (pawn.health.summaryHealth.SummaryHealthPercent < FallBackHealth) return false;
            return PawnUtility.IsColonist(pawn) && !PawnUtility.IsPrisoner(pawn);
        }

        /// <summary>A child (the <c>HumanlikeChild</c> life stage): hides, and fights only when cornered.</summary>
        public static bool IsChild(Pawn pawn) =>
            ReferenceEquals(pawn.ageTracker?.CurLifeStage, LifeStageDefOf.HumanlikeChild);

        /// <summary>Far enough to reach anyone on <paramref name="map"/>.</summary>
        public static float WholeMap(Map.Map map) => map.Size.x + map.Size.z;
    }
}
