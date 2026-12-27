using System;
using System.IO;

using SimWorld.Sim;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// A save to a file is written beside the file and swapped into place only once it is whole
    /// (<see cref="ScribeSaver.InitSavingToFile"/>), so a save that fails partway never destroys the save it was
    /// replacing.
    /// </summary>
    public class SafeSaveTests : IDisposable
    {
        private readonly string folder;

        public SafeSaveTests()
        {
            folder = Path.Combine(Path.GetTempPath(), "simworld-safesave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        public void Dispose()
        {
            Scribe.ForceStop();
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // A temp folder left behind is harmless.
            }
        }

        private sealed class Box : IExposable
        {
            public int value;
            public bool throwPartway;

            public void ExposeData()
            {
                Scribe_Values.Look(ref value, "value");
                if (Scribe.mode == LoadSaveMode.Saving && throwPartway)
                {
                    // Enough text first that the writer has flushed some of it out: the failure lands mid-file.
                    for (int i = 0; i < 2000; i++) Scribe.saver.WriteElement("filler" + i, new string('x', 40));
                    throw new IOException("There is not enough space on the disk.");
                }
            }
        }

        private string PathOf(string name) => Path.Combine(folder, name);

        [Fact]
        public void A_save_that_fails_partway_leaves_the_old_save_exactly_as_it_was()
        {
            string file = PathOf("town.sav");
            Scribe.SaveToFile(new Box { value = 7 }, "box", file);
            byte[] before = File.ReadAllBytes(file);

            Assert.Throws<IOException>(() => Scribe.SaveToFile(new Box { value = 8, throwPartway = true }, "box", file));

            Assert.Equal(before, File.ReadAllBytes(file));
            Assert.Equal(7, Scribe.Load<Box>(File.ReadAllText(file), "box").value);
            Assert.False(File.Exists(ScribeSaver.TempPathFor(file)), "the half-written copy is cleaned up");
            Assert.Equal(LoadSaveMode.Inactive, Scribe.mode);
        }

        [Fact]
        public void A_whole_save_replaces_the_old_one_and_leaves_nothing_beside_it()
        {
            string file = PathOf("town.sav");
            Scribe.SaveToFile(new Box { value = 1 }, "box", file);
            Scribe.SaveToFile(new Box { value = 2 }, "box", file);

            Assert.Equal(2, Scribe.Load<Box>(File.ReadAllText(file), "box").value);
            Assert.False(File.Exists(ScribeSaver.TempPathFor(file)));
            Assert.Single(Directory.GetFiles(folder));
        }

        [Fact]
        public void A_first_save_creates_the_file()
        {
            string file = PathOf("new.sav");
            Assert.False(File.Exists(file));

            Scribe.SaveToFile(new Box { value = 3 }, "box", file);

            Assert.Equal(3, Scribe.Load<Box>(File.ReadAllText(file), "box").value);
            Assert.False(File.Exists(ScribeSaver.TempPathFor(file)));
        }

        [Fact]
        public void A_stray_copy_left_by_an_earlier_crash_does_not_stop_the_next_save()
        {
            string file = PathOf("town.sav");
            Scribe.SaveToFile(new Box { value = 4 }, "box", file);
            File.WriteAllText(ScribeSaver.TempPathFor(file), "<savegame><box><val");

            Scribe.SaveToFile(new Box { value = 5 }, "box", file);

            Assert.Equal(5, Scribe.Load<Box>(File.ReadAllText(file), "box").value);
            Assert.False(File.Exists(ScribeSaver.TempPathFor(file)));
        }

        [Fact]
        public void The_copy_is_written_in_the_same_folder_as_the_save()
        {
            string file = PathOf("town.sav");
            Assert.Equal(Path.GetDirectoryName(file), Path.GetDirectoryName(ScribeSaver.TempPathFor(file)));
            Assert.NotEqual(file, ScribeSaver.TempPathFor(file));
        }
    }
}
