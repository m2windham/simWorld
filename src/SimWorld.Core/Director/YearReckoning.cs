using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// The winter count: one letter at the end of each year that names the year after the thing it will be
    /// remembered for, then gives its tally against the year before: people, born, died, newcomers, raids,
    /// what the scholars learned, food in store, and where the age stands (simWorld's own).
    ///
    /// <para/><b>Real-life analogue:</b> the Lakota winter counts, which named each year by one image of its
    /// most memorable event ("the winter the stars fell"), and the Anglo-Saxon Chronicle's one annal a year.
    /// A year closes after winter, the way the count was kept, so it ends at the seat's own winter's end and a
    /// southern seat's year turns half a year from a northern one's.
    ///
    /// <para/><b>Which moment names the year.</b> The year's own <see cref="MomentCurator"/> moments, ranked by
    /// what a people would remember first (<see cref="Score"/>): a day of many deaths, then a new age, war,
    /// the heaviest blow, a named death, and lastly the first of some ordinary thing. A year with no moment is
    /// named by its losses or its raids, or called a quiet year. The ranking is judgement, pinned by tests on
    /// order rather than on the numbers.
    ///
    /// <para/>Fed by <see cref="SeasonDispatch"/> (one tally per season) and by
    /// <see cref="ResearchFinishedLetter"/> (each discovery); reads population, food and the age itself at the
    /// close. A first year shorter than half a year (a game opened in late winter) is carried into the next.
    /// </summary>
    public sealed class YearReckoning : IExposable
    {
        /// <summary>A year must have run this long to be reckoned alone; a shorter one joins the next. Half a year, less
        /// the day the dispatch may take to first tick: a town founded as autumn opens has seen two full seasons by its
        /// first winter's end, and carrying that into the next made a first "year" of 90 days whose dispatches said
        /// "Autumn, year 1" twice (round 6 blind review, rusher seed 101, days 15 and 75).</summary>
        public const int MinYearTicks = GenDate.TicksPerYear / 2 - GenDate.TicksPerDay;

        private bool begun;
        private int yearNumber = 1;
        private int yearStartTick;

        private int births;
        private int deaths;
        private int newcomers;
        private int raids;
        private int cameHome;
        private int takenCaptive;
        private int left;
        private int discoveryCount;
        private List<string> notableDiscoveries = new List<string>();

        /// <summary>Population and days of food when the year began; -1 when unknown.</summary>
        private int peopleAtStart = -1;
        private float foodDaysAtStart = -1f;
        private string eraAtStart = "";

        /// <summary>Most of our people going hungry on any day of the year (<see cref="NoteHunger"/>), and deaths of hunger
        /// on the ledger when it began (-1 unknown, read as none since) (backlog 126).</summary>
        private int mostHungry;
        private int hungerDeathsAtStart = -1;

        /// <summary>Which year of the settlement is running, counted from 1.</summary>
        public int YearNumber => yearNumber;

        public int YearStartTick => yearStartTick;

        /// <summary>Takes the founding readings. Called once, by the dispatch's first tick.</summary>
        public void Begin(int now)
        {
            if (begun) return;
            begun = true;
            yearStartTick = now;
            TakeReadings();
        }

        /// <summary>The day's count of our people going hungry (<see cref="Economy.FoodForecast.Tick"/>): the year keeps
        /// its worst.</summary>
        public void NoteHunger(int hungry)
        {
            if (hungry > mostHungry) mostHungry = hungry;
        }

        /// <summary>One research project finished; <paramref name="notable"/> when it opened something.</summary>
        public void NoteDiscovery(string label, bool notable)
        {
            discoveryCount++;
            if (notable && !string.IsNullOrEmpty(label)) notableDiscoveries.Add(label);
        }

        /// <summary>A season's tally; closes the year when <paramref name="winterEnded"/>.</summary>
        public void AddSeason(SeasonTally tally, bool winterEnded, int now)
        {
            if (!begun) Begin(now);
            births += tally.Births;
            deaths += tally.Deaths;
            newcomers += tally.Newcomers;
            raids += tally.Raids;
            cameHome += tally.CameHome;
            takenCaptive += tally.TakenCaptive;
            left += tally.Left;
            if (!winterEnded) return;
            if (now - yearStartTick < MinYearTicks) return;
            Close(now);
        }

        private void Close(int now)
        {
            Readings end = Readings.Now();
            int starved = Starved();
            string name = NameOfYear(Find.Storyteller.Moments, yearStartTick, now, deaths, raids, starved, mostHungry,
                end.People, end.FoodDays);
            string label = "Year " + N(yearNumber) + ": " + name;
            string text = Text(end);
            // No chronicle line of its own: the curator would mark the first as a moment, and a quiet next
            // year would be named after the reckoning that closed this one.
            Find.LetterStack?.ReceiveLetter(label, text, CalendarLetterDefOf.YearReckoning);

            yearNumber++;
            yearStartTick = now;
            births = deaths = newcomers = raids = discoveryCount = 0;
            cameHome = takenCaptive = left = 0;
            notableDiscoveries.Clear();
            mostHungry = 0;
            hungerDeathsAtStart = Economy.FoodForecast.HungerDeaths();
            peopleAtStart = end.People;
            foodDaysAtStart = end.FoodDays;
            eraAtStart = end.Era;
        }

        private void TakeReadings()
        {
            Readings r = Readings.Now();
            hungerDeathsAtStart = Economy.FoodForecast.HungerDeaths();
            peopleAtStart = r.People;
            foodDaysAtStart = r.FoodDays;
            eraAtStart = r.Era;
        }

        private string Text(Readings end)
        {
            var parts = new List<string>();

            string people = "Year " + N(yearNumber) + " ends with " + N(end.People) + (end.People == 1 ? " person" : " people");
            if (peopleAtStart >= 0 && peopleAtStart != end.People)
            {
                people += (end.People > peopleAtStart ? ", up from " : ", down from ") + N(peopleAtStart);
            }
            var counts = new SeasonTally(births, deaths, newcomers, 0, cameHome, takenCaptive, left).Sentence();
            people += counts != null ? " (" + counts.TrimEnd('.').ToLowerInvariant() + ")." : ".";
            parts.Add(people);

            parts.Add(raids == 0 ? "No raiders came." : N(raids) + (raids == 1 ? " raid came." : " raids came."));

            string? hunger = HungerSentence(Starved(), mostHungry);
            if (hunger != null) parts.Add(hunger);

            if (discoveryCount > 0)
            {
                string learned = "The scholars learned " + N(discoveryCount) + (discoveryCount == 1 ? " thing" : " things");
                if (notableDiscoveries.Count > 0) learned += ", among them " + SeasonDispatch.ListOf(notableDiscoveries, 3);
                parts.Add(learned + ".");
            }

            if (end.FoodDays >= 0f)
            {
                string food = "Food in store: " + Days(end.FoodDays);
                // Not in the founding year: there was no town a year ago, and its stores were read before the band had
                // unpacked ("Food in store: 25 days, against 0 days a year ago", every year 1).
                if (foodDaysAtStart >= 0f && yearNumber > 1) food += ", against " + Days(foodDaysAtStart) + " a year ago";
                parts.Add(food + ".");
            }

            if (end.Era.Length > 0)
            {
                string age = end.Era != eraAtStart && eraAtStart.Length > 0
                    ? "The " + AgeName(end.Era) + " began this year"
                    : "Still in the " + AgeName(end.Era);
                age += ", " + N((int)Math.Round(end.EraProgress * 100f)) + "% of its learning done.";
                parts.Add(age);
            }
            return string.Join(" ", parts);
        }

        /// <summary>Our people dead of hunger since the year began.</summary>
        private int Starved() => hungerDeathsAtStart < 0 ? 0 : Math.Max(0, Economy.FoodForecast.HungerDeaths() - hungerDeathsAtStart);

        /// <summary>"Hunger: at the worst 30 of our people went hungry, and 7 starved to death.", or null in a year
        /// nobody went hungry.</summary>
        public static string? HungerSentence(int starved, int mostHungry)
        {
            if (starved <= 0 && mostHungry <= 0) return null;
            string s = "Hunger: ";
            if (mostHungry > 0) s += "at the worst " + N(mostHungry) + (mostHungry == 1 ? " of our people went hungry" : " of our people went hungry");
            if (starved > 0) s += (mostHungry > 0 ? ", and " : "") + (starved == 1 ? "one starved to death" : N(starved) + " starved to death");
            return s + ".";
        }

        /// <summary>A year in which this many of the people went hungry at once is remembered for it: a fifth of them,
        /// and never fewer than three. Judgement; a test pins only that a famine outranks the first of an ordinary thing
        /// and that one hungry child does not name a year.</summary>
        public static bool HungryYear(int mostHungry, int people) =>
            mostHungry >= Math.Max(3, (int)Math.Ceiling(0.2f * Math.Max(0, people)));

        private static string Days(float days) =>
            days.ToString("0", CultureInfo.InvariantCulture) + (Math.Round(days) == 1 ? " day" : " days");

        private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The year's name: "the year 4 died in one day", "the year the Bronze age began", "the year 7 starved", or, with
        /// no moment, by its losses, its raids, its want, or "a quiet year" (backlog 126).
        ///
        /// <para/><b>Quiet means quiet.</b> "Year 10: a quiet year" was written over a year that ended with the stores at
        /// nothing and thirty of forty-five people starving (hands-off seed 99). A winter count names a year of hunger
        /// by its hunger ("the winter they ate the horses"): people starving to death outranks every moment but a day of
        /// many deaths, a hungry year outranks a single named death and every ordinary first, and a year is quiet only
        /// with no raid, no death, nobody hungry and something in store at its end.
        /// </summary>
        public static string NameOfYear(IReadOnlyList<ChronicleEntry> moments, int fromTick, int toTick, int deaths, int raids,
            int starved = 0, int mostHungry = 0, int people = 0, float foodDaysAtEnd = -1f)
        {
            int hungerScore = starved >= 2 ? 950 : HungryYear(mostHungry, people) || starved == 1 ? 650 : int.MinValue;
            string hungerName = starved >= 2 ? "the year " + N(starved) + " starved" : "the hungry year";
            ChronicleEntry? best = null;
            int bestScore = int.MinValue;
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.tick < fromTick || m.tick >= toTick) continue;
                if (Phrase(m) == null) continue;
                int score = Score(m);
                if (score > bestScore)
                {
                    best = m;
                    bestScore = score;
                }
            }
            if (hungerScore > bestScore) return hungerName;
            if (best != null && MomentCurator.CategoryForFreeform(best.incidentDefName) == "Era reached")
            {
                // Every age opened in the year is named (round 4 review, hands-off seed 99: Bronze opened on day 253 and
                // Classical on 296, and year 5 was "the year the Bronze age began" for a town already Classical; round 5,
                // militarist seed 101: year 1 named Agrarian and Classical and left out Bronze, opened between them).
                var opened = new List<ChronicleEntry>();
                for (int i = 0; i < moments.Count; i++)
                {
                    ChronicleEntry m = moments[i];
                    if (m.tick < fromTick || m.tick >= toTick || m.deathCause != null) continue;
                    if (MomentCurator.CategoryForFreeform(m.incidentDefName) == "Era reached") opened.Add(m);
                }
                opened.Sort((a, b) => a.tick.CompareTo(b.tick));
                if (opened.Count >= 2)
                {
                    var names = new List<string>();
                    for (int i = 0; i < opened.Count - 1; i++)
                        names.Add(EraOf(opened[i]).Replace(" age", "", StringComparison.OrdinalIgnoreCase));
                    string lastName = AgeName(EraOf(opened[opened.Count - 1])).Replace(" age", " ages", StringComparison.OrdinalIgnoreCase);
                    return "the year the " + string.Join(", ", names) + " and " + lastName + " began";
                }
            }
            // An ordinary first (a wedding, a birth, a treaty) does not name a year that buried two or met two raids: a
            // winter count remembers the losses and the fighting before the first wedding (chaotic-99 year 3: "the year of
            // the first wedding" over a declared war and two raids).
            if (best != null && (bestScore >= OrdinaryFirstScoreBelow || (deaths < 2 && raids < 2))) return Phrase(best)!;
            if (deaths >= 2) return "the year we lost " + N(deaths);
            if (raids >= 2) return "the year of " + N(raids) + " raids";
            if (mostHungry > 0) return "the hungry year";
            if (raids == 1) return "the year raiders came";
            if (deaths == 1) return "the year we lost one";
            if (foodDaysAtEnd >= 0f && foodDaysAtEnd < 1f) return "a lean year";
            return "a quiet year";
        }

        /// <summary>Moments scoring under this are ordinary firsts (<see cref="Score"/>: 300 for an incident, 200 for any
        /// other line), which give way to a year's losses or raids.</summary>
        public const int OrdinaryFirstScoreBelow = 500;

        /// <summary>How strongly a moment would be remembered: a day of many deaths first, then a new age, war,
        /// the heaviest blow, a named death, then any other first. Judgement; tests pin the order.</summary>
        public static int Score(ChronicleEntry m)
        {
            if (m.deathCause != null) return 600;
            string category = MomentCurator.CategoryForFreeform(m.incidentDefName);
            switch (category)
            {
                case MomentCurator.WorstDayCategory: return 1000 + (int)m.points;
                case "Era reached": return 900;
                case "War declared": return 800;
                case MomentCurator.HeaviestBlowCategory: return 700;
            }
            IncidentDef? incident = IncidentFor(m.incidentDefName);
            if (incident != null) return incident.category?.defName == "ThreatBig" ? 500 : 300;
            return 200;
        }

        /// <summary>A moment as the end of "the year …", or null for a line no year can be named by.</summary>
        public static string? Phrase(ChronicleEntry m)
        {
            string text = m.incidentDefName ?? "";
            if (m.deathCause != null)
            {
                string who = m.targetLabel ?? "";
                int paren = who.IndexOf(" (", StringComparison.Ordinal);
                if (paren > 0) who = who.Substring(0, paren);
                return "the year " + (who.Length > 0 ? who : "one of us") + " died";
            }
            string category = MomentCurator.CategoryForFreeform(text);
            string rest = AfterColon(text);
            switch (category)
            {
                case MomentCurator.WorstDayCategory:
                    return "the year " + N((int)m.points) + " died in one day";
                case "Era reached":
                    return "the year the " + AgeName(EraOf(m)) + " began";
                case "War declared":
                    // The line carries who declared it after a dash ("Bone Horde vs Red Tribe — Declared by the
                    // player"): a chronicle note, not part of a year's name (backlog 133, chaotic-99 day 60).
                    return "the year of war between " + BeforeDash(rest).Replace(" vs ", " and ");
                case MomentCurator.HeaviestBlowCategory:
                    return "the year " + rest;
            }
            IncidentDef? incident = IncidentFor(text);
            if (incident != null)
            {
                string label = string.IsNullOrEmpty(incident.label) ? incident.defName : incident.label!;
                return "the year of the first " + label.ToLowerInvariant();
            }
            if (TitleByCategory.TryGetValue(BeforeDash(category), out string? titled)) return titled;
            // A line written as a sentence rather than as "Kind: detail". "The town begins to rebuild in the forms of
            // Medieval: …" made "the year of the first the town begins to rebuild in the forms of medieval" (round 4
            // review, builder seed 99, day 300). Lines a year should still be named by are listed by their opening;
            // any other sentence is passed over and the year is named by its next moment.
            for (int i = 0; i < TitleByOpening.Length; i++)
            {
                (string opening, string holds, string title) = TitleByOpening[i];
                if (text.StartsWith(opening, StringComparison.Ordinal) && text.Contains(holds, StringComparison.Ordinal)) return title;
            }
            string kind = BeforeDash(category);
            if (kind.StartsWith("The ", StringComparison.Ordinal) || kind.Split(' ').Length > 5) return null;
            return "the year of the first " + FirstOf(BeforeDash(category));
        }

        /// <summary>Year names for chronicle lines written as a sentence, by how the sentence opens.</summary>
        private static readonly (string opening, string holds, string title)[] TitleByOpening =
        {
            ("The town begins to rebuild", "", "the year the town began to rebuild"),
            ("The last ", " pulled down", "the year the old houses came down"),
        };

        /// <summary>
        /// Year names for the chronicle's own kinds that do not read as "the year of the first …" (backlog 133):
        /// "Stalled" made "the year of the first stalled" (chaotic-101 day 170), and a kind named by what happened
        /// ("Camp abandoned", "Food short") reads the same way. Each says what a town would call that year.
        /// Kinds named by a plain noun ("Birth", "Wedding", "Raid") keep the general form.
        /// </summary>
        private static readonly Dictionary<string, string> TitleByCategory = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Stalled"] = "the year the age stalled",
            ["Food short"] = "the year the stores ran low",
            ["Hand to mouth"] = "the year the town lived hand to mouth",
            ["Hunger"] = "the year of hunger",
            ["Recovery"] = "the year the stores recovered",
            ["Harvest home, a thin one"] = "the year of a thin harvest",
            ["Stillborn"] = "the year of the first stillbirth",
            ["Last founder"] = "the year the last founder died",
            ["Captive died"] = "the year a captive died",
            ["Camp abandoned"] = "the year a camp was abandoned",
            ["Alliance broken"] = "the year an alliance broke",
            ["Raid ended"] = "the year of the first raid",
            ["Raiders settled"] = "the year the raiders settled as neighbours",
            ["War out of reach"] = "the year a war could not reach us",
            ["War party sighted"] = "the year a war party was sighted",
            ["War party turned back"] = "the year a war party turned back",
            ["Path chosen"] = "the year a path was chosen",
            ["Path confirmed"] = "the year a path was chosen",
            ["Edict resumed"] = "the year an edict was taken up again",
            ["Edict suspended"] = "the year an edict was set aside",
            ["Edict ran its course"] = "the year an edict ran its course",
            ["Lay down arms"] = "the year we laid down arms",
            ["Civilization emerged"] = "the year a new people rose",
            ["A new age"] = "the year a new age opened",
            ["Age opened"] = "the year a new age opened",
            ["Renown"] = "the year of renown",
            ["Rivals"] = "the year our rivals moved ahead",
            ["Comeback"] = "the year of the comeback",
        };

        /// <summary>The text before a " — " aside, trimmed; the whole text when there is none.</summary>
        private static string BeforeDash(string text)
        {
            int dash = text.IndexOf(" \u2014 ", StringComparison.Ordinal);
            if (dash < 0) dash = text.IndexOf(" - ", StringComparison.Ordinal);
            return (dash >= 0 ? text.Substring(0, dash) : text).Trim();
        }

        /// <summary>"Bronze age" stays itself; "Agrarian" reads "Agrarian age".</summary>
        /// <summary>The era an "Era reached" moment names, as its chronicle line wrote it.</summary>
        private static string EraOf(ChronicleEntry m)
        {
            string rest = AfterColon(m.incidentDefName ?? "");
            int comma = rest.IndexOf(',');
            return (comma >= 0 ? rest.Substring(0, comma) : rest).Trim().TrimEnd('.');
        }

        public static string AgeName(string era)
        {
            string e = era.Trim();
            return e.EndsWith(" age", StringComparison.OrdinalIgnoreCase) ? e : e + " age";
        }

        private static string FirstOf(string category)
        {
            string c = category.ToLowerInvariant();
            int comma = c.IndexOf(',');
            if (comma > 0) c = c.Substring(0, comma).Trim();
            foreach (string verb in new[] { " issued", " signed", " declared", " offered", " reached" })
            {
                if (c.EndsWith(verb, StringComparison.Ordinal)) return c.Substring(0, c.Length - verb.Length);
            }
            // Any other kind named "noun + what happened to it" ("Treaty broken"): the noun alone, so a kind added
            // later without an entry in TitleByCategory still reads "the year of the first treaty".
            int space = c.LastIndexOf(' ');
            if (space > 0)
            {
                string last = c.Substring(space + 1);
                if (last.EndsWith("ed", StringComparison.Ordinal) || last == "broken" || last == "chosen" || last == "taken" || last == "given")
                {
                    return c.Substring(0, space);
                }
            }
            return c;
        }

        private static string AfterColon(string text)
        {
            int colon = text.IndexOf(':');
            string rest = colon >= 0 ? text.Substring(colon + 1) : text;
            return rest.Trim().TrimEnd('.');
        }

        private static IncidentDef? IncidentFor(string defName)
        {
            if (string.IsNullOrEmpty(defName) || defName.IndexOf(' ') >= 0 || defName.IndexOf(':') >= 0) return null;
            return DefDatabase<IncidentDef>.GetNamedSilentFail(defName);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref begun, "begun");
            Scribe_Values.Look(ref yearNumber, "yearNumber", 1);
            Scribe_Values.Look(ref yearStartTick, "yearStartTick");
            Scribe_Values.Look(ref births, "births");
            Scribe_Values.Look(ref deaths, "deaths");
            Scribe_Values.Look(ref newcomers, "newcomers");
            Scribe_Values.Look(ref raids, "raids");
            Scribe_Values.Look(ref cameHome, "cameHome");
            Scribe_Values.Look(ref takenCaptive, "takenCaptive");
            Scribe_Values.Look(ref left, "left");
            Scribe_Values.Look(ref discoveryCount, "discoveryCount");
            List<string>? notable = notableDiscoveries;
            Scribe_Collections.Look(ref notable, "notableDiscoveries", LookMode.Value);
            notableDiscoveries = notable ?? new List<string>();
            Scribe_Values.Look(ref peopleAtStart, "peopleAtStart", -1);
            Scribe_Values.Look(ref foodDaysAtStart, "foodDaysAtStart", -1f);
            Scribe_Values.Look(ref eraAtStart, "eraAtStart", "");
            Scribe_Values.Look(ref mostHungry, "mostHungry");
            Scribe_Values.Look(ref hungerDeathsAtStart, "hungerDeathsAtStart", -1);
            eraAtStart ??= "";
        }

        /// <summary>The readings a year opens and closes on.</summary>
        private readonly struct Readings
        {
            private Readings(int people, float foodDays, string era, float eraProgress)
            {
                People = people;
                FoodDays = foodDays;
                Era = era;
                EraProgress = eraProgress;
            }

            public int People { get; }
            public float FoodDays { get; }
            public string Era { get; }
            public float EraProgress { get; }

            public static Readings Now()
            {
                int people = StorytellerPawnEvents.LivingMemberCount();
                float foodDays = -1f;
                EraConditionContext context = EraConditionContext.Now();
                if (context.Measurable)
                {
                    people = context.Citizens;
                    if (context.Citizens > 0)
                    {
                        foodDays = context.StoredNutrition
                            / (context.Citizens * Needs.Need_Food.BaseFoodFallPerTick * GenDate.TicksPerDay);
                    }
                }
                EraDef? era = Find.ResearchManager?.CurrentEra;
                string eraName = era == null ? "" : era.label != null ? era.LabelCap : era.defName;
                return new Readings(people, foodDays, eraName, era?.Progress ?? 0f);
            }
        }
    }
}
