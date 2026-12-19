using System.Collections.Generic;

using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.Health
{
    /// <summary>
    /// A disease that passes from the sick to the people around them (lane L7, tension C5). RimWorld's diseases
    /// strike one colonist at a time and never spread, so a plague in a town of forty touched one person. Here the
    /// sick give it to whoever shares their roof or works beside them: once an hour, everyone in the same room and
    /// within <see cref="HediffCompProperties_Contagious.range"/> cells may catch it, at the disease's own
    /// <see cref="HediffCompProperties_Contagious.chancePerHour"/>, scaled down by any immunity they carry.
    ///
    /// <para/>So the town's own shape is the risk: a crowded longhouse spreads a fever that scattered huts would
    /// not, and a sickbed in the room where the band sleeps puts everyone in it at risk. Tending does not stop the
    /// spread; recovering does (the sick stop being contagious once immunity wins and the disease ebbs below
    /// <see cref="HediffCompProperties_Contagious.minSeverity"/>).
    ///
    /// <para/><b>Analogue.</b> Smallpox and plague passed by breath and touch within households, which is why the
    /// Antonine plague followed the legions' camps and why medieval towns shut the sick in their houses.
    /// Cholera is not contagious this way (Snow's Broad Street pump, 1854: it came from the water), and its def
    /// carries no such comp. The chances are this port's, not sourced; tests pin that the sick spread it to the
    /// person beside them and not to someone across the map.
    ///
    /// <para/><b>Parked.</b> A quarantine order: the sim has no lever that keeps a citizen in one room, so offering
    /// one would be a lever with no path. Until it does, separating the sick is done by where they sleep.
    /// Contagion acts on spawned pawns; a disease raced off-map by <c>AbstractDiseaseResolver</c> does not spread.
    /// </summary>
    public class HediffComp_Contagious : HediffComp
    {
        public HediffCompProperties_Contagious Props => (HediffCompProperties_Contagious)props;

        public override void CompPostTick(ref float severityAdjustment)
        {
            Pawn pawn = Pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned) return;
            if (!pawn.IsHashIntervalTick(GenDate.TicksPerHour)) return;
            if (parent.Severity < Props.minSeverity) return;
            Map.Map? map = pawn.Map;
            if (map == null) return;
            Building.Room? room = map.roomTracker.RoomAt(pawn.Position);
            if (room == null) return;

            IReadOnlyList<Pawn> others = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < others.Count; i++)
            {
                Pawn other = others[i];
                if (other == pawn || other.Dead || other.RaceProps == null || !other.RaceProps.Humanlike) continue;
                if (!WithinReach(pawn, other, room, map)) continue;
                float chance = Props.chancePerHour * other.health.immunity.DiseaseContractChanceFactor(parent.def);
                if (chance <= 0f || Rand.ValueSeeded(Seed(pawn, other)) >= chance) continue;
                Infect(pawn, other);
            }
        }

        /// <summary>Its own seed, like immunity's spread: a spread moves no other roll in the game, so a town with a
        /// sick citizen does not diverge everywhere else from one without. A stable hash of the two people, the hour
        /// and the disease.</summary>
        private int Seed(Pawn from, Pawn to) =>
            (from.thingIDNumber * 397) ^ (to.thingIDNumber * 7919) ^ ((Find.TickManager?.TicksGame ?? 0) * 31)
            ^ World.GenText.StableStringHash(parent.def.defName);

        private bool WithinReach(Pawn from, Pawn to, Building.Room room, Map.Map map)
        {
            if (!ReferenceEquals(map.roomTracker.RoomAt(to.Position), room)) return false;
            int dx = from.Position.x - to.Position.x;
            int dz = from.Position.z - to.Position.z;
            return dx * dx + dz * dz <= Props.range * Props.range;
        }

        private void Infect(Pawn from, Pawn to)
        {
            Hediff caught = to.health.AddHediff(parent.def);
            caught.sourceIncident = parent.sourceIncident;
            string disease = parent.def.label ?? parent.def.defName;
            Find.Storyteller?.RecordChronicle(to.Label + " caught " + disease + " from " + from.Label + ".");
            Find.LetterStack?.ReceiveLetter(
                "Spreading: " + to.Label,
                to.Label + " has caught " + disease + " from " + from.Label + ". It passes between people who share a roof or "
                    + "work side by side; the sick who sleep apart from the healthy spread it less.",
                LetterDefOf.NegativeEvent,
                new List<string> { to.GetUniqueLoadID() });
        }
    }

    /// <summary>How a <see cref="HediffComp_Contagious"/> disease spreads.</summary>
    public class HediffCompProperties_Contagious : HediffCompProperties
    {
        /// <summary>Chance an hour that one person within reach catches it, before their immunity.</summary>
        public float chancePerHour = 0.01f;

        /// <summary>Cells: how close, in the same room, counts as within reach.</summary>
        public int range = 6;

        /// <summary>Below this severity the sick are not catching (early on, or recovering).</summary>
        public float minSeverity = 0.2f;

        public HediffCompProperties_Contagious() : base(typeof(HediffComp_Contagious))
        {
        }

        public override IEnumerable<string> ConfigErrors(HediffDef parent)
        {
            foreach (string e in base.ConfigErrors(parent)) yield return e;
            if (chancePerHour < 0f || chancePerHour > 1f) yield return "HediffCompProperties_Contagious: chancePerHour must be 0-1.";
            if (range < 0) yield return "HediffCompProperties_Contagious: range must not be negative.";
        }
    }
}
