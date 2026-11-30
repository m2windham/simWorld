using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Combat;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Work;

using Xunit;

namespace SimWorld.Tests.Combat
{
    /// <summary>
    /// Fights are fought at each pawn's own Shooting and Melee (<see cref="PawnCombatSkills"/>), and fighting
    /// raises them (<see cref="CombatExperience"/>). Measured: a town that met twenty-two raids in two hundred
    /// days came out of them no better a shot than it went in, and every fight in the game was fought at level 4.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CombatExperienceTests : ContentTestBase
    {
        public CombatExperienceTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static (Faction Ours, Faction Theirs) Factions()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn Fighter(string name, Faction faction, int shooting = 3, int melee = 3)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            p.skills!.GetSkill(SkillDefOf.Shooting)!.Level = shooting;
            p.skills.GetSkill(SkillDefOf.Melee)!.Level = melee;
            p.skills.GetSkill(SkillDefOf.Shooting)!.passion = Passion.None;
            p.skills.GetSkill(SkillDefOf.Melee)!.passion = Passion.None;
            return p;
        }

        private static float Xp(Pawn p, SkillDef def) => p.skills!.GetSkill(def)!.XpTotalEarned;

        private static VerbProperties Bow => DefDatabase<ThingDef>.GetNamed("Bow_Short").verbs![0];

        /// <summary>Looses <paramref name="times"/> arrows, each at a fresh copy of <paramref name="target"/>'s side,
        /// so no target is downed by the ones before.</summary>
        private static void Shoot(Pawn shooter, Pawn target, int times)
        {
            var verb = new Verb_LaunchProjectile(shooter, Bow);
            for (int i = 0; i < times; i++)
            {
                Pawn mark = Fighter(target.name + i, target.faction!);
                Assert.True(verb.TryStartCastOn(mark, 5f));
                int guard = 0;
                while (!verb.Available())
                {
                    Find.TickManager.DoSingleTick();
                    verb.VerbTick();
                    if (++guard > 5000) throw new InvalidOperationException("verb never returned to Idle");
                }
            }
        }

        [Fact]
        public void A_fight_is_fought_at_each_pawns_own_skill_and_a_pawn_with_no_skills_at_the_baseline()
        {
            (Faction ours, Faction _) = Factions();
            Pawn veteran = Fighter("Veteran", ours, shooting: 12, melee: 12);
            Pawn novice = Fighter("Novice", ours, shooting: 1, melee: 1);

            Assert.Equal(12, CombatStats.Skills.ShootingLevel(veteran));
            Assert.Equal(1, CombatStats.Skills.MeleeLevel(novice));
            Assert.True(CombatStats.ShootingAccuracyFor(veteran) > CombatStats.ShootingAccuracyFor(novice));
            Assert.True(CombatStats.MeleeHitChanceFor(veteran) > CombatStats.MeleeHitChanceFor(novice));
            Assert.True(CombatStats.MeleeDodgeChanceFor(veteran) > CombatStats.MeleeDodgeChanceFor(novice));

            // An animal fights as it always has: it has a skill tracker, but no skill it ever trains.
            var dog = new Pawn(Husky, "Rex");
            Assert.Equal(PawnCombatSkills.UntrainedLevel, CombatStats.Skills.MeleeLevel(dog));
            Assert.Equal(PawnCombatSkills.UntrainedLevel, CombatStats.Skills.ShootingLevel(dog));
        }

        [Fact]
        public void Shooting_at_a_raider_teaches_shooting_and_shooting_game_teaches_less()
        {
            (Faction ours, Faction theirs) = Factions();
            Pawn archer = Fighter("Archer", ours);
            Pawn hunter = Fighter("Hunter", ours);
            Pawn raider = Fighter("Raider", theirs);
            Pawn friend = Fighter("Friend", ours);

            float before = Xp(archer, SkillDefOf.Shooting);
            float meleeBefore = Xp(archer, SkillDefOf.Melee);
            Shoot(archer, raider, 3);
            Shoot(hunter, friend, 3);

            float atRaider = Xp(archer, SkillDefOf.Shooting) - before;
            float atOther = Xp(hunter, SkillDefOf.Shooting) - before;
            Assert.True(atRaider > 0f, "a shot at a raider taught nothing");
            Assert.True(atOther > 0f, "a shot at anything teaches a little");
            Assert.True(atRaider > atOther * 3f, "a raider teaches " + atRaider + ", game " + atOther);
            Assert.Equal(meleeBefore, Xp(archer, SkillDefOf.Melee), 3);
        }

        [Fact]
        public void A_swing_at_a_raider_teaches_melee_and_a_downed_target_teaches_nothing()
        {
            (Faction ours, Faction theirs) = Factions();
            Pawn brawler = Fighter("Brawler", ours);
            Pawn raider = Fighter("Raider", theirs);
            Tool fist = DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife").tools!.First();

            float before = Xp(brawler, SkillDefOf.Melee);
            Verb_MeleeAttack swing = MeleeVerbUtility.MakeVerb(brawler, fist)!;
            Assert.True(swing.TryStartCastOn(raider, 0f));
            Find.TickManager.DoSingleTick();
            swing.VerbTick();
            float taught = Xp(brawler, SkillDefOf.Melee) - before;
            Assert.True(taught > 0f, "a swing taught nothing");

            raider.health.ForceDowned = true;
            float shootBefore = Xp(brawler, SkillDefOf.Shooting);
            CombatExperience.Notify_Swing(brawler, raider, swing.verbProps);
            CombatExperience.Notify_Shot(brawler, raider, Bow);
            Assert.Equal(before + taught, Xp(brawler, SkillDefOf.Melee), 3);
            Assert.Equal(shootBefore, Xp(brawler, SkillDefOf.Shooting), 3);
        }

        [Fact]
        public void A_season_of_raids_makes_a_poor_shot_a_better_one()
        {
            (Faction ours, Faction theirs) = Factions();
            Pawn archer = Fighter("Archer", ours, shooting: 2);
            Pawn raider = Fighter("Raider", theirs);
            float accuracy = CombatStats.ShootingAccuracyFor(archer);

            // About what one defender looses across a raid, for a handful of raids spread over the days.
            for (int raid = 0; raid < 6; raid++)
            {
                Shoot(archer, raider, 10);
                archer.skills!.GetSkill(SkillDefOf.Shooting)!.xpSinceMidnight = 0f; // a day between raids
            }

            Assert.True(archer.skills!.GetSkill(SkillDefOf.Shooting)!.Level >= 4, "still at " + archer.skills.GetSkill(SkillDefOf.Shooting)!.Level);
            Assert.True(CombatStats.ShootingAccuracyFor(archer) > accuracy);
        }

        [Fact]
        public void Scribe_round_trip_keeps_what_the_fight_taught()
        {
            (Faction ours, Faction theirs) = Factions();
            Pawn archer = Fighter("Archer", ours);
            Pawn raider = Fighter("Raider", theirs);
            Shoot(archer, raider, 4);
            float xp = Xp(archer, SkillDefOf.Shooting);
            int level = CombatStats.Skills.ShootingLevel(archer);
            archer.faction = null; // the factions are not in this save; the skill is the point

            string xml = Scribe.SaveToString(archer, "pawn");
            Pawn back = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.Equal(xp, Xp(back, SkillDefOf.Shooting), 2);
            Assert.Equal(level, CombatStats.Skills.ShootingLevel(back));
        }
    }
}
