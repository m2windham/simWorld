using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Letters;
using SimWorld.Quests;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Bridges the storyteller to the quest system (SimWorld addition — RimWorld's closest equivalents are
    /// the family of quest-generating incident workers, e.g. <c>RimWorld.IncidentWorker_GiveQuest_TradeRequest</c>).
    /// Picks a <see cref="QuestScriptDef"/> whose point band covers this firing's <see cref="IncidentParms.points"/>,
    /// whose per-script refire spacing (<see cref="QuestManager.CanFire"/>) has elapsed, and whose root can run in
    /// this world now (<see cref="QuestScriptDef.CanRun(float)"/>: a tribute needs a rival to demand it), weighted by
    /// <see cref="QuestScriptDef.rootSelectionWeight"/>; generates it, records the offer in the storyteller's
    /// chronicle, and either accepts it immediately (<see cref="QuestScriptDef.autoAccept"/>) or offers it
    /// through the <see cref="LetterDefOf.AcceptQuest"/> choice letter.
    /// </summary>
    public sealed class IncidentWorker_GiveQuest : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms) => Candidates(parms).Any();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            List<QuestScriptDef> candidates = Candidates(parms).ToList();
            if (candidates.Count == 0) return false;
            if (!GenCollection.TryRandomElementByWeight(candidates, d => d.rootSelectionWeight, Rand.Current, out QuestScriptDef picked))
            {
                return false;
            }

            var slate = new Slate();
            slate.Set("points", parms.points);
            Quest quest = QuestGen.Generate(picked, slate);

            Find.QuestManager.Add(quest);
            Find.QuestManager.Notify_QuestScriptFired(picked, Find.TickManager.TicksGame);
            // Only a quest that is offered is a "Quest offered" line: one that takes hold at once (the omen) offers the
            // player nothing, and writes its own line of what happened (backlog 93: "Quest offered: An omen").
            if (quest.root == null || !quest.root.autoAccept) Find.Storyteller.RecordChronicle("Quest offered: " + quest.name);

            Offer(quest);
            return true;
        }

        /// <summary>Puts <paramref name="quest"/> before the player: accepted at once when its script says so
        /// (<see cref="QuestScriptDef.autoAccept"/>), otherwise offered through the accept/reject choice letter. Also
        /// how a raiding band's demand reaches the player (<see cref="BandTribute"/>).</summary>
        internal static void Offer(Quest quest)
        {
            if (quest.root != null && quest.root.autoAccept)
            {
                quest.Accept();
            }
            else
            {
                SendAcceptLetter(quest);
            }
        }

        private IEnumerable<QuestScriptDef> Candidates(IncidentParms parms)
        {
            int now = Find.TickManager.TicksGame;
            foreach (QuestScriptDef d in DefDatabase<QuestScriptDef>.AllDefsListForReading)
            {
                // Weight 0 is a script the draw never offers (a ransom follows its capture; the old lost caravan is
                // retired), so it must not keep this incident fireable either.
                if (d.rootSelectionWeight <= 0f) continue;
                if (parms.points < d.rootMinPoints || parms.points > d.rootMaxPoints) continue;
                if (!Find.QuestManager.CanFire(d, now)) continue;
                if (!d.CanRun(parms.points)) continue;
                yield return d;
            }
        }

        private static void SendAcceptLetter(Quest quest)
        {
            LetterDef def = LetterDefOf.AcceptQuest;
            var letter = (ChoiceLetter)Activator.CreateInstance(def.letterClass)!;
            letter.def = def;
            letter.label = quest.name;
            letter.text = QuestOfferText.For(quest);
            letter.quest = quest;
            // The kind is what survives a save; the delegate is what runs now. Both are given, because a load
            // rebuilds the delegate from the kind and would otherwise hand back a choice that does nothing.
            letter.choices.Add(new LetterChoice("Accept", () => quest.Accept(), LetterChoiceKind.AcceptQuest));
            letter.choices.Add(new LetterChoice("Reject", () => quest.Reject(), LetterChoiceKind.RejectQuest));
            if (quest.ticksUntilAcceptanceExpiry >= 0)
            {
                letter.SetTimeout(quest.ticksUntilAcceptanceExpiry, null);
            }
            Find.LetterStack.ReceiveLetter(letter);
        }
    }
}
