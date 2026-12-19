using System;
using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Map.View
{
    /// <summary>
    /// Where the settlement's dead lie: its graves with whose each is, its pyres, and its common pit
    /// (<see cref="CaptureRestingPlaces()"/>). A grave is drawn from the chunks like any building (its
    /// <see cref="ThingView"/>); this is what the chunk cannot say: whose grave it is and whether the earth is back
    /// over it, so the host can label it ("grave of Ada, buried day 41") and draw a mound or an open pit.
    ///
    /// <para/>A slow-clock capture like <see cref="SettlementBuildings"/>: read it when the inspector opens or the
    /// player clicks, not every frame. Values and names only, as everything in this namespace.
    /// </summary>
    public sealed partial class MapViewSnapshot
    {
        /// <summary>The resting places of whichever settlement the god has open.</summary>
        public static RestingPlaces CaptureRestingPlaces()
        {
            int? tile = FocusedTile(out string? reason);
            if (tile == null) return AbsentRestingPlaces(reason!);
            return CaptureRestingPlaces(tile.Value);
        }

        /// <summary>The resting places of the settlement on <paramref name="tile"/>.</summary>
        public static RestingPlaces CaptureRestingPlaces(int tile)
        {
            SimWorld.Map.Map? map = InteriorOf(tile, out string? reason, out _);
            if (map == null) return AbsentRestingPlaces(reason!);
            return CaptureRestingPlaces(map);
        }

        /// <summary>The resting places on a map held directly, for the core's own tests and tools.</summary>
        public static RestingPlaces CaptureRestingPlaces(SimWorld.Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));

            var graves = new List<GraveView>();
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(GraveDefOf.Grave);
            for (int i = 0; i < built.Count; i++)
            {
                if (!(built[i] is Building_Grave g)) continue;
                Things.Corpse? body = g.Corpse;
                Pawns.Pawn? who = body?.InnerPawn;
                int buried = g.BuriedTick;
                graves.Add(new GraveView(
                    g.thingIDNumber, g.def.defName, g.Label, g.Position,
                    who != null ? who.Label : g.AssignedName,
                    who != null ? who.thingIDNumber : (g.IsAssigned ? g.AssignedPawnId : (int?)null),
                    body != null, g.IsFilled,
                    buried >= 0 ? buried / GenDate.TicksPerDay : (int?)null,
                    body != null ? body.timeOfDeath / GenDate.TicksPerDay : (int?)null));
            }

            var pyres = new List<PyreView>();
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(PyreDefOf.FuneralPyre);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!(stacks[i] is Building_Pyre p)) continue;
                pyres.Add(new PyreView(p.thingIDNumber, p.def.defName, p.Label, p.Position, p.BodyCount, Building_Pyre.Capacity,
                    p.IsLit, p.BurnFraction));
            }

            IReadOnlyList<IntVec3> pitCells = Array.Empty<IntVec3>();
            Zone_Stockpile? dump = GraveyardInitiative.DumpOf(map);
            if (dump != null) pitCells = new List<IntVec3>(dump.Cells);

            return new RestingPlaces(true, null, Find.TickManager.TicksGame, graves, pyres, pitCells,
                GraveyardInitiative.RiteFor(Find.ResearchManager?.CurrentEra) == StrangersRite.Pyre ? StrangersRiteView.Pyre : StrangersRiteView.Pit);
        }

        private static RestingPlaces AbsentRestingPlaces(string reason) =>
            new RestingPlaces(false, reason, Find.TickManager.TicksGame, Array.Empty<GraveView>(), Array.Empty<PyreView>(),
                Array.Empty<IntVec3>(), StrangersRiteView.Pit);
    }

    /// <summary>How the age puts strangers' dead away: a common pit, or a pyre.</summary>
    public enum StrangersRiteView
    {
        Pit,
        Pyre,
    }

    /// <summary>The settlement's graves, pyres and common pit (<see cref="MapViewSnapshot.CaptureRestingPlaces()"/>).</summary>
    public sealed class RestingPlaces
    {
        internal RestingPlaces(bool hasMap, string? absenceReason, int ticksGame, IReadOnlyList<GraveView> graves,
            IReadOnlyList<PyreView> pyres, IReadOnlyList<IntVec3> pitCells, StrangersRiteView strangersRite)
        {
            HasMap = hasMap;
            AbsenceReason = absenceReason;
            TicksGame = ticksGame;
            Graves = graves;
            Pyres = pyres;
            PitCells = pitCells;
            StrangersRite = strangersRite;
        }

        /// <summary>False when no interior is open; <see cref="AbsenceReason"/> says why.</summary>
        public bool HasMap { get; }

        public string? AbsenceReason { get; }

        public int TicksGame { get; }

        /// <summary>Every grave standing, in the map's own order.</summary>
        public IReadOnlyList<GraveView> Graves { get; }

        /// <summary>Every pyre standing, lit or not.</summary>
        public IReadOnlyList<PyreView> Pyres { get; }

        /// <summary>The cells of the common pit strangers' dead are laid and covered in ("mass grave"), or none.</summary>
        public IReadOnlyList<IntVec3> PitCells { get; }

        /// <summary>The age's custom for strangers' dead.</summary>
        public StrangersRiteView StrangersRite { get; }

        /// <summary>The grave whose <see cref="GraveView.ThingId"/> is <paramref name="thingId"/>, or null.</summary>
        public GraveView? GraveById(int thingId)
        {
            for (int i = 0; i < Graves.Count; i++)
            {
                if (Graves[i].ThingId == thingId) return Graves[i];
            }
            return null;
        }
    }

    /// <summary>One grave: whose it is, and whether the person is laid in it and the earth is back over them.</summary>
    public sealed class GraveView
    {
        internal GraveView(int thingId, string defName, string label, IntVec3 position, string? personName, int? personId,
            bool occupied, bool filled, int? buriedDay, int? diedDay)
        {
            ThingId = thingId;
            DefName = defName;
            Label = label;
            Position = position;
            PersonName = personName;
            PersonId = personId;
            IsOccupied = occupied;
            IsFilled = filled;
            BuriedDay = buriedDay;
            DiedDay = diedDay;
        }

        /// <summary>The grave's <see cref="ThingView.ThingId"/>, to match it to the Thing drawn from the chunks.</summary>
        public int ThingId { get; }

        public string DefName { get; }

        /// <summary>"grave of Ada", "grave dug for Ada", or "grave" for one dug for nobody yet.</summary>
        public string Label { get; }

        public IntVec3 Position { get; }

        /// <summary>Whose grave it is: the person lying in it, or the one it is dug for; null for nobody yet.</summary>
        public string? PersonName { get; }

        /// <summary>That person's citizen id (the god view's citizen handle), or null.</summary>
        public int? PersonId { get; }

        /// <summary>A body is laid in it.</summary>
        public bool IsOccupied { get; }

        /// <summary>The body is laid in and the earth is back over it: a mound, not an open pit.</summary>
        public bool IsFilled { get; }

        /// <summary>The game day the grave was filled in, or null while it is not.</summary>
        public int? BuriedDay { get; }

        /// <summary>The game day the person in it died, or null for an empty grave.</summary>
        public int? DiedDay { get; }
    }

    /// <summary>One funeral pyre: how many bodies are laid on it, and whether it burns.</summary>
    public sealed class PyreView
    {
        internal PyreView(int thingId, string defName, string label, IntVec3 position, int bodies, int capacity, bool burning,
            float burnFraction)
        {
            ThingId = thingId;
            DefName = defName;
            Label = label;
            Position = position;
            Bodies = bodies;
            Capacity = capacity;
            IsBurning = burning;
            BurnFraction = burnFraction;
        }

        public int ThingId { get; }

        public string DefName { get; }

        /// <summary>"funeral pyre", or "burning pyre" once lit.</summary>
        public string Label { get; }

        public IntVec3 Position { get; }

        /// <summary>Bodies laid on it.</summary>
        public int Bodies { get; }

        /// <summary>The most it takes.</summary>
        public int Capacity { get; }

        public bool IsBurning { get; }

        /// <summary>How far the burning has gone, 0 to 1.</summary>
        public float BurnFraction { get; }
    }
}
