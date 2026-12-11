using System;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Raiding has a season (backlog 46). Before the industrial era nobody raids in the dead of winter.
    ///
    /// <para/><b>Why it exists.</b> RimWorld's raid cycle (<see cref="StorytellerComp_OnOffCycle"/>) runs at the
    /// same pace all year and all game: on the arc runs of Dec 2 every town was raided 42 to 57 times in 600
    /// days, about one raid every eleven days, with no quiet stretch anywhere. Nothing a town did changed when
    /// the next one came.
    ///
    /// <para/><b>The real-world shape.</b> War before railways and standing armies was a summer business. "In
    /// the spring, when kings go out to battle" (2 Samuel 11:1): a band marched when the ground was firm, there
    /// was grass for the horses and the men could be spared from the fields, and went home before the snow. The
    /// Norse raided in summer and wintered at home; a medieval army in winter quarters did not campaign. Winter
    /// was the lull the survivors used to repair and plan. Railways, roads and armies that fed themselves ended
    /// that, so from <see cref="TechLevel.Industrial"/> on there is no season.
    ///
    /// <para/><b>What it does.</b> In the target civilization's winter quadrum (<see cref="SeasonUtility.GetSeason"/>
    /// by its seat's latitude, so the southern hemisphere's winter falls half a year later) no ordinary raid is
    /// sent. A forced raid (a refused tribute's reprisal, a quest) is a decision already made and still comes.
    /// Tropical and polar seats have no reported winter; their lull falls in their hemisphere's winter quadrum all
    /// the same, standing for the wet season or the polar night, when nobody travels either. The player is told when
    /// the season closes and when it opens again, because a lull nobody can plan around changes nothing.
    /// SimWorld's own rule, not RimWorld's; the length (one quadrum) is judgement, pinned by tests on behaviour.
    /// </summary>
    public sealed class RaidingSeason : IExposable
    {
        /// <summary>Whether the last interval was in the lull, so the season's turn is announced once each way.</summary>
        private bool wasLull;

        /// <summary>Whether a raid season has ever been announced, so a game that starts in winter says so.</summary>
        private bool announcedOnce;

        /// <summary>Whether the raiding season is closed at <paramref name="absTicks"/> for a seat at the given place,
        /// in <paramref name="era"/>. A null era is read as before industry.</summary>
        public static bool InLull(long absTicks, float latitude, float longitude, EraDef? era)
        {
            if (era != null && era.techLevel >= TechLevel.Industrial) return false;
            return SeasonUtility.GetSeason(GenDate.YearPercent(absTicks, longitude), latitude) == Season.Winter;
        }

        /// <summary>Whether the raiding season is closed now for <paramref name="target"/>. False with no world to
        /// place it on (a test pose without a planet).</summary>
        public static bool InLull(IIncidentTarget? target) => InLull(target, 0);

        /// <summary>Whether the raiding season is closed for <paramref name="target"/> <paramref name="aheadTicks"/>
        /// from now, in today's era.</summary>
        public static bool InLull(IIncidentTarget? target, int aheadTicks)
        {
            if (!(target is CivilizationTarget civ)) return false;
            World.World? world = Find.World;
            if (world?.grid == null || civ.Tile < 0 || civ.Tile >= world.grid.TilesCount) return false;
            (double latitude, double longitude) = world.grid.LongLatOf(civ.Tile);
            return InLull(Find.TickManager.TicksAbs + aheadTicks, (float)latitude, (float)longitude, Find.ResearchManager.CurrentEra);
        }

        /// <summary>Called once per storyteller interval: tells the player when the season turns. A game that opens
        /// on winter's last day says nothing of winter: a playtest opened with "No raiders will come until spring"
        /// and "The raiding season opens" on the same first day, the second contradicting the first within hours.</summary>
        public void SeasonTick(IIncidentTarget? target)
        {
            bool lull = InLull(target);
            if (lull && !announcedOnce && !InLull(target, GenDate.TicksPerDay)) return;
            SeasonTick(lull);
        }

        /// <summary>The season-turn bookkeeping, given whether the lull holds now.</summary>
        public void SeasonTick(bool lull)
        {
            if (lull == wasLull && announcedOnce) return;
            bool first = !announcedOnce;
            announcedOnce = true;
            wasLull = lull;
            if (first && !lull) return;
            if (lull)
            {
                Find.Storyteller?.RecordChronicle("Winter: the raiding season is over.");
                Find.LetterStack?.ReceiveLetter("Winter closes the roads",
                    "Snow is on the passes and nobody marches in winter. No raiders will come until spring: time to "
                    + "mend the walls, train the watch and lay in what the next season will need.", LetterDefOf.NeutralEvent);
            }
            else
            {
                Find.Storyteller?.RecordChronicle("Spring: the raiding season opens.");
                Find.LetterStack?.ReceiveLetter("The raiding season opens",
                    "The roads are open again, and with them the season for raiding. Keep a watch.", LetterDefOf.NeutralEvent);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref wasLull, "wasLull");
            Scribe_Values.Look(ref announcedOnce, "announcedOnce");
        }
    }
}
