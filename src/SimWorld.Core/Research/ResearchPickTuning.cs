using SimWorld.Sim;

namespace SimWorld.Research
{
    /// <summary>
    /// How long the next research project stays the player's question after one finishes (host ux-plan 2.2, core
    /// request C3).
    ///
    /// <para/><b>The RimWorld mechanic, and why it is not ported literally.</b> RimWorld idles research when a
    /// project finishes until the player picks the next one: every researcher stands at an empty bench. That
    /// works for a colony whose player is always at the controls. simWorld's civilization keeps going when
    /// nobody is looking (<see cref="ResearchAgenda"/>), and the era arc decides what idling would cost. In the
    /// first two eras research is what puts the first roof up before the first heat wave, so a scholar idle for
    /// hours is a real loss. By the Industrial era a project takes weeks, and a few idle hours do not matter,
    /// but nothing is gained by them either. So the scholars start the agenda's pick straight away, and for this
    /// window the view says the choice is still open: "the scholars have begun X, pick another to change
    /// course". The player loses nothing by changing course late. Progress is kept per project, so hours spent
    /// on the scholars' pick stay banked on it.
    /// </summary>
    public static class ResearchPickTuning
    {
        /// <summary>One in-game day. Unsourced as a literal: long enough to notice at normal speed and short enough
        /// that an ignored question goes quiet on its own, the same span a short choice letter waits.
        /// <c>ResearchPickTests</c> pins the behaviour (open inside the window, closed after it).</summary>
        public const int WindowTicks = GenDate.TicksPerDay;

        /// <summary>The shortest project, in days at the town's pace, worth asking the player to pick
        /// (<c>ResearchManager.PickWorthAsking</c>; an era turn is always asked). Unsourced: two days is the span the
        /// onboarding review named, the point where a pick stops being a daily chore and starts setting the direction
        /// of a stretch of the town's work. Pinned by behaviour in <c>ResearchPickTests</c>. Lane L7.</summary>
        public const float MinDaysWorthAPick = 2f;
    }
}
