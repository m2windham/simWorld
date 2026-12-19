using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// Writes why a raid changed its mind into the chronicle, and sends no letter (lane L3, boredom C5).
    ///
    /// <para/><b>Why not <see cref="TransitionAction_Message"/>.</b> That action sends a letter as well. On the Dec 11
    /// playtests every one of 154 raids produced a "Raiders fleeing" letter, and on chaotic-99 day 71 one raid gave
    /// "Raiders leaving" and "Raiders fleeing" on top of twenty death letters, none of them saying what the raid had
    /// cost. The band leaving is now told once, in the raid's account (<see cref="Director.RaidAccounts"/>), which
    /// says what broke them alongside who fell and what was taken. A garrison sent one report per action, not one
    /// per phase of it.
    ///
    /// <para/>The chronicle line is unchanged, <c>label: message</c>, so <see cref="Director.MomentCurator"/> still
    /// remembers the first raid ever to break.
    /// </summary>
    public sealed class TransitionAction_Chronicle : TransitionAction
    {
        public readonly string label;
        public readonly string message;

        public TransitionAction_Chronicle(string label, string message)
        {
            this.label = label;
            this.message = message;
        }

        public override void DoAction(Transition trans)
        {
            Find.Storyteller?.RecordChronicle(label + ": " + message);
        }
    }
}
