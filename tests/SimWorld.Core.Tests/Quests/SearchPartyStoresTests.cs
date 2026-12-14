using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Quests
{
    /// <summary>
    /// A survivor a search party brings home asks to stay as a wanderer does, and weighs the town's stores the same
    /// way (backlog 123's rule, <see cref="TownIntake"/>): with nothing put by in a farming town they mostly go home
    /// with their own people, who have bread to give them, and the letter says so. A town with its larder in hand,
    /// or a foraging band, keeps them exactly as before. Births and the player's own choices (refugee offers,
    /// recruiting a prisoner) are not this rule's: a prisoner already eats the town's bread, and a refugee offer
    /// already shows its cost and leaves the choice to the player.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SearchPartyStoresTests : ContentTestBase
    {
        public SearchPartyStoresTests(CoreContentFixture content) : base(content)
        {
        }

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        private static void FarmingTown()
        {
            foreach (ResearchProjectDef p in DefDatabase<EraDef>.GetNamed("SticksAndStones").Projects) SeedForSetup(p);
            Assert.False(TownIntake.ForagersShare(), "the town is past the first age");
        }

        private static void EmptyTheStores(Settlement town)
        {
            foreach (ThingDef def in town.Stores.Keys.ToList())
            {
                if (def.IsNutritionGivingIngestible) town.SetStoreCount(def, 0);
            }
        }

        private readonly struct Search
        {
            public Search(SearchOutcome outcome, bool joined, bool wentHome, string letter)
            {
                Outcome = outcome;
                Joined = joined;
                WentHome = wentHome;
                Letter = letter;
            }

            public SearchOutcome Outcome { get; }
            public bool Joined { get; }
            public bool WentHome { get; }
            public string Letter { get; }
        }

        /// <summary>Forty fixed searches, one after another, from a town whose stores are set by
        /// <paramref name="stores"/> before each one comes home.</summary>
        private static List<Search> Searches(bool farming, System.Action<Settlement> stores)
        {
            ChoicePose pose = ChoicePose.New();
            if (farming) FarmingTown();
            Faction people = pose.Neighbours();
            var seen = new List<Search>();
            for (int seed = 1; seed <= 40; seed++)
            {
                pose.Player.SetRelationDirect(people, FactionRelationKind.Neutral, 0);
                var part = new QuestPart_SearchParty
                {
                    count = 2,
                    days = 4,
                    seed = seed,
                    rewardSilver = 200f,
                    peopleLoadId = people.loadID,
                    peopleName = people.name,
                    inSignal = "Search.Initiate",
                };
                var quest = new Quest { id = 9100 + seed, root = ChoiceQuestDefOf.Quest_SearchParty, initiateSignal = "Search.Initiate" };
                quest.AddPart(part);
                quest.appearanceTick = Find.TickManager.TicksGame;
                Find.QuestManager.Add(quest);
                quest.Accept();
                Assert.True(part.Away, "seed " + seed + " sent nobody");
                stores(pose.Home);
                Find.TickManager.DebugSetTicksGame(part.returnTick);
                quest.QuestTick();
                Letter back = Find.LetterStack.LettersListForReading.Last();
                seen.Add(new Search(part.outcome, part.Recruit != null, part.wentHome, back.text));
                if (part.Recruit != null) Assert.Contains(part.Recruit, pose.Home.Citizens);
            }
            return seen;
        }

        private static void Full(Settlement town)
        {
            EmptyTheStores(town);
            town.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 5000);
        }

        [Fact]
        public void With_nothing_put_by_a_survivor_who_asks_to_stay_mostly_goes_home_and_the_letter_says_so()
        {
            List<Search> fed = Searches(farming: true, Full);
            List<Search> bare = Searches(farming: true, EmptyTheStores);

            // The same searches find the same things: the stores weigh only whether a survivor stays.
            Assert.Equal(fed.Select(s => s.Outcome), bare.Select(s => s.Outcome));

            int asked = fed.Count(s => s.Joined);
            Assert.True(asked >= 3, "too few survivors asked to stay to show anything: " + asked);
            Assert.DoesNotContain(fed, s => s.WentHome);

            int stayed = bare.Count(s => s.Joined);
            int wentHome = bare.Count(s => s.WentHome);
            Assert.Equal(asked, stayed + wentHome);
            Assert.True(wentHome > stayed, "with bare stores most should go home: " + stayed + " stayed, " + wentHome + " went home");
            for (int i = 0; i < bare.Count; i++)
            {
                if (bare[i].Joined) Assert.True(fed[i].Joined, "a survivor stayed in the bare town who would not have in the fed one");
                if (bare[i].WentHome)
                {
                    Assert.Contains("went home", bare[i].Letter);
                    Assert.DoesNotContain("has joined", bare[i].Letter);
                }
            }
        }

        [Fact]
        public void A_foraging_band_takes_in_every_survivor_who_asks_whatever_its_stores()
        {
            List<Search> fed = Searches(farming: false, Full);
            List<Search> bare = Searches(farming: false, EmptyTheStores);
            Assert.Equal(fed.Select(s => s.Joined), bare.Select(s => s.Joined));
            Assert.DoesNotContain(bare, s => s.WentHome);
        }
    }
}
