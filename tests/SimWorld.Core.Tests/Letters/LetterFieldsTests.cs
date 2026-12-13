using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// Text cleanup round 2: a letter says as data what its sentences used to carry, so a host can show a mark or a
    /// hover in their place. <see cref="Letter.reportedLate"/> for "Word reaches you late", the subject's def, a
    /// one-line <see cref="Letter.headline"/> and the closing <see cref="Letter.cause"/>, with
    /// <see cref="LetterView.Body"/> the text without either. <see cref="LetterView.Text"/> is unchanged.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LetterFieldsTests : ContentTestBase
    {
        public LetterFieldsTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private static Faction Raiders() =>
            new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");

        private static IncidentWorker_RaidEnemy NewRaid() =>
            (IncidentWorker_RaidEnemy)new IncidentDef
            {
                defName = "TestRaid",
                category = IncidentCategoryDefOf.ThreatBig,
                workerClass = typeof(IncidentWorker_RaidEnemy),
            }.Worker;

        private static Settlement Town(string name = "Ashford")
        {
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, name, 0);
            for (int i = 0; i < 8; i++) town.AddCitizen(NewHuman(name + i));
            return town;
        }

        private static LetterView ViewOf(Letter letter) =>
            Assert.Single(LetterView.On(Find.LetterStack), v => v.LetterID == letter.letterID);

        [Fact]
        public void A_late_letter_reads_without_its_opener_and_keeps_it_in_the_text()
        {
            Letter letter = Find.LetterStack.ReceiveLetter("Disease: Ana", Letter.LatePrefix + "ana has come down with flu.", LetterDefOf.NegativeEvent);
            letter.reportedLate = true;
            LetterView view = ViewOf(letter);
            Assert.True(view.ReportedLate);
            Assert.Equal("Ana has come down with flu.", view.Body);
            Assert.StartsWith(Letter.LatePrefix, view.Text, StringComparison.Ordinal);
        }

        [Fact]
        public void A_letter_on_time_reads_as_its_text()
        {
            Letter letter = Find.LetterStack.ReceiveLetter("Caravan: Red Tribe", "Traders came.", LetterDefOf.NeutralEvent);
            LetterView view = ViewOf(letter);
            Assert.False(view.ReportedLate);
            Assert.Null(view.Headline);
            Assert.Null(view.Cause);
            Assert.Null(view.SubjectDefName);
            Assert.Equal(view.Text, view.Body);
        }

        [Fact]
        public void An_unwatched_raid_gives_its_headline_its_cause_and_who_came_as_data()
        {
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { Town() });
            IncidentWorker_RaidEnemy worker = NewRaid();
            Assert.True(worker.TryExecute(new IncidentParms { target = target, points = 500f, faction = Raiders() }));

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label == "Raid: Ashford");
            LetterView view = ViewOf(letter);
            int raiders = worker.LastRaidPawns!.Count;
            Assert.True(view.ReportedLate);
            Assert.Equal("RoughOutlanders", view.SubjectDefName);
            Assert.Equal(raiders == 1 ? "A lone raider from Rough" : raiders + " raiders from Rough", view.Headline);
            Assert.DoesNotContain("attention was elsewhere", view.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(Letter.LatePrefix, view.Body, StringComparison.Ordinal);
            Assert.Contains("Dead:", view.Body, StringComparison.Ordinal);
            if (view.Cause != null)
            {
                Assert.EndsWith("\n\n" + view.Cause, view.Text, StringComparison.Ordinal);
                Assert.DoesNotContain(view.Cause, view.Body, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void A_watched_raid_is_not_late()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Assert.True(NewRaid().TryExecute(new IncidentParms { target = new CivilizationTarget { Map = map }, points = 500f, faction = Raiders() }));
            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == LetterDefOf.ThreatBig);
            LetterView view = ViewOf(letter);
            Assert.False(view.ReportedLate);
            Assert.NotNull(view.Headline);
            Assert.Equal("RoughOutlanders", view.SubjectDefName);
        }

        [Fact]
        public void An_unwatched_pack_is_late_and_names_its_animal()
        {
            Settlement town = Town("Packhome");
            var civ = new CivilizationTarget();
            civ.SetSettlements(new[] { town });
            Assert.True(DefDatabase<IncidentDef>.GetNamed("ManhunterPack").Worker.TryExecute(new IncidentParms { target = civ, points = 400f }));

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Maddened beasts", StringComparison.Ordinal));
            LetterView view = ViewOf(letter);
            Assert.True(view.ReportedLate);
            Assert.NotNull(view.SubjectDefName);
            Assert.NotNull(DefDatabase<PawnKindDef>.GetNamedSilentFail(view.SubjectDefName!));
            Assert.StartsWith("A pack of", view.Body, StringComparison.Ordinal);
        }

        [Fact]
        public void The_new_fields_survive_a_save()
        {
            Letter letter = Find.LetterStack.ReceiveLetter("Raid: Ashford", Letter.LatePrefix + "they came.\n\nThey wanted grain.", LetterDefOf.ThreatBig);
            letter.reportedLate = true;
            letter.subjectDefName = "RoughOutlanders";
            letter.headline = "7 raiders from Rough";
            letter.cause = "They wanted grain.";

            string xml = Scribe.SaveToString(Find.LetterStack, "letters");
            LetterStack loaded = Scribe.Load<LetterStack>(xml, "letters", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Letter back = loaded.LettersListForReading.Single(l => l.letterID == letter.letterID);
            Assert.True(back.reportedLate);
            Assert.Equal("RoughOutlanders", back.subjectDefName);
            Assert.Equal("7 raiders from Rough", back.headline);
            Assert.Equal("They wanted grain.", back.cause);
            Assert.Equal("They came.", back.BodyText);
        }
    }
}
