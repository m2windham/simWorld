using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// Builds a <see cref="QuestPart_Tribute"/> gated on the current in-signal, then runs
    /// <see cref="paidNode"/> and <see cref="refusedNode"/> with the slate's in-signal switched to each
    /// branch's own completion signal — so whatever each sub-tree builds only wakes down the branch that
    /// actually happened.
    ///
    /// <para/>The same shape <see cref="QuestNode_Delay"/> uses to hang a sub-tree off a signal, doubled. It
    /// is a <i>runtime</i> branch, which is what this needs and what <see cref="QuestNode_IsSet"/> and
    /// <see cref="QuestNode_IsTrue"/> cannot give: those branch during
    /// <see cref="QuestGen.Generate"/>, on the slate as it stands before the quest has run, and whether a
    /// civilization can meet a demand is not knowable then.
    ///
    /// <para/>Lives in its own file rather than being appended to <c>QuestNode.cs</c>, per this repo's
    /// "add a file rather than edit a shared one" convention — <c>DefLoader</c> resolves a <c>Class=</c>
    /// by full type name and does not care which file it sits in.
    /// </summary>
    public sealed class QuestNode_Tribute : QuestNode
    {
        /// <summary>How much silver is demanded, as a literal.</summary>
        public float? silverAmount;

        /// <summary>When set, the demand is read from this slate variable instead of
        /// <see cref="silverAmount"/> — which is how the shipped script scales the demand with the threat
        /// points the storyteller bought the quest at.</summary>
        public string? silverRef;

        /// <summary>When set, the reprisal raid's points are read from this slate variable
        /// (<see cref="QuestPart_Tribute.reprisalPoints"/>); unset, the raid is sized to the demand itself, as
        /// before backlog 16. The shipped script points it at the figure
        /// <see cref="QuestNode_GetTributeDemander"/> writes before holding the demand to what the town can bear.</summary>
        public string? reprisalRef;

        public string? factionDefName;

        /// <summary>When set, the demanding faction is the one whose <see cref="Factions.Faction.loadID"/> this slate
        /// variable holds — written by <see cref="QuestNode_GetTributeDemander"/>, which is how the shipped script
        /// lets any faction strong or hostile enough make the demand. Takes precedence over
        /// <see cref="factionDefName"/>.</summary>
        public string? factionRef;

        public float goodwillOnPayment;

        public float goodwillOnRefusal;

        public QuestNode? paidNode;

        public QuestNode? refusedNode;

        /// <summary>Run when the demander is gone by the day the demand falls due
        /// (<see cref="QuestPart_Tribute.outSignalLapsed"/>).</summary>
        public QuestNode? lapsedNode;

        /// <summary>
        /// A demand needs someone to make it. With no faction of <see cref="factionDefName"/> in this world — the
        /// shipped solo start, until a rival of that kind emerges — the offer would read "A rival civilization
        /// demands tribute or threatens reprisal" from a sender who does not exist, and refusing it would do
        /// nothing at all: an empty threat the player learns to ignore, and the letter's own "If you refuse"
        /// line ("nothing happens") contradicting its first sentence. So the script is not offered until there
        /// is a rival to enforce it (RimWorld's quest nodes that need a faction fail their test run the same
        /// way when none can be found). Read off the same lookup the reprisal itself uses
        /// (<see cref="QuestPart_Tribute.DemanderInWorld"/>), so the gate and the mechanism cannot disagree.
        ///
        /// <para/>A demand whose demander is chosen at generation (<see cref="factionRef"/>) leaves that question to
        /// the node that chooses (<see cref="QuestNode_GetTributeDemander"/>), whose own dry run asks it first.
        /// </summary>
        protected override bool TestRunInt(Slate slate) =>
            (factionRef != null || QuestPart_Tribute.DemanderInWorld(factionDefName) != null)
            && (paidNode == null || paidNode.TestRun(slate))
            && (refusedNode == null || refusedNode.TestRun(slate))
            && (lapsedNode == null || lapsedNode.TestRun(slate));

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            float silver = silverAmount ?? (silverRef != null ? slate.Get(silverRef, 0f) : 0f);

            // Deliberately NOT scaled by DifficultyDef.questRewardValueFactor. That factor is applied at
            // reward generation (QuestNode_GiveReward) because it is a factor on reward *value*, and a tribute
            // is a cost, not a reward — scaling it here would use one knob for two opposite meanings. A
            // difficulty that wants harsher demands wants its own field, not this one.
            string paidSignal = QuestGen.GenerateNewSignal("tributePaid");
            string refusedSignal = QuestGen.GenerateNewSignal("tributeRefused");
            string lapsedSignal = lapsedNode != null ? QuestGen.GenerateNewSignal("tributeLapsed") : "";
            string? loadId = factionRef != null ? slate.Get<string>(factionRef) : null;

            QuestGen.AddPart(new QuestPart_Tribute
            {
                inSignal = CurrentInSignal,
                silverDemanded = silver,
                reprisalPoints = reprisalRef != null ? slate.Get(reprisalRef, 0f) : 0f,
                factionDefName = loadId != null ? DemanderDefName(loadId) ?? factionDefName : factionDefName,
                factionLoadId = loadId,
                goodwillOnPayment = goodwillOnPayment,
                goodwillOnRefusal = goodwillOnRefusal,
                outSignalPaid = paidSignal,
                outSignalRefused = refusedSignal,
                outSignalLapsed = lapsedSignal,
            });

            // Each branch is generated with its own in-signal, and the slate is put back afterwards so a node
            // following this one in a sequence is not left inside the refused branch.
            string resumeSignal = CurrentInSignal;

            slate.Set("inSignal", paidSignal);
            paidNode?.Run();

            slate.Set("inSignal", refusedSignal);
            refusedNode?.Run();

            if (lapsedNode != null)
            {
                slate.Set("inSignal", lapsedSignal);
                lapsedNode.Run();
            }

            slate.Set("inSignal", resumeSignal);
        }

        /// <summary>The kind of the faction with <paramref name="loadId"/>, kept on the part beside the id so a reader
        /// that only knows kinds (the offer's "an outlander civilization" fallback) still has one.</summary>
        private static string? DemanderDefName(string loadId)
        {
            foreach (SimWorld.Factions.Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.loadID == loadId) return f.def.defName;
            }
            return null;
        }
    }
}
