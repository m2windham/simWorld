using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A maddened pack is told how it ended (<see cref="PackAccounts"/>; round 4 blind review: "'maddened beasts'
    /// letters never report an outcome"). A village told a rabid dog or a bolting herd afterwards as one story: how many
    /// beasts, how many put down, who was hurt, and that it was over.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PackAccountTests : ContentTestBase
    {
        public PackAccountTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private const string PackDef = "ManhunterPack";

        private sealed class Pose
        {
            public CoreMap Map = null!;
            public Settlement Town = null!;
            public List<Pawn> Pack = null!;
        }

        private static Pose Mauled(int citizens = 4, int beasts = 3)
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Windcombe", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = NewHuman("Windcombe" + i);
                town.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(10 + i, 0, 10), map);
            }
            var pack = new List<Pawn>();
            int until = Find.TickManager.TicksGame + GenDate.TicksPerDay;
            for (int i = 0; i < beasts; i++)
            {
                var b = new Pawn(Husky, "Husky" + i) { spawnedByIncident = PackDef };
                GenSpawn.Spawn(b, new IntVec3(10 + i, 0, 20), map);
                b.mindState.manhunterUntilTick = until;
                pack.Add(b);
            }
            return new Pose { Map = map, Town = town, Pack = pack };
        }

        private static PackAccounts Packs => Find.Storyteller.raidAftermath.Packs;

        private static void Open(Pose pose) =>
            Packs.OpenFor(pose.Town, PackDef, "huskies", pose.Pack, Find.TickManager.TicksGame);

        private static void Strike(Pawn victim, Pawn by, float amount)
        {
            DamageDef bullet = DefDatabase<DamageDef>.GetNamed("Bullet");
            BodyPartRecord torso = victim.RaceProps.body!.GetPartByLabel("torso")!;
            bullet.Worker.Apply(new DamageInfo(bullet, amount, 0f, by, torso), victim);
        }

        private static void Tick(int at)
        {
            Find.TickManager.DebugSetTicksGame(at);
            Packs.PacksTick(at);
        }

        private static List<Letter> AccountLetters() =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("Beasts gone", StringComparison.Ordinal)).ToList();

        [Fact]
        public void A_pack_is_told_once_when_no_beast_is_left_mad_with_how_many_were_killed()
        {
            Pose pose = Mauled();
            Open(pose);
            pose.Pack[0].health.Kill(null, null);
            pose.Pack[1].health.Kill(null, null);

            // The third is still mad: nothing is told yet.
            Tick(GenDate.TicksPerHour * 6);
            Tick(GenDate.TicksPerHour * 12);
            Assert.Empty(AccountLetters());

            // The madness passes, and the quiet after it.
            Tick(GenDate.TicksPerDay + 1);
            Assert.Empty(AccountLetters());
            Tick(GenDate.TicksPerDay + 1 + PackAccounts.QuietTicks);

            Letter letter = Assert.Single(AccountLetters());
            Assert.Equal("Beasts gone: Windcombe", letter.label);
            Assert.StartsWith("The 3 maddened huskies at Windcombe: 2 were killed and 1 calmed and wandered off, 24 hours after they turned.",
                letter.text, StringComparison.Ordinal);
            Assert.Contains("We lost nobody.", letter.text, StringComparison.Ordinal);
            Assert.Empty(Packs.Open);
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Beasts gone: 3 huskies at Windcombe, 2 killed", StringComparison.Ordinal));

            // Told once.
            Tick(GenDate.TicksPerDay * 2);
            Assert.Single(AccountLetters());
        }

        [Fact]
        public void A_citizen_the_pack_killed_is_named_and_one_it_hurt_is_counted()
        {
            Pose pose = Mauled(citizens: 4, beasts: 2);
            Open(pose);
            Pawn dead = pose.Town.Citizens[0];
            Pawn hurt = pose.Town.Citizens[1];

            Strike(dead, pose.Pack[0], 200f);
            Strike(hurt, pose.Pack[1], 6f);
            Assert.True(dead.Dead);
            Assert.False(hurt.Dead);
            foreach (Pawn b in pose.Pack) b.health.Kill(null, null);

            Tick(GenDate.TicksPerHour * 2);
            Tick(GenDate.TicksPerHour * 2 + PackAccounts.QuietTicks);

            Letter letter = Assert.Single(AccountLetters());
            Assert.Contains("both were killed", letter.text, StringComparison.Ordinal);
            Assert.Contains("We lost " + dead.Label + "; one is hurt.", letter.text, StringComparison.Ordinal);
            Assert.Equal(LetterDefOf.NegativeEvent, letter.def);
        }

        [Fact]
        public void A_pack_that_kills_nobody_and_is_all_put_down_is_good_news()
        {
            Pose pose = Mauled(beasts: 4);
            Open(pose);
            foreach (Pawn b in pose.Pack) b.health.Kill(null, null);
            Tick(GenDate.TicksPerHour * 3);
            Tick(GenDate.TicksPerHour * 3 + PackAccounts.QuietTicks);

            Letter letter = Assert.Single(AccountLetters());
            Assert.Contains("all 4 were killed, 3 hours after they turned. We lost nobody.", letter.text, StringComparison.Ordinal);
            Assert.Equal(LetterDefOf.PositiveEvent, letter.def);
        }

        [Fact]
        public void A_pack_nobody_killed_is_told_as_passing()
        {
            Pose pose = Mauled(beasts: 2);
            Open(pose);
            Tick(GenDate.TicksPerDay + 1);
            Tick(GenDate.TicksPerDay + 1 + PackAccounts.QuietTicks);

            Letter letter = Assert.Single(AccountLetters());
            Assert.Contains("none was killed; the madness passed and they wandered off", letter.text, StringComparison.Ordinal);
        }

        [Fact]
        public void The_incident_opens_an_account_on_a_watched_town_and_tells_an_unwatched_one_how_it_ended()
        {
            IncidentDef manhunter = DefDatabase<IncidentDef>.GetNamed(PackDef);

            Pose pose = Mauled(beasts: 0);
            Find.God.Attention.Focus(pose.Town);
            var civ = new CivilizationTarget { Map = pose.Map };
            Assert.True(manhunter.Worker.TryExecute(new IncidentParms { target = civ, points = 400f }));
            PackAccount opened = Assert.Single(Packs.Open);
            Assert.True(opened.came > 0);
            Assert.Equal(opened.came, opened.pack.Count);

            var far = new Settlement(WorldObjectDefOf.Settlement, 9, null, "Farhold", 0);
            for (int i = 0; i < 6; i++) far.AddCitizen(NewHuman("Farhold" + i));
            Find.God.Attention.ClearFocus();
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { far });
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + GenDate.TicksPerDay * 90);
            Assert.True(manhunter.Worker.TryExecute(new IncidentParms { target = target, points = 400f }));

            Letter late = Find.LetterStack.LettersListForReading.Last(l => l.label == "Maddened beasts: Farhold");
            Assert.Matches("(None of the beasts was killed|beasts were killed|of the beasts was killed|of the beasts were killed|The beast was killed), and we lost (nobody|one person|[0-9]+ people)\\.",
                late.text);
            Assert.Single(Packs.Open);
        }

        [Fact]
        public void An_open_account_survives_a_save_with_its_pack_and_its_dead()
        {
            Pose pose = Mauled();
            Open(pose);
            pose.Pack[0].health.Kill(null, null);
            Tick(GenDate.TicksPerHour);
            Packs.Open[0].deadNames.Add("Grimshaw");
            Packs.Open[0].deadCount = 1;

            string xml = Scribe.SaveToString(new SaveRoot { map = pose.Map, packs = Packs }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            PackAccount back = Assert.Single(loaded.packs!.Open);
            Assert.Equal("Windcombe", back.settlementName);
            Assert.Equal(PackDef, back.source);
            Assert.Equal("huskies", back.beasts);
            Assert.Equal(3, back.came);
            Assert.Equal(1, back.killed);
            Assert.Equal(2, back.pack.Count);
            Assert.All(back.pack, b => Assert.NotNull(b));
            Assert.Equal(pose.Town.Citizens.Count, back.watched.Count);
            Assert.Equal(1, back.deadCount);
            Assert.Equal(new[] { "Grimshaw" }, back.deadNames);
            Assert.Equal(-1, back.overTick);
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public PackAccounts? packs;

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                Scribe_Deep.Look(ref packs, "packs");
            }
        }
    }
}
