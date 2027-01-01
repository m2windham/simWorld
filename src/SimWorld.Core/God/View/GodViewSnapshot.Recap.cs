using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.God.View
{
    public sealed partial class GodViewSnapshot
    {
        /// <summary>The most moments a recap shows, the founding and the end aside. A screen's worth: enough for a
        /// story, few enough that each one is read. A display number, not sourced.</summary>
        public const int MaxRecapHighlights = 16;

        /// <summary>The most moments one age shows, the founding and the end aside, so one long violent age does not
        /// crowd out the rest of the story.</summary>
        public const int MaxRecapHighlightsPerAge = 4;

        /// <summary>How far back from a town's fall the deaths are read for what took the last of its people: a
        /// month. The deaths that emptied the town, not the ones it recovered from years before.</summary>
        public const int LossCauseWindowDays = 30;

        private RunRecap? recap;
        private EndingOption? ending;

        /// <summary>
        /// The story of the run: the end screen when the town is lost or the player has ended its story, the story
        /// so far otherwise (<see cref="RunRecap.Outcome"/> says which). Built the first time it is read and kept on
        /// this snapshot. Null before a town is founded.
        ///
        /// <para/><b>What it draws on.</b> The highlights are the chronicle's own moments (<see cref="Moments"/>,
        /// <see cref="MomentCurator"/>), ranked as the winter count ranks a year's (<see cref="YearReckoning.Score"/>)
        /// and spread across the ages; the ages, totals and ending are <see cref="RunStory"/>'s; the deaths are the
        /// <see cref="DeathLedger"/>'s. Nothing is invented for the screen.
        ///
        /// <para/><b>Real-life analogue, and the games it follows.</b> A town chronicle closes with its fall or its
        /// last entry; the end-of-scenario recap in city builders (the city survived or fell, then what it lived
        /// through) and the replay timeline of a strategy game's end are the same idea. One age at a time, with its
        /// best moments, is how a host walks the player through it.
        /// </summary>
        public RunRecap? Recap
        {
            get
            {
                if (recap == null) recap = BuildRecap();
                return recap;
            }
        }

        /// <summary>Whether the player may end the town's story now, and why not (<see cref="GodCommands.EndStory"/>).</summary>
        public EndingOption Ending
        {
            get
            {
                if (ending == null)
                {
                    (EndingKind kind, string reason) = RunEndings.Offer();
                    ending = new EndingOption(kind != EndingKind.None, ToRecapEnding(kind), RunEndings.EndStoryLabel, reason);
                }
                return ending;
            }
        }

        private static RecapEnding ToRecapEnding(EndingKind kind) =>
            kind == EndingKind.LastAge ? RecapEnding.LastAge
            : kind == EndingKind.GreatWork ? RecapEnding.GreatWork
            : RecapEnding.None;

        private static RunRecap? BuildRecap()
        {
            Game? game = Find.CurrentGame;
            if (game == null) return null;
            RunStory story = game.RunStory;
            GameEnder ender = game.GameEnder;
            // Read once a minute by the game (RunStory.CheckIntervalTicks); a read here never moves it.
            if (!story.Begun) return null;

            int now = Find.TickManager.TicksGame;
            bool lost = ender.Lost && (!story.Ended || story.Ending == EndingKind.TownLost);
            bool ended = !lost && story.Ended;
            int endTick = lost ? ender.LostTick : ended ? story.EndedTick : now;
            RecapOutcome outcome = lost ? RecapOutcome.Lost : ended ? RecapOutcome.Ended : RecapOutcome.InProgress;
            RecapEnding recapEnding = ended ? ToRecapEnding(story.Ending) : RecapEnding.None;

            string town = story.TownName.Length > 0 ? story.TownName : ender.LostTownName;
            string townOrDefault = town.Length > 0 ? town : "The town";
            int founded = Math.Min(story.FoundedTick, endTick);

            Storyteller teller = Find.Storyteller;
            RecapCause cause = lost ? CauseOfLoss(teller, endTick) : RecapCause.Unknown;

            string endLine = lost ? ender.LostLine : ended && story.Ending == EndingKind.GreatWork ? GreatWorkEndLine(game.GreatWork) : "";
            List<RecapChapter> chapters = BuildChapters(story, teller.Moments, founded, endTick, townOrDefault, outcome,
                endLine);

            string headline;
            string closing;
            if (lost)
            {
                headline = "Town lost";
                string why = RecapCauseText.Sentence(cause);
                closing = townOrDefault + " did not survive." + (why.Length > 0 ? " " + why : "");
            }
            else if (ended)
            {
                headline = "Story complete";
                closing = story.Ending == EndingKind.GreatWork
                    ? ClosingForGreatWork(townOrDefault, game.GreatWork)
                    : ClosingForEnding(townOrDefault, chapters);
            }
            else
            {
                headline = "Story so far";
                closing = (town.Length > 0 ? town + "'s" : "The town's") + " story goes on.";
            }

            return new RunRecap(outcome, recapEnding, town, founded, endTick, cause, headline, closing, chapters,
                People(teller.Moments, founded, endTick), Totals(story, teller, chapters.Count, founded, endTick));
        }

        /// <summary>The closing line of a story ended at its great work: what was raised and how long it took.</summary>
        private static string ClosingForGreatWork(string town, GreatWorks.GreatWorkProject work)
        {
            GreatWorks.GreatWorkDef? def = work.Def;
            string name = def != null ? GreatWorks.GreatWorkProject.LabelOf(def) : "great work";
            int days = work.FinishedTick >= 0 && work.StartedTick >= 0
                ? Math.Max(1, (work.FinishedTick - work.StartedTick) / GenDate.TicksPerDay)
                : 0;
            return days > 0
                ? town + " raised the " + name + " over " + days + (days == 1 ? " day" : " days") + ", and it stands there still."
                : town + " raised the " + name + ", and it stands there still.";
        }

        private static string GreatWorkEndLine(GreatWorks.GreatWorkProject work)
        {
            GreatWorks.GreatWorkDef? def = work.Def;
            return "The story ends with the " + (def != null ? GreatWorks.GreatWorkProject.LabelOf(def) : "great work") + " raised.";
        }

        private static string ClosingForEnding(string town, List<RecapChapter> chapters)
        {
            if (chapters.Count == 0) return town + "'s story ends here.";
            string first = chapters[0].Label;
            string last = chapters[chapters.Count - 1].Label;
            return chapters.Count == 1
                ? town + " lived out its story in the " + YearReckoning.AgeName(first) + "."
                : town + " rose through " + chapters.Count + " ages, from the " + YearReckoning.AgeName(first) + " to the "
                  + YearReckoning.AgeName(last) + ".";
        }

        // ---- Chapters and highlights ----------------------------------------------------------------------------

        private static List<RecapChapter> BuildChapters(RunStory story, IReadOnlyList<ChronicleEntry> moments, int founded,
            int endTick, string town, RecapOutcome outcome, string lostLine)
        {
            // The ages that began by the story's end, each from its own start to the next one's.
            var ages = new List<AgeMark>();
            for (int i = 0; i < story.Ages.Count; i++)
            {
                if (story.Ages[i].tick <= endTick) ages.Add(story.Ages[i]);
            }
            if (ages.Count == 0) ages.Add(new AgeMark("", "The founding", founded));

            var picked = PickHighlights(moments, founded, endTick, ages);
            string foundingLine = town + " is founded.";
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.deathCause != null || MomentCurator.CategoryForFreeform(m.incidentDefName) != FoundingCategory) continue;
                string detail = ChronicleLine.Of(m).Detail;
                if (detail.Length > 0) foundingLine = RecapCauseText.Cap(detail);
                break;
            }

            var chapters = new List<RecapChapter>(ages.Count);
            for (int a = 0; a < ages.Count; a++)
            {
                int start = a == 0 ? Math.Min(founded, ages[a].tick) : ages[a].tick;
                int end = a + 1 < ages.Count ? ages[a + 1].tick : endTick;
                var lines = new List<RecapHighlight>();
                if (a == 0)
                {
                    lines.Add(new RecapHighlight(founded, RecapHighlightKind.Founding, "", "Founded", foundingLine, "",
                        town == "The town" ? "" : town, null, Array.Empty<int>()));
                }
                lines.AddRange(picked[a]);
                if (a == ages.Count - 1 && outcome != RecapOutcome.InProgress)
                {
                    bool lost = outcome == RecapOutcome.Lost;
                    string endLine = lost
                        ? (lostLine.Length > 0 ? lostLine : "The last of the town's people is gone.")
                        : lostLine.Length > 0 ? lostLine
                        : "The story ends in the " + YearReckoning.AgeName(ages[a].label) + ".";
                    lines.Add(new RecapHighlight(endTick, RecapHighlightKind.End, "", lost ? "Town lost" : "The end", endLine,
                        "", town == "The town" ? "" : town, null, Array.Empty<int>()));
                }
                string? era = ages[a].eraDefName.Length > 0 ? ages[a].eraDefName : null;
                chapters.Add(new RecapChapter(a, era, ages[a].label, start, Math.Max(start, end), lines));
            }
            return chapters;
        }

        private sealed class Candidate
        {
            public ChronicleEntry Entry = null!;
            public RecapHighlight Highlight = null!;
            public int Score;
            public int Age;
        }

        /// <summary>
        /// The moments to show, grouped by age: every moment of the story's span that a recap can tell, ranked,
        /// the best <see cref="MaxRecapHighlightsPerAge"/> of each age kept, then the best
        /// <see cref="MaxRecapHighlights"/> of those; each age's in the order they happened. The same headline and
        /// line is shown once.
        /// </summary>
        private static List<List<RecapHighlight>> PickHighlights(IReadOnlyList<ChronicleEntry> moments, int founded,
            int endTick, List<AgeMark> ages)
        {
            var candidates = new List<Candidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.tick < founded || m.tick > endTick) continue;
                RecapHighlight? h = HighlightOf(m);
                if (h == null) continue;
                if (EchoedOnSameTick(moments, m)) continue;
                if (!seen.Add(h.Title + "\n" + h.Line)) continue;
                candidates.Add(new Candidate { Entry = m, Highlight = h, Score = ScoreOf(m, h.Kind), Age = AgeIndexAt(ages, m.tick) });
            }

            // Greedy, best first: each pick is the candidate scoring highest once every highlight of its kind already
            // picked in its age has cost it RepeatPenalty, so an age of many deaths still shows its first raid and its
            // first birth. Earlier first on a tie, so the same run always shows the same moments.
            int perAgeCap = HighlightsPerAge(ages.Count);
            var perAge = new int[ages.Count];
            var kindsInAge = new Dictionary<(int, RecapHighlightKind), int>();
            var kept = new List<Candidate>();
            var left = new List<Candidate>(candidates);
            while (kept.Count < MaxRecapHighlights && left.Count > 0)
            {
                int best = -1;
                int bestScore = int.MinValue;
                for (int i = 0; i < left.Count; i++)
                {
                    Candidate c = left[i];
                    if (perAge[c.Age] >= perAgeCap) continue;
                    kindsInAge.TryGetValue((c.Age, c.Highlight.Kind), out int repeats);
                    int score = c.Score - repeats * RepeatPenalty;
                    if (score > bestScore || (score == bestScore && best >= 0 && c.Entry.tick < left[best].Entry.tick))
                    {
                        best = i;
                        bestScore = score;
                    }
                }
                if (best < 0) break;
                Candidate pick = left[best];
                left.RemoveAt(best);
                perAge[pick.Age]++;
                kindsInAge.TryGetValue((pick.Age, pick.Highlight.Kind), out int had);
                kindsInAge[(pick.Age, pick.Highlight.Kind)] = had + 1;
                kept.Add(pick);
            }

            kept.Sort((x, y) => x.Entry.tick.CompareTo(y.Entry.tick));
            var byAge = new List<List<RecapHighlight>>(ages.Count);
            for (int a = 0; a < ages.Count; a++) byAge.Add(new List<RecapHighlight>());
            for (int i = 0; i < kept.Count; i++) byAge[kept[i].Age].Add(kept[i].Highlight);
            return byAge;
        }

        /// <summary>What a second highlight of the same kind in the same age gives up, and a third twice that: enough
        /// that a death does not outrank a first raid only for being a death (600 against 500), not so much that the
        /// worst day of the run gives way to a first birth.</summary>
        private const int RepeatPenalty = 400;

        /// <summary>The most highlights one age may hold: <see cref="MaxRecapHighlightsPerAge"/>, or an even share of
        /// <see cref="MaxRecapHighlights"/> when the town lived through fewer ages than that allows, so a village
        /// that died in its first age still has its whole story told.</summary>
        internal static int HighlightsPerAge(int ages) =>
            Math.Max(MaxRecapHighlightsPerAge, MaxRecapHighlights / Math.Max(1, ages));

        private static int AgeIndexAt(List<AgeMark> ages, int tick)
        {
            int index = 0;
            for (int a = 1; a < ages.Count; a++)
            {
                if (ages[a].tick <= tick) index = a;
            }
            return index;
        }

        /// <summary>The kinds of moment a recap never shows as a highlight: an age turning is a chapter of its own, and
        /// the founding opens the first one.</summary>
        private static readonly HashSet<string> ChapterCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Era reached", "Age opened", "A new age", FoundingCategory,
        };

        private const string FoundingCategory = "Founding";

        /// <summary>
        /// An incident's moment that a line written in words on the same tick already tells: "WandererJoin" beside
        /// "Wanderer: Lyra joins Elmshire." The words say who and where; the bare incident would show the same thing
        /// twice. Matched on the first word of the incident's label against the line's category.
        /// </summary>
        private static bool EchoedOnSameTick(IReadOnlyList<ChronicleEntry> moments, ChronicleEntry m)
        {
            if (m.deathCause != null || string.IsNullOrEmpty(m.targetLabel)) return false;
            // The raid incident fired beside a road robbery or a night theft is no raid: the line in words tells it,
            // and "First raid" over outlaws who never came at the town would be false.
            if (global::SimWorld.Letters.SeasonDispatch.IsRaid(m.incidentDefName))
            {
                for (int i = 0; i < moments.Count; i++)
                {
                    ChronicleEntry o = moments[i];
                    if (o != m && o.tick == m.tick && Director.OutlawNightTheft.CountsAsRobbery(o.incidentDefName)) return true;
                }
            }
            IncidentDef? incident = DefDatabase<IncidentDef>.GetNamedSilentFail(m.incidentDefName);
            string label = incident?.label ?? "";
            if (label.Length == 0) return false;
            string word = FirstWord(label);
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry o = moments[i];
                if (o == m || o.tick != m.tick || o.deathCause != null || !string.IsNullOrEmpty(o.targetLabel)) continue;
                if (string.Equals(FirstWord(MomentCurator.CategoryForFreeform(o.incidentDefName)), word, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string FirstWord(string text)
        {
            string t = (text ?? "").Trim();
            int space = t.IndexOf(' ');
            return space > 0 ? t.Substring(0, space) : t;
        }

        /// <summary>Headlines for the chronicle's kinds that do not read as "First …": "First rivals" says nothing.</summary>
        internal static readonly Dictionary<string, string> TitleByCategory = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Rivals"] = "Rivals pull ahead",
            ["Accession"] = "A new leader",
            ["War declared"] = "War",
            ["Treaty signed"] = "First treaty",
            ["Renown"] = "Renown",
            ["Stillborn"] = "First stillbirth",
            ["Camp abandoned"] = "A camp abandoned",
            ["Alliance broken"] = "An alliance broken",
            ["Raiders settled"] = "Raiders settle nearby",
            ["Food short"] = "Stores run low",
            ["Hunger"] = "Hunger",
            ["Stalled"] = "The age stalls",
            ["Path chosen"] = "A path chosen",
            ["Path confirmed"] = "A path chosen",
            ["War out of reach"] = "A war that could not reach us",
            ["Too few to come"] = "An enemy too weak to raid",
            ["Lull"] = "The raiders move on",
            ["Hand to mouth"] = "Living hand to mouth",
            ["Beasts gone"] = "Beasts at the town",
            ["Lay down arms"] = "A call to lay down arms",
            ["Reason gone"] = "A measure outlives its need",
            ["Great work begun"] = "Great work begun",
            ["Great work stage"] = "The great work rises",
            ["Captive died"] = "A captive died",
            ["Recovery"] = "The stores recover",
            ["Strike"] = "A war party",
            ["Order lapsed"] = "An order lapsed",
            ["Thieves in the night"] = "Thieves in the night",
            // The raiding season's turns (RaidingSeason.ChronicleClosing and ChronicleOpening). As "First …" they read
            // "First the rains" and "First the tracks dry" (DougPC recap, 2027-01-01).
            ["Winter"] = "The raiding season ends",
            ["The rains"] = "The raiding season ends",
            ["The hard months"] = "The raiding season ends",
            ["The polar night"] = "The raiding season ends",
            ["Spring"] = "The raiding season opens",
            ["The rains pass"] = "The raiding season opens",
            ["The tracks dry"] = "The raiding season opens",
            ["The sun returns"] = "The raiding season opens",
        };

        /// <summary>Headlines for the incidents whose label does not read after "First": "First maddened beasts",
        /// "First one of ours taken captive". Keyed by the incident's defName, a handle, never shown.</summary>
        private static readonly Dictionary<string, string> TitleByIncident = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CaptiveTaken"] = "First of ours taken captive",
            ["ManhunterPack"] = "Maddened beasts",
            ["Disease_Smallpox"] = "First smallpox outbreak",
            ["WandererJoin"] = "First wanderer",
        };

        private const string LongevityCategory = "Longevity";

        /// <summary>
        /// The headline of a raid's own line, or null for any other: the first raid's account is "First raid beaten
        /// off" only when the town did beat it off (<see cref="RaidAccounts.BeatenOffReason"/>); a raid that killed
        /// people and carried others off is not a victory, and reads "After the first raid" over its toll. A line of
        /// a raid settled off the map, or of livestock driven off, is titled by what it says, so it does not read as
        /// a second "First raid" beside the raid's own moment.
        /// </summary>
        private static string? RaidTitle(string category, ChronicleEntry m)
        {
            if (category == RaidEndedCategory)
                return m.reason == RaidAccounts.BeatenOffReason ? "First raid beaten off" : "After the first raid";
            if (category != RaidCategory) return null;
            string text = m.incidentDefName ?? "";
            if (text.Contains(" were driven off")) return "Raiders driven off";
            if (text.Contains(" overran ")) return "Overrun";
            if (text.Contains(" of livestock")) return "Livestock taken";
            return "Raiders struck";
        }

        private const string RaidEndedCategory = "Raid ended";

        private const string RaidCategory = "Raid";

        /// <summary>How strongly a moment is remembered at the end of a run: the winter count's order
        /// (<see cref="YearReckoning.Score"/>), with the turns of a run's shape, a comeback and a close call, placed
        /// beside a new age, and a person remembered for who they were beside a named death. Judgement; tests pin
        /// the order, not the numbers.</summary>
        private static int ScoreOf(ChronicleEntry m, RecapHighlightKind kind)
        {
            switch (kind)
            {
                case RecapHighlightKind.GreatWork: return 950;
                case RecapHighlightKind.Comeback: return 850;
                case RecapHighlightKind.CloseCall: return 750;
                case RecapHighlightKind.Renown: return 650;
                default: return YearReckoning.Score(m);
            }
        }

        /// <summary>A moment as a highlight, or null for one a recap does not show.</summary>
        internal static RecapHighlight? HighlightOf(ChronicleEntry m)
        {
            ChronicleLine line = ChronicleLine.Of(m);
            string category = line.Category;
            if (ChapterCategories.Contains(category)) return null;

            string person = PersonOf(m);
            string place = m.location != null && line.Location?.SettlementName != null ? line.Location.SettlementName : "";
            RecapHighlightKind kind;
            string title;
            string text;

            if (m.deathCause != null)
            {
                kind = RecapHighlightKind.Death;
                string who = person.Length > 0 ? person : "One of us";
                title = who + " died";
                string of = RecapCauseText.Of(m.deathCause.Value);
                text = !string.IsNullOrEmpty(line.Reason) ? line.Reason! : of.Length > 0 ? who + " died of " + of + "." : who + " died.";
            }
            else
            {
                text = RecapCauseText.Cap(line.Detail);
                switch (category)
                {
                    case MomentCurator.WorstDayCategory:
                        kind = RecapHighlightKind.GreatLoss;
                        title = "Worst day";
                        break;
                    case MomentCurator.HeaviestBlowCategory:
                        kind = RecapHighlightKind.GreatLoss;
                        title = "Heaviest blow";
                        if (place.Length == 0 && !string.IsNullOrEmpty(m.targetLabel)) place = m.targetLabel;
                        break;
                    case CloseCalls.Category:
                        kind = RecapHighlightKind.CloseCall;
                        title = "Close call";
                        break;
                    case MomentCurator.ComebackCategory:
                        kind = RecapHighlightKind.Comeback;
                        title = "Comeback";
                        break;
                    case MomentCurator.LastFounderCategory:
                        kind = RecapHighlightKind.Renown;
                        title = "Last founder";
                        break;
                    case LongevityCategory:
                        kind = RecapHighlightKind.Renown;
                        title = "Oldest ever";
                        break;
                    case GreatWorks.GreatWorkProject.FinishedCategory:
                        kind = RecapHighlightKind.GreatWork;
                        title = "Great work raised";
                        break;
                    default:
                        kind = RecapHighlightKind.First;
                        if (line.Kind == ChronicleKind.Incident)
                        {
                            IncidentDef? incident = DefDatabase<IncidentDef>.GetNamedSilentFail(category);
                            string label = incident == null || string.IsNullOrEmpty(incident.label) ? "" : incident.label!.ToLowerInvariant();
                            if (label.Length == 0) return null;
                            title = TitleByIncident.TryGetValue(category, out string? byIncident) ? byIncident : "First " + label;
                            text = string.IsNullOrEmpty(incident!.description) ? title + "." : incident.description!;
                        }
                        else
                        {
                            if (category.Length == 0 || category.Split(' ').Length > 4) return null;
                            title = RaidTitle(category, m)
                                ?? (TitleByCategory.TryGetValue(category, out string? named) ? named : "First " + category.ToLowerInvariant());
                        }
                        break;
                }
            }
            if (text.Length == 0) text = title + ".";

            IReadOnlyList<int> ids = line.InvolvedThingIds;
            return new RecapHighlight(m.tick, kind, category, title, text, person, place, line.Location, ids);
        }

        /// <summary>
        /// The person a moment is about, by name: on a death, the one who died; on the lines that name a person in
        /// a fixed shape (the oldest ever, the last of the founders), the name the line opens with. Empty otherwise.
        /// </summary>
        internal static string PersonOf(ChronicleEntry m)
        {
            if (m.deathCause != null)
            {
                string who = m.targetLabel ?? "";
                int paren = who.IndexOf(" (", StringComparison.Ordinal);
                return (paren > 0 ? who.Substring(0, paren) : who).Trim();
            }
            string text = m.incidentDefName ?? "";
            string category = MomentCurator.CategoryForFreeform(text);
            if (category != LongevityCategory && category != MomentCurator.LastFounderCategory) return "";
            int colon = text.IndexOf(':');
            string rest = colon >= 0 ? text.Substring(colon + 1).Trim() : "";
            foreach (string stop in new[] { ",", " is the ", " has outlived " })
            {
                int at = rest.IndexOf(stop, StringComparison.Ordinal);
                if (at > 0) rest = rest.Substring(0, at);
            }
            return rest.Trim().TrimEnd('.');
        }

        // ---- People ---------------------------------------------------------------------------------------------

        private static List<RecapPerson> People(IReadOnlyList<ChronicleEntry> moments, int founded, int endTick)
        {
            var people = new List<RecapPerson>();
            ChronicleEntry? lastFounder = null;
            ChronicleEntry? oldest = null;
            var named = new Dictionary<string, (int Count, int Tick)>(StringComparer.Ordinal);
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.tick < founded || m.tick > endTick) continue;
                string category = m.deathCause != null ? "" : MomentCurator.CategoryForFreeform(m.incidentDefName);
                if (category == MomentCurator.LastFounderCategory) lastFounder = m;
                if (category == LongevityCategory) oldest = m;
                string who = PersonOf(m);
                if (who.Length == 0) continue;
                named.TryGetValue(who, out (int Count, int Tick) seen);
                named[who] = (seen.Count + 1, m.tick);
            }

            if (lastFounder != null)
            {
                string name = PersonOf(lastFounder);
                if (name.Length > 0)
                {
                    people.Add(new RecapPerson(RecapRole.Founder, name, "The last of the founders.", lastFounder.tick));
                }
            }
            if (oldest != null)
            {
                string name = PersonOf(oldest);
                if (name.Length > 0)
                {
                    people.Add(new RecapPerson(RecapRole.LongestLived, name, "The oldest person the town ever knew.", oldest.tick));
                }
            }

            // Named in two moments or more; the most, then the latest, then by name, so the pick never depends on order.
            string? best = null;
            (int Count, int Tick) bestSeen = (0, 0);
            foreach (KeyValuePair<string, (int Count, int Tick)> pair in named)
            {
                (int Count, int Tick) v = pair.Value;
                if (v.Count < 2) continue;
                bool better = best == null || v.Count > bestSeen.Count
                    || (v.Count == bestSeen.Count && (v.Tick > bestSeen.Tick
                        || (v.Tick == bestSeen.Tick && string.CompareOrdinal(pair.Key, best) < 0)));
                if (!better) continue;
                best = pair.Key;
                bestSeen = v;
            }
            if (best != null)
            {
                people.Add(new RecapPerson(RecapRole.MostRemembered, best, "Named " + bestSeen.Count + " times in the town's chronicle.", bestSeen.Tick));
            }
            return people;
        }

        // ---- Totals and the cause of a fall ---------------------------------------------------------------------

        private static RecapTotals Totals(RunStory story, Storyteller teller, int ages, int founded, int endTick)
        {
            IReadOnlyList<int> deaths = story.Ended && story.DeathsAtEnd.Count > 0 ? story.DeathsAtEnd : teller.deaths.Snapshot();
            var byCause = new List<DeathCauseLine>();
            int total = 0;
            for (int i = 0; i < deaths.Count; i++)
            {
                total += deaths[i];
                if (deaths[i] > 0) byCause.Add(new DeathCauseLine((DeathCause)i, deaths[i]));
            }
            byCause.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : a.Cause.CompareTo(b.Cause));
            int comebacks = 0;
            IReadOnlyList<ChronicleEntry> moments = teller.Moments;
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.tick < founded || m.tick > endTick || m.deathCause != null) continue;
                if (MomentCurator.CategoryForFreeform(m.incidentDefName) == MomentCurator.ComebackCategory) comebacks++;
            }
            int days = Math.Max(1, GameDay.Number(endTick) - GameDay.Number(founded) + 1);
            return new RecapTotals(story.PeakPopulation, story.Births, total, byCause, story.RaidsMet, story.RaidsWithstood,
                story.Built, story.ResearchCompleted, ages, comebacks, days);
        }

        /// <summary>Whether a death entry came of <paramref name="harm"/>: the condition named in the entry's label
        /// ("Ash (heatstroke (extreme))", <see cref="Storyteller.RecordDeath"/>) or its reason ("Ash died of
        /// heatstroke.", <see cref="DeathReason"/>).</summary>
        private static bool DiedOf(ChronicleEntry e, Health.HediffDef? harm)
        {
            string label = harm?.label ?? "";
            if (label.Length == 0) return false;
            return (e.targetLabel ?? "").IndexOf("(" + label, StringComparison.OrdinalIgnoreCase) >= 0
                || (harm == Health.TemperatureDefOf.Hypothermia
                    ? (e.reason ?? "").IndexOf(" froze to death", StringComparison.Ordinal) >= 0
                    : (e.reason ?? "").IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// What took the last of a lost town's people: the commonest cause among its deaths in the
        /// <see cref="LossCauseWindowDays"/> before the fall, the latest death settling a tie. Wounds while raiders
        /// were at the town are a raid; exposure is the cold or the heat by which has killed more.
        /// </summary>
        private static RecapCause CauseOfLoss(Storyteller teller, int lostTick)
        {
            int from = lostTick - LossCauseWindowDays * GenDate.TicksPerDay;
            IReadOnlyList<ChronicleEntry> chronicle = teller.Chronicle;
            var counts = new int[Enum.GetValues(typeof(DeathCause)).Length];
            DeathCause? last = null;
            bool raided = false;
            int heat = 0;
            int cold = 0;
            for (int i = 0; i < chronicle.Count; i++)
            {
                ChronicleEntry e = chronicle[i];
                if (e.tick < from || e.tick > lostTick) continue;
                if (e.deathCause != null)
                {
                    counts[(int)e.deathCause.Value]++;
                    last = e.deathCause.Value;
                    if (e.deathCause.Value == DeathCause.Exposure)
                    {
                        if (DiedOf(e, Health.TemperatureDefOf.Heatstroke)) heat++;
                        else if (DiedOf(e, Health.TemperatureDefOf.Hypothermia)) cold++;
                    }
                    continue;
                }
                string head = e.incidentDefName ?? "";
                if (head.StartsWith(RunStory.RaidEndedPrefix, StringComparison.Ordinal) || global::SimWorld.Letters.SeasonDispatch.IsRaid(head)) raided = true;
            }
            if (last == null) return RecapCause.Unknown;

            DeathCause top = last.Value;
            for (int c = 0; c < counts.Length; c++)
            {
                if (counts[c] > counts[(int)top]) top = (DeathCause)c;
            }
            switch (top)
            {
                case DeathCause.Starvation: return RecapCause.Hunger;
                case DeathCause.Disease: return RecapCause.Sickness;
                case DeathCause.Age: return RecapCause.OldAge;
                case DeathCause.Childbirth: return RecapCause.Childbirth;
                case DeathCause.Injury: return raided ? RecapCause.Raid : RecapCause.Wounds;
                case DeathCause.Exposure:
                    // The heat or the cold by which killed more in the same month, not over the whole run: a town that
                    // lost a few to one hard winter years ago and its last people to a summer's heat died of the heat.
                    // Only when no death of the month says which does the whole run's ledger decide.
                    if (heat != cold) return heat > cold ? RecapCause.Heat : RecapCause.Cold;
                    return teller.deaths.DiedOf(Health.TemperatureDefOf.Heatstroke?.defName)
                        > teller.deaths.DiedOf(Health.TemperatureDefOf.Hypothermia?.defName) ? RecapCause.Heat : RecapCause.Cold;
                default: return RecapCause.Unknown;
            }
        }
    }
}
