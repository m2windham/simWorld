using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.World;

namespace SimWorld.Sim
{
    /// <summary>How a run's story ended, or that it has not.</summary>
    public enum EndingKind
    {
        /// <summary>The story goes on.</summary>
        None,

        /// <summary>No one is left (<see cref="GameEnder"/>). Not chosen: it happens to the player.</summary>
        TownLost,

        /// <summary>The town reached the last age of the ladder and the player chose to end its story there.</summary>
        LastAge,

        /// <summary>The town finished its great work (<see cref="GreatWorks.GreatWorkProject"/>) and the player chose
        /// to end its story there.</summary>
        GreatWork,
    }

    /// <summary>One age the town lived in and the tick it began.</summary>
    public sealed class AgeMark : IExposable
    {
        /// <summary>The era's defName, or empty for an age past the end of the ladder (endless research).</summary>
        public string eraDefName = "";

        /// <summary>The age's name as the player reads it ("Bronze age", "holographic age").</summary>
        public string label = "";

        public int tick;

        public AgeMark()
        {
        }

        public AgeMark(string eraDefName, string label, int tick)
        {
            this.eraDefName = eraDefName ?? "";
            this.label = label ?? "";
            this.tick = tick;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref eraDefName, "era", "");
            Scribe_Values.Look(ref label, "label", "");
            Scribe_Values.Look(ref tick, "tick");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                eraDefName ??= "";
                label ??= "";
            }
        }
    }

    /// <summary>
    /// What the end of a run needs that nothing else keeps for the whole run: the ages and the day each began,
    /// the most people the town held, births, raids met and beaten off, what was built and learned, and whether
    /// the story has ended. Read by the recap (<c>God.View.RunRecap</c>) and owned by <see cref="Game"/>.
    ///
    /// <para/><b>Why a record of its own.</b> The chronicle drops its oldest lines (<see cref="Storyteller.ChronicleCapacity"/>),
    /// and the yearly and seasonal tallies start again each year, so by the end of a long run none of them can say
    /// how many raids the town met in its whole life. This counts as the run goes, a few integers a minute, and
    /// stops counting when the story ends, so a recap read a year after the town fell still shows the town as it
    /// fell. The moments it draws highlights from are already kept for good (<see cref="MomentCurator.Moments"/>)
    /// and are not copied here.
    ///
    /// <para/><b>Real-life analogue:</b> a town's annals keep the reigns and the great years; a parish register
    /// keeps the baptisms and burials. This is the register beside the annals.
    /// </summary>
    public sealed class RunStory : IExposable
    {
        /// <summary>How often the run is read: the same cadence as <see cref="GameEnder.CheckIntervalTicks"/>.</summary>
        public const int CheckIntervalTicks = GameEnder.CheckIntervalTicks;

        private bool begun;
        private int foundedTick;
        private string townName = "";
        private List<AgeMark> ages = new List<AgeMark>();
        private int endlessAgesSeen;
        private int peakPopulation;
        private int births;
        private int raidsMet;
        private int robberies;
        private int raidsBeatenOff;
        private int built;
        private int researchAtStart = -1;
        private int researchAtEnd = -1;
        private int scannedToTick = -1;

        private EndingKind ending = EndingKind.None;
        private int endedTick = -1;
        private List<int> deathsAtEnd = new List<int>();

        /// <summary>Whether the run has been read at least once.</summary>
        public bool Begun => begun;

        /// <summary>The tick the player's town was founded (its settlement's founding tick).</summary>
        public int FoundedTick => foundedTick;

        /// <summary>The town's name as last seen, empty before it was.</summary>
        public string TownName => townName;

        /// <summary>Every age the town lived in, oldest first, the first one at its founding.</summary>
        public IReadOnlyList<AgeMark> Ages => ages;

        /// <summary>The most people the town held at once.</summary>
        public int PeakPopulation => peakPopulation;

        /// <summary>Children born in the town over the run.</summary>
        public int Births => births;

        /// <summary>Raids that came at the town (robberies on the roads are not raids on it). Never fewer than the
        /// raids beaten off: a raid the town beat off is a raid it met, however it was counted coming in.</summary>
        public int RaidsMet => Math.Max(Math.Max(0, raidsMet - robberies), raidsBeatenOff);

        /// <summary>Raids the town beat off: on the map, the band broke and ran or fell to the last man
        /// (<see cref="RaidAccount.beatenOff"/>); off it, driven off at no greater cost to the town than to the band (the
        /// same measure, in <see cref="IncidentWorker_RaidEnemy"/>). A
        /// raid that took what it came for and left in good order was lived through, not beaten off, and is not
        /// counted here. Never more than <see cref="RaidsMet"/>.</summary>
        public int RaidsWithstood => Math.Min(raidsBeatenOff, RaidsMet);

        /// <summary>Buildings the town's people raised, as a townsperson would count them: a house, a granary, a
        /// smithy, a well, never each length of wall or fence, nor a bed, table or hearth, nor a building rebuilt in
        /// place (<see cref="Building.NamedBuildings"/>).
        /// A save from before that rule keeps the count it had, every frame in it.</summary>
        public int Built => built;

        /// <summary>Research finished since the founding, or until the story ended.</summary>
        public int ResearchCompleted
        {
            get
            {
                int now = researchAtEnd >= 0 ? researchAtEnd : FinishedProjects();
                return researchAtStart < 0 ? 0 : Math.Max(0, now - researchAtStart);
            }
        }

        /// <summary>How the story ended, or <see cref="EndingKind.None"/> while it goes on.</summary>
        public EndingKind Ending => ending;

        /// <summary>Whether the story is over, lost or chosen.</summary>
        public bool Ended => ending != EndingKind.None;

        /// <summary>The tick the story ended, -1 while it goes on.</summary>
        public int EndedTick => endedTick;

        /// <summary>Deaths by <see cref="DeathCause"/> (indexed by the enum) when the story ended; empty while it goes on.</summary>
        public IReadOnlyList<int> DeathsAtEnd => deathsAtEnd;

        /// <summary>
        /// One raid on the town beaten off, told by whoever settled it: <see cref="RaidAccounts"/> when the band on the
        /// map broke or fell, the raid worker when a raid settled off the map was driven off. Told directly rather
        /// than read back out of the chronicle's prose: the "Raid ended" line is written for every raid, won or lost,
        /// and a wild pack driven off a town writes the same "were driven off" line a raid does.
        /// </summary>
        public void NoteRaidBeatenOff()
        {
            if (!Ended) raidsBeatenOff++;
        }

        /// <summary>One building raised. Called by <see cref="Building.Frame.CompleteConstruction"/>, which only a
        /// townsperson ever reaches, for a building <see cref="Building.NamedBuildings.Counts"/> lets count, and by the
        /// house planner when one of the town's houses first stands whole.</summary>
        public void NoteBuilt()
        {
            if (!Ended) built++;
        }

        /// <summary>
        /// Reads the run at <paramref name="ticksGame"/>: the town's name and founding, its people, the age it is in,
        /// and the chronicle written since the last read. Marks the story lost on the tick <paramref name="lost"/>
        /// first reads true. Does nothing once the story has ended.
        /// </summary>
        public void Observe(int ticksGame, IReadOnlyList<Settlement> playerSettlements, GameEnder? lost)
        {
            if (playerSettlements == null) throw new ArgumentNullException(nameof(playerSettlements));
            if (Ended) return;

            if (!begun)
            {
                if (playerSettlements.Count == 0) return;
                Begin(ticksGame, playerSettlements);
            }

            string name = NameOf(playerSettlements);
            if (name.Length > 0) townName = name;
            int living = GameEnder.LivingTownspeople(playerSettlements);
            if (living > peakPopulation) peakPopulation = living;
            if (playerSettlements.Count > 0)
            {
                int born = PopulationTotals.Of(playerSettlements).Born;
                if (born > births) births = born;
            }
            NoteAge(ticksGame);
            Scan(ticksGame);

            if (lost != null && lost.Lost)
            {
                if (townName.Length == 0) townName = lost.LostTownName;
                End(EndingKind.TownLost, lost.LostTick);
            }
        }

        /// <summary>Ends the story at <paramref name="tick"/>. Totals stop counting; the world does not stop.</summary>
        internal void End(EndingKind kind, int tick)
        {
            if (Ended || kind == EndingKind.None) return;
            ending = kind;
            endedTick = tick;
            researchAtEnd = FinishedProjects();
            deathsAtEnd = new List<int>(Find.Storyteller.deaths.Snapshot());
        }

        private void Begin(int ticksGame, IReadOnlyList<Settlement> playerSettlements)
        {
            begun = true;
            int founded = int.MaxValue;
            for (int i = 0; i < playerSettlements.Count; i++) founded = Math.Min(founded, playerSettlements[i].foundingTick);
            foundedTick = founded == int.MaxValue ? ticksGame : Math.Min(founded, ticksGame);
            researchAtStart = FinishedProjects();
            scannedToTick = foundedTick;
            BackfillAges(foundedTick);
            endlessAgesSeen = Find.ResearchManager.EndlessAges;
        }

        /// <summary>
        /// The era the town starts in, at its founding, and any era already reached before this record began (a
        /// save from before it existed): the "Era reached" moments are kept for good, so they still say when.
        /// </summary>
        private void BackfillAges(int founded)
        {
            var eras = new List<EraDef>(DefDatabase<EraDef>.AllDefsListForReading);
            eras.Sort((a, b) => a.order.CompareTo(b.order));
            var reached = new List<AgeMark>();
            EraDef? first = null;
            IReadOnlyList<ChronicleEntry> moments = Find.Storyteller.Moments;
            for (int i = 0; i < moments.Count; i++)
            {
                ChronicleEntry m = moments[i];
                if (m.deathCause != null || MomentCurator.CategoryForFreeform(m.incidentDefName) != "Era reached") continue;
                (string to, string from) = EraNames(m.incidentDefName);
                EraDef? toEra = ByLabel(eras, to);
                if (toEra == null) continue;
                if (first == null) first = ByLabel(eras, from);
                reached.Add(new AgeMark(toEra.defName, NameOf(toEra), m.tick));
            }
            EraDef? start = first ?? (reached.Count == 0 ? Find.ResearchManager.CurrentEra : null);
            if (start != null) ages.Add(new AgeMark(start.defName, NameOf(start), founded));
            for (int i = 0; i < reached.Count; i++)
            {
                if (!HasEra(reached[i].eraDefName)) ages.Add(reached[i]);
            }
        }

        /// <summary>Notes an era or an endless age the town has entered since the last read.</summary>
        private void NoteAge(int ticksGame)
        {
            ResearchManager research = Find.ResearchManager;
            EraDef? era = research.CurrentEra;
            if (era != null && !HasEra(era.defName)) ages.Add(new AgeMark(era.defName, NameOf(era), ticksGame));

            int endless = research.EndlessAges;
            if (endless > endlessAgesSeen)
            {
                endlessAgesSeen = endless;
                string label = research.CurrentEndlessAgeLabel ?? "";
                if (label.Length > 0) ages.Add(new AgeMark("", YearReckoning.AgeName(Cap(label)), ticksGame));
            }
        }

        /// <summary>Counts raids met and robberies in chronicle lines written since the last read, up to, not
        /// including, <paramref name="now"/> (a line written later this tick is counted next time). Raids beaten off
        /// are told directly (<see cref="NoteRaidBeatenOff"/>), not read here.</summary>
        private void Scan(int now)
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            int start = chronicle.Count;
            while (start > 0 && chronicle[start - 1].tick >= scannedToTick) start--;
            for (int i = start; i < chronicle.Count; i++)
            {
                ChronicleEntry e = chronicle[i];
                if (e.tick >= now) break;
                string head = e.incidentDefName ?? "";
                if (OutlawNightTheft.CountsAsRobbery(head)) robberies++;
                else if (Letters.SeasonDispatch.IsRaid(head)) raidsMet++;
            }
            scannedToTick = now;
        }

        /// <summary>The headline <see cref="RaidAccounts"/> writes when a raid on the town is over.</summary>
        internal const string RaidEndedPrefix = "Raid ended: ";

        private bool HasEra(string defName)
        {
            if (defName.Length == 0) return false;
            for (int i = 0; i < ages.Count; i++)
            {
                if (ages[i].eraDefName == defName) return true;
            }
            return false;
        }

        private static int FinishedProjects()
        {
            ResearchManager research = Find.ResearchManager;
            IReadOnlyList<ResearchProjectDef> all = research.AllProjects;
            int n = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (research.IsFinished(all[i])) n++;
            }
            return n;
        }

        /// <summary>"Bronze age" and "Agrarian" from "Era reached: Bronze age, after Agrarian."; the second is
        /// empty for the first era a game announces.</summary>
        internal static (string To, string From) EraNames(string line)
        {
            line ??= "";
            int colon = line.IndexOf(':');
            string rest = (colon >= 0 ? line.Substring(colon + 1) : line).Trim().TrimEnd('.');
            int after = rest.IndexOf(", after ", StringComparison.Ordinal);
            return after < 0
                ? (rest.Trim(), "")
                : (rest.Substring(0, after).Trim(), rest.Substring(after + ", after ".Length).Trim());
        }

        private static EraDef? ByLabel(List<EraDef> eras, string name)
        {
            if (name.Length == 0) return null;
            for (int i = 0; i < eras.Count; i++)
            {
                if (string.Equals(NameOf(eras[i]), name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(eras[i].defName, name, StringComparison.OrdinalIgnoreCase)) return eras[i];
            }
            return null;
        }

        /// <summary>An era named as the chronicle names it (<see cref="EraTransitionUtility"/>): its label
        /// capitalised, or its defName when content gave it none.</summary>
        internal static string NameOf(EraDef era) => era.label != null ? era.LabelCap : era.defName;

        private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static string NameOf(IReadOnlyList<Settlement> settlements)
        {
            for (int i = 0; i < settlements.Count; i++)
            {
                string name = (settlements[i].name ?? string.Empty).Trim();
                if (name.Length > 0) return name;
            }
            return string.Empty;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref begun, "begun");
            Scribe_Values.Look(ref foundedTick, "foundedTick");
            Scribe_Values.Look(ref townName, "townName", "");
            List<AgeMark>? ageList = ages;
            Scribe_Collections.Look(ref ageList, "ages", LookMode.Deep);
            ages = ageList ?? new List<AgeMark>();
            Scribe_Values.Look(ref endlessAgesSeen, "endlessAgesSeen");
            Scribe_Values.Look(ref peakPopulation, "peakPopulation");
            Scribe_Values.Look(ref births, "births");
            Scribe_Values.Look(ref raidsMet, "raidsMet");
            Scribe_Values.Look(ref robberies, "robberies");
            // Saves from before raids were told directly counted every raid's end here; the count loads as it was.
            Scribe_Values.Look(ref raidsBeatenOff, "raidsWithstood");
            Scribe_Values.Look(ref built, "built");
            Scribe_Values.Look(ref researchAtStart, "researchAtStart", -1);
            Scribe_Values.Look(ref researchAtEnd, "researchAtEnd", -1);
            Scribe_Values.Look(ref scannedToTick, "scannedToTick", -1);
            Scribe_Values.Look(ref ending, "ending", EndingKind.None);
            Scribe_Values.Look(ref endedTick, "endedTick", -1);
            List<int>? deathList = deathsAtEnd;
            Scribe_Collections.Look(ref deathList, "deathsAtEnd", LookMode.Value);
            deathsAtEnd = deathList ?? new List<int>();
            if (Scribe.mode == LoadSaveMode.LoadingVars) townName ??= "";
        }
    }
}
