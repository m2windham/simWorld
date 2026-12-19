using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.World;

namespace SimWorld.Director
{
    /// <summary>
    /// A party from a neighbouring people comes to see us, and leaves something behind (backlog 93).
    ///
    /// <para/><b>What this replaces.</b> <see cref="IncidentWorker_Placeholder"/>. "Visitors arrive" fired 132 times
    /// across the Dec 11 playtest runs and each time left a chronicle line over a day on which nothing happened. It
    /// shares the storyteller's FactionArrival slot with trade caravans at half their weight, so deleting it would
    /// have raised caravan arrivals by half as a side effect; it is built instead.
    ///
    /// <para/><b>What a visit really was.</b> Before roads and post, news and ideas travelled with people:
    /// travellers, pilgrims, envoys and kin visiting kin. Samoset walked into Plymouth in March 1621 and the
    /// planting lesson that followed kept the colony alive; Greek visitors carried the alphabet home from the
    /// Phoenicians; the envoys between Byzantium and China left with silkworms. A visit does two things that
    /// last: it warms the two peoples toward each other, and the hosts learn something the guests already know.
    ///
    /// <para/><b>The rule.</b> The party comes from a civilization that is not hostile to us and not at war with
    /// us (the same "not hostile" a trade caravan asks, <see cref="TradeTrust.TierBetween"/>), and never from one
    /// that is: a people at war sends spies or raiders, not guests. Their visit raises goodwill a little
    /// (<see cref="VisitGoodwill"/>). If what our scholars are studying now is something their civilization
    /// knows (its era is not past theirs, <see cref="FactionAdvancement.EraOf"/>), they talk it through and the
    /// study moves on by <see cref="IdeaShare"/> of its cost, through the one funnel all research passes
    /// (<see cref="ResearchManager.ResearchPerformed"/>). A people behind us has nothing to teach on our frontier,
    /// and the letter says so rather than inventing a gift. The letter names who came, where, and what they left.
    ///
    /// <para/><b>Its dice are its own.</b> Which people come and where they go are drawn from
    /// <see cref="NamedRand"/>, before the <see cref="Ablation"/> gate, as the other incident workers do.
    /// </summary>
    public sealed class IncidentWorker_VisitorGroup : IncidentWorker
    {
        private const string StreamName = "VisitorGroup";

        /// <summary>Goodwill a visit leaves behind. Not sourced (RimWorld's visitors move no goodwill by coming);
        /// sized against the natural drift of half a point a day so that visits every few weeks slow a cooling
        /// relation rather than make an ally of anyone.</summary>
        public const int VisitGoodwill = 3;

        /// <summary>The share of the current study's cost a visit that knows it saves. Not sourced; about what a
        /// few days of one scholar's work is worth on a mid-sized project, so a visit is felt without replacing
        /// the scholars.</summary>
        public const float IdeaShare = 0.1f;

        /// <summary>Who the most recent firing brought, for a test. Not saved.</summary>
        public Faction? LastFaction { get; private set; }

        /// <summary>Where they went. Not saved.</summary>
        public Settlement? LastSettlement { get; private set; }

        /// <summary>The project they helped with, or null. Not saved.</summary>
        public ResearchProjectDef? LastIdea { get; private set; }

        protected override bool CanFireNowSub(IncidentParms parms) =>
            parms.target is CivilizationTarget civ && civ.Settlements.Count > 0 && Candidates().Count > 0;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms == null) throw new ArgumentNullException(nameof(parms));
            if (!(parms.target is CivilizationTarget civ)) return false;
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return false;
            List<Faction> candidates = Candidates();
            if (candidates.Count == 0) return false;

            RandomStream rand = NamedRand.For(
                StreamName + "|" + Find.TickManager.TicksGame.ToString(CultureInfo.InvariantCulture));
            Faction guests = candidates[rand.Range(0, candidates.Count)];
            Settlement? host = civ.ChooseTargetSettlement(rand);
            if (host == null) return false;

            if (Ablation.IsDisabled(def?.defName)) return true;

            LastFaction = guests;
            LastSettlement = host;

