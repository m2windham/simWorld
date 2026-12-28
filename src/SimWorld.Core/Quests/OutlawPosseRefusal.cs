namespace SimWorld.Quests
{
    /// <summary>
    /// Why a posse offer cannot be taken up now (<see cref="QuestAcceptRefusal"/>): the band it was offered against is
    /// no longer loose. A posse is offered after a robbery and waits on the town's answer; by the time the town says yes,
    /// a pardon may have broken the band, or it may have spent itself on the town. Riding out after a band that is not
    /// there is not an unwise choice the game should let the player make, it is one that cannot happen (Dec 28 review:
    /// nothing locked the answers against each other). A band that is merely paid to keep off the roads is still out
    /// there, and hunting it is the player's call.
    /// </summary>
    public static class OutlawPosseRefusal
    {
        /// <summary>The refusal, word for word.</summary>
        public const string NoBand = "No outlaw band is loose on the roads to hunt.";

        /// <summary>The reason <paramref name="quest"/>, a posse offer, cannot be accepted now, or null when it can or is
        /// not a posse offer.</summary>
        public static string? For(Quest quest)
        {
            if (quest == null) return null;
            foreach (QuestPart part in quest.PartsListForReading)
            {
                if (part is QuestPart_OutlawPosse)
                {
                    return Sim.Find.Storyteller.raidAftermath.Outlaws.BandLoose ? null : NoBand;
                }
            }
            return null;
        }
    }
}
