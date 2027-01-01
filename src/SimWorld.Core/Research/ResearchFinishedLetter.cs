using System.Collections.Generic;
using System.Globalization;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// Tells the player a research project is done (RimWorld: <c>ResearchManager.FinishProject</c>'s
    /// "ResearchFinished" message when research work completes a project). Only work that completes a project
    /// is announced: a scenario granting its starting technology, or a debug finish, is not news, and an
    /// Agrarian start would otherwise open on a pile of letters for projects nobody watched being learned.
    ///
    /// <para/><b>A letter only for what changes the town.</b> A project gets a letter of its own when it puts
    /// something in reach (a building, an item or a piece of work whose research is now all done, named by
    /// <see cref="ResearchProjectDef.UnlockedDefs"/>, at most three), or when it finishes the learning of its
    /// age. Every other project is a step toward one of those and goes in the season's dispatch
    /// (<see cref="SeasonDispatch"/>). In the Dec 11 playtest three letters in four announced a step that opened
    /// nothing, and research was 164 of 383 letters in a run.
    ///
    /// <para/><b>Real-life analogue:</b> discoveries reached a court in batches; only the plough, the press or
    /// the steam engine made news alone, and what made it news was what it let people do.
    /// </summary>
    public static class ResearchFinishedLetter
    {
        /// <summary>How many things a letter names before saying "and N more".</summary>
        public const int MaxNamed = 3;

        /// <summary>The start of every research letter's title. The host's research notice cuts it off to read
        /// "Research done: Fire", so the title must be exactly this and the project's name, nothing else: a
        /// second prefix here shows up on screen as "Research done: Discovery: Fire".</summary>
        public const string LabelPrefix = "Research finished: ";

        /// <summary>Sends the letter for <paramref name="project"/>, finished by research work, or puts it in
        /// the season's dispatch when it opens nothing.</summary>
        public static void Send(ResearchProjectDef project, Pawn? researcher)
        {
            string name = project.label != null ? project.LabelCap : project.defName;
            var things = new List<string>();
            var works = new List<string>();
            OpensNow(project, things, works);
            EraDef? finishedEra = EraFinishedBy(project);
            bool notable = things.Count + works.Count > 0 || finishedEra != null;

            Find.Storyteller.yearReckoning.NoteDiscovery(name, notable);
            if (!notable)
            {
                Find.Storyteller.seasonDispatch.NoteDiscovery(name, NoteFor(project));
                return;
            }

            string text = Credit(name, researcher);
            text += OpensText(things, works);
            if (finishedEra != null)
            {
                text += " " + EraLine(finishedEra);
            }
            Letters.Letter? letter = Find.LetterStack.ReceiveLetter(LabelPrefix + name, text, ResearchLetterDefOf.ResearchFinished);
            if (letter != null) letter.subjectDefName = project.defName;
        }

        /// <summary>
        /// Who worked it out, in a sentence. A scholar who died before the work came in is not said to have worked it
        /// out today: round 6 review, hands-off seed 101, day 7, "Eastwick has worked out Cooking" came the hour after
        /// Eastwick's death letter. The others finished it from what they left, as a dead scholar's notes are.
        /// </summary>
        internal static string Credit(string name, Pawn? researcher)
        {
            if (researcher == null) return $"{name} has been worked out.";
            if (researcher.Dead) return $"{name} has been worked out, from what {researcher.Label} left unfinished.";
            return $"{researcher.Label} has worked out {name}.";
        }

        /// <summary>What <paramref name="project"/> put in reach just now: every def naming it whose research is
        /// now all finished. Things (buildings, items) and works (recipes) are kept apart because one reads as a
        /// noun and the other as something people do. Each label once.</summary>
        public static void OpensNow(ResearchProjectDef project, List<string> things, List<string> works)
        {
            var seen = new HashSet<string>();
            foreach (IResearchUnlockable unlockable in project.UnlockedDefs)
            {
                if (unlockable is ThingDef thing)
                {
                    if (!thing.IsResearchFinished) continue;
                    string label = thing.label ?? thing.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.BuildingPlanDef plan)
                {
                    // A public building's plan (a shrine, a smith's workshop): the town can raise it now.
                    if (!plan.IsResearchFinished) continue;
                    string label = plan.label ?? plan.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.HomeBlockDef block)
                {
                    // A block of homes (row houses, a tenement): a crowded town can build it now.
                    if (!block.IsResearchFinished) continue;
                    string label = block.label ?? block.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.DwellingDef dwelling)
                {
                    // A house plan: Windbreak shelters opens the windbreak hut, and the era's own condition (half
                    // the people under their own roof) waits on it, so it is never "nothing new to build".
                    if (!dwelling.IsResearchFinished) continue;
                    string label = dwelling.label ?? dwelling.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is RecipeDef recipe)
                {
                    if (!recipe.AvailableNow) continue;
                    string label = recipe.label ?? recipe.defName;
                    if (seen.Add(label)) works.Add(label);
                }
            }
        }

        /// <summary>
        /// What <paramref name="project"/>, finished and opening nothing at once, does, for the season's dispatch
        /// (<see cref="DiscoveryNote"/>). Read off the project and nothing else, in this order:
        /// <list type="bullet">
        /// <item>it names a building, item, house plan or recipe of its own that still waits on other learning:
        /// a step toward that (<see cref="DiscoveryKind.Step"/>), naming it;</item>
        /// <item>otherwise its age's learning is not complete without it (on the age's spine, or every project of an
        /// age that has no spine): it counts toward that age (<see cref="DiscoveryKind.Age"/>);</item>
        /// <item>otherwise, where it changes the town's life (<see cref="ResearchEffects"/>), what it brings
        /// (<see cref="DiscoveryKind.Effect"/>);</item>
        /// <item>otherwise it opens nothing to build or make, now or later (<see cref="DiscoveryKind.Nothing"/>).</item>
        /// </list>
        /// Most of the tree is in the last two: a project with no building, recipe or plan of its own is a rung of its
        /// age's learning or a leaf. The dispatch used to promise each of them a later unlock ("yet"); a letter that
        /// says what does not happen is worse than one that says less.
        /// </summary>
        public static DiscoveryNote NoteFor(ResearchProjectDef project)
        {
            var things = new List<string>();
            var works = new List<string>();
            WaitingOnMore(project, things, works);
            if (things.Count + works.Count > 0) return DiscoveryNote.StepToward(things, works);
            EraDef? era = project.era;
            if (era != null && !era.IsComplete)
            {
                IReadOnlyList<ResearchProjectDef> spine = era.SpineProjects;
                bool needed = spine.Count == 0;
                for (int i = 0; !needed && i < spine.Count; i++) needed = spine[i] == project;
                if (needed) return DiscoveryNote.CountsToward(AgeOf(era));
            }
            List<string> effects = ResearchEffects.Of(project);
            if (effects.Count > 0) return DiscoveryNote.Brings(Letters.SeasonDispatch.ListOf(effects, 3));
            return DiscoveryNote.OpensNothing;
        }

        /// <summary>What names <paramref name="project"/> among its research and still waits on other learning:
        /// the other half of <see cref="OpensNow"/>.</summary>
        public static void WaitingOnMore(ResearchProjectDef project, List<string> things, List<string> works)
        {
            var seen = new HashSet<string>();
            foreach (IResearchUnlockable unlockable in project.UnlockedDefs)
            {
                if (unlockable is ThingDef thing)
                {
                    if (thing.IsResearchFinished) continue;
                    string label = thing.label ?? thing.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.BuildingPlanDef plan)
                {
                    if (plan.IsResearchFinished) continue;
                    string label = plan.label ?? plan.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.HomeBlockDef block)
                {
                    if (block.IsResearchFinished) continue;
                    string label = block.label ?? block.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is SimWorld.Building.DwellingDef dwelling)
                {
                    if (dwelling.IsResearchFinished) continue;
                    string label = dwelling.label ?? dwelling.defName;
                    if (seen.Add(label)) things.Add(label);
                }
                else if (unlockable is RecipeDef recipe)
                {
                    if (recipe.AvailableNow) continue;
                    string label = recipe.label ?? recipe.defName;
                    if (seen.Add(label)) works.Add(label);
                }
            }
        }

        /// <summary>" Now within reach: kiln and clay jar. Our people can now smith a knife." At most
        /// <see cref="MaxNamed"/> labels in all, then "and N more".</summary>
        public static string OpensText(List<string> things, List<string> works)
        {
            int total = things.Count + works.Count;
            int thingsShown = System.Math.Min(things.Count, MaxNamed);
            int worksShown = System.Math.Min(works.Count, MaxNamed - thingsShown);
            int hidden = total - thingsShown - worksShown;
            string? more = hidden > 0 ? hidden.ToString(CultureInfo.InvariantCulture) + " more" : null;

            string text = "";
            if (thingsShown > 0)
            {
                text += " Now within reach: " + Join(things, thingsShown, worksShown == 0 ? more : null) + ".";
            }
            if (worksShown > 0)
            {
                text += " Our people can now " + Join(works, worksShown, more) + ".";
            }
            return text;
        }

        private static string Join(List<string> items, int count, string? more)
        {
            var shown = items.GetRange(0, count);
            if (more != null) shown.Add(more);
            return SeasonDispatch.ListOf(shown, shown.Count);
        }

        /// <summary>
        /// The letter's line for an age whose learning <paramref name="finished"/> just completed, read against the
        /// age the town is in (backlog item 99). Learning is not living: a camp that has finished the Agrarian age's
        /// learning while it still sleeps in the open has not entered the Agrarian age, and "That completes the
        /// learning of the Agrarian age" alone read as if it had. So:
        /// <list type="bullet">
        /// <item>an age ahead of the town's: "..., though the town still lives in the Sticks and stones age.";</item>
        /// <item>the age the town has just left by this finish: "..., and with it the town enters the Bronze age.";</item>
        /// <item>the town's own age, every ask met but its season not yet lived: the day the next age opens;</item>
        /// <item>otherwise the plain line.</item>
        /// </list>
        /// </summary>
        public static string EraLine(EraDef finished)
        {
            string line = "That completes the learning of the " + AgeOf(finished);
            ResearchManager research = Find.ResearchManager;
            EraDef? current = research.CurrentEra;
            if (current == null || current == finished) return line + "." + (current == null ? "" : EraGoalWatch.SeasonLine(current));
            if (finished.order > current.order) return line + ", though the town still lives in the " + AgeOf(current) + ".";
            if (finished.order == current.order - 1 && research.EraEnteredTick == Find.TickManager.TicksGame)
            {
                return line + ", and with it the town enters the " + AgeOf(current) + ".";
            }
            return line + ".";
        }

        private static string AgeOf(EraDef era) =>
            Director.YearReckoning.AgeName(era.label != null ? era.LabelCap : era.defName);

        /// <summary>The age whose learning <paramref name="project"/> just completed, or null. A project
        /// finishes an age when it is on the age's spine and the spine is now complete; an age with no spine
        /// is complete when all of it is learned.</summary>
        public static EraDef? EraFinishedBy(ResearchProjectDef project)
        {
            EraDef? era = project.era;
            if (era == null || !era.IsComplete) return null;
            IReadOnlyList<ResearchProjectDef> spine = era.SpineProjects;
            if (spine.Count == 0) return era;
            for (int i = 0; i < spine.Count; i++)
            {
                if (spine[i] == project) return era;
            }
            return null;
        }
    }

    [DefOf]
    public static class ResearchLetterDefOf
    {
        /// <summary>A research project has been completed by research work.</summary>
        public static LetterDef ResearchFinished = null!;
    }
}
