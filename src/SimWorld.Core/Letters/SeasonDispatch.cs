using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Sim;

namespace SimWorld.Letters
{
    /// <summary>
    /// What a season brought, in one letter at the season's turn (simWorld's own; RimWorld sends a letter per
    /// event and has no digest). Routine news that would otherwise be a letter of its own collects here: a
    /// research project that opens nothing the town can use yet (<see cref="Research.ResearchFinishedLetter"/>)
    /// and a spell of weather that ended without costing anything (<see cref="Conditions.GameCondition.End"/>).
    /// The season's tally (born, died, newcomers, raids met) is read off the chronicle, never kept twice.
    ///
    /// <para/><b>Real-life analogue:</b> discoveries and weather reached a court in batches, in a governor's
    /// quarterly dispatch or a society's transactions; only the plough, the press or the steam engine made news
    /// alone, for what it changed. The dispatch is the batch; the letters that still go out alone are the
    /// ones that change what the town can do.
    ///
    /// <para/><b>When.</b> At each quadrum turn of the seat's calendar, named by the seat's season (so a
    /// southern seat's winter is the northern summer). Sent only when it holds something. The year's own
    /// reckoning (<see cref="YearReckoning"/>) is fed each season's tally from here, and closes at winter's end.
    /// </summary>
    public sealed class SeasonDispatch : IExposable
    {
        /// <summary>The seat's quadrum index (local ticks over <see cref="GenDate.TicksPerQuadrum"/>) at the
        /// last tick, or <see cref="int.MinValue"/> before the first.</summary>
        private int lastQuadrum = int.MinValue;

        private int seasonStartTick;

        /// <summary>Chronicle entries with a tick below this have been counted.</summary>
        private int scannedToTick;

        private int deathsAtSeasonStart;
        private int births;
        private int newcomers;
        private int raids;

        private List<string> discoveries = new List<string>();
        private List<string> weather = new List<string>();
        private List<string> deadlyWeather = new List<string>();

        /// <summary>Research finished this season that opened nothing on its own, by label.</summary>
        public IReadOnlyList<string> Discoveries => discoveries;

        /// <summary>Weather that ended this season without a letter of its own.</summary>
        public IReadOnlyList<string> Weather => weather;

        /// <summary>Weather that ended this season having killed some of our people, each with its dead.</summary>
        public IReadOnlyList<string> DeadlyWeather => deadlyWeather;

        /// <summary>A project that opened nothing the town can use yet; it goes in this season's dispatch.</summary>
        public void NoteDiscovery(string label)
        {
            if (!string.IsNullOrEmpty(label)) discoveries.Add(label);
        }

        /// <summary>A spell of weather that ended and cost nothing worth its own letter ("a heat wave of 3 days").</summary>
        public void NoteWeather(string line)
        {
            if (!string.IsNullOrEmpty(line)) weather.Add(line);
        }

        /// <summary>A spell of weather that killed ("a cold snap of 3 days, in which 5 of our people died of the cold"):
        /// the dispatch tells it apart from the weather that passed without lasting harm.</summary>
        public void NoteDeadlyWeather(string line)
        {
            if (!string.IsNullOrEmpty(line)) deadlyWeather.Add(line);
        }

        /// <summary>Once per storyteller interval. Counts the chronicle since the last call and, when the seat's
        /// quadrum has turned, sends the dispatch for the season just ended and hands its tally to the year.</summary>
        public void SeasonTick(IIncidentTarget? target)
        {
            int now = Find.TickManager.TicksGame;
            (float latitude, float longitude) = SeatPlace(target);
            int quadrum = QuadrumIndex(Find.TickManager.TicksAbs, longitude);
            Storyteller storyteller = Find.Storyteller;

            if (lastQuadrum == int.MinValue)
            {
                lastQuadrum = quadrum;
                seasonStartTick = now;
                scannedToTick = now;
                deathsAtSeasonStart = storyteller.deaths.Total;
                storyteller.yearReckoning.Begin(now);
                return;
            }

            Scan(storyteller.Chronicle, now);
            if (quadrum == lastQuadrum) return;

            Season ended = SeasonOf(lastQuadrum, latitude);
            var tally = new SeasonTally(births, storyteller.deaths.Total - deathsAtSeasonStart, newcomers, raids);
            SendDispatch(ended, storyteller.yearReckoning.YearNumber, tally);
            storyteller.yearReckoning.AddSeason(tally, ended == Season.Winter, now);

            lastQuadrum = quadrum;
            seasonStartTick = now;
            deathsAtSeasonStart = storyteller.deaths.Total;
            births = newcomers = raids = 0;
            discoveries.Clear();
            weather.Clear();
            deadlyWeather.Clear();
        }

