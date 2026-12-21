using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// Refugees flee something (round 5 blind review: ten to fourteen identical offers a run with nothing behind
    /// them): the offer names what the world has actually done, newest and gravest first, and the plain line only
    /// when nothing has happened.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RefugeeCauseTests : ContentTestBase
    {
        public RefugeeCauseTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.QuestManager = new QuestManager();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            QuestGen.ResetIdCounterForTests();
        }

        private static void Town()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager.Add(player);
            var seat = new Settlement(WorldObjectDefOf.Settlement, 1, player, "Oakmere", 0);
            for (int i = 0; i < 6; i++) seat.AddCitizen(NewHuman("Citizen" + i));
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { seat });
            Find.Storyteller.RegisterTarget(target);
        }

        private static string Offer() =>
            QuestGen.Generate(DefDatabase<QuestScriptDef>.GetNamed("Quest_Refugees"), new Slate()).description;

        [Fact]
        public void With_nothing_behind_them_the_offer_keeps_the_plain_line()
        {
            Town();
            Assert.Equal(RefugeeCause.Plain, Offer());
        }

        [Fact]
        public void A_broken_camp_s_remnant_comes_asking()
        {
            Town();
            Find.Storyteller.RecordChronicle("Raid ended: Grey Keep at Oakmere, 5 came, 3 fell; we lost 0.");
            Find.Storyteller.RecordChronicle("Camp abandoned: Grey Keep left Ashford, too few to hold it after their losses.");
            Assert.Equal("What is left of Grey Keep's camp at Ashford, which broke up after its losses, stand at the gate and ask to be taken in.", Offer());
        }

        [Fact]
        public void An_overrun_town_s_families_come_asking()
        {
            Town();
            Find.Storyteller.RecordChronicle("Raid: Red Tribe overran Ashford; 4 people lost defending it.");
            Assert.Contains("driven out of Ashford when Red Tribe overran it", Offer());
        }

        [Fact]
        public void A_raid_here_brings_the_outlying_farms_and_outlaws_bring_the_robbed()
        {
            Town();
            Find.Storyteller.RecordChronicle(OutlawRoads.ChroniclePrefix + "a band of 5 robbed the carts coming into Oakmere.");
            Assert.Contains("robbed of everything", Offer());
            Find.Storyteller.RecordChronicle("Raid ended: Grey Keep at Oakmere, 5 came, 3 fell; we lost 0.");
            Assert.Contains("burned out by the same Grey Keep raiders", Offer());
        }

        [Fact]
        public void Once_a_posse_has_cleared_the_roads_nobody_comes_robbed_by_the_outlaws()
        {
            Town();
            Find.Storyteller.RecordChronicle(OutlawRoads.ChroniclePrefix + "a band of 5 robbed the carts coming into Oakmere.");
            var quest = new Quest { id = 9401, root = OutlawPosseQuestDefOf.Quest_OutlawPosse };
            quest.AddPart(new QuestPart_OutlawPosse
            {
                band = 5,
                homeName = "Oakmere",
                homeTile = 1,
                clearedUntilTick = Find.TickManager.TicksGame + 60 * GenDate.TicksPerDay,
            });
            Find.QuestManager.Add(quest);
            Assert.Equal(RefugeeCause.Plain, Offer());
        }

        [Fact]
        public void An_old_cause_no_longer_sends_anyone()
        {
            Town();
            Find.Storyteller.RecordChronicle("Raid ended: Grey Keep at Oakmere, 5 came, 3 fell; we lost 0.");
            Find.TickManager.DebugSetTicksGame((RefugeeCause.RaidedForDays + 1) * GenDate.TicksPerDay);
            Assert.Equal(RefugeeCause.Plain, Offer());
        }

        [Fact]
        public void The_cause_draws_nothing()
        {
            Town();
            Find.Storyteller.RecordChronicle("Camp abandoned: Grey Keep left Ashford, too few to hold it after their losses.");
            Rand.PushState(7);
            int before = Rand.Int;
            Rand.PopState();
            Rand.PushState(7);
            RefugeeCause.Describe();
            int after = Rand.Int;
            Rand.PopState();
            Assert.Equal(before, after);
        }
    }
}
