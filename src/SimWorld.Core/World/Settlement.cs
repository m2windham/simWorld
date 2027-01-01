using System;
using System.Collections.Generic;
using System.Linq;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.MapGen;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Things;

namespace SimWorld.World
{
    /// <summary>
    /// A settlement as a real entity: population, stores, founding tick, name and growth (spec §5b.5's own
    /// gap table: "today it is a def, a tile and a faction"). Subclasses <see cref="WorldObject"/> rather than
    /// composing one — <see cref="WorldObject"/> is already saved (<see cref="World.worldObjects"/>, deep,
    /// polymorphically: <see cref="Scribe_Values.Look{T}"/> already writes a <c>Class</c> attribute whenever an
    /// item's runtime type differs from the declared one) and already ticked (<see cref="World.WorldTick"/>
    /// calls <see cref="WorldObject.Tick"/> virtually), the exact same shape <see cref="Caravans.Caravan"/>
    /// already uses for its own richer <c>WorldObject</c>. Composing would mean reinventing both.
    /// <para/>
    /// <b>Population is tier-aware, not a flat list (spec §11.3).</b> <see cref="Citizens"/> holds real
    /// <c>Pawn</c> objects only for citizens above Statistical — Full and Interval, the tiers
    /// <c>Pawn_TierTracker</c> keeps a live, identity-bearing object for. A Statistical citizen is, by that
    /// tier's own design, a member of a cohort rather than an individually-simulated record (needs sampled,
    /// health a coarse readout, no per-tick cost) — so this settlement follows the same design one level up
    /// and keeps that slice as <see cref="StatisticalPopulation"/>, a bare running count with no <c>Pawn</c>
    /// behind each person. A settlement of 40,000 mostly-Statistical citizens therefore costs one <c>int</c>,
    /// not 40,000 live objects — <see cref="TotalPopulation"/> and <see cref="PopulationOf"/> answer from that
    /// count directly rather than by enumerating anyone.
    /// <para/>
    /// <b>Growth wires into the real demography mechanism, with one honest seam.</b> <see cref="GrowthTick"/>
    /// runs <c>FamilyManager.DemographyTick</c> against <see cref="Citizens"/> exactly as any other population
    /// would (marriages, births, deaths from age — see <c>FamilyManager</c>), so a settlement whose people are
    /// still real objects grows for real, not decoratively. But that mechanism fundamentally needs a real
    /// <c>Pawn</c> per person to pair into marriages and roll births against — it has nothing to run against
    /// <see cref="StatisticalPopulation"/>'s bare count, and giving it 40,000 real objects to run against would
    /// undo the entire point of the tier. <see cref="StatisticalPopulation"/> instead grows by
    /// <see cref="SettlementTuning.StatisticalNetGrowthPerYear"/> each interval — the measured aggregate
    /// outcome of that same mechanism (§11.5), not a second, independently-tuned curve; see the constant's own
    /// doc. This is the one place this module knowingly diverges from "wire it to the real mechanism" for a
    /// slice of the population that mechanism cannot, by the tier's own design, run against — see the module's
    /// report for the full reasoning.
    /// </summary>
    public class Settlement : WorldObject
    {
        public string name = "";

        /// <summary>Game tick this settlement was founded (<see cref="TickManager.TicksGame"/> at the time).</summary>
        public int foundingTick;

        /// <summary>Whether the founding band's provisions have been opened into <see cref="Stores"/>
        /// (<c>Economy.SettlementSubsistence</c>). Saved, so a provision paid at the founding itself is never paid
        /// again on the first subsistence pass.</summary>
        public bool foundingProvisioned;

        /// <summary>
        /// Real <c>Pawn</c> objects for every citizen above Statistical tier (Full and Interval — see the
        /// class doc). Never holds a Statistical citizen. Nothing in this module moves a citizen out of this
        /// list and into <see cref="StatisticalPopulation"/> on its own — §11.5 leaves the Interval-to-
        /// Statistical demotion *policy* (who, when) to the director, and this module only builds the shape
        /// that policy will need once it exists.
        /// </summary>
        private List<Pawn> citizens = new List<Pawn>();

        /// <summary>Citizens counted, not individually modelled: identity beyond the running total is not
        /// tracked at the Statistical tier already (<c>Pawn_TierTracker</c>'s own design), so this is a
        /// faithful representation of that slice, not merely a cheaper one.</summary>
        private int statisticalPopulation;

        /// <summary>Simple def→count ledger (spec: "keep it a simple def→count ledger; do not build
        /// ThingOwner"). Deliberately not a <c>ThingOwner</c> of real Things with hit points, quality or
        /// stacking — that gap is separate and out of this module's scope.</summary>
        private readonly Dictionary<ThingDef, int> stores = new Dictionary<ThingDef, int>();

        /// <summary>Completed buildings this settlement has finished, keyed by <c>ThingDef</c> — mirrors
        /// <see cref="stores"/> exactly, on purpose: a wall and a bed do different jobs (one for defence, one
        /// for shelter), so one opaque "structural stock" number could not answer either question on its own.
        /// Never read directly outside Scribe and <see cref="SyncStructureLedger"/> — every consumer goes
        /// through <see cref="StructureCount"/>; see that method's own doc for why.</summary>
        private readonly Dictionary<ThingDef, int> structures = new Dictionary<ThingDef, int>();

