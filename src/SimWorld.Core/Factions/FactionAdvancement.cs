using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Research;
using SimWorld.Sim;

namespace SimWorld.Factions
{
    /// <summary>
    /// Rival civilizations advance too (era-arc finding 5: "defence scales with neither").
    ///
    /// <para/><b>The RimWorld mechanic.</b> A faction's <see cref="FactionDef.techLevel"/> caps the gear its pawns
    /// are generated with (<see cref="Pawns.Generation.PawnWeaponGenerator"/>), and its roster of
    /// <see cref="Pawns.PawnKindDef"/>s, each priced in <see cref="Pawns.PawnKindDef.combatPower"/>, sets what a
    /// raid's points buy. Both are fixed for the life of a RimWorld game, because a RimWorld game lives in one age.
    ///
    /// <para/><b>Shaped by the arc.</b> Here the game crosses eight eras, and a fixed raider is a stone-age band
    /// forever: its threat could only grow by head count, which is the era multiplier this replaces (commit
    /// 868d0a5). So the world keeps its own clock. A rival civilization enters each era when a nominal settlement
    /// would (<see cref="EraDef.intendedYears"/>, the pacing intent), and like the player it fights with the era it
    /// has mastered, the one before the era it is in (<see cref="ArmsEra"/>): its tech level is that era's
    /// (<see cref="TechLevelOf"/>), whatever its def says, and its raiding roster narrows to that era's kinds
    /// (<see cref="Pawns.PawnKindDef.era"/>). Points stay RimWorld's formula; the later kinds cost more of them,
    /// so the same points buy fewer, better-armed raiders.
    ///
    /// <para/><b>A clock, bounded by the player</b> (<c>docs/design/era-progression.md</c> §4). The world does
    /// not wait: a town that falls behind its clock meets raiders a step ahead of it, and one that keeps up meets
    /// its equals. But RimWorld scales what it sends by the colony (wealth and colonists,
    /// <c>StorytellerUtility.DefaultThreatPointsNow</c>), not by the calendar, and <c>the-loop.md</c> settled
    /// that pressure here is scaled to the player's own growth. So the rivals are never more than one era past
    /// the civilization (<see cref="RivalEra"/>): a town two ages behind is outclassed by one age, not two, and
    /// can still claw back. A town ahead of the clock keeps its lead; the clock does not chase it.
    ///
    /// <para/>Stateless: everything is derived from the game clock and the content, so there is nothing to save.
    /// The player's own faction is never advanced here: its age is its research.
    /// </summary>
    public static class FactionAdvancement
    {
        /// <summary>The game day the world enters <paramref name="era"/>: the sum of the
        /// <see cref="EraDef.intendedYears"/> of every era before it, in days. 0 for the first era.</summary>
        public static float DayReached(EraDef era)
        {
            if (era == null) throw new ArgumentNullException(nameof(era));
            float years = 0f;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                if (eras[i].order < era.order) years += eras[i].intendedYears;
            }
            return years * GenDate.DaysPerYear;
        }

