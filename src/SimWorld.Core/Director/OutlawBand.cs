using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>
    /// Outlaws: the danger a treaty does not end (backlog 127).
    ///
    /// <para/><b>What was wrong.</b> A raid needs a people hostile to the town, in reach and not sworn to peace
    /// (<see cref="IncidentWorker_RaidEnemy"/>). A town that signs a pact with every neighbour therefore met no
    /// raid ever again: the engagement re-run's builder and trader towns on two seeds, and the rusher on one, saw
    /// 0 raids in 200 to 600 days while every spring letter still said the raiding season was open. Peace bought
    /// perfect safety, so diplomacy had no cost and the town no tension.
    ///
    /// <para/><b>The rule now, from history.</b> Peace between peoples never ended banditry. The Pax Romana had its
    /// <i>latrones</i>, medieval kingdoms their forest outlaws, early modern states their highwaymen; brigands were
    /// deserters, exiles and the destitute, answered to no chief, and grew with what a place had worth taking. So
    /// when the storyteller calls for a raid and no people can send one, outlaws come instead some of the time
    /// (<see cref="Chance"/>): a smaller band than a war party (<see cref="PointsFactor"/>, held to
    /// <see cref="MaxBand"/>), with no tribute to ask and no treaty to sign. Their numbers still follow the town's
    /// wealth and size, because the raid points do (<see cref="StorytellerUtility"/>).
    ///
    /// <para/>A town that still has an enemy in reach is untouched by this: its raids come from that enemy, drawn
    /// exactly as before (the outlaw roll is never made, so those games play out identically).
    ///
    /// <para/>The faction is hidden (<c>Factions_Outlaws.xml</c>): world generation, emergence, the raid draw,
    /// diplomacy, tribute and alliance calls all leave hidden factions out already. It is made once, the first time
    /// it is needed, and saved with the world like any other.
    /// </summary>
    public static partial class OutlawBand
    {
        /// <summary>The share of the storyteller's raid firings that bring outlaws to a town no people can raid.
        /// Under half: banditry was a constant nuisance in peaceful lands, not a war. SimWorld's own figure;
        /// <c>OutlawBandTests</c> pins it as a band against an at-war town's raid rate, not the literal.</summary>
        public const float Chance = 0.4f;

        /// <summary>No outlaws before this day: a band of the desperate goes after a town with something stored worth
        /// taking, not a camp still clearing its first field. Kept here rather than as the faction's
        /// <c>earliestRaidDays</c>, which gates when a people's raiders may be picked and which the storytellers'
        /// own threat floors are checked against (FactionRaidRulesTests); outlaws are never picked that way.</summary>
        public const int EarliestDay = 20;

        /// <summary>Outlaws field half what a people's war party would for the same town. SimWorld's own figure.</summary>
        public const float PointsFactor = 0.5f;

        /// <summary>The smallest outlaw band that comes at all.</summary>
        public const int MinBand = 3;

        /// <summary>The largest outlaw band: a dozen. Robber bands of the early modern period ran from a handful to a
        /// couple of dozen; the ones that robbed a village rather than a road were at the small end.</summary>
        public const int MaxBand = 12;

        /// <summary>A band at most this share of the town's people: outlaws pick a fight they think they can win.</summary>
        public const float ShareOfTown = 0.2f;

        /// <summary>The outlaw faction's def, or null when the content does not ship one.</summary>
        public static FactionDef? Def => DefDatabase<FactionDef>.GetNamedSilentFail("Outlaws");

        /// <summary>Whether <paramref name="faction"/> is the outlaws.</summary>
        public static bool Is(Faction? faction) => faction != null && faction.def != null && faction.def.defName == "Outlaws";

        /// <summary>
        /// Whether outlaws could come for <paramref name="target"/> now: the content ships them, there is a player
        /// with people to rob, and the town is old enough to be worth it (<see cref="EarliestDay"/>).
        /// Costs no random draw.
        /// </summary>
        public static bool CanCome(IIncidentTarget? target)
        {
            FactionDef? def = Def;
            if (def == null || target == null) return false;
            if (Find.FactionManager?.OfPlayer == null) return false;
            if (!target.PlayerPawnsForStoryteller.Any(p => !p.Dead)) return false;
            return GenDate.DaysPassedAt(Find.TickManager.TicksGame) >= EarliestDay;
        }

        /// <summary>The outlaws, made and registered the first time they are wanted. Hostile to the player from the
        /// start and for good (<see cref="FactionDef.permanentEnemy"/>). Costs no random draw.</summary>
        public static Faction GetOrMake()
        {
            FactionDef def = Def ?? throw new InvalidOperationException("No Outlaws FactionDef is loaded.");
            FactionManager manager = Find.FactionManager ?? throw new InvalidOperationException("No faction manager.");
            IReadOnlyList<Faction> all = manager.AllFactionsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                if (ReferenceEquals(all[i].def, def)) return all[i];
            }

            SimWorld.World.World? world = Find.World;
            string loadId = world != null ? world.NextLoadId("Faction") : "Faction_Outlaws";
            var outlaws = new Faction(def, "outlaws", loadId);
            world?.factions.Add(outlaws);
            manager.Add(outlaws);
            // Only the player is given a relation: nobody else ever meets them. The permanent-enemy branch draws nothing.
            Faction? player = manager.OfPlayer;
            if (player != null) outlaws.TryMakeInitialRelationsWith(player, Rand.Current);
            return outlaws;
        }

        /// <summary>The most outlaws that come against a civilization of <paramref name="people"/> living people:
        /// <see cref="ShareOfTown"/> of them, between <see cref="MinBand"/> and <see cref="MaxBand"/>.</summary>
        public static int BandCap(int people) => BandCap(people, 1f);

        /// <summary>The same, for a band grown <paramref name="factor"/> times by being left loose
        /// (<see cref="OutlawBoldness"/>): the dozen grows, the share of the town does not.</summary>
        public static int BandCap(int people, float factor) =>
            Math.Max(MinBand, Math.Min((int)Math.Round(MaxBand * Math.Max(1f, factor)), (int)Math.Round(people * ShareOfTown)));

        /// <summary>Holds <paramref name="squad"/> to <see cref="BandCap"/> for <paramref name="target"/>, dropping the
        /// tail as <see cref="WarBand.HoldToBand"/> does. Returns how many were dropped.</summary>
        public static int HoldToBand(List<Pawn> squad, IIncidentTarget? target) => HoldToBand(squad, target, 1f);

        /// <summary>The same, for a band grown <paramref name="factor"/> times (<see cref="BandCap(int, float)"/>).</summary>
        public static int HoldToBand(List<Pawn> squad, IIncidentTarget? target, float factor)
        {
            if (squad == null) throw new ArgumentNullException(nameof(squad));
            int people = target?.PlayerPawnsForStoryteller.Count(p => !p.Dead) ?? 0;
            int cap = BandCap(people, factor);
            if (squad.Count <= cap) return 0;
            int dropped = squad.Count - cap;
            squad.RemoveRange(cap, dropped);
            return dropped;
        }

        /// <summary>
        /// Brings a band the raid points left under <see cref="MinBand"/> up to it, adding outlaws of the kinds already
        /// in it. Returns how many were added; draws only when it adds anyone.
        /// <para/><b>Why top up rather than call the band off.</b> The points that size a raid follow what the town
        /// has worth taking, so a young, poor town drew bands of one or two, and two outlaws robbed the carts while the
        /// pardon letter said a band under three is too few to rob the roads (Dec 28 playtest, militarist seed 99,
        /// "a band of 2 robbed the carts"). Two men on a road are a pair of thieves, not a band; the robber bands of
        /// the record ran from a handful up, because a man alone could not hold a road or carry off a cart's load.
        /// Calling the incident off would take the one threat a young peaceful town meets out of its first seasons,
        /// which is the flat start the engagement studies name as the failure mode; frontier settlements met thieves
        /// and horse-stealers from their first year. So the storyteller's turn still comes, as the smallest band that
        /// is a band. A town this small still outnumbers three four to one once it has a dozen fighters, so they keep
        /// to the roads and rob the carts (<see cref="OutlawRoads"/>), a loss of days of food, not lives.
        /// </para>
        /// </summary>
        public static int TopUp(List<Pawn> squad, Faction faction)
        {
            if (squad == null) throw new ArgumentNullException(nameof(squad));
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            int have = squad.Count;
            if (have == 0 || have >= MinBand) return 0;
            int added = 0;
            while (squad.Count < MinBand)
            {
                // The kinds already in the band, in turn: no draw to pick one, so a band of two adds its first man's kind.
                PawnKindDef? kind = squad[added % have].kindDef;
                if (kind == null) break;
                squad.Add(Pawns.Generation.PawnGenerator.GeneratePawn(new Pawns.Generation.PawnGenerationRequest(
                    kind, mustBeCapableOfViolence: true, faction: faction)));
                added++;
            }
            return added;
        }

        /// <summary>Why they came, for the raid letter in place of <see cref="RaidCause.WhyHostile"/>.</summary>
        public const string Why = "Outlaws answer to no chief and keep no treaty: deserters, exiles and the hungry, after what the town has stored.";
    }
}
