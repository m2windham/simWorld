using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;
using Xunit.Abstractions;

using EraDef = global::SimWorld.Research.EraDef;
using ResearchFinishedLetter = global::SimWorld.Research.ResearchFinishedLetter;
using ResearchManager = global::SimWorld.Research.ResearchManager;
using ResearchProjectDef = global::SimWorld.Research.ResearchProjectDef;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// The season's dispatch says of each quiet discovery only what it does (<see cref="DiscoveryNote"/>). It used to
    /// say of every one that it "opens nothing new to build or make yet": the "yet" promised a later unlock, and most
    /// of the tree has none (backlog 124; Dec 13 engagement runs, 8 to 29 such lines a run). Letters must never
    /// contradict what happens.
    /// </summary>
    public class SeasonDispatchDiscoveryTests : ContentTestBase
    {
        private readonly ResearchManager manager;
        private readonly ITestOutputHelper output;

        public SeasonDispatchDiscoveryTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            manager = new ResearchManager();
            Find.ResearchManager = manager;
            Find.LetterStack = new LetterStack();
        }

        private static readonly SeasonTally Quiet = new SeasonTally(0, 0, 0, 0);

        private static string Text(params (string name, DiscoveryNote note)[] found) =>
            SeasonDispatch.DispatchText(found.Select(f => f.name).ToList(), new string[0], Quiet, null,
                found.Select(f => f.note).ToList())!;

        // ---- the wording ----

        [Fact]
        public void No_line_promises_a_later_unlock_with_yet()
        {
            string[] texts =
            {
                Text(("Hunting", DiscoveryNote.CountsToward("Sticks and stones age"))),
                Text(("Music", DiscoveryNote.OpensNothing), ("Dance", DiscoveryNote.OpensNothing)),
                Text(("Pottery", DiscoveryNote.StepToward(new[] { "kiln" }, new string[0]))),
                Text(("Hunting", DiscoveryNote.CountsToward("Sticks and stones age")), ("Music", DiscoveryNote.OpensNothing)),
            };
            Assert.All(texts, t => Assert.DoesNotContain("yet", t));
        }

        [Fact]
        public void Projects_of_one_kind_read_as_one_sentence()
        {
            Assert.Equal("The scholars worked out Hunting and Storytelling, which counted toward the learning of the Sticks and stones age.",
                Text(("Hunting", DiscoveryNote.CountsToward("Sticks and stones age")), ("Storytelling", DiscoveryNote.CountsToward("Sticks and stones age"))));
            Assert.Equal("The scholars worked out Music, which opens nothing new to build or make.",
                Text(("Music", DiscoveryNote.OpensNothing)));
            Assert.Equal("The scholars worked out Pottery, a step toward the kiln.",
                Text(("Pottery", DiscoveryNote.StepToward(new[] { "kiln" }, new string[0]))));
        }

        [Fact]
        public void Mixed_projects_are_each_told_for_what_they_do()
        {
            string text = Text(
                ("Hunting", DiscoveryNote.CountsToward("Sticks and stones age")),
                ("Pottery", DiscoveryNote.StepToward(new[] { "kiln" }, new[] { "fire a pot" })),
                ("Music", DiscoveryNote.OpensNothing),
                ("Barter", DiscoveryNote.CountsToward("Agrarian age")));

            Assert.StartsWith("The scholars worked out Hunting, Pottery, Music and Barter.", text);
            Assert.Contains("Pottery was a step toward the kiln and new work (fire a pot).", text);
            Assert.Contains("Hunting counted toward the learning of the Sticks and stones age; Barter counted toward the learning of the Agrarian age.", text);
            Assert.Contains("Music opens nothing new to build or make.", text);
        }

        [Fact]
        public void A_discovery_whose_note_is_not_known_is_named_and_nothing_is_claimed()
        {
            string text = SeasonDispatch.DispatchText(new[] { "Cordage" }, new string[0], Quiet)!;
            Assert.Equal("The scholars worked out Cordage.", text);
        }

        // ---- the claims against the tree ----

        [Fact]
        public void Across_the_tree_every_dispatch_claim_is_what_the_project_does()
        {
            // Learn the whole authored tree in an order that always has the prerequisites first, and for every
            // project that would go to the dispatch (it opens nothing at once and finishes no age), check the
            // claim against the project itself at the moment it finished.
            var remaining = new List<ResearchProjectDef>(DefDatabase<ResearchProjectDef>.AllDefsListForReading);
            var kinds = new Dictionary<DiscoveryKind, int>();
            int dispatched = 0;
            for (int guard = 0; remaining.Count > 0 && guard < 10000; guard++)
            {
                ResearchProjectDef? next = remaining.FirstOrDefault(p => p.CanStartNow);
                if (next == null) break;
                remaining.Remove(next);
                manager.SetProjectFinishedForSetup(next);

                var opened = new List<string>();
                ResearchFinishedLetter.OpensNow(next, opened, opened);
                if (opened.Count > 0 || ResearchFinishedLetter.EraFinishedBy(next) != null) continue;
                dispatched++;

                DiscoveryNote note = ResearchFinishedLetter.NoteFor(next);
                kinds[note.Kind] = kinds.TryGetValue(note.Kind, out int n) ? n + 1 : 1;
                switch (note.Kind)
                {
                    case DiscoveryKind.Step:
                        var named = note.Things.Concat(note.Works).ToList();
                        Assert.NotEmpty(named);
                        foreach (string label in named)
                        {
                            // Something of the project's own, still waiting on other learning.
                            Assert.Contains(next.UnlockedDefs, u => u is Def d && (d.label == label || d.defName == label));
                        }
                        break;
                    case DiscoveryKind.Age:
                        EraDef era = next.era!;
                        Assert.False(era.IsComplete);
                        Assert.True(era.SpineProjects.Count == 0 || era.SpineProjects.Contains(next));
                        Assert.Empty(next.UnlockedDefs);
                        break;
                    case DiscoveryKind.Nothing:
                        Assert.Empty(next.UnlockedDefs);
                        Assert.True(next.era == null || !next.era.SpineProjects.Contains(next) || next.era.IsComplete);
                        Assert.Empty(global::SimWorld.Research.ResearchEffects.Of(next));
                        break;
                    case DiscoveryKind.Effect:
                        // Opens nothing, and says what it changes, read off the project's own advances.
                        Assert.Empty(next.UnlockedDefs);
                        Assert.NotEmpty(global::SimWorld.Research.ResearchEffects.Of(next));
                        Assert.False(string.IsNullOrEmpty(note.Detail));
                        break;
                    default:
                        Assert.Fail(next.defName + " has no note");
                        break;
                }
            }
            Assert.Empty(remaining);
            Assert.True(dispatched > 0);
            output.WriteLine("dispatched " + dispatched + ": " + string.Join(", ", kinds.Select(k => k.Key + " " + k.Value)));
            // The old wording was true of every one of these only in its first half; most carry no unlock at all.
            Assert.True(kinds.GetValueOrDefault(DiscoveryKind.Age) + kinds.GetValueOrDefault(DiscoveryKind.Nothing)
                + kinds.GetValueOrDefault(DiscoveryKind.Effect) > kinds.GetValueOrDefault(DiscoveryKind.Step));
        }

        [Fact]
        public void A_quiet_project_finished_by_work_reaches_the_dispatch_with_its_note()
        {
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .First(p => p.CanStartNow && p.UnlockedDefs.Count == 0
                    && p.era != null && p.era.SpineProjects.Contains(p) && p.era.SpineProjects.Any(s => s != p && !s.IsFinished));

            manager.CurrentProj = project;
            manager.ResearchPerformed(project.baseCost * project.CostFactor(manager.ResearcherTechLevel) * 1000f, null);

            SeasonDispatch dispatch = Find.Storyteller.seasonDispatch;
            int at = dispatch.Discoveries.ToList().IndexOf(project.LabelCap);
            Assert.True(at >= 0);
            Assert.Equal(DiscoveryKind.Age, dispatch.DiscoveryNotes[at].Kind);
            string text = SeasonDispatch.DiscoveriesText(dispatch.Discoveries, dispatch.DiscoveryNotes);
            Assert.Contains("counted toward the learning of the " + global::SimWorld.Director.YearReckoning.AgeName(project.era!.LabelCap), text);
            Assert.DoesNotContain("yet", text);
        }

        [Fact]
        public void The_notes_survive_a_save_and_an_old_save_loads_with_none()
        {
            var dispatch = new SeasonDispatch();
            dispatch.SeasonTick(null);
            dispatch.NoteDiscovery("Pottery", DiscoveryNote.StepToward(new[] { "kiln" }, new[] { "fire a pot" }));
            dispatch.NoteDiscovery("Hunting", DiscoveryNote.CountsToward("Sticks and stones age"));
            dispatch.NoteDiscovery("Music", DiscoveryNote.OpensNothing);
            dispatch.NoteDiscovery("Cordage");

            string xml = Scribe.SaveToString(dispatch, "dispatch");
            SeasonDispatch loaded = Scribe.Load<SeasonDispatch>(xml, "dispatch");

            Assert.Equal(dispatch.Discoveries, loaded.Discoveries);
            Assert.Equal(
                SeasonDispatch.DiscoveriesText(dispatch.Discoveries, dispatch.DiscoveryNotes),
                SeasonDispatch.DiscoveriesText(loaded.Discoveries, loaded.DiscoveryNotes));
            Assert.Equal(new[] { "kiln" }, loaded.DiscoveryNotes[0].Things);
            Assert.Equal(new[] { "fire a pot" }, loaded.DiscoveryNotes[0].Works);
            Assert.Equal(DiscoveryKind.Unknown, loaded.DiscoveryNotes[3].Kind);

            string old = System.Text.RegularExpressions.Regex.Replace(xml,
                "<discoveryKinds>.*?</discoveryKinds>|<discoveryDetails>.*?</discoveryDetails>", "",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.DoesNotContain("discoveryKinds", old);
            SeasonDispatch fromOld = Scribe.Load<SeasonDispatch>(old, "dispatch");
            Assert.Equal(4, fromOld.DiscoveryNotes.Count);
            Assert.All(fromOld.DiscoveryNotes, n => Assert.Equal(DiscoveryKind.Unknown, n.Kind));
            Assert.Equal("The scholars worked out Pottery, Hunting, Music and Cordage.",
                SeasonDispatch.DiscoveriesText(fromOld.Discoveries, fromOld.DiscoveryNotes));
        }
    }
}
