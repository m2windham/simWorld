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
    /// A maddened pack goes for the people it turned on (backlog 119).
    ///
    /// <para/><b>What was wrong.</b> The cached target scan (<see cref="AttackTargetFinder.BestAttackTarget"/>) offered
    /// a wild, factionless searcher no candidate but other grudge holders, so a manhunting beast standing among the
    /// townsfolk found nobody and wandered until it was shot. The whole-map walk it is pinned against found the person
    /// next to it. Every pack in four played runs on Dec 30 (250 to 340 days each; 12 of 12, up to a dozen huskies) hurt nobody,
    /// while the first-pack letter told the player the beasts "go for anyone near them". A rabid dog bites.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ManhunterGoesForPeopleTests : ContentTestBase
    {
        public ManhunterGoesForPeopleTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private static IncidentDef Manhunter => DefDatabase<IncidentDef>.GetNamed("ManhunterPack");

        /// <summary>Townsfolk on a map, carrying their town's faction as a founded town's citizens do, or none.</summary>
        private static (CoreMap map, List<Pawn> people) Town(bool withFaction)
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Faction? town = null;
            if (withFaction)
            {
                town = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Town", "F_Town");
                Find.FactionManager.Add(town);
            }
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, town, "Packhome", 0);
            var people = new List<Pawn>();
            for (int i = 0; i < 6; i++)
            {
                Pawn p = NewHuman("Villager" + i);
                p.faction = town;
                settlement.AddCitizen(p);
                GenSpawn.Spawn(p, new IntVec3(10 + (i % 4), 0, 10 + (i / 4)), map);
                people.Add(p);
            }
            Find.God.Attention.Focus(settlement);
            return (map, people);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void A_beast_of_the_pack_picks_a_person_as_its_target(bool withFaction)
        {
            (CoreMap map, List<Pawn> people) = Town(withFaction);
            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = new CivilizationTarget { Map = map }, points = 400f }));

            Pawn beast = map.mapPawns.AllPawnsSpawned.First(p => !p.RaceProps.Humanlike);
            Pawn? cached = AttackTargetFinder.BestAttackTarget(beast, CombatPostureUtility.TargetAcquireRadiusFor(beast));
            Pawn? full = AttackTargetFinder.BestAttackTargetUncached(beast, CombatPostureUtility.TargetAcquireRadiusFor(beast));

            Assert.NotNull(full);
            Assert.Same(full, cached);
            Assert.Contains(cached!, people);
        }

        [Fact]
        public void Left_alone_with_unarmed_people_the_pack_wounds_somebody()
        {
            (CoreMap map, List<Pawn> people) = Town(withFaction: true);
            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = new CivilizationTarget { Map = map }, points = 400f }));
            List<Pawn> pack = map.mapPawns.AllPawnsSpawned.Where(p => !p.RaceProps.Humanlike).ToList();

            // A game hour or so: a pack turned among people closes on them in seconds, not hours.
            RunTicks(2500, people.Concat(pack).ToArray());

            int bitten = people.Count(p => p.Dead || p.health.hediffSet.hediffs.Any(h => h is Hediff_Injury && h.sourceIncident == "ManhunterPack"));
            Assert.True(bitten > 0, "a maddened pack among unarmed people hurt nobody");
        }
    }
}
