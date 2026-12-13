using System.Collections.Generic;

using SimWorld.Sim;

namespace SimWorld.God.View
{
    /// <summary>What kind of question a <see cref="PendingDecisionView"/> is, and so which command answers it.</summary>
    public enum DecisionKind
    {
        /// <summary>A quest offer waiting on a letter: answer with <see cref="GodCommands.ResolveLetterChoice"/>
        /// on <see cref="PendingDecisionView.LetterID"/>. Its full terms are on
        /// <see cref="PendingLetterView.Quest"/>.</summary>
        Quest,

        /// <summary>Any other choice letter: answered the same way as <see cref="Quest"/>.</summary>
        Letter,

        /// <summary>A caravan standing at one of our settlements: buy, sell or gift with
        /// <see cref="GodCommands.BuyFromTrader"/> and its siblings on <see cref="PendingDecisionView.SettlementTile"/>
        /// before it leaves.</summary>
        Trader,

        /// <summary>A treaty about to lapse that could be signed again now: <see cref="GodCommands.SignTreaty"/>
        /// with <see cref="PendingDecisionView.CivilizationId"/> and <see cref="PendingDecisionView.TreatyDefName"/>.</summary>
        TreatyLapsing,

        /// <summary>A research project has finished and the next is the player's to pick
        /// (<see cref="ResearchOverview.AwaitingResearchPick"/>): <see cref="GodCommands.SetResearchProject"/>.
        /// <see cref="PendingDecisionView.ResearchDefName"/> is the scholars' pick, which stands if ignored.</summary>
        Research,

        /// <summary>A new era has turned and its civic path is the player's to choose
        /// (<see cref="EraPathView.AwaitingChoice"/>): <see cref="GodCommands.ChooseEraPath"/> with one of
        /// <see cref="EraPathView.Options"/>. <see cref="PendingDecisionView.EraPathDefName"/> is the path the town
        /// has taken, which stands if ignored.</summary>
        EraPath,
    }

    /// <summary>
    /// One question the game is waiting on the player for, whatever system asks it — the decision card's row
    /// (host ux-plan 2.1, "Waiting for you"). Letters, quests, traders and lapsing treaties each already have
    /// their own full view; this is the one list across them, each with how long is left and a line saying
    /// what it is, so a host can show "3 things wait for you, the first lapses in 2 days" without stitching
    /// four sources together and inventing its own order.
    ///
    /// <para/>Values only. Each row carries exactly the handle its own command takes and nothing else:
    /// <see cref="LetterID"/> for a letter, <see cref="SettlementTile"/> for a trader,
    /// <see cref="CivilizationId"/> and <see cref="TreatyDefName"/> for a treaty.
    /// </summary>
    public sealed class PendingDecisionView
    {
        /// <summary>A treaty is listed once it lapses within this many ticks. Not sourced: RimWorld has no
        /// lapsing treaties to borrow a warning from. Three days is long enough to act on at normal speed and
        /// short enough that a treaty signed for a year is not "waiting" for most of it.
        /// <c>HostSeamRequestsTests</c> pins the behaviour (listed inside the window, not outside it).</summary>
        public const int TreatyWarningTicks = 3 * GenDate.TicksPerDay;

        internal PendingDecisionView(
            DecisionKind kind, string title, string gist, int? ticksLeft,
            string? letterID, int? settlementTile, string? civilizationId, string? treatyDefName,
            string? researchDefName = null, string? eraPathDefName = null)
        {
            EraPathDefName = eraPathDefName;
            ResearchDefName = researchDefName;
            Kind = kind;
            Title = title;
            Summary = gist;
            TicksLeft = ticksLeft;
            LetterID = letterID;
            SettlementTile = settlementTile;
            CivilizationId = civilizationId;
            TreatyDefName = treatyDefName;
        }

        public DecisionKind Kind { get; }

        /// <summary>The card's heading: the letter's label, "Trader at Ashford", "Trade pact with Varn Reach".</summary>
        public string Title { get; }

