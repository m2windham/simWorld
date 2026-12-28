using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>A raid's letters read right for a band with no proper name (Dec 28 audit, trader seed 101: "a band
    /// of 12 raiders from outlaws", "The outlaws raid on Windcombe", "Warrick of outlaws"), and unchanged for a people.</summary>
    [Collection("GlobalDefs")]
    public class OutlawWordingTests : ContentTestBase
    {
        public OutlawWordingTests(CoreContentFixture content) : base(content)
        {
        }

        private static Faction Outlaws()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamed("Outlaws");
            return new Faction(def, def.label!, "F_Outlaws");
        }

        private static Faction People()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamed("TribalCivilization");
            return new Faction(def, "Iron March", "F_Iron");
        }

        [Fact]
        public void An_outlaw_band_is_called_outlaws_once()
        {
            Faction o = Outlaws();
            string line = OutlawWording.Squad(o, 12) + OutlawWording.From(o) + " has come for Windcombe.";
            Assert.Equal("A band of 12 outlaws has come for Windcombe.", line);
            Assert.Equal("A lone outlaw", OutlawWording.Squad(o, 1));
            Assert.Equal("Warrick, one of the outlaws", OutlawWording.Member(o, "Warrick", o.name));
            Assert.Equal("outlaws'", OutlawWording.RaidOwner(o, o.name));
        }

        [Fact]
        public void A_people_keeps_its_name()
        {
            Faction p = People();
            Assert.Equal("A band of 12 raiders from Iron March", OutlawWording.Squad(p, 12) + OutlawWording.From(p));
            Assert.Equal("Warrick of Iron March", OutlawWording.Member(p, "Warrick", p.name));
            Assert.Equal("Iron March", OutlawWording.RaidOwner(p, p.name));
        }
    }
}
