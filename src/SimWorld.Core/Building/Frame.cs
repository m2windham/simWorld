using System;
using System.Collections.Generic;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Things;
using SimWorld.Work;

namespace SimWorld.Building
{
    /// <summary>
    /// Materials delivered, work being applied — the stage between <see cref="Blueprint"/> and a finished
    /// <see cref="Building"/> (RimWorld: <c>Verse.Frame</c>). Occupies the edifice/path grid exactly as its
    /// finished building would (a half-built wall blocks movement too) even though its own <c>def.category</c>
    /// is <see cref="ThingCategory.Frame"/>, not <c>Building</c> — see <see cref="SpawnSetup"/>.
    /// </summary>
    public class Frame : Thing
    {
        /// <summary>RimWorld's real fraction of delivered materials refunded on a failed construction is not
        /// sourced here; this port picks a flat half, documented rather than hidden, and pinned by a test
        /// (CLAUDE.md: "pin the behaviour with a test rather than the literal value").</summary>
        public const float FailRefundFraction = 0.5f;

        /// <summary>Modest, unsourced xp — pinned by a test that just checks it is positive and skill-scaled
        /// like every other <see cref="SkillRecord.Learn"/> call in this codebase, not by its literal value.</summary>
        public const float CompletionXp = 200f;

        public ThingDef EntityToBuild => def.entityToBuild!;

        /// <summary>
        /// A Frame occupies what it is building, not what its own def says. The hand-authored
        /// <c>Frame_X</c> defs carry no size at all, so without this a Frame for a 2x2 building would
        /// reserve one cell and a second one could be laid across the other three.
        /// </summary>
        public override Map.IntVec2 Size => EntityToBuild.size;

        public float workDone;

        /// <summary>The player named this frame's stuff (<see cref="Blueprint.stuffChosenByPlayer"/>); handed on to the
        /// finished building.</summary>
        public bool stuffChosenByPlayer;

        private readonly Dictionary<ThingDef, int> resourceContainer = new Dictionary<ThingDef, int>();

        /// <summary>Total work-units this Frame's construction needs (RimWorld: <c>Frame.WorkToBuild</c>).</summary>
        public float WorkToBuild => EntityToBuild.GetStatValueAbstract(StatDefOf.WorkToBuild);

        /// <summary>Fraction of <see cref="WorkToBuild"/> delivered so far (RimWorld: <c>Frame.PercentComplete</c>,
        /// same shape — not clamped here, since RimWorld's is not either; <c>WorkToBuild</c>'s
        /// <c>minValue</c> of 1 keeps this from dividing by zero). <c>Map/View</c>'s <c>ThingView.BuildProgress</c>
        /// is the clamped, seam-facing read of this.</summary>
        public float PercentComplete => workDone / WorkToBuild;

        public int MaterialDelivered(ThingDef material) => resourceContainer.TryGetValue(material, out int n) ? n : 0;

        /// <summary>Everything this Frame needs delivered in all: its building's cost in this Frame's
        /// <see cref="Things.Thing.Stuff"/> (RimWorld: <c>Frame.TotalMaterialCost</c> →
        /// <c>def.entityToBuild.CostListAdjusted(Stuff)</c>), so a wall carries its costStuffCount of whatever
        /// it is being built from.</summary>
        public List<ThingDefCountClass> TotalMaterialCost() => EntityToBuild.CostListAdjusted(Stuff);

        /// <summary>How many more of <paramref name="material"/> this Frame still needs, 0 if none or already met.</summary>
        public int MaterialStillNeeded(ThingDef material)
        {
            int required = EntityToBuild.CostListCountFor(material, Stuff);
            int have = MaterialDelivered(material);
            return Math.Max(0, required - have);
        }

        /// <summary>True once every <see cref="TotalMaterialCost"/> entry is fully delivered.</summary>
        public bool MaterialsFullySatisfied()
        {
            List<ThingDefCountClass> cost = TotalMaterialCost();
            for (int i = 0; i < cost.Count; i++)
            {
                ThingDefCountClass entry = cost[i];
                if (MaterialDelivered(entry.thingDef) < entry.count) return false;
            }
            return true;
        }