        /// <summary>One or two short sentences on what is being asked, in the core's words.</summary>
        public string Summary { get; }

        /// <summary>Game ticks until the question answers itself (the offer lapses, the caravan leaves, the treaty
        /// ends); null when it waits for ever.</summary>
        public int? TicksLeft { get; }

        /// <summary><see cref="TicksLeft"/> in days (fractional); null when it waits for ever.</summary>
        public float? DaysLeft => TicksLeft.HasValue ? (float)TicksLeft.Value / GenDate.TicksPerDay : (float?)null;

        /// <summary>"2.5 days", "5 hours"; null when it waits for ever.</summary>
        public string? TimeLeftText => TicksLeft.HasValue ? GenDate.ToStringTicksToPeriod(TicksLeft.Value) : null;

        /// <summary>For <see cref="DecisionKind.Quest"/> and <see cref="DecisionKind.Letter"/>: the
        /// <see cref="PendingLetterView.LetterID"/> to answer. Null otherwise.</summary>
        public string? LetterID { get; }

        /// <summary>For <see cref="DecisionKind.Trader"/>: <see cref="VisitingTraderView.SettlementTile"/>. Null
        /// otherwise.</summary>
        public int? SettlementTile { get; }

        /// <summary>For <see cref="DecisionKind.TreatyLapsing"/>, and for a quest with a sender in this world:
        /// <see cref="FactionRelationView.CivilizationId"/>. Null otherwise.</summary>
        public string? CivilizationId { get; }

        /// <summary>For <see cref="DecisionKind.TreatyLapsing"/>: the treaty's defName. Null otherwise.</summary>
        public string? TreatyDefName { get; }

        /// <summary>For <see cref="DecisionKind.Research"/>: the scholars' pick
        /// (<see cref="ResearchOverview.SuggestedProjectDefName"/>), null when nothing can be started. Null
        /// otherwise.</summary>
        public string? ResearchDefName { get; }

        /// <summary>For <see cref="DecisionKind.EraPath"/>: the path the town has taken
        /// (<see cref="EraPathView.CurrentPathDefName"/>), which stands if the choice lapses. Null otherwise.</summary>
        public string? EraPathDefName { get; }

