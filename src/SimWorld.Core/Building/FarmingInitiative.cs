using System;
using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// Tuning for <see cref="FarmingInitiative"/>. RimWorld has nothing to port here — its player drags out
    /// every growing zone by hand and decides how big it needs to be — so every figure is this port's own,
    /// documented at its declaration and pinned by behaviour (a bigger settlement wants a bigger field; a
    /// field big enough that the harvest outruns the mouths) rather than trusted as a literal, per CLAUDE.md.
    /// </summary>
    public static class FarmingTuning
    {
        /// <summary>Self-gate cadence, the same rare bucket every other initiative in this codebase uses. A
        /// field is not urgent on any one tick; it is urgent that it exists before the wild food runs out.</summary>
        public const int IntervalTicks = GenTicks.TickRareInterval;

        /// <summary>
        /// Cells added to the field per gated pass. A settlement grows its field over many ticks rather than
        /// painting the whole thing at once — the same shape <c>Economy.SettlementStockInitiative</c>'s
        /// granary and <see cref="SettlementConstructionInitiative"/>'s blueprints both use, and for the same
        /// reason: work has to keep up with the plan or the plan is a list of things nobody is doing.
        /// </summary>
        public const int MaxCellsPerPass = 60;

        /// <summary>
        /// Days of food a settlement holds before it stops sowing its food field: a year
        /// (<see cref="GenDate.DaysPerYear"/>). RimWorld's player turns sowing off a zone
        /// (<c>Zone_Growing.allowSow</c>) when the freezer is full; there is no player here, so the settlement
        /// does it, the way <c>Farming.CropDemandFields</c> already stops sowing a field nobody needs. A year
        /// because a harvest has to carry a settlement through its winter, and a stock that is never drawn on
        /// past that is a pile, not a larder. Unsourced (RimWorld has no figure: the player decides); pinned
        /// by <c>FarmingInitiativeTests</c> as "a full store stops sowing and an emptied one starts it again".
        /// </summary>
        public const int DaysOfFoodStored = GenDate.DaysPerYear;

        /// <summary>
        /// The lean month a town keeps in hand over what carries it to its next harvest: a twelfth
        /// (<see cref="GenDate.DaysPerTwelfth"/>), the hungry gap of late spring that a real farming household
        /// stored against (the old grain gone, the new not yet in). The sowing stop reads the store as full at
        /// <see cref="FarmingInitiative.DaysOfFoodWantedNow"/>: the days to the first harvest after the next
        /// season nothing grows in, plus this, never more than <see cref="DaysOfFoodStored"/>. Unsourced as a
        /// figure; pinned by <c>FarmingStoreTargetTests</c> as "more before a winter than in a land with none,
        /// never more than a year".
        /// </summary>
        public const int LeanMonthDays = GenDate.DaysPerTwelfth;

        /// <summary>
        /// Margin on the field size, over the arithmetic that says exactly how many cells feed the mouths.
        /// <see cref="Plant.TickLong"/> grows a crop at fertility × light × temperature, and every one of
        /// those is below 1 for most of a real day on real ground, so a field sized at exactly the
        /// break-even figure grows slower than that figure assumed and the settlement starves while standing
        /// in its own crop. Also covers what the harvest loses to
        /// <c>Director.DifficultyUtility.CropYieldFactor</c> and to a plant cut before it was ripe.
        /// <para/>No longer what the food field is sized by: <see cref="FarmingInitiative.FieldCellsWantedFor"/> now
        /// counts the light, the soil and the seasons outright and sows <see cref="NormalSurplus"/> over them. Kept as
        /// the off-map towns' yield ratio (<c>Economy.SettlementSubsistenceTuning.YieldRatio</c>) and the founding
        /// test's growing-season need (<c>Sim.Game.FoundingGrowingDaysNeeded</c>), which read it as "a field
        /// yields this many times its nominal break-even", the same figure on ordinary soil.
        /// </summary>
        public const float FieldSizeMargin = 3f;

        /// <summary>
        /// How much more than the town eats its field is sown to bring in, in an ordinary year, once the
        /// ground, the light and the seasons it actually grows under are counted
        /// (<see cref="FarmingInitiative.RealisedGrowthShare(Map.Map, ThingDef)"/>): half again.
        /// <para/>
        /// <b>Real-life analogue.</b> William Allan's "normal surplus" (<i>The African Husbandman</i>, 1965):
        /// subsistence cultivators everywhere planted more than an average year needs, because the bad year comes
        /// and a field sown for exactly the mouths starves them in it. A drought that takes a third to a half of
        /// the crop then still leaves a field of this size near what the town eats, and the store carries the rest.
        /// <para/>
        /// It replaces <see cref="FieldSizeMargin"/> as the field's multiplier, because that margin was over the
        /// crop's growth on perfect ground in full sun, and every bit of it went to what the light and the soil
        /// take: a plant grows by day only (about half the rate), so on ordinary soil the old field brought in
        /// half again over the mouths, and on gravel (fertility 0.7) barely what they ate. Measured on seed 99,
        /// builder, a hot dry gravel plain: the field brought in about 44 nutrition a day against 41.6 eaten, the
        /// store never rose above five days, and the first drought emptied it for the rest of the run. On
        /// ordinary soil in a land that grows all year this gives the field the old margin gave; on poorer
        /// ground or a shorter season it gives the field the ground actually needs. Unsourced as a figure; pinned
        /// by <c>FarmingNormalSurplusTests</c> as "the field out-grows the mouths by about this much whatever the
        /// soil", never as the literal.
        /// </summary>
        public const float NormalSurplus = 1.5f;

        /// <summary>
        /// The most a short growing period may enlarge the field: the field is divided by the share of the year
        /// the tile grows in (<see cref="FarmingInitiative.YearTemperatureShare"/>; before it,
        /// <see cref="FarmingInitiative.GrowingShareOfYear(Map.Map)"/>), and that share is floored at one over this, so a tile that grows for a twelfth or none does not
        /// want an unbounded field. Unsourced (a RimWorld player sizes fields by eye); pinned by
        /// <c>FarmingSeasonTests</c> as "a shorter growing period wants a bigger field, and not an unbounded one".
        /// </summary>
        public const float MaxColdFieldFactor = 3f;

        /// <summary>
        /// Passes of <see cref="IntervalTicks"/> between two looks at whether the food field must give ground to a
        /// crop field that has none (<see cref="FarmingInitiative.YieldGroundToOtherCrops"/>): ten, a few times a
        /// day. A woodlot or a cotton plot is not urgent by the hour, and the look reads each crop's demand again.
        /// </summary>
        public const int YieldGroundEveryPasses = 10;

        /// <summary>
        /// The share of the food field's <see cref="NormalSurplus"/> margin it may give to the other crop fields: half.
        /// The food field never gives below its break-even ground plus half that margin, and gives nothing while the
        /// town is short of food. Without the floor, a Classical town's wood want on builder seed 99 took the food
        /// field from 1,204 cells to 611 in a hundred days and starved the town. Not sourced: a village kept its
        /// woodlot and its flax out of the grain's spare, never out of the bread; tests pin "some, never the
        /// break-even", not the half.
        /// </summary>
        public const float SurplusShareToOtherCrops = 0.5f;

        /// <summary>
        /// How far past its own size an edict that breaks ground (<c>EdictDef.fieldSizeFactor</c>) breaks it by
        /// the time it lapses, as a multiple of that size (see <c>FarmingInitiative.EdictBreakAllowance</c>).
        /// Unsourced (RimWorld has no edicts): twice the edict's field, pinned by
        /// <c>BreakTheSodStandingFieldTests</c> as "sowing goes on through the edict" rather than as this number.
        /// </summary>
        public const float EdictBreakCeilingFactor = 2f;
    }

    /// <summary>
    /// Translation: <b>a settlement clears and sows its own fields</b>, because there is no player to drag a
    /// growing zone out on the map.
    ///
    /// <para/><b>The gap this closes, and it is the same one this register keeps finding.</b>
    /// <see cref="Zone_Growing"/>, <see cref="WorkGiver_GrowerSow"/>, <see cref="WorkGiver_GrowerHarvest"/>,
    /// <see cref="JobDriver_Sow"/>, <see cref="JobDriver_Harvest"/>, <see cref="Plant"/>'s whole
    /// fertility × light × temperature growth model and two crop ThingDefs were all built, all tested and all
    /// green. <b>Nothing in <c>src/</c> had ever created a <see cref="Zone_Growing"/></b> — every one in the
    /// repository was made by a test — so <c>WorkGiver_GrowerSow.PotentialWorkCellsGlobal</c> iterated an
    /// empty list in every game that has ever run and no citizen anywhere has ever sown a seed. That is
    /// exactly the shape <c>Economy.SettlementStockInitiative</c> found for the stockpile zone and
    /// <c>Crafting.StonecutterInitiative</c> found for bills: the mechanism was finished and nobody wanted
    /// anything.
    ///
    /// <para/><b>Why it matters more than it looks.</b> Wild food (<see cref="WildFoodTuning"/>) is what a
    /// band eats while it is founding a settlement; what regrows on its own is nowhere near what a town
    /// burns. Farming is the only source in this port whose output scales with how much work the settlement
    /// puts in rather than with how much wilderness happens to be nearby, so it is the thing that has to be
    /// carrying a settlement by the time the standing wild stock is gone.
    ///
    /// <para/><b>How big a field.</b> Derived, not chosen: the mouths on one side
    /// (<see cref="HuntingInitiative.NutritionWanted"/>'s own per-eater rate, so the food economy has exactly
    /// one demand figure and not three that can drift) and, on the other, what one cell of the chosen crop
    /// actually yields per day — <c>harvestYield × the harvested thing's nutrition ÷ growDays</c>, read off
    /// the content rather than restated here. A margin covers the fact that nothing on a real map grows at
    /// rate 1. See <see cref="FieldCellsWantedFor"/>.
    ///
    /// <para/><b>Which crop.</b> Whichever sowable plant content says feeds people best per cell per day and
    /// whose <see cref="PlantProperties.sowMinFertility"/> the ground can actually meet — the same "read it
    /// off the content that already says so" rule <c>StonecutterInitiative.IsStonecutting</c> follows. Ship a
    /// third crop and this finds it with no code change.
    ///
    /// <para/><b>No state of its own.</b> Everything is re-derived every gated pass from the zone standing on
    /// the map, so there is nothing here to Scribe and a loaded save resumes mid-field with no catch-up step.
    /// </summary>
    public static class FarmingInitiative
    {
        /// <summary>The label a settlement's own field carries, so a second pass finds the one it painted
        /// last time rather than starting another.</summary>
        public const string FieldLabel = "Fields";

        // -------------------------------------------------------------------------------------------
        // Entry points — the same shape every other initiative here uses.
        // -------------------------------------------------------------------------------------------

        /// <summary>Civilization-wide entry point. A silent no-op with no world running.</summary>
        public static void Tick()
        {
            SimWorld.World.World? world = Find.World;
            if (world == null) return;
            foreach (Settlement settlement in world.Settlements) TickSettlement(settlement);
        }

        /// <summary>One settlement, reading its own <see cref="Settlement.InteriorMap"/> — null (never
        /// entered) is a real, expected state and a no-op, never a triggered generation.</summary>
        public static void TickSettlement(Settlement settlement)
        {
            if (settlement == null) throw new ArgumentNullException(nameof(settlement));
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return;
            TickMap(map);
        }

        /// <summary>One map, self-gating on <see cref="FarmingTuning.IntervalTicks"/> — the single place
        /// every entry point funnels through, so the interval check has one home. Called once per map per
        /// tick from <see cref="Map.Map.MapTick"/>.</summary>
        public static void TickMap(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (Find.TickManager.TicksGame % FarmingTuning.IntervalTicks != 0) return;
            Run(map);
        }

        /// <summary>The ungated logic. Public so a test can drive one pass without arranging for the tick
        /// number to land on the interval.</summary>
        public static void Run(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));

            Settlement? settlement = HuntingInitiative.SettlementFor(map);
            // The village is laid out before any field breaks ground: a field marks home area round itself,
            // and a home area that is only a field's border has no room for the compound
            // (SettlementConstructionInitiative.EnsureCompound).
            long prof = Sim.TickProfiler.Begin();
            if (settlement != null) SettlementConstructionInitiative.EnsureCompound(settlement, map);
            Sim.TickProfiler.End("farming/EnsureCompound", prof);
            // Non-food crops (cotton for cloth, ...) keep fields of their own, each sized by its CropDemandDef.
            prof = Sim.TickProfiler.Begin();
            Farming.CropDemandFields.Run(map, settlement);
            // Where the food field already holds every cell those crops could take, it gives them the ground they
            // are short of, and they claim it at once, before the food field's own pass below can take it back.
            if (Find.TickManager.TicksGame % (FarmingTuning.IntervalTicks * FarmingTuning.YieldGroundEveryPasses) == 0
                && YieldGroundToOtherCrops(map, settlement) > 0)
            {
                Farming.CropDemandFields.Run(map, settlement);
            }
            Sim.TickProfiler.End("farming/CropDemandFields", prof);
            prof = Sim.TickProfiler.Begin();
            int wanted = FieldCellsWantedFor(settlement, map);
            Sim.TickProfiler.End("farming/FieldCellsWantedFor", prof);
            // Irrigation (once an hour): water what the channels reach, and dig more while the field is short of ground.
            prof = Sim.TickProfiler.Begin();
            Farming.IrrigationWorks.TickPass(map, settlement, wanted);
            Sim.TickProfiler.End("farming/Irrigation", prof);
            if (wanted <= 0) return;

            // An edict breaking new ground (Break the sod) sizes the field up and sows it whatever the store holds.
            float edictFactor = EdictFieldSizeFactor();
            wanted = (int)Math.Ceiling(wanted * edictFactor);

            // A store already holding what carries it to the harvest after next winter, and a lean month over
            // (DaysOfFoodWantedNow, at most a year), sows nothing more: what stands is harvested and the
            // field lies fallow until the store is drawn down. Without this the field (sized at
            // FieldSizeMargin times what the mouths burn) out-produced them every year, banked food never
            // spoils, and the ledger and the storage huts sized from it grew for as long as the game ran.
            prof = Sim.TickProfiler.Begin();
            bool full = edictFactor <= 1f && StoreIsFull(settlement, map);
            Sim.TickProfiler.End("farming/StoreIsFull", prof);
            if (full)
            {
                Zone_Growing? fallow = FieldOf(map);
                if (fallow != null) fallow.allowSow = false;
                return;
            }

            ThingDef? crop = CropFor(map);
            if (crop == null) return;

            Zone_Growing field = FieldOf(map) ?? NewField(map);

            // Re-stated every pass rather than only at creation: a crop that becomes available later (a
            // research finishing, a better one shipped in content) should take over the field the settlement
            // already has, and a field that somehow lost its crop should get one back.
            field.plantDefToGrow = crop;
            field.allowSow = true;

            if (field.CellCount < wanted)
            {
                prof = Sim.TickProfiler.Begin();
                GrowField(map, field, crop, Math.Min(wanted - field.CellCount, FarmingTuning.MaxCellsPerPass));
                Sim.TickProfiler.End("farming/GrowField", prof);
                return;
            }

            // Breaking the sod. The fourth playtest issued the edict over a field already the size it asks for
            // and fully sown: nothing to sow, the edict's work claimed every hand, and three people stood idle
            // for its ten days. Under an edict that breaks ground, new ground is broken through the edict's days,
            // paced so each of them has some (EdictBreakAllowance), and only once what is broken is sown (all but
            // a twentieth: a cell a dropped stone or a sleeper is lying on must not hold the edict up).
            int allowed = (int)(wanted * EdictBreakAllowance());
            if (edictFactor > 1f && field.CellCount < allowed && NearlyAllSown(map, field, crop))
            {
                GrowField(map, field, crop, Math.Min(allowed - field.CellCount, FarmingTuning.MaxCellsPerPass));
            }
        }

        /// <summary>
        /// Gives the other crop fields (<see cref="Farming.CropDemandDef"/>: the tree farm, cotton, comfrey) ground out
        /// of the food field when they are short of what they want and no ground of their own is left on the map. The
        /// cells nearest the food field's far edge go first. Returns how many cells the other fields can now take.
        /// <para/>
        /// <b>Why.</b> The food field grows first and wherever it can; on a map with little arable ground it takes all
        /// of it before a tree farm is wanted, and nothing ever gave any back. Measured on builder seed 99, a desert
        /// with 1,355 cells of gravel and the rest sand: sown for its normal surplus the food field held 1,205 of them
        /// by day 60, the tree farm (wanted from day 1) never had a cell, no wood was ever grown, three wooden beds
        /// waited for wood for a hundred and twenty days, and the houses they stood in never finished, so the first
        /// age's ask of roofs stalled at 15%. A real village turned a strip of its grain land into a woodlot or a flax
        /// plot when it needed one; the food field gives a few cells of its surplus the same way.
        /// <para/>
        /// Only out of the food field's surplus: never while the town is short of food, and never below
        /// <see cref="FoodFieldKeeps"/>, its break-even ground and half its margin.
        /// <para/>
        /// A cell is given only when the crop could stand there once it is (<see cref="CanSowIn"/> and the crop's own
        /// <see cref="Farming.CropDemandWorker.AllowsCell"/>, which for trees wants its eight neighbours clear): the
        /// cell leaves the food field alone when that is enough, and with its food-field neighbours when the crop wants
        /// room around it, all going back if that is still not enough. Neighbours left bare are the food field's again
        /// on its next pass. Never the field's first cell,
        /// which its growth spirals from.
        /// </summary>
        public static int YieldGroundToOtherCrops(Map.Map map, Settlement? settlement)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            Zone_Growing? food = FieldOf(map);
            if (food == null || food.CellCount <= 1) return 0;
            if (HuntingInitiative.ShortOfFood(settlement, map)) return 0;
            int spare = food.CellCount - FoodFieldKeeps(settlement, map);
            if (spare <= 0) return 0;

            var defs = new List<Farming.CropDemandDef>(DefDatabase<Farming.CropDemandDef>.AllDefsListForReading);
            defs.Sort((a, b) => string.CompareOrdinal(a.defName, b.defName));
            int given = 0;
            for (int d = 0; d < defs.Count; d++)
            {
                Farming.CropDemandDef def = defs[d];
                ThingDef crop = def.CropOn(map);
                if (crop?.plant == null || !crop.IsResearchFinished) continue;
                int wanted = def.Worker.CellsWanted(map, settlement);
                Zone_Growing? field = Farming.CropDemandFields.FieldOf(map, def.fieldLabel);
                int shortBy = wanted - (field?.CellCount ?? 0);
                if (shortBy <= 0 || AnyGroundFor(map, def)) continue;
                int now = GiveGround(map, food, def, Math.Min(shortBy, spare - given));
                given += now;
                if (given >= spare) break;
            }
            return given;
        }

        /// <summary>The cells the food field keeps whatever the other crops want: the ground that feeds the town at
        /// break-even, plus the part of its <see cref="FarmingTuning.NormalSurplus"/> margin it does not give
        /// (<see cref="FarmingTuning.SurplusShareToOtherCrops"/>).</summary>
        public static int FoodFieldKeeps(Settlement? settlement, Map.Map map)
        {
            float wanted = FieldCellsWantedFor(settlement, map);
            float surplus = FarmingTuning.NormalSurplus;
            float keepShare = (1f + (surplus - 1f) * (1f - FarmingTuning.SurplusShareToOtherCrops)) / surplus;
            return (int)Math.Ceiling(wanted * keepShare);
        }

        /// <summary>Whether any cell outside every zone would take <paramref name="def"/>'s crop now.</summary>
        private static bool AnyGroundFor(Map.Map map, Farming.CropDemandDef def)
        {
            ThingDef crop = def.CropOn(map);
            int[] ground = SowableGround(map, crop);
            for (int k = 0; k < ground.Length; k++)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(ground[k]);
                if (!CanSowIn(map, cell, crop)) continue;
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(cell))) continue;
                if (def.Worker.AllowsCell(map, cell)) return true;
            }
            return false;
        }

        private static int GiveGround(Map.Map map, Zone_Growing food, Farming.CropDemandDef def, int cells)
        {
            IntVec3 first = food.Cells[0];
            IntVec3? band = SettlementReach.BandCell(map);
            int given = 0;
            float minFertility = def.CropOn(map).plant!.sowMinFertility;
            int tries = Math.Max(16, cells * 4);
            var taken = new List<IntVec3>(9);
            // From the far edge in: the cells added last lie furthest from where the field began.
            var order = new List<IntVec3>(food.Cells);
            for (int i = order.Count - 1; i > 0 && given < cells && tries > 0; i--)
            {
                IntVec3 c = order[i];
                if (!ReferenceEquals(map.zoneManager.ZoneAt(c), food)) continue; // given already, with a neighbour
                if (!(map.terrainGrid.TerrainAt(c).fertility >= minFertility)) continue;
                tries--;

                // The cell alone first; with its food-field neighbours only for a crop that wants room around it.
                taken.Clear();
                taken.Add(c);
                if (TryGive(map, food, def, band, taken)) { given++; continue; }
                bool touchesFirst = false;
                foreach (IntVec3 n in GenAdj.CellsAdjacent8Way(c))
                {
                    if (!GenGrid.InBounds(n, map) || !ReferenceEquals(map.zoneManager.ZoneAt(n), food)) continue;
                    if (n == first) touchesFirst = true;
                    taken.Add(n);
                }
                if (touchesFirst || taken.Count == 1) continue;
                if (TryGive(map, food, def, band, taken)) given++;
            }
            return given;
        }

        /// <summary>Takes <paramref name="taken"/> out of the food field and keeps them out if the first of them
        /// would then take <paramref name="def"/>'s crop; otherwise puts them all back. Whether it kept them.</summary>
        private static bool TryGive(Map.Map map, Zone_Growing food, Farming.CropDemandDef def, IntVec3? band, List<IntVec3> taken)
        {
            IntVec3 c = taken[0];
            for (int t = 0; t < taken.Count; t++) map.zoneManager.RemoveCell(food, taken[t]);
            bool fits = CanSowIn(map, c, def.CropOn(map))
                && SettlementReach.CanReach(map, band, c)
                && !(map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(c)))
                && def.Worker.AllowsCell(map, c);
            if (fits) return true;
            for (int t = 0; t < taken.Count; t++) map.zoneManager.AddCell(food, taken[t]);
            return false;
        }

        /// <summary>
        /// How large, as a multiple of the edict's own field, an edict that breaks ground lets the field be by
        /// now: 1 when it is issued, rising evenly to <see cref="FarmingTuning.EdictBreakCeilingFactor"/> as its
        /// days run out (at once for one that stands until rescinded). A band of twenty sows a field this size in
        /// a day, so growing it all at once filled the first two days and left the rest as idle as before; spread
        /// over the edict, every day of it has new ground to sow. 1 with no such edict.
        /// </summary>
        public static float EdictBreakAllowance()
        {
            float through = 0f;
            bool any = false;
            God.GodManager god = Find.God;
            IReadOnlyList<God.EdictDef> active = god.ActiveEdicts;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].fieldSizeFactor <= 1f) continue;
                any = true;
                int? left = god.TicksUntilLapse(active[i]);
                float span = active[i].durationDays * GenDate.TicksPerDay;
                through = Math.Max(through, left == null || span <= 0f ? 1f : 1f - left.Value / span);
            }
            return any ? 1f + (FarmingTuning.EdictBreakCeilingFactor - 1f) * through : 1f;
        }

        /// <summary>Whether no more than a twentieth of <paramref name="field"/> still waits for seed.</summary>
        public static bool NearlyAllSown(Map.Map map, Zone_Growing field, ThingDef crop) =>
            CellsToSow(map, field, crop) * 20 <= field.CellCount;

        /// <summary>Cells of <paramref name="field"/> with no <paramref name="crop"/> standing in them: ground
        /// broken and waiting for seed.</summary>
        public static int CellsToSow(Map.Map map, Zone_Growing field, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            int bare = 0;
            IReadOnlyList<IntVec3> cells = field.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cells[i]);
                bool sown = false;
                for (int t = 0; t < here.Count && !sown; t++) sown = ReferenceEquals(here[t].def, crop);
                if (!sown) bare++;
            }
            return bare;
        }

        /// <summary>
        /// What an edict that breaks ground (<c>EdictDef.fieldSizeFactor</c> above 1) has its people doing in the
        /// fields of <paramref name="map"/> now, in words, or why it cannot: no crop this ground grows, a season
        /// too cold for anything sown to grow, ground waiting for seed, or every cell sown and more being broken.
        /// Read by the edict's line in the god view, so an edict that has put nobody in a field says why.
        /// </summary>
        public static string FieldWorkReport(Map.Map map) => FieldWorkReport(map, Weather.MapClimate.TryResolve(map));

        internal static string FieldWorkReport(Map.Map map, Weather.MapClimate? climate)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef? crop = CropFor(map);
            if (crop == null) return "Nothing that can be sown grows on this ground, so there are no fields to work.";

            if (climate != null && !GrowingSeasonNow(climate))
            {
                return "It is out of the growing season here: what is sown now will not grow until the weather warms.";
            }

            Zone_Growing? field = FieldOf(map);
            int toSow = field == null ? 0 : CellsToSow(map, field, crop);
            if (field != null && !NearlyAllSown(map, field, crop)) return toSow + (toSow == 1 ? " cell" : " cells") + " of broken ground waiting to be sown with " + crop.label + ".";
            int wanted = (int)Math.Ceiling(FieldCellsWantedFor(HuntingInitiative.SettlementFor(map), map) * EdictFieldSizeFactor());
            if (field != null && field.CellCount >= wanted * FarmingTuning.EdictBreakCeilingFactor)
            {
                return "All " + field.CellCount + " cells of field are sown, as far as this edict breaks ground; the next work in them is the harvest.";
            }
            return "Every field is sown; more ground is broken as the edict goes on.";
        }

        /// <summary>Whether this twelfth's mean temperature is one things grow in
        /// (<see cref="Weather.TwelfthUtility.GrowingTwelfths"/>'s test, for now).</summary>
        public static bool GrowingSeasonNow(Weather.MapClimate climate)
        {
            if (climate == null) throw new ArgumentNullException(nameof(climate));
            int twelfth = (int)(Find.TickManager.TicksAbs / GenDate.TicksPerTwelfth % GenDate.TwelfthsPerYear);
            float mean = Weather.TwelfthUtility.AverageTemperatureForTwelfth(climate, twelfth);
            return mean >= Weather.TwelfthUtility.GrowingPeriodMinTemperature && mean <= Weather.TwelfthUtility.GrowingPeriodMaxTemperature;
        }

        // -------------------------------------------------------------------------------------------
        // How big, and of what.
        // -------------------------------------------------------------------------------------------

        /// <summary>The largest <see cref="God.EdictDef.fieldSizeFactor"/> among the edicts in force; 1 with none.</summary>
        public static float EdictFieldSizeFactor()
        {
            float factor = 1f;
            IReadOnlyList<God.EdictDef> active = Find.God.ActiveEdicts;
            for (int i = 0; i < active.Count; i++) factor = Math.Max(factor, active[i].fieldSizeFactor);
            return factor;
        }

        /// <summary>
        /// Cells of field this settlement wants: enough that what a cell of the crop really yields a day, on this
        /// ground, in this light and these seasons (<see cref="RealisedGrowthShare"/>), covers what its eaters burn
        /// per day, times <see cref="FarmingTuning.NormalSurplus"/>. Zero when there
        /// is nobody to feed or no crop worth sowing — a settlement with no mouths does not farm.
        /// </summary>
        public static int FieldCellsWantedFor(Settlement? settlement, Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));

            ThingDef? crop = CropFor(map);
            if (crop == null) return 0;

            float perCellPerDay = NutritionPerCellPerDay(crop);
            if (perCellPerDay <= 0f) return 0;

            // The one demand figure the whole food economy shares (hunting's gate reads the same per-eater
            // rate), divided back out of "days wanted in hand" into "burned per day".
            float wantedInHand = HuntingInitiative.NutritionWanted(settlement, map);
            if (wantedInHand <= 0f) return 0;
            float burnedPerDay = wantedInHand / HuntingTuning.DaysOfFoodWanted;

            // What a cell really brings in a day, the year round: the crop's rate on perfect ground in full sun,
            // times the share of that its ground, its daylight and its seasons allow (RealisedGrowthShare).
            float realisedPerCellPerDay = perCellPerDay * RealisedGrowthShare(map, crop);
            if (realisedPerCellPerDay <= 0f) return 0;
            int breakEven = (int)Math.Ceiling(burnedPerDay / realisedPerCellPerDay);
            // The era's path can keep more ground under the plough, or less (EraPathDef.fieldSizeFactor).
            return (int)Math.Ceiling(breakEven * FarmingTuning.NormalSurplus * Find.God.EraPaths.FieldSizeFactor);
        }

        /// <summary>
        /// The share of <paramref name="crop"/>'s growth on perfect ground in full sun that its field on
        /// <paramref name="map"/> really makes, averaged over the year: the field's mean fertility
        /// (<see cref="HarvestCalendar.FieldFertility"/>) × the day's light averaged over twenty-four hours
        /// (<see cref="HarvestCalendar.MeanDaylight"/>; a plant grows by day only) × the temperature factor
        /// averaged over the twelve twelfths at their seasonal means (<see cref="YearTemperatureShare"/>). The
        /// same product <see cref="Plant.TickLong"/> grows by and <see cref="HarvestCalendar"/> forecasts with, so
        /// the field is sized by the growth the harvest will actually see. Weather (a drought, a heat wave) is
        /// left out: it is what <see cref="FarmingTuning.NormalSurplus"/> is there for.
        /// </summary>
        public static float RealisedGrowthShare(Map.Map map, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (crop == null) throw new ArgumentNullException(nameof(crop));
            return HarvestCalendar.FieldFertility(map, crop) * HarvestCalendar.MeanDaylight
                * YearTemperatureShare(Weather.MapClimate.TryResolve(map));
        }

        /// <summary>
        /// The temperature growth factor (<see cref="PlantUtility.GrowthRateFactor_Temperature"/>) averaged over the
        /// year's twelfths at their seasonal means, floored at 1 / <see cref="FarmingTuning.MaxColdFieldFactor"/> as
        /// <see cref="GrowingShareOfYear(Weather.MapClimate)"/> is, so a tile that barely grows does not want an
        /// unbounded field. 1 with no climate (no world tile). Where <see cref="GrowingShareOfYear(Weather.MapClimate)"/>
        /// counts a twelfth as growing or not, this counts how fast: a cool spring grows, slowly.
        /// </summary>
        public static float YearTemperatureShare(Weather.MapClimate? climate)
        {
            if (climate == null) return 1f;
            float sum = 0f;
            for (int t = 0; t < GenDate.TwelfthsPerYear; t++)
            {
                sum += PlantUtility.GrowthRateFactor_Temperature(Weather.TwelfthUtility.AverageTemperatureForTwelfth(climate, t));
            }
            return Math.Max(sum / GenDate.TwelfthsPerYear, 1f / FarmingTuning.MaxColdFieldFactor);
        }

        /// <summary>
        /// The share of the year a crop grows in on this map's tile: its growing twelfths
        /// (<see cref="Weather.TwelfthUtility.GrowingTwelfths"/>, the growing period RimWorld's world inspector
        /// shows a player before settling) over the twelve, floored at 1 / <see cref="FarmingTuning.MaxColdFieldFactor"/>.
        /// 1 on a map with no climate (no world tile), so the field is then sized exactly as before.
        ///
        /// <para/><b>Why.</b> <see cref="FarmingTuning.FieldSizeMargin"/> sizes the field to out-grow the mouths
        /// while it grows, and a field only grows in its growing period. The winter has to be eaten out of what
        /// the summer put by, so a tile that grows for half the year has to grow twice what it eats while it
        /// can. Measured on the 60-day bench, band 40 seed 201: the store was empty on day 40,
        /// about two weeks before the second crop, sown into autumn, ripened. A RimWorld player on such a tile
        /// sows for the winter. Read once per pass from the tile's climate, not from today's weather, so a
        /// cold snap or a heat wave does not repaint the field.
        /// </summary>
        public static float GrowingShareOfYear(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            return GrowingShareOfYear(Weather.MapClimate.TryResolve(map));
        }

        /// <summary><see cref="GrowingShareOfYear(Map.Map)"/> for a climate (null: none).</summary>
        public static float GrowingShareOfYear(Weather.MapClimate? climate)
        {
            if (climate == null) return 1f;
            float share = (float)Weather.TwelfthUtility.GrowingTwelfths(climate) / GenDate.TwelfthsPerYear;
            return Math.Max(share, 1f / FarmingTuning.MaxColdFieldFactor);
        }

        /// <summary>
        /// Whether the food the settlement holds — on its map and in its ledger
        /// (<see cref="HuntingInitiative.NutritionAvailable"/>; a null settlement reads the map alone) — covers
        /// <see cref="DaysOfFoodWantedNow"/> days of what its mouths burn.
        /// </summary>
        public static bool StoreIsFull(Settlement? settlement, Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            float target = StoreTarget(settlement, map);
            if (target <= 0f) return false;
            return HuntingInitiative.NutritionAvailable(settlement, map) >= target;
        }

        /// <summary>
        /// The nutrition the town's fields are sown to hold today: <see cref="DaysOfFoodWantedNow"/> days of what
        /// its mouths burn, 0 with nobody to feed. <see cref="StoreIsFull"/> stops sowing at it, and
        /// <c>Economy.MetalImport</c> sells food for ore only above it, so what a town keeps against its winter
        /// and what it will part with are one figure.
        /// </summary>
        public static float StoreTarget(Settlement? settlement, Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            float burnedPerDay = HuntingInitiative.NutritionWanted(settlement, map) / HuntingTuning.DaysOfFoodWanted;
            return burnedPerDay <= 0f ? 0f : burnedPerDay * DaysOfFoodWantedNow(map);
        }

        /// <summary>
        /// Days of food a town wants in hand today before it stops sowing: enough to reach the first harvest
        /// after the next stretch of the year nothing grows in (<see cref="HarvestCalendar.DaysToHarvestAfterNextGap"/>),
        /// plus <see cref="FarmingTuning.LeanMonthDays"/>; never more than <see cref="FarmingTuning.DaysOfFoodStored"/>.
        /// <para/>
        /// It was a flat year. A year's store, with nothing spoiling, meant a town that filled its barns once was
        /// never short again and the winter was never a question. A real farming household put by what got it to
        /// the next harvest and a little over, because grain kept badly past that and land sown for a surplus
        /// nobody ate was work for nothing; a town on a frozen steppe needs more than one where something grows
        /// all year, and this asks that question of the climate it stands in. A town with no crop, or where
        /// nothing ever grows, keeps the full year.
        /// <para/>
        /// A drought in force counts (<c>GameConditionManager.AggregateGrowthFactor</c>): what is sown under it grows
        /// slower, so the store a town waits on before it sows again has to be bigger. Measured on builder seed 99:
        /// the field lay fallow on a full store, was sown again as the store fell to its mark, and a drought at
        /// 56% stretched the crop's seventeen days to nearly thirty, so the five lean days the mark kept in hand
        /// were gone a fortnight before the harvest came in.
        /// </summary>
        public static float DaysOfFoodWantedNow(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            ThingDef? crop = CropFor(map);
            if (crop == null) return FarmingTuning.DaysOfFoodStored;
            Weather.MapClimate? climate = Weather.MapClimate.TryResolve(map);
            // A drought in force slows what is sown now, so the store has to carry the town
            // further before it comes in: a farmer in a dry year sows earlier rather than waiting for the barn to empty.
            float toHarvest = HarvestCalendar.DaysToHarvestAfterNextGap(
                climate, crop, HarvestCalendar.FieldFertility(map, crop), Find.TickManager.TicksAbs,
                map.gameConditionManager.AggregateGrowthFactor());
            if (float.IsNaN(toHarvest) || float.IsInfinity(toHarvest)) return FarmingTuning.DaysOfFoodStored;
            return Math.Min(FarmingTuning.DaysOfFoodStored, toHarvest + FarmingTuning.LeanMonthDays);
        }

        /// <summary>Nutrition one sown cell of <paramref name="crop"/> returns per day once it is cycling —
        /// yield × the harvested thing's nutrition, over the days it takes to grow. Read entirely off
        /// content.</summary>
        public static float NutritionPerCellPerDay(ThingDef crop)
        {
            if (crop == null) throw new ArgumentNullException(nameof(crop));
            PlantProperties? props = crop.plant;
            ThingDef? harvested = props?.harvestedThingDef;
            if (props == null || harvested == null || props.harvestYield <= 0) return 0f;
            if (!harvested.IsNutritionGivingIngestible) return 0f;

            float growDays = props.growDays > 0f ? props.growDays : 0.01f;
            return props.harvestYield * harvested.ingestible!.nutrition / growDays;
        }

        /// <summary>
        /// The crop this map should sow: the sowable, food-bearing plant with the best nutrition per cell per
        /// day whose <see cref="PlantProperties.sowMinFertility"/> at least one cell on the map can meet.
        /// Ties break by defName so two runs of the same state choose the same crop — determinism is a
        /// feature, and this is the one place here that could otherwise follow Def load order.
        /// </summary>
        public static ThingDef? CropFor(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));

            float bestFertility = BestFertilityOn(map);
            ThingDef? best = null;
            float bestYield = 0f;

            IReadOnlyList<ThingDef> all = DefDatabase<ThingDef>.AllDefsListForReading;
            for (int i = 0; i < all.Count; i++)
            {
                ThingDef def = all[i];
                if (def.category != ThingCategory.Plant || def.plant == null || !def.plant.SowableInGround) continue;
                if (def.plant.sowMinFertility > bestFertility) continue;

                float yield = NutritionPerCellPerDay(def);
                if (yield <= 0f) continue;
                if (yield > bestYield || (yield == bestYield && best != null && string.CompareOrdinal(def.defName, best.defName) < 0))
                {
                    best = def;
                    bestYield = yield;
                }
            }
            return best;
        }

        /// <summary>The most fertile ground this map has anywhere — what decides which crops are even
        /// candidates. A whole-map scan, but only over the terrain grid and only on a gated tick.</summary>
        private static float BestFertilityOn(Map.Map map)
        {
            float best = 0f;
            for (int x = 0; x < map.Size.x; x++)
            {
                for (int z = 0; z < map.Size.z; z++)
                {
                    float fertility = map.terrainGrid.TerrainAt(new IntVec3(x, 0, z)).fertility;
                    if (fertility > best) best = fertility;
                }
            }
            return best;
        }

        // -------------------------------------------------------------------------------------------
        // The field itself.
        // -------------------------------------------------------------------------------------------

        /// <summary>This settlement's field, or null when it has not painted one yet.</summary>
        public static Zone_Growing? FieldOf(Map.Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            IReadOnlyList<Zone> zones = map.zoneManager.AllZones;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i] is Zone_Growing growing && growing.label == FieldLabel) return growing;
            }
            return null;
        }

        private static Zone_Growing NewField(Map.Map map)
        {
            var field = new Zone_Growing { label = FieldLabel };
            map.zoneManager.RegisterZone(field);
            return field;
        }

        /// <summary>
        /// Adds up to <paramref name="budget"/> sowable cells to the field, spiralling outward from where
        /// the field already is (or, for a brand-new one, from where the citizens are) so a settlement's
        /// fields are one worked block rather than a scatter of single cells across a 200×200 map that
        /// nobody can walk between. <see cref="GenRadial.RadialPattern"/> in order rather than random
        /// sampling: there is no need to spend the shared <see cref="Rand"/> stream on a decision with a
        /// perfectly good deterministic answer.
        /// </summary>
        private static void GrowField(Map.Map map, Zone_Growing field, ThingDef crop, int budget)
        {
            if (budget <= 0) return;

            IntVec3 seed = field.CellCount > 0 ? field.Cells[0] : FieldSeedCell(map);
            IntVec3? band = SettlementReach.BandCell(map);
            int added = 0;
            IReadOnlyList<IntVec3> pattern = GenRadial.RadialPattern;
            for (int i = 0; i < pattern.Count && added < budget; i++)
            {
                IntVec3 candidate = seed + pattern[i];
                if (!CanSowIn(map, candidate, crop)) continue;
                if (!SettlementReach.CanReach(map, band, candidate)) continue; // a field nobody can walk to
                // The street, the plots and the yard are the compound's (CropDemandFields keeps off them too).
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(candidate))) continue;
                if (map.zoneManager.AddCell(field, candidate)) added++;
            }

            if (added < budget) GrowFieldBeyondRadialReach(map, field, crop, seed, band, budget - added);
        }

        /// <summary>
        /// The rest of a field the radial spiral could not find room for: the nearest sowable cells anywhere
        /// on the map, by distance from where the field already is.
        ///
        /// <para/><b>Why.</b> <see cref="GenRadial.RadialPattern"/> stops at <see cref="GenRadial.MaxRadius"/>,
        /// so on a map whose fertile ground lies in scattered patches the field stalled at whatever happened to
        /// fall inside that circle and the settlement never asked for more. Measured on the threat-free bench,
        /// band 20 seed 110, a desert: 2,502 cells on the map would take rice, 306 lay within the circle, the
        /// field stopped at 211 of the 642 the mouths wanted, and all 22 starved. A player looking at that map
        /// zones the gravel patches wherever they are; this does the same. It costs one scan of the map, and
        /// only on a pass where the circle has already run dry — the same scan
        /// <see cref="BestFertilityOn"/> already pays every pass.
        /// </summary>
        private static void GrowFieldBeyondRadialReach(
            Map.Map map, Zone_Growing field, ThingDef crop, IntVec3 seed, IntVec3? band, int budget)
        {
            var candidates = new List<(int distSq, IntVec3 cell)>();
            // Only ground fertile enough for the crop can pass CanSowIn, and that ground is kept until the terrain
            // changes (SowableGround, backlog 120); the candidates are the same cells, sorted below the same way.
            int[] ground = SowableGround(map, crop);
            for (int k = 0; k < ground.Length; k++)
            {
                IntVec3 cell = map.cellIndices.IndexToCell(ground[k]);
                if (!CanSowIn(map, cell, crop)) continue;
                if (map.settlementCompound != null && map.settlementCompound.Reserves(CellRect.SingleCell(cell))) continue;
                candidates.Add(((cell - seed).LengthHorizontalSquared, cell));
            }
            // Nearest first; ties by position, so the field is a pure function of the map (no Rand draw).
            candidates.Sort((a, b) => a.distSq != b.distSq ? a.distSq.CompareTo(b.distSq)
                : a.cell.x != b.cell.x ? a.cell.x.CompareTo(b.cell.x) : a.cell.z.CompareTo(b.cell.z));

            int added = 0;
            for (int i = 0; i < candidates.Count && added < budget; i++)
            {
                IntVec3 cell = candidates[i].cell;
                if (!SettlementReach.CanReach(map, band, cell)) continue; // a field nobody can walk to
                if (map.zoneManager.AddCell(field, cell)) added++;
            }
        }

        /// <summary>
        /// Every cell of <paramref name="map"/> whose ground alone would let <paramref name="crop"/> be sown there: not
        /// water, and at least the crop's <see cref="PlantProperties.sowMinFertility"/>. A superset of the cells
        /// <see cref="CanSowIn"/> takes, by index in map order, so a walk of the whole map for sowable cells need only
        /// walk these.
        /// <para/>
        /// Backlog 120. The food field and the crop fields walked every cell of the map, on every pass the spiral came up
        /// short, which on a town that has sown all the ground it can reach is every pass for the rest of the game; and on
        /// a poor map nearly all of those cells are sand or rock that no pass will ever sow. The ground changes only when
        /// the terrain does, so the list is kept per fertility threshold until <see cref="TerrainGrid.Version"/> moves.
        /// </summary>
        public static int[] SowableGround(Map.Map map, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (crop?.plant == null) return Array.Empty<int>();
            float min = crop.plant.sowMinFertility;
            SowableGroundCells kept = sowableGround.GetOrCreateValue(map);
            TerrainGrid terrain = map.terrainGrid;
            if (!ReferenceEquals(kept.grid, terrain) || kept.version != terrain.Version)
            {
                kept.byMinFertility.Clear();
                kept.grid = terrain;
                kept.version = terrain.Version;
            }
            if (kept.byMinFertility.TryGetValue(min, out int[]? cells)) return cells;
            var found = new List<int>();
            int n = map.cellIndices.NumGridCells;
            for (int i = 0; i < n; i++)
            {
                TerrainDef ground = terrain.TerrainAt(i);
                if (!ground.IsWater && ground.fertility >= min) found.Add(i);
            }
            cells = found.ToArray();
            kept.byMinFertility[min] = cells;
            return cells;
        }

        private sealed class SowableGroundCells
        {
            public TerrainGrid? grid;
            public int version;
            public readonly Dictionary<float, int[]> byMinFertility = new Dictionary<float, int[]>();
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Map.Map, SowableGroundCells> sowableGround =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Map.Map, SowableGroundCells>();

        /// <summary>Where a settlement with no field yet starts one: the first citizen standing on the map,
        /// falling back to the map's middle. Not a random cell — a field the town has to cross the map to
        /// reach is a field nobody works.</summary>
        private static IntVec3 FieldSeedCell(Map.Map map)
        {
            IReadOnlyList<Pawns.Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i].RaceProps.Humanlike) return pawns[i].Position;
            }
            return new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
        }

        /// <summary>
        /// Whether a cell may join the field: open, unroofed, unzoned ground fertile enough for the crop.
        /// Deliberately does <b>not</b> require the cell to be empty of plants — wild growth standing in an
        /// actively-sowing zone is precisely what <c>AI.WorkGiver_PlantsCut</c> exists to clear, so a field
        /// painted over scrub is a field the settlement clears itself rather than one it refuses to plant.
        /// </summary>
        public static bool CanSowIn(Map.Map map, IntVec3 cell, ThingDef crop)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (crop?.plant == null) return false;
            if (!GenGrid.InBounds(cell, map)) return false;

            // The ground first (backlog 120). Every test here is a read with no side effect and the answer is their
            // conjunction, so the order changes nothing but the cost; the soil is one lookup and turns most of a poor
            // map away, where standing room walks the things on the cell. The food field and the crop fields ask this
            // of every cell of the map on a pass where the spiral has run dry, and on a map with nowhere left to sow
            // that pass came every few hours for the rest of the game.
            TerrainDef terrain = map.terrainGrid.TerrainAt(cell);
            if (terrain.IsWater) return false;
            if (!(terrain.fertility >= crop.plant.sowMinFertility)) return false; // as written before: NaN sows nothing

            if (map.zoneManager.ZoneAt(cell) != null) return false;
            if (map.roofGrid.Roofed(cell)) return false;
            if (map.edificeGrid[cell] != null) return false;
            return GenGrid.Standable(cell, map);
        }
    }
}
