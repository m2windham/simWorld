using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Why a raid came, and why it was the size it was, in plain words for the raid letter.
    ///
    /// <para/><b>Why this exists.</b> The raid letter said who came and where, and nothing about why. A player
    /// who is raided by a faction they thought were friends, or by twice as many people as last time, had no way
    /// to tell what they did to bring it on, so nothing to change. The simulation knows both halves at the moment
    /// it sends the raid: the raiders' standing with the player (<see cref="Faction.GoodwillWith"/>,
    /// <see cref="FactionDef.permanentEnemy"/>, <see cref="Faction.WarWith"/>), and what the raid's strength was
    /// built from in <see cref="StorytellerUtility.DefaultThreatPointsNow"/> — the settlement's wealth, its people,
    /// and how well things have gone lately (<see cref="StoryWatcher_Adaptation"/>). This says which of those
    /// weighed most.
    ///
    /// <para/>Read-only and draw-free: it is called while the raid is being sent, so it must not move the random
    /// stream. Wording is SimWorld's own.
    /// </summary>
    public static class RaidCause
    {
        /// <summary>Adaptation's pull on threat this far from 1 is worth a sentence; nearer, it is noise.</summary>
        internal const float AdaptationWorthSaying = 0.15f;

        /// <summary>Two sentences: why they are hostile, then what the raid's size answers to. Never empty.</summary>
        public static string Describe(Faction faction, IIncidentTarget? target)
        {
            string hostile = OutlawBand.Is(faction) ? OutlawBand.Why : WhyHostile(faction);
            string? size = target == null ? null : WhySize(target);
            return size == null ? hostile : hostile + " " + size;
        }

        /// <summary>"The Ashen Band have always been enemies of your people." / "...are at war with you since they
        /// declared war on you, 4 days ago." / "Your standing with the Ashen Band has fallen to -55 since you
        /// refused their tribute, 3 days ago." The "since" part is there only when the simulation remembers what
        /// turned them (<see cref="FactionGrievance"/>).</summary>
        internal static string WhyHostile(Faction faction) => WhyHostileBare(faction) + BloodClause(faction);

        /// <summary>The blood they owe us, when they owe any (<see cref="Factions.BloodLedger.DebtClause"/>, lane L3):
        /// " They owe us blood: they killed Grimshaw and 19 others on day 71." Text only; it sizes nothing.</summary>
        internal static string BloodClause(Faction faction) =>
            Find.Storyteller?.raidAftermath.Blood.DebtClause(faction) ?? "";

        private static string WhyHostileBare(Faction faction)
        {
            string name = string.IsNullOrEmpty(faction.name) ? (faction.def?.label ?? "These raiders") : faction.name;
            if (faction.def != null && faction.IsPermanentEnemy) return name + " have always been enemies of your people.";

            Faction? player = Find.FactionManager?.OfPlayer;
            if (player == null) return name + " are hostile to you.";

            // What turned them, when the simulation can name it (FactionGrievance): the act and how long ago.
            FactionGrievance? grievance = Grievances.Against(player, faction);
            string since = grievance == null ? "" : " since " + grievance.ActAndWhen(Find.TickManager.TicksGame);

            if (faction.WarWith(player)) return name + " are at war with you" + since + ".";
            int goodwill = faction.GoodwillWith(player);
            if (goodwill >= 0) return name + " sent them even though you are not at odds.";
            return "Your standing with " + name + " has fallen to "
                + goodwill.ToString(System.Globalization.CultureInfo.InvariantCulture) + since + ".";
        }

        /// <summary>What the raid's strength mostly answers to, and, when it is large, whether recent fortune
        /// made it bigger or smaller. Null when there is nothing to weigh (no wealth, no people).</summary>
        internal static string? WhySize(IIncidentTarget target)
        {
            float wealth = target.PlayerWealthForStoryteller;
            float fromWealth = StorytellerUtility.PointsPerWealthCurve.Evaluate(wealth);
            float perPerson = StorytellerUtility.PointsPerColonistByWealthCurve.Evaluate(wealth);
            float fromPeople = 0f;
            foreach (Pawn pawn in target.PlayerPawnsForStoryteller)
            {
                if (pawn.Dead) continue;
                fromPeople += perPerson * GenMath.Lerp(0.5f, 1f, pawn.health?.summaryHealth?.SummaryHealthPercent ?? 1f);
            }
            if (fromWealth <= 0f && fromPeople <= 0f) return null;

            string driver = fromWealth >= fromPeople
                ? "Raids grow with what a settlement owns, and most of this one's strength answers your wealth."
                : "Raids grow with a settlement's numbers, and most of this one's strength answers how many you are.";

            Storyteller storyteller = Find.Storyteller;
            float adapt = storyteller.adaptation.TotalThreatPointsFactor(storyteller.difficulty);
            if (adapt >= 1f + AdaptationWorthSaying) return driver + " It is larger than it would be because your people have gone a long while without losses.";
            if (adapt <= AdaptedFloor()) return driver + " It is smaller than it would be because you have lost people lately.";
            return driver;
        }

        /// <summary>The factor a settlement that has lost nobody and gained nothing sits at
        /// (<see cref="StoryWatcher_Adaptation"/> at zero adapt-days), less the margin worth a sentence. Below it,
        /// recent losses are what pulled the raid down.</summary>
        private static float AdaptedFloor()
        {
            Storyteller storyteller = Find.Storyteller;
            float atZero = GenMath.Lerp(1f, StoryWatcher_Adaptation.AdaptDaysToThreatPointsFactorCurve.Evaluate(0f),
                storyteller.difficulty?.adaptationEffectFactor ?? 1f);
            return atZero - AdaptationWorthSaying;
        }
    }
}
