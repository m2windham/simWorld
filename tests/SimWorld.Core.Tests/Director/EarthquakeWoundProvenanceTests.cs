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
    /// Backlog 57 (the idea of main's #101): a roof the quake brings down leaves wounds that are the quake's. A
    /// sleeper who bleeds out that night or dies of an infected cut on day three was killed by the earthquake,
    /// and the wound has to say so, because by then there is no blow left to ask. Before, a falling roof names no
    /// instigator, so its wounds carried no provenance and a later death was credited to nobody.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EarthquakeWoundProvenanceTests : ContentTestBase
    {
        private const string Quake = "Earthquake";

        public EarthquakeWoundProvenanceTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        /// <summary>A cut to the torso through the real damage funnel, sent by nobody.</summary>
        private static void Cut(Pawn victim)
        {
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");
            cut.Worker.Apply(new DamageInfo(cut, 8f, 0f, null, victim.RaceProps.body!.GetPartByLabel("torso")), victim);
        }

        private static bool Shake(Settlement settlement, CoreMap map)
        {
            var target = new CivilizationTarget(Find.Storyteller);
            target.SetSettlements(new[] { settlement });
            target.Map = map;
            Find.God.Attention.Focus(settlement);
            return DefDatabase<IncidentDef>.GetNamed(Quake).Worker.TryExecute(new IncidentParms { target = target });
        }

        /// <summary>The fixture of <c>EarthquakeRoofTests</c>: a bed whose only roof holder is a wall the quake
        /// brings down, so the roof falls on the sleeper.</summary>
        private Pawn SleeperUnderAFallingRoof(out CoreMap map, out Settlement settlement)
        {
            map = new CoreMap(24, 24, TerrainDefOf.Soil);
            settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Quaketown", 0);
            var head = new IntVec3(10, 0, 10);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("Bed")), head, map, Rot4.North);
            GenSpawn.Spawn(ThingMaker.MakeThing(Def("Wall")), head + new IntVec3(-1, 0, 0), map);
            foreach (IntVec3 c in new CellRect(head.x - 1, head.z - 1, 3, 4).Cells) map.roofGrid.SetRoof(c, SimWorld.Map.RoofDefOf.RoofConstructed);
            Pawn sleeper = NewHuman("Sleeper");
            settlement.AddCitizen(sleeper);
            GenSpawn.Spawn(sleeper, head, map);
            return sleeper;
        }

        [Fact]
        public void Every_wound_a_falling_roof_leaves_in_a_quake_is_stamped_with_the_quake()
        {
            Pawn sleeper = SleeperUnderAFallingRoof(out CoreMap map, out Settlement settlement);

            Assert.True(Shake(settlement, map));

            var wounds = sleeper.health.hediffSet.hediffs.Where(h => h is Hediff_Injury || h is Hediff_MissingPart).ToList();
            Assert.NotEmpty(wounds);
            Assert.All(wounds, w => Assert.Equal(Quake, w.sourceIncident));
        }

        [Fact]
        public void The_quake_stamp_ends_with_the_shake()
        {
            Pawn sleeper = SleeperUnderAFallingRoof(out CoreMap map, out Settlement settlement);
            Assert.True(Shake(settlement, map));
            Assert.Null(WoundProvenance.Ambient);

            Pawn later = NewHuman("Later");
            GenSpawn.Spawn(later, new IntVec3(3, 0, 3), map);
            Cut(later);

            Hediff cut = Assert.Single(later.health.hediffSet.hediffs, h => h is Hediff_Injury);
            Assert.Null(cut.sourceIncident);
        }

        /// <summary>The death the stamp exists for: a quake wound that turns septic and kills is the quake's on
        /// the ledger, though what they died of is still disease.</summary>
        [Fact]
        public void A_quake_wound_that_turns_septic_credits_the_death_to_the_quake()
        {
            Pawn sleeper = NewHuman("Sleeper");
            var target = new CivilizationTarget(Find.Storyteller);
            target.pawns.Add(sleeper);
            using (WoundProvenance.During(Quake))
            {
                Cut(sleeper);
            }
            Hediff cut = sleeper.health.hediffSet.hediffs.First(h => h is Hediff_Injury);
            Hediff infection = HediffMaker.MakeHediff(HediffDefOf.WoundInfection, sleeper, cut.Part);
            infection.sourceIncident = cut.sourceIncident;
            sleeper.health.AddHediff(infection, cut.Part);

            infection.Severity = 1f;

            Assert.True(sleeper.Dead);
            Assert.Equal(DeathCause.Disease, sleeper.health.CauseOfDeath);
            Assert.Equal(1, Find.Storyteller.deaths.AttributedTo(Quake));
        }

        [Fact]
        public void A_pawn_blow_inside_the_scope_keeps_its_own_provenance_and_scopes_nest()
        {
            Pawn raider = NewHuman("Raider");
            raider.spawnedByIncident = "RaidEnemy";
            DamageDef cut = DefDatabase<DamageDef>.GetNamed("Cut");

            using (WoundProvenance.During(Quake))
            {
                Assert.Equal("RaidEnemy", WoundProvenance.OfBlow(new DamageInfo(cut, 3f, instigator: raider)));
                Assert.Equal(Quake, WoundProvenance.OfBlow(new DamageInfo(cut, 3f)));
                using (WoundProvenance.During("Flashstorm"))
                {
                    Assert.Equal("Flashstorm", WoundProvenance.OfBlow(new DamageInfo(cut, 3f)));
                }
                using (WoundProvenance.During(null))
                {
                    Assert.Equal(Quake, WoundProvenance.OfBlow(new DamageInfo(cut, 3f)));
                }
                Assert.Equal(Quake, WoundProvenance.OfBlow(new DamageInfo(cut, 3f)));
            }
            Assert.Null(WoundProvenance.OfBlow(new DamageInfo(cut, 3f)));
        }

        [Fact]
        public void A_quake_stamped_wound_round_trips_through_a_save()
        {
            Pawn sleeper = NewHuman("Sleeper");
            using (WoundProvenance.During(Quake))
            {
                Cut(sleeper);
            }
            string xml = Scribe.SaveToString(sleeper, "pawn");
            Pawn back = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.Equal(Quake, back.health.hediffSet.hediffs.First(h => h is Hediff_Injury).sourceIncident);
        }
    }
}
