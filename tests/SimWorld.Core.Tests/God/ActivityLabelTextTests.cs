using System;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// What the roster prints beside a person's name. Two faults the text-cleanup pass found on screen: every
    /// line ended in a full stop ("foraging."), which a list column does not carry, and nine jobs printed
    /// their placeholder verbatim ("refueling TargetA."), because nothing filled it in.
    /// </summary>
    [Collection("GlobalDefs")]
    public sealed class ActivityLabelTextTests : ContentTestBase
    {
        public ActivityLabelTextTests(CoreContentFixture content) : base(content) { }

        [Fact]
        public void A_report_loses_its_full_stop_and_names_its_target()
        {
            Pawn patient = NewHuman("Ada");

            Assert.Equal("foraging", CitizenLine.ReportText("foraging.", LocalTargetInfo.Invalid));
            Assert.Equal("dressing Ada", CitizenLine.ReportText("dressing TargetA.", patient));
            // No thing to name (a cell target, or none): a pronoun, never the placeholder.
            Assert.Equal("refueling it", CitizenLine.ReportText("refueling TargetA.", LocalTargetInfo.Invalid));
        }

        [Fact]
        public void No_shipped_job_report_reaches_the_roster_with_a_placeholder_or_a_full_stop()
        {
            foreach (JobDef job in DefDatabase<JobDef>.AllDefs.Where(j => !string.IsNullOrEmpty(j.reportString)))
            {
                string shown = CitizenLine.ReportText(job.reportString!, LocalTargetInfo.Invalid);
                Assert.DoesNotContain(CitizenLine.TargetAToken, shown);
                Assert.False(shown.EndsWith(".", StringComparison.Ordinal), job.defName + ": " + shown);
            }
        }
    }
}
