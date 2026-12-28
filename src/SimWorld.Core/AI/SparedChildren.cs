using System;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// Nobody picks a small child as the enemy to go for (backlog 94). A raider, or anybody else, may still hurt one
    /// by fire, a falling roof or a blow meant for someone else; what this stops is the fight tier choosing a child as
    /// its target.
    /// <para/>
    /// <b>Why.</b> The round-5 playtests (Dec 18, 22 runs of 600 days) had fourteen children aged three to seven shot,
    /// beaten or cut in raids. Nothing aimed at them on purpose: <see cref="AttackTargetFinder"/> took the nearest
    /// reachable enemy, and the armoury then armed everyone past the baby stage (<c>Crafting.ArmsBearers</c>, since
    /// Dec 28 teenagers and up only), so a five
    /// year old with a club near the gate was the nearest enemy as often as anyone. Real raiders did not work that
    /// way. Small children were taken, ransomed or left; the ones killed died in the burning and the crush, not
    /// because a raider chose them over the grown men with spears. A raid that spends its blows on children while
    /// the defenders stand by is neither true nor a story anybody wants to be told.
    /// <para/>
    /// <b>Who counts.</b> The two life stages below <c>HumanlikeTeenager</c>: babies and children (ages 0 to 12, the
    /// same line <see cref="TurnOut.IsChild"/> and <see cref="JobGiver_ChildTakeCover"/> already draw for who hides
    /// and fights only when cornered). Whether the child carries a weapon does not change it: a club picked up does
    /// not make a three year old a fighter. A teenager is old enough to fight,
    /// and one who takes up arms is a fair target, as before.
    /// <para/>
    /// <b>What the raider does instead.</b> Whatever it does when nobody grown is in reach: the next enemy if there
    /// is one, otherwise the band's own plan (loot, burn, or leave, <see cref="JobGiver_ExitMap"/>), because
    /// <see cref="ApproachUtility.AssaultTargetFor"/> and the fight tier ask the same finder. A child still swings
    /// at a raider on top of it (<see cref="CombatPostureUtility"/> rule 2); the raider does not turn on it for that.
    /// Only humanlikes spare children: a beast in a manhunt has no such rule.
    /// </summary>
    public static class SparedChildren
    {
        /// <summary>True when <paramref name="searcher"/> will not choose <paramref name="target"/> as an enemy to
        /// attack because the target is a small child.</summary>
        public static bool Spares(Pawn searcher, Pawn target)
        {
            if (searcher == null) throw new ArgumentNullException(nameof(searcher));
            if (target == null) throw new ArgumentNullException(nameof(target));
            return searcher.RaceProps.Humanlike && target.RaceProps.Humanlike && IsSmallChild(target);
        }

        /// <summary>A baby or a child: below the teenager life stage.</summary>
        public static bool IsSmallChild(Pawn pawn)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            LifeStageDef? stage = pawn.ageTracker?.CurLifeStage;
            return stage != null
                && (ReferenceEquals(stage, LifeStageDefOf.HumanlikeChild) || stage.developmentalStage == DevelopmentalStage.Baby);
        }
    }
}
