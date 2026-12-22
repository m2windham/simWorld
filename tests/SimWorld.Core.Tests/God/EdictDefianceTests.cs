using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// When a town is at breaking point three times in a season, the standing order weighing most on it at the third
    /// stops being obeyed and lapses (<see cref="EdictDefiance"/>, backlog 91): the 1917 mutinies, the Roman secession, the poll tax risings.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EdictDefianceTests : ContentTestBase
    {
        public EdictDefianceTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
        }

        private static EdictDef Arms => CombatAIDefOf.TakeUpArms;

        private static void Advance(int days) => Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + days * GenDate.TicksPerDay);

        private List<Pawn> Town(int count)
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
            return people;
        }

        /// <summary>Half the town at breaking point now, then the month's review.</summary>
        private static void Breaking(List<Pawn> people)
        {
            foreach (Pawn p in people) p.needs.mood!.thoughts.TotalMoodOffset();
            for (int i = 0; i < people.Count / 2; i++) people[i].needs.mood!.CurLevel = 0.02f;
            EdictReview.GodTick(Find.TickManager.TicksGame);
        }

        private static int Grievances() =>
            Find.LetterStack.LettersListForReading.Count(l => l.label == "Grumbling in Bramblemarsh");

        [Fact]
        public void Three_grievances_in_a_season_about_the_same_order_and_the_town_stops_heeding_it()
        {
            List<Pawn> people = Town(6);
            Assert.True(Find.God.Activate(Arms));
            Advance(40);
            Breaking(people);
            Advance(EdictReview.GrievanceSpacingDays + 1);
            Breaking(people);
            Assert.Equal(2, Grievances());
            Assert.True(Find.God.IsIssued(Arms), "two grievances already ended the order");

            Advance(EdictReview.GrievanceSpacingDays + 1);
            Breaking(people);
            Assert.Equal(3, Grievances());
            Assert.False(Find.God.IsIssued(Arms), "the order still stands after three grievances in a season");
            Letter lapse = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "The people no longer heed the order to take up arms");
            Assert.StartsWith("Three times in recent months a third or more of Bramblemarsh has been at breaking point, and what weighs on them most now is the order to take up arms", lapse.text, StringComparison.Ordinal);
            Assert.Contains("it has lapsed", lapse.text, StringComparison.Ordinal);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith(EdictDefiance.ChroniclePrefix, StringComparison.Ordinal));

            // The grievances before the lapse are spent: the next one does not end the order again at once.
            Advance((int)Math.Ceiling(Arms.cooldownDays) + 1);
            Assert.True(Find.God.Activate(Arms));
            Advance(EdictReview.GrievanceSpacingDays + 1);
            Breaking(people);
            Assert.True(Find.God.IsIssued(Arms), "one grievance after a lapse ended the order again");
            Assert.True(Find.God.Deactivate(Arms));

            // It can be given again once any wait is over, and it starts fresh: its wear starts from new.
            Advance((int)Math.Ceiling(Arms.cooldownDays) + 1);
            Assert.True(Find.God.Activate(Arms));
            Assert.Equal(0, EdictWear.DaysInForce(Arms));
            Assert.Equal(1f, EdictWear.Factor(Arms));
        }

        [Fact]
        public void Grievances_spread_over_more_than_a_season_leave_the_order_standing()
        {
            List<Pawn> people = Town(6);
            Assert.True(Find.God.Activate(Arms));
            Advance(40);
            for (int i = 0; i < 4; i++)
            {
                Breaking(people);
                Advance(EdictDefiance.WindowDays / 2 + 1);
            }
            Assert.Equal(4, Grievances());
            Assert.True(Find.God.IsIssued(Arms), "grievances a season and more apart ended the order");
        }

        [Fact]
        public void The_lapse_letter_says_when_the_order_can_be_given_again()
        {
            string text = EdictDefiance.Text(Arms, "Bramblemarsh", 3, 466);
            Assert.Contains("which has stood 466 days", text, StringComparison.Ordinal);
            Assert.Contains(Arms.cooldownDays > 0f ? "It can be given again in " : "It can be given again, and starts fresh.", text, StringComparison.Ordinal);

            // An order named as a thing reads as one: "the great works mandate", never "the order to great works mandate".
            EdictDef works = DefDatabase<EdictDef>.GetNamed("GreatWorksMandate");
            string worksText = EdictDefiance.Text(works, "Windcombe", 3, 120);
            Assert.Contains("what weighs on them most now is the great works mandate, which has stood 120 days", worksText, StringComparison.Ordinal);
            Assert.DoesNotContain("order to great", worksText, StringComparison.Ordinal);
        }
    }
}
