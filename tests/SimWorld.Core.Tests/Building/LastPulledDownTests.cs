using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>"The last windbreak hut is pulled down" is said once. A rung built again and pulled down again
    /// is not a second last: the first line would read false beside it.</summary>
    [Collection("GlobalDefs")]
    public class LastPulledDownTests : ContentTestBase
    {
        public LastPulledDownTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private CoreMap Founded(string seed)
        {
            CoreMap.ResetMapIdCounter();
            Game game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("TribalStart").scenario, seed, subdivisionOverride: 3, soloStart: true, startTile: WrittenOnSite.Of(seed), bandSize: 20);
            Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(global::SimWorld.God.View.GodCommandOutcome.Done, global::SimWorld.God.View.GodCommands.OpenSettlement(settlement.tile).Outcome);
            CoreMap map = settlement.InteriorMap!;
            for (int i = 0; i < 2000 && map.settlementCompound == null; i++) game.TickManager.DoSingleTick();
            Assert.NotNull(map.settlementCompound);
            map.settlementCompound!.dwellings.RemoveAll(d => d.def?.defName == "House_Paleo");
            return map;
        }

        private static int Lines() =>
            Find.Storyteller.Chronicle.Count(e => e.incidentDefName.Contains("is pulled down"));

        [Fact]
        public void The_last_of_a_rung_is_pulled_down_once()
        {
            CoreMap map = Founded("last-pulled-down");
            DwellingDef hut = DefDatabase<DwellingDef>.GetNamed("House_Paleo");
            int before = Lines();

            RenewalInitiative.Notify_DwellingDemolished(map, new Dwelling { def = hut });
            Assert.Equal(before + 1, Lines());

            // Built again later and pulled down again: no second "last".
            RenewalInitiative.Notify_DwellingDemolished(map, new Dwelling { def = hut });
            Assert.Equal(before + 1, Lines());
        }

        [Fact]
        public void What_has_been_said_survives_a_save()
        {
            var compound = SettlementCompound.WithInterior(new SimWorld.Map.CellRect(0, 0, 10, 10));
            compound.lastPulledDownAnnounced.Add("House_Paleo");
            SettlementCompound copy = Scribe.Load<SettlementCompound>(Scribe.SaveToString(compound, "compound"), "compound");
            Assert.Contains("House_Paleo", copy.lastPulledDownAnnounced);
        }
    }
}
