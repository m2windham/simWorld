using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.Building
{
    /// <summary>
    /// A grave: one body, put away (RimWorld: <c>RimWorld.Building_Grave</c>). It is a
    /// <see cref="Building_Casket"/> that also <i>wants</i> something — as an <see cref="IHaulDestination"/> it
    /// has storage settings, a priority, and an answer to "will you take this body" — so a hauler carrying a
    /// corpse can be sent to it and the corpse goes into <see cref="Building_Casket.innerContainer"/>.
    /// <para/>
    /// <b>What a grave changes.</b> A body inside is not on the map, so nobody sees it
    /// (<see cref="Corpse.GiveObservedThought"/> asks <see cref="StoreUtility.StoringThing"/>), it is not a
    /// candidate to haul, and it does not rot where anyone can watch it. The grave names who lies there
    /// (<see cref="Label"/>), and the person is still reachable through the god view's citizen lookup, which
    /// finds the body here as it did lying on the map.
    /// <para/>
    /// <b>Settings.</b> <see cref="GetParentStoreSettings"/> is what the def says a grave can ever take (corpses);
    /// <see cref="GetStoreSettings"/> is what this grave is set to take, copied from the def's defaults when it
    /// is made and saved with it. <see cref="Accepts"/> is RimWorld's: the casket can hold it, nobody is
    /// already in here, and the settings allow it.
    /// <para/>
    /// <b>A grave is dug for one named person</b> (RimWorld's <c>assignedPawn</c>, the <c>IAssignableBuilding</c>
    /// half of this class). The settlement sets a finished grave aside for the longest-dead of its own who has none
    /// (<see cref="GraveyardInitiative"/>), and from then on it takes that person's body and nobody else's. Held as
    /// the person's thing id and name rather than a reference: the person is dead, their body may be destroyed
    /// before the grave is filled, and a name outlives both. RimWorld's player assigns by hand; here the settlement
    /// does, as a village digs the grave for the one it is burying.
    /// <para/>
    /// <b>Laid in, then filled in.</b> A body laid in the pit is not yet buried: somebody shovels the earth back
    /// (<see cref="JobDriver_BuryCorpse"/>, or <see cref="JobDriver_FillGrave"/> when the bearer was called away).
    /// <see cref="IsFilled"/> says whether that has happened, and <see cref="BuriedTick"/> when.
    /// </summary>
    public class Building_Grave : Building_Casket, IStoreSettingsParent, IHaulDestination
    {
        private StorageSettings storageSettings;

        /// <summary>The thing id of the person this grave is dug for, or -1 when it is nobody's yet.</summary>
        private int assignedPawnId = -1;

        /// <summary>That person's name, kept so a grave dug for someone can say whose it is before the body is in it.</summary>
        private string? assignedName;

        /// <summary>Whether the earth has been shovelled back over the body in it.</summary>
        private bool filled;

        /// <summary>The tick the grave was filled in, or -1 before.</summary>
        private int buriedTick = -1;

        public Building_Grave()
        {
            // The def is not set yet, so the settings cannot ask their parent: PostMake does that once it is.
            storageSettings = new StorageSettings { Owner = this };
        }

        public bool HasCorpse => Corpse != null;

        public Corpse? Corpse
        {
            get
            {
                for (int i = 0; i < innerContainer.Count; i++)
                {
                    if (innerContainer[i] is Corpse corpse) return corpse;
                }
                return null;
            }
        }

        /// <summary>The thing id of the person this grave is set aside for, or -1.</summary>
        public int AssignedPawnId => assignedPawnId;

        /// <summary>The name of the person this grave is set aside for, or null.</summary>
        public string? AssignedName => assignedPawnId >= 0 ? assignedName : null;

        public bool IsAssigned => assignedPawnId >= 0;

        /// <summary>A body lies in it and the earth is back over it: the person is buried.</summary>
        public bool IsFilled => HasCorpse && filled;

        /// <summary>The tick the grave was filled in, or -1 while it is not.</summary>
        public int BuriedTick => IsFilled ? buriedTick : -1;

        /// <summary>Sets this grave aside for <paramref name="who"/> (RimWorld: <c>CompAssignableToPawn_Grave</c>'s
        /// assignment). A grave already holding a body keeps it: only an empty grave can be dug for someone.</summary>
        public bool AssignTo(Pawn who)
        {
            if (who == null || HasCorpse) return false;
            assignedPawnId = who.thingIDNumber;
            assignedName = who.Label;
            return true;
        }

        /// <summary>Frees an empty grave set aside for someone whose body is gone; a filled grave keeps its dead.</summary>
        public void Unassign()
        {
            if (HasCorpse) return;
            assignedPawnId = -1;
            assignedName = null;
        }

        /// <summary>The earth is back over the body: it is buried. Nothing to fill over an empty pit.</summary>
        public bool FillIn()
        {
            if (!HasCorpse || filled) return false;
            filled = true;
            buriedTick = Find.TickManager?.TicksGame ?? 0;
            return true;
        }

        /// <summary>RimWorld shows the storage tab only while the grave could still be set to take someone.</summary>
        public bool StorageTabVisible => !HasCorpse;

        public StorageSettings GetStoreSettings() => storageSettings;

        public StorageSettings? GetParentStoreSettings() => def?.building?.fixedStorageSettings;

        /// <summary>"grave", "grave dug for Bob" once it is set aside for him, "grave of Bob" once he lies in it.
        /// RimWorld's grave is labelled the same for ever and says who is in it on its inspect string; this port has
        /// no inspect pane, and the label is the one piece of text a host or a log reads off a Thing, so it carries
        /// the name.</summary>
        public override string Label
        {
            get
            {
                Pawn? who = Corpse?.InnerPawn;
                if (who != null) return "grave of " + who.Label;
                return AssignedName != null ? "grave dug for " + AssignedName : base.Label;
            }
        }

        public override void PostMake()
        {
            base.PostMake();
            storageSettings = new StorageSettings(this);
            StorageSettings? defaults = def.building?.defaultStorageSettings;
            if (defaults != null) storageSettings.CopyFrom(defaults);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            StorageSettings? settings = storageSettings;
            Scribe_Deep.Look(ref settings, "storageSettings");
            storageSettings = settings ?? new StorageSettings();
            storageSettings.Owner = this;
            Scribe_Values.Look(ref assignedPawnId, "assignedPawnId", -1);
            Scribe_Values.Look(ref assignedName, "assignedName");
            // A save from before graves were filled by hand held only buried bodies: one with a body in it loads filled.
            Scribe_Values.Look(ref filled, "filled", HasCorpse);
            Scribe_Values.Look(ref buriedTick, "buriedTick", -1);
        }

        public override bool Accepts(Thing thing)
        {
            if (!base.Accepts(thing)) return false;
            if (HasCorpse) return false;
            if (assignedPawnId >= 0 && (!(thing is Corpse body) || body.InnerPawn == null || body.InnerPawn.thingIDNumber != assignedPawnId)) return false;
            return storageSettings.AllowedToAccept(thing);
        }

        /// <summary>A body laid in is an open grave until somebody fills it in.</summary>
        public override bool TryAcceptThing(Thing thing)
        {
            if (!base.TryAcceptThing(thing)) return false;
            filled = false;
            buriedTick = -1;
            return true;
        }

        public override bool TryAcceptCarried(Pawn_CarryTracker hands)
        {
            if (!base.TryAcceptCarried(hands)) return false;
            filled = false;
            buriedTick = -1;
            return true;
        }

        /// <summary>Whether this grave, empty, would take <paramref name="thing"/> if it were set aside for nobody: what
        /// the settlement counts as a grave its own dead can have.</summary>
        public bool AcceptsAnyoneLike(Thing thing) =>
            base.Accepts(thing) && !HasCorpse && storageSettings.AllowedToAccept(thing);
    }
}
