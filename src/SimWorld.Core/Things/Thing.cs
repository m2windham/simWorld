using System;
using System.Globalization;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Stats;

namespace SimWorld.Things
{
    /// <summary>
    /// Anything that can occupy a map cell (RimWorld: <c>Verse.Thing</c>). Pawns, buildings, items and
    /// plants are all one of these; <see cref="SimWorld.Pawns.Pawn"/> is the pawn-shaped subclass.
    /// Unspawned by default — <see cref="GenSpawn.Spawn"/>/<see cref="SpawnSetup"/> puts it on a
    /// <see cref="Map.Map"/>, <see cref="DeSpawn"/> takes it back off.
    /// </summary>
    public class Thing : IExposable, ILoadReferenceable, ITickable
    {
        private static int nextThingId;

        public ThingDef def = null!;
        public int thingIDNumber = -1;

        /// <summary>How many identical items this represents in one stack (buildings and pawns stay at 1).</summary>
        public int stackCount = 1;

        public int HitPoints;

        private Factions.Faction? factionInt;

        /// <summary>Who this thing belongs to (RimWorld: <c>Thing.Faction</c>). Null for what nobody owns: a
        /// map-generated ruin, rock, a loose stack. A building the settlement raises takes its builder's faction
        /// when its frame completes (<see cref="Building.Frame.CompleteConstruction"/>). A pawn answers with its
        /// own <see cref="Pawns.Pawn.faction"/>, which predates this and stays where it is.</summary>
        public virtual Factions.Faction? Faction => factionInt;

        /// <summary>RimWorld: <c>Thing.SetFaction</c>, without its reaction hooks: nothing here listens yet.</summary>
        public virtual void SetFaction(Factions.Faction? newFaction) => factionInt = newFaction;

        private IntVec3 position = IntVec3.Invalid;
        private Rot4 rotation = Rot4.North;
        private Map.Map? map;
        private bool destroyed;
        private ThingDef? stuffInt;

        public Thing()
        {
        }

        public static int AllocateThingId() => nextThingId++;

        /// <summary>Tests and loaders that mint ids elsewhere reset the counter with this.</summary>
        public static void ResetThingIdCounter(int next = 0) => nextThingId = next;

        /// <summary>The id the next thing made will get. Saved with the game (<c>Sim.Game</c>'s run state) so a
        /// loaded game hands out the same ids the saved one would have.</summary>
        public static int NextThingId => nextThingId;

        public string ThingID => def.defName + thingIDNumber.ToString(CultureInfo.InvariantCulture);

        public virtual string Label => def.label ?? def.defName;

        // ---- map presence ----

        /// <summary>
        /// Set by <see cref="GenSpawn.Spawn"/> before <see cref="SpawnSetup"/> registers the Thing — at that
        /// point <see cref="Spawned"/> is still false, so this is a plain field write. Once spawned (a
        /// pawn walking, from the AI module's <c>Pawn_PathFollower</c>), the setter keeps the map's grids
        /// and path costs in step with the move instead of leaving them pointing at the old cell.
        /// </summary>
        public IntVec3 Position
        {
            get => position;
            internal set
            {
                if (value == position) return;
                if (!Spawned)
                {
                    position = value;
                    return;
                }

                Map.Map m = map!;

                // Fast path: every pawn and every item is a single cell, and a pawn walking is the only
                // thing that calls this setter on an already-spawned Thing anywhere near every tick — see
                // ThingGrid.MoveSingleCell's own comment for why that rules out CellRect.Cells' iterator here.
                IntVec2 footprint = Size;
                if (footprint.x == 1 && footprint.z == 1)
                {
                    IntVec3 oldCell = position;
                    m.thingGrid.MoveSingleCell(this, oldCell, value);
                    if (def.IsEdifice) m.edificeGrid.DeRegister(this);
                    position = value;
                    if (def.IsEdifice) m.edificeGrid.Register(this);

                    // A pawn's own presence never contributes to path cost (PathGrid.CalculatedCostAt skips
                    // ThingCategory.Pawn outright), so recalculating either cell here would only churn
                    // PathGrid.Version for nothing — and every pawn doing that on every step would defeat
                    // AI.Reachability's whole cache, which recomputes in full whenever that version changes.
                    if (def.category != ThingCategory.Pawn)
                    {
                        m.pathGrid.RecalculatePerceivedPathCostAt(oldCell);
                        m.pathGrid.RecalculatePerceivedPathCostAt(value);
                    }
                    return;
                }

                CellRect oldRect = OccupiedRect();
                m.thingGrid.Deregister(this);
                if (def.IsEdifice) m.edificeGrid.DeRegister(this);

                position = value;

                m.thingGrid.Register(this);
                if (def.IsEdifice) m.edificeGrid.Register(this);
                foreach (IntVec3 c in oldRect.Cells) m.pathGrid.RecalculatePerceivedPathCostAt(c);
                foreach (IntVec3 c in OccupiedRect().Cells) m.pathGrid.RecalculatePerceivedPathCostAt(c);
            }
        }

