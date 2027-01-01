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
    /// research project that opens nothing the town can use at once (<see cref="Research.ResearchFinishedLetter"/>)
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

        /// <summary>The shortest stretch of a season, in days, that gets a dispatch of its own; a shorter one (the few
        /// hours between founding and the first turn of the quarter) is told with the season after it. Not sourced:
        /// long enough that the letter has something to say.</summary>
        public const int MinDaysForDispatch = 3;

        private int seasonStartTick;

        /// <summary>Chronicle entries with a tick below this have been counted.</summary>
        private int scannedToTick;

        private int deathsAtSeasonStart;
        private int births;
        private int newcomers;
        private int raids;

        /// <summary>Road robberies this season (<see cref="Director.OutlawRoads"/>): fired as a raid incident, but no band
        /// came at the town, so they are taken back off <see cref="raids"/> at the tally (round 5 blind review, rusher
        /// seed 101 and trader seed 99: "1 raid met" and "6 raids came" for robberies on the roads).</summary>
        private int robberies;

        /// <summary>The seat's mean mood when the season began, 0-1; -1 when not known (no seat, too few people, or a
        /// save made before it was kept), and the season's dispatch then says nothing of spirits.</summary>
        private float moodAtSeasonStart = -1f;

        /// <summary>The town's roster count when the season began (backlog 104), or null when there was no town to read:
        /// the season is then tallied off the chronicle, as before.</summary>
        private int[]? ledgerAtSeasonStart;

        private List<string> discoveries = new List<string>();

        /// <summary>What each of <see cref="discoveries"/> does, by index (<see cref="DiscoveryNote"/>).</summary>
        private List<DiscoveryNote> discoveryNotes = new List<DiscoveryNote>();
        private List<string> weather = new List<string>();
        private List<string> deadlyWeather = new List<string>();

        /// <summary>Weather whose cost nobody counts (a dry thunderstorm's fires): named, never said to have done no harm.</summary>
        private List<string> weatherSeen = new List<string>();

        /// <summary>Research finished this season that opened nothing on its own, by label.</summary>
        public IReadOnlyList<string> Discoveries => discoveries;

        /// <summary>What each of <see cref="Discoveries"/> does, in the same order.</summary>
        public IReadOnlyList<DiscoveryNote> DiscoveryNotes => discoveryNotes;

        /// <summary>Weather that ended this season without a letter of its own.</summary>
        public IReadOnlyList<string> Weather => weather;

        /// <summary>Weather that ended this season having killed some of our people, each with its dead.</summary>
        public IReadOnlyList<string> DeadlyWeather => deadlyWeather;

        /// <summary>Weather that ended this season whose harm is not counted (<see cref="NoteWeatherSeen"/>).</summary>
        public IReadOnlyList<string> WeatherSeen => weatherSeen;

        /// <summary>A project that opened nothing the town can use at once; it goes in this season's dispatch,
        /// claiming nothing about what it does.</summary>
        public void NoteDiscovery(string label) => NoteDiscovery(label, DiscoveryNote.None);

        /// <summary>A project that opened nothing the town can use at once, with what it does
        /// (<see cref="Research.ResearchFinishedLetter.NoteFor"/>): the dispatch says that and no more.</summary>
        public void NoteDiscovery(string label, DiscoveryNote note)
        {
            if (string.IsNullOrEmpty(label)) return;
            discoveries.Add(label);
            discoveryNotes.Add(note);
        }

        /// <summary>A spell of weather that ended and cost nothing worth its own letter ("a heat wave of 3 days").</summary>
        public void NoteWeather(string line)
        {
            if (!string.IsNullOrEmpty(line)) weather.Add(line);
        }

        /// <summary>A spell of weather whose harm nothing counts, so the dispatch names it and claims nothing about what it
        /// cost (backlog 128: "a dry thunderstorm, and it passed without lasting harm" on the day of a raid that wounded
        /// seven, handsoff-99 day 90, with nothing having looked at what the storm's fires burned).</summary>
        public void NoteWeatherSeen(string line)
        {
            if (!string.IsNullOrEmpty(line)) weatherSeen.Add(line);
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
                moodAtSeasonStart = SeatMood(target) ?? -1f;
                ledgerAtSeasonStart = LedgerNow();
                storyteller.yearReckoning.Begin(now);
                return;
            }

            Scan(storyteller.Chronicle, now);
            if (quadrum == lastQuadrum) return;
            // A season the town saw only the tail of is folded into the next rather than sent as a dispatch of its
            // own: founded two hours before the quarter turned, the first letter after the council was "Summer
            // dispatch, year 1: spirits rose over the season" (play harness, seed 7, 2027-01-01). Its tally rides on.
            if (now - seasonStartTick < MinDaysForDispatch * GenDate.TicksPerDay)
            {
                lastQuadrum = quadrum;
                return;
            }

            Season ended = SeasonOf(lastQuadrum, latitude);
            int[]? ledgerNow = LedgerNow();
            int raidsMet = Math.Max(0, raids - robberies);
            var tally = ledgerAtSeasonStart != null && ledgerNow != null
                ? TallyFromLedger(ledgerAtSeasonStart, ledgerNow, raidsMet)
                : new SeasonTally(births, storyteller.deaths.Total - deathsAtSeasonStart, newcomers, raidsMet);
            float? moodNow = SeatMood(target);
            string? spirits = moodAtSeasonStart >= 0f && moodNow.HasValue
                ? SpiritsText(moodAtSeasonStart, moodNow.Value, SeatCauses(target))
                : null;
            SendDispatch(ended, storyteller.yearReckoning.YearNumber, tally, spirits);
            storyteller.yearReckoning.AddSeason(tally, ended == Season.Winter, now);

            lastQuadrum = quadrum;
            seasonStartTick = now;
            deathsAtSeasonStart = storyteller.deaths.Total;
            moodAtSeasonStart = moodNow ?? -1f;
            ledgerAtSeasonStart = ledgerNow;
            births = newcomers = raids = robberies = 0;
            discoveries.Clear();
            discoveryNotes.Clear();
            weather.Clear();
            deadlyWeather.Clear();
            weatherSeen.Clear();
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
            // "Wanderer: a stranger passed through ... and did not stay" is a wanderer who did not settle: counting it
            // put a newcomer in the tally that never reached the head count (backlog 104).
            else if (head.StartsWith("Wanderer:", StringComparison.Ordinal) && head.IndexOf(" joins ", StringComparison.Ordinal) >= 0) newcomers++;
            else if (head.StartsWith(Quests.QuestPart_Refugees.ChroniclePrefix, StringComparison.Ordinal)) newcomers += RefugeesTakenIn(head);
            else if (Director.OutlawNightTheft.CountsAsRobbery(head)) robberies++;
            else if (IsRaid(head)) raids++;
        }

        /// <summary>How many refugees a "Refugees: 3 taken in at …" line settled; 0 for any other refugee line
        /// (round 4 militarist 101, day 170: the year counted 1 newcomer and left out the 3 refugees taken in).</summary>
        internal static int RefugeesTakenIn(string head)
        {
            string rest = head.Substring(Quests.QuestPart_Refugees.ChroniclePrefix.Length);
            int space = rest.IndexOf(' ');
            if (space <= 0 || !rest.Substring(space).StartsWith(" taken in", StringComparison.Ordinal)) return 0;
            return int.TryParse(rest.Substring(0, space), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : 0;
        }

        /// <summary>
        /// The roster count of every town the reckoning reads its people from (the settlements with a map, the same set
        /// <see cref="Research.EraConditionContext"/> counts), as born, newcomers, came home, died, taken captive, left;
        /// null with no such town. Births and arrivals are read off the roster, not the chronicle, so the season's tally
        /// and the head count are one list read two ways (backlog 104).
        /// </summary>
        private static int[]? LedgerNow()
        {
            List<World.Settlement> towns = Research.EraConditionContext.MeasuredSettlements();
            if (towns.Count == 0) return null;
            World.PopulationTotals t = World.PopulationTotals.Of(towns);
            return new[] { t.Born, t.Newcomers, t.CameHome, t.Died, t.TakenCaptive, t.Left };
        }

        private static SeasonTally TallyFromLedger(int[] start, int[] end, int raids) =>
            new SeasonTally(
                Math.Max(0, end[0] - start[0]), Math.Max(0, end[3] - start[3]), Math.Max(0, end[1] - start[1]), raids,
                Math.Max(0, end[2] - start[2]), Math.Max(0, end[4] - start[4]), Math.Max(0, end[5] - start[5]));

        /// <summary>Whether a chronicle headline is a fired raid: an incident whose worker is a raid's.</summary>
        public static bool IsRaid(string incidentDefName)
        {
            if (string.IsNullOrEmpty(incidentDefName) || incidentDefName.IndexOf(' ') >= 0) return false;
            IncidentDef? def = DefDatabase<IncidentDef>.GetNamedSilentFail(incidentDefName);
            return def != null && typeof(IncidentWorker_RaidEnemy).IsAssignableFrom(def.workerClass);
        }

        private Letter? SendDispatch(Season ended, int yearNumber, SeasonTally tally, string? spirits)
        {
            string? text = DispatchText(discoveries, weather, tally, deadlyWeather, discoveryNotes, spirits, weatherSeen);
            if (text == null) return null;
            string label = SeasonName(ended) + " dispatch, year " + yearNumber.ToString(CultureInfo.InvariantCulture);
            return Find.LetterStack?.ReceiveLetter(label, text, CalendarLetterDefOf.SeasonDispatch);
        }

        /// <summary>The dispatch's text, or null when the season held nothing to tell. Tally first, so a reader
        /// who stops after one line knows how the season went.</summary>
        public static string? DispatchText(IReadOnlyList<string> discoveries, IReadOnlyList<string> weather, SeasonTally tally,
            IReadOnlyList<string>? deadlyWeather = null, IReadOnlyList<DiscoveryNote>? notes = null, string? spirits = null,
            IReadOnlyList<string>? weatherSeen = null)
        {
            var parts = new List<string>();
            string? count = tally.Sentence();
            if (count != null) parts.Add(count);
            if (!string.IsNullOrEmpty(spirits)) parts.Add(spirits!);
            if (discoveries.Count > 0) parts.Add(DiscoveriesText(discoveries, notes));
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
            // Weather whose cost is not counted is named and nothing more is claimed for it.
            if (weatherSeen != null && weatherSeen.Count > 0)
            {
                parts.Add((deadly || weather.Count > 0 ? "There was also " : "The weather brought ") + ListOf(weatherSeen, 4) + ".");
            }
            if (parts.Count == 0) return null;
            return string.Join(" ", parts);
        }

        /// <summary>How far the seat's mean mood must move over a season, 0-1, before the dispatch tells of it. Not
        /// sourced: a tenth of the bar is about one strong thought (a -10 memory) on everyone, the size a reader of
        /// the round 4 logs noticed with nothing told (builder seed 101, 0.69 to 0.52 over 140 days, no letter).
        /// Pinned by <c>SeasonDispatchSpiritsTests</c>.</summary>
        public const float SpiritsShift = 0.10f;

        /// <summary>How many causes a falling season names.</summary>
        public const int SpiritsCausesNamed = 2;

        /// <summary>
        /// "Spirits fell over the season, from 69% to 52%. What weighs on most of them is sleeping in the cold (-6
        /// each, on 30 people), then ate without a table (-3 each, on 22)." Or "Spirits rose over the season, from 52%
        /// to 66%." Null when mood moved less than <see cref="SpiritsShift"/>. A falling town is told what is doing it,
        /// read the way the grievance letter reads it (<see cref="God.EdictReview.CausesAcross"/>), because a parish
        /// that grows sullen grumbles about something: the grievance letter waits for a third of the town to be at
        /// breaking point, and this is the warning before it.
        /// </summary>
        public static string? SpiritsText(float start, float end, IReadOnlyList<God.EdictReview.Cause>? causes)
        {
            if (end <= start - SpiritsShift)
            {
                string text = "Spirits fell over the season, from " + Pct(start) + " to " + Pct(end) + ".";
                if (causes == null || causes.Count == 0) return text;
                var named = new List<string>();
                for (int i = 0; i < causes.Count && i < SpiritsCausesNamed; i++)
                {
                    God.EdictReview.Cause c = causes[i];
                    named.Add(Uncap(c.Label) + " (" + Signed(c.CostEach) + " each, on " + c.People.ToString(CultureInfo.InvariantCulture)
                        + (c.People == 1 ? " person" : " people") + ")");
                }
                return text + " What weighs on them most is " + string.Join(", then ", named) + ".";
            }
            if (end >= start + SpiritsShift) return "Spirits rose over the season, from " + Pct(start) + " to " + Pct(end) + ".";
            return null;
        }

        /// <summary>A thought's label as it reads mid-sentence: "Slept in the cold" becomes "slept in the cold", while
        /// a label that opens with a name or an initialism keeps its capital.</summary>
        internal static string Uncap(string label) =>
            label.Length > 1 && char.IsUpper(label[0]) && char.IsLower(label[1])
                ? char.ToLowerInvariant(label[0]) + label.Substring(1)
                : label;

        private static string Pct(float v) =>
            Math.Round(v * 100f).ToString("0", CultureInfo.InvariantCulture) + "%";

        private static string Signed(float v) =>
            Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>The people of the seat whose mood counts toward a town's spirits (<see cref="God.EdictReview.Counts"/>),
        /// or null with no seat or fewer than <see cref="God.EdictReview.GrievanceMinPeople"/>.</summary>
        private static List<Pawns.Pawn>? SeatPeople(IIncidentTarget? target)
        {
            if (!(target is CivilizationTarget civ) || civ.Seat == null) return null;
            var people = new List<Pawns.Pawn>();
            foreach (Pawns.Pawn p in civ.Seat.Citizens)
            {
                if (God.EdictReview.Counts(p)) people.Add(p);
            }
            return people.Count >= God.EdictReview.GrievanceMinPeople ? people : null;
        }

        /// <summary>The seat's mean mood now, 0-1, or null when <see cref="SeatPeople"/> has nobody to read.</summary>
        public static float? SeatMood(IIncidentTarget? target)
        {
            List<Pawns.Pawn>? people = SeatPeople(target);
            if (people == null) return null;
            float sum = 0f;
            foreach (Pawns.Pawn p in people) sum += p.needs!.mood!.CurLevelPercentage;
            return sum / people.Count;
        }

        private static List<God.EdictReview.Cause>? SeatCauses(IIncidentTarget? target)
        {
            List<Pawns.Pawn>? people = SeatPeople(target);
            return people == null ? null : God.EdictReview.CausesAcross(people);
        }

        /// <summary>
        /// The season's learning, saying of each project only what it does (<see cref="DiscoveryNote"/>):
        /// "The scholars worked out Hunting and Storytelling, which counted toward the learning of the Sticks and
        /// stones age." A project is said to be a step toward something only when it names that thing itself and the
        /// thing still waited on other learning when it finished; one that opens nothing ever is said to open nothing,
        /// with no "yet"; one whose note is not known is named and nothing more. What a step or an age's learning
        /// was is told in the past, because the season may have moved past it by the time the dispatch is read (the
        /// age's learning completed, the thing opened by a later project, each with its own letter). The old line promised every one of them a later
        /// unlock ("opens nothing new to build or make yet"), and most never had one (backlog 124).
        /// </summary>
        public static string DiscoveriesText(IReadOnlyList<string> discoveries, IReadOnlyList<DiscoveryNote>? notes)
        {
            var steps = new List<string>();
            var stepThings = new List<string>();
            var stepWorks = new List<string>();
            var ages = new List<string>();
            var byAge = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var nothing = new List<string>();
            var brings = new List<string>();
            int unknown = 0;
            for (int i = 0; i < discoveries.Count; i++)
            {
                DiscoveryNote note = notes != null && i < notes.Count ? notes[i] : DiscoveryNote.None;
                string name = discoveries[i];
                switch (note.Kind)
                {
                    case DiscoveryKind.Step:
                        steps.Add(name);
                        foreach (string t in note.Things) if (!stepThings.Contains(t)) stepThings.Add(t);
                        foreach (string w in note.Works) if (!stepWorks.Contains(w)) stepWorks.Add(w);
                        break;
                    case DiscoveryKind.Age when note.Detail.Length > 0:
                        if (!byAge.TryGetValue(note.Detail, out List<string>? names))
                        {
                            names = new List<string>();
                            byAge[note.Detail] = names;
                            ages.Add(note.Detail);
                        }
                        names.Add(name);
                        break;
                    case DiscoveryKind.Nothing:
                        nothing.Add(name);
                        break;
                    case DiscoveryKind.Effect when note.Detail.Length > 0:
                        brings.Add(name + " gave the town " + note.Detail);
                        break;
                    default:
                        unknown++;
                        break;
                }
            }

            string lead = "The scholars worked out " + ListOf(discoveries, 4);
            bool oneKind = unknown == 0 && brings.Count == 0
                && (steps.Count == discoveries.Count || nothing.Count == discoveries.Count
                    || (ages.Count == 1 && byAge[ages[0]].Count == discoveries.Count));
            if (oneKind)
            {
                int n = discoveries.Count;
                if (steps.Count == n) return lead + (n == 1 ? ", a step toward " : ", steps toward ") + Targets(stepThings, stepWorks) + ".";
                if (nothing.Count == n) return lead + (n == 1 ? ", which opens nothing new to build or make." : ", none of which opens anything new to build or make.");
                return lead + ", which counted toward the learning of the " + ages[0] + ".";
            }

            var sentences = new List<string> { lead + "." };
            if (steps.Count > 0)
            {
                sentences.Add(ListOf(steps, 3) + (steps.Count == 1 ? " was a step toward " : " were steps toward ")
                    + Targets(stepThings, stepWorks) + ".");
            }
            if (ages.Count > 0)
            {
                var clauses = new List<string>(ages.Count);
                for (int i = 0; i < ages.Count; i++)
                {
                    List<string> names = byAge[ages[i]];
                    clauses.Add(ListOf(names, 3) + " counted toward the learning of the " + ages[i]);
                }
                sentences.Add(string.Join("; ", clauses) + ".");
            }
            for (int i = 0; i < brings.Count; i++) sentences.Add(brings[i] + ".");
            if (nothing.Count > 0)
            {
                sentences.Add(ListOf(nothing, 3) + (nothing.Count == 1 ? " opens" : " open") + " nothing new to build or make.");
            }
            return string.Join(" ", sentences);
        }

        /// <summary>"the kiln and loom", "new work (tailor a shirt)". Told in the past ("was a step toward"), as
        /// every line of the dispatch is: a thing the step went toward may have opened later in the same season, with
        /// its own letter, and a present-tense "still waits on more learning" would then be false by the time the
        /// dispatch is read.</summary>
        private static string Targets(List<string> things, List<string> works)
        {
            var bits = new List<string>(2);
            if (things.Count > 0) bits.Add("the " + ListOf(things, 3));
            if (works.Count > 0) bits.Add("new work (" + ListOf(works, 2) + ")");
            return string.Join(" and ", bits);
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
            Scribe_Values.Look(ref robberies, "robberies");
            Scribe_Values.Look(ref moodAtSeasonStart, "moodAtSeasonStart", -1f);
            List<int>? ledger = ledgerAtSeasonStart != null ? new List<int>(ledgerAtSeasonStart) : null;
            Scribe_Collections.Look(ref ledger, "ledgerAtSeasonStart", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars) ledgerAtSeasonStart = ledger != null && ledger.Count == 6 ? ledger.ToArray() : null;
            List<string>? d = discoveries;
            Scribe_Collections.Look(ref d, "discoveries", LookMode.Value);
            discoveries = d ?? new List<string>();
            // What each discovery does, as two lists by index. Absent from a save made before they were kept: every
            // discovery is then named and nothing is claimed about it.
            List<string>? kinds = Scribe.mode == LoadSaveMode.Saving ? discoveryNotes.ConvertAll(n => n.KindKey) : null;
            List<string>? details = Scribe.mode == LoadSaveMode.Saving ? discoveryNotes.ConvertAll(n => n.Detail) : null;
            Scribe_Collections.Look(ref kinds, "discoveryKinds", LookMode.Value);
            Scribe_Collections.Look(ref details, "discoveryDetails", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                discoveryNotes = new List<DiscoveryNote>(discoveries.Count);
                for (int i = 0; i < discoveries.Count; i++)
                {
                    string? kind = kinds != null && i < kinds.Count ? kinds[i] : null;
                    string? detail = details != null && i < details.Count ? details[i] : null;
                    discoveryNotes.Add(DiscoveryNote.FromSaved(kind, detail));
                }
            }
            List<string>? w = weather;
            Scribe_Collections.Look(ref w, "weather", LookMode.Value);
            weather = w ?? new List<string>();
            List<string>? dw = deadlyWeather;
            Scribe_Collections.Look(ref dw, "deadlyWeather", LookMode.Value);
            deadlyWeather = dw ?? new List<string>();
            List<string>? ws = weatherSeen;
            Scribe_Collections.Look(ref ws, "weatherSeen", LookMode.Value);
            weatherSeen = ws ?? new List<string>();
        }
    }

    /// <summary>One season's count, read off the town's roster count (<see cref="World.PopulationLedger"/>), or, with no
    /// town to read, off the chronicle and the death ledger.</summary>
    public readonly struct SeasonTally
    {
        public SeasonTally(int births, int deaths, int newcomers, int raids)
            : this(births, deaths, newcomers, raids, 0, 0, 0)
        {
        }

        public SeasonTally(int births, int deaths, int newcomers, int raids, int cameHome, int takenCaptive, int left)
        {
            Births = births;
            Deaths = deaths;
            Newcomers = newcomers;
            Raids = raids;
            CameHome = cameHome;
            TakenCaptive = takenCaptive;
            Left = left;
        }

        public int Births { get; }
        public int Deaths { get; }
        public int Newcomers { get; }
        public int Raids { get; }

        /// <summary>Our own people back on the roster: a captive come home.</summary>
        public int CameHome { get; }

        /// <summary>Our people carried off by another people.</summary>
        public int TakenCaptive { get; }

        /// <summary>Our people who left alive by any other way.</summary>
        public int Left { get; }

        /// <summary>Head count moved by this tally: arrivals less deaths and departures.</summary>
        public int NetPeople => Births + Newcomers + CameHome - Deaths - TakenCaptive - Left;

        public bool IsEmpty => Births == 0 && Deaths == 0 && Newcomers == 0 && Raids == 0 && CameHome == 0 && TakenCaptive == 0 && Left == 0;

        /// <summary>"3 born, 1 died, 2 newcomers settled, 1 came home, 1 taken captive, 1 raid met.", or null when nothing
        /// happened. Every way a person comes or goes is named, so the people a reckoning says it ends with can be worked
        /// out from the one it began with (backlog 104).</summary>
        public string? Sentence()
        {
            if (IsEmpty) return null;
            var bits = new List<string>();
            if (Births > 0) bits.Add(N(Births) + " born");
            if (Deaths > 0) bits.Add(N(Deaths) + " died");
            if (Newcomers > 0) bits.Add(N(Newcomers) + (Newcomers == 1 ? " newcomer settled" : " newcomers settled"));
            if (CameHome > 0) bits.Add(N(CameHome) + " came home");
            if (TakenCaptive > 0) bits.Add(N(TakenCaptive) + " taken captive");
            if (Left > 0) bits.Add(N(Left) + " left");
            if (Raids > 0) bits.Add(N(Raids) + (Raids == 1 ? " raid met" : " raids met"));
            string s = SeasonDispatch.ListOf(bits, bits.Count);
            return char.ToUpperInvariant(s[0]) + s.Substring(1) + ".";
        }

        private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
