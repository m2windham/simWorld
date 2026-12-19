using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.Thoughts;

using Xunit;

using Cause = SimWorld.God.EdictReview.Cause;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// The dispatch tells of a season's change in spirits (round 4 review: builder seed 101 slid from 0.69 to 0.52
    /// over 140 days and no letter said so). A fall names what weighs most, the way the grievance letter does; a rise
    /// is told in one line; a small drift is not told at all.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SeasonDispatchSpiritsTests : ContentTestBase
    {
        public SeasonDispatchSpiritsTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static ThoughtDef AnyThought() => DefDatabase<ThoughtDef>.AllDefs.First();

        [Fact]
        public void A_fall_names_the_heaviest_causes_with_their_cost()
        {
            ThoughtDef def = AnyThought();
            var causes = new List<Cause>
            {
                new Cause("Slept in the cold", def, -180f, 30),
                new Cause("Ate without a table", def, -66f, 22),
                new Cause("Ugly surroundings", def, -10f, 5),
            };
            string? text = SeasonDispatch.SpiritsText(0.69f, 0.52f, causes);
            Assert.Equal("Spirits fell over the season, from 69% to 52%. What weighs on them most is slept in the cold (-6 each, "
                + "on 30 people), then ate without a table (-3 each, on 22 people).", text);
        }

        [Fact]
        public void A_rise_is_one_line_and_a_small_drift_is_not_told()
        {
            Assert.Equal("Spirits rose over the season, from 52% to 66%.", SeasonDispatch.SpiritsText(0.52f, 0.66f, null));
            Assert.Null(SeasonDispatch.SpiritsText(0.60f, 0.60f - SeasonDispatch.SpiritsShift / 2f, null));
            Assert.Null(SeasonDispatch.SpiritsText(0.60f, 0.60f + SeasonDispatch.SpiritsShift / 2f, null));
            Assert.Equal("Spirits fell over the season, from 80% to 60%.", SeasonDispatch.SpiritsText(0.8f, 0.6f, null));
        }

        [Fact]
        public void Spirits_follow_the_tally_in_the_dispatch()
        {
            string? text = SeasonDispatch.DispatchText(new string[0], new string[0], new SeasonTally(1, 0, 0, 0),
                spirits: "Spirits rose over the season, from 50% to 70%.");
            Assert.Equal("1 born. Spirits rose over the season, from 50% to 70%.", text);
            Assert.NotNull(SeasonDispatch.DispatchText(new string[0], new string[0], new SeasonTally(0, 0, 0, 0),
                spirits: "Spirits rose over the season, from 50% to 70%."));
        }

        [Fact]
        public void A_town_whose_spirits_sank_hears_it_at_the_seasons_turn()
        {
            ChoicePose pose = ChoicePose.New("4");
            List<Pawn> people = pose.Home.Citizens.Where(global::SimWorld.God.EdictReview.Counts).ToList();
            Assert.True(people.Count >= global::SimWorld.God.EdictReview.GrievanceMinPeople);
            foreach (Pawn p in people) p.needs!.mood!.CurLevelPercentage = 0.8f;
            var dispatch = new SeasonDispatch();
            dispatch.SeasonTick(pose.Civ);

            foreach (Pawn p in people) p.needs!.mood!.CurLevelPercentage = 0.55f;
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerQuadrum);
            dispatch.SeasonTick(pose.Civ);

            Letter letter = Find.LetterStack.LettersListForReading.Single(l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.Contains("Spirits fell over the season, from 80% to 55%.", letter.text);
        }

        [Fact]
        public void A_label_reads_lower_case_mid_sentence_unless_it_opens_with_capitals()
        {
            Assert.Equal("slept in the cold", SeasonDispatch.Uncap("Slept in the cold"));
            Assert.Equal("AI core lost", SeasonDispatch.Uncap("AI core lost"));
        }

        [Fact]
        public void The_mood_a_season_began_with_survives_a_save_and_an_old_save_tells_nothing()
        {
            ChoicePose pose = ChoicePose.New("5");
            List<Pawn> people = pose.Home.Citizens.Where(global::SimWorld.God.EdictReview.Counts).ToList();
            foreach (Pawn p in people) p.needs!.mood!.CurLevelPercentage = 0.8f;
            var dispatch = new SeasonDispatch();
            dispatch.SeasonTick(pose.Civ);
            string xml = Scribe.SaveToString(dispatch, "dispatch");
            Assert.Contains("<moodAtSeasonStart>0.8", xml);
            SeasonDispatch loaded = Scribe.Load<SeasonDispatch>(xml, "dispatch");
            Assert.Contains("<moodAtSeasonStart>0.8", Scribe.SaveToString(loaded, "dispatch"));

            string old = xml.Replace(xml.Substring(xml.IndexOf("<moodAtSeasonStart>"),
                xml.IndexOf("</moodAtSeasonStart>") + "</moodAtSeasonStart>".Length - xml.IndexOf("<moodAtSeasonStart>")), "");
            SeasonDispatch fromOld = Scribe.Load<SeasonDispatch>(old, "dispatch");
            foreach (Pawn p in people) p.needs!.mood!.CurLevelPercentage = 0.4f;
            Find.Storyteller.RecordChronicle("Birth: Ada joins family 1.");
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerQuadrum);
            fromOld.SeasonTick(pose.Civ);
            Letter letter = Find.LetterStack.LettersListForReading.Single(l => l.def == CalendarLetterDefOf.SeasonDispatch);
            Assert.StartsWith("1 born.", letter.text);
            Assert.DoesNotContain("Spirits", letter.text);
        }
    }
}
