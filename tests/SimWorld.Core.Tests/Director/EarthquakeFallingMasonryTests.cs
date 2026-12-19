using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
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
    /// Backlog 90, "Earthquakes never hurt anyone": a wall that falls in a quake falls on whoever is beside it.
    /// Ten playtest quakes in a row dropped 23 to 155 structures and every letter said "No one was hurt", because
    /// the falling-masonry blow went through <c>Thing.TakeDamage</c>, which leaves a pawn no injury at all. These
    /// pin the behaviour the way a real quake behaves: someone asleep beside a wall that comes down is usually
    /// struck, someone standing clear never is, stone and earth hurt more than timber, a struck person is named in
    /// the letter, and a quake is not a massacre (the blow never lands on the head).
    ///
    /// <para/>No fixture has a roof, so the roof's own collapse (<see cref="EarthquakeRoofTests"/>) plays no part
    /// here. Each firing sets its own tick, so each rolls its own severity and its own hits; every result is a
    /// count or a band across firings, never one roll.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EarthquakeFallingMasonryTests : ContentTestBase
    {
        private const int Firings = 20;

        public EarthquakeFallingMasonryTests(CoreContentFixture content) : base(content)
        {
            Reset();
        }

        private static void Reset()
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static Settlement Town() => new Settlement(WorldObjectDefOf.Settlement, 0, null, "Quaketown", 0);

        private Pawn Citizen(Settlement settlement, CoreMap map, IntVec3 cell, string name)
        {
            Pawn p = NewHuman(name);
            settlement.AddCitizen(p);
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        /// <summary>Lies <paramref name="p"/> down in <paramref name="bed"/>, as a sleeper at night is.</summary>
        private static Pawn Asleep(Pawn p, Thing bed)
        {
            p.jobs!.StartJob(new Job(JobDefOf.LayDown, bed));
            Assert.Equal(JobDefOf.LayDown, p.jobs.curJob?.def);
            return p;
        }

        private static bool Shake(Settlement settlement, CoreMap map)
        {
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });
            target.Map = map;
            Find.God.Attention.Focus(settlement);
            return DefDatabase<IncidentDef>.GetNamed("Earthquake").Worker.TryExecute(new IncidentParms { target = target });
        }

        private static float Hurt(Pawn p) =>
            p.health.hediffSet.hediffs.Where(h => h is Hediff_Injury || h is Hediff_MissingPart).Sum(h => h.Severity);

        private static string LastLetterText() => Find.LetterStack.LettersListForReading.Last().text;

        /// <summary>A sleeper in a bed beside an earth bank, no roof: the quake brings the bank and the bed down
        /// (one of each def always falls). Lying down, they cannot step clear, so in most firings they are struck;
        /// never on the head, and never killed outright by it. The letter names them.</summary>
        [Fact]
        public void A_sleeper_beside_a_bank_that_falls_is_usually_hurt_and_named()
        {
            int struck = 0;
            for (int i = 0; i < Firings; i++)
            {
                Reset();
                Find.TickManager.DebugSetTicksGame(1000 * (i + 1));
                CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
                Settlement settlement = Town();
                var head = new IntVec3(10, 0, 10);
                Thing bed = GenSpawn.Spawn(ThingMaker.MakeThing(Def("Bed")), head, map, Rot4.North);
                Thing bank = GenSpawn.Spawn(ThingMaker.MakeThing(Def("WallEarth")), head + new IntVec3(-1, 0, 0), map);
                Pawn sleeper = Asleep(Citizen(settlement, map, head, "Sleeper" + i), bed);

                Assert.True(Shake(settlement, map));
                Assert.True(bank.Destroyed, "the fixture must bring the bank down, or this proves nothing");

                if (Hurt(sleeper) > 0f)
                {
                    struck++;
                    Assert.False(sleeper.Dead, "a falling bank strikes the trunk or a limb; on its own it does not kill a healthy adult");
                    Assert.DoesNotContain(sleeper.health.hediffSet.hediffs.OfType<Hediff_Injury>(),
                        h => h.Part != null && (h.Part.def.defName == "Head" || h.Part.def.defName == "Neck" || h.Part.def.defName == "Skull" || h.Part.def.defName == "Brain"));
                    string text = LastLetterText();
                    Assert.Contains("Sleeper" + i, text);
                    Assert.Contains("hurt", text);
                    Assert.DoesNotContain("No one was hurt", text);
                }
                else
                {
                    Assert.Contains("No one was hurt", LastLetterText());
                }
            }
            Assert.True(struck >= Firings / 2, $"a sleeper beside a falling bank was struck in only {struck} of {Firings} quakes");
        }

        /// <summary>Banks fall all round, and the one person in town stands three cells from the nearest: a
        /// falling wall reaches the cells beside it, not across the street. Never hurt, and the letter says so.</summary>
        [Fact]
        public void Nobody_standing_clear_of_the_falling_walls_is_hurt()
        {
            for (int i = 0; i < Firings; i++)
            {
                Reset();
                Find.TickManager.DebugSetTicksGame(1000 * (i + 1));
                CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
                Settlement settlement = Town();
                for (int x = 2; x <= 20; x++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("WallEarth")), new IntVec3(x, 0, 5), map);
                Pawn clear = Citizen(settlement, map, new IntVec3(10, 0, 8), "Clear" + i);

                Assert.True(Shake(settlement, map));

                Assert.Equal(0f, Hurt(clear));
                Assert.Contains("No one was hurt", LastLetterText());
            }
        }

        /// <summary>The same sleeper beside the same wall in the same quake, once of stone and once of timber:
        /// the rolls are identical (same tick, same fixture), so only what the wall was made of differs, and
        /// stone hurts more. A timber wall that does fall still hurts; it hurts less.</summary>
        [Fact]
        public void A_falling_stone_wall_hurts_more_than_a_wooden_one()
        {
            float Total(string stuff)
            {
                float total = 0f;
                for (int i = 0; i < Firings; i++)
                {
                    Reset();
                    Find.TickManager.DebugSetTicksGame(1000 * (i + 1));
                    CoreMap map = new CoreMap(24, 24, TerrainDefOf.Soil);
                    Settlement settlement = Town();
                    var head = new IntVec3(10, 0, 10);
                    Thing bed = GenSpawn.Spawn(ThingMaker.MakeThing(Def("Bed")), head, map, Rot4.North);
                    GenSpawn.Spawn(ThingMaker.MakeThing(Def("Wall"), Def(stuff)), head + new IntVec3(-1, 0, 0), map);
                    Pawn sleeper = Asleep(Citizen(settlement, map, head, "Sleeper" + i), bed);
                    Assert.True(Shake(settlement, map));
                    total += Hurt(sleeper);
                }
                return total;
            }

            float wood = Total("WoodLog");
            float stone = Total("BlocksGranite");
            Assert.True(wood > 0f, "a wooden wall that falls on a sleeper still hurts");
            Assert.True(stone > wood, $"stone {stone} must hurt more than wood {wood}");
        }

        /// <summary>A busy street at noon: ten people each standing beside an earth bank of a row of twenty. A
        /// strong or a mild quake, it brings some of the row down beside somebody, and across ten quakes people
        /// are hurt; nobody is killed, because a falling wall does not on its own kill a healthy adult.</summary>
        [Fact]
        public void Quakes_over_a_busy_street_hurt_people_and_kill_nobody()
        {
            int hurt = 0, quakesThatHurt = 0;
            for (int q = 0; q < 10; q++)
            {
                Reset();
                Find.TickManager.DebugSetTicksGame(7919 * (q + 1));
                CoreMap map = new CoreMap(30, 30, TerrainDefOf.Soil);
                Settlement settlement = Town();
                for (int x = 2; x <= 21; x++) GenSpawn.Spawn(ThingMaker.MakeThing(Def("WallEarth")), new IntVec3(x, 0, 5), map);
                var people = new List<Pawn>();
                for (int i = 0; i < 10; i++) people.Add(Citizen(settlement, map, new IntVec3(2 + i * 2, 0, 6), "Passer" + q + "_" + i));

                Assert.True(Shake(settlement, map));

                int now = people.Count(p => Hurt(p) > 0f);
                hurt += now;
                if (now > 0) quakesThatHurt++;
                Assert.DoesNotContain(people, p => p.Dead);
            }
            Assert.True(quakesThatHurt >= 5, $"only {quakesThatHurt} of 10 quakes over a busy street hurt anyone");
            Assert.True(hurt < 10 * 10, "not everyone beside the row can be struck in every quake");
        }

        /// <summary>Someone lying down cannot step clear, so is likelier to be struck than someone on their feet,
        /// at every severity the quake rolls; and a strike is never certain.</summary>
        [Fact]
        public void Lying_down_is_likelier_to_be_struck_than_standing_and_never_certain()
        {
            FloatRange severities = IncidentWorker_Earthquake.DestructionFractionRange;
            foreach (float s in new[] { severities.min, (severities.min + severities.max) / 2f, severities.max })
            {
                float standing = IncidentWorker_Earthquake.MasonryStrikeChance(s, lying: false);
                float lying = IncidentWorker_Earthquake.MasonryStrikeChance(s, lying: true);
                Assert.True(standing > 0f && standing < 1f);
                Assert.True(lying > standing, $"at severity {s}, lying {lying} must exceed standing {standing}");
                Assert.True(lying < 1f, "a fallen wall can always miss");
            }
            Assert.True(IncidentWorker_Earthquake.MasonryStrikeChance(severities.max, false) > IncidentWorker_Earthquake.MasonryStrikeChance(severities.min, false),
                "a stronger quake strikes more often");
        }
    }
}
