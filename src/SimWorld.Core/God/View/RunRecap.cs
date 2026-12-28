using System;
using System.Collections.Generic;

using SimWorld.Pawns;

namespace SimWorld.God.View
{
    /// <summary>Where a run's story stands.</summary>
    public enum RecapOutcome
    {
        /// <summary>The story goes on: the recap is the story so far.</summary>
        InProgress,

        /// <summary>No one is left. The player did not succeed.</summary>
        Lost,

        /// <summary>The player took an ending (<see cref="RecapEnding"/> says which).</summary>
        Ended,
    }

    /// <summary>Which ending the player took, or none.</summary>
    public enum RecapEnding
    {
        None,

        /// <summary>The town reached the last age and the player closed its story there.</summary>
        LastAge,

        /// <summary>The town finished its great work and the player closed its story there.</summary>
        GreatWork,
    }

    /// <summary>What took the last of a lost town's people, as best the chronicle can tell.</summary>
    public enum RecapCause
    {
        Unknown,
        Hunger,
        Cold,
        Heat,
        Raid,
        Sickness,
        Wounds,
        OldAge,
        Childbirth,
    }

    /// <summary>What sort of moment a <see cref="RecapHighlight"/> is. A host draws an icon per kind.</summary>
    public enum RecapHighlightKind
    {
        /// <summary>The town is founded. Always the first highlight of the first chapter.</summary>
        Founding,

        /// <summary>The first of something: the first raid, the first birth, the first treaty.</summary>
        First,

        /// <summary>A close call: a raid held against the odds, a near miss.</summary>
        CloseCall,

        /// <summary>The town fell by a third and grew back.</summary>
        Comeback,

        /// <summary>A day of many deaths, or the heaviest blow the town took.</summary>
        GreatLoss,

        /// <summary>A death the chronicle singled out.</summary>
        Death,

        /// <summary>A person remembered for who they were: the oldest ever, the last of the founders.</summary>
        Renown,

        /// <summary>The story's end: the town lost, or the ending the player took. Always the last highlight.</summary>
        End,

        /// <summary>The town's great work finished (<see cref="GreatWorks.GreatWorkProject"/>).</summary>
        GreatWork,
    }

    /// <summary>One moment worth showing at the end of a run.</summary>
    public sealed class RecapHighlight
    {
        internal RecapHighlight(int tick, RecapHighlightKind kind, string category, string title, string line,
            string person, string place, EventLocationView? location, IReadOnlyList<int> involvedThingIds)
        {
            Tick = tick;
            Day = Sim.GameDay.Number(tick);
            Kind = kind;
            Category = category;
            Title = title;
            Line = line;
            Person = person;
            Place = place;
            Location = location;
            InvolvedThingIds = involvedThingIds;
        }

        public int Tick { get; }

        /// <summary>The day it happened, counted from 1.</summary>
        public int Day { get; }

        public RecapHighlightKind Kind { get; }

        /// <summary>The chronicle's category for it (<see cref="ChronicleLine.Category"/>): "Birth", "Death", an
        /// incident's defName. Empty for the founding and the end.</summary>
        public string Category { get; }

        /// <summary>A short headline: "First raid", "Worst day", "Ash died".</summary>
        public string Title { get; }

        /// <summary>One plain sentence under the headline.</summary>
        public string Line { get; }

        /// <summary>The person it is about, by name, or empty.</summary>
        public string Person { get; }

        /// <summary>The town or place it happened in, by name, or empty.</summary>
        public string Place { get; }

        /// <summary>Where it happened, for a mark on the map; null when nowhere in particular.</summary>
        public EventLocationView? Location { get; }

        /// <summary>Thing ids of the people it is about, where the chronicle recorded them.</summary>
        public IReadOnlyList<int> InvolvedThingIds { get; }
    }

    /// <summary>One age of the town's life: a step the host walks the player through.</summary>
    public sealed class RecapChapter
    {
        internal RecapChapter(int index, string? eraDefName, string label, int startTick, int endTick,
            IReadOnlyList<RecapHighlight> highlights)
        {
            Index = index;
            EraDefName = eraDefName;
            Label = label;
            StartTick = startTick;
            EndTick = endTick;
            StartDay = Sim.GameDay.Number(startTick);
            EndDay = Sim.GameDay.Number(endTick);
            Highlights = highlights;
        }

        /// <summary>0 for the age the town was founded in, then one more per age.</summary>
        public int Index { get; }

        /// <summary>The era's defName; null for an age past the end of the ladder.</summary>
        public string? EraDefName { get; }

        /// <summary>The age's name: "Agrarian", "Bronze age".</summary>
        public string Label { get; }

        public int StartTick { get; }

