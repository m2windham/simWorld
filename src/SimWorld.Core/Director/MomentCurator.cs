using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Decides which <see cref="ChronicleEntry"/> lines are a <i>moment</i> — the narrator noticing something
    /// worth remembering, rather than a line per routine event (<c>docs/spec/simworld-spec.md</c> §10, tracker
    /// item <c>quests.moments</c>: "a first, a record, a turning point"). Owned by <see cref="Storyteller"/>
    /// (<see cref="Storyteller.moments"/>) the same way <see cref="StoryWatcher_Adaptation"/> and
    /// <see cref="IncidentQueue"/> are — a small piece of persistent bookkeeping deep-Scribed alongside it,
    /// not a separate service.
    /// <para/>
    /// <b>Three rules, each independently bounded in count</b> — this is what makes "a routine century does not
    /// produce hundreds of moments" true by construction rather than by tuning a threshold:
    /// <list type="bullet">
    /// <item><b>First of its kind.</b> <see cref="Consider"/> marks an entry the first time its <i>category</i>
    /// is ever seen (<see cref="seenCategories"/>) and never again for that category — so the running total
    /// across a whole game is bounded by the number of distinct categories that ever occur, never by how long
    /// the game runs or how many births/deaths/incidents happen. A category is an <see cref="IncidentDef"/>'s
    /// own <c>defName</c> for a fired incident, <c>"Death:" + cause</c> for a death, or the text before the
    /// first colon for a free-form line (<see cref="CategoryForFreeform"/>) — "Birth", "Edict issued", "Quest
    /// offered" and so on all already read this way with no change needed at any call site.</item>
    /// <item><b>Always a moment: reaching a new era.</b> <c>docs/spec/simworld-spec.md</c> §10 is explicit that
    /// "reaching an era is an event, not just a readout" — every era crossing is a moment, not only the first,
    /// because the era ladder is itself small and fixed (bounded by content, not by how long the game runs), so
    /// marking every one costs nothing toward the century test.</item>
    /// <item><b>Records.</b> <see cref="ConsiderDeathRecord"/> and <see cref="ConsiderLifeRecord"/> share one
    /// ratchet — the longest life this civilization has ever known, completed or still running — and mark a
    /// moment only when it is broken. By definition that fires less and less often the longer a game runs
    /// (each new record must beat every one before it), never more. The two halves are one number on purpose:
    /// a life is not a record for having ended, and a civilization that has watched someone reach ninety does
    /// not find an eighty-year-old remarkable afterwards. Loss has a record of its own:
    /// <see cref="ConsiderDeathToll"/>, the worst day, one line per record-setting day; and so has damage:
    /// <see cref="ConsiderStructureToll"/>, the heaviest blow, one line per record-setting incident.</item>
    /// </list>
    /// </summary>
    public sealed class MomentCurator : IExposable
    {
        /// <summary>Categories the "always a moment" rule applies to regardless of whether they have fired
        /// before — see the class doc's second bullet. Kept to exactly the one case the spec calls out by name;
        /// everything else falls back to "first of its kind".</summary>
        private static readonly HashSet<string> AlwaysMomentCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Era reached",
            // Arc rules (lane L4): each is bounded by its own construction (ArcWatch needs a fall of a third
            // and a full recovery; CloseCalls writes only a new record), so every one of them is a moment.
            ComebackCategory,
            CloseCalls.Category,
        };

        /// <summary>Category of a comeback line (<see cref="ArcWatch"/>).</summary>
        public const string ComebackCategory = "Comeback";

        /// <summary>Category of the line written when the last of the founding band dies.</summary>
        public const string LastFounderCategory = "Last founder";

        /// <summary>
        /// Kinds whose first is not a turning point: they happen in every run, early, by the dozen, and their
        /// first says nothing about this run (lane L4; stories blueprint E). With them marked, <c>moments=</c>
        /// read 41 to 46 for every 200-day run whatever happened in it. Annals record turning points, not the
        /// first tax roll. A fired incident is categorised by its defName, a free-form line by its prefix, so
        /// both forms are listed.
        /// </summary>
        public static readonly IReadOnlyCollection<string> RoutineCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "Research finished",
            "Edict issued",
            "Edict rescinded",
            "Prospecting",
            "Quest offered",
            "Quest offer",
            "GiveQuest_Random",
            "Visitors arrive",
            "VisitorGroup",
            "Eclipse",
            "Omen",
            "Winter",
            "Spring",
            "Raiders fleeing",
            "Raiders leaving",
        };

        private ArcWatch arc = new ArcWatch();
        private CloseCallLedger closeCalls = new CloseCallLedger();

        /// <summary>The run's shape: founders and comebacks (<see cref="ArcWatch"/>).</summary>
        public ArcWatch Arc => arc;

        /// <summary>The closest call of each kind so far (<see cref="Director.CloseCalls"/>).</summary>
        public CloseCallLedger CloseCallRecords => closeCalls;

        /// <summary>The living count the arc rule reads at each chronicle line. Settable for a test that has no
        /// civilization registered.</summary>
        internal Func<int>? livingCount;

        private bool observing;

        private readonly HashSet<string> seenCategories = new HashSet<string>();

        /// <summary>The longest life this civilization has ever known — completed (<see cref="ConsiderDeathRecord"/>)
        /// or still being lived (<see cref="ConsiderLifeRecord"/>). One ratchet for both; see the class doc.
        /// Its Scribe label is still <c>longestLifespanYearsAtDeath</c>, from when a death was the only thing
        /// that could move it, so saves written before the living half existed still load.</summary>
        private float longestLifeYearsKnown = -1f;

        private readonly List<ChronicleEntry> moments = new List<ChronicleEntry>();

        /// <summary>The curated history: every entry this curator has ever flagged, kept separately from
        /// <see cref="Storyteller.Chronicle"/>'s own rolling, capacity-bounded log
        /// (<see cref="Storyteller.ChronicleCapacity"/>) so a moment can never be silently evicted just because
        /// enough routine chronicle entries came after it — the whole point of a moments list is that it reads
        /// back as history, not as a log with a retention window.</summary>
        public IReadOnlyList<ChronicleEntry> Moments => moments;

        /// <summary>The longest life this civilization has ever known, in years, or a negative number before
        /// it has known any. Read by <see cref="ChronicleFame"/>, which is the policy that decides what a
        /// living citizen passing it means; this class only keeps the number.</summary>
        public float LongestLifeYearsKnown => longestLifeYearsKnown;

        /// <summary>
        /// Considers one freshly-recorded chronicle entry under the "first of its kind" / "always" rules
        /// (<see cref="AlwaysMomentCategories"/>) and flags it (<see cref="ChronicleEntry.isMoment"/>, plus
        /// appending to <see cref="Moments"/>) if either applies. Idempotent per category for the "first" rule:
        /// <see cref="HashSet{T}.Add"/> returning true both performs and answers the membership check in one
        /// step, so the same category cannot be flagged as a first twice.
        /// </summary>
        public void Consider(ChronicleEntry entry, string category)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            bool isMoment = AlwaysMomentCategories.Contains(category)
                || (!RoutineCategories.Contains(category) && seenCategories.Add(category));
            if (isMoment && !entry.isMoment)
            {
                entry.isMoment = true;
                moments.Add(entry);
            }

            ObserveArc(entry.tick);
        }

        /// <summary>
        /// Marks <paramref name="entry"/> a moment for who it is about rather than what kind it is: the death of
        /// an office holder (lane L4, "notable death"). Bounded by the offices: a seat is held by one person at
        /// a time. Returns whether it was newly marked.
        /// </summary>
        public bool MarkNotable(ChronicleEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (entry.isMoment) return false;
            entry.isMoment = true;
            moments.Add(entry);
            return true;
        }

        /// <summary>
        /// One reading of the population for the arc rules, taken whenever the chronicle moves: every death,
        /// birth, arrival and raid writes a line, so the count is read exactly when it can have changed. The
        /// first reading with anybody alive keeps them as the founders.
        /// </summary>
        private void ObserveArc(int tick)
        {
            if (observing) return;
            observing = true;
            try
            {
                if (!arc.Founders.Any()) arc.RecordFounders(LivingMemberIds());
                int living = livingCount != null ? livingCount() : StorytellerPawnEvents.LivingMemberCount();
                string? line = arc.Observe(tick, living);
                if (line != null) Find.Storyteller?.RecordChronicle(line);
            }
            finally
            {
                observing = false;
            }
        }

        /// <summary>
        /// The "records" rule at a death: flags <paramref name="entry"/> only when
        /// <paramref name="ageYearsAtDeath"/> beats every life this curator has known — which, since
        /// <see cref="ConsiderLifeRecord"/> exists, includes the ones still being lived. Safe to call
        /// alongside <see cref="Consider"/> on the same entry (a death that is both a "first death by this
        /// cause" and a new longevity record is only added to <see cref="Moments"/> once — the
        /// <see cref="ChronicleEntry.isMoment"/> guard prevents the double-add).
        /// </summary>
        public void ConsiderDeathRecord(ChronicleEntry entry, float ageYearsAtDeath) =>
            ConsiderLifeRecord(entry, ageYearsAtDeath);

        /// <summary>
        /// The same "records" rule read off a life still being lived: flags <paramref name="ageYears"/> as a
        /// moment only when it beats every life this civilization has known, dead or living, and advances the
        /// ratchet when it does. <see cref="ConsiderDeathRecord"/> is this method under its older name —
        /// there is one record and two ways to reach it, not two records.
        /// <para/>
        /// Silently advancing the ratchet without a moment is not a case this method has: a caller that wants
        /// to keep the number current for a citizen already distinguished passes no entry — see
        /// <see cref="AdvanceLifeRecord"/>.
        /// </summary>
        public void ConsiderLifeRecord(ChronicleEntry entry, float ageYears)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (!AdvanceLifeRecord(ageYears)) return;

            if (entry.isMoment) return; // already flagged via Consider; do not add it to Moments twice.
            entry.isMoment = true;
            moments.Add(entry);
        }

        /// <summary>
        /// Moves the ratchet to <paramref name="ageYears"/> if that beats it, and answers whether it did,
        /// writing nothing either way. This is how the reigning record-holder's own ageing keeps the number
        /// honest: every year they live is a new longest life, and the civilization does not remark on it a
        /// second time (<see cref="ChronicleFame"/>'s own doc).
        /// </summary>
        public bool AdvanceLifeRecord(float ageYears)
        {
            if (ageYears <= longestLifeYearsKnown) return false;
            longestLifeYearsKnown = ageYears;
            return true;
        }

        /// <summary>Category of a worst-day record line (<see cref="ConsiderDeathToll"/>).</summary>
        public const string WorstDayCategory = "Worst day";

        /// <summary>
        /// The fewest deaths in one day that can be a worst day. One death is not a bad <i>day</i>: the first
        /// is already a moment ("first of its kind"), and every later lone death would otherwise tie or beat
        /// a record of one. Two is the least that says "a day the settlement lost people", not a tuned number.
        /// </summary>
        public const int MinDeathsForWorstDay = 2;

        private int tollDay = -1;
        private int deathsOnTollDay;
        private int worstDayDeaths;

        /// <summary>The most citizens this civilization has lost in one game day, or 0 before any day has
        /// reached <see cref="MinDeathsForWorstDay"/>.</summary>
        public int WorstDayDeaths => worstDayDeaths;

        /// <summary>
        /// The "records" rule for loss, shaped like the longevity record: counts a citizen's death against its
        /// game day and, when that day's toll beats every day before it (and reaches
        /// <see cref="MinDeathsForWorstDay"/>), records it. One day is one moment however many deaths push the
        /// record up: the first death that sets it writes the line and returns it for the chronicle, and each
        /// further death that day rewrites that same line's count and returns null. Like the longevity
        /// ratchet it fires less and less often the longer a game runs. <c>docs/research/era-arc.md</c> §5.2
        /// measured why it is needed: a raid that killed 10 of 15 left no moment, because a death by violence
        /// had already been seen.
        /// </summary>
        public ChronicleEntry? ConsiderDeathToll(int tick)
        {
            int day = tick / GenDate.TicksPerDay;
            if (day != tollDay)
            {
                tollDay = day;
                deathsOnTollDay = 0;
            }
            deathsOnTollDay++;
            if (deathsOnTollDay < MinDeathsForWorstDay || deathsOnTollDay <= worstDayDeaths) return null;

            worstDayDeaths = deathsOnTollDay;
            string line = WorstDayCategory + ": " + deathsOnTollDay + " people died in a single day.";
            ChronicleEntry? standing = WorstDayEntryFor(day);
            if (standing != null)
            {
                standing.incidentDefName = line;
                standing.points = deathsOnTollDay;
                return null;
            }

            var entry = new ChronicleEntry(tick, line, "", deathsOnTollDay) { isMoment = true };
            moments.Add(entry);
            return entry;
        }

        /// <summary>Category of a heaviest-blow record line (<see cref="ConsiderStructureToll"/>).</summary>
        public const string HeaviestBlowCategory = "Heaviest blow";

        private int heaviestBlowStructures;

        /// <summary>The most structures one incident has brought down, or 0 before any has brought one down.</summary>
        public int HeaviestBlowStructures => heaviestBlowStructures;

        /// <summary>
        /// The "records" rule for damage, shaped like <see cref="ConsiderDeathToll"/>: one fired incident
        /// (<paramref name="incident"/>, its chronicle line) brought down <paramref name="destroyed"/> of the
        /// settlement's structures, and when that beats every incident before it the ratchet moves. A blow that is
        /// already a moment (the first earthquake ever, under "first of its kind") only moves the ratchet; any
        /// later record writes its own line, "Heaviest blow: the earthquake brought down 130 structures.", and
        /// returns it for the chronicle. Without it a town flattened by its fourth earthquake, a third of every
        /// wall and bed gone and every household sleeping out until the walls go back up, left nothing behind:
        /// a repeat incident is not a first, and no one died, so no other rule could see it. Like the other
        /// ratchets it fires less and less often the longer a game runs.
        /// </summary>
        public ChronicleEntry? ConsiderStructureToll(ChronicleEntry incident, int destroyed, string what)
        {
            if (incident == null) throw new ArgumentNullException(nameof(incident));
            if (destroyed <= heaviestBlowStructures) return null;
            heaviestBlowStructures = destroyed;
            if (incident.isMoment) return null;

            string noun = destroyed == 1 ? "structure" : "structures";
            string line = HeaviestBlowCategory + ": the " + what + " brought down " + destroyed + " " + noun + ".";
            // The town it fell on is worth keeping; "the civilization", the storyteller's only other target, is not,
            // and read after the line it printed "130 structures.: the civilization" (round 4, hands-off 99, d487).
            string where = incident.targetLabel == Storyteller.CivilizationTargetLabel ? "" : incident.targetLabel;
            var entry = new ChronicleEntry(incident.tick, line, where, destroyed)
            {
                isMoment = true,
                location = incident.location,
            };
            moments.Add(entry);
            return entry;
        }

        /// <summary>The worst-day line already written for <paramref name="day"/>, searched from the newest end;
        /// found again from <see cref="Moments"/> rather than held, so a reload needs nothing extra saved.</summary>
        private ChronicleEntry? WorstDayEntryFor(int day)
        {
            for (int i = moments.Count - 1; i >= 0; i--)
            {
                ChronicleEntry e = moments[i];
                if (e.tick / GenDate.TicksPerDay != day) return null;
                if (CategoryForFreeform(e.incidentDefName) == WorstDayCategory) return e;
            }
            return null;
        }

        /// <summary>Derives a stable category from a free-form chronicle line: the text before its first colon
        /// ("Birth: Ada joins family 3." -&gt; "Birth"), or the whole text when there is none. Every free-form
        /// call site in this codebase already writes "Category: detail" (birth, edicts, quests, foundings, era
        /// transitions, civilization emergence), so this needs no change at any of them to work.</summary>
        public static string CategoryForFreeform(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            int colon = text.IndexOf(':');
            return (colon >= 0 ? text.Substring(0, colon) : text).Trim();
        }

        /// <summary>The ids of the civilization's living people, read off the same roster as
        /// <see cref="StorytellerPawnEvents.LivingMemberCount"/>.</summary>
        private static List<int> LivingMemberIds()
        {
            var ids = new List<int>();
            Storyteller? st = Find.Storyteller;
            if (st == null) return ids;
            IReadOnlyList<IIncidentTarget> targets = st.AllIncidentTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                foreach (Pawns.Pawn member in targets[i].PlayerPawnsForStoryteller)
                {
                    if (!member.Dead && member.RaceProps.Humanlike) ids.Add(member.thingIDNumber);
                }
            }
            return ids;
        }

        public void ExposeData()
        {
            List<string>? categoryList = new List<string>(seenCategories);
            Scribe_Collections.Look(ref categoryList, "seenCategories", LookMode.Value);
            seenCategories.Clear();
            if (categoryList != null) foreach (string c in categoryList) seenCategories.Add(c);

            Scribe_Values.Look(ref longestLifeYearsKnown, "longestLifespanYearsAtDeath", -1f);
            Scribe_Values.Look(ref tollDay, "tollDay", -1);
            Scribe_Values.Look(ref deathsOnTollDay, "deathsOnTollDay");
            Scribe_Values.Look(ref worstDayDeaths, "worstDayDeaths");
            Scribe_Values.Look(ref heaviestBlowStructures, "heaviestBlowStructures");
            ArcWatch? arcSaved = arc;
            Scribe_Deep.Look(ref arcSaved, "arc");
            arc = arcSaved ?? new ArcWatch();
            CloseCallLedger? callsSaved = closeCalls;
            Scribe_Deep.Look(ref callsSaved, "closeCalls");
            closeCalls = callsSaved ?? new CloseCallLedger();

            List<ChronicleEntry>? momentList = new List<ChronicleEntry>(moments);
            Scribe_Collections.Look(ref momentList, "moments", LookMode.Deep);
            moments.Clear();
            if (momentList != null) moments.AddRange(momentList);
        }
    }
}