        public Rot4 Rotation
        {
            get => rotation;
            internal set => rotation = value;
        }

        public Map.Map? Map => map;

        /// <summary>The container this Thing is inside while it is off the map in one, else null (RimWorld:
        /// <c>Thing.holdingOwner</c>). Written only by <see cref="ThingOwner"/>, and never saved from here:
        /// the owner deep-saves what it holds and sets this on load.</summary>
        public ThingOwner? holdingOwner;

        /// <summary>Whatever holds this Thing in a container (RimWorld: <c>Thing.ParentHolder</c>); null when
        /// it is on a map, in a pawn's hands, or nowhere.</summary>
        public IThingHolder? ParentHolder => holdingOwner?.Owner;

        public bool Spawned => map != null;

        public bool Destroyed => destroyed;

        /// <summary>
        /// Material this Thing is made from when <c>def.MadeFromStuff</c> — steel, wood, cloth — or null for a
        /// Thing with no material of its own (RimWorld: <c>Verse.Thing.Stuff</c>). Feeds
        /// <see cref="Stats.StatRequest.For(Thing)"/>'s <c>StuffDef</c>, which is what lets
        /// <see cref="Stats.StatWorker"/>'s stuff factor/offset pass (see its own remarks) actually fire for a
        /// live Thing instead of only for the abstract <c>(def, stuff)</c> preview request.
        /// </summary>
        public ThingDef? Stuff => stuffInt;

        /// <summary>Sets <see cref="Stuff"/> directly (RimWorld: <c>Verse.ThingWithComps.SetStuffDirect</c>,
        /// promoted here to the base Thing since this port keeps no separate stuff-bearing subclass). Callers
        /// — <see cref="ThingMaker.MakeThing"/> chief among them — are responsible for only ever passing a def
        /// this Thing's own <c>def.MadeFromStuff</c> actually allows; nothing here re-validates that.</summary>
        public void SetStuffDirect(ThingDef? stuff) => stuffInt = stuff;

        /// <summary>
        /// The footprint this Thing actually occupies, which is <see cref="ThingDef.size"/> for almost
        /// everything and deliberately virtual for the ones where it is not.
        ///
        /// <para/><b>A Blueprint and a Frame stand in for something else, and must occupy what that thing
        /// will.</b> Their own defs are hand-authored with no size (see
        /// <c>Data/Core/Defs/.../Buildings_BlueprintsAndFrames.xml</c>), so reading <c>def.size</c> for them
        /// would reserve one cell for a building that is about to need four — and the second blueprint laid
        /// across the same footprint would be accepted. Deriving it from what they build is also what keeps
        /// the two from drifting: RimWorld generates those defs from the parent and so cannot disagree with
        /// it; this port authors them by hand and could.
        /// </summary>
        public virtual IntVec2 Size => def.size;