        /// <summary>The tick the age gave way to the next, or the story's end (or now) for the last.</summary>
        public int EndTick { get; }

        /// <summary>The day the age began, counted from 1.</summary>
        public int StartDay { get; }

        /// <summary>The age's last day: the day the next began, or the story's end (or today) for the last.</summary>
        public int EndDay { get; }

        /// <summary>The age's highlights in the order they happened.</summary>
        public IReadOnlyList<RecapHighlight> Highlights { get; }
    }

    /// <summary>Who a <see cref="RecapPerson"/> is remembered as.</summary>
    public enum RecapRole
    {
        /// <summary>The last of the band that founded the town.</summary>
        Founder,

        /// <summary>The oldest person the town ever knew.</summary>
        LongestLived,

        /// <summary>The person the chronicle names most often.</summary>
        MostRemembered,
    }

    /// <summary>One person the recap remembers.</summary>
    public sealed class RecapPerson
    {
        internal RecapPerson(RecapRole role, string name, string line, int tick)
        {
            Role = role;
            Name = name;
            Line = line;
            Tick = tick;
            Day = Sim.GameDay.Number(tick);
        }

        public RecapRole Role { get; }

        public string Name { get; }

        /// <summary>One plain sentence about them.</summary>
        public string Line { get; }

        public int Tick { get; }

        /// <summary>The day the chronicle last noted them, counted from 1.</summary>
        public int Day { get; }
    }

    /// <summary>One number for the totals row. <see cref="Key"/> is a fixed handle the host draws an icon for.</summary>
    public sealed class RecapStat
    {
        internal RecapStat(string key, string label, int value)
        {
            Key = key;
            Label = label;
            Value = value;
        }

        /// <summary>"peak", "born", "died", "raids", "built", "research", "ages", "days".</summary>
        public string Key { get; }

        /// <summary>A short label for a tooltip: "Most people", "Born".</summary>
        public string Label { get; }

        public int Value { get; }
    }

    /// <summary>The run in numbers.</summary>
    public sealed class RecapTotals
    {
        internal RecapTotals(int peakPopulation, int births, int deaths, IReadOnlyList<DeathCauseLine> deathsByCause,
            int raidsMet, int raidsWithstood, int built, int researchCompleted, int agesReached, int comebacks, int daysLived)
        {
            PeakPopulation = peakPopulation;
            Births = births;
            Deaths = deaths;
            DeathsByCause = deathsByCause;
            RaidsMet = raidsMet;
            RaidsWithstood = raidsWithstood;
            Built = built;
            ResearchCompleted = researchCompleted;
            AgesReached = agesReached;
            Comebacks = comebacks;
            DaysLived = daysLived;
            Stats = new[]
            {
                new RecapStat("peak", "Most people", peakPopulation),
                new RecapStat("born", "Born", births),
                new RecapStat("died", "Died", deaths),
                new RecapStat("raids", "Raids beaten off", raidsWithstood),
                new RecapStat("built", "Buildings raised", built),
                new RecapStat("research", "Discoveries", researchCompleted),
                new RecapStat("ages", "Ages", agesReached),
                new RecapStat("days", "Days", daysLived),
            };
        }

        /// <summary>The most people the town held at once.</summary>
        public int PeakPopulation { get; }

        public int Births { get; }

        public int Deaths { get; }

        /// <summary>Deaths by cause, the commonest first; causes that killed nobody are left out.</summary>
        public IReadOnlyList<DeathCauseLine> DeathsByCause { get; }

        /// <summary>Raids that came at the town.</summary>
        public int RaidsMet { get; }

        /// <summary>Raids the town beat off; never more than <see cref="RaidsMet"/>.</summary>
        public int RaidsWithstood { get; }

        /// <summary>Buildings the town's people raised: each one a townsperson would name, not each length of wall
        /// or fence (<see cref="Building.NamedBuildings"/>).</summary>
        public int Built { get; }

        /// <summary>Research finished after the founding.</summary>
        public int ResearchCompleted { get; }

        public int AgesReached { get; }

        /// <summary>Times the town fell by a third and grew back.</summary>
        public int Comebacks { get; }

        public int DaysLived { get; }

        /// <summary>The numbers above as a row, in a fixed order, each with an icon handle.</summary>
        public IReadOnlyList<RecapStat> Stats { get; }
    }

