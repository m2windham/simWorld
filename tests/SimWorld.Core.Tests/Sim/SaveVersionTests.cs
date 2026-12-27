using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Wiring;
using Xunit;
using Xunit.Abstractions;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// Every save carries its format version (<see cref="SaveVersion"/>); a save with none loads as before, and a
    /// save from a newer build is refused with a sentence the host can show.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SaveVersionTests : ContentTestBase
    {
        /// <summary>
        /// A real game saved by the build of 27 December 2026 (a solo band of 20, two days in, the settlement not
        /// yet opened), with its version header taken out: the shape of every save players made before saves
        /// carried a version. It is the first save kept in the repository on purpose, so that a change which stops
        /// an older save loading fails here rather than in a player's hands. If a change makes it load with
        /// problems on purpose, say why in the change and keep the file; replacing it with a fresh save would
        /// remove the only thing this test is for.
        /// </summary>
        private const string UnversionedFixture = "unversioned-save-2026-12-27.xml.gz";

        private readonly ITestOutputHelper output;

        public SaveVersionTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private sealed class Box : IExposable
        {
            public int value;

            public void ExposeData() => Scribe_Values.Look(ref value, "value");
        }

        [Fact]
        public void Every_save_leads_with_the_current_version()
        {
            string xml = Scribe.SaveToString(new Box { value = 3 }, "box");
            XElement root = XDocument.Parse(xml).Root!;

            XElement first = root.Elements().First();
            Assert.Equal(SaveVersion.MetaNode, first.Name.LocalName);
            Assert.Equal(SaveVersion.Current, SaveVersion.ReadFrom(xml));
            Assert.Equal(SaveVersion.Current, SaveVersion.ReadFrom(XDocument.Parse(xml)));
        }

        [Fact]
        public void A_save_written_to_a_file_carries_the_version_too()
        {
            string file = Path.Combine(Path.GetTempPath(), "simworld-version-" + System.Guid.NewGuid().ToString("N") + ".sav");
            try
            {
                Scribe.SaveToFile(new Box { value = 9 }, "box", file);
                Assert.Equal(SaveVersion.Current, SaveVersion.ReadFrom(File.ReadAllText(file)));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void A_save_with_no_version_loads_as_it_always_did()
        {
            const string Old = "<savegame><box><value>5</value></box></savegame>";
            Assert.Equal(SaveVersion.Unversioned, SaveVersion.ReadFrom(Old));

            Box loaded = Scribe.Load<Box>(Old, "box", out IReadOnlyList<string> errors);

            Assert.Equal(5, loaded.value);
            Assert.Empty(errors);
        }

        [Fact]
        public void The_loader_says_which_version_it_is_reading()
        {
            Scribe.loader.InitLoading("<savegame><box><value>5</value></box></savegame>");
            Assert.Equal(SaveVersion.Unversioned, Scribe.loader.LoadedSaveVersion);
            Scribe.ForceStop();

            Scribe.loader.InitLoading(Scribe.SaveToString(new Box(), "box"));
            Assert.Equal(SaveVersion.Current, Scribe.loader.LoadedSaveVersion);
            Scribe.ForceStop();
        }

        [Fact]
        public void A_save_from_a_newer_version_is_refused_in_plain_words()
        {
            string newer = "<savegame><meta><saveVersion>" + (SaveVersion.Current + 1) + "</saveVersion></meta><box><value>5</value></box></savegame>";

            ScribeException refused = Assert.Throws<ScribeException>(() => Scribe.Load<Box>(newer, "box"));

            Assert.Equal(SaveVersion.NewerSaveMessage, refused.Message);
            Assert.Contains("newer version of the game", refused.Message);
            Assert.True(SaveVersion.IsNewer(SaveVersion.ReadFrom(newer)));
            // Refused before anything was built: no session is left open behind it.
            Assert.Equal(LoadSaveMode.Inactive, Scribe.mode);
        }

        [Fact]
        public void A_version_that_is_not_a_number_is_refused_rather_than_guessed_at()
        {
            string odd = "<savegame><meta><saveVersion>two</saveVersion></meta><box><value>5</value></box></savegame>";

            Assert.Throws<ScribeException>(() => Scribe.Load<Box>(odd, "box"));
        }

        [Fact]
        public void A_game_saved_before_saves_had_a_version_still_loads_and_plays()
        {
            string xml = ReadFixture();
            Assert.Equal(SaveVersion.Unversioned, SaveVersion.ReadFrom(xml));

            Game game = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            foreach (string e in errors) output.WriteLine("load error: " + e);

            Assert.Empty(errors);
            Assert.NotNull(game.World);
            Assert.NotEmpty(game.World!.worldObjects.OfType<SimWorld.World.Settlement>().First().Citizens);

            // And it keeps running: a game day on from the load, and saved again in today's format.
            int before = game.TickManager.TicksGame;
            for (int i = 0; i < GenDate.TicksPerDay; i++) game.TickManager.DoSingleTick();
            Assert.Equal(before + GenDate.TicksPerDay, game.TickManager.TicksGame);
            Assert.Empty(game.TickManager.Faults.Faults);
            Assert.Equal(SaveVersion.Current, SaveVersion.ReadFrom(Scribe.SaveToString(game, "game")));
        }

        private static string ReadFixture()
        {
            string path = Path.Combine(CoreUnderAudit.RepositoryRoot, "tests", "SimWorld.Core.Tests", "Sim", "Fixtures", UnversionedFixture);
            using FileStream file = File.OpenRead(path);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            return reader.ReadToEnd();
        }
    }
}
