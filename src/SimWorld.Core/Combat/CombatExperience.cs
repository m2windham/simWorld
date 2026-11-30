using System;

using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Combat
{
    /// <summary>
    /// A pawn's own Shooting and Melee skills, read off its <see cref="Pawn.skills"/> (RimWorld:
    /// <c>Verse.Pawn_SkillsTracker</c>, which the <c>ShootingAccuracyPawn</c>, <c>MeleeHitChance</c> and
    /// <c>MeleeDodgeChance</c> stats read). <see cref="DefaultCombatSkills"/> stood in for this until the Skills
    /// module landed, and stayed: every fight in the game was fought at level 4 by both sides, so a town's best
    /// shot and its worst shot were the same shot, and nobody got better by fighting.
    /// <para/>
    /// An animal, and a pawn with no skill tracker, keeps the level 4 baseline, the value
    /// <see cref="DefaultCombatSkills"/> gave everyone: an animal carries skill records but never trains them,
    /// and reading its zeros would have quietly made every dog and boar a worse fighter than it has always been.
    /// </summary>
    public sealed class PawnCombatSkills : ICombatSkills
    {
        public int ShootingLevel(Pawn pawn) => Level(pawn, SkillDefOf.Shooting);

        public int MeleeLevel(Pawn pawn) => Level(pawn, SkillDefOf.Melee);

        private static int Level(Pawn pawn, SkillDef def)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (!pawn.RaceProps.Humanlike) return UntrainedLevel;
            SkillRecord? record = pawn.skills?.GetSkill(def);
            return record?.Level ?? UntrainedLevel;
        }

        /// <summary>RimWorld's untrained-colonist level, for a pawn that has no skills at all.</summary>
        public const int UntrainedLevel = 4;
    }

    /// <summary>
    /// Fighting teaches fighting (RimWorld: <c>Verb_Shoot.WarmupComplete</c> and <c>Verb_MeleeAttack</c>'s cast,
    /// which each call <c>skills.Learn</c>). A shot at a hostile pawn teaches Shooting, a swing at one teaches
    /// Melee, both in proportion to how long the attack took, so a slow bow and a fast knife teach about the same
    /// per second of fighting. A shot at a pawn that is not hostile (a hunted animal) teaches a little.
    /// <para/>
    /// <b>Why.</b> Measured on the metal lane's arc runs (seed 20/99, threats on, probe of every raid): twenty-two
    /// raids in the first two hundred days, every citizen armed, and the town's mean Shooting went from 2.8 to
    /// 3.3, only through the year's ageing, while every raid that came was led by raiders at 4 to 6. A town that
    /// fights a raid a fortnight should be full of people who have fought.
    /// <para/>
    /// <b>Ported, not translated.</b> No era changes how practice works. The rates are RimWorld's as recalled from
    /// its decompiled verbs (170 a second at a hostile, 20 at anything else, 200 a second in melee); they could
    /// not be checked against the source from here, so the tests pin the behaviour (a fight raises the skill, a
    /// hostile teaches more than a hunt, a downed target teaches nothing), never the numbers.
    /// The daily cap and the passion factor are <see cref="SkillRecord.Learn"/>'s own.
    /// </summary>
    public static class CombatExperience
    {
        /// <summary>Shooting XP per second of the attack's full cycle, against a hostile pawn.</summary>
        public const float ShootingXpPerSecondHostile = 170f;

        /// <summary>Shooting XP per second against a pawn that is not hostile: game, a sparring target.</summary>
        public const float ShootingXpPerSecondOther = 20f;

        /// <summary>Melee XP per second of the swing's full cycle.</summary>
        public const float MeleeXpPerSecond = 200f;

        /// <summary>The attack's full cycle in seconds: aim, every shot of the burst, recover.</summary>
        public static float FullCycleSeconds(VerbProperties props)
        {
            if (props == null) throw new ArgumentNullException(nameof(props));
            float burst = Math.Max(0, props.burstShotCount - 1) * props.ticksBetweenBurstShots / 60f;
            return Math.Max(0f, props.warmupTime) + Math.Max(0f, props.defaultCooldownTime) + burst;
        }

        /// <summary>One shot of a burst at <paramref name="target"/>: its share of the burst's XP.</summary>
        public static void Notify_Shot(Thing caster, Pawn target, VerbProperties props)
        {
            if (!(caster is Pawn shooter) || shooter.skills == null || target == null || target.Downed || target.Dead) return;
            float rate = Hostile(shooter, target) ? ShootingXpPerSecondHostile : ShootingXpPerSecondOther;
            shooter.skills.Learn(SkillDefOf.Shooting, rate * FullCycleSeconds(props) / Math.Max(1, props.burstShotCount));
        }

        /// <summary>One swing at <paramref name="target"/>, hit or miss.</summary>
        public static void Notify_Swing(Pawn attacker, Pawn target, VerbProperties props)
        {
            if (attacker?.skills == null || target == null || target.Downed || target.Dead) return;
            attacker.skills.Learn(SkillDefOf.Melee, MeleeXpPerSecond * FullCycleSeconds(props));
        }

        private static bool Hostile(Pawn a, Pawn b) => a.faction != null && b.faction != null && a.faction.HostileTo(b.faction);
    }
}
