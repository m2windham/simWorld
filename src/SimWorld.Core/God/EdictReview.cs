using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Thoughts;

using CoreSettlement = SimWorld.World.Settlement;

namespace SimWorld.God
{
    /// <summary>
    /// The town talks back about its standing orders (lane L6: decisions C4, feedback D). Two letters, both read off
    /// state the simulation already keeps, run from <see cref="GodManager.GodTick"/>:
    /// <list type="bullet">
    /// <item><b>The reason has gone.</b> Take up arms with no raid for <see cref="QuietDaysToAsk"/> days: the people ask
    /// to lay down arms. Militias were stood down when the threat passed (the fyrd went home after the campaign
    /// season; Britain's Home Guard was stood down in December 1944 once invasion was no longer feared). The same for
    /// every emergency edict (<see cref="EdictDef.reason"/>, backlog 91): a war measure with no raid for a month, rationing
    /// once the stores have held ten days (<see cref="EdictNeed"/>).</item>
    /// <item><b>The town's grievance.</b> When a third of a town is at breaking point, at most once every
    /// <see cref="GrievanceSpacingDays"/> days, one letter names the cause most of them share, what it costs each,
    /// and the edict or civic path it comes from and how long it has stood. The 1789 cahiers de doleances and the
    /// 1381 rising named the measure people resented (the salt tax, the poll tax), not "low morale".</item>
    /// </list>
    /// Neither letter changes anything by itself; both name the lever (rescind, or keep it on) and leave it to the player.
    /// A player who keeps the order on is within their rights: it wears on (<see cref="EdictWear"/>), it is not refused,
    /// until the town has named it as what weighs on it most three times in a season and stops heeding it
    /// (<see cref="EdictDefiance"/>).
    /// </summary>
    public static class EdictReview
    {
        /// <summary>Days without a raid before a town under Take up arms asks to lay them down.</summary>
        public const int QuietDaysToAsk = 30;

        /// <summary>The shortest gap between two grievance letters.</summary>
        public const int GrievanceSpacingDays = 30;

        /// <summary>The share of a town at breaking point that makes a grievance: a third.</summary>
        public const float GrievanceShare = 1f / 3f;

        /// <summary>The fewest people a town needs before its mood is a town's grievance rather than one person's.</summary>
        public const int GrievanceMinPeople = 3;

        /// <summary>Chronicle prefix of a grievance letter, so the spacing survives a save with no state of its own.</summary>
        public const string GrievanceChroniclePrefix = "Grievance: ";

        /// <summary>Chronicle prefix of a "lay down arms" letter.</summary>
        public const string LayDownArmsChroniclePrefix = "Lay down arms: ";

        /// <summary>The one call from the god tick.</summary>
        public static void GodTick(int now)
        {
            if (Find.Storyteller == null || Find.LetterStack == null) return;
            EdictNeed.Current.Sample(now);
            AskToLift(now);
            Grievance(now);
        }

        // ---- the reason has gone ----

        /// <summary>The tick of the last raid the chronicle holds, or -1 when it holds none.</summary>
        public static int LastRaidTick()
        {
            IncidentDef? raid = IncidentDefOf.RaidEnemy;
            if (raid == null) return -1;
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (chronicle[i].incidentDefName == raid.defName) return chronicle[i].tick;
            }
            return -1;
        }

        /// <summary>Days since the last raid, or since <paramref name="since"/> when that is later; -1 when neither is known.</summary>
        public static int QuietDays(int now, int since)
        {
            int from = Math.Max(LastRaidTick(), since);
            return from < 0 ? -1 : (now - from) / GenDate.TicksPerDay;
        }

        /// <summary>Chronicle prefix of a "the reason has gone" letter for an emergency edict other than the call to arms.</summary>
        public const string ReasonGoneChroniclePrefix = "Reason gone: ";

