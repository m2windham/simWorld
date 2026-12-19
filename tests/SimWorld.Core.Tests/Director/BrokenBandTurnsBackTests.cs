using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// An outlaw band seen coming does not arrive once a posse has broken the outlaws (round 5 blind review, builder seed
    /// 101, day 132: the posse "broke the outlaws, roads clear for 120 days", and the outlaws sighted that same day raided
    /// the next).
    /// </summary>
    [Collection("GlobalDefs")]
    public class BrokenBandTurnsBackTests : ContentTestBase
    {
        public BrokenBandTurnsBackTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void Outlaws_seen_coming_turn_back_while_a_posse_has_the_roads_clear()
        {
            ChoicePose pose = ChoicePose.New();
            Faction outlaws = OutlawBand.GetOrMake();
            Assert.Null(RaidForewarning.WhyTurnedBack(outlaws));

            var part = new QuestPart_OutlawPosse
            {
                band = 3,
                homeName = pose.Home.name,
                homeTile = pose.Home.tile,
                clearedUntilTick = Find.TickManager.TicksGame + 10 * GenDate.TicksPerDay,
            };
            var quest = new Quest { id = 9301, root = OutlawPosseQuestDefOf.Quest_OutlawPosse };
            quest.AddPart(part);
            Find.QuestManager.Add(quest);

            string? why = RaidForewarning.WhyTurnedBack(outlaws);
            Assert.Equal("the posse broke their band on the roads", why);

            Find.TickManager.DebugSetTicksGame(part.clearedUntilTick);
            Assert.Null(RaidForewarning.WhyTurnedBack(outlaws));
        }
    }
}
