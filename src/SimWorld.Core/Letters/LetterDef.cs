using System;
using System.Collections.Generic;
using SimWorld.Defs;

namespace SimWorld.Letters
{
    /// <summary>
    /// Data half of one letter kind (RimWorld: <c>RimWorld.LetterDef</c>): which runtime class to build and,
    /// eventually, how it should draw. SimWorld has no UI layer yet, so the visual knobs RimWorld carries
    /// (bounce/flash animation, the letter's icon color, <c>arriveSound</c>) are not modelled — only
    /// <see cref="letterClass"/>, which decides the object <see cref="Letters.LetterStack"/> builds, survives.
    /// </summary>
    public class LetterDef : Def
    {
        public Type letterClass = typeof(StandardLetter);

        /// <summary>
        /// A letter of this kind is read on its own and never grouped with others: a threat, a death, an era
        /// turn, a decision, a season's or a year's report, an era milestone or stall. Read by
        /// <see cref="Letter.StandsAlone"/>, which both the core's burst fold (<see cref="LetterFoldDef"/>) and the
        /// view's grouping key (<c>LetterView.FoldKind</c>) go by, so the two can never disagree on what stands alone.
        ///
        /// <para/><b>Real-life analogue:</b> an in-tray sorted by a clerk. Routine notes of one kind (caravans in,
        /// a newcomer, a find) go in one folder; a casualty notice, a summons, the quarter's report are each put
        /// on top by themselves, because each asks to be read in full.
        /// </summary>
        public bool standsAlone;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (letterClass == null || !typeof(Letter).IsAssignableFrom(letterClass))
            {
                yield return "letterClass must derive from Letter.";
            }
        }
    }
}