        /// <summary>The latest era the world has reached by <paramref name="ticksGame"/>, or null with no eras loaded.</summary>
        public static EraDef? WorldEraAt(int ticksGame)
        {
            EraDef? reached = null;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                EraDef era = eras[i];
                // In ticks, not float days: a float day loses the last tick before an era late in the ladder.
                if ((double)DayReached(era) * GenDate.TicksPerDay > ticksGame) continue;
                if (reached == null || era.order > reached.order) reached = era;
            }
            return reached;
        }

        /// <summary>The world's era now (tick 0 when no game clock runs, e.g. during world generation).</summary>
        public static EraDef? WorldEra() => WorldEraAt(Find.TickManager?.TicksGame ?? 0);

        /// <summary>
        /// The era the rival civilizations are in: the world's (<see cref="WorldEra"/>), but never more than one
        /// era past the era the player's civilization is in (<see cref="ResearchManager.CurrentEra"/>), and for a
        /// season after that civilization's own era turn no further past it than before the turn
        /// (<see cref="ArmsLagTicks"/>).
        /// </summary>
        public static EraDef? RivalEra()
        {
            EraDef? world = WorldEra();
            if (world == null) return null;
            ResearchManager research = Find.ResearchManager;
            EraDef? player = research.CurrentEra;
            if (player == null || world.order <= player.order + 1) return world;
            // Within a season of the town's own era turn the bound stays where it stood before the turn: the
            // rivals hold the era the town has just entered, not the one past it (ArmsLagTicks).
            if (InArmsLag(Find.TickManager?.TicksGame ?? 0)) return player;
            return research.NextEra ?? world;
        }

        /// <summary>
        /// How long after the player's civilization enters a new era the rivals' bound (<see cref="RivalEra"/>)
        /// still holds where it stood before: one season.
        ///
        /// <para/><b>Why.</b> The bound is one era past the player's, so when the world's clock is ahead, the
        /// town's own era turn used to lift every raider's arms an era the same tick: the day a town first
        /// smelts steel its neighbours arrive carrying the age after it. No neighbour learns a new age's arms
        /// from someone else's research overnight. Weapons spread by trade, capture and copying, and that took
        /// years: the stirrup and gunpowder took centuries to cross Eurasia, the musket decades to reach the
        /// peoples next to those who first carried it. A season is the game's compressed share of that lag,
        /// the same span <see cref="Director.RaidAftermath"/> gives a sacked town to recover.
        ///
        /// <para/><b>Why not a raid lull.</b> era-progression.md section 5 proposed holding off raids for a few
        /// days after a turn. Raiders did not stay home because a neighbour entered a new age, so this holds
        /// back the raiders' arms and nothing else: raids come as they would, armed as they were.
        /// </summary>
        public const int ArmsLagTicks = GenDate.TicksPerQuadrum;

        /// <summary>Whether the rivals' arms still lag the player's latest era turn at <paramref name="ticksGame"/>.</summary>
        public static bool InArmsLag(int ticksGame)
        {
            int turned = Find.God.LastEraTurnTick;
            return turned >= 0 && ticksGame >= turned && ticksGame - turned < ArmsLagTicks;
        }

        /// <summary>The era a civilization in <paramref name="era"/> fights with: the one before it, the era it has
        /// mastered, as <see cref="ResearchManager.MasteredEra"/> is for the player. Null in the first era.</summary>
        public static EraDef? ArmsEra(EraDef? era)
        {
            if (era == null) return null;
            EraDef? before = null;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                if (eras[i].order < era.order && (before == null || eras[i].order > before.order)) before = eras[i];
            }
            return before;
        }

        /// <summary>Whether <paramref name="faction"/> advances with the world: every faction but the player's.</summary>
        public static bool Advances(Faction? faction) => faction != null && !faction.def.isPlayer;

        /// <summary>The era <paramref name="faction"/> is in: <see cref="RivalEra"/>, for a rival; null for the
        /// player (whose age is its research) and for no faction.</summary>
        public static EraDef? EraOf(Faction? faction) => Advances(faction) ? RivalEra() : null;

        /// <summary>
        /// The tech level <paramref name="faction"/>'s gear, goods and reach are capped at. A rival's is its arms
        /// era's (<see cref="ArmsEra"/>), or the first era's before it has mastered one: a Neolithic tribe in a
        /// Medieval world forges steel, and a borderland people in the Bronze age fights with what the age before
        /// it made. Its def's level is not a floor. It used to be, and a people whose def said Industrial
        /// (<c>OutlanderCivilization</c>) walked into a Bronze-age world with revolvers, sold them from its caravans
        /// and sieged towns with guns: a time-traveller, not a neighbour. Every people lives in the world's age, the
        /// more worldly ones included; the def's level is flavour (its names, when it emerges), not what it carries.
        /// A faction with no tech at all (animals) keeps its def's level. The player's is the tech level of the era its civilization is in (<see cref="PlayerEra"/>), not its def's:
        /// <c>PlayerCivilization</c> is Industrial because RimWorld's colony faction is, and capped at that a
        /// sticks-and-stones band was founded with revolvers it carried into the Exotic age (era-arc §12.4).
        /// RimWorld caps a pawn's gear at its faction's level; here every faction lives through eight of them, so
        /// its level is its era's. The def's level stands only when no eras are loaded.
        /// </summary>
        public static TechLevel TechLevelOf(Faction faction)
        {
            if (faction == null) throw new ArgumentNullException(nameof(faction));
            return TechLevelOf(faction.def);
        }

        /// <summary>
        /// <see cref="TechLevelOf(Faction)"/> for a people of <paramref name="def"/> that holds no faction yet: a
        /// newcomer on its way to settle (<see cref="World.EmergenceManager"/>) travels as a people of its kind in
        /// the world's age would, not as its def's level says.
        /// </summary>
        public static TechLevel TechLevelOf(FactionDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            TechLevel own = def.techLevel;
            if (def.isPlayer) return PlayerEra()?.techLevel ?? own;
            if (own <= TechLevel.Animal) return own; // beasts carry no age's gear
            EraDef? era = RivalEra();
            if (era == null) return own;
            return (ArmsEra(era) ?? FirstEra())?.techLevel ?? own;
        }

        /// <summary>The first era of the ladder (lowest <see cref="EraDef.order"/>), or null with no eras loaded.</summary>
        public static EraDef? FirstEra()
        {
            EraDef? first = null;
            IReadOnlyList<EraDef> eras = DefDatabase<EraDef>.AllDefsListForReading;
            for (int i = 0; i < eras.Count; i++)
            {
                if (first == null || eras[i].order < first.order) first = eras[i];
            }
            return first;
        }

        /// <summary>
        /// The era the player's civilization is in: <see cref="ResearchManager.CurrentEra"/>, or the scenario's
        /// starting era while that is later. A new game founds its settlement before the scenario seeds the
        /// research of the eras before its start (<c>Game.NewGame</c>), so the founders are generated while research
        /// still reads the first era; the game's scenario says where history begins. Null with no eras loaded.
        /// </summary>
        public static EraDef? PlayerEra()
        {
            EraDef? era = Find.ResearchManager?.CurrentEra;
            EraDef? start = null;
            // The game's own scenario, not the static Scenario.Current, which outlives the game that set it.
            IReadOnlyList<Scenario.ScenPart>? parts = Find.CurrentGame?.Scenario.AllParts;
            if (parts != null)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    if (parts[i] is Scenario.ScenPart_StartingEra starting && starting.era != null) start = starting.era;
                }
            }
            return start != null && (era == null || start.order > era.order) ? start : era;
        }

        /// <summary>
        /// <paramref name="options"/> narrowed to what <paramref name="faction"/> fields now: the kinds of the
        /// latest era it has mastered (<see cref="ArmsEra"/>) that the roster offers. A kind with no <see cref="Pawns.PawnKindDef.era"/>
        /// counts as before every era, so a roster of only such kinds is returned whole, and a
        /// tribe fields its stone-age band until its first era kinds come due. The player's faction, and any
        /// roster with nothing to narrow, come back unchanged. Costs no random draw.
        /// </summary>
        public static List<PawnGenOption> CurrentRoster(List<PawnGenOption> options, Faction? faction)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (!Advances(faction)) return options;
            int reached = ArmsEra(EraOf(faction))?.order ?? -1;

            int best = int.MinValue;
            for (int i = 0; i < options.Count; i++)
            {
                int tier = Tier(options[i]);
                if (tier <= reached && tier > best) best = tier;
            }
            if (best == int.MinValue) return options;

            var kept = new List<PawnGenOption>(options.Count);
            for (int i = 0; i < options.Count; i++)
            {
                if (Tier(options[i]) == best) kept.Add(options[i]);
            }
            return kept.Count == options.Count ? options : kept;
        }

        private static int Tier(PawnGenOption option) => option.kind?.era?.order ?? -1;
    }
}