        /// <summary>For each emergency edict in force whose crisis has gone (<see cref="EdictNeed.ReasonGone"/>), one letter
        /// per quiet spell asking to lift it: in the spell's first stretch after the grace, and not again until the crisis
        /// returns and goes again. The chronicle line is the memory, so a save keeps it.</summary>
        private static void AskToLift(int now)
        {
            IReadOnlyList<EdictDef> issued = Find.God.IssuedEdicts;
            for (int i = 0; i < issued.Count; i++)
            {
                EdictDef edict = issued[i];
                if (edict.reason == EdictReason.None || !Find.God.IsActive(edict)) continue;
                int quiet = EdictNeed.QuietDays(edict, now);
                int grace = EdictNeed.GraceDays(edict.reason);
                if (quiet < grace || quiet >= 2 * grace) continue;
                int quietFrom = EdictNeed.QuietFromTick(edict);
                bool arms = ReferenceEquals(edict, CombatAIDefOf.TakeUpArms);
                string prefix = arms ? LayDownArmsChroniclePrefix : ReasonGoneChroniclePrefix + edict.defName + ": ";
                if (ChronicleSince(prefix, quietFrom)) continue;

                int stood = EdictWear.DaysInForce(edict);
                if (arms)
                {
                    Find.Storyteller.RecordChronicle(prefix + "no raid in " + Num(quiet) + " days, and the call to arms has stood " + Num(stood) + " days.");
                    Find.LetterStack.ReceiveLetter("The people ask to lay down arms", LayDownArmsText(edict, stood, quiet), LetterDefOf.NeutralEvent);
                }
                else
                {
                    Find.Storyteller.RecordChronicle(prefix + edict.label + ", no need for it in " + Num(quiet) + " days.");
                    Find.LetterStack.ReceiveLetter(ReasonGoneLabel(edict), ReasonGoneText(edict, stood, quiet), LetterDefOf.NeutralEvent);
                }
            }
        }

        /// <summary>"The stores are full again" for rationing, "The people ask to end industrial mobilization" for a war
        /// measure.</summary>
        public static string ReasonGoneLabel(EdictDef edict) =>
            edict.reason == EdictReason.Hunger ? "The stores are full again" : "The people ask to end " + edict.label;

        /// <summary>"The stores have held for 12 days, and lean rations have stood 80 days. Everyone it touches carries
        /// it: mood -6 each now (it was -4 when it was new). Lifting it lets them eat their fill; keeping it stretches the
        /// stores further." The facts first, then what each choice does; it changes nothing by itself.</summary>
        public static string ReasonGoneText(EdictDef edict, int stood, int quiet)
        {
            string text = edict.reason == EdictReason.Hunger
                ? "The stores have held for " + Num(quiet) + " days, and the order for " + edict.label + " has stood " + Num(stood) + " days."
                : "No raider has come in " + Num(quiet) + " days, and the order for " + edict.label + " has stood " + Num(stood) + " days.";
            text += CostText(edict);
            return text + (edict.reason == EdictReason.Hunger
                ? " Lifting it lets them eat their fill; keeping it stretches the stores further."
                : " Rescinding it lets them go back to their own work; keeping it keeps the town ready for the next raid.");
        }

        /// <summary>" Everyone it touches carries it: mood -9 each now (it was -6 when it was new)." or "".</summary>
        private static string CostText(EdictDef edict)
        {
            float baseMood = edict.moodThought?.stages.Count > 0 ? edict.moodThought.stages[0].baseMoodEffect : 0f;
            if (baseMood >= 0f) return "";
            float now = baseMood * EdictWear.Factor(edict);
            return " Everyone it touches carries it: mood " + Mood(now) + " each now"
                + (now < baseMood ? " (it was " + Mood(baseMood) + " when it was new)" : "") + ".";
        }

        /// <summary>"No raider has come in 30 days, and the order to take up arms has stood 466 days. Everyone it
        /// calls carries it: mood -12 each now (it was -6 when it was new). Rescinding it sends them back to their
        /// work; keeping it keeps every hand ready for the next raid."</summary>
        public static string LayDownArmsText(EdictDef arms, int stood, int quiet)
        {
            float baseMood = arms.moodThought?.stages.Count > 0 ? arms.moodThought.stages[0].baseMoodEffect : 0f;
            float now = baseMood < 0f ? baseMood * EdictWear.Factor(arms) : baseMood;
            string text = "No raider has come in " + Num(quiet) + " days, and the order to " + arms.label + " has stood "
                + Num(stood) + " days.";
            if (baseMood < 0f)
            {
                text += " Everyone it calls carries it: mood " + Mood(now) + " each now"
                    + (now < baseMood ? " (it was " + Mood(baseMood) + " when it was new)" : "") + ".";
            }
            return text + " Rescinding it sends them back to their work; keeping it keeps every hand ready for the next raid.";
        }

        // ---- the town's grievance ----