    /// <summary>
    /// The story of one run, for the screen at its end (or a "story so far" while it goes on): the outcome, a
    /// headline and a closing line, the town's ages as chapters with their highlights, the people it remembers, and
    /// its totals. Values only; every handle is a defName. Built by <see cref="GodViewSnapshot.Recap"/>.
    ///
    /// <para/>The chapters are the walk-through: a host shows one age at a time, oldest first, and steps through its
    /// highlights. <see cref="Highlights"/> is the same moments as one list, for a host that draws a timeline.
    /// </summary>
    public sealed class RunRecap
    {
        internal RunRecap(RecapOutcome outcome, RecapEnding ending, string townName, int foundedTick, int endTick,
            RecapCause cause, string headline, string closingLine, IReadOnlyList<RecapChapter> chapters,
            IReadOnlyList<RecapPerson> people, RecapTotals totals)
        {
            Outcome = outcome;
            Ending = ending;
            TownName = townName;
            FoundedTick = foundedTick;
            EndTick = endTick;
            FoundedDay = Sim.GameDay.Number(foundedTick);
            EndDay = Sim.GameDay.Number(endTick);
            Cause = cause;
            Headline = headline;
            ClosingLine = closingLine;
            Chapters = chapters;
            People = people;
            Totals = totals;
            var all = new List<RecapHighlight>();
            for (int i = 0; i < chapters.Count; i++) all.AddRange(chapters[i].Highlights);
            Highlights = all;
        }

        public RecapOutcome Outcome { get; }

        /// <summary>True when the town was lost: the player did not succeed.</summary>
        public bool IsLoss => Outcome == RecapOutcome.Lost;

        public RecapEnding Ending { get; }

        public string TownName { get; }

        public int FoundedTick { get; }

        /// <summary>The tick the story ended, or the tick the recap was read while it goes on.</summary>
        public int EndTick { get; }

        /// <summary>The day the town was founded, counted from 1.</summary>
        public int FoundedDay { get; }

        /// <summary>The day the story ended, or today while it goes on.</summary>
        public int EndDay { get; }

        /// <summary>For a lost town, what took the last of its people; <see cref="RecapCause.Unknown"/> otherwise.</summary>
        public RecapCause Cause { get; }

        /// <summary>Two or three words for the top of the screen: "Town lost", "Story complete", "Story so far".</summary>
        public string Headline { get; }

        /// <summary>The last line of the story: "Ashford did not survive. Hunger took the last of them."</summary>
        public string ClosingLine { get; }

        /// <summary>One chapter per age, oldest first.</summary>
        public IReadOnlyList<RecapChapter> Chapters { get; }

        /// <summary>Every chapter's highlights in order, the founding first and the end last.</summary>
        public IReadOnlyList<RecapHighlight> Highlights { get; }

        /// <summary>The founder, the longest-lived and the most remembered, where the chronicle knows them.</summary>
        public IReadOnlyList<RecapPerson> People { get; }

        public RecapTotals Totals { get; }
    }

    /// <summary>Whether the player may end the town's story now (<see cref="GodCommands.EndStory"/>).</summary>
    public sealed class EndingOption
    {
        internal EndingOption(bool available, RecapEnding kind, string label, string reason)
        {
            Available = available;
            Kind = kind;
            Label = label;
            Reason = reason;
        }

        /// <summary>True when <see cref="GodCommands.EndStory"/> would end the story.</summary>
        public bool Available { get; }

        /// <summary>The ending on offer, or <see cref="RecapEnding.None"/>.</summary>
        public RecapEnding Kind { get; }

        /// <summary>The button's name: "End this town's story".</summary>
        public string Label { get; }

        /// <summary>Why not, or a line for beside the button when it is offered. Show it verbatim.</summary>
        public string Reason { get; }
    }

    internal static class RecapCauseText
    {
        /// <summary>The second sentence of a lost town's closing line, or empty when the cause is unknown.</summary>
        internal static string Sentence(RecapCause cause)
        {
            switch (cause)
            {
                case RecapCause.Hunger: return "Hunger took the last of them.";
                case RecapCause.Cold: return "The cold took the last of them.";
                case RecapCause.Heat: return "The heat took the last of them.";
                case RecapCause.Raid: return "Raiders took the last of them.";
                case RecapCause.Sickness: return "Sickness took the last of them.";
                case RecapCause.Wounds: return "Their wounds took the last of them.";
                case RecapCause.OldAge: return "The last of them died of old age.";
                case RecapCause.Childbirth: return "The last of them died in childbirth.";
                default: return "";
            }
        }

        /// <summary>What a death of <paramref name="cause"/> is called in a plain line: "hunger", "sickness".</summary>
        internal static string Of(DeathCause cause)
        {
            switch (cause)
            {
                case DeathCause.Age: return "old age";
                case DeathCause.Starvation: return "hunger";
                case DeathCause.Disease: return "sickness";
                case DeathCause.Injury: return "wounds";
                case DeathCause.Exposure: return "exposure";
                case DeathCause.Childbirth: return "childbirth";
                default: return "";
            }
        }

        internal static string Cap(string s) =>
            string.IsNullOrEmpty(s) ? s ?? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
