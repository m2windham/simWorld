using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// Marks the town's way through its era's asks (<see cref="EraDef.conditions"/>) with news: a milestone when a
    /// condition first moves off nothing, when it is half done and when it is met, and one letter when it has stood
    /// still for <see cref="StallDays"/> days, naming its cause (engagement blueprint lane L2: goals C2, feedback A,
    /// pacing P1). Also carries the rival-race notices (<see cref="Factions.RivalEraNotice"/>, goals C4).
    ///
    /// <para/><b>The problem.</b> In a 600-day hands-off run the player got 383 letters, 164 of them "research
    /// finished", and not one for an era condition met or stalled. Between two era letters the goal went silent for
    /// months while the line under it read "0 so far".
    ///
    /// <para/><b>Real-life analogue.</b> First pours and openings were public events: the casting of a town's bell,
    /// the opening of the Liverpool and Manchester line (1830), Pearl Street station's lights on the front pages
    /// (1882). A works that stood idle went into the council minutes with its cause, not into silence. So a beat is
    /// news about this town, with its name and its numbers, and a stall letter names what it waits on.
    ///
    /// <para/><b>Bounded.</b> At most three milestone beats per condition per era, folded into one letter when they
    /// fall on the same day. A first or halfway beat is told at the next day's look, so one met the same day is told
    /// once, as met; one stall letter per condition per cause, resent only when the cause changes (a change
    /// of research focus is not a new cause). Conditions already true when the era began make no beat: they are not
    /// news. Nothing here changes what the town does; it only tells.
    ///
    /// <para/>Checked once a day from <see cref="GodManager.GodTick"/>, before the era is allowed to turn, and saved
    /// with the god (<see cref="GodManager.ExposeData"/>).
    /// </summary>
    public sealed class EraGoalWatch : IExposable
    {
        /// <summary>Days a condition's reading may stand still before its stall is news. Half a year (a year is 60
        /// days): long enough that a slow month is not called a stall, short enough that the Industrial grid's
        /// 138-day wait for Electricity is told in its first season. Unsourced; pinned by a test that a 29-day pause
        /// sends nothing and a 30-day one sends one letter.</summary>
        public const int StallDays = 30;

        /// <summary>Days after a stall letter before the same stall, still standing for the same reason, is told again:
        /// a year. A council revisits a stalled work at the year's reckoning, not every week. Unsourced; pinned by a
        /// test on behaviour.</summary>
        public const int StallRetellDays = GenDate.DaysPerYear;

        internal const int BeatFirst = 1, BeatHalf = 2, BeatMet = 4;

        private string? eraDefName;
        private List<ConditionTrack> tracks = new List<ConditionTrack>();
        private int lastDay = -1;
        private Factions.RivalEraNotice rivals = new Factions.RivalEraNotice();

        /// <summary>Lane L2's one hook line in <see cref="GodManager.ExposeData"/>: saves <paramref name="watch"/>,
        /// and gives a save made before it an empty one.</summary>
        public static void Look(ref EraGoalWatch watch)
        {
            EraGoalWatch? w = watch;
            Scribe_Deep.Look(ref w, "eraGoals");
            watch = w ?? new EraGoalWatch();
        }

        /// <summary>Whole days the reading of condition <paramref name="index"/> of <paramref name="era"/> has stood
        /// still, from the day the town entered the era; 0 when this watch has not seen that era yet.</summary>
        public int DaysUnchanged(EraDef era, int index)
        {
            if (era == null || era.defName != eraDefName || index < 0 || index >= tracks.Count) return 0;
            int now = Find.TickManager.TicksGame;
            return Math.Max(0, (now - tracks[index].changedAtTick) / GenDate.TicksPerDay);
        }

        /// <summary>Once a game day: notes each condition's reading, sends what is news. Called every god tick and
        /// a no-op on all but the first of each day.</summary>
        public void Tick(int now)
        {
            int day = now / GenDate.TicksPerDay;
            if (day == lastDay) return;
            lastDay = day;
            Check(now);
            rivals.Check();
        }

        /// <summary>The town has just entered a new era: the rival notice looks at once, so a town first in the land
        /// is recorded so on the day it got there rather than the day after (backlog item 132).</summary>
        public void NoteEraTurn() => rivals.Check();

        /// <summary>The day's pass, ungated: public so a test can drive it.</summary>
        public void Check(int now)
        {
            ResearchManager research = Find.ResearchManager;
            EraDef? era = research.CurrentEra;
            if (era == null) return;
            EraConditionContext? context = null;

            // A save whose era's asks changed since it was made (new content) starts the watch afresh for them.
            if (era.defName != eraDefName || tracks.Count != era.conditions.Count)
            {
                context = EraConditionContext.Now();
                CloseEra(era, context);
                OpenEra(era, context, now);
                return;
            }
            if (research.NextEra == null || era.conditions.Count == 0) return;
            context ??= EraConditionContext.Now();
            if (!context.Measurable) return;

            string town = TownName(context);
            var beats = new List<string>();
            string? headline = null;
            // Asks met today: their lines say "one of its asks" when the age has more than one, and what the age still
            // asks is said once, after the last of them. Two met on one day each said "Every other ask of the Bronze age
            // is met", and the first said so while the second was not yet in the letter (handsoff-99 day 127, backlog 132).
            var metBeats = new List<int>();
            int day = now / GenDate.TicksPerDay;
            for (int i = 0; i < era.conditions.Count && i < tracks.Count; i++)
            {
                EraCondition c = era.conditions[i];
                ConditionTrack track = tracks[i];
                float reading = c.Current(context);
                if (Math.Abs(reading - track.reading) > 1e-4f)
                {
                    track.reading = reading;
                    track.changedAtTick = now;
                }

                bool met = c.IsMet(context);
                // A first or halfway beat noted on an earlier day goes out now, with today's reading, unless the
                // ask has been met since: the met line says it all (backlog 132).
                if (track.pendingBeat != 0 && day > track.pendingDay)
                {
                    int held = reading >= c.Target * 0.5f ? BeatHalf : track.pendingBeat;
                    track.pendingBeat = 0;
                    if (!met)
                    {
                        track.announced |= held | BeatFirst;
                        string told = BeatLine(c, held, reading, town, era);
                        beats.Add(told);
                        headline ??= BeatHeadline(c, held, town, reading);
                        Find.Storyteller.RecordChronicle("Milestone: " + told);
                    }
                }
                if (met) track.pendingBeat = 0;

                int beat = 0;
                if (met && (track.announced & BeatMet) == 0) beat = BeatMet;
                else if (!met && reading >= c.Target * 0.5f && (track.announced & BeatHalf) == 0) beat = BeatHalf;
                else if (!met && reading > 0f && (track.announced & BeatFirst) == 0) beat = BeatFirst;
                if (beat != 0 && beat != BeatMet)
                {
                    // Held to the next day's look: a town that reads 32% at dawn and meets the ask by dusk heard
                    // "halfway" and "met" on one day in the round 4 review. A day later, it hears only what holds.
                    track.announced |= beat | (beat == BeatHalf ? BeatFirst : 0);
                    track.pendingBeat = beat;
                    track.pendingDay = day;
                    beat = 0;
                }
                if (beat != 0)
                {
                    // A later beat covers the earlier ones it passed on the way.
                    track.announced |= beat | BeatHalf | BeatFirst;
                    string line = BeatLine(c, beat, reading, town, era);
                    if (beat == BeatMet)
                    {
                        if (era.conditions.Count > 1) line = OneOfItsAsks(line, era);
                        metBeats.Add(beats.Count);
                    }
                    beats.Add(line);
                    headline ??= BeatHeadline(c, beat, town, reading);
                    if (beat != BeatMet) Find.Storyteller.RecordChronicle("Milestone: " + line);
                }

                if (!met && now - track.changedAtTick >= StallDays * GenDate.TicksPerDay)
                {
                    EraConditionBlocker why = EraConditionBlockers.Explain(c, context);
                    // A new cause is told at once; the same cause again once a year, so a stall that lasts is not one
                    // letter and then silence (round 6 review, trader seed 101: one letter on day 213, then nothing for
                    // 200 days while the age stood still).
                    bool retell = why.Key == track.stallCause && track.stallToldTick >= 0
                        && now - track.stallToldTick >= StallRetellDays * GenDate.TicksPerDay;
                    if (why.Blocker != null && (why.Key != track.stallCause || retell))
                    {
                        track.stallCause = why.Key;
                        track.stallToldTick = now;
                        SendStall(c, era, town, reading, (now - track.changedAtTick) / GenDate.TicksPerDay, why);
                    }
                }
            }

            if (metBeats.Count > 0)
            {
                // Read after every ask has been looked at today, so it names only what is still unmet.
                int last = metBeats[metBeats.Count - 1];
                beats[last] += " " + StillAsked(era, -1, context);
                for (int m = 0; m < metBeats.Count; m++) Find.Storyteller.RecordChronicle("Milestone: " + beats[metBeats[m]]);
            }

            if (beats.Count > 0)
            {
                string label = beats.Count == 1 ? headline! : "Milestones at " + town;
                Find.LetterStack.ReceiveLetter(label, string.Join("\n\n", beats), EraGoalLetterDefOf.EraMilestone);
            }
        }

        /// <summary>The era the watch was tracking is over: a condition met on the day of the turn, before this
        /// watch's daily look, still gets its milestone line in the chronicle. No letter: the era letter is the
        /// day's news.</summary>
        private void CloseEra(EraDef now, EraConditionContext context)
        {
            if (eraDefName == null) return;
            EraDef? old = DefDatabase<EraDef>.GetNamedSilentFail(eraDefName);
            if (old == null || old.order >= now.order || !context.Measurable) return;
            string town = TownName(context);
            for (int i = 0; i < old.conditions.Count && i < tracks.Count; i++)
            {
                if ((tracks[i].announced & BeatMet) != 0) continue;
                EraCondition c = old.conditions[i];
                Find.Storyteller.RecordChronicle("Milestone: " + BeatLine(c, BeatMet, c.Current(context), town, old)
                    + " It was the last thing the " + GodManager.AgeName(old) + " asked.");
            }
        }

        /// <summary>Starts watching <paramref name="era"/>: what is already true makes no beat.</summary>
        private void OpenEra(EraDef era, EraConditionContext context, int now)
        {
            eraDefName = era.defName;
            tracks = new List<ConditionTrack>();
            for (int i = 0; i < era.conditions.Count; i++)
            {
                EraCondition c = era.conditions[i];
                var track = new ConditionTrack { changedAtTick = now };
                if (context.Measurable)
                {
                    float reading = c.Current(context);
                    track.reading = reading;
                    if (reading > 0f) track.announced |= BeatFirst;
                    if (reading >= c.Target * 0.5f) track.announced |= BeatHalf;
                    if (c.IsMet(context)) track.announced |= BeatMet;
                }
                tracks.Add(track);
            }
        }

        // ------------------------------------------------------------------------------------------------
        // Words.
        // ------------------------------------------------------------------------------------------------

        private static string BeatHeadline(EraCondition c, int beat, string town, float reading) => c switch
        {
            EraCondition_Building b when beat == BeatMet => Cap(BuildingName(b)) + " stands at " + town,
            EraCondition_Made m when beat == BeatFirst => "The first " + Thing(m) + " is " + m.verb + " at " + town,
            EraCondition_PoweredDays when beat == BeatFirst => "The lamps are lit at " + town,
            EraCondition_Housed when beat == BeatFirst => "Households under their own roofs at " + town,
            EraCondition_FoodStores when beat == BeatFirst => "Food put by at " + town,
            _ when beat == BeatMet => "An ask of the age is met at " + town,
            _ when beat == BeatHalf => HalfHeadline(BandOf(c, reading)) + ", at " + town,
            _ => "A start, at " + town,
        };

        /// <summary>One beat in plain words, with the town, the numbers and the age: "The first bronze is cast at
        /// Bramblemarsh: 10 of the 50 the Bronze age asks for."</summary>
        internal static string BeatLine(EraCondition c, int beat, float reading, string town, EraDef era)
        {
            string age = GodManager.AgeName(era);
            int n = (int)Math.Floor(reading);
            HalfBand band = BandOf(c, reading);
            switch (c)
            {
                case EraCondition_Made m:
                    return beat switch
                    {
                        BeatFirst => "The first " + Thing(m) + " is " + m.verb + " at " + town + ": " + n + " of the " + m.count + " the " + age + " asks for.",
                        BeatHalf => Share(band) + " the " + Thing(m) + " the " + age + " asks for is " + m.verb + " at " + town + ": " + n + " of " + m.count + ".",
                        _ => m.count + " " + Thing(m) + " " + m.verb + " at " + town + ": the " + age + "'s ask is met.",
                    };
                case EraCondition_PoweredDays p:
                    return beat switch
                    {
                        BeatFirst => "The lamps are lit at " + town + ": the grid has served its first day of the " + p.days + " the " + age + " asks for.",
                        BeatHalf => "The grid at " + town + " has served " + n + " of the " + p.days + " days the " + age + " asks for.",
                        _ => "The grid at " + town + " has served " + p.days + " days: the " + age + "'s ask is met.",
                    };
                case EraCondition_Building b when beat == BeatMet:
                    return Cap(BuildingName(b)) + " stands at " + town + ": the " + age + "'s ask is met.";
                case EraCondition_Building b:
                    return n + " of the " + b.count + " " + (b.label ?? "buildings") + " the " + age + " asks for stand at " + town + ".";
                case EraCondition_Housed h:
                {
                    int pct = (int)Math.Round(reading * 100f);
                    int want = (int)Math.Round(h.share * 100f);
                    return beat switch
                    {
                        BeatFirst => "The first households move under their own roofs at " + town + ": " + pct + "% of the people, of the " + want + "% the " + age + " asks for.",
                        BeatHalf => Share(band) + " the way to roofs for " + want + "% of the people at " + town + ": " + pct + "% sleep under their own now.",
                        _ => (h.share >= 1f ? "Everyone at " + town + " now sleeps" : want + "% of the people at " + town + " now sleep")
                            + " under their own roof: the " + age + "'s ask is met.",
                    };
                }
                case EraCondition_FoodStores f:
                {
                    int want = (int)Math.Round(f.Target);
                    return beat switch
                    {
                        BeatFirst => "Food is put by at " + town + ": " + n + " days' worth of the " + want + " the " + age + " asks for.",
                        BeatHalf => Toward(band) + " " + want + " days of food in store at " + town + ": " + n + " days' worth held.",
                        _ => town + " has " + want + " days of food in store: the " + age + "'s ask is met.",
                    };
                }
                case EraCondition_Population pop when beat != BeatFirst:
                {
                    int want = (int)Math.Round(pop.Target);
                    return beat == BeatHalf
                        ? town + " has grown to " + n + " people, " + Share(band).ToLowerInvariant() + " the " + want + " the " + age + " asks for."
                        : town + " has grown to " + want + " people: the " + age + "'s ask is met.";
                }
                default:
                    string state = God.View.EraConditionLine.StateFor(reading, beat == BeatMet, c.Unit);
                    return beat switch
                    {
                        BeatMet => c.Label + " at " + town + ": " + state + ". The " + age + "'s ask is met.",
                        BeatHalf => Toward(band) + " \"" + c.Label + "\" at " + town + ": " + state + ".",
                        _ => "A start on \"" + c.Label + "\" at " + town + ": " + state + ".",
                    };
            }
        }

        /// <summary>
        /// How far past half a condition stood when its half-way beat was read (backlog item 132). The watch looks once a
        /// day and a works can make a season's iron in one, so the beat can first be seen well past half: "Half the iron
        /// ... 70 of 100" and "Half the steel ... 56 of 60" read as the game miscounting. A town crier says what the count
        /// is, so the words follow the reading: half, more than half, nearly all.
        /// </summary>
        internal enum HalfBand { Half, MoreThanHalf, NearlyAll }

        /// <summary>Under 65% of the target is half; under 85% more than half; past that nearly all. Judgement, pinned by
        /// a test on the order of the three words rather than the cut-offs.</summary>
        internal static HalfBand BandOf(EraCondition c, float reading)
        {
            float target = c.Target;
            float share = target > 0f ? reading / target : 0.5f;
            return share < 0.65f ? HalfBand.Half : share < 0.85f ? HalfBand.MoreThanHalf : HalfBand.NearlyAll;
        }

        private static string Share(HalfBand band) => band switch
        {
            HalfBand.Half => "Half",
            HalfBand.MoreThanHalf => "More than half",
            _ => "Nearly all",
        };

        private static string Toward(HalfBand band) => band switch
        {
            HalfBand.Half => "Halfway to",
            HalfBand.MoreThanHalf => "Past halfway to",
            _ => "Nearly at",
        };

        private static string HalfHeadline(HalfBand band) => band switch
        {
            HalfBand.Half => "Halfway",
            HalfBand.MoreThanHalf => "Past halfway",
            _ => "Nearly there",
        };

        private const string StillAskedOpening = "Still asked:";

        /// <summary>A met beat while other asks of the age stay open says it met one of them, not the age's ask:
        /// "A smithy stands at Bramblemarsh: the Bronze age's ask is met. Still asked: 50 bronze cast" read as a
        /// contradiction (engagement round 4, trader seed 99 day 168).</summary>
        internal static string OneOfItsAsks(string line, EraDef era)
        {
            string age = GodManager.AgeName(era);
            return line
                .Replace("the " + age + "'s ask is met.", "one of the " + age + "'s asks is met.", StringComparison.Ordinal)
                .Replace("The " + age + "'s ask is met.", "One of the " + age + "'s asks is met.", StringComparison.Ordinal);
        }

        /// <summary>After a met beat, what the age still asks: the other unmet conditions by name, or the research
        /// left.</summary>
        private static string StillAsked(EraDef era, int except, EraConditionContext context)
        {
            var unmet = new List<string>();
            for (int i = 0; i < era.conditions.Count; i++)
            {
                if (i != except && !era.conditions[i].IsMet(context)) unmet.Add("\"" + era.conditions[i].Label + "\"");
            }
            if (unmet.Count > 0) return StillAskedOpening + " " + string.Join(", ", unmet) + ".";
            IReadOnlyList<ResearchProjectDef> gates = era.SpineProjects.Count == 0 ? era.Projects : era.SpineProjects;
            int left = 0;
            for (int i = 0; i < gates.Count; i++)
            {
                if (!gates[i].IsFinished) left++;
            }
            return left == 0
                ? "Every ask of the " + GodManager.AgeName(era) + " is met." + SeasonLine(era)
                : "The " + GodManager.AgeName(era) + " asks nothing more of the town but its learning: " + left + " of its research project" + (left == 1 ? "" : "s") + " remain" + (left == 1 ? "s" : "") + ".";
        }

        /// <summary>" The Bronze age opens on day 54, once the town has lived 48 days in this one.", when every ask is
        /// met (research and conditions) but the town has not yet lived its time in <paramref name="era"/>
        /// (<see cref="ResearchManager.DwellDaysFor"/>); empty otherwise. Without it the letter reads as if the age
        /// should already have turned.</summary>
        internal static string SeasonLine(EraDef era)
        {
            ResearchManager research = Find.ResearchManager;
            EraDef? next = research.NextEra;
            int opens = research.EraDwellEndsTick;
            if (next == null || research.CurrentEra != era || opens <= Find.TickManager.TicksGame || !era.IsComplete) return "";
            if (era.conditions.Count > 0 && !era.ConditionsMet(EraConditionContext.Now())) return "";
            return " The " + GodManager.AgeName(next) + " opens on day " + GameDay.Number(opens)
                + ", once the town has lived " + ResearchManager.DwellDaysFor(era) + " days in this one.";
        }

        private static void SendStall(EraCondition c, EraDef era, string town, float reading, int days, EraConditionBlocker why)
        {
            string state = God.View.EraConditionLine.StateFor(reading, false, c.Unit);
            string text = "\"" + c.Label + "\" has stood at " + state + " for " + days + " days at " + town + ". "
                + Cap(why.Blocker!) + "."
                + (why.Lever != null ? " " + Cap(why.Lever) + "." : "");
            string label = "The " + GodManager.AgeName(era) + " waits on " + Noun(c);
            Find.LetterStack.ReceiveLetter(label, text, EraGoalLetterDefOf.EraStall);
            Find.Storyteller.RecordChronicle("Stalled: \"" + c.Label + "\" at " + state + " for " + days + " days; " + why.Blocker + ".");
        }

        /// <summary>What the age waits on, as a noun for the stall letter's headline.</summary>
        private static string Noun(EraCondition c) => c switch
        {
            EraCondition_Made m => Thing(m),
            EraCondition_PoweredDays => "its grid",
            EraCondition_Building b => BuildingName(b),
            EraCondition_Housed => "its roofs",
            EraCondition_FoodStores => "its stores",
            EraCondition_Population => "its people",
            _ => "the town",
        };

        private static string Thing(EraCondition_Made m) =>
            m.things.Count > 0 ? m.things[0].label ?? m.things[0].defName : "goods";

        private static string BuildingName(EraCondition_Building b)
        {
            if (b.label != null) return b.label;
            string label = b.things.Count > 0 ? b.things[0].label ?? b.things[0].defName : "building";
            return ("aeiou".IndexOf(char.ToLowerInvariant(label[0])) >= 0 ? "an " : "a ") + label;
        }

        private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>The town the news is about: the first measured settlement's name.</summary>
        internal static string TownName(EraConditionContext context) => TownName(context.Settlements);

        /// <summary>The first of <paramref name="settlements"/> with a name.</summary>
        internal static string TownName(IReadOnlyList<World.Settlement> settlements)
        {
            for (int i = 0; i < settlements.Count; i++)
            {
                string name = settlements[i].name;
                if (!string.IsNullOrEmpty(name)) return name;
            }
            return "the town";
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref eraDefName, "era");
            List<ConditionTrack>? list = tracks;
            Scribe_Collections.Look(ref list, "conditions", LookMode.Deep);
            tracks = list ?? new List<ConditionTrack>();
            Scribe_Values.Look(ref lastDay, "lastDay", -1);
            Factions.RivalEraNotice? r = rivals;
            Scribe_Deep.Look(ref r, "rivals");
            rivals = r ?? new Factions.RivalEraNotice();
        }

        /// <summary>One condition's last reading, when it last moved, which beats are told and the cause its last
        /// stall letter named.</summary>
        private sealed class ConditionTrack : IExposable
        {
            public float reading;
            public int changedAtTick;
            public int announced;
            public string? stallCause;
            public int pendingBeat;
            public int pendingDay;
            public int stallToldTick = -1;

            public void ExposeData()
            {
                Scribe_Values.Look(ref stallToldTick, "stallToldTick", -1);
                Scribe_Values.Look(ref pendingBeat, "pendingBeat");
                Scribe_Values.Look(ref pendingDay, "pendingDay");
                Scribe_Values.Look(ref reading, "reading");
                Scribe_Values.Look(ref changedAtTick, "changedAtTick");
                Scribe_Values.Look(ref announced, "announced");
                Scribe_Values.Look(ref stallCause, "stallCause");
            }
        }
    }

    [DefOf]
    public static class EraGoalLetterDefOf
    {
        /// <summary>An era condition first moved, reached half, or was met (<see cref="EraGoalWatch"/>).</summary>
        public static LetterDef EraMilestone = null!;

        /// <summary>An era condition has stood still for a season, and here is why (<see cref="EraGoalWatch"/>).</summary>
        public static LetterDef EraStall = null!;

        /// <summary>The world has moved into an age the town has not reached (<see cref="Factions.RivalEraNotice"/>).</summary>
        public static LetterDef RivalEraNews = null!;
    }
}
