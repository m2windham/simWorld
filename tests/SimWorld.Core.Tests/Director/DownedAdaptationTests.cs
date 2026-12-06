using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A citizen going down reaching the storyteller (<see cref="StorytellerPawnEvents.Notify_PawnDowned"/> →
    /// <see cref="StoryWatcher_Adaptation.Notify_ColonistDowned"/>).
    ///
    /// <para/><b>What this suite exists to stop happening again.</b> This is the exact twin of the
    /// <see cref="StoryWatcher_Adaptation.Notify_ColonistDied"/> defect the raid lane fixed:
    /// <c>Notify_ColonistDowned</c>, its downed penalty
    /// and its place in the curve all existed, and no line of <c>src/</c> raised it — so adaptation only ever
    /// eased after a death, and a colony that was mauled without losing anybody looked, to the narrator,
    /// exactly as untroubled as one that had spent the month farming.
    ///
    /// <para/><b>The wiring is deliberately not a copy of the death side.</b> The raid lane raised
    /// <c>Notify_ColonistDied</c> from <see cref="SettlementRaidResolver"/> specifically, and deliberately not
    /// from <c>FamilyManager.HandleDeath</c>, so that dying of old age would not ease the storyteller.
    /// Downing has no comparable non-threat cause to exclude and exactly one funnel —
    /// <c>Pawn_HealthTracker.MakeDowned</c> — so the hook goes there, which is where RimWorld raises it too.
    /// <i>The death side has since caught up</i>, and then went further: <see cref="StorytellerDeathEvents"/>
    /// raises the death hook from the death funnel for every death of ours, whatever the cause, which is
    /// RimWorld's rule (<c>Tests.Director.DeathAdaptationTests</c>). The raid resolver no longer counts its own.
    /// What downing does have, and death did not, is that the funnel runs for raiders and animals as well as
    /// for citizens: the guard those tests pin is the whole reason
    /// <see cref="StorytellerPawnEvents"/> exists as a class rather than as one more line.
    ///
    /// <para/><b>Only a beating counts, and only once the tick is over (backlog 58).</b> The hook used to
    /// charge every downing the moment it happened: a citizen fainting from hunger eased the storyteller as
    /// much as one clubbed in a raid, and a citizen shot dead in one blow paid for a downing and a death.
    /// RimWorld's <c>StoryWatcher_Adaptation.Notify_PawnEvent</c> does neither: a downing counts only when the
    /// blow that caused it was external violence, it waits in <c>pawnsJustDownedThisTick</c>, and a death in
    /// the same tick takes it back out. The fixtures here down citizens with real blows through the damage
    /// workers, and resolve the tick as the game does, through <see cref="Storyteller.StorytellerTick"/>.
    /// </summary>
    public class DownedAdaptationTests : ContentTestBase
    {
        public DownedAdaptationTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
        }

        // ---- fixtures ----

        private static StoryWatcher_Adaptation Adaptation => Find.Storyteller.adaptation;

        private static DifficultyDef Medium => DefDatabase<DifficultyDef>.GetNamed("Medium");

        /// <summary>What a downing costs at the population alive now (RimWorld charges it by population).</summary>
        private static float Downed => StoryWatcher_Adaptation.DownedAdaptDaysLoss(StorytellerPawnEvents.LivingMemberCount());

        /// <summary>What a death costs at the population alive now, read after it: the population it leaves.</summary>
        private static float Death => StoryWatcher_Adaptation.DeathAdaptDaysLoss(StorytellerPawnEvents.LivingMemberCount());

        /// <summary>A stretch of quiet on the clock, so a penalty has something to cut into and cannot be
        /// hidden by the floor <see cref="StoryWatcher_Adaptation.AdaptDaysMin"/> losses clamp to.</summary>
        private static float BuildQuietTime()
        {
            for (int i = 0; i < 4000; i++) Adaptation.AdaptationTick(Medium);
            Assert.True(Adaptation.AdaptDays - StoryWatcher_Adaptation.DeathAdaptDaysLoss(0)
                                             - 2f * StoryWatcher_Adaptation.DownedAdaptDaysLoss(1) > StoryWatcher_Adaptation.AdaptDaysMin,
                "needed a peaceful stretch on the clock before a downing could be seen to cut it short");
            return Adaptation.AdaptDays;
        }

        /// <summary>Registers a civilization with the storyteller holding these pawns — the same roster the
        /// threat curve reads, which is what decides whose downing counts.</summary>
        private static CivilizationTarget CivilizationOf(params Pawn[] members)
        {
            var target = new CivilizationTarget(Find.Storyteller);
            target.pawns.AddRange(members);
            return target;
        }

        private static Faction Raiders() =>
            new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");

        /// <summary>Clubs the pawn about the legs, through the real damage worker, until it cannot stand.
        /// Asserted alive: a downing, not a killing.</summary>
        private static void Beat(Pawn pawn) => HurtUntilDown(pawn, DamageDefOf.Blunt);

        /// <summary>The same, with a damage that is not violence (a surgeon's knife), so the classification is
        /// the only thing that differs.</summary>
        private static void HurtUntilDown(Pawn pawn, DamageDef damage)
        {
            List<BodyPartRecord> legs = pawn.RaceProps.body!.AllParts.Where(p => p.def.defName.Contains("Leg")).ToList();
            Assert.NotEmpty(legs);
            for (int i = 0; i < 60 && !pawn.health.Downed; i++)
            {
                BodyPartRecord leg = legs[i % legs.Count];
                damage.Worker.Apply(new DamageInfo(damage, 6f, hitPart: leg), pawn);
            }
            Assert.True(pawn.health.Downed, "the blows never put the pawn down");
            Assert.False(pawn.Dead, "the blows killed the pawn instead of downing it");
        }

        /// <summary>The end of the tick: what the storyteller's post-ticker does first every tick, without the
        /// incident interval it also runs on tick zero (whose own adaptation tick would blur the arithmetic).
        /// The wiring itself is pinned by <see cref="The_game_clock_resolves_the_tick_through_the_storytellers_post_ticker"/>.</summary>
        private static void EndOfTick() => Adaptation.ResolveDownedThisTick();

        // ---- the headline ----

        [Fact]
        public void A_downed_citizen_moves_the_storytellers_adaptation()
        {
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            // Through the real funnel — blows through the damage worker, the health tracker's own mobile-to-down
            // transition, and the end of the tick — not the hook by hand.
            Beat(citizen);
            EndOfTick();

            Assert.True(citizen.health.Downed);
            Assert.True(Adaptation.AdaptDays < quiet,
                "a citizen went down and the storyteller's quiet-time clock did not move");
            Assert.Equal(quiet - Downed, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void A_downing_costs_the_storyteller_less_than_a_death()
        {
            // The ordering the two curves encode: losing someone outright is worse news than losing them
            // for a while. Asserted as an ordering rather than against either literal.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);
            EndOfTick();
            float costOfDowning = quiet - Adaptation.AdaptDays;

            float beforeDeath = Adaptation.AdaptDays;
            Adaptation.Notify_ColonistDied(StorytellerPawnEvents.LivingMemberCount());
            float costOfDeath = beforeDeath - Adaptation.AdaptDays;

            Assert.True(costOfDowning > 0f);
            Assert.True(costOfDeath > costOfDowning,
                "a downing (" + costOfDowning + " days) did not cost less than a death (" + costOfDeath + ")");
        }

        // ---- not counted twice ----

        [Fact]
        public void A_citizen_downed_and_then_dying_pays_for_each_once()
        {
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);
            EndOfTick();
            float afterDowning = Adaptation.AdaptDays;
            Assert.Equal(quiet - Downed, afterDowning, 4);

            // Dying a later tick (here, on the ground): the downing stands, it was its own bad news.
            // Pawn_HealthTracker.Kill sets the dead state directly and never passes back through MakeDowned,
            // so the downing is not charged again on the way out. The death is charged, once, whatever it was:
            // this one carries no DamageInfo, like a bleed-out, and RimWorld's AdaptationEvent.Died does not
            // ask (DeathAdaptationTests).
            citizen.health.Kill(null, null);

            Assert.True(citizen.Dead);
            Assert.Equal(afterDowning - Death, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void Staying_down_through_further_damage_is_charged_once()
        {
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);
            EndOfTick();
            float afterDowning = Adaptation.AdaptDays;

            // Every later health re-check on an already-downed pawn (a hediff tick, another hit) re-enters
            // the same state machine; only the mobile-to-down transition may charge.
            for (int i = 0; i < 20; i++)
            {
                citizen.health.CheckForStateChange(new DamageInfo(DamageDefOf.Blunt, 1f), null);
                EndOfTick();
            }

            Assert.True(citizen.health.Downed);
            Assert.Equal(afterDowning, Adaptation.AdaptDays, 4);
            Assert.Equal(quiet - Downed, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void Getting_back_up_and_going_down_again_is_a_second_event()
        {
            // The other side of the same rule, and the one that keeps the first from being a suppression:
            // being downed twice over a campaign is twice the bad news, exactly as it is in RimWorld.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);
            EndOfTick();
            foreach (Hediff h in citizen.health.hediffSet.hediffs.ToList()) citizen.health.RemoveHediff(h);
            Assert.False(citizen.health.Downed);
            Beat(citizen);
            EndOfTick();

            Assert.Equal(quiet - 2f * Downed, Adaptation.AdaptDays, 4);
        }

        // ---- whose downing counts ----

        [Fact]
        public void Downing_an_attacker_does_not_ease_the_storyteller()
        {
            // The guard that matters most. Pawn_HealthTracker.MakeDowned runs for every pawn alive, so an
            // unguarded hook would have made the storyteller go easier on a colony every time it knocked an
            // enemy over — the exact opposite of what the adaptation curve is for.
            float quiet = BuildQuietTime();
            CivilizationOf(NewHuman("Citizen"));

            Pawn raider = NewHuman("Raider");
            raider.faction = Raiders();
            Beat(raider);
            EndOfTick();

            Assert.True(raider.health.Downed);
            Assert.Equal(quiet, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void Downing_an_animal_does_not_move_it()
        {
            // Humanlike only, as RimWorld's own filter is — and asserted with the animal *on the roster*, so
            // it is the species test doing the work and not membership.
            float quiet = BuildQuietTime();
            var husky = new Pawn(Husky, "Dog");
            CivilizationOf(husky);

            Beat(husky);
            EndOfTick();

            Assert.True(husky.health.Downed);
            Assert.Equal(quiet, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void A_pawn_belonging_to_no_civilization_at_all_does_not_move_it()
        {
            // Membership is read off the storyteller's own targets. A pawn nobody is telling a story about —
            // a wanderer, a test fixture — is not a loss the narrator should react to.
            float quiet = BuildQuietTime();
            Pawn stranger = NewHuman("Stranger");

            Beat(stranger);
            EndOfTick();

            Assert.True(stranger.health.Downed);
            Assert.Equal(quiet, Adaptation.AdaptDays, 4);
            Assert.False(StorytellerPawnEvents.Notify_PawnDowned(stranger, new DamageInfo(DamageDefOf.Blunt, 1f)));
        }

        // ---- violence, and the end of the tick (backlog 58) ----

        [Fact]
        public void A_citizen_who_collapses_without_a_blow_does_not_move_it()
        {
            // Fainting from hunger, sickness or exhaustion: the health tracker downs them with no DamageInfo at
            // all. Nothing attacked the settlement; RimWorld's adaptation does not count it, and neither do we.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            citizen.health.ForceDowned = true;
            EndOfTick();

            Assert.True(citizen.health.Downed);
            Assert.Equal(quiet, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void A_citizen_downed_by_a_wound_that_is_not_violence_does_not_move_it()
        {
            // The same legs, the same wounds, through the same worker, but a surgeon's knife
            // (externalViolence false). Only the classification differs from the beating above, so it is the
            // classification that is being read.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Patient");
            CivilizationOf(citizen);

            HurtUntilDown(citizen, SurgeryDamageDefOf.SurgicalCut);
            EndOfTick();

            Assert.Equal(quiet, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void A_downing_waits_for_the_end_of_the_tick()
        {
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);

            Assert.Equal(1, Adaptation.PendingDowned);
            Assert.Equal(quiet, Adaptation.AdaptDays, 4);

            EndOfTick();

            Assert.Equal(0, Adaptation.PendingDowned);
            Assert.Equal(quiet - Downed, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void A_citizen_cut_down_and_killed_in_the_same_tick_pays_only_for_the_death()
        {
            // One fight, one outcome: a man felled and finished in the same moment is a death, not a downing
            // and a death. RimWorld takes the pending downing back out when the death arrives that tick.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);

            Beat(citizen);
            citizen.health.Kill(new DamageInfo(DamageDefOf.Blunt, 999f), null);
            EndOfTick();

            Assert.True(citizen.Dead);
            Assert.Equal(0, Adaptation.PendingDowned);
            Assert.Equal(quiet - Death, Adaptation.AdaptDays, 4);
        }

        [Fact]
        public void The_game_clock_resolves_the_tick_through_the_storytellers_post_ticker()
        {
            // The wiring, not the method: the storyteller runs as a post-ticker in the real game loop
            // (Game.cs), after everything that could have downed or killed someone that tick.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);
            TickManager tm = Find.TickManager;
            tm.PostTickers.Add(_ => Find.Storyteller.StorytellerTick());

            Beat(citizen);
            tm.DoSingleTick();

            Assert.Equal(quiet - Downed, Adaptation.AdaptDays, 4);
        }

        // ---- persistence ----

        [Fact]
        public void What_a_downing_cost_the_storyteller_survives_a_save_and_a_load()
        {
            // The hook keeps no state of its own; what it moves is the adaptation clock, which is saved with
            // the storyteller. A downing the save forgets is a downing that did nothing, one reload later.
            float quiet = BuildQuietTime();
            Pawn citizen = NewHuman("Citizen");
            CivilizationOf(citizen);
            Beat(citizen);
            EndOfTick();

            float afterDowning = Adaptation.AdaptDays;
            Assert.True(afterDowning < quiet);

            string xml = Scribe.SaveToString(Find.Storyteller, "storyteller");
            global::SimWorld.Director.Storyteller loaded = Scribe.Load<global::SimWorld.Director.Storyteller>(
                xml, "storyteller", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            Assert.Equal(afterDowning, loaded.adaptation.AdaptDays, 4);
            Assert.Equal(Adaptation.TotalThreatPointsFactor(Medium), loaded.adaptation.TotalThreatPointsFactor(Medium), 4);
        }
    }
}