        /// <summary><see cref="Size"/> with width and depth swapped for an East/West facing (RimWorld:
        /// <c>Verse.Thing.RotatedSize</c>). Unlike <see cref="OccupiedRect"/>/<see cref="GenAdj.OccupiedRect"/>,
        /// this does not also shift an even span onto the side the Thing faces
        /// (<see cref="GenAdj.AdjustForRotation"/>) — RimWorld's own <c>RotatedSize</c> does not either, and
        /// <see cref="Building.AutoHomeAreaMaker"/> is the one caller this port has that needs that exact,
        /// unshifted value (see its own remarks).</summary>
        public IntVec2 RotatedSize => rotation.IsHorizontal ? new IntVec2(Size.z, Size.x) : Size;

        /// <summary>Cells this Thing's footprint covers at its current position and rotation.</summary>
        public CellRect OccupiedRect() => GenAdj.OccupiedRect(position, rotation, Size);

        /// <summary>
        /// Most hit points this Thing can have (RimWorld: <c>Verse.Thing.MaxHitPoints</c>,
        /// <c>RoundToInt(GetStatValue(MaxHitPoints))</c>). A Thing made from stuff reads the full stat pipeline,
        /// so its stuff's MaxHitPoints factor applies (a wooden wall has 0.65 of the def's, a granite one 1.7);
        /// one with no stuff has no factor to apply and keeps the plain <see cref="ThingDef.BaseMaxHitPoints"/>
        /// lookup, which is the same number without the per-call pipeline.
        /// </summary>
        public virtual int MaxHitPoints => stuffInt == null
            ? def.BaseMaxHitPoints
            : (int)Math.Round(this.GetStatValue(Stats.StatDefOf.MaxHitPoints), MidpointRounding.ToEven);

        /// <summary>
        /// Puts this Thing on <paramref name="map"/> at its current <see cref="Position"/>/<see cref="Rotation"/>
        /// and wires it into the map's grids (RimWorld: <c>Verse.Thing.SpawnSetup</c>). Callers normally reach
        /// this through <see cref="GenSpawn.Spawn"/>, which also sets position and rotation first.
        /// </summary>
        public virtual void SpawnSetup(Map.Map map, bool respawningAfterLoad)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            this.map = map;
            map.listerThings.Add(this);
            map.thingGrid.Register(this);
            if (def.IsEdifice) map.edificeGrid.Register(this);
            if (this is SimWorld.Pawns.Pawn pawn) map.mapPawns.RegisterPawn(pawn);
            foreach (IntVec3 c in OccupiedRect().Cells)
            {
                map.pathGrid.RecalculatePerceivedPathCostAt(c);
            }
            if (TickerType != TickerType.Never)
            {
                Find.TickManager.RegisterAllTickabilityFor(this);
            }
        }

        /// <summary>Takes this Thing off its map without destroying it (RimWorld: <c>Verse.Thing.DeSpawn</c>).</summary>
        public virtual void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (!Spawned) return;
            Map.Map m = map!;
            CellRect occupied = OccupiedRect();
            if (TickerType != TickerType.Never)
            {
                Find.TickManager.DeRegisterAllTickabilityFor(this);
            }
            if (this is SimWorld.Pawns.Pawn pawn) m.mapPawns.DeRegisterPawn(pawn);