        /// <summary>Who came onto <see cref="citizens"/> and who went off it, by how (backlog 104).</summary>
        private PopulationLedger ledger = new PopulationLedger();

        /// <summary>Set while loading a save written before <see cref="ledger"/> was kept.</summary>
        private bool ledgerFromOldSave;

        /// <summary>For Scribe's deep-load construction.</summary>
        public Settlement()
        {
        }

        public Settlement(WorldObjectDef def, int tile, Faction? faction, string name, int foundingTick)
            : base(def, tile, faction)
        {
            this.name = name ?? throw new ArgumentNullException(nameof(name));
            this.foundingTick = foundingTick;
        }

        // ---- population ----

        /// <summary>Real <c>Pawn</c> objects for Full/Interval citizens. Never the whole population — see the
        /// class doc; read <see cref="StatisticalPopulation"/> or <see cref="TotalPopulation"/> for the rest.</summary>
        public IReadOnlyList<Pawn> Citizens => citizens;

        /// <summary>Citizens held as a bare count with no individual <c>Pawn</c> object (see the class doc).</summary>
        public int StatisticalPopulation => statisticalPopulation;

        /// <summary>Total population across every tier, answered from <see cref="Citizens"/>' count plus
        /// <see cref="StatisticalPopulation"/> directly — never by materialising or enumerating a Statistical
        /// citizen, which by design does not exist as an object to enumerate.</summary>
        public int TotalPopulation => citizens.Count + statisticalPopulation;

        /// <summary>
        /// Population of one tier, such that the three tiers always sum to <see cref="TotalPopulation"/>.
        ///
        /// <para/>Every tier scans <see cref="Citizens"/>, which by design holds only live <c>Pawn</c> objects
        /// and stays small relative to a large settlement's total (the attended/significant slice, per §11.3) —
        /// never the whole population, so this scan never costs what counting 40,000 people would. Statistical
        /// adds the bare <see cref="StatisticalPopulation"/> cohort on top, and that cohort is still never
        /// enumerated: it is a count, added as a count.
        ///
        /// <para/><b>Statistical has two kinds of member and both must be counted.</b> A citizen can reach
        /// that tier as a bare cohort seat (<see cref="AddStatisticalPeople"/>) or as a live <c>Pawn</c> whose
        /// tracker settled there — <see cref="God.AttentionManager"/> does exactly that to every citizen of an
        /// unattended settlement, so the second kind is the normal end state rather than a curiosity. Answering
        /// from the bare count alone silently lost them and broke the sum above.
        /// </summary>
        public int PopulationOf(PawnTier tier)
        {
            int live = citizens.Count(p => p.tier.Tier == tier);
            return tier == PawnTier.Statistical ? live + statisticalPopulation : live;
        }

        /// <summary>
        /// Puts <paramref name="pawn"/> on the roster and, with it, into this settlement's civilization —
        /// see <see cref="AdoptCitizen"/> for why joining a town is joining its faction.
        /// </summary>
        public void AddCitizen(Pawn pawn) => AddCitizen(pawn, Arrival.Newcomer);

        /// <summary>As <see cref="AddCitizen(Pawn)"/>, saying how they came, for the town's count (<see cref="Ledger"/>).</summary>
        public void AddCitizen(Pawn pawn, Arrival how)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            citizens.Add(pawn);
            ledger.NoteArrival(how);
            AdoptCitizen(pawn);
        }

        /// <summary>Who came onto the roster and who went off it, by how (<see cref="PopulationLedger"/>).</summary>
        public PopulationLedger Ledger => ledger;

