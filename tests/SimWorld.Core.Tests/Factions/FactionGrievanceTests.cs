using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// A civilization remembers what turned it against the player (<see cref="FactionGrievance"/>, kept by
    /// <see cref="Grievances"/>), and the raid letter and the diplomacy panel say it: "since you refused their
    /// tribute, 3 days ago". Asserted on what the player reads it for — the act, and that it is the right act —
    /// rather than on whole sentences.
    /// </summary>
    [Collection("GlobalDefs")]
    public class FactionGrievanceTests : ContentTestBase
    {
        public FactionGrievanceTests(CoreContentFixture content) : base(content)
        {
            Ablation.Clear();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
            QuestGen.ResetIdCounterForTests();
            Find.TickManager.DebugSetTicksGame(0);

            player = Add("Ours", "PlayerCivilization");
            them = Add("the Reed People", Rival);
        }

        private const string Rival = "TribalCivilization";

        private readonly Faction player;
        private readonly Faction them;

        private static Faction Add(string name, string defName)
        {
            var f = new Faction(DefDatabase<FactionDef>.GetNamed(defName), name, "F_" + name);
            Find.FactionManager.Add(f);
            return f;
        }

        private void StandAt(int goodwill) => player.SetRelationDirect(them, Faction.KindFromGoodwill(goodwill), goodwill);

        /// <summary>Refuses a tribute through the real quest part, with nothing in the treasury to pay it.</summary>
        private static void RefuseTribute(float onRefusal = -15f)
        {
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, null, "Seat", 0);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);

            var quest = new Quest { id = 1, initiateSignal = "quest1.initiate" };
            var part = new QuestPart_Tribute
            {
                inSignal = quest.initiateSignal,
                silverDemanded = 200f,
                factionDefName = Rival,
                goodwillOnRefusal = onRefusal,
            };
            quest.AddPart(part);
            quest.SendSignal(quest.initiateSignal);
            Assert.False(part.Outcome!.Value.Paid);
        }

        [Fact]
        public void Refusing_a_tribute_is_remembered_and_the_raid_reason_names_it()
        {
            StandAt(-70);
            RefuseTribute();
            Assert.True(player.HostileTo(them));

            FactionGrievance? g = Grievances.Against(player, them);
            Assert.NotNull(g);
            Assert.Equal(GrievanceKind.TributeRefused, g!.kind);
            Assert.Equal(15, g.goodwillLost);
            Assert.Equal(g.kind, Grievances.Against(them, player)!.kind);   // both sides agree

            string why = RaidCause.WhyHostile(them);
            Assert.Contains("-85", why);
            Assert.Contains("since you refused their tribute", why);
        }

        [Fact]
        public void Slow_drift_is_not_a_wrong_and_leaves_the_reason_as_it_was()
        {
            StandAt(-60);
            Assert.True(them.TryAffectGoodwillWith(player, -20, reason: Grievances.DriftReason));
            Assert.Null(Grievances.Against(player, them));
            Assert.DoesNotContain("since", RaidCause.WhyHostile(them));
        }

        [Fact]
        public void The_larger_wrong_is_the_one_named()
        {
            StandAt(-20);
            Find.TickManager.DebugSetTicksGame(1000);
            Assert.True(player.TryAffectGoodwillWith(them, -30, reason: QuestPart_Tribute.RefusedReason));
            Find.TickManager.DebugSetTicksGame(2000);
            Assert.True(player.TryAffectGoodwillWith(them, -10, reason: QuestPart_Tribute.RefusedReason));

            FactionGrievance g = Grievances.Against(player, them)!;
            Assert.Equal(30, g.goodwillLost);
            Assert.Equal(1000, g.tick);

            Find.TickManager.DebugSetTicksGame(3000);
            Assert.True(player.TryAffectGoodwillWith(them, -40, reason: QuestPart_Tribute.RefusedReason));
            g = Grievances.Against(player, them)!;
            Assert.Equal(40, g.goodwillLost);
            Assert.Equal(3000, g.tick);
        }

        [Fact]
        public void Getting_back_to_good_terms_forgets_it()
        {
            StandAt(-70);
            RefuseTribute();
            Assert.NotNull(Grievances.Against(player, them));

            Assert.True(player.TryAffectGoodwillWith(them, 100, reason: "Gift"));
            Assert.True(player.GoodwillWith(them) >= 0);
            Assert.Null(Grievances.Against(player, them));
            Assert.Null(Grievances.Against(them, player));
        }

        [Fact]
        public void A_war_they_declared_is_named_and_a_smaller_wrong_does_not_replace_it()
        {
            StandAt(-30);
            Assert.True(DiplomacyActions.DeclareWar(them, player, "test"));

            FactionGrievance g = Grievances.Against(player, them)!;
            Assert.Equal(GrievanceKind.TheyDeclaredWar, g.kind);
            Assert.Contains("are at war with you since they declared war on you", RaidCause.WhyHostile(them));

            // Already at the floor, so a refusal moves nothing; lift it first to give the refusal room to land.
            player.TryAffectGoodwillWith(them, 50, reason: "Gift");
            Assert.True(player.TryAffectGoodwillWith(them, -50, reason: QuestPart_Tribute.RefusedReason));
            Assert.Equal(GrievanceKind.TheyDeclaredWar, Grievances.Against(player, them)!.kind);
        }

        [Fact]
        public void A_war_the_player_declared_is_named_as_theirs()
        {
            StandAt(10);
            Assert.True(DiplomacyActions.DeclareWar(player, them, "test"));
            Assert.Equal(GrievanceKind.YouDeclaredWar, Grievances.Against(player, them)!.kind);
            Assert.Contains("since you declared war on them", RaidCause.WhyHostile(them));
        }

        [Fact]
        public void Wrongs_between_two_other_civilizations_are_not_kept()
        {
            Faction third = Add("the Hill Folk", "OutlanderCivilization");
            Assert.True(DiplomacyActions.DeclareWar(them, third, "test"));
            Assert.Null(them.RelationWith(third, allowNull: true)?.grievance);
        }

        [Fact]
        public void How_long_ago_reads_in_days()
        {
            var g = new FactionGrievance(GrievanceKind.TributeRefused, 15, tick: 0);
            Assert.Equal("under a day ago", g.Ago(GenDate.TicksPerDay - 1));
            Assert.Equal("a day ago", g.Ago(GenDate.TicksPerDay));
            Assert.Equal("3 days ago", g.Ago(3 * GenDate.TicksPerDay + 5));
        }

        [Fact]
        public void The_diplomacy_view_says_what_soured_things_and_nothing_when_nothing_did()
        {
            StandAt(-70);
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay);
            RefuseTribute();
            Find.TickManager.DebugSetTicksGame(3 * GenDate.TicksPerDay);

            FactionRelationView view = GodViewSnapshot.Capture().Civilizations.Single(c => c.Name == them.name);
            Assert.NotNull(view.Grievance);
            Assert.Contains("you refused their tribute", view.Grievance!);
            Assert.Contains("2 days ago", view.Grievance);

            Faction friend = Add("the Hill Folk", "OutlanderCivilization");
            friend.SetRelationDirect(player, FactionRelationKind.Neutral, 10);
            FactionRelationView friendly = GodViewSnapshot.Capture().Civilizations.Single(c => c.Name == friend.name);
            Assert.Null(friendly.Grievance);
        }

        [Fact]
        public void Asking_draws_nothing_from_the_random_stream()
        {
            StandAt(-70);
            RefuseTribute();
            uint before = Rand.Current.Iterations;
            RaidCause.WhyHostile(them);
            Grievances.Against(player, them);
            Assert.Equal(before, Rand.Current.Iterations);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_grievance()
        {
            StandAt(-70);
            Find.TickManager.DebugSetTicksGame(1234);
            RefuseTribute();

            string xml = Scribe.SaveToString(Find.FactionManager, "factionManager");
            FactionManager loaded = Scribe.Load<FactionManager>(xml, "factionManager", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);

            Faction loadedPlayer = loaded.OfPlayer!;
            Faction loadedThem = loaded.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(Rival))!;
            FactionGrievance g = Grievances.Against(loadedPlayer, loadedThem)!;
            Assert.Equal(GrievanceKind.TributeRefused, g.kind);
            Assert.Equal(15, g.goodwillLost);
            Assert.Equal(1234, g.tick);
        }

        /// <summary>End to end: refuse a tribute, they raid, and the raid letter says why.</summary>
        [Fact]
        public void The_raid_letter_after_a_refused_tribute_names_the_refusal()
        {
            StandAt(-70);
            RefuseTribute();

            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Ashford", 0);
            for (int i = 0; i < 6; i++) settlement.AddCitizen(NewHuman("Villager" + i));
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });

            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            Assert.True(worker.TryExecute(new IncidentParms { target = target, points = 400f, faction = them }));

            Letter letter = Find.LetterStack.LettersListForReading.Last(l => l.label.StartsWith("Raid:"));
            Assert.Contains("since you refused their tribute", letter.text);
        }
    }
}