        /// <summary>Records a delivered stack (RimWorld: <c>Frame.resourceContainer</c>/<c>Notify_ThingAdded</c>,
        /// trimmed to a plain per-Def tally — no per-item hit-point/quality averaging exists to track yet).</summary>
        public void AddMaterial(ThingDef material, int count)
        {
            if (count <= 0) return;
            resourceContainer[material] = MaterialDelivered(material) + count;
        }

        public override void SpawnSetup(Map.Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            // Frame.def.category is ThingCategory.Frame, not Building, so Thing.SpawnSetup's own
            // def.IsEdifice check (which only ever looks at ThingCategory.Building) never fires for it;
            // register manually against what the *finished* building would occupy instead.
            // A replacement (GenConstruct.ThingToReplace) goes up while the building it replaces still stands:
            // that building keeps the cell's edifice slot, its walls and its roof support until this frame is
            // finished. On a load the two may spawn in either order; the building spawning second takes the slot
            // back (EdificeGrid.Register overwrites), and this frame's DeRegister only clears a slot it holds.
            if (EntityToBuild.IsEdifice && !(map.edificeGrid[Position] is Building)) map.edificeGrid.Register(this);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            Map.Map? map = Map;
            if (map != null && EntityToBuild.IsEdifice) map.edificeGrid.DeRegister(this, mode);
            base.DeSpawn(mode);
        }

        /// <summary>Finishes construction: destroys this Frame and spawns the real Building in its place
        /// (RimWorld: <c>Frame.CompleteConstruction</c>).</summary>
        public Things.Thing CompleteConstruction(Pawn worker)
        {
            Map.Map map = Map ?? throw new InvalidOperationException("Frame is not spawned.");
            IntVec3 pos = Position;
            Rot4 rot = Rotation;
            ThingDef built = EntityToBuild;
            Building? replaced = GenConstruct.ThingToReplace(this);
            // A bench rebuilt in place keeps its bills (renewal lane 2): RimWorld's player would have to set them
            // again, and nobody here would, so the bench would stand idle. Taken before the old one comes down.
            List<Crafting.Bill>? bills = replaced?.GetComp<CompBillGiver>() is CompBillGiver oldBills
                ? new List<Crafting.Bill>(oldBills.BillStack.Bills)
                : null;
            // WillReplace, not Vanish: the real Building spawns at this exact cell a few lines below, in the
            // same moment — roof-collapse support checking (system 16: Building) must not read the fraction
            // of a call between "Frame gone" and "Building spawned" as this cell's support genuinely lost.
            Destroy(DestroyMode.WillReplace);
            // Replace in place (RimWorld 1.3's replace, recalled): the old building is taken down only now, in the
            // same moment the new one goes up, and gives back what deconstructing it would. WillReplace for the
            // same reason as the frame's: the cell never stops holding the roof.
            if (replaced != null) AI.JobDriver_Deconstruct.Deconstruct(replaced, DestroyMode.WillReplace, DropCellBeside(map, pos));

            Things.Thing building = ThingMaker.MakeThing(built, Stuff);
            // RimWorld hands the frame's faction on (thing.SetFactionDirect(Faction)), and the frame has its
            // blueprint's, which has its placer's. Nothing here gives a blueprint a faction, so the builder's
            // stands in: only a citizen ever completes a frame.
            building.SetFaction(worker.Faction);
            if (building is Building finished) finished.stuffChosenByPlayer = stuffChosenByPlayer;
            GenSpawn.Spawn(building, pos, map, rot);
            if (bills != null && building is ThingWithComps withComps && withComps.GetComp<CompBillGiver>() is CompBillGiver newBills)
            {
                for (int i = 0; i < bills.Count; i++) newBills.BillStack.AddBill(bills[i]);
            }
            worker.skills?.GetSkill(SkillDefOf.Construction)?.Learn(CompletionXp);
            // This port's stand-in for RimWorld's Building.SpawnSetup -> AutoHomeAreaMaker.Notify_BuildingSpawned,
            // gated there on Faction.OfPlayer: only a citizen with a construction job ever reaches this call, so
            // completing here is this port's own "a building of the settlement's own faction spawned" — see
            // AutoHomeAreaMaker's own doc for the full reasoning, including why a ruin's or a raider's building
            // (neither of which ever reaches this method) is never marked.
            AutoHomeAreaMaker.Notify_BuildingSpawned(building);
            // Counted for the run's recap (Sim.RunStory) when the builder is one of the player's people, and the
            // building is one a townsperson would name: not a length of wall or fence, nor a rebuild (NamedBuildings).
            if (worker.Faction != null && worker.Faction.def.isPlayer && NamedBuildings.Counts(built, replaced != null))
                Find.CurrentGame?.RunStory.NoteBuilt();
            return building;
        }

