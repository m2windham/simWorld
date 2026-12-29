using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// Poses the world's clock, and the player's civilization with it, in one era, so a rival's tech
    /// (<see cref="FactionAdvancement.TechLevelOf"/>) is that era's mastered one. Every people lives in the world's
    /// age, so a test that wants a people with guns poses a world that has them, rather than leaning on a def.
    /// </summary>
    public static class WorldAge
    {
        /// <summary>The world on the first day of <paramref name="era"/> plus one, and the player in it: every
        /// research of the eras before learned on the current <see cref="Find.ResearchManager"/>, as a scenario
        /// seeds it.</summary>
        public static void In(string era)
        {
            EraDef def = DefDatabase<EraDef>.GetNamed(era);
            Find.TickManager.DebugSetTicksGame((int)((FactionAdvancement.DayReached(def) + 1f) * GenDate.TicksPerDay));
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < def.order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(def, Find.ResearchManager.CurrentEra);
        }
    }
}
