using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// A project that opens nothing to build or make but changes the town's life says what it brings (round 6 review,
    /// trader seed 101, day 405: "Vaccination opens nothing new to build or make", while from that day fewer of the
    /// town's people caught smallpox and fewer of its children died young).
    /// </summary>
    [Collection("GlobalDefs")]
    public class ResearchEffectDispatchTests : ContentTestBase
    {
        public ResearchEffectDispatchTests(CoreContentFixture content) : base(content) { }

        private static ResearchProjectDef Project(string name) => DefDatabase<ResearchProjectDef>.GetNamed(name);

        [Fact]
        public void Vaccination_brings_protection_and_fewer_children_dying_young()
        {
            List<string> effects = ResearchEffects.Of(Project("Vaccination"));
            Assert.Contains(effects, e => e.StartsWith("protection from ", System.StringComparison.Ordinal));
            Assert.Contains("fewer small children dying young", effects);
        }

        [Fact]
        public void Midwifery_brings_safer_births()
        {
            Assert.Contains("safer births", ResearchEffects.Of(Project("Midwifery")));
        }

        [Fact]
        public void A_project_with_no_effect_brings_nothing()
        {
            ResearchProjectDef plain = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .First(p => p.UnlockedDefs.Count == 0 && ResearchEffects.Of(p).Count == 0);
            Assert.Empty(ResearchEffects.Of(plain));
        }

        [Fact]
        public void A_quiet_project_with_an_effect_is_told_by_it_not_as_opening_nothing()
        {
            string text = SeasonDispatch.DiscoveriesText(
                new[] { "Vaccination", "Music" },
                new[] { DiscoveryNote.Brings("fewer small children dying young"), DiscoveryNote.OpensNothing });
            Assert.Contains("Vaccination gave the town fewer small children dying young.", text);
            Assert.Contains("Music opens nothing new to build or make.", text);
            Assert.DoesNotContain("Vaccination opens", text);
        }

        [Fact]
        public void The_effect_survives_a_save()
        {
            var dispatch = new SeasonDispatch();
            dispatch.SeasonTick(null);
            dispatch.NoteDiscovery("Vaccination", DiscoveryNote.Brings("safer births"));
            SeasonDispatch loaded = Scribe.Load<SeasonDispatch>(Scribe.SaveToString(dispatch, "dispatch"), "dispatch");
            Assert.Equal(DiscoveryKind.Effect, loaded.DiscoveryNotes[0].Kind);
            Assert.Equal("safer births", loaded.DiscoveryNotes[0].Detail);
        }
    }
}