        /// <summary>The first cell beside <paramref name="pos"/>, cardinal first, that a stack can lie on: where a
        /// replaced building's leavings go, since the new building takes its cell.</summary>
        private static IntVec3 DropCellBeside(Map.Map map, IntVec3 pos)
        {
            foreach (IntVec3 c in GenAdj.CellsAdjacentCardinal(pos))
            {
                if (GenGrid.InBounds(c, map) && GenGrid.Standable(c, map) && map.edificeGrid[c] == null) return c;
            }
            foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(pos))
            {
                if (GenGrid.InBounds(c, map) && GenGrid.Standable(c, map) && map.edificeGrid[c] == null) return c;
            }
            return pos;
        }

        /// <summary>
        /// Fails construction: destroys this Frame, refunds <see cref="FailRefundFraction"/> of whatever
        /// materials were delivered as loose stacks, and — matching RimWorld's real behaviour — respawns a
        /// fresh <see cref="Blueprint"/> in its place rather than erasing the player's intent
        /// (RimWorld: <c>Frame.FailConstruction</c>).
        /// </summary>
        public void FailConstruction(Pawn worker)
        {
            Map.Map map = Map ?? throw new InvalidOperationException("Frame is not spawned.");
            IntVec3 pos = Position;
            Rot4 rot = Rotation;
            ThingDef built = EntityToBuild;
            ThingDef? stuff = Stuff;

            var refunds = new List<(ThingDef material, int count)>();
            foreach (KeyValuePair<ThingDef, int> kv in resourceContainer)
            {
                int refund = (int)(kv.Value * FailRefundFraction);
                if (refund > 0) refunds.Add((kv.Key, refund));
            }

            Destroy(DestroyMode.FailConstruction);

            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(built);
            if (blueprintDef != null)
            {
                var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
                blueprint.stuffToUse = stuff;
                blueprint.stuffChosenByPlayer = stuffChosenByPlayer;
                GenSpawn.Spawn(blueprint, pos, map, rot);
            }

            foreach ((ThingDef material, int count) in refunds)
            {
                Things.Thing stack = ThingMaker.MakeThing(material);
                stack.stackCount = count;
                GenSpawn.Spawn(stack, pos, map);
            }
        }

        /// <summary>
        /// Cancels this frame: destroys it and drops everything delivered to it as loose stacks on its cell
        /// (RimWorld: cancelling a frame, <c>Destroy(DestroyMode.Cancel)</c>, gives back its whole
        /// <c>resourceContainer</c> — recalled, not re-read). Unlike <see cref="FailConstruction"/> nothing is
        /// lost and no blueprint is left behind; the caller decides what, if anything, is planned there next.
        /// </summary>
        public void Cancel()
        {
            Map.Map map = Map ?? throw new InvalidOperationException("Frame is not spawned.");
            IntVec3 pos = Position;
            var refunds = new List<KeyValuePair<ThingDef, int>>(resourceContainer);

            Destroy(DestroyMode.Cancel);

            foreach (KeyValuePair<ThingDef, int> kv in refunds)
            {
                if (kv.Value <= 0) continue;
                Things.Thing stack = ThingMaker.MakeThing(kv.Key);
                stack.stackCount = kv.Value;
                GenSpawn.Spawn(stack, pos, map);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref workDone, "workDone");
            Scribe_Values.Look(ref stuffChosenByPlayer, "stuffChosenByPlayer", false);

            Dictionary<ThingDef, int>? dict = Scribe.mode == LoadSaveMode.Saving ? resourceContainer : null;
            Scribe_Collections.Look(ref dict, "resourceContainer", LookMode.Def, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                resourceContainer.Clear();
                if (dict != null)
                {
                    foreach (KeyValuePair<ThingDef, int> kv in dict) resourceContainer[kv.Key] = kv.Value;
                }
            }
        }
    }
}
