using System;
using System.Collections.Generic;

namespace SimWorld.Letters
{
    /// <summary>What a finished research project that opened nothing at once does, as the season's dispatch says it
    /// (<see cref="SeasonDispatch"/>).</summary>
    public enum DiscoveryKind
    {
        /// <summary>Not known: a bare label, or a save from before the dispatch kept what a discovery does. The
        /// dispatch names it and claims nothing about it.</summary>
        Unknown,

        /// <summary>It names things or work of its own that still wait on other learning: a real step toward them.</summary>
        Step,

        /// <summary>It opens nothing of its own, and the learning of its age is not done without it.</summary>
        Age,

        /// <summary>It opens nothing to build or make, now or later, and its age's learning does not wait on it.</summary>
        Nothing,

        /// <summary>It opens nothing to build or make, but changes the town's life (<see cref="Research.ResearchEffects"/>):
        /// <see cref="DiscoveryNote.Detail"/> says how.</summary>
        Effect,
    }

    /// <summary>
    /// One discovery's place in the season's dispatch: the claim the letter may make about it, worked out from the
    /// project itself when it finished (<see cref="Research.ResearchFinishedLetter.NoteFor"/>).
    ///
    /// <para/><b>Why it is kept.</b> The dispatch used to say of every such project that it "opens nothing new to
    /// build or make yet". The "yet" promised a later unlock, and for most of the tree there is none: most projects
    /// carry no building, recipe or plan of their own and matter as a step in the age's learning or not at all.
    /// A letter must never say what does not happen, so the claim is made only when the project carries it.
    /// </summary>
    public readonly struct DiscoveryNote
    {
        private const char Separator = '|';

        private DiscoveryNote(DiscoveryKind kind, string detail)
        {
            Kind = kind;
            Detail = detail;
        }

        public DiscoveryKind Kind { get; }

        /// <summary>For <see cref="DiscoveryKind.Step"/>, the things and work it goes toward, encoded
        /// (<see cref="Things"/>, <see cref="Works"/>); for <see cref="DiscoveryKind.Age"/>, the age's name
        /// ("Bronze age"); empty otherwise.</summary>
        public string Detail { get; }

        public static readonly DiscoveryNote None = new DiscoveryNote(DiscoveryKind.Unknown, "");

        public static readonly DiscoveryNote OpensNothing = new DiscoveryNote(DiscoveryKind.Nothing, "");

        /// <summary>Opens nothing to build or make, but brings <paramref name="what"/> ("fewer small children dying
        /// young").</summary>
        public static DiscoveryNote Brings(string what) => new DiscoveryNote(DiscoveryKind.Effect, what ?? "");

        /// <summary>A step toward <paramref name="things"/> (buildings, items, house plans) and
        /// <paramref name="works"/> (recipes), each still waiting on other learning.</summary>
        public static DiscoveryNote StepToward(IReadOnlyList<string> things, IReadOnlyList<string> works)
        {
            var parts = new List<string>(things.Count + works.Count);
            for (int i = 0; i < things.Count; i++) parts.Add("t:" + Clean(things[i]));
            for (int i = 0; i < works.Count; i++) parts.Add("w:" + Clean(works[i]));
            return new DiscoveryNote(DiscoveryKind.Step, string.Join(Separator.ToString(), parts));
        }

        /// <summary>Counts toward the learning of <paramref name="ageName"/> ("Bronze age").</summary>
        public static DiscoveryNote CountsToward(string ageName) => new DiscoveryNote(DiscoveryKind.Age, ageName ?? "");

        /// <summary>The things a <see cref="DiscoveryKind.Step"/> goes toward.</summary>
        public IEnumerable<string> Things => Parts("t:");

        /// <summary>The work a <see cref="DiscoveryKind.Step"/> goes toward.</summary>
        public IEnumerable<string> Works => Parts("w:");

        private IEnumerable<string> Parts(string prefix)
        {
            if (Kind != DiscoveryKind.Step || string.IsNullOrEmpty(Detail)) yield break;
            foreach (string part in Detail.Split(Separator))
            {
                if (part.StartsWith(prefix, StringComparison.Ordinal)) yield return part.Substring(prefix.Length);
            }
        }

        private static string Clean(string label) => (label ?? "").Replace(Separator, ' ');

        /// <summary>The saved form of <see cref="Kind"/>.</summary>
        public string KindKey => Kind switch
        {
            DiscoveryKind.Step => "step",
            DiscoveryKind.Age => "age",
            DiscoveryKind.Nothing => "none",
            DiscoveryKind.Effect => "effect",
            _ => "",
        };

        /// <summary>A note read back from its saved <see cref="KindKey"/> and <see cref="Detail"/>.</summary>
        public static DiscoveryNote FromSaved(string? kindKey, string? detail)
        {
            DiscoveryKind kind = kindKey switch
            {
                "step" => DiscoveryKind.Step,
                "age" => DiscoveryKind.Age,
                "none" => DiscoveryKind.Nothing,
                "effect" => DiscoveryKind.Effect,
                _ => DiscoveryKind.Unknown,
            };
            return new DiscoveryNote(kind, kind == DiscoveryKind.Unknown ? "" : detail ?? "");
        }
    }
}
