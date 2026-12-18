using System;

using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 133: a year's name must read as a phrase a town would say, never as the chronicle's own wording.
    /// "Year 3: the year of the first stalled" (chaotic-101 day 170) and "the year of war between Bone Horde and
    /// Red Tribe — Declared by the player" (chaotic-99 and militarist-99 day 60) were both on the letter's title.
    /// Also the wedding line names the spouse whose surname the household takes (builder-101 day 180).
    /// </summary>
    [Collection("GlobalDefs")]
    public class YearTitleTests : ContentTestBase
    {
        public YearTitleTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static string Title(string line) =>
            YearReckoning.NameOfYear(new[] { new ChronicleEntry(10, line, "", 0f) { isMoment = true } }, 0, 100, 0, 0);

        [Fact]
        public void A_war_the_player_declared_is_named_without_the_chronicles_aside()
        {
            string title = Title("War declared: Bone Horde vs Red Tribe — Declared by the player.");
            Assert.Equal("the year of war between Bone Horde and Red Tribe", title);
            Assert.Equal("the year of war between Bone Horde and Red Tribe", Title("War declared: Bone Horde vs Red Tribe."));
        }

        [Fact]
        public void One_age_opening_names_the_year_after_it()
        {
            Assert.Equal("the year the Bronze age began", Title("Era reached: Bronze age, after Agrarian."));
            Assert.Equal("the year the Classical age began", Title("Era reached: Classical."));
        }

        /// <summary>Round 4, hands-off seed 99: Bronze opened on day 253, Classical on 296, and year 5 was named for
        /// Bronze alone though the town ended it Classical.</summary>
        [Fact]
        public void Two_ages_opening_in_one_year_are_both_named_in_order()
        {
            var moments = new[]
            {
                new ChronicleEntry(10, "Era reached: Bronze age, after Agrarian.", "", 0f) { isMoment = true },
                new ChronicleEntry(50, "Era reached: Classical, after Bronze age.", "", 0f) { isMoment = true },
            };
            Assert.Equal("the year the Bronze and Classical ages began", YearReckoning.NameOfYear(moments, 0, 100, 0, 0));
        }

        /// <summary>Round 4, builder seed 99 day 300 and trader seed 99 day 540: chronicle lines written as a whole
        /// sentence were dropped into "the year of the first …".</summary>
        [Fact]
        public void A_line_written_as_a_sentence_is_never_named_the_first_of_itself()
        {
            Assert.Equal("the year the town began to rebuild",
                Title("The town begins to rebuild in the forms of Medieval: the first household's new house is going up beside the old one."));
            Assert.Equal("the year the old houses came down",
                Title("The last stone town house in use is pulled down. One is kept, as it was, for the old quarter."));
        }

        [Fact]
        public void A_sentence_with_no_name_gives_way_to_the_years_next_moment()
        {
            var moments = new[]
            {
                new ChronicleEntry(10, "Birth: Ada joins the Moss family.", "", 0f) { isMoment = true },
                new ChronicleEntry(50, "Something happened that nobody gave a kind to.", "", 0f) { isMoment = true },
            };
            string title = YearReckoning.NameOfYear(moments, 0, 100, 0, 0);
            Assert.DoesNotContain("the first something", title, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("the year of the first birth", title);
        }

        [Fact]
        public void A_stall_is_named_as_a_stall()
        {
            Assert.Equal("the year the age stalled",
                Title("Stalled: \"a smithy standing\" at none yet for 30 days; none is planned."));
        }

        /// <summary>Every kind of line the chronicle writes in its own words, named as a year: none ends on a bare
        /// participle ("the first stalled", "the first camp abandoned") and none leaks wording meant for the log.</summary>
        [Theory]
        [InlineData("Stalled: x.")]
        [InlineData("Food short: x.")]
        [InlineData("Hand to mouth: x.")]
        [InlineData("Hunger: x.")]
        [InlineData("Recovery: x.")]
        [InlineData("Harvest home: x.")]
        [InlineData("Harvest home, a thin one: x.")]
        [InlineData("Captive died: x.")]
        [InlineData("Camp abandoned: x.")]
        [InlineData("Alliance broken: x.")]
        [InlineData("Raid ended: x.")]
        [InlineData("Raiders settled: x.")]
        [InlineData("War out of reach: x.")]
        [InlineData("War party sighted: x.")]
        [InlineData("War party turned back: x.")]
        [InlineData("Path chosen: x.")]
        [InlineData("Edict suspended: x.")]
        [InlineData("Edict resumed: x.")]
        [InlineData("Civilization emerged: x.")]
        [InlineData("Last founder: x.")]
        [InlineData("Treaty signed: x.")]
        [InlineData("Edict issued: x.")]
        [InlineData("Birth: x.")]
        [InlineData("Wedding: x.")]
        [InlineData("Something abandoned: x.")]
        public void Every_chronicle_kind_names_a_year_in_plain_words(string line)
        {
            string title = Title(line);
            Assert.StartsWith("the year", title, StringComparison.Ordinal);
            Assert.DoesNotContain("by the player", title, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("—", title, StringComparison.Ordinal);
            Assert.DoesNotContain(",", title, StringComparison.Ordinal);
            string last = title.Substring(title.LastIndexOf(' ') + 1);
            if (title.StartsWith("the year of the first ", StringComparison.Ordinal))
            {
                Assert.False(last.EndsWith("ed", StringComparison.Ordinal) || last == "broken" || last == "chosen",
                    "\"" + title + "\" ends on what happened, not on a thing");
            }
        }

        [Fact]
        public void A_wedding_names_the_spouse_whose_surname_the_household_takes()
        {
            Pawn bride = NewHuman("Willowmere");
            Pawn groom = NewHuman("Mordecai");
            bride.Name = new NameTriple("Willowmere", "Willowmere", "Ashgrove");
            groom.Name = new NameTriple("Mordecai", "Mordecai", "Ridgeback");

            Assert.Equal("Mordecai Ridgeback", FamilyManager.WeddingName(groom, bride, "Ridgeback"));
            Assert.Equal("Willowmere", FamilyManager.WeddingName(bride, groom, "Ridgeback"));

            // A spouse who already goes by the surname is not named twice.
            groom.Name = new NameTriple("Mordecai", "Ridgeback", "Ridgeback");
            Assert.Equal("Ridgeback", FamilyManager.WeddingName(groom, bride, "Ridgeback"));
        }
    }
}