        /// <summary>The <see cref="Ledger"/> read now: the dead still on the roster counted as dead, the living counted
        /// off the roster itself.</summary>
        public PopulationTotals LedgerTotals()
        {
            int deadHere = 0, living = 0;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (citizens[i].Dead) deadHere++;
                else living++;
            }
            return new PopulationTotals(ledger.Founders, ledger.Born, ledger.Newcomers, ledger.CameHome,
                ledger.DiedPruned + deadHere, ledger.TakenCaptive, ledger.Left, living);
        }

        /// <summary>
        /// Takes a living <paramref name="pawn"/> off the roster, off the map first if it stands there, and says
        /// whether it was on it. The mirror of <see cref="AddCitizen"/>, for someone who leaves alive: a captive
        /// carried off (<see cref="Quests.CaptiveHold"/>). The roster no longer saves them, so the caller must hold
        /// and save the pawn itself until it puts them back.
        /// </summary>
        public bool RemoveCitizen(Pawn pawn) => RemoveCitizen(pawn, Departure.Left);

        /// <summary>As <see cref="RemoveCitizen(Pawn)"/>, saying why they went, for the town's count (<see cref="Ledger"/>).
        /// A pawn already dead goes into the count as a death.</summary>
        public bool RemoveCitizen(Pawn pawn, Departure why)
        {
            if (pawn == null) throw new ArgumentNullException(nameof(pawn));
            if (pawn.Spawned) pawn.DeSpawn();
            bool removed = citizens.Remove(pawn);
            if (removed)
            {
                if (pawn.Dead) ledger.NoteDied();
                else ledger.NoteDeparture(why);
            }
            return removed;
        }

        /// <summary>
        /// Gives <paramref name="pawn"/> this settlement's <see cref="WorldObject.faction"/> when it has none
        /// of its own. <b>The single defect this closes:</b> hostility rests on both sides carrying a
        /// <see cref="Pawn.faction"/> (<c>AI.AttackTargetsUtility.HostileTo</c>), and every citizen this port
        /// generated carried none — a settlement had a faction and not one of its people did, so a raid on a
        /// watched town was a pantomime. A citizen belongs to the civilization whose settlement it lives in;
        /// that is what this says. It is reached from <see cref="AddCitizen"/> (the founding band and every
        /// migrant) and from <see cref="AdoptFactionlessCitizens"/> (everybody else) — see that method for the
        /// doors <see cref="AddCitizen"/> does not cover.
        ///
        /// <para/><b>Only ever fills a null, never overwrites.</b> A citizen whose faction already names
        /// somebody was put there deliberately — <c>Factions.Pawn_GuestTracker</c> writes the host faction
        /// onto a recruited prisoner, and a captured citizen stays on this roster while it is held — and a
        /// sweep that re-stamped the settlement's faction over that would silently undo a recruitment on the
        /// next tick. Filling a null can only ever add allegiance where there was none.
        ///
        /// <para/><b>The Statistical cohort is untouched and unreachable from here</b> (spec §11.3). A
        /// Statistical citizen is a seat in <see cref="StatisticalPopulation"/>'s count with no <c>Pawn</c>
        /// object behind it — there is nothing to enfaction, and nothing here enumerates or materialises one.
        /// This walks <see cref="citizens"/>, which by design holds only the live Full/Interval slice.
        /// </summary>
        private void AdoptCitizen(Pawn pawn)
        {
            if (faction == null || pawn.faction != null) return;
            pawn.faction = faction;
        }

        /// <summary>
        /// The backstop for the three doors <see cref="AddCitizen"/> is not: a newborn goes straight onto
        /// <see cref="citizens"/> from <c>Pawns.FamilyManager.DemographyTick</c> without passing through
        /// <see cref="AddCitizen"/> at all (see <see cref="SyncCitizenSpawns"/>'s own doc), a hand-built test
        /// pose can seat one the same way, and a save written before citizens carried a faction loads one
        /// without. Births set the newborn's faction from its parents at the birth site, which is where the
        /// parents are known and where RimWorld does it too; this sweep is what makes the invariant — every
        /// citizen of a factioned settlement carries that faction — true rather than merely usually true.
        /// Costs one walk of the live roster on the same rare cadence the rest of the sync already pays for.
        /// </summary>
        private void AdoptFactionlessCitizens()
        {
            if (faction == null) return;
            for (int i = 0; i < citizens.Count; i++) AdoptCitizen(citizens[i]);
        }

        /// <summary>
        /// Seats <paramref name="count"/> more people directly into the Statistical cohort with no live
        /// <c>Pawn</c> object each — the shape a settlement of tens of thousands needs (spec §11.3). Used by
        /// growth beyond what a live roster should carry, and directly by tests proving the
        /// query-without-instantiation constraint the module was built to satisfy.
        /// </summary>
        public void AddStatisticalPeople(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            statisticalPopulation += count;
        }

        /// <summary>
        /// Takes <paramref name="count"/> people out of the Statistical cohort, floored at zero, and returns how
        /// many actually left. The mirror of <see cref="AddStatisticalPeople"/>, and the thing a settlement needs
        /// in order to be somewhere people leave: emigration, famine, plague and a settlement simply failing are
        /// all population going down, and a cohort that can only grow can express none of them.
        /// <para/>
        /// Separate from <see cref="AddStatisticalPeople"/> rather than a signed count on it, because the two
        /// directions are not symmetrical at the tier boundary: adding people to a cohort is free, while removing
        /// them has a floor and a caller usually wants to know how many it actually got.
        /// </summary>
        public int RemoveStatisticalPeople(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            int removed = Math.Min(count, statisticalPopulation);
            statisticalPopulation -= removed;
            return removed;
        }

        // ---- stores ----

        public IReadOnlyDictionary<ThingDef, int> Stores => stores;

        public int StoreCountOf(ThingDef def) => def != null && stores.TryGetValue(def, out int c) ? c : 0;

        /// <summary>Sets a store to an exact count; a non-positive count clears the entry rather than keeping
        /// a zero around, so <see cref="Stores"/> only ever lists what the settlement actually holds.</summary>
        public void SetStoreCount(ThingDef def, int count)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count <= 0) stores.Remove(def);
            else stores[def] = count;
        }

        public void AddStore(ThingDef def, int delta) => SetStoreCount(def, StoreCountOf(def) + delta);

        // ---- structures ----

        /// <summary>The raw ledger — Scribe's own view, and <see cref="SyncStructureLedger"/>'s. Every other
        /// caller, including every test, reads <see cref="StructureCount"/> instead: this alone does not say
        /// whether it is current, because it is never written while <see cref="InteriorMap"/> exists to ask
        /// in its place.</summary>
        public IReadOnlyDictionary<ThingDef, int> Structures => structures;

        private int StructureLedgerCount(ThingDef def) => def != null && structures.TryGetValue(def, out int c) ? c : 0;

        /// <summary>Sets the ledger's own count for <paramref name="def"/>, independent of whatever
        /// <see cref="InteriorMap"/> currently says — a non-positive count clears the entry, exactly as
        /// <see cref="SetStoreCount"/> does for <see cref="stores"/>. Written by <see cref="SyncStructureLedger"/>
        /// to keep the ledger current while a map exists, and by <c>Building.AbstractSettlementConstruction</c>
        /// to credit a settlement that has none.</summary>
        public void SetStructureCount(ThingDef def, int count)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (count <= 0) structures.Remove(def);
            else structures[def] = count;
        }

        public void AddStructure(ThingDef def, int delta) => SetStructureCount(def, StructureLedgerCount(def) + delta);

        /// <summary>
        /// How many completed <paramref name="def"/> buildings this settlement has. <b>The single accessor
        /// every consumer must call</b> — <see cref="Director.SettlementRaidResolver"/>'s fortification term,
        /// every test, and anything landing later — never <see cref="Structures"/> directly and never a
        /// hand-rolled count off <see cref="InteriorMap"/>.
        ///
        /// <para/><b>ONE SOURCE OF TRUTH AT A TIME — this is the invariant that keeps the whole system
        /// honest.</b> A completed building is either standing on <see cref="InteriorMap"/> or counted in
        /// <see cref="structures"/>; it is never read from both at once, because which one gets read is
        /// decided by one test, every time: a map means the map is asked (<see cref="CountOnMap"/>) and the
        /// ledger is not consulted at all; no map means the ledger is the only record left, so that is what
        /// answers. The two numbers can never disagree with each other because they are never compared against
        /// each other — only one of them is ever the live answer for a given call. This is deliberately *not*
        /// two numbers kept in step by writing both on every change, which is exactly the double-writer shape
        /// <see cref="Economy.SettlementStockInitiative"/>'s own doc warns against ("a unit of goods is either
        /// a Thing on a map or a count in <see cref="Stores"/>, never both") — keeping two numbers merely close
        /// is how a save eventually ships one that disagrees with the other. <see cref="SyncStructureLedger"/>
        /// is the one place the ledger is still written from the map, and it is safe precisely because nothing
        /// downstream ever reads the ledger while there is a map to read instead — the write can lag by a
        /// whole sync interval and nobody would notice, because nobody is asking it.
        /// <para/>
        /// Counts completed buildings only, never a blueprint or a frame: those live under their own distinct
        /// Defs (<c>Blueprint_*</c>/<c>Frame_*</c>), so they were never in <see cref="CountOnMap"/>'s count to
        /// begin with — the same "built, not merely planned" line
        /// <see cref="Building.SettlementConstructionInitiative"/> already draws for its own bookkeeping.
        /// </summary>
        public int StructureCount(ThingDef def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return interiorMap != null ? CountOnMap(interiorMap, def) : StructureLedgerCount(def);
        }

        /// <summary>Completed <paramref name="def"/> buildings standing on <paramref name="map"/> that are this
        /// settlement's own (<see cref="IsOwnStructure"/>). A Blueprint or a Frame for the same entity carries its
        /// own, different Def, so this never counts one: nothing here has to filter them out because they were
        /// never filed under <paramref name="def"/> to begin with.</summary>
        private int CountOnMap(Map.Map map, ThingDef def)
        {
            IReadOnlyList<Thing> things = map.listerThings.ThingsOfDef(def);
            int count = 0;
            for (int i = 0; i < things.Count; i++)
            {
                if (IsOwnStructure(things[i])) count++;
            }
            return count;
        }

        /// <summary>
        /// Whether <paramref name="thing"/> belongs to this settlement: its <see cref="Thing.Faction"/> is this
        /// settlement's <see cref="WorldObject.faction"/>. RimWorld scopes the same question by faction —
        /// <c>ListerBuildings.Add</c> files a building under <c>allBuildingsColonist</c> only when
        /// <c>b.Faction == Faction.OfPlayer</c> — so a map-generated ruin (<c>MapGen.GenStep_Ruins</c>, no
        /// faction) is never one of the settlement's walls. A building takes its builder's faction when its frame
        /// completes (<see cref="Building.Frame"/>), and a citizen carries the settlement's
        /// (<see cref="AdoptCitizen"/>). A settlement with no faction owns what has none, exactly as a factionless
        /// pawn does in <c>AI.WorkGiver_Repair</c>'s <c>t.Faction == pawn.Faction</c> check; it cannot tell its
        /// own walls from a ruin's, which is the cost of having no faction to tell them by.
        /// </summary>
        public bool IsOwnStructure(Thing thing) => ReferenceEquals(thing.Faction, faction);

        /// <summary>
        /// Writes what <see cref="InteriorMap"/> currently holds — every completed, artificial building,
        /// tallied by def — back into <see cref="structures"/>, so a save taken while a map exists carries a
        /// ledger close to the truth rather than whatever it happened to hold from before the map existed, and
        /// so the number stays right if a map is ever released (nothing does that today —
        /// <see cref="EnterMap"/>'s own doc: a generated map is cached forever — but this keeps the ledger
        /// honest against that day rather than letting it go stale silently).
        /// <para/>
        /// <b>Never read by <see cref="StructureCount"/> while a map exists</b> — see that method's own doc.
        /// This write can therefore lag by up to <see cref="SettlementTuning.CitizenMapSyncIntervalTicks"/>
        /// ticks (the cadence <see cref="Tick"/> calls it on) with nothing downstream noticing, because nothing
        /// downstream is reading it during that window.
        /// <para/>
        /// Uses <see cref="ThingRequestGroup.BuildingArtificial"/> — the same group
        /// <see cref="SettlementAnchor"/> already reads to mean "what this settlement has built" — rather than
        /// naming individual Defs, which this layer cannot do anyway: <c>World</c> sits below
        /// <c>Building</c> in the layer order (spec §2) and may not reference <c>Building.ConstructionThingDefOf</c>
        /// or <c>Building.StoneWallMaterials</c> to know which Defs are "walls" or "beds". Reading the group
        /// instead needs no such list: every def actually built is picked up, whatever it is called.
        /// </summary>
        private void SyncStructureLedger()
        {
            if (interiorMap == null) return;

            var counts = new Dictionary<ThingDef, int>();
            IReadOnlyList<Thing> built = interiorMap.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            for (int i = 0; i < built.Count; i++)
            {
                if (!IsOwnStructure(built[i])) continue;
                ThingDef def = built[i].def;
                counts.TryGetValue(def, out int have);
                counts[def] = have + 1;
            }

            // Every def the ledger still names that the map no longer holds any of (demolished, or simply
            // never built) drops to zero first — SetStructureCount's own clamp removes the key rather than
            // leaving a stale entry around for something no longer standing.
            foreach (ThingDef def in new List<ThingDef>(structures.Keys))
            {
                if (!counts.ContainsKey(def)) SetStructureCount(def, 0);
            }
            foreach (KeyValuePair<ThingDef, int> kv in counts) SetStructureCount(kv.Key, kv.Value);
        }

        // ---- growth ----

        public override void Tick(World world)
        {
            base.Tick(world);
            int before = citizens.Count;
            Find.FamilyManager.DeliverDueBirths(citizens); // lane L4: births on their own day of the year (backlog 88)
            Find.FamilyManager.ChildhoodTick(citizens); // small children's illnesses, spread through the year (ChildhoodRisk)
            ledger.NoteArrival(Arrival.Born, citizens.Count - before);
            GrowthTick();
            if (Find.TickManager.TicksGame % SettlementTuning.CitizenMapSyncIntervalTicks == 0)
            {
                SyncCitizenSpawns();
                SyncStructureLedger();
            }
        }

        /// <summary>
        /// The settlement's own demographic sweep: gated to the same
        /// <see cref="DemographyTuning.DemographyIntervalTicks"/> cadence <c>FamilyManager.DemographyTick</c>
        /// already gates itself to (so calling this more often than once a year costs nothing extra), then runs
        /// that real mechanism against <see cref="Citizens"/> and grows <see cref="StatisticalPopulation"/> by
        /// its own closed-form rate — see the class doc for why those are two different mechanisms for two
        /// populations that are represented two different ways on purpose.
        /// </summary>
        public void GrowthTick()
        {
            if (Find.TickManager.TicksGame % DemographyTuning.DemographyIntervalTicks != 0) return;

            // The stores weigh on births from farming on (Economy.PreventiveCheck); 1 for a town that holds its larder.
            // So does the land, from the first fields to the Medieval age (Economy.LandRoom); 1 for a town with room.
            // The demography sweep appends its newborns to the roster itself; the count takes them from the difference.
            int before = citizens.Count;
            float birthFactor = Economy.PreventiveCheck.BirthFactor(this) * Economy.LandRoom.BirthFactor(this);
            Find.FamilyManager.DemographyTick(citizens, birthFactor);
            ledger.NoteArrival(Arrival.Born, citizens.Count - before);
            GrowStatisticalCohort();
        }

        private void GrowStatisticalCohort()
        {
            if (statisticalPopulation <= 0) return;
            double grown = statisticalPopulation * (1.0 + SettlementTuning.StatisticalNetGrowthPerYear);
            statisticalPopulation = Math.Max(0, (int)Math.Round(grown));
        }

        // ---- interior map (spec §11.2's seam) ----

        /// <summary>Never triggers generation — null until <see cref="EnterMap"/> has actually been called once. See that method's own doc for why a settlement that has never been opened stays this way.</summary>
        private Map.Map? interiorMap;

        public Map.Map? InteriorMap => interiorMap;

        /// <summary>
        /// This settlement's interior, generated the first time the player opens it and cached from then on —
        /// a second call returns the exact same <see cref="Map.Map"/> instance rather than paying to
        /// regenerate it. Sized by <see cref="TotalPopulation"/> via <see cref="MapGenTuning.MapSizeForPopulation"/>
        /// rather than the generator's own flat default (spec: "size the map by the settlement, not by a
        /// constant" — <c>TotalPopulation</c> is read once, at first entry, so a settlement that grows after
        /// being entered keeps the interior it was first given rather than resizing under the player).
        /// <para/>
        /// <b>Left null until entered on purpose.</b> A generated <see cref="Map.Map"/> is the single most
        /// expensive thing this save file can hold — a full terrain/roof grid plus every scattered Thing —
        /// and in a civilization of many settlements, most are never opened at all. Generating (and later
        /// saving) one for every settlement regardless of whether the player ever looks inside would be
        /// real, avoidable cost for nothing; see the module's report for the concrete numbers.
        /// </summary>
        public Map.Map EnterMap(World world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (interiorMap == null)
            {
                IntVec2 size = MapGenTuning.MapSizeForPopulation(TotalPopulation);
                interiorMap = MapGenerator.GenerateMapFor(this, world, size);
            }

            // Unconditional and immediate, unlike Tick's own rare-bucket gate on the same sync (spec §11.2's
            // seam is what this method exists for): a settlement's founders (or anyone else already
            // Full-tier) should be standing on its interior the instant it is opened, not up to
            // SettlementTuning.CitizenMapSyncIntervalTicks ticks later. Idempotent on a settlement that was
            // already entered — every already-spawned citizen is skipped, not re-spawned.
            SyncCitizenSpawns();
            return interiorMap;
        }

        // ---- citizen <-> map presence (spec §11.2/§11.3's seam) ----

        /// <summary>
        /// Reconciles <see cref="Citizens"/> against <see cref="InteriorMap"/>: a citizen who died is dropped
        /// from the roster (and taken off the map first, if they were still on it) so <see cref="TotalPopulation"/>
        /// never keeps counting somebody no longer alive; a Full-tier citizen not yet standing on a generated
        /// interior is placed there; a spawned citizen who is no longer Full-tier (demoted — see
        /// <see cref="Pawns.Pawn_TierTracker"/>) is taken back off it. Called unconditionally by
        /// <see cref="EnterMap"/> and on a rare gated cadence by <see cref="Tick"/> — see
        /// <see cref="SettlementTuning.CitizenMapSyncIntervalTicks"/> for why a periodic sweep is needed at
        /// all rather than only reacting to <see cref="AddCitizen"/>: <c>Pawns.FamilyManager.DemographyTick</c>
        /// (run from <see cref="GrowthTick"/> against this exact <see cref="Citizens"/> list) adds newborns
        /// and kills the aged directly, never through <see cref="AddCitizen"/>, so nothing short of a sweep
        /// over the roster itself would ever notice either.
        /// <para/>
        /// <b>Only Full-tier citizens are ever spawned — Interval never is.</b> Both tiers keep a real
        /// <c>Pawn</c> object (<see cref="Citizens"/>'s own doc), but Interval's is deliberately inert: spec
        /// §11.3 is explicit that Interval "advances only on the Long tick bucket... No jobs, no mind state,
        /// no skills". A pawn with no job driver and no mind state placed on a map would simply stand on one
        /// cell forever, contributing nothing while still costing map bookkeeping (grid registration, path
        /// cost, a reservation slot nobody frees) — occupancy with no behaviour behind it. Full is also
        /// exactly the tier spec §11.3 ties to attention ("dropping into ticked time <i>is</i> promoting the
        /// attended settlement to Full" — the two are one mechanism, not two): physical presence on the one
        /// settlement being watched at full depth is the honest embodiment of that tier, and nothing else
        /// warrants it.
        /// <para/>
        /// <b>What "release" means here.</b> Nothing in this codebase ever discards an already-generated
        /// <see cref="InteriorMap"/> — <see cref="EnterMap"/>'s own doc commits to caching it forever once
        /// built — so there is no "closing" event this method reacts to. The despawn half above is the real,
        /// reachable release this design actually has: a citizen leaves the map the moment they stop
        /// qualifying (death, or falling out of Full), not because some larger "exit settlement scope" verb
        /// fired. A future attention system wiring <c>Pawn_TierTracker.Notify_AttentionChanged</c> would make
        /// that demotion — and therefore this despawn — happen for the very reason spec §11.2 describes; nothing
        /// further would need to change here.
        /// </summary>
        public void SyncCitizenSpawns()
        {
            PruneDeadCitizens();
            // Above the interiorMap gate on purpose: a citizen's civilization is not a property of standing on
            // a generated map, and a settlement nobody has ever opened still has citizens who belong to it.
            AdoptFactionlessCitizens();
            if (interiorMap == null) return;
            DespawnNonFullCitizens(interiorMap);
            SpawnUnspawnedFullCitizens(interiorMap);
        }

        /// <summary>Drops every dead citizen from the roster — taking them off the map first if they were
        /// still spawned there — so population counts (<see cref="TotalPopulation"/>, <see cref="PopulationOf"/>)
        /// never keep counting someone <see cref="Pawns.Pawn.Dead"/>. This codebase has no Corpse Thing yet
        /// (Health's own territory, not this module's), so a dead citizen simply leaves both the map and the
        /// roster rather than leaving a body behind — the honest option available at this seam, not a
        /// pretence that a corpse system already exists.</summary>
        private void PruneDeadCitizens()
        {
            for (int i = citizens.Count - 1; i >= 0; i--)
            {
                Pawn pawn = citizens[i];
                if (!pawn.Dead) continue;
                if (pawn.Spawned) pawn.DeSpawn();
                citizens.RemoveAt(i);
                ledger.NoteDied();
            }
        }

        private void DespawnNonFullCitizens(Map.Map map)
        {
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn pawn = citizens[i];
                if (pawn.Spawned && pawn.Map == map && pawn.tier.Tier != PawnTier.Full) pawn.DeSpawn();
            }
        }

        private void SpawnUnspawnedFullCitizens(Map.Map map)
        {
            // Seeded with cells every already-spawned citizen occupies so a newcomer this same pass never
            // targets a cell another newcomer was just given — GenGrid.Standable alone would not catch that,
            // since a cell holding one Standable pawn is still Standable for the next one (RimWorld's own
            // pawns can share a cell too; this only avoids piling every new arrival onto the exact same spot).
            HashSet<IntVec3>? taken = null;
            IntVec3? ground = null;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn pawn = citizens[i];
                // Suspended is away from the town: in a caravan or a war party on the march
                // (Director.PunitiveStrike). Still a citizen and still counted, but not standing here.
                if (pawn.tier.Tier != PawnTier.Full || pawn.Spawned || pawn.Suspended) continue;
                taken ??= OccupiedCitizenCells(map);
                ground ??= GroundToJoin(map);
                if (!TryFindCitizenPlacementCell(map, taken, ground, out IntVec3 cell)) continue; // tried again next sync
                GenSpawn.Spawn(pawn, cell, map);
                taken.Add(cell);
            }
        }

        private HashSet<IntVec3> OccupiedCitizenCells(Map.Map map)
        {
            var cells = new HashSet<IntVec3>();
            for (int i = 0; i < citizens.Count; i++)
            {
                if (citizens[i].Spawned && citizens[i].Map == map) cells.Add(citizens[i].Position);
            }
            return cells;
        }

        /// <summary>
        /// Nearest standable cell to whatever the settlement has already built — the centroid of its
        /// <see cref="ThingRequestGroup.BuildingArtificial"/> things — or the map's own centre before anything
        /// has been built at all; never a map corner or an edge (spec brief: "somewhere sane and walkable,
        /// ideally near whatever the settlement already has built"). Searches <see cref="GenRadial"/>'s
        /// nearest-first pattern out to its own <see cref="GenRadial.MaxRadius"/> and only then falls back to
        /// a full-map scan, so the common case (a buildable map) never pays for one.
        /// </summary>
        private static bool TryFindCitizenPlacementCell(Map.Map map, HashSet<IntVec3> taken, IntVec3? ground, out IntVec3 cell)
        {
            IntVec3 anchor = SettlementAnchor(map);
            foreach (IntVec3 offset in GenRadial.RadialPattern)
            {
                IntVec3 candidate = anchor + offset;
                if (TryUseCell(map, taken, candidate, ground, out cell)) return true;
            }

            foreach (IntVec3 candidate in map.AllCells)
            {
                if (TryUseCell(map, taken, candidate, ground, out cell)) return true;
            }

            cell = default;
            return false;
        }

        private static bool TryUseCell(Map.Map map, HashSet<IntVec3> taken, IntVec3 candidate, IntVec3? ground, out IntVec3 cell)
        {
            if (!taken.Contains(candidate) && GenGrid.InBounds(candidate, map) && GenGrid.Standable(candidate, map)
                && (ground == null || map.reachability.CanReachCells(ground.Value, candidate)))
            {
                cell = candidate;
                return true;
            }
            cell = default;
            return false;
        }

        /// <summary>
        /// The ground a citizen arriving on <paramref name="map"/> must be able to walk from: where a citizen
        /// already stands, or, for the first of a band, a cell of the largest piece of open ground (standable
        /// cells joined edge to edge). Null on a map with no standable cell.
        /// <para/>
        /// <b>Why.</b> A map can be broken into sealed rock pockets. On seed 2024 (tile 284, 46 pockets) the
        /// band was stood beside the map-gen ruins, in a pocket of 2840 cells, where no compound fits, while
        /// everything it planned went to the largest. Every planner now keeps to ground the band can walk to
        /// (<see cref="Building.SettlementReach"/>), so the band has to start where there is room to build.
        /// A newcomer joins whoever is already there, so a band is never split across pockets.
        /// </summary>
        private IntVec3? GroundToJoin(Map.Map map)
        {
            for (int i = 0; i < citizens.Count; i++)
            {
                if (citizens[i].Spawned && citizens[i].Map == map) return citizens[i].Position;
            }
            return LargestOpenGround(map);
        }

        /// <summary>A cell of the largest piece of open ground on <paramref name="map"/> (standable cells joined
        /// edge to edge), where the first of a band is stood; null on a map with no standable cell. Public so
        /// wildlife born with the map is put where the band will be able to walk to it.</summary>
        public static IntVec3? LargestOpenGround(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int sizeX = map.Size.x;
            var seen = new bool[sizeX * map.Size.z];
            var queue = new Queue<IntVec3>();
            IntVec3? best = null;
            int bestSize = 0;
            foreach (IntVec3 start in map.AllCells)
            {
                if (seen[start.z * sizeX + start.x] || !GenGrid.Standable(start, map)) continue;
                seen[start.z * sizeX + start.x] = true;
                queue.Enqueue(start);
                int size = 0;
                while (queue.Count > 0)
                {
                    IntVec3 c = queue.Dequeue();
                    size++;
                    for (int d = 0; d < 4; d++)
                    {
                        IntVec3 n = c + GenAdj.CardinalDirections[d];
                        if (!GenGrid.InBounds(n, map) || seen[n.z * sizeX + n.x] || !GenGrid.Standable(n, map)) continue;
                        seen[n.z * sizeX + n.x] = true;
                        queue.Enqueue(n);
                    }
                }
                if (size > bestSize)
                {
                    bestSize = size;
                    best = start;
                }
            }
            return best;
        }

        private static IntVec3 SettlementAnchor(Map.Map map)
        {
            IReadOnlyList<Thing> built = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial);
            if (built.Count == 0) return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);

            int sumX = 0, sumZ = 0;
            for (int i = 0; i < built.Count; i++)
            {
                sumX += built[i].Position.x;
                sumZ += built[i].Position.z;
            }
            return new IntVec3(sumX / built.Count, 0, sumZ / built.Count);
        }

        // ---- Scribe ----

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Values.Look(ref name, "name", "");
            Scribe_Values.Look(ref foundingTick, "foundingTick", 0);
            Scribe_Values.Look(ref foundingProvisioned, "foundingProvisioned", false);
            Scribe_Values.Look(ref statisticalPopulation, "statisticalPopulation", 0);

            // Citizens are split for save purposes by spawn state rather than written as one list. An
            // unspawned citizen has nothing else that owns it, so it is deep-saved here exactly as before. A
            // citizen currently spawned on this settlement's own interiorMap is owned by that map's own Thing
            // list instead (Map.ExposeData deep-saves everything in listerThings, pawns included) — deep-
            // saving it a second time here would write two independent copies of the same citizen and
            // reconstruct two separate Pawn objects sharing one ThingID on load, which is exactly the
            // duplication a spawned citizen must never suffer. A spawned citizen is therefore written here
            // only as a reference to the one real copy interiorMap already owns, and is merged back into
            // Citizens once that reference resolves (ResolvingCrossRefs) — by which point LoadingVars has
            // already run for the *entire* save (interiorMap's own deep list included, wherever in the
            // document it sits), so the one real Pawn instance both sides point at already exists.
            // "Owned by something else" is the real test, and being spawned is only the common case of it: a
            // citizen who has just died is neither spawned nor gone from the roster yet (PruneDeadCitizens
            // runs on the rare sync, not at the moment of death), but their body is already inside a
            // Things.Corpse that the map's own Thing list deep-saves — so deep-saving them here as well
            // would reconstruct the same citizen twice on load, the exact duplication the comment above
            // exists to prevent. They are simply left out: the next sync would drop them from the roster
            // anyway, and the one real copy of them lives on in the corpse.
            List<Pawn>? unspawned = Scribe.mode == LoadSaveMode.Saving
                ? citizens.Where(p => !p.Spawned && p.corpse == null).ToList()
                : citizens;
            Scribe_Collections.Look(ref unspawned, "citizens", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars) citizens = unspawned ?? new List<Pawn>();

            // The town's count (backlog 104). The dead left out just above would come back missing from the roster
            // and uncounted, so the ledger is written with them already counted as dead.
            int unsavedDead = Scribe.mode == LoadSaveMode.Saving ? citizens.Count(p => p.Dead && !p.Spawned && p.corpse != null) : 0;
            if (Scribe.EnterNode("populationLedger"))
            {
                try { ledger.Expose(unsavedDead); } finally { Scribe.ExitNode(); }
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                ledgerFromOldSave = true;
            }

            List<Pawn>? spawnedCitizens = Scribe.mode == LoadSaveMode.Saving ? citizens.Where(p => p.Spawned).ToList() : null;
            Scribe_Collections.Look(ref spawnedCitizens, "spawnedCitizens", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && spawnedCitizens != null)
            {
                citizens.AddRange(spawnedCitizens.Where(p => p != null));
            }
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && ledgerFromOldSave)
            {
                // A save from before the count: whoever is on the roster now is where it starts.
                ledger.StartFrom(citizens.Count(p => !p.Dead));
                ledgerFromOldSave = false;
            }

            Dictionary<ThingDef, int>? storeDict = new Dictionary<ThingDef, int>(stores);
            Scribe_Collections.Look(ref storeDict, "stores", LookMode.Def, LookMode.Value);
            stores.Clear();
            if (storeDict != null)
            {
                foreach (KeyValuePair<ThingDef, int> kv in storeDict) stores[kv.Key] = kv.Value;
            }

            // Same shape as stores, one line above: a bare def→count ledger, LookMode.Def/LookMode.Value.
            Dictionary<ThingDef, int>? structureDict = new Dictionary<ThingDef, int>(structures);
            Scribe_Collections.Look(ref structureDict, "structures", LookMode.Def, LookMode.Value);
            structures.Clear();
            if (structureDict != null)
            {
                foreach (KeyValuePair<ThingDef, int> kv in structureDict) structures[kv.Key] = kv.Value;
            }

            // Null when this settlement has never been entered (EnterMap's own doc) — Scribe_Deep.Look
            // writes/reads a null element in that case rather than paying to save or load a map at all.
            Map.Map? m = interiorMap;
            Scribe_Deep.Look(ref m, "interiorMap");
            interiorMap = m;
        }
    }
}
