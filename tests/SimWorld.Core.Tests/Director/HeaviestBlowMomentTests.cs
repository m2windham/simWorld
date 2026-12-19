using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The chronicle remembers its heaviest blow. A long arc run (seed 99, 120 days, threats on) had its second
    /// earthquake take a third of every wall and bed: every household was out of a complete house until the
    /// walls went back up, and the chronicle kept nothing of it, because the first earthquake was already the
    /// "first of its kind" and nobody died.
    /// </summary>
    public class HeaviestBlowMomentTests : ContentTestBase
    {
        public HeaviestBlowMomentTests(CoreContentFixture content) : base(content)
        {
        }

        /// <summary>Brings down as many structures as the incident has points, crediting them to the ledger the
        /// way <see cref="IncidentWorker_Earthquake"/> does.</summary>
        private sealed class IncidentWorker_TestShake : IncidentWorker
        {
            protected override bool TryExecuteWorker(IncidentParms parms)
            {
                Find.Storyteller.resourceImpact.RecordStructuresDestroyed("TestShake", (int)parms.points);
                return true;
            }
        }

        private static List<ChronicleEntry> Blows(IEnumerable<ChronicleEntry> entries) =>
            entries.Where(e => MomentCurator.CategoryForFreeform(e.incidentDefName) == MomentCurator.HeaviestBlowCategory).ToList();

        private static ChronicleEntry Fired(int day) =>
            new ChronicleEntry(day * GenDate.TicksPerDay, "Earthquake", "Ashford", 0f);

        [Fact]
        public void A_blow_on_the_whole_civilization_does_not_name_it_after_the_line()
        {
            var curator = new MomentCurator();
            var quake = new ChronicleEntry(3 * GenDate.TicksPerDay, "Earthquake", Storyteller.CivilizationTargetLabel, 0f);
            ChronicleEntry? line = curator.ConsiderStructureToll(quake, 0, "earthquake");
            Assert.Null(line); // nothing brought down
            line = curator.ConsiderStructureToll(quake, 12, "earthquake");
            Assert.NotNull(line);
            Assert.Equal("", line!.targetLabel);
        }

        [Fact]
        public void Only_a_new_heaviest_blow_is_written_and_a_tie_is_not()
        {
            var curator = new MomentCurator();
            int[] blows = { 40, 30, 40, 130, 90, 130, 0 };
            var written = new List<int>();
            for (int i = 0; i < blows.Length; i++)
            {
                if (curator.ConsiderStructureToll(Fired(i), blows[i], "earthquake") != null) written.Add(i);
            }

            Assert.Equal(new[] { 0, 3 }, written);
            Assert.Equal(130, curator.HeaviestBlowStructures);
            ChronicleEntry heaviest = Blows(curator.Moments).Last();
            Assert.Contains("130", heaviest.incidentDefName);
            Assert.Contains("earthquake", heaviest.incidentDefName);
            Assert.True(heaviest.isMoment);
            Assert.Equal("Ashford", heaviest.targetLabel);
        }

        [Fact]
        public void A_blow_already_remembered_as_a_first_moves_the_record_without_a_second_line()
        {
            var curator = new MomentCurator();
            ChronicleEntry first = Fired(2);
            curator.Consider(first, "Earthquake");
            Assert.True(first.isMoment);

            Assert.Null(curator.ConsiderStructureToll(first, 50, "earthquake"));
            Assert.Equal(50, curator.HeaviestBlowStructures);
            Assert.Empty(Blows(curator.Moments));

            // A lighter second quake is neither a first nor a record.
            ChronicleEntry second = Fired(30);
            curator.Consider(second, "Earthquake");
            Assert.Null(curator.ConsiderStructureToll(second, 20, "earthquake"));
            Assert.Empty(Blows(curator.Moments));
        }

        [Fact]
        public void The_storyteller_writes_the_heaviest_blow_of_a_repeat_incident_into_the_chronicle()
        {
            var storyteller = new global::SimWorld.Director.Storyteller();
            Find.Storyteller = storyteller;
            var def = new IncidentDef
            {
                defName = "Test_" + Guid.NewGuid().ToString("N"),
                label = "test quake",
                category = IncidentCategoryDefOf.Misc,
                workerClass = typeof(IncidentWorker_TestShake),
            };

            FiringIncident Shake(float structures) =>
                new FiringIncident(def, null, new IncidentParms { target = new CivilizationTarget(), points = structures });

            Assert.True(storyteller.TryFire(Shake(10)));   // first of its kind: a moment already, no blow line
            Assert.True(storyteller.TryFire(Shake(5)));    // lighter: nothing
            Assert.True(storyteller.TryFire(Shake(25)));   // heavier: the record line
            Assert.True(storyteller.TryFire(Shake(0)));    // brought nothing down: nothing

            ChronicleEntry blow = Assert.Single(Blows(storyteller.Chronicle));
            Assert.Contains("25", blow.incidentDefName);
            Assert.Contains("test quake", blow.incidentDefName);
            Assert.Contains(blow, storyteller.Moments);
            Assert.Equal(25, storyteller.moments.HeaviestBlowStructures);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_heaviest_blow()
        {
            var curator = new MomentCurator();
            curator.ConsiderStructureToll(Fired(1), 60, "earthquake");

            string xml = Scribe.SaveToString(curator, "moments");
            MomentCurator loaded = Scribe.Load<MomentCurator>(xml, "moments", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(60, loaded.HeaviestBlowStructures);
            Assert.Single(Blows(loaded.Moments));
            // The loaded record holds: an equal blow is a tie, not a new line.
            Assert.Null(loaded.ConsiderStructureToll(Fired(40), 60, "earthquake"));
            Assert.Single(Blows(loaded.Moments));
        }
    }
}
