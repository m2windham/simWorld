using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.AI.Group;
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
    /// One account per raid, written when the band has gone (<see cref="RaidAccounts"/>, feedback C). A raid used to
    /// tell the town in pieces as it happened: raiders fleeing, raiders leaving, word of the defence spreading, a
    /// letter per head of livestock. A town's own account of a raid is written after: who came, how many of them fell,
    /// what broke them, who we lost and who is hurt, what they took. The pieces are chronicle lines now.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidAccountTests : ContentTestBase
    {
        public RaidAccountTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private const string RaidDef = "RaidEnemy";

        private sealed class Pose
        {
            public CoreMap Map = null!;
            public Faction Ours = null!;
            public Faction Theirs = null!;
            public Settlement Town = null!;
            public Lord Lord = null!;
            public List<Pawn> Squad = null!;
        }

        private static Pose Raided(int citizens = 4, int raiders = 3)
        {
            var map = new CoreMap(40, 40, SimWorld.Map.TerrainDefOf.Soil);
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);

            var town = new Settlement(WorldObjectDefOf.Settlement, 7, ours, "Ashford", 0);
            for (int i = 0; i < citizens; i++)
            {
                Pawn p = NewHuman("Ashford" + i);
                p.faction = ours;
                town.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(10 + i, 0, 10), map);
            }
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { town });

            var squad = new List<Pawn>();
            for (int i = 0; i < raiders; i++)
            {
                Pawn r = NewHuman("Raider" + i);
                r.faction = theirs;
                r.spawnedByIncident = RaidDef;
                GenSpawn.Spawn(r, new IntVec3(10 + i, 0, 30), map);
                squad.Add(r);
            }
            Lord lord = LordMaker.MakeNewLord(theirs, new LordJob_AssaultColony(theirs), map, squad);
            return new Pose { Map = map, Ours = ours, Theirs = theirs, Town = town, Lord = lord, Squad = squad };
        }

        private static RaidAccounts Accounts => Find.Storyteller.raidAftermath.Accounts;

        private static void Shoot(Pawn victim, Pawn by)
        {
            DamageDef bullet = DefDatabase<DamageDef>.GetNamed("Bullet");
            BodyPartRecord torso = victim.RaceProps.body!.GetPartByLabel("torso")!;
            bullet.Worker.Apply(new DamageInfo(bullet, 200f, 0f, by, torso), victim);
        }

        private static void Tick(int at)
        {
            Find.TickManager.DebugSetTicksGame(at);
            Find.Storyteller.raidAftermath.Accounts.AccountsTick(at, Find.Storyteller.deaths, Find.Storyteller.raidAftermath.Blood);
        }

        private static List<Letter> AccountLetters() =>
            Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("After the raid", StringComparison.Ordinal)).ToList();

        [Fact]
        public void A_raid_that_broke_is_told_once_when_the_band_is_gone_with_our_dead_by_name()
        {
            Pose pose = Raided();
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: true);
            Pawn victim = pose.Town.Citizens[0];

            Shoot(victim, pose.Squad[0]);
            Assert.True(victim.Dead);
            foreach (Pawn r in pose.Squad.Take(2)) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            Assert.IsType<LordToil_PanicFlee>(pose.Lord.CurLordToil);

            // The break is a chronicle line, not a letter of its own.
            Assert.Contains(Find.Storyteller.Chronicle, e => e.incidentDefName.StartsWith("Raiders fleeing", StringComparison.Ordinal));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.text.Contains("fleeing", StringComparison.Ordinal));

            pose.Squad[2].DeSpawn();
            pose.Map.lordManager.LordManagerTick();
            Assert.Empty(pose.Map.lordManager.lords);
            Assert.Empty(AccountLetters());   // not while the dying may still be going on

            int now = Find.TickManager.TicksGame;
            Tick(now + 1000);
            Assert.Empty(AccountLetters());
            Tick(now + RaidAccounts.QuietTicks + 1000);

            Letter account = Assert.Single(AccountLetters());
            Assert.Equal("After the raid: Ashford", account.label);
            Assert.Same(LetterDefOf.NegativeEvent, account.def);
            Assert.Contains("The Theirs raid on Ashford: 3 came, and we saw them coming.", account.text, StringComparison.Ordinal);
            Assert.Contains("2 of them fell and the rest broke and ran.", account.text, StringComparison.Ordinal);
            Assert.Contains("We lost " + victim.Label, account.text, StringComparison.Ordinal);
            // Its renown, if any, rides in the account rather than a letter of its own.
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Word of the defence spreads");
            Assert.Empty(Accounts.Open);
            Assert.Equal(1, Accounts.Written);

            // The blood is owed: one of ours, by name, and two of theirs.
            Assert.Equal(1, Find.Storyteller.raidAftermath.Blood.Owed(pose.Theirs));
            Assert.Equal(2, Find.Storyteller.raidAftermath.Blood.Of(pose.Theirs)!.theirDeadEver);
            Assert.Contains(victim.Label, Find.Storyteller.raidAftermath.Blood.Of(pose.Theirs)!.owedNames);
        }

        [Fact]
        public void A_raid_cut_down_to_the_last_man_without_loss_is_good_news()
        {
            Pose pose = Raided();
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);

            foreach (Pawn r in pose.Squad) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            Assert.Empty(pose.Map.lordManager.lords);
            Tick(Find.TickManager.TicksGame + RaidAccounts.QuietTicks + 1000);

            Letter account = Assert.Single(AccountLetters());
            Assert.Same(LetterDefOf.PositiveEvent, account.def);
            Assert.Contains("Every one of them fell.", account.text, StringComparison.Ordinal);
            Assert.Contains("We lost nobody.", account.text, StringComparison.Ordinal);
            Assert.DoesNotContain("saw them coming", account.text, StringComparison.Ordinal);
        }

        [Fact]
        public void A_citizen_who_dies_of_the_raid_after_its_account_is_written_is_still_owed_by_name()
        {
            Pose pose = Raided();
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);
            foreach (Pawn r in pose.Squad) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            int closedAt = Find.TickManager.TicksGame + RaidAccounts.QuietTicks + 1000;
            Tick(closedAt);
            Assert.Single(AccountLetters());
            Assert.Equal(0, Find.Storyteller.raidAftermath.Blood.Owed(pose.Theirs));

            Pawn late = pose.Town.Citizens[1];
            Shoot(late, pose.Squad[0]);
            Assert.True(late.Dead);
            Tick(closedAt + GenDate.TicksPerDay);

            Assert.Equal(1, Find.Storyteller.raidAftermath.Blood.Owed(pose.Theirs));
            Assert.Equal(new[] { late.Label }, Find.Storyteller.raidAftermath.Blood.Of(pose.Theirs)!.owedNames);
            Assert.Single(AccountLetters());   // no second account for it
        }

        /// <summary>
        /// Two raids on the town at once both watch every citizen (handsoff-99 day 555: a reprisal and a war party of
        /// the same people landed together). A death is told in one account and owed once, never in both: before, both
        /// letters said "We lost Iris and Ottilie" and the blood ledger owed four lives for two.
        /// </summary>
        [Fact]
        public void Two_raids_at_once_tell_and_owe_each_of_our_dead_once()
        {
            Pose pose = Raided(citizens: 4, raiders: 2);
            var second = new List<Pawn>();
            for (int i = 0; i < 2; i++)
            {
                Pawn r = NewHuman("Second" + i);
                r.faction = pose.Theirs;
                r.spawnedByIncident = RaidDef;
                GenSpawn.Spawn(r, new IntVec3(20 + i, 0, 30), pose.Map);
                second.Add(r);
            }
            Lord secondLord = LordMaker.MakeNewLord(pose.Theirs, new LordJob_AssaultColony(pose.Theirs), pose.Map, second);
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: true);
            Accounts.OpenFor(pose.Theirs, secondLord, pose.Town, second.Count, forewarned: false);

            Pawn victim = pose.Town.Citizens[0];
            Shoot(victim, second[0]);
            Assert.True(victim.Dead);
            foreach (Pawn r in pose.Squad.Concat(second)) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            Assert.Empty(pose.Map.lordManager.lords);
            int now = Find.TickManager.TicksGame;
            Tick(now + 1000);
            Tick(now + 1000 + RaidAccounts.QuietTicks + 1000);

            List<Letter> accounts = AccountLetters();
            Assert.Equal(2, accounts.Count);
            Assert.Single(accounts, l => l.text.Contains("We lost " + victim.Label, StringComparison.Ordinal));
            Assert.Single(accounts, l => l.text.Contains("We lost nobody", StringComparison.Ordinal));
            Assert.Equal(1, Find.Storyteller.raidAftermath.Blood.Owed(pose.Theirs));
            Assert.Equal(1, Find.Storyteller.raidAftermath.Blood.Of(pose.Theirs)!.ourDeadEver);
        }

        private static void Graze(Pawn victim, Pawn by)
        {
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            BodyPartRecord leg = victim.RaceProps.body!.GetPartByLabel("left leg")!;
            cut.Worker.Apply(new DamageInfo(cut, 6f, 0f, by, leg), victim);
        }

        private Lord SecondBand(Pose pose, List<Pawn> second)
        {
            for (int i = 0; i < 2; i++)
            {
                Pawn r = NewHuman("Second" + i);
                r.faction = pose.Theirs;
                r.spawnedByIncident = RaidDef;
                GenSpawn.Spawn(r, new IntVec3(20 + i, 0, 30), pose.Map);
                second.Add(r);
            }
            return LordMaker.MakeNewLord(pose.Theirs, new LordJob_AssaultColony(pose.Theirs), pose.Map, second);
        }

        /// <summary>
        /// Backlog 97: two raids on the town over the same hours both watch every citizen, so both letters counted the
        /// same hurt people ("one is wounded" twice for one wounded man). The first account written tells the wounded;
        /// the second does not count them again.
        /// </summary>
        [Fact]
        public void Two_raids_at_once_count_each_of_our_wounded_once()
        {
            Pose pose = Raided(citizens: 4, raiders: 2);
            var second = new List<Pawn>();
            Lord secondLord = SecondBand(pose, second);
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);
            Accounts.OpenFor(pose.Theirs, secondLord, pose.Town, second.Count, forewarned: false);

            Pawn hurt = pose.Town.Citizens[1];
            Graze(hurt, second[0]);
            Assert.False(hurt.Dead);
            Assert.True(RaidAccounts.CarriesRaidWound(hurt));
            foreach (Pawn r in pose.Squad.Concat(second)) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            int now = Find.TickManager.TicksGame;
            Tick(now + RaidAccounts.QuietTicks + 1000);

            List<Letter> accounts = AccountLetters();
            Assert.Equal(2, accounts.Count);
            Assert.Single(accounts, l => l.text.Contains("one is wounded", StringComparison.Ordinal));
            Assert.Single(accounts, l => !l.text.Contains("wounded", StringComparison.Ordinal));
        }

        /// <summary>A citizen told wounded by the first raid's account who takes a fresh wound from the second band is
        /// counted again in the second account: a new wound is new news.</summary>
        [Fact]
        public void A_fresh_wound_from_the_second_band_is_counted_in_its_own_account()
        {
            Pose pose = Raided(citizens: 4, raiders: 2);
            var second = new List<Pawn>();
            Lord secondLord = SecondBand(pose, second);
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);
            Accounts.OpenFor(pose.Theirs, secondLord, pose.Town, second.Count, forewarned: false);

            Pawn hurt = pose.Town.Citizens[1];
            Graze(hurt, pose.Squad[0]);
            foreach (Pawn r in pose.Squad) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            int now = Find.TickManager.TicksGame;
            Tick(now + RaidAccounts.QuietTicks + 1000);
            Letter first = Assert.Single(AccountLetters());
            Assert.Contains("one is wounded", first.text, StringComparison.Ordinal);

            // The second band wounds a new citizen and strikes the one already told again: both are its news.
            Pawn other = pose.Town.Citizens[2];
            Graze(other, second[0]);
            Graze(hurt, second[1]);
            foreach (Pawn r in second) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            now = Find.TickManager.TicksGame;
            Tick(now + RaidAccounts.QuietTicks + 2000);

            List<Letter> accounts = AccountLetters();
            Assert.Equal(2, accounts.Count);
            Assert.Contains("2 are wounded", accounts[1].text, StringComparison.Ordinal);
        }

        /// <summary>The wounded already told survive a save, so a raid still open when the game is loaded does not
        /// count them again.</summary>
        [Fact]
        public void The_wounded_already_told_survive_a_save()
        {
            Pose pose = Raided(citizens: 4, raiders: 2);
            var second = new List<Pawn>();
            Lord secondLord = SecondBand(pose, second);
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);
            Accounts.OpenFor(pose.Theirs, secondLord, pose.Town, second.Count, forewarned: false);
            Graze(pose.Town.Citizens[1], pose.Squad[0]);
            foreach (Pawn r in pose.Squad) r.health.ForceDowned = true;
            pose.Map.lordManager.LordManagerTick();
            Tick(Find.TickManager.TicksGame + RaidAccounts.QuietTicks + 1000);
            Assert.Equal(1, Accounts.WoundsToldCount);

            string xml = Scribe.SaveToString(new SaveRoot
            {
                map = pose.Map,
                factions = new List<Faction> { pose.Ours, pose.Theirs },
                accounts = Accounts,
            }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(1, loaded.accounts!.WoundsToldCount);
            Assert.Single(loaded.accounts.Open);
        }

        [Fact]
        public void A_band_that_never_leaves_is_still_accounted_for()
        {
            Pose pose = Raided();
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: false);
            int opened = Find.TickManager.TicksGame;

            Tick(opened + RaidAccounts.MaxOpenTicks - 1000);
            Assert.Empty(AccountLetters());
            Tick(opened + RaidAccounts.MaxOpenTicks);

            Letter account = Assert.Single(AccountLetters());
            Assert.Contains("still about", account.text, StringComparison.Ordinal);
        }

        [Fact]
        public void The_account_names_three_of_our_dead_and_counts_the_rest()
        {
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            var a = new RaidAccount
            {
                faction = faction,
                settlementName = "Ashford",
                came = 20,
                deadNames = { "Grimshaw", "Tamsin", "Orrin", "Bede", "Wenna" },
                deadCount = 7,
                bandGone = true,
                ending = RaidEnding.GaveUp,
                raidersFell = 4,
                livestock = 3,
                openTick = 0,
                bandGoneTick = 10 * GenDate.TicksPerHour,
            };

            string text = RaidAccounts.Compose(a, wounded: 2, blood: null, avenged: null);

            Assert.Contains("We lost Grimshaw, Tamsin, Orrin and 4 others; 2 are wounded.", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Bede", text, StringComparison.Ordinal);
            Assert.Contains("held the field for 10 hours, lost 4, and gave up and went home.", text, StringComparison.Ordinal);
            Assert.Contains("They drove off 3 head of livestock as they went.", text, StringComparison.Ordinal);
        }

        [Fact]
        public void An_open_account_survives_a_save_and_still_knows_its_band()
        {
            Pose pose = Raided();
            Accounts.OpenFor(pose.Theirs, pose.Lord, pose.Town, pose.Squad.Count, forewarned: true);
            Accounts.Open[0].deadNames.Add("Grimshaw");
            Accounts.Open[0].deadCount = 2;

            string xml = Scribe.SaveToString(new SaveRoot
            {
                map = pose.Map,
                factions = new List<Faction> { pose.Ours, pose.Theirs },
                accounts = Accounts,
            }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            RaidAccount back = Assert.Single(loaded.accounts!.Open);
            Assert.Equal("Theirs", back.faction!.name);
            Assert.Equal("Ashford", back.settlementName);
            Assert.Equal(3, back.came);
            Assert.True(back.forewarned);
            Assert.Equal(2, back.deadCount);
            Assert.Equal(new[] { "Grimshaw" }, back.deadNames);
            Assert.Equal(pose.Town.Citizens.Count, back.watched.Count);
            Assert.All(back.watched, p => Assert.NotNull(p));
            Lord lord = Assert.Single(loaded.map!.lordManager.lords);
            Assert.Same(back, loaded.accounts.For(lord));
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();
            public RaidAccounts? accounts;

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
                Scribe_Deep.Look(ref accounts, "accounts");
            }
        }
    }
}