            // Off the thing grid before the edifice grid hears about it, which is RimWorld's order
            // (Thing.DeSpawn deregisters; Building.DeSpawn asks about the roof afterwards) and is not
            // cosmetic. EdificeGrid.DeRegister is where a lost roof holder brings its roof down, and the
            // falling roof hits everything the thing grid lists under it. Deregistered second, the holder was
            // still listed in its own cell: its own roof landed on it, and a holder already at zero hit
            // points — one a fire had just finished — was destroyed again from inside its own despawn, which
            // despawned it again, which dropped the roof again, until the stack ran out and took the process
            // with it.
            m.thingGrid.Deregister(this);
            if (def.IsEdifice) m.edificeGrid.DeRegister(this, mode);
            m.listerThings.Remove(this);
            if (def.category == ThingCategory.Building) m.designationManager.Notify_BuildingDespawned(this, occupied);
            else m.designationManager.Notify_ThingDespawned(this);
            map = null;
            position = IntVec3.Invalid;
            foreach (IntVec3 c in occupied.Cells)
            {
                m.pathGrid.RecalculatePerceivedPathCostAt(c);
            }
        }

        /// <summary>Removes this Thing from the sim entirely: de-spawns first if it was on a map.</summary>
        public virtual void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (destroyed) return;
            if (Spawned) DeSpawn(mode);
            holdingOwner?.Remove(this); // a destroyed Thing is not still inside anything
            destroyed = true;
        }

        /// <summary>
        /// Applies damage by simple hit points (RimWorld: full injury/hediff damage for pawns; this is the
        /// generic non-pawn path). Things with <c>useHitPoints=false</c> are immune; a lethal hit destroys
        /// with <see cref="DestroyMode.KillFinalize"/> when <c>def.destroyable</c>.
        /// </summary>
        public virtual DamageResult TakeDamage(DamageInfo dinfo)
        {
            if (dinfo == null) throw new ArgumentNullException(nameof(dinfo));
            var result = new DamageResult();
            if (destroyed || !def.useHitPoints || dinfo.Amount <= 0f) return result;

            int amount = (int)Math.Round(dinfo.Amount, MidpointRounding.AwayFromZero);
            if (amount <= 0) amount = 1;
            HitPoints -= amount;
            result.totalDamageDealt = amount;
            result.wounded = true;

            if (HitPoints <= 0)
            {
                HitPoints = 0;
                if (def.destroyable) Destroy(DestroyMode.KillFinalize);
            }
            return result;
        }

        /// <summary>Finishes constructing a freshly made Thing (RimWorld: <c>Verse.Thing.PostMake</c>); id and def are already set.</summary>
        public virtual void PostMake()
        {
            HitPoints = MaxHitPoints;
        }

        // ---- ITickable ----

        public int TickId => thingIDNumber;

        /// <summary>
        /// Which tick list this Thing wants (RimWorld: <c>Verse.Thing.def.tickerType</c>, read straight off the
        /// def). Virtual so <see cref="SimWorld.Pawns.Pawn"/> can answer per-instance instead of per-def: a
        /// citizen's simulation tier (<see cref="SimWorld.Pawns.PawnTier"/>) decides which list it sits on, and
        /// two pawns of the same <see cref="ThingDef"/> can therefore answer differently.
        /// </summary>
        public virtual TickerType TickerType => def.tickerType;

        public virtual void Tick()
        {
        }

        public virtual void TickRare()
        {
        }

        public virtual void TickLong()
        {
        }

        // ---- Scribe ----

        public string GetUniqueLoadID() => "Thing_" + ThingID;

        /// <summary>
        /// Saves def/id/position/rotation/stack/hit points. Map presence is not saved here: the map that
        /// owns this Thing re-links it via <see cref="SpawnSetup"/> during its own load.
        /// </summary>
        public virtual void ExposeData()
        {
            ThingDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref thingIDNumber, "id", -1);
            ThingDef? stuff = stuffInt;
            Scribe_Defs.Look(ref stuff, "stuff");
            stuffInt = stuff;

            int posX = position.x, posY = position.y, posZ = position.z;
            Scribe_Values.Look(ref posX, "posX", IntVec3.Invalid.x);
            Scribe_Values.Look(ref posY, "posY", IntVec3.Invalid.y);
            Scribe_Values.Look(ref posZ, "posZ", IntVec3.Invalid.z);
            position = new IntVec3(posX, posY, posZ);

            int rotInt = rotation.AsInt;
            Scribe_Values.Look(ref rotInt, "rot", Rot4.North.AsInt);
            rotation = new Rot4(rotInt);

            Scribe_Values.Look(ref stackCount, "stackCount", 1);
            Scribe_Values.Look(ref HitPoints, "hitPoints", MaxHitPoints);
            // A pawn scribes its own faction under the same name (Pawn.ExposeData).
            if (!(this is Pawns.Pawn)) Scribe_References.Look(ref factionInt, "faction");

            if (Scribe.mode == LoadSaveMode.LoadingVars && thingIDNumber >= nextThingId)
            {
                nextThingId = thingIDNumber + 1;
            }
        }

        public override string ToString() => Label + " (" + ThingID + ")";
    }
}
