using System;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Weather;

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

        /// <summary>What closes the roads at a seat (lane L7, onboarding C4). The lull falls in the hemisphere's
        /// winter quadrum everywhere, but a playtest told a hot seat "Snow is on the passes" two days before a heat
        /// wave. Campaigning stopped for whatever made the roads impassable: snow where the ground freezes, the
        /// monsoon in the tropics (it, not snow, ended campaigning in India and Burma), the winter storms and mud
        /// of a mild coast (the Mediterranean closed its seas from November to March), the polar night.</summary>
        public enum LullKind
        {
            Snow,
            Rains,
            HardMonths,
            PolarNight,
        }

        /// <summary>Below this seasonal mean (°C) on some day of the lull the ground freezes: snow.</summary>
        public const float FreezingC = 0f;

        /// <summary>At or above this seasonal mean (°C) on every day of the lull, the closed season is a hot wet one,
        /// not a cold one. Unsourced: the warm end of a mild winter (the Mediterranean's is 8 to 14 °C), so a seat
        /// that never drops below it has no cold season worth the name. Pinned by behaviour in
        /// <c>RaidLullWordingTests</c>.</summary>
        public const float WarmSeasonC = 18f;

        /// <summary>
        /// Inside the tropical latitude, at or above this seasonal mean (°C) on every day of the lull, the closed
        /// season is the wet season, though it is milder than <see cref="WarmSeasonC"/>. What closes the roads is the
        /// weather, not the latitude: the tropical highlands are cool and still have their rains (Addis Ababa and
        /// Bogota, about 14 to 16 °C, both have wet seasons that stopped armies; the Ethiopian kiremt set the
        /// calendar of every war there), while a tropical seat cold enough to freeze is closed by snow like any other,
        /// and one that is cold but never freezes by the hard months. Unsourced as a threshold: about where a
        /// highland's mild wet season gives way to the cold, dry high plateau. Pinned by behaviour in
        /// <c>RaidLullWordingTests</c>.
        /// </summary>
        public const float TropicalRainsC = 10f;

        /// <summary>Every label the closing letter can carry, one per <see cref="LullKind"/>.</summary>
        public static readonly string[] LullLetterLabels =
        {
            "Winter closes the roads", "The rains close the roads", "The hard months close the roads", "The polar night closes the roads",
        };

        /// <summary>What closes the roads at a seat with this <paramref name="climate"/>, over the lull from
        /// <paramref name="lullStartAbs"/> lasting <paramref name="lullTicks"/>: the polar night past the polar
        /// latitude, snow where any day of it freezes (the tropics included: a cold enough seat there is snowbound
        /// too), the rains where the season never cools (<see cref="WarmSeasonC"/>) or, in the tropics, stays mild
        /// (<see cref="TropicalRainsC"/>), the hard months otherwise. The latitude used to settle it alone: a tropical
        /// seat in a cold world was told the rains closed the roads every year while its lull froze.</summary>
        public static LullKind KindAt(MapClimate climate, long lullStartAbs, int lullTicks)
        {
            if (climate == null) throw new ArgumentNullException(nameof(climate));
            if (Math.Abs(climate.latitude) > SeasonUtility.PolarLatitude) return LullKind.PolarNight;
            float coldest = float.MaxValue;
            int span = Math.Max(GenDate.TicksPerDay, lullTicks);
            for (int t = 0; t <= span; t += GenDate.TicksPerDay / 2)
            {
                coldest = Math.Min(coldest, GenTemperature.SeasonalTemperatureAt(climate, lullStartAbs + t));
            }
            if (coldest < FreezingC) return LullKind.Snow;
            if (coldest >= WarmSeasonC) return LullKind.Rains;
            if (Math.Abs(climate.latitude) < SeasonUtility.TropicalLatitude && coldest >= TropicalRainsC) return LullKind.Rains;
            return LullKind.HardMonths;
        }

        /// <summary>The ticks from now until the lull lifts for <paramref name="target"/>, stepping a quarter-day, or
        /// 0 when it is not closed. Bounded by a year.</summary>
        public static int TicksUntilOpen(IIncidentTarget? target)
        {
            int step = GenDate.TicksPerDay / 4;
            for (int ahead = 0; ahead <= GenDate.TicksPerYear; ahead += step)
            {
                if (!InLull(target, ahead)) return ahead;
            }
            return 0;
        }

        /// <summary>The ticks from now until the raiding lull next closes the roads for <paramref name="target"/>,
        /// stepping a quarter-day: 0 when it is closed now, -1 when it does not close within a year (an industrial
        /// era, or no world to place the seat on).</summary>
        public static int TicksUntilLull(IIncidentTarget? target)
        {
            int step = GenDate.TicksPerDay / 4;
            for (int ahead = 0; ahead <= GenDate.TicksPerYear; ahead += step)
            {
                if (InLull(target, ahead)) return ahead;
            }
            return -1;
        }

        /// <summary>What will close the roads at <paramref name="target"/>'s seat in the next lull, or null with no
        /// lull ahead or no climate to read.</summary>
        public static LullKind? NextLullKind(IIncidentTarget? target)
        {
            int until = TicksUntilLull(target);
            MapClimate? climate = ClimateOf(target);
            if (until < 0 || climate == null) return null;
            return KindAt(climate, Find.TickManager.TicksAbs + until, GenDate.TicksPerQuadrum);
        }

        /// <summary>The closing letter's label and text for <paramref name="kind"/>, the lull lasting about
        /// <paramref name="days"/> days (0: not known, worded "until the season turns").</summary>
        public static (string Label, string Text) ClosingLetter(LullKind kind, int days)
        {
            string until = days > 0
                ? "No raiders will come for about " + days.ToString(System.Globalization.CultureInfo.InvariantCulture) + " days"
                : "No raiders will come until the season turns";
            const string Use = ": time to mend the walls, train the watch and lay in what the next season will need.";
            switch (kind)
            {
                case LullKind.Rains:
                    return (LullLetterLabels[1], "The wet season has come. The rivers are up and the tracks are mud, and nobody "
                        + "marches through it. " + until + Use);
                case LullKind.HardMonths:
                    return (LullLetterLabels[2], "Cold rain and short days have turned the tracks to mud, and nobody marches "
                        + "through the hard months. " + until + Use);
                case LullKind.PolarNight:
                    return (LullLetterLabels[3], "The sun barely clears the horizon and the cold kills anyone caught out in it. "
                        + "Nobody travels in the polar night. " + until + Use);
                default:
                    return (LullLetterLabels[0], "Snow is on the passes and nobody marches in winter. " + until + Use);
            }
        }

        /// <summary>The opening letter's text for <paramref name="kind"/>: what has lifted.</summary>
        public static string OpeningText(LullKind kind)
        {
            switch (kind)
            {
                case LullKind.Rains: return "The rains have passed and the tracks are firm again, and with them comes the season for raiding. Keep a watch.";
                case LullKind.HardMonths: return "The days are longer and the tracks have dried, and with them comes the season for raiding. Keep a watch.";
                case LullKind.PolarNight: return "The sun is back and the ice will bear a sledge, and with it comes the season for raiding. Keep a watch.";
                default: return "The snow is off the passes and the roads are open again, and with them the season for raiding. Keep a watch.";
            }
        }

        /// <summary>The new player's first lessons (lane L7, onboarding C2 and C3). Carried here because the storyteller
        /// already ticks this once per interval for the civilization and already saves it, so teaching them needs no
        /// edit to a shared file; see <see cref="FirstLessons"/>.</summary>
        private FirstLessons lessons = new FirstLessons();

        public FirstLessons Lessons => lessons;

        /// <summary>What closed the roads last, kept so the opening letter names what lifted.</summary>
        private LullKind lastKind = LullKind.Snow;

        /// <summary>Called once per storyteller interval: tells the player when the season turns. A game that opens
        /// on winter's last day says nothing of winter: a playtest opened with "No raiders will come until spring"
        /// and "The raiding season opens" on the same first day, the second contradicting the first within hours.</summary>
        public void SeasonTick(IIncidentTarget? target)
        {
            lessons.Tick(target);
            bool lull = InLull(target);
            if (lull && !announcedOnce && !InLull(target, GenDate.TicksPerDay)) return;
            if (lull == wasLull && announcedOnce) return;
            LullKind kind = lastKind;
            int days = 0;
            if (lull)
            {
                int ticks = TicksUntilOpen(target);
                days = (int)Math.Round((float)ticks / GenDate.TicksPerDay);
                MapClimate? climate = ClimateOf(target);
                if (climate != null) kind = KindAt(climate, Find.TickManager.TicksAbs, ticks);
            }
            SeasonTick(lull, kind, days);
        }

        private static MapClimate? ClimateOf(IIncidentTarget? target)
        {
            if (!(target is CivilizationTarget civ)) return null;
            World.World? world = Find.World;
            return world == null ? null : MapClimate.ForTile(world, civ.Tile);
        }

        /// <summary>The season-turn bookkeeping, given whether the lull holds now: worded for snow, length unknown.</summary>
        public void SeasonTick(bool lull) => SeasonTick(lull, LullKind.Snow, 0);

        /// <summary>The season-turn bookkeeping, given whether the lull holds now, what closes the roads and for
        /// about how many days (0: unknown).</summary>
        public void SeasonTick(bool lull, LullKind kind, int days)
        {
            if (lull == wasLull && announcedOnce) return;
            bool first = !announcedOnce;
            announcedOnce = true;
            wasLull = lull;
            if (first && !lull) return;
            if (lull)
            {
                lastKind = kind;
                (string label, string text) = ClosingLetter(kind, days);
                Find.Storyteller?.RecordChronicle(ChronicleClosing(kind));
                Find.LetterStack?.ReceiveLetter(label, text, LetterDefOf.NeutralEvent);
            }
            else
            {
                Find.Storyteller?.RecordChronicle(ChronicleOpening(lastKind));
                Find.LetterStack?.ReceiveLetter("The raiding season opens", OpeningText(lastKind), LetterDefOf.NeutralEvent);
            }
        }

        internal static string ChronicleClosing(LullKind kind) => kind switch
        {
            LullKind.Rains => "The rains: the raiding season is over.",
            LullKind.HardMonths => "The hard months: the raiding season is over.",
            LullKind.PolarNight => "The polar night: the raiding season is over.",
            _ => "Winter: the raiding season is over.",
        };

        internal static string ChronicleOpening(LullKind kind) => kind switch
        {
            LullKind.Rains => "The rains pass: the raiding season opens.",
            LullKind.HardMonths => "The tracks dry: the raiding season opens.",
            LullKind.PolarNight => "The sun returns: the raiding season opens.",
            _ => "Spring: the raiding season opens.",
        };

        public void ExposeData()
        {
            Scribe_Values.Look(ref wasLull, "wasLull");
            Scribe_Values.Look(ref announcedOnce, "announcedOnce");
            Scribe_Values.Look(ref lastKind, "lastKind", LullKind.Snow);
            FirstLessons? taught = lessons;
            Scribe_Deep.Look(ref taught, "firstLessons");
            if (Scribe.mode == LoadSaveMode.LoadingVars) lessons = taught ?? FirstLessons.AllTaught();
        }
    }
}
