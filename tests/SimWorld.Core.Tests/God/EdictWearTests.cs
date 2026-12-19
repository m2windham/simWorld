using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// Standing orders wear (lane L6, decisions C4) and the town talks back about them (feedback D): an edict's mood
    /// cost grows with time in force, a town under Take up arms asks to lay them down once the raids stop, and a town
    /// at breaking point names its heaviest shared cause and the order it comes from.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EdictWearTests : ContentTestBase
    {
        public EdictWearTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static EdictDef Arms => CombatAIDefOf.TakeUpArms;

        private static void Advance(int days) => Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + days * GenDate.TicksPerDay);

        private static float BaseMood(EdictDef edict) => edict.moodThought!.stages[0].baseMoodEffect;

        /// <summary>A raid on the chronicle now: the call to arms still has its reason.</summary>
        private static void Raid() => Find.Storyteller.RecordChronicle(IncidentDefOf.RaidEnemy!.defName);

        [Fact]
        public void A_standing_order_costs_more_the_longer_it_stands_and_stops_growing()
        {
            // Raids keep coming throughout, so this is the wear of time alone, not of an order without its cause.
            Assert.True(Find.God.Activate(Arms));
            Assert.Equal(1f, EdictWear.Factor(Arms));
            Assert.Equal(typeof(Thought_UnderEdict), Arms.moodThought!.ThoughtClass);

            Pawn p = NewHuman("Ada");
            var thought = new Thought_UnderEdict { pawn = p, def = Arms.moodThought! };
            float fresh = thought.BaseMoodOffset;
            Assert.Equal(BaseMood(Arms), fresh, 3);

            Advance(EdictWear.FirstWearDays + 1);
            Raid();
            float aYear = thought.BaseMoodOffset;
            Assert.True(aYear < fresh, "a year in force costs more (" + aYear + " vs " + fresh + ")");

            Advance(EdictWear.SecondWearDays);
            Raid();
            float long_ = thought.BaseMoodOffset;
            Assert.True(long_ < aYear, "three years in force costs more again");
            Advance(10 * GenDate.DaysPerYear);
            Raid();
            Assert.Equal(long_, thought.BaseMoodOffset, 3);
            Assert.True(long_ >= fresh * 3f, "the cost is bounded");

            Assert.True(Find.God.Deactivate(Arms));
            Assert.Equal(1f, EdictWear.Factor(Arms));
            Assert.Equal(-1, EdictWear.DaysInForce(Arms));
        }

        [Fact]
        public void An_order_that_runs_a_fixed_course_never_wears()
        {
            EdictDef fixedCourse = DefDatabase<EdictDef>.AllDefsListForReading.First(e => e.durationDays > 0f && e.moodThought != null);
            Assert.False(EdictWear.Wears(fixedCourse));
            Assert.True(EdictWear.Wears(Arms));
        }

        [Fact]
        public void The_edict_view_says_how_long_it_has_stood_and_what_it_costs_now()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(EdictWear.FirstWearDays + 5);
            EdictOption option = GodViewSnapshot.Capture().Edicts.Single(e => e.DefName == Arms.defName);
            Assert.Equal(EdictWear.FirstWearDays + 5, option.InForceDays);
            Assert.True(option.MoodCostNow < BaseMood(Arms));
            Assert.Contains(option.Effects, l => l.StartsWith("The cost grows the longer it stands", StringComparison.Ordinal));

            EdictOption idle = GodViewSnapshot.Capture().Edicts.First(e => !e.IsActive);
            Assert.Null(idle.InForceDays);
        }

        [Fact]
        public void A_month_without_a_raid_under_arms_brings_one_letter_asking_to_lay_them_down()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(EdictReview.QuietDaysToAsk - 1);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "The people ask to lay down arms");

            Advance(2);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Letter asked = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "The people ask to lay down arms");
            Assert.StartsWith("No raider has come in " + (EdictReview.QuietDaysToAsk + 1) + " days", asked.text, StringComparison.Ordinal);
            Assert.Contains("Rescinding it", asked.text, StringComparison.Ordinal);

            Advance(3);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "The people ask to lay down arms");
        }

        [Fact]
        public void A_raid_inside_the_month_keeps_the_question_from_being_asked()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(20);
            Find.Storyteller.TryFire(new FiringIncident(IncidentDefOf.RaidEnemy, null, new IncidentParms()));
            // Whether or not the raid could land here, the question waits on the chronicle's own record of raids.
            int lastRaid = EdictReview.LastRaidTick();
            Advance(EdictReview.QuietDaysToAsk - 15);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            bool asked = Find.LetterStack.LettersListForReading.Any(l => l.label == "The people ask to lay down arms");
            Assert.Equal(lastRaid < 0, asked);
        }

        [Fact]
        public void The_lay_down_arms_letter_says_the_cost_grew()
        {
            Assert.True(Find.God.Activate(Arms));
            Advance(EdictWear.FirstWearDays + 1);
            string text = EdictReview.LayDownArmsText(Arms, EdictWear.DaysInForce(Arms), 30);
            Assert.Contains("when it was new", text, StringComparison.Ordinal);
            Assert.Contains("has stood " + (EdictWear.FirstWearDays + 1) + " days", text, StringComparison.Ordinal);
        }

        private static (Settlement town, List<Pawn> people) Town(int count)
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Us", "F_Us");
            Find.FactionManager = new FactionManager();
            Find.FactionManager.Add(player);
            var world = new CoreWorld();
            Find.World = world;
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, player, "Bramblemarsh", 0);
            world.worldObjects.Add(town);
            var people = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn p = NewHuman("Citizen" + i);
                p.SetFaction(player);
                town.AddCitizen(p);
                people.Add(p);
            }
            return (town, people);
        }

        [Fact]
        public void A_town_at_breaking_point_names_the_order_it_resents_once_a_month()
        {
            (_, List<Pawn> people) = Town(6);
            Assert.True(Find.God.Activate(Arms));
            Advance(40);
            foreach (Pawn p in people)
            {
                p.needs.mood!.thoughts.TotalMoodOffset(); // let the situational thoughts be computed
            }
            for (int i = 0; i < 3; i++) people[i].needs.mood!.CurLevel = 0.02f;
            Assert.True(EdictReview.AtBreakingPoint(people[0]));

            List<EdictReview.Cause> causes = EdictReview.CausesAcross(people);
            Assert.NotEmpty(causes);
            Assert.Equal(Arms.moodThought, causes[0].Thought);
            Assert.Equal(people.Count, causes[0].People);

            EdictReview.GodTick(Find.TickManager.TicksGame);
            Letter grievance = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Grumbling in Bramblemarsh");
            Assert.StartsWith("3 of 6 people in Bramblemarsh are at breaking point.", grievance.text, StringComparison.Ordinal);
            Assert.Contains("from the order to " + Arms.label + ", which has stood 40 days", grievance.text, StringComparison.Ordinal);
            Assert.Contains("no raider has come in 40 days", grievance.text, StringComparison.Ordinal);

            Advance(EdictReview.GrievanceSpacingDays - 1);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Grumbling in Bramblemarsh");
            Advance(2);
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Assert.Equal(2, Find.LetterStack.LettersListForReading.Count(l => l.label == "Grumbling in Bramblemarsh"));
        }

        [Fact]
        public void A_few_unhappy_people_are_not_a_town_grievance()
        {
            (_, List<Pawn> people) = Town(9);
            Assert.True(Find.God.Activate(Arms));
            Advance(5);
            foreach (Pawn p in people) p.needs.mood!.thoughts.TotalMoodOffset();
            people[0].needs.mood!.CurLevel = 0.02f;
            people[1].needs.mood!.CurLevel = 0.02f;
            EdictReview.GodTick(Find.TickManager.TicksGame);
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Grumbling", StringComparison.Ordinal));
        }
    }
}