        /// <summary>Counts births, newcomers and raids in chronicle entries from the last scan up to, not
        /// including, <paramref name="now"/>; an entry written later this same tick is counted next time.</summary>
        private void Scan(IReadOnlyList<ChronicleEntry> chronicle, int now)
        {
            int start = chronicle.Count;
            while (start > 0 && chronicle[start - 1].tick >= scannedToTick) start--;
            for (int i = start; i < chronicle.Count; i++)
            {
                ChronicleEntry e = chronicle[i];
                if (e.tick >= now) break;
                CountEntry(e);
            }
            scannedToTick = now;
        }

        private void CountEntry(ChronicleEntry e)
        {
            string head = e.incidentDefName ?? "";
            if (head.StartsWith("Birth:", StringComparison.Ordinal)) births++;
            else if (head.StartsWith("Wanderer:", StringComparison.Ordinal)) newcomers++;
            else if (IsRaid(head)) raids++;
        }

        /// <summary>Whether a chronicle headline is a fired raid: an incident whose worker is a raid's.</summary>
        public static bool IsRaid(string incidentDefName)
        {
            if (string.IsNullOrEmpty(incidentDefName) || incidentDefName.IndexOf(' ') >= 0) return false;
            IncidentDef? def = DefDatabase<IncidentDef>.GetNamedSilentFail(incidentDefName);
            return def != null && typeof(IncidentWorker_RaidEnemy).IsAssignableFrom(def.workerClass);
        }

        private Letter? SendDispatch(Season ended, int yearNumber, SeasonTally tally)
        {
            string? text = DispatchText(discoveries, weather, tally, deadlyWeather);
            if (text == null) return null;
            string label = SeasonName(ended) + " dispatch, year " + yearNumber.ToString(CultureInfo.InvariantCulture);
            return Find.LetterStack?.ReceiveLetter(label, text, CalendarLetterDefOf.SeasonDispatch);
        }

        /// <summary>The dispatch's text, or null when the season held nothing to tell. Tally first, so a reader
        /// who stops after one line knows how the season went.</summary>
        public static string? DispatchText(IReadOnlyList<string> discoveries, IReadOnlyList<string> weather, SeasonTally tally,
            IReadOnlyList<string>? deadlyWeather = null)
        {
            var parts = new List<string>();
            string? count = tally.Sentence();
            if (count != null) parts.Add(count);
            if (discoveries.Count > 0)
            {
                parts.Add("The scholars worked out " + ListOf(discoveries, 4)
                    + (discoveries.Count == 1 ? ", which opens nothing new to build or make yet." : ", none of which opens anything new to build or make yet."));
            }
            // Weather that killed is told with its dead, and only the rest is said to have done no lasting harm.
            bool deadly = deadlyWeather != null && deadlyWeather.Count > 0;
            if (deadly)
            {
                parts.Add("The weather brought " + string.Join("; and ", deadlyWeather!) + ".");
            }
            if (weather.Count > 0)
            {
                parts.Add(deadly
                    ? "It also brought " + ListOf(weather, 4) + ", which passed without lasting harm."
                    : "The weather brought " + ListOf(weather, 4) + ", and it passed without lasting harm.");
            }
            if (parts.Count == 0) return null;
            return string.Join(" ", parts);
        }

        /// <summary>"a, b and c", or "a, b, c, d and 3 more" past <paramref name="max"/>.</summary>
        public static string ListOf(IReadOnlyList<string> items, int max)
        {
            if (items.Count == 0) return "";
            if (items.Count == 1) return items[0];
            var sb = new StringBuilder();
            int shown = Math.Min(items.Count, max);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(i == shown - 1 && shown == items.Count ? " and " : ", ");
                sb.Append(items[i]);
            }
            if (shown < items.Count)
            {
                sb.Append(" and ").Append((items.Count - shown).ToString(CultureInfo.InvariantCulture)).Append(" more");
            }
            return sb.ToString();
        }

