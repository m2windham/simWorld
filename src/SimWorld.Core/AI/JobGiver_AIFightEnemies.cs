using System;

using SimWorld.Combat;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// The think tree's combat tier (RimWorld: <c>RimWorld.JobGiver_AIFightEnemies</c>): finds the nearest
    /// hostile worth attacking and issues the job that goes and does it.
    /// <para/>
    /// <b>This is the tier that was missing.</b> The Combat module was complete and tested —
    /// <see cref="Verb"/>, <see cref="Verb_LaunchProjectile"/>, <see cref="Verb_MeleeAttack"/>, armour,
    /// cover, downing, death, capture — and raids generated real squads, but nothing in the AI layer ever
    /// cast a verb at an enemy, so both sides of a raid went on farming. One <c>&lt;li&gt;</c> in each think
    /// tree and this giver are what connect the two.
    /// <para/>
    /// <b>Ranged versus melee.</b> A pawn with a ranged weapon gets <c>AttackStatic</c>; anything else gets
    /// <c>AttackMelee</c>, which is also what an empty-handed pawn's fists resolve to. The decision is made
    /// here and not in the driver because the two jobs are genuinely different RimWorld jobs with different
    /// drivers, and a job that changed its mind about which one it was mid-run could not be saved coherently.
    /// <para/>
    /// <b>Who this fires for, and how far it looks,</b> is <see cref="CombatPostureUtility"/>'s whole
    /// subject — read that first; it is where the draft went.
    /// </summary>
    public class JobGiver_AIFightEnemies : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn)
        {
            if (!CombatPostureUtility.CanFight(pawn)) return null;

            // Scan first, build the verb second — the reverse of how this was first written, and the reason
            // is that the constant think tree now calls this for every Full-tier pawn every
            // ConstantThinkTreeTuning.IntervalTicks rather than only when a pawn runs out of work.
            //
            // The original order was "verb first, so a pawn that has nothing to attack with pays nothing for
            // a scan whose answer it could not act on". That guard protects an empty set: NaturalWeaponFor
            // returns null only for a pawn that is neither Humanlike nor Animal, and no such pawn exists in
            // shipped content — every pawn has fists or teeth. Meanwhile TryGetAttackVerb allocates a Tool, a
            // VerbProperties and a Verb on every call, so the guard was charging three allocations to every
            // peacetime pawn on every evaluation to save a scan for nobody. Reversed, a settlement with no
            // enemy in it allocates nothing here at all. Same answers either way: both are refusals, and
            // returning null for the first of two independent reasons or the second is the same null.
            Pawn? target = FindTarget(pawn);
            if (target == null) return null;

            Verb? verb = AttackVerbUtility.TryGetAttackVerb(pawn);
            if (verb == null) return null;

            JobDef def = verb.verbProps.IsMeleeAttack ? CombatAIDefOf.AttackMelee : CombatAIDefOf.AttackStatic;
            return new Job(def, target) { expiryInterval = CombatAITuning.AttackJobExpiryTicks };
        }

        /// <summary>The enemy to go for; overridden by <see cref="JobGiver_Manhunter"/>, which has already
        /// decided.</summary>
        protected virtual Pawn? FindTarget(Pawn pawn)
        {
            float radius = CombatPostureUtility.TargetAcquireRadiusFor(pawn);
            Func<Pawn, bool>? validator = Group.LordJob_CattleRaid.FightValidator(pawn);
            if (radius >= CombatAITuning.TargetAcquireRadius && AttackTargetsUtility.IsGuardAnimal(pawn)) return NearHome(pawn, radius, validator);
            Pawn? target = AttackTargetFinder.BestAttackTarget(pawn, radius, validator);
            if (target != null || radius >= CombatAITuning.TargetAcquireRadius || !TurnOut.TurnsOutAgainstPack(pawn)) return target;
            return NearestBeast(pawn, validator);
        }

        /// <summary>Unarmed against a maddened pack (<see cref="TurnOut.TurnsOutAgainstPack"/>): a beast, and only a
        /// beast, within the ordinary acquire radius. Its own method so the closure over <paramref name="validator"/> is
        /// made only when a pack is loose, never on the peacetime call above.</summary>
        private static Pawn? NearestBeast(Pawn pawn, Func<Pawn, bool>? validator) =>
            AttackTargetFinder.BestAttackTarget(pawn, CombatAITuning.TargetAcquireRadius,
                validator == null ? OnlyBeasts : t => AttackTargetsUtility.IsManhunting(t) && validator(t));

        private static readonly Func<Pawn, bool> OnlyBeasts = AttackTargetsUtility.IsManhunting;

        /// <summary>A guard dog takes on what has come inside the town's home area, and does not chase a raider off the
        /// map or a beast across the hills (lane L4). Anything at arm's length it fights wherever it stands. With no home
        /// area drawn, it holds no line.</summary>
        private static Pawn? NearHome(Pawn dog, float radius, Func<Pawn, bool>? validator)
        {
            Building.Area home = dog.Map!.areaManager.Home;
            if (home.TrueCount == 0) return AttackTargetFinder.BestAttackTarget(dog, radius, validator);
            Pawn? cornered = AttackTargetFinder.BestAttackTarget(dog, CombatAITuning.MeleeReachCells, validator);
            if (cornered != null) return cornered;
            return AttackTargetFinder.BestAttackTarget(dog, radius,
                t => home[t.Position] && (validator == null || validator(t)));
        }
    }

    /// <summary>
    /// An animal that has turned on somebody and is coming for them (RimWorld:
    /// <c>RimWorld.JobGiver_Manhunter</c>, which subclasses <c>JobGiver_AIFightEnemies</c> there too).
    /// <para/>
    /// Sits under <see cref="ThinkNode_ConditionalAngryAtHandler"/> in <c>ThinkTrees_Animal.xml</c>, where
    /// <see cref="JobGiver_WanderAnywhere"/> used to stand alone. That was the honest placeholder the animals
    /// and hunting lanes left: both a failed tame (<see cref="TameUtility.TryTame"/>) and wounded prey
    /// (<see cref="HuntUtility.TryProvokeRevenge"/>) set
    /// <see cref="MindState.Pawn_MindState.angryAt"/>, and the tier that read it had nowhere to route the
    /// animal because no attack job existed — <see cref="HuntUtility.TryProvokeRevenge"/>'s own doc says so
    /// in as many words ("The animal does not fight back"). It does now.
    /// <para/>
    /// Targets the pawn it is angry at and nobody else, rather than re-scanning: the grudge already names its
    /// target (see <see cref="AttackTargetsUtility.HostileTo"/> on why this port's <c>angryAt</c> stays
    /// personal where RimWorld's manhunter is hostile to everyone). Contributes nothing once that target is
    /// gone or already down, so the tier falls through to the wander node still sitting beside it and the
    /// animal calms down on its own when <see cref="MindState.Pawn_MindState.angryUntilTick"/> passes.
    /// </summary>
    public sealed class JobGiver_Manhunter : JobGiver_AIFightEnemies
    {
        protected override Pawn? FindTarget(Pawn pawn)
        {
            Pawn? grudge = pawn.mindState?.angryAt;
            if (grudge == null || !AttackTargetsUtility.IsAngryAt(pawn, grudge)) return null;
            if (AttackTargetsUtility.ThreatDisabled(grudge)) return null;
            if (!ReferenceEquals(grudge.Map, pawn.Map)) return null;
            return Reachability.CanReach(pawn, grudge, PathEndMode.Touch) ? grudge : null;
        }
    }
}
