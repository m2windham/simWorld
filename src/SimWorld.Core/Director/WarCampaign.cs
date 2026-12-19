using System;
using System.Collections.Generic;
using System.Globalization;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>One people at war with us, as the campaign sees it.</summary>
    public sealed class WarFront : IExposable
    {
        public Faction? faction;
        public int warSeenTick = -1;
        public int lastCampaignTick = -1;
        public bool toldOutOfReach;
        public int campaigns;

        public void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref warSeenTick, "warSeenTick", -1);
            Scribe_Values.Look(ref lastCampaignTick, "lastCampaignTick", -1);
            Scribe_Values.Look(ref toldOutOfReach, "toldOutOfReach");
            Scribe_Values.Look(ref campaigns, "campaigns");
        }
    }

    /// <summary>
    /// A declared war brings war parties (lane L3, tension C4).
    ///
    /// <para/><b>Why, and what was actually wrong.</b> The chaotic play style declared fourteen wars across the Dec 11
    /// runs, and none of those peoples ever raided. Nothing gated them out by name: a people at war is hostile, in
    /// reach and drawn by <see cref="FactionManager.RandomEnemyFaction"/> like any other (measured on seed 99: each of
    /// eleven civilizations at war drew about 5% of raids). Two things starved the war of fighting. First, a war foe is
    /// one weighted ticket among the reaver bands (weight 0.8 or 1.0 against 1.5 each), and a chaotic town saw four or
    /// five raids in its whole life, so a war could pass with no raid at all by the dice. Second, natural goodwill drift
    /// (<c>Faction.ApplyNaturalGoodwillDrift</c>, 0.5 a day toward the faction's resting goodwill) lifts a war foe from
    /// -100 past the -75 hostile line in about fifty days while the war still stands, and from then on it is not
    /// hostile, is never drawn, and its men would not fight if they came. That second one is a fault in
    /// <c>Faction.cs</c>, outside this lane, and is reported rather than patched here; this class asks the war foe to be
    /// hostile as well as at war, so it campaigns for as long as the two agree.
    ///
    /// <para/><b>The real-world shape.</b> Wars were fought in campaigning seasons: armies mustered after the war was
    /// declared and marched when the roads opened, once a year, and sat out the winter. A state at war did not wait for
    /// a raider's chance; it sent its army.
    ///
    /// <para/><b>What it does.</b> Every storyteller interval it notes each people at war with us. One that cannot reach
    /// us (<see cref="RaidReach.CanRaid"/>) is told once: the war is one of words. One that can sends one campaign a
    /// year, while the raiding season is open, after a muster of <see cref="MusterTicks"/>, and never two campaigns in
    /// one season across all wars. The campaign is a forced raid of that people at the storyteller's own threat size
    /// (<see cref="StorytellerUtility.DefaultThreatPointsNow"/>), held to its fighting men by <see cref="WarBand"/>, and
    /// always forewarned (<see cref="RaidForewarning"/>) when it comes for the watched town. A town still burying the
    /// dead of a sacking (<see cref="RaidAftermath"/>) is left alone, as raiders leave it alone; a peaceful difficulty
    /// sends none. Permanent enemies raid on the storyteller's schedule as before and are not campaigns.
    /// </summary>
    public sealed class WarCampaign : IExposable
    {
        /// <summary>A war is declared some days before its army can march: about five, to muster and provision.</summary>
        public const int MusterTicks = GenDate.TicksPerDay * 5;

        /// <summary>Each people at war campaigns once a year: the campaigning season.</summary>
        public const int PerEnemyIntervalTicks = GenDate.TicksPerYear;

        /// <summary>Across all wars, at most one campaign a season, so a town at war with five peoples is not
        /// invaded five times over in one spring.</summary>
        public const int AnyIntervalTicks = GenDate.TicksPerQuadrum;

        /// <summary>Once a campaign is due, the chance a day that the army sets out: about four days into the window
        /// on average, so the date is not known in advance.</summary>
        public const float DailyChance = 0.25f;

        [ThreadStatic] private static Faction? firing;

        private List<WarFront> fronts = new List<WarFront>();
        private int lastAnyCampaignTick = -1;

        public IReadOnlyList<WarFront> Fronts => fronts;

        /// <summary>Campaigns sent this game.</summary>
        public int CampaignsSent { get; private set; }

        /// <summary>Whether the raid now firing for <paramref name="faction"/> is a campaign of this class.</summary>
        public static bool IsFiring(Faction? faction) => faction != null && ReferenceEquals(firing, faction);

        public WarFront? FrontWith(Faction faction)
        {
            for (int i = 0; i < fronts.Count; i++)
            {
                if (ReferenceEquals(fronts[i].faction, faction)) return fronts[i];
            }
            return null;
        }

        /// <summary>Called once per storyteller interval (from <see cref="RaidAftermath.AftermathTick"/>).</summary>
        public void CampaignTick(int now, RaidForewarning forewarning, RaidAftermath aftermath)
        {
            if (forewarning == null) throw new ArgumentNullException(nameof(forewarning));
            if (aftermath == null) throw new ArgumentNullException(nameof(aftermath));
            Faction? player = Find.FactionManager?.OfPlayer;
            CivilizationTarget? civ = CivTarget();
            if (player == null || civ == null) return;

            fronts.RemoveAll(f => f.faction == null || f.faction.defeated || !f.faction.WarWith(player));
            IReadOnlyList<Faction> all = Find.FactionManager!.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                Faction f = all[i];
                if (ReferenceEquals(f, player) || f.defeated || f.IsPermanentEnemy || !f.WarWith(player)) continue;
                if (FrontWith(f) != null) continue;
                var front = new WarFront { faction = f, warSeenTick = now };
                fronts.Add(front);
                if (!RaidReach.CanRaid(f, civ))
                {
                    front.toldOutOfReach = true;
                    TellOutOfReach(f, civ);
                }
            }

            if (fronts.Count == 0 || !DifficultyUtility.AllowsBigThreats) return;
            if (lastAnyCampaignTick >= 0 && now - lastAnyCampaignTick < AnyIntervalTicks) return;
            if (RaidingSeason.InLull(civ) || aftermath.InRespite(now) || forewarning.AnyOnTheRoad(now)
                || Find.Storyteller.incidentQueue.AnyRaidQueued()) return;

            WarFront? due = null;
            for (int i = 0; i < fronts.Count; i++)
            {
                WarFront w = fronts[i];
                Faction f = w.faction!;
                if (now - w.warSeenTick < MusterTicks) continue;
                if (w.lastCampaignTick >= 0 && now - w.lastCampaignTick < PerEnemyIntervalTicks) continue;
                if (!f.HostileTo(player) || IncidentWorker_RaidEnemy.Sworn(f)) continue;
                // A people whose tribute demand waits on the town's answer, or has been agreed and is not yet handed
                // over, does not march: the raid it holds back is the reprisal, if the answer is no (round 5 blind
                // review, chaotic seed 99: tribute accepted on day 21, an army sighted on day 22, two dead on day 23).
                if (Quests.BandTribute.AwaitingAnswer(f)) continue;
                if (!FactionRaidRules.CanRaidYet(f) || !RaidReach.CanRaid(f, civ)) continue;
                if (due == null || w.warSeenTick < due.warSeenTick) due = w;
            }
            if (due == null) return;
            if (!Rand.Current.Chance(DailyChance * Storyteller.IncidentCycleLengthTicks / GenDate.TicksPerDay)) return;

            if (Send(due.faction!, civ, forewarning))
            {
                due.lastCampaignTick = now;
                due.campaigns++;
                lastAnyCampaignTick = now;
                CampaignsSent++;
            }
        }

        private static CivilizationTarget? CivTarget()
        {
            IReadOnlyList<IIncidentTarget> targets = Find.Storyteller.AllIncidentTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i] is CivilizationTarget c) return c;
            }
            return null;
        }

        /// <summary>Sends <paramref name="faction"/>'s campaign. True when it set out: sighted on its way, or fought
        /// already at a town nobody is watching.</summary>
        private static bool Send(Faction faction, CivilizationTarget civ, RaidForewarning forewarning)
        {
            IncidentDef? raid = IncidentDefOf.RaidEnemy;
            if (raid == null) return false;
            var parms = new IncidentParms
            {
                target = civ,
                points = StorytellerUtility.DefaultThreatPointsNow(civ),
                forced = true,
                faction = faction,
            };
            Faction? before = firing;
            firing = faction;
            bool fired;
            try
            {
                fired = Find.Storyteller.TryFire(new FiringIncident(raid, null, parms));
            }
            finally
            {
                firing = before;
            }
            return fired || forewarning.OnTheRoad(faction);
        }

        /// <summary>A war that cannot be fought: the town is told once, when the war is first seen.</summary>
        private static void TellOutOfReach(Faction faction, CivilizationTarget civ)
        {
            string name = string.IsNullOrEmpty(faction.name) ? "This people" : faction.name;
            string why;
            int seat = civ.Seat?.tile ?? -1;
            if (seat >= 0 && RaidReach.TryTravelDays(faction, seat, out float days))
            {
                float max = RaidReach.MaxTravelDays(faction);
                why = float.IsInfinity(days)
                    ? "there is no road or crossing their war parties can take to us"
                    : "their nearest town is " + days.ToString("0.#", CultureInfo.InvariantCulture) + " days' march away, and their war parties go no further than "
                        + max.ToString("0", CultureInfo.InvariantCulture) + " days";
            }
            else
            {
                why = "they have no town left to march from";
            }
            Find.Storyteller.RecordChronicle("War out of reach: " + name + " cannot reach us.");
            Find.LetterStack?.ReceiveLetter("War with " + name + ": out of reach",
                "We are at war with " + name + ", but " + why + ". They cannot reach us, and until one side finds a way "
                + "the war will be fought with words.", LetterDefOf.NeutralEvent);
        }

        public void ExposeData()
        {
            List<WarFront>? list = fronts;
            Scribe_Collections.Look(ref list, "fronts", LookMode.Deep);
            fronts = list ?? new List<WarFront>();
            if (Scribe.mode == LoadSaveMode.PostLoadInit) fronts.RemoveAll(f => f == null || f.faction == null);
            Scribe_Values.Look(ref lastAnyCampaignTick, "lastAnyCampaignTick", -1);
            int sent = CampaignsSent;
            Scribe_Values.Look(ref sent, "campaignsSent");
            CampaignsSent = sent;
        }
    }
}
