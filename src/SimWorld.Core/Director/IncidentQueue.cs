using System.Collections.Generic;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.Director
{
    /// <summary>One incident scheduled to fire at a future tick (RimWorld: <c>Verse.QueuedIncident</c>).</summary>
    public sealed class QueuedIncident : IExposable
    {
        public IncidentDef def = null!;
        public float points;
        public bool forced;
        public IIncidentTarget? target;

        /// <summary>The faction the incident is to be carried out by (<see cref="IncidentParms.faction"/>), or
        /// null to let the worker choose as it does for any firing. A reprisal raid is queued by the one faction
        /// that was refused (<see cref="Quests.QuestPart_Tribute"/>); without this it would arrive under whatever
        /// enemy the raid worker happened to draw.</summary>
        public Faction? faction;
        public int fireTick;

        public QueuedIncident()
        {
        }

        public QueuedIncident(FiringIncident firingIncident, int fireTick)
        {
            def = firingIncident.def;
            points = firingIncident.parms.points;
            forced = firingIncident.parms.forced;
            target = firingIncident.parms.target;
            faction = firingIncident.parms.faction;
            this.fireTick = fireTick;
        }

        public FiringIncident ToFiringIncident() =>
            new FiringIncident(def, null, new IncidentParms { target = target!, points = points, forced = forced, faction = faction });

        public void ExposeData()
        {
            IncidentDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref forced, "forced");
            Scribe_References.Look(ref target, "target");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref fireTick, "fireTick");
        }
    }

    /// <summary>
    /// Incidents selected to fire later rather than immediately (RimWorld: <c>Verse.IncidentQueue</c>) — a
    /// storyteller comp can schedule one ahead instead of firing it the moment it's picked.
    /// </summary>
    public sealed class IncidentQueue : IExposable
    {
        private List<QueuedIncident> queued = new List<QueuedIncident>();

        public IReadOnlyList<QueuedIncident> Queued => queued;

        public void Add(FiringIncident firingIncident, int fireTick)
        {
            queued.Add(new QueuedIncident(firingIncident, fireTick));
        }

        /// <summary>
        /// Whether a raid already aimed at the town is waiting to land: a reprisal promised on a refusal
        /// (<see cref="Quests.QuestPart_Tribute"/>), or a war party seen on the road (<see cref="RaidForewarning"/>).
        /// While one is, the storyteller's own raids wait behind it, as they do for a war party on the road: on
        /// handsoff-99 day 553 the storyteller mustered a second Grey Keep band the day before the reprisal it had
        /// just been refused landed, and the two fell on the town together. A people answering an insult sends one
        /// war party, not two.
        /// </summary>
        public bool AnyRaidQueued()
        {
            for (int i = 0; i < queued.Count; i++)
            {
                IncidentDef? def = queued[i].def;
                if (def?.workerClass != null && typeof(IncidentWorker_RaidEnemy).IsAssignableFrom(def.workerClass)) return true;
            }
            return false;
        }

        /// <summary>Fires every entry whose <see cref="QueuedIncident.fireTick"/> has arrived, through <see cref="Storyteller.TryFire"/>.</summary>
        public void IncidentQueueTick()
        {
            int now = Find.TickManager.TicksGame;
            for (int i = queued.Count - 1; i >= 0; i--)
            {
                if (queued[i].fireTick <= now)
                {
                    QueuedIncident q = queued[i];
                    queued.RemoveAt(i);
                    Find.Storyteller.TryFire(q.ToFiringIncident());
                }
            }
        }

        public void ExposeData()
        {
            List<QueuedIncident>? list = queued;
            Scribe_Collections.Look(ref list, "queued", LookMode.Deep);
            queued = list ?? new List<QueuedIncident>();
        }
    }
}
