using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>
    /// Tells the town when the world around it moves into an age it has not reached, and records when the town is
    /// the first in the land to enter one (engagement blueprint lane L2, goals C4).
    ///
    /// <para/><b>The problem.</b> The rival race was computed (<see cref="FactionAdvancement.WorldEra"/>,
    /// <c>EraOutlook.RivalLead</c>) and priced into research (<see cref="IdeasSpread"/>), but never told: a town fell
    /// two ages behind its neighbours and learned it only from the arms its raiders carried.
    ///
    /// <para/><b>Real-life analogue.</b> The Sputnik shock of 1957, and Meiji Japan after 1853: news that the others
    /// were ahead was itself the spur, and the knowledge it came with was cheaper to take up than to find. The letter
    /// says only what is true here: <see cref="IdeasSpread"/> lowers the price of what is left of an age once the
    /// world has left it, more the longer the world has known it.
    ///
    /// <para/><b>Bounded by the world's clock</b>, which moves through the ladder once (about six times in a long
    /// game): one notice per age the world enters ahead of the town. In the founding weeks, before the town's first
    /// era turn, the notice goes to the chronicle only: a band still finding its feet has no road for word to come up.
    /// </summary>
    public sealed class RivalEraNotice : IExposable
    {
        private string? worldEra;
        private string? townEra;

        /// <summary>The day's look at the world's era and the town's. The first look only notes where both stand.</summary>
        public void Check()
        {
            EraDef? world = FactionAdvancement.WorldEra();
            EraDef? town = Find.ResearchManager.CurrentEra;
            if (world == null || town == null) return;

            bool first = worldEra == null && townEra == null;
            bool worldMoved = world.defName != worldEra;
            bool townMoved = town.defName != townEra;
            worldEra = world.defName;
            townEra = town.defName;
            if (first) return;

            string name = TownName();
            if (worldMoved && world.order > town.order)
            {
                string worldAge = GodManager.AgeName(world), townAge = GodManager.AgeName(town);
                Find.Storyteller.RecordChronicle("Rivals: the peoples beyond " + name + " have entered the " + worldAge + ".");
                if (Find.God.LastEraTurnTick >= 0)
                {
                    Find.LetterStack.ReceiveLetter("News from beyond: the " + worldAge,
                        "Word comes up the road: the peoples beyond " + name + " have entered the " + worldAge
                        + ", while " + name + " is still in the " + townAge + ". What they know travels with traders and"
                        + " hired craftsmen: what " + name + " has left to learn of the " + townAge
                        + " will cost less the longer they have known it.",
                        EraGoalLetterDefOf.RivalEraNews);
                }
            }
            if (townMoved && town.order > world.order)
            {
                Find.Storyteller.RecordChronicle("Milestone: " + name + " is the first in the land to enter the "
                    + GodManager.AgeName(town) + ".");
            }
        }

        private static string TownName() => EraGoalWatch.TownName(EraConditionContext.MeasuredSettlements());

        public void ExposeData()
        {
            Scribe_Values.Look(ref worldEra, "worldEra");
            Scribe_Values.Look(ref townEra, "townEra");
        }
    }
}
