using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Translation: citizen-initiated construction under edicts (<c>docs/status.json</c>'s
    /// <c>building.initiative</c>, <c>docs/spec/simworld-spec.md</c> §10). RimWorld has nothing to port here
    /// — its player places every blueprint by hand. §10's own re-focus is that the player is a god directing
    /// a civilization, not a colony overseer placing every wall, so a settlement has to decide for itself what
    /// it needs and place the blueprint — the existing blueprint → frame → building pipeline
    /// (<see cref="GenConstruct"/>, <see cref="Blueprint"/>, <see cref="Frame"/>,
    /// <c>WorkGiver_ConstructDeliverResourcesTo{Blueprints,Frames}</c>, <c>WorkGiver_ConstructFinishFrame</c>)
    /// already hauls materials to a blueprint and finishes it; nothing before this class decided to place one.
    /// <para/>
    /// <b>What "needs something" means here.</b> Deliberately small, concrete and read straight off real
    /// settlement state rather than a speculative economy (the brief's own words): a bed per citizen who could
    /// physically use one (<see cref="World.Settlement.Citizens"/> — see the remark on that choice below), a
    /// handful of walls once there is anyone to shelter, and storage sized to what the settlement's own
    /// <see cref="World.Settlement.Stores"/> ledger actually holds. See <see cref="ComputeNeeds"/>.
    /// <para/>
    /// <b>Where it builds.</b> Into its own <see cref="SettlementCompound"/> first: a block of beds, a ring
    /// of wall round it with a door in the east side, and storage against the outside. That is what turns the
    /// counts below into a place. Anything the compound has no site for, and everything a settlement too small
    /// to have one builds, goes where it always went: inside the home area once one exists — painted by the player
    /// (<see cref="Map.View.MapCommands.SetHomeArea"/>) or grown by <see cref="AutoHomeAreaMaker"/> around the
    /// settlement's own finished buildings — and never outside it, even when the area is full. Before either
    /// has ever put a cell in it, it builds around the road hub. See <see cref="TryFindPlacementCell"/>, and
    /// <see cref="HomeAreaFullExplanation"/> for what a full home area does and how that is reported.
    /// <para/>
    /// <b>Only <see cref="World.Settlement.Citizens"/> count toward a need, never
    /// <see cref="World.Settlement.StatisticalPopulation"/>.</b> A Statistical citizen has no individual
    /// <c>Pawn</c> object by the tiering system's own design (spec §11.3) — there is no one there to
    /// physically occupy a bed or shelter behind a wall, so counting them would build monuments to people this
    /// system cannot honestly say exist on this particular map. <see cref="God.GodRollup"/> draws exactly this
    /// same line for the god view's own aggregates (cohort-sampling a Statistical slice rather than pretending
    /// each member is individually real); this class draws it the other way, by simply not counting them,
    /// because "how many beds" has no sampled/aggregate answer the way "mean mood" does — a bed either exists
    /// on the map or it does not.
    /// <para/>
    /// <b>The edict seam.</b> An active <see cref="EdictDef.prioritizedConstruction"/> reorders which unmet
    /// need gets filled first — the same declarative, read-live shape <see cref="EdictDef.prioritizedWork"/>
    /// already uses for routine work (see <c>AI.JobGiver_Edicts</c>): no activation-time side effect, read
    /// fresh off <see cref="Find.God"/>'s active edicts every gated tick, so deactivating the edict leaves no
    /// trace — the very next tick simply stops finding it, and every need this class was already going to fill
    /// eventually is exactly what it still fills, just back in its unbiased order.
    /// <para/>
    /// <b>Self-gated, not a per-tick scan.</b> <see cref="TickSettlement(World.Settlement, Map.Map)"/> gates
    /// itself on <see cref="ConstructionInitiativeTuning.IntervalTicks"/>, the same "rare bucket" shape
    /// <c>GodManager.GodTick</c>/<c>Storyteller.StorytellerTick</c>/<c>Settlement.GrowthTick</c> already use —
    /// stateless (a tick-modulo check, matching <c>Settlement.GrowthTick</c>'s own idiom) rather than a stored
    /// "last ran" field, since this lane cannot add one to <see cref="World.Settlement"/> itself.
    /// <para/>
    /// <b>A settlement nobody has entered has no interior map.</b> <see cref="World.Settlement.InteriorMap"/>
    /// is null until <see cref="World.Settlement.EnterMap"/> has actually run once (that method's own doc:
    /// generation is never triggered speculatively). <see cref="TickSettlement(World.Settlement)"/> reads that
    /// literally: no map means nowhere to place anything, so it is a deliberate no-op there, not a pretend
    /// build against a map that does not exist.
    /// <para/>
    /// <b>Not wired to a tick loop by this lane.</b> <see cref="Tick"/> is the civilization-wide entry point a
    /// host loop calls once per tick (cheaply short-circuited by the gate above every time but the rare one it
    /// fires) — mirroring <c>_ =&gt; God.GodTick()</c> in <c>Sim/Game.cs</c>'s own <c>WireTickHooks</c>. This
    /// lane does not own <c>Sim/Game.cs</c>; wiring <c>tm.PostTickers.Add(_ =&gt; SettlementConstructionInitiative.Tick());</c>
    /// there is left to whoever does (see this module's report).
    /// </summary>
    public static class SettlementConstructionInitiative
    {
        private readonly struct Need
        {
            public readonly ThingDef EntityDef;
            public readonly int Target;

            public Need(ThingDef entityDef, int target)
            {
                EntityDef = entityDef;
                Target = target;
            }
        }

        /// <summary>Civilization-wide entry point: every settlement in <see cref="Find.World"/>, or a silent
        /// no-op when no world is running at all (a fresh <see cref="Sim.Game"/> mid-construction, a test with
        /// no world) — the same "nothing to do without a live world" boundary <c>Game.TickMaps</c> draws for
        /// its own <see cref="World.WorldObject"/> sweep.</summary>
        public static void Tick()
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            foreach (Settlement settlement in world.Settlements) TickSettlement(settlement);
        }

        /// <summary>One settlement, reading its own <see cref="World.Settlement.InteriorMap"/> — null (never
        /// entered) is a real, expected state, not an error; see this class's own doc for why that is a no-op
        /// rather than a triggered generation.</summary>
        public static void TickSettlement(Settlement settlement)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            TickSettlement(settlement, map);
        }

        /// <summary>
        /// The actual logic, against an explicit map — production code always reaches this through
        /// <see cref="TickSettlement(World.Settlement)"/>/<see cref="Tick"/>; this overload exists so a test
        /// (or a future caller entering a settlement scope) can drive it without paying for a fully generated
        /// world just to attach a map to a <see cref="Settlement"/>. Self-gates here, the one place every
        /// entry point above funnels through, so the interval check has a single home.
        /// </summary>
        public static void TickSettlement(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (Find.TickManager.TicksGame % ConstructionInitiativeTuning.IntervalTicks != 0) return;

            ReplanStalledSites(map);
            EnsureCompound(settlement, map);
            DwellingUtility.AssignHomes(settlement, map);

            // Houses are planned whole, on their own plots, and kept standing (shelter lane): see DwellingPlanner.
            // Once every citizen has a bed, built or planned, a household without a house is what comes next.
            int citizenCount = settlement.Citizens.Count;
            bool dormitoryCovered = citizenCount > 0
                && CountBuiltOrPlanned(map, ConstructionThingDefOf.Bed) + DwellingUtility.HousedCitizens(settlement, map) >= citizenCount;
            DwellingPlanner.Plan(settlement, map, dormitoryCovered);
            RenewalInitiative.TickSettlement(settlement, map);
            SettlementPower.Tick(settlement, map);
            SimWorld.Research.ScholarInitiative.Tick(settlement, map);
            SettlementClimate.Tick(settlement, map);
            HearthToStove.Tick(settlement, map);
            DormitoryPackUp.Tick(settlement, map);
            HouseFurnishing.Tick(settlement, map);

            List<Need> needs = ComputeNeeds(settlement, map);
            if (needs.Count == 0) return;

            HashSet<ThingDef>? biased = CollectEdictBias();
            if (biased != null)
            {
                // Stable sort: biased needs move to the front, the unbiased rest keep their original
                // (survival-first) relative order — exactly the "reorder, don't replace" shape
                // JobGiver_Edicts already gives prioritizedWork.
                needs = needs.OrderByDescending(n => IsBiased(biased, n.EntityDef)).ToList();
            }

            int placed = 0;
            for (int i = 0; i < needs.Count && placed < ConstructionInitiativeTuning.MaxBlueprintsPerTick; i++)
            {
                Need need = needs[i];
                int shortfall = Shortfall(map, need);
                for (int u = 0; u < shortfall && placed < ConstructionInitiativeTuning.MaxBlueprintsPerTick; u++)
                {
                    // A store larger than the hut goes on its own ground at the edge of the village (works lane).
                    if (IsStorageNeed(need.EntityDef) && StoreSiting.HasOwnSite(StorageForms.Newest()))
                    {
                        if (StoreSiting.TryPlace(map, StorageForms.Newest(), null) == null) break;
                        placed++;
                        continue;
                    }
                    if (!TryFindPlacementCell(map, need.EntityDef, out IntVec3 cell)) break;
                    // A site of the compound comes with the way it is turned; a drawn cell is never one
                    // (Fits keeps the draw off the compound's ground) and stays North.
                    Rot4 rot = map.settlementCompound?.RotationAt(need.EntityDef, cell) ?? Rot4.North;
                    PlaceBlueprint(map, need.EntityDef, cell, rot);
                    placed++;
                }
            }
        }

        /// <summary>
        /// Plans this settlement's <see cref="SettlementCompound"/> on the first gated pass one can be planned,
        /// and gives it a home area when the map has none (<see cref="SettlementCompound.ClaimHome"/>).
        /// Planning is the only step here that draws from <see cref="Rand"/> or writes to the map, which is
        /// why it is its own step and not part of <see cref="ComputeNeeds"/> or
        /// <see cref="TryFindPlacementCell"/>: <see cref="HomeAreaFullExplanation"/> shares those and has to
        /// stay a pure read. A settlement that cannot have a compound yet
        /// (<see cref="SettlementCompound.TryPlan"/>) is asked again every pass, so a band that grows into
        /// one, or a home area widened until it holds one, gets it then.
        /// <para/>
        /// <b>It has to come before the first field.</b> <see cref="FarmingInitiative"/> runs inside the map's
        /// own tick, ahead of this pass, and every cell it adds to a field marks home area round itself
        /// (<see cref="AutoHomeAreaMaker.Notify_ZoneCellAdded"/>, as in RimWorld). Planned after that, the
        /// compound had to fit inside a few hundred cells of field border, did not, and the band's beds were
        /// drawn at random round the field; by the time the home area had grown enough to hold a compound every
        /// bed already stood outside it (the host's default game, <c>tools/bench --suite layout</c>). So the
        /// farming pass asks for this first.
        /// </summary>
        internal static void EnsureCompound(Settlement settlement, Map.Map map)
        {
            int citizens = settlement.Citizens.Count;
            if (map.settlementCompound == null && citizens > 0)
            {
                map.settlementCompound = SettlementCompound.TryPlan(map, citizens, WallTarget(citizens));
            }
            if (map.settlementCompound != null && map.areaManager.Home.TrueCount == 0) map.settlementCompound.ClaimHome(map);
        }

        /// <summary>
        /// What this settlement currently lacks, each already trimmed to what is not already built or already
        /// planned (see <see cref="CountBuiltOrPlanned"/>) — callers see only genuine shortfalls. Order is the
        /// unbiased default priority: a bed for a person before a wall around them before a shed for their
        /// goods, survival before shelter before property.
        /// </summary>
        private static List<Need> ComputeNeeds(Settlement settlement, Map.Map map)
        {
            var needs = new List<Need>(3);

            int citizens = settlement.Citizens.Count;
            int housed = citizens > 0 ? DwellingUtility.HousedCitizens(settlement, map) : 0;
            if (citizens > 0)
            {
                // A bed for everyone a household dwelling does not sleep: the dormitory shrinks as homes go
                // up. Beds already built stay; they are simply not added to.
                needs.Add(new Need(ConstructionThingDefOf.Bed, citizens - housed));

                // Which material, not how many: the wall need is computed once, here, and
                // StoneWallMaterials only answers what to cut it from — the toughest stone the settlement has
                // a whole wall's worth of blocks for, or wood when it has none. See that class for why a
                // second decider wanting its own stone walls would be the wrong shape, and why
                // CountBuiltOrPlanned below has to count every wall kind against this one target.
                needs.Add(new Need(StoneWallMaterials.PreferredWallDef(map), WallTarget(citizens)));

                // The doorway of the ring. Only a settlement with a compound wants a door: nothing here would
                // know where else to put one. See Shortfall for how it and the walls are counted.
                if (map.settlementCompound != null) needs.Add(new Need(CompoundThingDefOf.Door, 1));
            }

            // Storage for what the ledger holds, counted in stacks against what the stores standing hold: see
            // StorageHutNeed. The need is named by the hut, where the compound keeps its store sites; PlaceBlueprint
            // raises the era's own form there.
            int storageTarget = StorageHutNeed.TargetOn(settlement, map);
            if (storageTarget > 0) needs.Add(new Need(ConstructionThingDefOf.StorageHut, storageTarget));

            return needs;
        }

        /// <summary>How many walls a settlement of <paramref name="citizens"/> wants, which is also the length
        /// of ring <see cref="SettlementCompound.TrySize"/> has to work with.</summary>
        private static int WallTarget(int citizens) => Math.Clamp(
            (int)Math.Ceiling(citizens * ConstructionInitiativeTuning.WallsPerCitizen),
            ConstructionInitiativeTuning.MinWallShelterCount,
            ConstructionInitiativeTuning.MaxWallShelterCount);

        /// <summary>
        /// How many more of <paramref name="need"/> to place: its target less what is built or planned
        /// (<see cref="CountBuiltOrPlanned"/>), except for the two things that only mean anything on the ring.
        /// A settlement with a <see cref="SettlementCompound"/> wants a wall for each gap in its ring and a
        /// door for its doorway, counted there and nowhere else. The plain count would take a ruin's wall
        /// across the map off the target and leave the ring open by that many; and a wall anywhere but the
        /// ring is the scatter the compound exists to end.
        /// </summary>
        private static int Shortfall(Map.Map map, Need need)
        {
            SettlementCompound? compound = map.settlementCompound;
            if (compound != null && OnlyOnTheRing(need.EntityDef))
            {
                return compound.CountFree(map, need.EntityDef, HomeIfAny(map));
            }
            return need.Target - CountBuiltOrPlanned(map, need.EntityDef);
        }

        /// <summary>Whether <paramref name="entityDef"/> names the storage need (<see cref="ComputeNeeds"/> names it by
        /// the hut whatever form the era builds).</summary>
        private static bool IsStorageNeed(ThingDef entityDef) => ReferenceEquals(entityDef, ConstructionThingDefOf.StorageHut);

        private static bool OnlyOnTheRing(ThingDef entityDef) =>
            ReferenceEquals(entityDef, CompoundThingDefOf.Door) || StoneWallMaterials.IsWall(entityDef);

        /// <summary>The home area when it has any cell in it, which is when it binds; null before that.</summary>
        private static Area? HomeIfAny(Map.Map map)
        {
            Area home = map.areaManager.Home;
            return home.TrueCount > 0 ? home : null;
        }

        /// <summary>Every buildable Def named by any active edict's <see cref="EdictDef.prioritizedConstruction"/>,
        /// or null when nothing is active/biased — read live off <see cref="Find.God"/> every call, never
        /// cached, so an edict's bias appears and disappears with its own activation exactly like
        /// <c>JobGiver_Edicts</c>' work-type bias does.</summary>
        private static HashSet<ThingDef>? CollectEdictBias()
        {
            IReadOnlyList<EdictDef> active = Find.God.ActiveEdicts;
            if (active.Count == 0) return null;

            HashSet<ThingDef>? biased = null;
            for (int i = 0; i < active.Count; i++)
            {
                List<ThingDef> prioritized = active[i].prioritizedConstruction;
                for (int j = 0; j < prioritized.Count; j++)
                {
                    biased ??= new HashSet<ThingDef>();
                    biased.Add(prioritized[j]);
                }
            }
            return biased;
        }

        /// <summary>Already-built instances of <paramref name="entityDef"/> plus any Blueprint or Frame
        /// already under way for it — a shortfall counts only what is genuinely still missing, so a settlement
        /// never queues a second blueprint for something it (or its citizens) already started.
        /// <para/>
        /// A wall is a wall whatever it is cut from: <see cref="StoneWallMaterials.EquivalentsOf"/> widens
        /// this to every Def that fills the same need (itself, for everything that is not a wall). Without
        /// that, a settlement whose masons had walled it in granite would still count itself forty wooden
        /// walls short — the need is one need, and only the material moved.</summary>
        private static int CountBuiltOrPlanned(Map.Map map, ThingDef entityDef)
        {
            IReadOnlyList<ThingDef> fills = StoneWallMaterials.EquivalentsOf(entityDef);

            // A house's beds and walls are its household's, planned with the house (DwellingPlanner), and never
            // count toward the dormitory's beds or the settlement's walls (shelter lane).
            int count = 0;
            for (int i = 0; i < fills.Count; i++)
            {
                IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(fills[i]);
                for (int j = 0; j < built.Count; j++)
                {
                    if (!InADwelling(map, built[j])) count++;
                }
            }

            IReadOnlyList<Thing> blueprints = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint);
            for (int i = 0; i < blueprints.Count; i++)
            {
                if (blueprints[i] is Blueprint bp && Fills(fills, bp.EntityToBuild) && !InADwelling(map, bp)) count++;
            }

            IReadOnlyList<Thing> frames = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame);
            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i] is Frame f && Fills(fills, f.EntityToBuild) && !InADwelling(map, f)) count++;
            }

            return count;
        }

        // A care building's ward beds are the sick's (CareBuildings), so they are no more the dormitory's than a house's are.
        private static bool InADwelling(Map.Map map, Thing t) =>
            t.Spawned && (DwellingUtility.DwellingAt(map, t.Position) != null || CareBuildings.IsCareBed(t));

        /// <summary>Whether an active edict prioritises this need. Matched across
        /// <see cref="StoneWallMaterials.EquivalentsOf"/> for the same reason
        /// <see cref="CountBuiltOrPlanned"/> counts across it: <c>GreatWorksMandate</c> names <c>Wall</c> by
        /// defName, and a settlement that had cut enough stone to wall itself in granite would otherwise stop
        /// being biased by the edict the moment it did — the edict is about walls, not about wood.</summary>
        private static bool IsBiased(HashSet<ThingDef> biased, ThingDef entityDef)
        {
            IReadOnlyList<ThingDef> fills = StoneWallMaterials.EquivalentsOf(entityDef);
            for (int i = 0; i < fills.Count; i++)
            {
                if (biased.Contains(fills[i])) return true;
            }
            return false;
        }

        private static bool Fills(IReadOnlyList<ThingDef> fills, ThingDef? entityDef)
        {
            for (int i = 0; i < fills.Count; i++)
            {
                if (ReferenceEquals(fills[i], entityDef)) return true;
            }
            return false;
        }

        /// <summary>
        /// Where the next <paramref name="entityDef"/> goes. A settlement with a
        /// <see cref="SettlementCompound"/> takes the compound's next free site for it, and for a wall or the
        /// door that is the only answer there is. The rest of this describes where everything else goes:
        /// what the compound has no site left for, and all of it for a settlement with no compound.
        /// <para/>
        /// There are two anchors, taken in order. It is never
        /// a uniformly random cell anywhere on the map, which is what this used to be
        /// (<c>docs/design/the-loop.md</c> §5 item 2): that scattered a settlement's beds and lone wall tiles
        /// across tens of thousands of cells, so the settlement never looked like one place.
        /// <list type="number">
        /// <item><b>The home area, once one exists.</b> The same switch
        /// <see cref="Filth.CleaningBounds.IsCleanable(Map.Map, IntVec3)"/> already uses: any true cell at all
        /// makes the home area the authority, painted or not (<c>Area.TrueCount &gt; 0</c>).
        /// <see cref="Map.View.MapCommands.SetHomeArea"/> is how the player paints it, and
        /// <see cref="AutoHomeAreaMaker"/> is how it now also grows on its own around every building the
        /// settlement itself finishes — see that class's own doc. This class already shares the <i>what</i>
        /// with the player (<see cref="CountBuiltOrPlanned"/> counts their blueprint the same as its own).
        /// Reading the home area makes it share the <i>where</i> as well. <b>It binds:</b> when the area has no
        /// room left for a need, that need waits, and nothing goes outside it. See
        /// <see cref="HomeAreaFullExplanation"/> for why, and for how the wait is reported.</item>
        /// <item><b>Otherwise, the road hub.</b> <see cref="RoadHub"/> is the cell every street
        /// <c>MapGen.GenStep_Roads</c> carves runs to. Placement first uses the square
        /// <see cref="ConstructionInitiativeTuning.HubPlacementRadius"/> cells either side of it, then doubles
        /// the square outward whenever it has no room left, until the square covers the map. A settlement
        /// with no home area grows out from its middle and never stalls while the map has room. Nobody said
        /// where to build, so no expressed intent is overridden.</item>
        /// </list>
        /// <b>The switch between the two can happen mid-settlement, and that is intended, not a defect this
        /// class needs to guard against.</b> A brand-new settlement with nothing painted starts on the road
        /// hub; the moment its very first blueprint completes into a real building,
        /// <see cref="AutoHomeAreaMaker"/> marks a border around it, <c>Area.TrueCount</c> goes from zero to
        /// positive, and every placement decision from then on reads this method's first branch instead — near
        /// the hub already, since that is where the road-hub branch itself tends to place things, and growing
        /// outward exactly as fast as the settlement keeps completing buildings near its own edge. Nothing here
        /// special-cases that transition: it falls out of reading <c>Area.TrueCount</c> fresh on every call,
        /// the same live read <see cref="Filth.CleaningBounds"/>/<see cref="AI.WorkGiver_FightFires"/> already
        /// make. <c>ConstructionPlacementTests</c>/<c>WoodSupplyTests</c>/<c>MultiCellBedTests</c> drive this
        /// exact path (a founding band, ticked for real, sleeping in the beds it built itself) and pin that it
        /// still places one bed per citizen with nobody walled off from anybody.
        /// <para/>
        /// Inside whichever domain applies, the cell is one seeded draw from the ambient <see cref="Rand"/>
        /// stream over every cell that fits. The draw is exact rather than sampled, so "no cell" means
        /// "no room", not "unlucky". These cells are chosen at random, not laid out; the layout is
        /// <see cref="SettlementCompound"/>'s, and the draw keeps off the ground it keeps for itself
        /// (<see cref="Fits"/>). Validity is still entirely <see cref="GenConstruct.CanPlaceBlueprintAt"/>'s
        /// call, so this never overlaps or blocks a Blueprint, Frame or edifice already there.
        /// </summary>
        private static bool TryFindPlacementCell(Map.Map map, ThingDef entityDef, out IntVec3 cell)
        {
            Area? home = HomeIfAny(map);

            SettlementCompound? compound = map.settlementCompound;
            if (compound != null)
            {
                if (compound.TryFindCell(map, entityDef, home, out cell)) return true;
                if (OnlyOnTheRing(entityDef)) return false;
            }

            if (home != null) return TryPickCell(map, entityDef, map.AllCells, home, out cell);

            IntVec3 hub = RoadHub(map);
            for (int radius = Math.Max(1, ConstructionInitiativeTuning.HubPlacementRadius); ; radius *= 2)
            {
                CellRect square = CellRect.CenteredOn(hub, radius).ClipInsideMap(map);
                if (TryPickCell(map, entityDef, square.Cells, null, out cell)) return true;
                if (square.Width >= map.Size.x && square.Height >= map.Size.z) return false; // the whole map is full
            }
        }

        /// <summary>
        /// The map's hub: the cell <c>MapGen.GenStep_Roads</c> runs every street to ("a hub", in that class's
        /// own doc). It is also where <see cref="World.Settlement"/> stands a founding band when the map is
        /// first entered, because that class's own anchor falls back to the same cell before anything is
        /// built. On a tile with no roads it is still the middle the founders arrived at. The expression is
        /// restated rather than shared, because <c>GenStep_Roads</c> computes it inline.
        /// </summary>
        internal static IntVec3 RoadHub(Map.Map map) => new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);

        /// <summary>
        /// One seeded draw over every candidate that <see cref="Fits"/>. It counts the fitting cells, draws an
        /// index with <see cref="Rand.Range(int, int)"/>, then walks to that index. That is two passes, one
        /// draw and no allocation, and it is uniform over the cells that actually fit. False only when none
        /// fit.
        /// </summary>
        private static bool TryPickCell(Map.Map map, ThingDef entityDef, IEnumerable<IntVec3> candidates, Area? within, out IntVec3 cell)
        {
            int fitting = CountFitting(map, entityDef, candidates, within);
            if (fitting > 0)
            {
                int pick = Rand.Range(0, fitting);
                foreach (IntVec3 c in candidates)
                {
                    if (!Fits(map, entityDef, c, within)) continue;
                    if (pick-- == 0)
                    {
                        cell = c;
                        return true;
                    }
                }
            }
            cell = default;
            return false;
        }

        private static int CountFitting(Map.Map map, ThingDef entityDef, IEnumerable<IntVec3> candidates, Area? within)
        {
            int n = 0;
            foreach (IntVec3 c in candidates)
            {
                if (Fits(map, entityDef, c, within)) n++;
            }
            return n;
        }

        /// <summary>Whether <paramref name="entityDef"/> could be planned at <paramref name="cell"/>. With an
        /// area to stay inside, its whole footprint must be in that area, not just the cell it is anchored
        /// on. A bed half inside the home area is a bed outside it. Something that cannot be walked through
        /// must also leave the ground around it connected; see <see cref="WouldCutOffGround"/>. And nothing
        /// drawn at random may touch the ground a <see cref="SettlementCompound"/> keeps for itself: its sites
        /// are handed out in order by <see cref="SettlementCompound.TryFindCell"/>, and an overflow bed on the
        /// wall line would leave the ring open for good.</summary>
        private static bool Fits(Map.Map map, ThingDef entityDef, IntVec3 cell, Area? within)
        {
            if (within != null)
            {
                if (!within[cell]) return false;
                if (entityDef.size.x > 1 || entityDef.size.z > 1)
                {
                    foreach (IntVec3 f in GenAdj.OccupiedRect(cell, default, entityDef.size).Cells)
                    {
                        if (!within[f]) return false;
                    }
                }
            }
            SettlementCompound? compound = map.settlementCompound;
            if (compound != null && compound.Reserves(GenAdj.OccupiedRect(cell, default, entityDef.size))) return false;
            if (!GenConstruct.CanPlaceBlueprintAt(entityDef, cell, map, out _)) return false;
            if (!SettlementReach.CanReach(map, SettlementReach.BandCell(map), cell)) return false;
            return entityDef.passability != Traversability.Impassable || !WouldCutOffGround(map, entityDef, cell);
        }

        /// <summary>
        /// Whether an impassable <paramref name="entityDef"/> at <paramref name="cell"/> would split the
        /// walkable ground around it into pieces that could no longer reach each other.
        /// <para/>
        /// <b>Why.</b> This class places at random cells, and for as long as nothing it placed could be built
        /// that cost nothing: a blueprint is walkable. Once the map had wood, storage huts went up by the
        /// hundred (the target follows <see cref="World.Settlement.Stores"/>), and random impassable cells
        /// packed around the hub closed into mazes: on seed 777 of the storyteller bench, by day 12 a citizen
        /// stood among huts with no way out, every one of his job searches failing, and the simulation ran
        /// fifteen times slower from then on. A player placing blueprints by hand would not wall their own
        /// people in; this is the judgement that went with the player, the same kind of translation
        /// <see cref="AI.WorkGiver_Miner"/> makes when it refuses to mine out a roof's support.
        /// <para/>
        /// <b>The rule is local and exact.</b> Walk the ring of cells around the footprint in order: each
        /// step is a cardinal one, so ring cells in one unbroken run can reach each other without the
        /// footprint. If every open cell of the ring lies in a single run, any path that crossed the footprint,
        /// or cut a corner of it, can go round instead, and the placement disconnects nothing anywhere on the
        /// map. Two or more runs mean the footprint would be the only link between them, so it is refused. A
        /// cell counts as open when it is walkable now and no impassable blueprint or frame is already planned
        /// on it, since that will be built too.
        /// </summary>
        internal static bool WouldCutOffGround(Map.Map map, ThingDef entityDef, IntVec3 cell)
        {
            CellRect rect = GenAdj.OccupiedRect(cell, default, entityDef.size);
            int minX = rect.minX - 1, maxX = rect.maxX + 1, minZ = rect.minZ - 1, maxZ = rect.maxZ + 1;

            // The perimeter, clockwise from the top-left corner: every consecutive pair is a cardinal step.
            var ring = new List<IntVec3>(2 * (maxX - minX + maxZ - minZ));
            for (int x = minX; x < maxX; x++) ring.Add(new IntVec3(x, 0, maxZ));
            for (int z = maxZ; z > minZ; z--) ring.Add(new IntVec3(maxX, 0, z));
            for (int x = maxX; x > minX; x--) ring.Add(new IntVec3(x, 0, minZ));
            for (int z = minZ; z < maxZ; z++) ring.Add(new IntVec3(minX, 0, z));

            int runs = 0;
            bool previousOpen = OpenGround(map, ring[ring.Count - 1]);
            for (int i = 0; i < ring.Count; i++)
            {
                bool open = OpenGround(map, ring[i]);
                if (open && !previousOpen) runs++;
                previousOpen = open;
            }
            return runs > 1;
        }

        private static bool OpenGround(Map.Map map, IntVec3 c)
        {
            if (!GenGrid.InBounds(c, map) || !map.pathGrid.Walkable(c)) return false;
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(c);
            for (int i = 0; i < here.Count; i++)
            {
                if (here[i] is Blueprint bp && bp.EntityToBuild.passability == Traversability.Impassable) return false;
            }
            return true;
        }

        /// <summary>
        /// What the settlement is waiting on the player for, in the simulation's own words. It is one
        /// sentence naming every need that still has a shortfall and has no room left for another inside the
        /// home area. It is null when the home area is still empty — nothing painted and
        /// <see cref="AutoHomeAreaMaker"/> has not yet had a building to mark around — and null when everything
        /// the settlement still lacks has somewhere inside the area to go.
        /// <para/>
        /// <b>Why a full home area waits instead of spilling over.</b> The home area is a standing rule the
        /// player set. Building outside it once it fills would be the defect this class used to have, just
        /// deferred until the area filled: a player input the simulation declines to carry
        /// (<c>docs/design/player-first.md</c> §2). Falling back to the hub or the whole map would also turn
        /// the one cost in this decision into a cost the player can shrug off. The player painted small, the
        /// settlement grew, and the citizens now go without a bed until the player widens the area. That is a
        /// decision with a consequence, carried through the simulation's own machinery (<c>Need_Rest</c>
        /// already rests a pawn slower without a bed). Widening the area is the lever, and the next gated pass
        /// uses the new room with no other input. The unplaced shortfall is carried forward exactly as a full
        /// map already carried it.
        /// <para/>
        /// <b>Why a query and not a letter.</b> A full home area is a condition that persists, not an event.
        /// A letter can be dismissed, and this rule would re-send it on the next gated pass for as long as the
        /// condition held, every <see cref="ConstructionInitiativeTuning.IntervalTicks"/> ticks. Sending it
        /// only once needs remembered state that nothing here could save without editing a shared file. The
        /// shape RimWorld uses for exactly this (<c>Alert_NeedColonistBeds</c>) is an alert: derived on every
        /// read, never stored, gone the moment the condition is. This method is that shape. It cannot go
        /// stale, needs no Scribe, and clears itself when the player widens the area. Showing it is the host
        /// seam's job (<c>God/View</c>), and nothing reads it yet. See this lane's report.
        /// </summary>
        public static string? HomeAreaFullExplanation(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));

            Area home = map.areaManager.Home;
            if (home.TrueCount == 0) return null;

            List<string>? waiting = null;
            foreach (Need need in ComputeNeeds(settlement, map))
            {
                int shortfall = Shortfall(map, need);
                if (shortfall <= 0) continue;
                if (IsStorageNeed(need.EntityDef) && StoreSiting.HasOwnSite(StorageForms.Newest()))
                {
                    // A sited store claims its own ground; it waits only when the map has none open.
                    if (StoreSiting.TryFindSite(map, StorageForms.Newest(), out _)) continue;
                }
                else if (map.settlementCompound != null && map.settlementCompound.TryFindCell(map, need.EntityDef, home, out _)) continue;
                else if (CountFitting(map, need.EntityDef, map.AllCells, home) > 0) continue;
                waiting ??= new List<string>();
                ThingDef shown = IsStorageNeed(need.EntityDef) ? StorageForms.Newest() : need.EntityDef;
                waiting.Add(shortfall + " " + shown.label + (shortfall == 1 ? "" : "s"));
            }
            if (waiting == null) return null;

            string what = waiting.Count == 1
                ? waiting[0]
                : string.Join(", ", waiting.Take(waiting.Count - 1)) + " and " + waiting[waiting.Count - 1];
            return settlement.name + " has run out of room within its town bounds: " + what
                + " waiting for space. It will not build outside its town bounds; widen them to make room.";
        }

        /// <summary>
        /// Re-plans a stuff-built site whose stuff is not there to finish it: a bed, door or bench blueprint or
        /// frame (never a wall in a lesser stuff — <see cref="StoneWallMaterials"/> owns what a wall is made of, and a wall
        /// is re-planned only as the wall it would choose: <see cref="ReplanStrandedStoneWall"/>,
        /// <see cref="ReplanStrandedStuffWall"/>) that still needs
        /// more of its chosen stuff than the map holds within the band's reach plus what anyone is carrying, plus
        /// what the settlement's ledger holds: that is issued to the site (<see cref="Economy.SettlementBuildStock"/>),
        /// and without it a steel site whose steel was banked went back to wood the pass after it was planned
        /// (renewal lane 2).
        /// The site is cancelled — a frame gives back all it was given (<see cref="Frame.Cancel"/>) — and
        /// planned again on the same cell, turned the same way, in <see cref="GenStuff.AffordableStuffFor"/>'s
        /// answer. A site whose answer is the stuff it already has is left alone, so nothing is churned.
        /// <para/>
        /// <b>SimWorld:</b> RimWorld leaves such a frame waiting for the player to cancel it. The settlement
        /// is the player here, and a frame that lost its last steel to a failed attempt
        /// (<see cref="Frame.FailConstruction"/> keeps half) or to a bed that took it first otherwise waited
        /// for ever with timber stacked beside it. No draw.
        /// </summary>
        internal static int ReplanStalledSites(Map.Map map)
        {
            var sites = new List<Thing>(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            sites.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));
            IntVec3? band = SettlementReach.BandCell(map);
            World.Settlement? settlement = AI.HuntingInitiative.SettlementFor(map);

            int replanned = 0;
            foreach (Thing site in sites)
            {
                if (!site.Spawned) continue;
                ThingDef entity;
                ThingDef? stuff;
                int need;
                switch (site)
                {
                    case Blueprint bp:
                        entity = bp.EntityToBuild;
                        stuff = bp.stuffToUse;
                        need = stuff == null ? 0 : bp.ThingCountNeeded(stuff);
                        break;
                    case Frame frame:
                        entity = frame.EntityToBuild;
                        stuff = frame.Stuff;
                        need = stuff == null ? 0 : frame.MaterialStillNeeded(stuff);
                        break;
                    default:
                        continue;
                }
                if (!entity.MadeFromStuff && StoneWallMaterials.IsWall(entity))
                {
                    if (ReplanStrandedStoneWall(map, site, entity, band, settlement)) replanned++;
                    continue;
                }
                if (StoneWallMaterials.IsWall(entity))
                {
                    if (ReplanStrandedStuffWall(map, site, stuff, need, band, settlement)) replanned++;
                    continue;
                }
                if (stuff == null || need <= 0 || !entity.MadeFromStuff || StoneWallMaterials.IsWall(entity)) continue;
                if (StuffWithinReach(map, stuff, band) + (settlement?.StoreCountOf(stuff) ?? 0) >= need) continue;

                // A renewal (a site over a standing building) is not re-planned in a lesser stuff: a bench rebuilt
                // in wood over a wooden bench is no renewal, and renewal would plan it again in the better stuff the
                // day after, for ever. It is called off; renewal plans it again once its material is held.
                bool renewal = GenConstruct.ThingToReplace(site) != null;
                // A pit house's bed waiting on timber is laid in hides the town holds (HideBedding).
                ThingDef? replacement = renewal ? null
                    : HideBedding.StuffForStalledBed(map, site, entity, stuff) ?? GenStuff.AffordableStuffFor(map, entity);
                if (!renewal && (replacement == null || ReferenceEquals(replacement, stuff))) continue;

                IntVec3 cell = site.Position;
                Rot4 rot = site.Rotation;
                if (site is Frame stalled) stalled.Cancel();
                else site.Destroy(DestroyMode.Cancel);
                if (replacement == null) continue;

                ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(entity);
                if (blueprintDef == null) continue;
                var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
                blueprint.stuffToUse = replacement;
                GenSpawn.Spawn(blueprint, cell, map, rot);
                replanned++;
            }
            return replanned;
        }

        /// <summary>
        /// A stone wall site (<see cref="StoneworkThingDefOf"/>: a Def of its own whose cost is blocks, not a
        /// stuff) whose blocks are gone: short of what it still needs within reach, in hand and in the ledger,
        /// with no chunk of that stone within reach for a mason to cut (<see cref="StonecutterInitiative"/>).
        /// It is cancelled, a frame giving back what it was given, and planned again on the same cell as
        /// <see cref="StoneWallMaterials.PreferredWallDef"/>'s wall, as a new wall would be; a renewal site is only
        /// called off, as for a stuff-built one. A site whose answer is its own wall is left alone.
        /// <para/>
        /// <b>Why</b> (exposure5 lane). A wall planned while the town had limestone kept wanting limestone after the
        /// last block went into other walls, and nothing could make more: two new houses in the 600-day 40/201
        /// arc each waited on one limestone wall from day 230 to day 600, and with both of
        /// <see cref="DwellingTuning.MaxUnderway"/>'s places held, no house was renewed for 360 days. RimWorld's
        /// player would cancel the blueprint and draw the wall in a stone they have; the settlement is the player.
        /// No draw.
        /// </summary>
        private static bool ReplanStrandedStoneWall(Map.Map map, Thing site, ThingDef wall, IntVec3? band, World.Settlement? settlement)
        {
            bool stranded = false;
            List<ThingDefCountClass> cost = wall.CostListAdjusted(null);
            for (int i = 0; i < cost.Count && !stranded; i++)
            {
                ThingDef block = cost[i].thingDef;
                int need = site is Frame f ? f.MaterialStillNeeded(block) : ((Blueprint)site).ThingCountNeeded(block);
                if (need <= 0) continue;
                if (StuffWithinReach(map, block, band) + (settlement?.StoreCountOf(block) ?? 0) >= need) continue;
                stranded = !CanCutWithinReach(map, block, band, settlement);
            }
            if (!stranded) return false;

            bool renewal = GenConstruct.ThingToReplace(site) != null;
            ThingDef? replacement = renewal ? null : StoneWallMaterials.PreferredWallDef(map);
            if (!renewal && ReferenceEquals(replacement, wall)) return false;

            IntVec3 cell = site.Position;
            Rot4 rot = site.Rotation;
            if (site is Frame stalled) stalled.Cancel();
            else site.Destroy(DestroyMode.Cancel);
            if (replacement == null) return true;

            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(replacement);
            if (blueprintDef == null) return true;
            // A plain wall goes up in its default stuff, wood, as PlaceBlueprint plans one.
            GenSpawn.Spawn(ThingMaker.MakeThing(blueprintDef), cell, map, rot);
            return true;
        }

        /// <summary>
        /// The other half of <see cref="ReplanStrandedStoneWall"/>: a plain wall site (<see cref="ConstructionThingDefOf.Wall"/>,
        /// made from stuff, wood by default) short of its stuff within reach, in hand and in the ledger, while the town
        /// holds a whole stone wall's worth of blocks to spare (<see cref="StoneWallMaterials.PreferredWallDef"/>). It is
        /// cancelled and planned again on the same cell as that stone wall. A renewal site is left to renewal.
        /// <para/>
        /// <b>Why</b> (baby-warmth lane). An Industrial-era quake in the 600-day 20/101 arc on integ-r13 brought down 108
        /// walls of 18 of the town's 20 houses. The stone ran short as they were laid out again, so most went back as
        /// wooden walls (<c>IncidentWorker_Earthquake.PlaceRebuildBlueprint</c>), on a map whose wood was gone since day
        /// 450. The masons cut 209 limestone blocks after; nothing spent them, because only a stone wall was ever re-planned,
        /// and the houses stood open for 60 days, until a frost killed five babies and a child lying in them. RimWorld's
        /// player redraws a wall in a stuff they have; the settlement is the player. No draw.
        /// </summary>
        private static bool ReplanStrandedStuffWall(Map.Map map, Thing site, ThingDef? stuff, int need, IntVec3? band, World.Settlement? settlement)
        {
            if (stuff == null || need <= 0) return false;
            if (StuffWithinReach(map, stuff, band) + (settlement?.StoreCountOf(stuff) ?? 0) >= need) return false;
            if (GenConstruct.ThingToReplace(site) != null) return false;
            ThingDef replacement = StoneWallMaterials.PreferredWallDef(map);
            if (replacement.MadeFromStuff) return false;
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(replacement);
            if (blueprintDef == null) return false;

            IntVec3 cell = site.Position;
            Rot4 rot = site.Rotation;
            if (site is Frame stalled) stalled.Cancel();
            else site.Destroy(DestroyMode.Cancel);
            GenSpawn.Spawn(ThingMaker.MakeThing(blueprintDef), cell, map, rot);
            return true;
        }

        /// <summary>Whether a researched recipe makes <paramref name="block"/> out of something lying within the
        /// band's reach or held in the ledger: a chunk a mason can still cut.</summary>
        private static bool CanCutWithinReach(Map.Map map, ThingDef block, IntVec3? band, World.Settlement? settlement)
        {
            foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefsListForReading)
            {
                if (recipe.ingredients == null || recipe.products == null || !recipe.AvailableNow) continue;
                if (!recipe.products.Any(p => ReferenceEquals(p.thingDef, block))) continue;
                foreach (IngredientCount ingredient in recipe.ingredients)
                {
                    foreach (ThingDef input in ingredient.filter.AllowedThingDefs)
                    {
                        if (StuffWithinReach(map, input, band) + (settlement?.StoreCountOf(input) ?? 0) > 0) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Units of <paramref name="stuff"/> lying on <paramref name="map"/> where the band can walk to
        /// them, plus whatever any pawn on the map is carrying.</summary>
        private static int StuffWithinReach(Map.Map map, ThingDef stuff, IntVec3? band)
        {
            int units = 0;
            IReadOnlyList<Thing> stacks = map.listerThings.ThingsOfDef(stuff);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].Spawned && SettlementReach.CanReach(map, band, stacks[i].Position)) units += stacks[i].stackCount;
            }
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Thing? carried = pawns[i].carryTracker?.CarriedThing;
                if (carried != null && ReferenceEquals(carried.def, stuff)) units += carried.stackCount;
            }
            return units;
        }

        private static void PlaceBlueprint(Map.Map map, ThingDef entityDef, IntVec3 cell, Rot4 rot)
        {
            // A new store is the era's own: a town that knows the tithe barn does not put up a hut to renew later.
            if (ReferenceEquals(entityDef, ConstructionThingDefOf.StorageHut)) entityDef = StorageForms.Newest();
            ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(entityDef);
            if (blueprintDef == null) return; // No Blueprint content authored for this Def — nothing to place.
            var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
            // A bed or a door is built of a stuff the settlement has a whole one's worth of, wood first. A
            // wall is left at its default (wood): StoneWallMaterials already decides what a wall is built of,
            // by research and by blocks on hand, and a Wall of blocks would get round its research gate.
            if (!StoneWallMaterials.IsWall(entityDef)) blueprint.stuffToUse = GenStuff.AffordableStuffFor(map, entityDef);
            GenSpawn.Spawn(blueprint, cell, map, rot);
        }
    }
}
