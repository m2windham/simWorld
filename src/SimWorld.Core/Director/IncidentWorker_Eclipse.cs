using System;
using System.Collections.Generic;
using System.Globalization;

using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Thoughts;

namespace SimWorld.Director
{
    /// <summary>
    /// The sun goes dark at midday, and what that does to people depends on whether anyone told them it would
    /// (backlog 93).
    ///
    /// <para/><b>What this replaces.</b> <see cref="IncidentWorker_Placeholder"/>. "Eclipse" fired 79 times across
    /// the Dec 11 playtest runs and each time left a chronicle line over a day on which nothing happened, which
    /// reads as a bug. RimWorld's own eclipse is a game condition that dims the light for days and starves solar
    /// panels; a real eclipse lasts minutes, and nothing here runs on sunlight that minutes of shade would harm,
    /// so that mechanic is not the one to port.
    ///
    /// <para/><b>What an eclipse really did.</b> It frightened people who did not know it was coming and it
    /// made the reputation of those who did. Herodotus has the Medes and the Lydians stop a battle at the Halys
    /// when day turned to night, and make peace; Babylonian omen lists filled tablets with what an eclipse
    /// foretold for the king, and Chinese court astronomers were punished for failing to foresee one. Once the
    /// sky was tracked (Thales is credited with foretelling the eclipse of 585 BC), an eclipse became a thing to
    /// watch and a proof of what learning could do. So: before the town knows <see cref="SignsDefOf.Astronomy"/>,
    /// a day of unease for everyone; after, a day of pride. Both small, both a day: the dark lasts minutes and
    /// the talk about it a day or so.
    ///
    /// <para/><b>The lever.</b> Astronomy itself. The letter before it names the study that would have warned
    /// them, so the eclipse that frightens a Bronze-age town tells the player what turns the next one round.
    /// </summary>
    public sealed class IncidentWorker_Eclipse : IncidentWorker
    {
        public const string DreadLabel = "Eclipse: the sun went dark";
        public const string ForetoldLabel = "Eclipse: as the scholars foretold";

        /// <summary>The people the most recent firing reached, for a test. Not saved.</summary>
        public int LastReached { get; private set; }

        /// <summary>Whether the most recent firing was foretold. Not saved.</summary>
        public bool LastForetold { get; private set; }

        /// <summary>Somebody has to be there to see it.</summary>
        protected override bool CanFireNowSub(IncidentParms parms) =>
            Townsfolk.Living(parms.target as CivilizationTarget).Count > 0;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms == null) throw new ArgumentNullException(nameof(parms));
            var civ = parms.target as CivilizationTarget;
            List<Pawn> people = Townsfolk.Living(civ);
            if (people.Count == 0) return false;

            // An eclipse draws no dice: whether it was foretold is the town's own learning, and everyone sees it.
            if (Ablation.IsDisabled(def?.defName)) return true;

            bool foretold = Foretold();
            ThoughtDef memory = foretold ? SignsDefOf.EclipseForetold : SignsDefOf.EclipseDread;
            LastReached = Townsfolk.Grant(people, memory);
            LastForetold = foretold;

            World.Settlement? seat = civ!.Seat;
            if (seat != null) parms.location = new EventLocation(seat.tile);

            Letter? letter = Find.LetterStack?.ReceiveLetter(
                foretold ? ForetoldLabel : DreadLabel,
                Text(foretold, PlacesOf(civ), memory),
                foretold ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent);
            if (letter != null) letter.location = parms.location;
            return true;
        }

        /// <summary>Whether the town knows enough of the sky to have seen it coming.</summary>
        public static bool Foretold()
        {
            Research.ResearchProjectDef astronomy = SignsDefOf.Astronomy;
            return astronomy != null && Find.ResearchManager != null && Find.ResearchManager.IsFinished(astronomy);
        }

        /// <summary>The letter's text: what happened, what it did to people, and, before astronomy, what would
        /// have warned them.</summary>
        public static string Text(bool foretold, string places, ThoughtDef memory)
        {
            string mood = MoodWords(memory);
            if (foretold)
            {
                return "The scholars said the sun would go dark today over " + places + ", and at midday it did. The "
                    + "people turned out to watch the moon slide across it, and to see their learning proved. They will "
                    + "be in good spirits about it for a day or so (" + mood + ").";
            }
            return "At midday the sun went dark over " + places + ". Nobody had warned of it: for a few minutes it was "
                + "night, the birds fell silent and the air went cold, and then the light came back. The people are "
                + "shaken and will talk of little else for a day or so (" + mood + "). Nothing else came of it.\n\n"
                + "Scholars who learn " + (SignsDefOf.Astronomy?.label ?? "astronomy") + " can tell when the next one "
                + "will come, and a foretold eclipse is a wonder to watch rather than a terror.";
        }

        private static string PlacesOf(CivilizationTarget civ)
        {
            var names = new List<string>();
            foreach (World.Settlement settlement in civ.Settlements)
            {
                if (!string.IsNullOrEmpty(settlement.name)) names.Add(settlement.name);
            }
            return names.Count == 0 ? "the camp" : SeasonDispatch.ListOf(names, 3);
        }

        /// <summary>"mood -3" or "mood +3", from the memory's own first stage, so the letter never states a number
        /// the content does not hold.</summary>
        internal static string MoodWords(ThoughtDef memory)
        {
            float effect = memory.stages != null && memory.stages.Count > 0 ? memory.stages[0].baseMoodEffect : 0f;
            string sign = effect > 0f ? "+" : "";
            return "mood " + sign + effect.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
