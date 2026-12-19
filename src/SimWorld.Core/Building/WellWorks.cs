using System;
using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>The town's water (<c>Buildings_Water.xml</c>), bound in its own <c>[DefOf]</c> class (CLAUDE.md).</summary>
    [DefOf]
    public static class WellDefOf
    {
        public static ThingDef Well = null!;
        public static ThingDef WaterPump = null!;
    }

    /// <summary>
    /// Tuning for <see cref="WellWorks"/> and <see cref="WellWater"/>. RimWorld has no wells, so every figure is this
    /// port's own, argued from practice and pinned by behaviour rather than as a literal (CLAUDE.md).
    /// </summary>
    public static class WellTuning
    {
        /// <summary>How often the town looks at its water: the construction initiative's rare tick.</summary>
        public const int IntervalTicks = ConstructionInitiativeTuning.IntervalTicks;

        /// <summary>
        /// Open water this near the town's door, in cells, and the town draws its water there and digs no well:
        /// about a short walk with a full pail. Past it, carrying water every day for every household is the
        /// labour a village dug a well to save.
        /// </summary>
        public const float OpenWaterNearCells = 30f;

        /// <summary>One more well for every this many citizens: a town of a few hundred kept several.</summary>
        public const int CitizensPerWell = 40;

        /// <summary>Two of the town's wells are at least this far apart, so each serves its own end of the street.</summary>
        public const float WellSpacingCells = 14f;

        /// <summary>
        /// Channel a well feeds, in cells: eight. A sweep (shaduf) or a windlass lifts a few thousand litres a day,
        /// which waters a garden-sized patch, not a field system; a river channel runs <see cref="Farming.IrrigationTuning.MaxRun"/>.
        /// </summary>
        public const int WellRun = 8;

        /// <summary>Channel a pump feeds: it lifts more for the same labour.</summary>
        public const int PumpRun = 14;

        /// <summary>A fire within this many cells of a well, a pump or open water is fought with buckets as well as
        /// beaters: the bucket line a village turned out for a fire.</summary>
        public const float BucketReachCells = 15f;

        /// <summary>
        /// Fire size taken off by one blow with water to hand, against a beater's
        /// <see cref="AI.JobDriver_BeatFire.FireSizeReductionPerBeat"/>: a pail thrown on the flames does more than a
        /// wet sack swung at them. Unsourced; pinned as "with water to hand a fire is out sooner".
        /// </summary>
        public const float FireSizeReductionWithWater = 0.35f;
    }

    /// <summary>
    /// Translation: <b>wells</b> (works lane). RimWorld has no water to fetch; a colony drinks nothing and fights fire
    /// with beaters alone. simWorld's town is one place through eight ages, and where it stands matters.
    /// <para/>
    /// <b>Real-world blueprint.</b> A village with no river or spring near dug a well, from the first farming villages
    /// on, and later fitted a pump over it. It drew from it for drinking, cooking and washing (no thirst need is
    /// modelled here, so none of those is claimed), watered a garden from it with a sweep or a windlass, and fought a
    /// fire from it with a line of buckets.
    /// <para/>
    /// <b>What it does.</b> Once Villages is known, a town with no open water within
    /// <see cref="WellTuning.OpenWaterNearCells"/> of its door digs a well, and one more for every
    /// <see cref="WellTuning.CitizensPerWell"/> citizens (<see cref="WellsWanted"/>). It stands in the middle of the
    /// street at the mouth of an alley between two house plots, as a village well stood in the street or the square
    /// (<see cref="TryFindSite"/>). Once UrbanSanitation is known each well is fitted with a pump, one at a time, in
    /// place. What a well is for is <see cref="WellWater"/>'s: it starts irrigation channels, a short run of them, and
    /// it puts water to hand for anyone beating out a fire near it.
    /// <para/>
    /// <b>No state of its own.</b> Wells and pumps are buildings, saved with the map; the need is read off the map on
    /// every pass.
    /// </summary>
    public static class WellWorks
    {
        /// <summary>Called on every tick by the game loop; does its work on the rare tick.</summary>
        public static void Tick()
        {
            if (Find.TickManager.TicksGame % WellTuning.IntervalTicks != 0) return;
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            foreach (Settlement settlement in world.Settlements)
            {
                Map.Map? map = settlement.InteriorMap;
                if (map != null) Run(settlement, map);
            }
        }

        /// <summary>Whether <paramref name="def"/> is the town's water: a well or a pump.</summary>
        public static bool IsWaterSource(ThingDef? def) =>
            def != null && (ReferenceEquals(def, WellDefOf.Well) || ReferenceEquals(def, WellDefOf.WaterPump));

        /// <summary>The form a new well is built in: the pump once it is known.</summary>
        public static ThingDef NewestForm() => WellDefOf.WaterPump.IsResearchFinished ? WellDefOf.WaterPump : WellDefOf.Well;

        /// <summary>Whether open water lies within <paramref name="radius"/> of <paramref name="cell"/>.</summary>
        public static bool OpenWaterNear(Map.Map map, IntVec3 cell, float radius)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, radius, true))
            {
                if (GenGrid.InBounds(c, map) && map.terrainGrid.TerrainAt(c).IsWater) return true;
            }
            return false;
        }

        /// <summary>
        /// How many wells the town on <paramref name="map"/> wants: none before Villages, none with open water near its
        /// door, otherwise one and one more for every <see cref="WellTuning.CitizensPerWell"/> citizens past the first.
        /// </summary>
        public static int WellsWanted(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            int citizens = settlement.Citizens.Count;
            if (citizens == 0 || !WellDefOf.Well.IsResearchFinished) return 0;
            if (OpenWaterNear(map, TownSiting.Origin(map), WellTuning.OpenWaterNearCells)) return 0;
            return 1 + (citizens - 1) / WellTuning.CitizensPerWell;
        }

        /// <summary>The wells and pumps on <paramref name="map"/>, standing or planned, with where each stands.</summary>
        public static List<IntVec3> WellsOn(Map.Map map)
        {
            var cells = new List<IntVec3>();
            AddStanding(map, WellDefOf.Well, cells);
            AddStanding(map, WellDefOf.WaterPump, cells);
            AddSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint), cells);
            AddSites(map, map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame), cells);
            return cells;
        }

        private static void AddStanding(Map.Map map, ThingDef def, List<IntVec3> into)
        {
            IReadOnlyList<Thing> built = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < built.Count; i++)
            {
                if (built[i].Spawned) into.Add(built[i].Position);
            }
        }

        private static void AddSites(Map.Map map, IReadOnlyList<Thing> sites, List<IntVec3> into)
        {
            for (int i = 0; i < sites.Count; i++)
            {
                ThingDef? form = sites[i] switch { Blueprint bp => bp.EntityToBuild, Frame fr => fr.EntityToBuild, _ => null };
                // A pump being fitted over a well is the same well.
                if (IsWaterSource(form) && !IsWaterSource(GenConstruct.ThingToReplace(sites[i])?.def)) into.Add(sites[i].Position);
            }
        }

        /// <summary>One pass: dig the wells the town is short of, and fit a pump over one well once pumps are known.
        /// Returns how many sites it planned.</summary>
        public static int Run(Settlement settlement, Map.Map map)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (settlement.faction != null && !settlement.faction.def.isPlayer) return 0;
            int planned = 0;
            List<IntVec3> wells = WellsOn(map);
            int wanted = WellsWanted(settlement, map);
            ThingDef form = NewestForm();
            while (wells.Count < wanted)
            {
                if (!TryFindSite(map, form, wells, out IntVec3 cell)) break;
                ThingDef? blueprintDef = GenConstruct.BlueprintDefFor(form);
                if (blueprintDef == null) break;
                var blueprint = (Blueprint)ThingMaker.MakeThing(blueprintDef);
                blueprint.stuffToUse = Crafting.GenStuff.AffordableStuffFor(map, form);
                GenSpawn.Spawn(blueprint, cell, map);
                wells.Add(cell);
                planned++;
            }
            if (ReferenceEquals(form, WellDefOf.WaterPump) && TryFitPump(map)) planned++;
            return planned;
        }

        /// <summary>Plans a pump over one standing well, when none is being fitted already and the town holds its
        /// material to spare (<see cref="StructureRenewal.ReserveHolds"/>).</summary>
        private static bool TryFitPump(Map.Map map)
        {
            ThingDef pump = WellDefOf.WaterPump;
            var sites = new List<Thing>(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            sites.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));
            for (int i = 0; i < sites.Count; i++)
            {
                if (IsWaterSource(GenConstruct.ThingToReplace(sites[i])?.def)) return false;
            }
            IReadOnlyList<Thing> wells = map.listerThings.ThingsOfDef(WellDefOf.Well);
            for (int i = 0; i < wells.Count; i++)
            {
                Thing well = wells[i];
                if (!well.Spawned || well.Faction == null) continue;
                ThingDef? stuff = StructureRenewal.BestStuff(map, pump);
                if (stuff == null || !StructureRenewal.ReserveHolds(map, pump.CostListAdjusted(stuff))) return false;
                return GenConstruct.PlaceReplacement(pump, stuff, well.Position, map) != null;
            }
            return false;
        }

        /// <summary>
        /// Where the next well goes: in the middle of the first street, at the mouth of an alley between two house
        /// plots, nearest the door first and no nearer another well than <see cref="WellTuning.WellSpacingCells"/>.
        /// The street is three cells wide, so a well on its middle row leaves a way past on either side and blocks
        /// neither the alley nor a house door. Without a compound, the open site nearest the middle of the map
        /// (<see cref="TownSiting"/>).
        /// </summary>
        public static bool TryFindSite(Map.Map map, ThingDef form, IReadOnlyList<IntVec3> wells, out IntVec3 cell)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            SettlementCompound? compound = map.settlementCompound;
            IntVec3? band = SettlementReach.BandCell(map);
            if (compound == null)
            {
                bool found = TownSiting.TryFindSite(map, form, TownSiting.Origin(map), out TownSiting.Site site, r => FarFromWells(r.Cells, wells));
                cell = found ? site.Cell : default;
                return found;
            }

            IntVec3 door = compound.DoorCell;
            CellRect yard = compound.WorkYard, footprint = compound.Footprint;
            var candidates = new List<IntVec3>();
            foreach ((CellRect plot, Rot4 rot) in compound.DwellingPlots(int.MaxValue, map.Size))
            {
                if (rot != Rot4.North) continue; // one row of plots names every alley
                foreach (int x in new[] { plot.minX - 1, plot.maxX + 1 })
                {
                    var c = new IntVec3(x, 0, compound.StreetZ);
                    if (x >= yard.minX - 1 && x <= yard.maxX + 1) continue;      // the benches are worked from the street there
                    if (x >= footprint.minX && x <= footprint.maxX) continue;   // the compound's own ground
                    if (!candidates.Contains(c)) candidates.Add(c);
                }
            }
            candidates.Sort((a, b) =>
            {
                int da = Math.Abs(a.x - door.x), db = Math.Abs(b.x - door.x);
                return da != db ? da.CompareTo(db) : a.x.CompareTo(b.x);
            });
            for (int i = 0; i < candidates.Count; i++)
            {
                IntVec3 c = candidates[i];
                if (!GenGrid.InBounds(c, map)) continue;
                if (!FarFromWells(new[] { c }, wells)) continue;
                if (!GenConstruct.CanPlaceBlueprintAt(form, c, map, out _)) continue;
                if (!SettlementReach.CanReach(map, band, c)) continue;
                if (SettlementConstructionInitiative.WouldCutOffGround(map, form, c)) continue;
                cell = c;
                return true;
            }
            cell = default;
            return false;
        }

        private static bool FarFromWells(IEnumerable<IntVec3> cells, IReadOnlyList<IntVec3> wells)
        {
            float min = WellTuning.WellSpacingCells * WellTuning.WellSpacingCells;
            foreach (IntVec3 c in cells)
            {
                for (int i = 0; i < wells.Count; i++)
                {
                    if ((c - wells[i]).LengthHorizontalSquared < min) return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// What a well is for (<see cref="WellWorks"/>): a source for irrigation channels, a short run of them, and water to
    /// hand for a fire fought near it. Open water does both too, as it always did for channels.
    /// </summary>
    public static class WellWater
    {
        /// <summary>The finished wells and pumps on <paramref name="map"/>.</summary>
        public static IEnumerable<Thing> SourcesOn(Map.Map map)
        {
            IReadOnlyList<Thing> wells = map.listerThings.ThingsOfDef(WellDefOf.Well);
            for (int i = 0; i < wells.Count; i++) if (wells[i].Spawned) yield return wells[i];
            IReadOnlyList<Thing> pumps = map.listerThings.ThingsOfDef(WellDefOf.WaterPump);
            for (int i = 0; i < pumps.Count; i++) if (pumps[i].Spawned) yield return pumps[i];
        }

        /// <summary>The run a channel cell beside a finished well or pump starts at, counted toward
        /// <see cref="Farming.IrrigationTuning.MaxRun"/> so the channel carries water only <see cref="WellTuning.WellRun"/>
        /// (a pump <see cref="WellTuning.PumpRun"/>) cells; 0 when no well is beside it. The lowest, for the best source.</summary>
        public static int RunStartBesideWell(Map.Map map, IntVec3 cell)
        {
            int best = 0;
            for (int i = 0; i < GenAdj.CardinalDirections.Length; i++)
            {
                IntVec3 n = cell + GenAdj.CardinalDirections[i];
                if (!GenGrid.InBounds(n, map)) continue;
                Thing? source = map.edificeGrid[n];
                if (source == null || !WellWorks.IsWaterSource(source.def)) continue;
                int run = ReferenceEquals(source.def, WellDefOf.WaterPump) ? WellTuning.PumpRun : WellTuning.WellRun;
                int start = Math.Max(1, Farming.IrrigationTuning.MaxRun - run + 1);
                if (best == 0 || start < best) best = start;
            }
            return best;
        }

        /// <summary>The cells beside a finished well or pump, where a new channel can start.</summary>
        public static IEnumerable<IntVec3> CellsBesideWells(Map.Map map)
        {
            foreach (Thing source in SourcesOn(map))
            {
                for (int k = 0; k < GenAdj.CardinalDirections.Length; k++) yield return source.Position + GenAdj.CardinalDirections[k];
            }
        }

        /// <summary>Whether water is to hand for fighting a fire at <paramref name="cell"/>: a finished well or pump, or
        /// open water, within <see cref="WellTuning.BucketReachCells"/>.</summary>
        public static bool ToHand(Map.Map map, IntVec3 cell)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            float reachSquared = WellTuning.BucketReachCells * WellTuning.BucketReachCells;
            foreach (Thing source in SourcesOn(map))
            {
                if ((source.Position - cell).LengthHorizontalSquared <= reachSquared) return true;
            }
            return WellWorks.OpenWaterNear(map, cell, WellTuning.BucketReachCells);
        }
    }
}
