using SimWorld.Director;
using SimWorld.Sim;

namespace SimWorld.Quests
{
    /// <summary>
    /// Picks who demands a tribute and sets the demand's size, before anything else in the quest is built
    /// (RimWorld's quest scripts open the same way: a <c>QuestNode_GetFaction</c> chooses the asker and stores it
    /// on the slate, and every later node reads it from there). Who may demand, how the figure scales and how one
    /// is chosen are <see cref="TributeDemanders"/>'s.
    ///
    /// <para/>Writes, under <see cref="storeAs"/> plus a suffix:
    /// <list type="bullet">
    /// <item><c>storeAs</c>: the demander's <see cref="Factions.Faction.loadID"/>, which
    /// <see cref="QuestNode_Tribute.factionRef"/> reads, so the part holds this one faction and not "the first of
    /// its kind".</item>
    /// <item><c>storeAs_name</c> and <c>storeAs_reason</c>: its name and why it can make the demand, for the
    /// letter (<see cref="QuestNode_Letter"/> fills <c>[storeAs_name]</c> and <c>[storeAs_reason]</c>).</item>
    /// <item><see cref="demandStoreAs"/>: the threat points from <see cref="pointsRef"/> times this demander's
    /// <see cref="TributeDemanders.DemandFactor"/>, held to what the treasury can bear
    /// (<see cref="TributeBurden.Demand"/>, backlog 16).</item>
    /// <item><see cref="demandStoreAs"/> plus <c>_reprisal</c>: the unheld figure, which sizes the reprisal raid
    /// (<see cref="QuestNode_Tribute.reprisalRef"/>).</item>
    /// </list>
    ///
    /// <para/>The dry run fails when nobody could demand anything at these points from what the town holds, so
    /// the script is not offered at all (PR 116's rule: a demand needs someone real to make it).
    ///
    /// <para/><b>Points.</b> A quest offer reaches here through <see cref="IncidentWorker_GiveQuest"/>, whose
    /// category is not a threat, so <see cref="StorytellerUtility.DefaultParmsNow"/> hands it no points and the
    /// slate's <c>points</c> is 0. Before this node, every tribute in a running game demanded 0 silver for that
    /// reason. A tribute is a threat priced in silver, so when the slate carries no points this node reads the
    /// civilization's threat points now (<see cref="StorytellerUtility.DefaultThreatPointsNow"/>), the same
    /// figure a raid on it would be sized by. Points the slate does carry (a test, or a caller that priced the
    /// threat itself) are used as given.
    /// </summary>
    public sealed class QuestNode_GetTributeDemander : QuestNode
    {
        public string storeAs = "demander";

        public string pointsRef = "points";

        public string demandStoreAs = "demandSilver";

        /// <summary>The slate key that, when set, names the one faction to make the demand by its
        /// <see cref="Factions.Faction.loadID"/>, in place of the weighted draw: a raiding band asking before it raids
        /// (<see cref="BandTribute"/>, backlog 74). It must still be a candidate now, or nothing is demanded.</summary>
        public string forcedRef = BandTribute.ForcedDemanderKey;

        protected override bool TestRunInt(Slate slate)
        {
            string? forced = slate.Get<string>(forcedRef, null);
            return string.IsNullOrEmpty(forced)
                ? TributeDemanders.CandidatesFor(Points(slate), Payable()).Count > 0
                : TryForced(forced!, Points(slate), Payable(), out _);
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            float points = Points(slate);
            float payable = Payable();
            string? forced = slate.Get<string>(forcedRef, null);
            TributeDemanders.Candidate picked;
            if (!string.IsNullOrEmpty(forced))
            {
                if (!TryForced(forced!, points, payable, out picked)) return;
            }
            else if (!TributeDemanders.TryPick(points, payable, Rand.Current, out picked))
            {
                return;
            }

            slate.Set(storeAs, picked.Faction.loadID);
            slate.Set(storeAs + "_name", picked.Faction.name);
            slate.Set(storeAs + "_reason", TributeDemanders.ReasonText(picked));
            // Who asks and why goes on the offer, where the choice is made. It used to come as a "Tribute demanded"
            // letter fired on acceptance, so the reason arrived a day after the answer (round 4 review, builder seed
            // 99, days 387, 459, 525 and 595).
            QuestGen.quest.description = picked.Faction.name + " demands tribute. " + TributeDemanders.ReasonText(picked);
            // Each payment this demander has taken raises its next demand (TributeBurden.Escalation, the Danegeld rule).
            slate.Set(demandStoreAs, TributeBurden.Demand(points, picked.Factor, payable, picked.Faction.tributesTaken));
            slate.Set(demandStoreAs + "_reprisal", points * picked.Factor);
        }

        /// <summary>The candidate whose faction is <paramref name="loadId"/>, if it could make a demand now.</summary>
        private static bool TryForced(string loadId, float points, float payable, out TributeDemanders.Candidate picked)
        {
            foreach (TributeDemanders.Candidate c in TributeDemanders.CandidatesFor(points, payable))
            {
                if (c.Faction.loadID != loadId) continue;
                picked = c;
                return true;
            }
            picked = default;
            return false;
        }

        /// <summary>What the civilization's treasury could hand over now (<see cref="TributeBurden.PayableValue"/>).</summary>
        private static float Payable() =>
            TributeBurden.PayableValue(QuestCivilization.TreasuryOf(QuestCivilization.Current));

        /// <summary>The threat the demand is priced from: the slate's points, or, when it carries none, the
        /// civilization's threat points now. 0 with neither.</summary>
        private float Points(Slate slate)
        {
            float points = slate.Get(pointsRef, 0f);
            if (points > 0f) return points;
            CivilizationTarget? civilization = QuestCivilization.Current;
            return civilization != null ? StorytellerUtility.DefaultThreatPointsNow(civilization) : 0f;
        }
    }
}