        /// <summary>
        /// Every decision waiting now, soonest to lapse first; those that never lapse follow, in the order their
        /// sources list them (letters in stack order, then traders, then treaties, then the research pick, then
        /// the era's path). Read
        /// from the snapshot's own
        /// <see cref="GodViewSnapshot.PendingLetters"/>, <see cref="GodViewSnapshot.VisitingTraders"/> and
        /// <see cref="GodViewSnapshot.Civilizations"/>, so this list and those views always agree.
        /// </summary>
        internal static List<PendingDecisionView> From(GodViewSnapshot snapshot)
        {
            var rows = new List<PendingDecisionView>();

            Dictionary<string, int> letterTimeouts = LetterTimeouts();
            IReadOnlyList<PendingLetterView> letters = snapshot.PendingLetters;
            for (int i = 0; i < letters.Count; i++)
            {
                PendingLetterView l = letters[i];
                QuestOfferView? q = l.Quest;
                int? left = q?.TicksLeftToAnswer;
                if (left == null && letterTimeouts.TryGetValue(l.LetterID, out int t)) left = t;
                string gist = q != null
                    ? Join(q.Description, q.Asks == "nothing" ? null : "Asks " + q.Asks + ".")
                    : FirstSentence(l.Text);
                rows.Add(new PendingDecisionView(
                    q != null ? DecisionKind.Quest : DecisionKind.Letter, l.Label, gist, left,
                    l.LetterID, null, q?.SenderCivilizationId, null));
            }

            IReadOnlyList<VisitingTraderView> traders = snapshot.VisitingTraders;
            for (int i = 0; i < traders.Count; i++)
            {
                VisitingTraderView v = traders[i];
                string who = v.FactionName == null ? v.TraderKindLabel : v.TraderKindLabel + " from " + v.FactionName;
                string gist = Join(
                    who + " is trading at " + v.SettlementName + ".",
                    v.TrustAllowsTrade ? null : v.TrustReason);
                rows.Add(new PendingDecisionView(
                    DecisionKind.Trader, "Trader at " + v.SettlementName, gist, v.TicksUntilDeparture,
                    null, v.SettlementTile, null, null));
            }

            int now = snapshot.TicksGame;
            IReadOnlyList<FactionRelationView> civs = snapshot.Civilizations;
            for (int i = 0; i < civs.Count; i++)
            {
                AddLapsingTreaties(civs[i], now, rows);
            }

            ResearchOverview research = snapshot.Research;
            if (research.AwaitingResearchPick)
            {
                string? label = research.SuggestedProjectDefName == null
                    ? null
                    : Find.ResearchManager.GetProject(research.SuggestedProjectDefName)?.LabelCap;
                string gist = ResearchPickGist(research, label);
                rows.Add(new PendingDecisionView(
                    DecisionKind.Research, "Pick the next research", gist, research.ResearchPickTicksLeft,
                    null, null, null, null, research.SuggestedProjectDefName));
            }

            EraPathView? path = snapshot.Era.Path;
            if (path != null && path.AwaitingChoice)
            {
                var others = new List<string>();
                for (int i = 0; i < path.Options.Count; i++)
                {
                    if (!path.Options[i].IsCurrent) others.Add(path.Options[i].Label);
                }
                string gist = "The town has taken " + path.CurrentPathLabel + "."
                    + (others.Count == 0 ? "" : " Choose " + string.Join(" or ", others) + " instead to change course.");
                rows.Add(new PendingDecisionView(
                    DecisionKind.EraPath, "Choose the path of the " + AgeOf(snapshot.Era.CurrentEraLabel), gist,
                    path.ChoiceTicksLeft, null, null, null, null, null, path.CurrentPathDefName));
            }

            // Stable sort: soonest first, never-lapsing last, source order within a tie.
            var order = new List<(PendingDecisionView row, int index)>(rows.Count);
            for (int i = 0; i < rows.Count; i++) order.Add((rows[i], i));
            order.Sort(static (a, b) =>
            {
                int ta = a.row.TicksLeft ?? int.MaxValue;
                int tb = b.row.TicksLeft ?? int.MaxValue;
                int c = ta.CompareTo(tb);
                return c != 0 ? c : a.index.CompareTo(b.index);
            });
            var sorted = new List<PendingDecisionView>(order.Count);
            for (int i = 0; i < order.Count; i++) sorted.Add(order[i].row);
            return sorted;
        }

        /// <summary>One row per treaty kind with this civilization that is active, lapses inside
        /// <see cref="TreatyWarningTicks"/>, is not already covered by a later treaty of the same kind, and could
        /// be signed again right now.</summary>
        private static void AddLapsingTreaties(FactionRelationView civ, int now, List<PendingDecisionView> rows)
        {
            if (civ.Defeated) return;
            IReadOnlyList<TreatyView> treaties = civ.Treaties;
            for (int i = 0; i < treaties.Count; i++)
            {
                TreatyView t = treaties[i];
                if (!t.Active || t.ExpiresAtTick == null) continue;
                int left = t.ExpiresAtTick.Value - now;
                if (left > TreatyWarningTicks) continue;
                if (CoveredLater(treaties, t.DefName, now + TreatyWarningTicks)) continue;
                if (AlreadyListed(rows, civ.CivilizationId, t.DefName)) continue;
                if (!CanSign(civ, t.DefName)) continue;

                rows.Add(new PendingDecisionView(
                    DecisionKind.TreatyLapsing,
                    t.Label + " with " + civ.Name,
                    "The " + t.Label.ToLowerInvariant() + " with " + civ.Name + " lapses in "
                        + GenDate.ToStringTicksToPeriod(left < 0 ? 0 : left) + ". Sign it again to keep it.",
                    left < 0 ? 0 : left,
                    null, null, civ.CivilizationId, t.DefName));
            }
        }

