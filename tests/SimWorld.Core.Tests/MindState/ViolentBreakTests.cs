using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;
using SimWorld.Tests.Social;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.MindState
{
    /// <summary>
    /// The breaks that are a danger to the town do what their letter says (<see cref="MentalState_Berserk"/>,
    /// <see cref="MentalState_Grudge"/>, <see cref="MentalState_FireStartingSpree"/>, and their givers in
    /// <c>AI/JobGiver_ViolentBreak.cs</c>).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> Round 4 review, militarist seed 99: hundreds
    /// of "blood frenzy", "killing grudge" and "fire-setting frenzy" letters over a year, each a threat, and not
    /// one blow or one fire among them, because the four states had no class and no giver. The reviewer's
    /// words: the threat in the letters is false. A second complaint came with it: every one of those letters
    /// arrived loud and none folded, so a bad stretch was a wall of identical threats.
    /// </summary>
    public class ViolentBreakTests : ContentTestBase
    {
        public ViolentBreakTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.FactionManager = new FactionManager();
        }

        private static MentalStateDef State(string name) => DefDatabase<MentalStateDef>.GetNamed(name);

        private static IReadOnlyList<Letter> Letters => Find.LetterStack.LettersListForReading;

        private static CoreMap NewMap(int size = 24) => new CoreMap(size, size, SimWorld.Map.TerrainDefOf.Soil);

        private static Faction Ours()
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            Find.FactionManager.Add(f);
            return f;
        }

        private static Pawn Spawn(CoreMap map, int x, int z, Faction faction, string name)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            GenSpawn.Spawn(p, new IntVec3(x, 0, z), map);
            return p;
        }

        private static bool Start(Pawn p, string state) =>
            p.mindState.mentalStateHandler.TryStartMentalState(State(state), forced: true);

        // ---- the content binds the four states to the classes that act ----

        [Fact]
        public void The_four_violent_breaks_have_classes_that_act()
        {
            Assert.Equal(typeof(MentalState_Berserk), State("Berserk").stateClass);
            Assert.Equal(typeof(MentalState_Grudge), State("MurderousRage").stateClass);
            Assert.Equal(typeof(MentalState_Grudge), State("SadisticRage").stateClass);
            Assert.Equal(typeof(MentalState_FireStartingSpree), State("FireStartingSpree").stateClass);
        }

        // ---- a blood frenzy ----

        [Fact]
        public void A_blood_frenzy_lays_into_the_nearest_grown_person_with_bare_hands_and_turns_nobody_hostile()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn frenzied = Spawn(map, 5, 5, ours, "Frenzied");
            Pawn child = Spawn(map, 6, 5, ours, "Child");
            child.ageTracker.DebugSetAge(8f);
            Pawn near = Spawn(map, 8, 5, ours, "Near");
            Pawn far = Spawn(map, 18, 18, ours, "Far");

            Assert.True(Start(frenzied, "Berserk"));
            RunTicks(5, frenzied, child, near, far);

            // Fists, at the nearest grown person; a child beside them is passed over.
            Assert.Equal(ViolentBreakJobDefOf.Brawl, frenzied.jobs.curJob?.def);
            Assert.Same(near, frenzied.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            // A brawl the neighbours break up, not an enemy to shoot (round 5, militarist seed 99: 101 dead).
            Assert.False(AttackTargetsUtility.HostileTo(near, frenzied));
            Assert.False(AttackTargetsUtility.HostileTo(far, frenzied));
            Assert.False(AttackTargetsUtility.HostileTo(frenzied, near));
        }

        [Fact]
        public void A_blood_frenzy_draws_blood()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn frenzied = Spawn(map, 5, 5, ours, "Frenzied");
            Pawn victim = Spawn(map, 6, 5, ours, "Victim");
            float before = victim.health.summaryHealth.SummaryHealthPercent;

            Assert.True(Start(frenzied, "Berserk"));
            for (int i = 0; i < 3000 && victim.health.summaryHealth.SummaryHealthPercent >= before; i++) RunTicks(1, frenzied, victim);

            Assert.True(victim.health.summaryHealth.SummaryHealthPercent < before, "nobody was hurt by a blood frenzy");
        }

        // ---- a killing grudge ----

        [Fact]
        public void A_grudge_goes_after_the_grown_neighbour_liked_least_names_them_and_never_a_child()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn angry = Spawn(map, 5, 5, ours, "Angry");
            Pawn child = Spawn(map, 6, 5, ours, "Child");
            child.ageTracker.DebugSetAge(8f);
            Pawn rival = Spawn(map, 12, 5, ours, "Rival");
            Pawn bystander = Spawn(map, 7, 5, ours, "Bystander");
            SocialUtility.AddMutualRelation(angry, rival, PawnRelationDefOf.Rival);
            SocialUtility.AddMutualRelation(angry, child, PawnRelationDefOf.Rival);
            Assert.True(angry.relations.OpinionOf(rival) < angry.relations.OpinionOf(bystander));

            Assert.True(Start(angry, "MurderousRage"));

            var grudge = Assert.IsType<MentalState_Grudge>(angry.mindState.mentalStateHandler.CurState);
            Assert.Same(rival, grudge.target);
            Letter letter = Assert.Single(Letters);
            Assert.Contains(rival.Label, letter.text);

            RunTicks(5, angry, child, rival, bystander);
            Assert.Equal(ViolentBreakJobDefOf.Brawl, angry.jobs.curJob?.def);
            Assert.Same(rival, angry.jobs.curJob!.GetTarget(TargetIndex.A).Thing);
            // Bare hands, and nobody is turned into an enemy, the one they are after included.
            Assert.False(AttackTargetsUtility.HostileTo(rival, angry));
            Assert.False(AttackTargetsUtility.HostileTo(bystander, angry));
            Assert.Null(angry.mindState.angryAt);
        }

        [Fact]
        public void A_frenzy_ends_once_it_has_knocked_someone_down()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn frenzied = Spawn(map, 5, 5, ours, "Frenzied");
            Pawn victim = Spawn(map, 6, 5, ours, "Victim");
            Pawn next = Spawn(map, 8, 5, ours, "Next");

            Assert.True(Start(frenzied, "Berserk"));
            for (int i = 0; i < 30000 && !victim.Downed && !victim.Dead; i++) RunTicks(1, frenzied, victim, next);
            Assert.True(victim.Downed || victim.Dead, "the frenzy knocked nobody down");
            RunTicks(5, frenzied, victim, next);

            // The neighbours step in: no second victim (round 5, militarist seed 99).
            Assert.False(frenzied.mindState.mentalStateHandler.CurState is MentalState_Berserk);
            Assert.NotEqual(ViolentBreakJobDefOf.Brawl, frenzied.jobs.curJob?.def);
        }

        [Fact]
        public void A_town_has_one_brawl_at_a_time()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn a = Spawn(map, 3, 3, ours, "A");
            Pawn b = Spawn(map, 18, 18, ours, "B");
            Pawn nearA = Spawn(map, 4, 3, ours, "NearA");
            Pawn nearB = Spawn(map, 19, 18, ours, "NearB");

            Assert.True(Start(a, "Berserk"));
            Assert.True(Start(b, "Berserk"));
            RunTicks(5, a, b, nearA, nearB);

            int brawling = 0;
            foreach (Pawn p in new[] { a, b })
                if (ReferenceEquals(p.jobs.curJob?.def, ViolentBreakJobDefOf.Brawl)) brawling++;
            Assert.Equal(1, brawling);
        }

        [Fact]
        public void A_brawl_never_takes_up_the_knife_the_person_carries()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn frenzied = Spawn(map, 5, 5, ours, "Frenzied");
            Pawn victim = Spawn(map, 6, 5, ours, "Victim");
            ThingDef? knife = DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_Knife");
            if (knife != null) frenzied.equipment?.AddEquipment((SimWorld.Things.ThingWithComps)ThingMaker.MakeThing(knife));

            Assert.True(Start(frenzied, "Berserk"));
            for (int i = 0; i < 6000 && !victim.Downed && !victim.Dead; i++) RunTicks(1, frenzied, victim);

            // Fists bruise and can knock a grown person down; they do not cut.
            Assert.False(victim.Dead);
            Assert.DoesNotContain(victim.health.hediffSet.hediffs, h => h.def.defName == "Cut" || h.def.defName == "Stab");
        }

        // ---- a fire-setting frenzy ----

        [Fact]
        public void A_fire_setter_passes_over_what_stands_under_a_roof()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn setter = Spawn(map, 5, 5, ours, "Setter");
            var at = new IntVec3(9, 0, 5);
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Wall")), at, map);
            map.roofGrid.SetRoof(at, DefDatabase<SimWorld.Map.RoofDef>.AllDefsListForReading.First());

            Assert.True(Start(setter, "FireStartingSpree"));
            for (int i = 0; i < 2000; i++) RunTicks(1, setter);

            Assert.Empty(FireUtility.AllFires(map));
            Assert.True(wall.Spawned);
        }

        [Fact]
        public void A_fire_setting_frenzy_sets_a_fire_on_something_built()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn setter = Spawn(map, 5, 5, ours, "Setter");
            Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Wall")), new IntVec3(9, 0, 5), map);
            Assert.Empty(FireUtility.AllFires(map));

            Assert.True(Start(setter, "FireStartingSpree"));
            for (int i = 0; i < 2000 && FireUtility.AllFires(map).Count == 0; i++) RunTicks(1, setter);

            Assert.NotEmpty(FireUtility.AllFires(map));
            var spree = Assert.IsType<MentalState_FireStartingSpree>(setter.mindState.mentalStateHandler.CurState);
            // The next fire waits: one frenzy is a fire or two, not one a minute.
            Assert.False(spree.ReadyToSetFire(Find.TickManager.TicksGame));
            Assert.True(wall.Spawned);
        }

        // ---- the letters ----

        [Fact]
        public void The_first_violent_break_in_a_spell_is_a_threat_and_the_next_ones_are_plain_bad_news()
        {
            CoreMap map = NewMap();
            Faction ours = Ours();
            Pawn a = Spawn(map, 2, 2, ours, "A");
            Pawn b = Spawn(map, 20, 2, ours, "B");
            Pawn c = Spawn(map, 2, 20, ours, "C");
            Pawn d = Spawn(map, 20, 20, ours, "D");
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay);

            Assert.True(Start(a, "Berserk"));
            Assert.Equal("ThreatSmall", Letters.Last().def.defName);
            a.mindState.mentalStateHandler.CurState!.RecoverFromState();

            Find.TickManager.DebugSetTicksGame(2 * GenDate.TicksPerDay);
            Assert.True(Start(b, "FireStartingSpree"));
            Letter second = Letters.Last();
            Assert.Same(LetterDefOf.NegativeEvent, second.def);
            Assert.True(LetterFoldDef.CanEverFold(second));

            // Past the spell, the next one is news again.
            Find.TickManager.DebugSetTicksGame(8 * GenDate.TicksPerDay);
            Assert.True(Start(c, "MurderousRage"));
            Assert.Equal("ThreatSmall", Letters.Last().def.defName);

            // A break of another kind is never quietened by one of these.
            Assert.False(MentalState_ViolentBreak.ThreatSentWithin(LetterDefOf.NegativeEvent, Find.TickManager.TicksGame));
            Assert.NotNull(d);
        }

        // ---- saving ----

        [Fact]
        public void Scribe_round_trips_a_grudge_target_and_a_fire_setters_clock()
        {
            Pawn angry = NewHuman("Angry");
            Pawn target = NewHuman("Target");
            Pawn setter = NewHuman("Setter");
            Assert.True(Start(angry, "MurderousRage"));
            ((MentalState_Grudge)angry.mindState.mentalStateHandler.CurState!).target = target;
            Assert.True(Start(setter, "FireStartingSpree"));
            ((MentalState_FireStartingSpree)setter.mindState.mentalStateHandler.CurState!).Notify_FireSet(1234);

            var holder = new SocialHolder { pawns = new List<Pawn> { angry, target, setter } };
            string xml = Scribe.SaveToString(holder, "game");
            Pawn.ResetThingIdCounter();
            SocialHolder loaded = Scribe.Load<SocialHolder>(xml, "game", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            var grudge = Assert.IsType<MentalState_Grudge>(loaded.pawns![0].mindState.mentalStateHandler.CurState);
            Assert.Same(loaded.pawns[1], grudge.target);
            var spree = Assert.IsType<MentalState_FireStartingSpree>(loaded.pawns[2].mindState.mentalStateHandler.CurState);
            Assert.Equal(int.MaxValue, spree.nextFireTick);
        }
    }
}