        public static string SeasonName(Season season)
        {
            switch (season)
            {
                case Season.Spring: return "Spring";
                case Season.Summer: return "Summer";
                case Season.Fall: return "Autumn";
                default: return "Winter";
            }
        }

        /// <summary>The seat's calendar quadrum index: local ticks over a quadrum, floored.</summary>
        public static int QuadrumIndex(long absTicks, float longitude) =>
            (int)GenMath.FloorDiv(GenDate.LocalTicks(absTicks, longitude), GenDate.TicksPerQuadrum);

        /// <summary>The season of quadrum <paramref name="quadrumIndex"/> at <paramref name="latitude"/>, read at
        /// the quadrum's middle.</summary>
        public static Season SeasonOf(int quadrumIndex, float latitude)
        {
            int inYear = (int)GenMath.PositiveMod(quadrumIndex, GenDate.QuadrumsPerYear);
            float yearPct = (inYear + 0.5f) / GenDate.QuadrumsPerYear;
            return SeasonUtility.GetSeason(yearPct, latitude);
        }

        /// <summary>The seat's latitude and longitude, or (0, 0) with no world to read them from.</summary>
        public static (float latitude, float longitude) SeatPlace(IIncidentTarget? target)
        {
            if (!(target is CivilizationTarget civ)) return (0f, 0f);
            World.World? world = Find.World;
            if (world?.grid == null || civ.Tile < 0 || civ.Tile >= world.grid.TilesCount) return (0f, 0f);
            (double latitude, double longitude) = world.grid.LongLatOf(civ.Tile);
            return ((float)latitude, (float)longitude);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref lastQuadrum, "lastQuadrum", int.MinValue);
            Scribe_Values.Look(ref seasonStartTick, "seasonStartTick");
            Scribe_Values.Look(ref scannedToTick, "scannedToTick");
            Scribe_Values.Look(ref deathsAtSeasonStart, "deathsAtSeasonStart");
            Scribe_Values.Look(ref births, "births");
            Scribe_Values.Look(ref newcomers, "newcomers");
            Scribe_Values.Look(ref raids, "raids");
            List<string>? d = discoveries;
            Scribe_Collections.Look(ref d, "discoveries", LookMode.Value);
            discoveries = d ?? new List<string>();
            List<string>? w = weather;
            Scribe_Collections.Look(ref w, "weather", LookMode.Value);
            weather = w ?? new List<string>();
            List<string>? dw = deadlyWeather;
            Scribe_Collections.Look(ref dw, "deadlyWeather", LookMode.Value);
            deadlyWeather = dw ?? new List<string>();
        }
    }

    /// <summary>One season's count, read off the chronicle and the death ledger.</summary>
    public readonly struct SeasonTally
    {
        public SeasonTally(int births, int deaths, int newcomers, int raids)
        {
            Births = births;
            Deaths = deaths;
            Newcomers = newcomers;
            Raids = raids;
        }

        public int Births { get; }
        public int Deaths { get; }
        public int Newcomers { get; }
        public int Raids { get; }

        public bool IsEmpty => Births == 0 && Deaths == 0 && Newcomers == 0 && Raids == 0;

        /// <summary>"3 born, 1 died, 2 newcomers settled, 1 raid met.", or null when nothing happened.</summary>
        public string? Sentence()
        {
            if (IsEmpty) return null;
            var bits = new List<string>();
            if (Births > 0) bits.Add(N(Births) + " born");
            if (Deaths > 0) bits.Add(N(Deaths) + " died");
            if (Newcomers > 0) bits.Add(N(Newcomers) + (Newcomers == 1 ? " newcomer settled" : " newcomers settled"));
            if (Raids > 0) bits.Add(N(Raids) + (Raids == 1 ? " raid met" : " raids met"));
            string s = SeasonDispatch.ListOf(bits, bits.Count);
            return char.ToUpperInvariant(s[0]) + s.Substring(1) + ".";
        }

        private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