            int goodwillBefore = player.GoodwillWith(guests);
            player.TryAffectGoodwillWith(guests, VisitGoodwill, canSendMessage: false, canSendHostilityLetter: false, reason: "Visit");
            int goodwillAfter = player.GoodwillWith(guests);

            string ideas = ShareIdeas(guests);

            parms.faction = guests;
            parms.location = new EventLocation(host.tile);
            Letter? letter = Find.LetterStack?.ReceiveLetter(
                "Visitors from " + NameOf(guests),
                "A small party of " + PeopleOf(guests) + " from " + NameOf(guests) + " came to "
                    + (string.IsNullOrEmpty(host.name) ? "the camp" : host.name)
                    + ", shared the fire for a night or two, and went home. " + ideas + " "
                    + GoodwillSentence(goodwillBefore, goodwillAfter),
                LetterDefOf.PositiveEvent);
            if (letter != null) letter.location = parms.location;
            return true;
        }

        /// <summary>
        /// Every civilization that could send guests: not ours, not defeated or hidden, a people rather than a
        /// herd, and not hostile or at war with us. In load-id order so the draw does not depend on list order.
        /// </summary>
        public static List<Faction> Candidates()
        {
            var found = new List<Faction>();
            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return found;
            foreach (Faction f in Find.FactionManager!.GetFactions(allowHidden: false, allowDefeated: false, allowNonHumanlike: false))
            {
                if (ReferenceEquals(f, player) || f.def.isPlayer) continue;
                if (TradeTrust.TierBetween(player, f) == TradeTrustTier.Hostile) continue;
                found.Add(f);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.GetUniqueLoadID(), b.GetUniqueLoadID()));
            return found;
        }

        /// <summary>Whether <paramref name="guests"/>' civilization knows <paramref name="project"/>: its era is not
        /// past theirs. A project of no era, or a world with no era ladder, is common knowledge.</summary>
        public static bool Knows(Faction guests, ResearchProjectDef project)
        {
            EraDef? theirs = FactionAdvancement.EraOf(guests);
            return project.era == null || theirs == null || project.era.order <= theirs.order;
        }

        /// <summary>Moves the current study on if the guests know it, and says what came of the talk.</summary>
        private string ShareIdeas(Faction guests)
        {
            LastIdea = null;
            ResearchManager? research = Find.ResearchManager;
            ResearchProjectDef? project = research?.CurrentProj;
            if (research == null || project == null || research.IsFinished(project))
            {
                return "Nobody here was in the middle of a study they could help with, but they told of their own country.";
            }
            string name = project.label ?? project.defName;
            if (!Knows(guests, project))
            {
                return "They had never heard of " + name + ", which our scholars are working on; that is ours to find alone.";
            }

            int before = Percent(research.ProgressPercent(project));
            float factor = project.CostFactor(research.ResearcherTechLevel);
            research.ResearchPerformed(IdeaShare * project.baseCost * (factor > 0f ? factor : 1f), null);
            LastIdea = project;
            if (research.IsFinished(project))
            {
                return "They know " + name + " well, and talking it through with them was all our scholars needed to finish it.";
            }
            int after = Percent(research.ProgressPercent(project));
            return "They know " + name + ", which our scholars are working on, and talked it through with them: the "
                + "study stood at " + Num(before) + "% and now stands at " + Num(after) + "%.";
        }

        private static string GoodwillSentence(int before, int after)
        {
            if (after > before)
            {
                return "They left on warmer terms with us (goodwill " + Signed(before) + " to " + Signed(after) + ").";
            }
            return "They were already as warm toward us as they will be (goodwill " + Signed(after) + ").";
        }

        private static string NameOf(Faction faction) =>
            string.IsNullOrEmpty(faction.name) ? (faction.def.label ?? faction.def.defName) : faction.name;

        private static string PeopleOf(Faction faction) =>
            string.IsNullOrEmpty(faction.def.pawnsPlural) ? "people" : faction.def.pawnsPlural!;

        private static int Percent(float share) => (int)Math.Floor(share * 100f);

        private static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

        private static string Signed(int n) => (n > 0 ? "+" : "") + Num(n);
    }
}
