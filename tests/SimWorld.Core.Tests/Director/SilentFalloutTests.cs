using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Toxic fallout has no worker yet: it would fire, change nothing and leave "Toxic fallout" in the chronicle
    /// over a quiet day. Until a worker carries it out, the storyteller must never choose it.
    /// </summary>
    public class SilentFalloutTests : ContentTestBase
    {
        public SilentFalloutTests(CoreContentFixture content) : base(content) { }

        [Fact]
        public void Fallout_with_nothing_to_do_is_never_chosen()
        {
            IncidentDef fallout = DefDatabase<IncidentDef>.GetNamed("ToxicFallout");
            if (typeof(IncidentWorker_Placeholder).IsAssignableFrom(fallout.workerClass))
                Assert.Equal(0f, fallout.baseChance);
            else
                Assert.True(fallout.baseChance > 0f, "Fallout has a worker now: give it back a chance to fire.");
        }
    }
}