        private static bool CoveredLater(IReadOnlyList<TreatyView> treaties, string defName, int after)
        {
            for (int i = 0; i < treaties.Count; i++)
            {
                TreatyView t = treaties[i];
                if (t.Active && t.DefName == defName && (t.ExpiresAtTick == null || t.ExpiresAtTick.Value > after)) return true;
            }
            return false;
        }

        private static bool AlreadyListed(List<PendingDecisionView> rows, string civId, string defName)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Kind == DecisionKind.TreatyLapsing && rows[i].CivilizationId == civId && rows[i].TreatyDefName == defName) return true;
            }
            return false;
        }

        private static bool CanSign(FactionRelationView civ, string defName)
        {
            IReadOnlyList<TreatyOfferView> offers = civ.TreatyOffers;
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].DefName == defName) return offers[i].CanSign;
            }
            return false;
        }

        /// <summary>Ticks left on each armed choice-letter timeout, by letter id.</summary>
        private static Dictionary<string, int> LetterTimeouts()
        {
            var map = new Dictionary<string, int>();
            IReadOnlyList<Letters.Letter> letters = Find.LetterStack.LettersListForReading;
            for (int i = 0; i < letters.Count; i++)
            {
                if (letters[i] is Letters.ChoiceLetter c && c.TimeoutActive) map[c.letterID] = c.TimeoutTicks;
            }
            return map;
        }

        /// <summary>"Agrarian age", and "Bronze age" rather than "Bronze age age".</summary>
        /// <summary>
        /// The research pick's one line: what the scholars took, how long it takes at their pace and whether the age
        /// needs it, so the question can be answered from the chip (onboarding blueprint C6: "Pit dwellings: about
        /// 1 day; needed to leave this age"). A council asks how long a study takes before it commits.
        /// </summary>
        internal static string ResearchPickGist(ResearchOverview research, string? label)
        {
            if (label == null) return "Choose what the scholars study next.";
            ResearchProjectOption? option = null;
            IReadOnlyList<ResearchProjectOption> projects = research.Projects;
            for (int i = 0; i < projects.Count; i++)
            {
                if (projects[i].DefName == research.SuggestedProjectDefName) { option = projects[i]; break; }
            }

            string chosen = "The scholars have chosen " + label;
            if (option?.DaysLeftText != null) chosen += ", about " + option.DaysLeftText;
            if (option != null && option.AgeWaitsOn) chosen += "; the age waits on it";
            else if (option != null && option.OnWayToNextAge) chosen += "; it leads to the next age";
            return chosen + ". Pick another to change course.";
        }

        private static string AgeOf(string? eraLabel)
        {
            string label = eraLabel ?? "new";
            return label.EndsWith(" age", System.StringComparison.OrdinalIgnoreCase) ? label : label + " age";
        }

        private static string Join(string first, string? second) =>
            string.IsNullOrEmpty(second) ? first : first + " " + second;

        /// <summary>The letter's first sentence or line, so a card stays short; the whole text is on the letter.</summary>
        private static string FirstSentence(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int cut = text.IndexOf('\n');
            string line = cut >= 0 ? text.Substring(0, cut) : text;
            int stop = line.IndexOf(". ", System.StringComparison.Ordinal);
            return stop >= 0 ? line.Substring(0, stop + 1) : line.Trim();
        }
    }

    public sealed partial class GodViewSnapshot
    {
        private IReadOnlyList<PendingDecisionView>? pendingDecisions;

        /// <summary>
        /// Every question waiting on the player — quest and choice letters, visiting traders, treaties about to
        /// lapse — in one list, soonest to lapse first. Empty, never null, when nothing waits. Built the first
        /// time it is read and cached, like <see cref="PendingLetters"/>. See <see cref="PendingDecisionView"/>.
        /// </summary>
        public IReadOnlyList<PendingDecisionView> PendingDecisions =>
            pendingDecisions ??= PendingDecisionView.From(this);
    }
}