        /// <summary>One shared cause of low mood across a town.</summary>
        public readonly struct Cause
        {
            public Cause(string label, ThoughtDef thought, float totalCost, int people)
            {
                Label = label;
                Thought = thought;
                TotalCost = totalCost;
                People = people;
            }

            /// <summary>The thought's own words, "called to arms".</summary>
            public string Label { get; }

            public ThoughtDef Thought { get; }

            /// <summary>Summed mood cost across the town (negative).</summary>
            public float TotalCost { get; }

            /// <summary>How many carry it.</summary>
            public int People { get; }

            /// <summary>The cost on each who carries it.</summary>
            public float CostEach => People > 0 ? TotalCost / People : 0f;
        }

        /// <summary>The causes of low mood across <paramref name="people"/>, heaviest first: each thought that lowers
        /// mood, summed over everyone carrying it (the same read the break letter makes, <see cref="MoodBreakReason"/>).</summary>
        public static List<Cause> CausesAcross(IEnumerable<Pawn> people)
        {
            var byThought = new Dictionary<ThoughtDef, (string label, float cost, int people)>();
            foreach (Pawn p in people)
            {
                ThoughtHandler? handler = p.needs?.mood?.thoughts;
                if (handler == null) continue;
                foreach (List<Thought> members in handler.MoodThoughtGroupsAsComputed())
                {
                    if (members.Count == 0) continue;
                    float offset = ThoughtHandler.StackedMoodOffset(members);
                    if (offset >= 0f) continue;
                    ThoughtDef def = members[0].def;
                    byThought.TryGetValue(def, out var acc);
                    byThought[def] = (acc.label ?? members[0].LabelCap, acc.cost + offset, acc.people + 1);
                }
            }
            return byThought
                .Select(kv => new Cause(kv.Value.label, kv.Key, kv.Value.cost, kv.Value.people))
                .OrderBy(c => c.TotalCost)
                .ThenBy(c => c.Thought.defName, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>Whether <paramref name="pawn"/> can break and its mood is below its break line now.</summary>
        public static bool AtBreakingPoint(Pawn pawn)
        {
            MentalBreaker? breaker = pawn.mindState?.mentalBreaker;
            return breaker != null && breaker.CurMoodBreakIntensity != MentalBreakIntensity.None;
        }

        /// <summary>Whether <paramref name="pawn"/>'s mood counts towards a town's grievance: alive, with a mood, and
        /// old enough to break.</summary>
        public static bool Counts(Pawn pawn) =>
            pawn != null && !pawn.Dead && pawn.needs?.mood != null && pawn.mindState?.mentalBreaker != null
            && pawn.mindState.mentalBreaker.CanDoRandomMentalBreaks;

        private static void Grievance(int now)
        {
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null || Find.World == null) return;
            if (ChronicleSince(GrievanceChroniclePrefix, now - GrievanceSpacingDays * GenDate.TicksPerDay)) return;

            CoreSettlement? worst = null;
            List<Pawn>? worstPeople = null;
            int worstBreaking = 0;
            foreach (CoreSettlement town in Find.World.Settlements)
            {
                if (!ReferenceEquals(town.faction, player)) continue;
                List<Pawn> people = town.Citizens.Where(Counts).ToList();
                if (people.Count < GrievanceMinPeople) continue;
                int breaking = people.Count(AtBreakingPoint);
                if (breaking < people.Count * GrievanceShare) continue;
                if (worst == null || breaking > worstBreaking)
                {
                    worst = town;
                    worstPeople = people;
                    worstBreaking = breaking;
                }
            }
            if (worst == null || worstPeople == null) return;

            List<Cause> causes = CausesAcross(worstPeople);
            if (causes.Count == 0) return;
            int babies = worst.Citizens.Count(p => p != null && !p.Dead
                && p.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Baby);
            string text = GrievanceText(worst.name, worstBreaking, worstPeople.Count, causes, now, babies);
            Find.Storyteller.RecordChronicle(GrievanceChroniclePrefix + worst.name + ", " + Num(worstBreaking) + " of "
                + Num(worstPeople.Count) + " at breaking point; most of all " + SeasonDispatch.Uncap(causes[0].Label) + ".");
            Find.LetterStack.ReceiveLetter("Grumbling in " + worst.name, text, LetterDefOf.NegativeEvent);
            // Said often enough about the same order, and the order stops being obeyed (EdictDefiance, backlog 91).
            EdictDefiance.AfterGrievance(worst.name, causes[0].Label, causes[0].Thought, now);
        }

        /// <summary>
        /// "15 of 44 people in Bramblemarsh are at breaking point. What weighs on most of them is called to arms (-12
        /// each, on 44 people), from the order to take up arms, which has stood 466 days; no raider has come in 41
        /// days. Next: hungry (-6 each, on 20)." The facts first, so a reader who sees only the start has them.
        /// </summary>
        /// <para/>Babies cannot break and are left out of the count; when the town has any, the letter says so, because "20
        /// of 30 people" read wrong beside a town of 42 (round 4, chaotic seed 101). A thought's label reads in lower case
        /// mid-sentence ("is called to arms", not "is Called to arms").
        public static string GrievanceText(string town, int breaking, int people, IReadOnlyList<Cause> causes, int now, int babies = 0)
        {
            Cause top = causes[0];
            string text = Num(breaking) + " of " + Num(people) + " people in " + town
                + (babies > 0 ? " (leaving aside " + Num(babies) + (babies == 1 ? " baby)" : " babies)") : "")
                + " are at breaking point. What weighs on "
                + (top.People * 2 > people ? "most of them" : "many of them") + " is " + Letters.SeasonDispatch.Uncap(top.Label) + " ("
                + Mood(top.CostEach) + " each, on " + Num(top.People) + (top.People == 1 ? " person" : " people") + ")"
                + SourceText(top.Thought, now) + ".";
            if (causes.Count > 1)
            {
                Cause next = causes[1];
                text += " Next: " + Letters.SeasonDispatch.Uncap(next.Label) + " (" + Mood(next.CostEach) + " each, on " + Num(next.People) + ").";
            }
            return text;
        }

        /// <summary>", from the order to take up arms, which has stood 466 days; no raider has come in 41 days", or
        /// ", from the age's path, the palace economy", or "" when the cause is nobody's order.</summary>
        public static string SourceText(ThoughtDef thought, int now)
        {
            EdictDef? edict = EdictWear.SourceOf(thought);
            if (edict != null)
            {
                int stood = EdictWear.DaysInForce(edict);
                string text = ", from " + OrderPhrase(edict) + (stood >= 0 ? ", which has stood " + Num(stood) + " days" : "");
                if (edict.reason == EdictReason.Threat)
                {
                    int quiet = EdictNeed.QuietDays(edict, now);
                    // A raid the same day once read "no raider has come in 0 days" (round 4, militarist seed 99 day 279).
                    if (quiet == 0) text += "; raiders came today";
                    else if (quiet == 1) text += "; the last raiders came yesterday";
                    else if (quiet > 1) text += "; no raider has come in " + Num(quiet) + " days";
                }
                else if (edict.reason == EdictReason.Hunger)
                {
                    int quiet = EdictNeed.QuietDays(edict, now);
                    if (quiet > 0) text += "; the stores have held for " + Num(quiet) + " days";
                }
                return text;
            }
            EraPathDef? path = Find.God?.EraPaths.Current;
            if (path != null && path.moodThought == thought) return ", from the age's path, " + path.label;
            return "";
        }

        /// <summary>
        /// How a letter names an order: "the order to take up arms" where the edict's label is a command, "the great
        /// works mandate" where it names a thing. "From the order to great works mandate" (round 6 review, rusher seed
        /// 101, every grumbling letter from day 180) read as a broken sentence. A label that is a command starts with
        /// one of <see cref="CommandVerbs"/>.
        /// </summary>
        internal static string OrderPhrase(EdictDef edict)
        {
            string label = edict.label ?? edict.defName;
            int space = label.IndexOf(' ');
            string first = space > 0 ? label.Substring(0, space) : label;
            return Array.IndexOf(CommandVerbs, first) >= 0 ? "the order to " + label : "the " + label;
        }

        /// <summary>The first words that make an edict's label a command ("take up arms", "break the sod").</summary>
        private static readonly string[] CommandVerbs = { "take", "break", "raise", "lay", "open", "close", "build", "hold", "ban", "send" };

        private static bool ChronicleSince(string prefix, int sinceTick)
        {
            IReadOnlyList<ChronicleEntry> chronicle = Find.Storyteller.Chronicle;
            for (int i = chronicle.Count - 1; i >= 0; i--)
            {
                if (chronicle[i].tick < sinceTick) return false;
                if (chronicle[i].incidentDefName.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string Mood(float value) =>
            ((int)Math.Round(value, MidpointRounding.AwayFromZero)).ToString("+0;-0;0", CultureInfo.InvariantCulture);

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
