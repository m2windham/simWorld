using System.Collections.Generic;
using System.Linq;

using SimWorld.AI.Group;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 61: livestock counted nothing to a raid. Real raiders went for the herds first (the cattle raids
    /// of the Irish sagas, the border reivers), so a herd is spoils: it makes a town worth raiding, and a band
    /// that leaves in good order drives some of it off. A band that breaks and runs takes nothing.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidLivestockTests : ContentTestBase
    {
        public RaidLivestockTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Def(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

        private static CoreMap NewMap(int size) => new CoreMap(size, size, SimWorld.Map.TerrainDefOf.Soil);

        private static (Faction ours, Faction theirs) HostilePair()
        {
            var ours = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var theirs = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");
            Find.FactionManager.Add(ours);
            Find.FactionManager.Add(theirs);
            ours.SetRelationDirect(theirs, FactionRelationKind.Hostile, -100);
            return (ours, theirs);
        }

        private static Pawn SpawnAnimal(CoreMap map, string race, IntVec3 cell, Faction? owner)
        {
            var animal = new Pawn(Def(race), race);
            animal.faction = owner;
            GenSpawn.Spawn(animal, cell, map);
            return animal;
        }

        private static (Lord lord, List<Pawn> squad) Raid(CoreMap map, Faction raiders, int count)
        {
            var squad = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn raider = NewHuman("Raider" + i);
                raider.faction = raiders;
                GenSpawn.Spawn(raider, new IntVec3(2 + i, 0, 2), map);
                squad.Add(raider);
            }
            Lord lord = LordMaker.MakeNewLord(raiders, new LordJob_AssaultColony(raiders), map, squad);
            return (lord, squad);
        }

        /// <summary>Six oxen and two hens of ours in the middle of the map, a wild ox beside them.</summary>
        private static (List<Pawn> oxen, List<Pawn> hens, Pawn wild) Herd(CoreMap map, Faction ours)
        {
            var oxen = new List<Pawn>();
            for (int i = 0; i < 6; i++) oxen.Add(SpawnAnimal(map, "Muffalo", new IntVec3(20 + i, 0, 30), ours));
            var hens = new List<Pawn>
            {
                SpawnAnimal(map, "Chicken", new IntVec3(20, 0, 32), ours),
                SpawnAnimal(map, "Chicken", new IntVec3(21, 0, 32), ours),
            };
            Pawn wild = SpawnAnimal(map, "Muffalo", new IntVec3(30, 0, 30), null);
            return (oxen, hens, wild);
        }

        private static LordToil Toil<T>(Lord lord) where T : LordToil => lord.Graph!.lordToils.OfType<T>().Single();

        private static void WalkOff(CoreMap map, Pawn raider)
        {
            raider.DeSpawn();
            map.lordManager.LordManagerTick();
        }

        [Fact]
        public void Livestock_has_a_market_value_and_a_herd_is_worth_raiding()
        {
            CoreMap map = NewMap(60);
            (Faction ours, _) = HostilePair();
            Assert.Equal(0f, RaidSpoils.LivestockValueOf(map, ours));

            (List<Pawn> oxen, List<Pawn> hens, Pawn wild) = Herd(map, ours);
            foreach (Pawn beast in oxen.Concat(hens)) Assert.True(RaidSpoils.ValueOfHead(beast) > 0f, beast.def.defName + " has no value");
            Assert.True(RaidSpoils.ValueOfHead(oxen[0]) > RaidSpoils.ValueOfHead(hens[0]), "an ox is worth more than a hen");

            float expected = oxen.Concat(hens).Sum(RaidSpoils.ValueOfHead);
            Assert.Equal(expected, RaidSpoils.LivestockValueOf(map, ours), 3);
            Assert.Equal(8, RaidSpoils.LivestockCount(map, ours));

            // A wild ox is nobody's, and nobody raids for it.
            Assert.False(RaidSpoils.IsLivestockOf(wild, null));
        }

        [Fact]
        public void A_raid_that_leaves_in_good_order_drives_off_the_best_of_the_herd_and_never_more_than_half()
        {
            CoreMap map = NewMap(60);
            (Faction ours, Faction raiders) = HostilePair();
            (List<Pawn> oxen, List<Pawn> hens, Pawn wild) = Herd(map, ours);
            (Lord lord, List<Pawn> squad) = Raid(map, raiders, 4);

            // It held the field until it chose to go home.
            lord.GotoToil(Toil<LordToil_ExitMap>(lord));

            WalkOff(map, squad[0]);
            Assert.Equal(2, ((LordJob_AssaultColony)lord.LordJob!).LivestockTaken);
            WalkOff(map, squad[1]);
            WalkOff(map, squad[2]);

            // Eight head: half is four, whatever the band could have driven.
            var job = (LordJob_AssaultColony)lord.LordJob!;
            Assert.Equal(4, job.LivestockTaken);
            Assert.Equal(4, RaidSpoils.LivestockCount(map, ours));

            // The oxen went, not the hens, and the wild ox was never theirs to take.
            Assert.All(hens, h => Assert.True(h.Spawned));
            Assert.Equal(2, oxen.Count(o => o.Spawned));
            Assert.All(oxen.Where(o => !o.Spawned), o => Assert.Same(raiders, o.faction));
            Assert.True(wild.Spawned);
            Assert.Null(wild.faction);

            // The last raider goes, and the town hears what it lost.
            WalkOff(map, squad[3]);
            Assert.Empty(map.lordManager.lords);
            Assert.Contains(Find.LetterStack.LettersListForReading, l => l.label == "Livestock driven off" && l.text.Contains("4 head"));
        }

        [Fact]
        public void A_raid_that_breaks_and_runs_drives_off_nothing()
        {
            CoreMap map = NewMap(60);
            (Faction ours, Faction raiders) = HostilePair();
            Herd(map, ours);
            (Lord lord, List<Pawn> squad) = Raid(map, raiders, 4);

            lord.GotoToil(Toil<LordToil_PanicFlee>(lord));
            foreach (Pawn raider in squad) WalkOff(map, raider);

            Assert.Equal(8, RaidSpoils.LivestockCount(map, ours));
            Assert.DoesNotContain(Find.LetterStack.LettersListForReading, l => l.label == "Livestock driven off");

            // Backlog 46: a band that broke and ran is a raid beaten off, and raiders keep away for a while.
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);
            Assert.True(Find.Storyteller.raidReputation.Deters(Find.TickManager.TicksGame));
        }

        [Fact]
        public void A_band_that_falls_to_the_last_man_is_beaten_off_and_one_that_gave_up_is_not()
        {
            CoreMap map = NewMap(60);
            (_, Faction raiders) = HostilePair();
            (Lord fallen, List<Pawn> dead) = Raid(map, raiders, 2);
            foreach (Pawn raider in dead) raider.health.Kill(null, null);
            map.lordManager.LordManagerTick();
            Assert.DoesNotContain(fallen, map.lordManager.lords);
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);

            (Lord gaveUp, List<Pawn> walkers) = Raid(map, raiders, 2);
            gaveUp.GotoToil(Toil<LordToil_ExitMap>(gaveUp));
            foreach (Pawn raider in walkers) WalkOff(map, raider);
            Assert.Equal(1, Find.Storyteller.raidReputation.RepulsesEver);
        }

        [Fact]
        public void Raiders_still_pressing_the_attack_take_nothing_yet()
        {
            CoreMap map = NewMap(60);
            (Faction ours, Faction raiders) = HostilePair();
            Herd(map, ours);
            (Lord lord, List<Pawn> squad) = Raid(map, raiders, 2);

            Assert.IsType<LordToil_AssaultColony>(lord.CurLordToil);
            WalkOff(map, squad[0]);
            Assert.Equal(8, RaidSpoils.LivestockCount(map, ours));
        }

        private sealed class SaveRoot : IExposable
        {
            public CoreMap? map;
            public List<Faction> factions = new List<Faction>();

            public void ExposeData()
            {
                CoreMap? m = map;
                Scribe_Deep.Look(ref m, "map");
                map = m;
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
            }
        }

        [Fact]
        public void What_a_leaving_raid_has_taken_survives_a_save_and_its_cap_still_holds()
        {
            CoreMap map = NewMap(60);
            (Faction ours, Faction raiders) = HostilePair();
            Herd(map, ours);
            (Lord lord, List<Pawn> squad) = Raid(map, raiders, 4);
            lord.GotoToil(Toil<LordToil_ExitMap>(lord));
            WalkOff(map, squad[0]);
            Assert.Equal(2, ((LordJob_AssaultColony)lord.LordJob!).LivestockTaken);

            string xml = Scribe.SaveToString(new SaveRoot { map = map, factions = new List<Faction> { ours, raiders } }, "root");
            Pawn.ResetThingIdCounter();
            SaveRoot loadedRoot = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            CoreMap loaded = loadedRoot.map!;

            Lord back = Assert.Single(loaded.lordManager.lords);
            var job = Assert.IsType<LordJob_AssaultColony>(back.LordJob);
            Assert.Equal(2, job.LivestockTaken);
            Faction loadedOurs = loadedRoot.factions.First(f => f.name == "Ours");
            Assert.Equal(6, RaidSpoils.LivestockCount(loaded, loadedOurs));

            // Six left of eight; the cap counts what was taken before the save, so two more and no further.
            foreach (Pawn raider in back.ownedPawns.ToList()) WalkOff(loaded, raider);
            Assert.Equal(4, RaidSpoils.LivestockCount(loaded, loadedOurs));
        }
    }
}
