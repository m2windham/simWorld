using System.Collections.Generic;
using System.Linq;
using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Building;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using Xunit;
using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Backlog 120: a cold baby's search for a safe bed (<see cref="BabySafetyUtility.SafeBedFor"/>) asked, for every bed
    /// on the map, the baby's comfortable range and whether the bed's house warms its beds, walking every part of the
    /// house to see whether it is finished. In a 360-day hands-off run that was most of the rescue scan's cost, once per
    /// carer per job search. It now asks each once per search. These pin that it answers as it did: the same bed, for
    /// every baby, in every kind of house, at every air.
    /// </summary>
    [Collection("GlobalDefs")]
    public class BabyBedSearchScanTests : ContentTestBase
    {
        public BabyBedSearchScanTests(CoreContentFixture content) : base(content)
        {
        }

        private sealed class Village
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map = null!;
            public int First, Second;
            public readonly List<Dwelling> Houses = new List<Dwelling>();
        }

        /// <summary>
        /// A generated tribal start with houses of every kind <see cref="SettlementClimate.WillWarm(CoreMap, Thing)"/>
        /// tells apart: finished with a fuelled hearth, finished with an empty one, a corner wall down (unfinished, its
        /// room still sealed, hearth fuelled), a side wall down (open to the sky, hearth fuelled), nobody's, and one
        /// being pulled down.
        /// </summary>
        private static Village NewVillage(string seed)
        {
            var v = new Village
            {
                Game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20),
            };
            v.Settlement = v.Game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(v.Settlement.tile);
            v.Map = v.Settlement.InteriorMap!;
            for (int i = 0; i < 2 * ConstructionInitiativeTuning.IntervalTicks; i++) v.Game.TickManager.DoSingleTick();
            List<int> families = DwellingUtility.Households(v.Settlement).Keys.ToList();
            Assert.True(families.Count >= 2, "the band has fewer than two households");
            v.First = families[0];
            v.Second = families[1];

            Dwelling warm = House(v, v.First, fuel: 30f);
            Dwelling cold = House(v, v.Second, fuel: 0f);
            Dwelling corner = House(v, v.First, fuel: 30f);
            IntVec3 cornerWall = corner.Parts.First(p => p.Kind == DwellingPartKind.Wall
                && !GenAdj.CellsAdjacentCardinal(p.Cell).Any(corner.InteriorContains)).Cell;
            v.Map.edificeGrid[cornerWall]!.Destroy();
            Dwelling opened = House(v, v.Second, fuel: 30f);
            IntVec3 sideWall = opened.Parts.First(p => p.Kind == DwellingPartKind.Wall
                && GenAdj.CellsAdjacentCardinal(p.Cell).Any(opened.InteriorContains)).Cell;
            v.Map.edificeGrid[sideWall]!.Destroy();
            Dwelling vacant = House(v, Pawn_RelationsTracker.None, fuel: 30f);
            Dwelling demolished = House(v, v.Second, fuel: 30f);
            demolished.beingDemolished = true;
            v.Game.TickManager.DoSingleTick();

            Assert.True(warm.IsComplete(v.Map) && cold.IsComplete(v.Map));
            Assert.False(corner.IsComplete(v.Map));
            Assert.False(opened.IsComplete(v.Map));
            Assert.False(Air(v.Map, corner.Beds(v.Map).First()).UsesOutdoorTemperature);
            return v;
        }

        private static Dwelling House(Village v, int family, float fuel)
        {
            Dwelling house = ShelterKit.RaiseOnPlot(v.Map, ShelterKit.Rung("House_Meso"), family, v.Settlement.faction)!;
            Assert.NotNull(house);
            IntVec3 spot = house.Spots(DwellingPartKind.HearthSpot).First();
            Thing hearth = ThingMaker.MakeThing(ShelterThingDefOf.Campfire);
            hearth.SetFaction(v.Settlement.faction);
            GenSpawn.Spawn(hearth, spot, v.Map, Rot4.North);
            CompRefuelable tank = ((ThingWithComps)hearth).GetComp<CompRefuelable>()!;
            tank.ConsumeFuel(tank.Fuel);
            if (fuel > 0f) tank.Refuel(fuel);
            v.Houses.Add(house);
            return house;
        }

        private static RoomGroup Air(CoreMap map, Thing bed) => map.roomTracker.RoomAt(bed.GetSleepingSlotPos())!.Group;

        private static Pawn Newborn(Village v, int family, IntVec3 cell)
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: v.Settlement.faction);
            baby.relations.familyId = family;
            v.Settlement.AddCitizen(baby);
            GenSpawn.Spawn(baby, cell, v.Map);
            v.Game.TickManager.DoSingleTick();
            Assert.True(baby.Downed, "a newborn is downed by its life stage");
            return baby;
        }

        /// <summary>Every room with a bed, and the outdoors, at <paramref name="outdoors"/>; then each house in turn
        /// <paramref name="step"/> warmer than the last, so houses differ from each other and from the ground.</summary>
        private static void SetAir(Village v, float outdoors, float step)
        {
            v.Map.outdoorTemperature = outdoors;
            foreach (Thing bed in v.Map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed))
            {
                RoomGroup g = Air(v.Map, bed);
                if (!g.UsesOutdoorTemperature) g.temperature = outdoors;
            }
            for (int i = 0; i < v.Houses.Count; i++)
            {
                RoomGroup g = Air(v.Map, v.Houses[i].Beds(v.Map).First());
                if (!g.UsesOutdoorTemperature) g.temperature = outdoors + step * (i + 1);
            }
        }

        /// <summary>The search as it was written before backlog 120: the comfortable range and the house's warmth asked
        /// afresh for every bed (<see cref="SettlementClimate.WillWarm(CoreMap, Thing)"/>, the lone ask).</summary>
        private static Thing? OldSafeBedFor(Pawn baby, Pawn traveler)
        {
            CoreMap? map = baby.Map;
            if (map == null || traveler.Map != map) return null;
            Thing? current = baby.CurrentBed();
            bool tooWarm = RotUtility.AmbientTemperatureAt(map, baby.Position) > TemperatureInjuryUtility.ComfortableTemperatureRange(baby).max;
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            Thing? best = null;
            int bestRank = int.MaxValue;
            int bestDistSq = int.MaxValue;
            IReadOnlyList<Thing> beds = map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            for (int i = 0; i < beds.Count; i++)
            {
                Thing bed = beds[i];
                if (!bed.Spawned || ReferenceEquals(bed, current) || bed.IsBurning()) continue;
                int rank = BabySafetyUtility.Belonging(baby, bed);
                if (rank > bestRank) continue;
                int distSq = (bed.Position - baby.Position).LengthHorizontalSquared;
                if (rank == bestRank && distSq >= bestDistSq) continue;
                if (!OldIsSafeFor(baby, bed, bed.GetSleepingSlotPos())) continue;
                if (tooWarm && !comfy.Includes(RotUtility.AmbientTemperatureAt(map, bed.GetSleepingSlotPos()))) continue;
                if (!map.reservationManager.CanReserve(traveler, bed)) continue;
                if (RestUtility.OccupiedByAnother(bed, baby)) continue;
                if (!Reachability.CanReach(traveler, bed, PathEndMode.OnCell)) continue;
                best = bed;
                bestRank = rank;
                bestDistSq = distSq;
            }
            return best;
        }

        private static bool OldIsSafeFor(Pawn baby, Thing? bed, IntVec3 cell)
        {
            CoreMap map = baby.Map!;
            FloatRange comfy = TemperatureInjuryUtility.ComfortableTemperatureRange(baby);
            float air = RotUtility.AmbientTemperatureAt(map, cell);
            if (comfy.Includes(air)) return true;
            if (air > comfy.max)
                return air <= TemperatureInjuryUtility.SafeTemperatureRange(baby).max
                    && baby.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke) == null;
            if (bed == null) return false;
            return SettlementClimate.WillWarm(map, bed);
        }

        [Fact]
        public void The_safe_bed_search_picks_the_bed_it_picked_before_for_every_baby_and_air()
        {
            Village v = NewVillage("baby-bed-scan");
            Pawn carer = v.Settlement.Citizens.First(p => p.Spawned && !p.Downed
                && p.ageTracker.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult);

            // Babies of both families, one in a bed of each kind of house and one on the ground outside.
            var babies = new List<Pawn>();
            for (int i = 0; i < v.Houses.Count; i++)
            {
                Thing bed = v.Houses[i].Beds(v.Map).First();
                babies.Add(Newborn(v, i % 2 == 0 ? v.First : v.Second, bed.GetSleepingSlotPos()));
            }
            IntVec3 ground = v.Map.AllCells.First(c => GenGrid.Standable(c, v.Map) && DwellingUtility.DwellingAt(v.Map, c) == null
                && v.Map.thingGrid.ThingsListAt(c).Count == 0 && Reachability.CanReach(carer, new LocalTargetInfo(c), PathEndMode.Touch));
            babies.Add(Newborn(v, v.First, ground));

            int found = 0, none = 0;
            foreach ((float outdoors, float step) in new[] { (-20f, 2f), (-5f, 6f), (8f, 4f), (20f, 1f), (28f, 3f), (40f, -3f) })
            {
                SetAir(v, outdoors, step);
                foreach (Pawn baby in babies)
                {
                    Thing? before = OldSafeBedFor(baby, carer);
                    Thing? now = BabySafetyUtility.SafeBedFor(baby, carer);
                    Assert.Same(before, now);
                    if (now == null) none++;
                    else found++;
                    // The rescue's whole choice of bed, which reads the search, agrees with itself across asks too.
                    Assert.Same(WorkGiver_RescueDowned.BedFor(baby, carer), WorkGiver_RescueDowned.BedFor(baby, carer));
                }
            }
            // The airs swept both ways: some babies had somewhere safe to go and some had none.
            Assert.True(found > 0 && none > 0, "found " + found + ", none " + none);
        }

        [Fact]
        public void A_house_is_asked_once_per_search_and_every_bed_gets_the_lone_answer()
        {
            Village v = NewVillage("baby-bed-warmth");
            IReadOnlyList<Thing> beds = v.Map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed);
            int warms = 0, not = 0;
            foreach (float outdoors in new[] { -15f, 10f })
            {
                SetAir(v, outdoors, 0f);
                // Walked in both directions, so a house is first met through any of its beds.
                foreach (IEnumerable<Thing> order in new[] { beds, beds.Reverse() })
                {
                    var houses = new Dictionary<Dwelling, bool?>();
                    foreach (Thing bed in order)
                    {
                        bool lone = SettlementClimate.WillWarm(v.Map, bed);
                        Assert.Equal(lone, SettlementClimate.WillWarm(v.Map, bed, DwellingUtility.DwellingOfBed(bed), houses));
                        if (lone) warms++;
                        else not++;
                    }
                    // A finished house is remembered by its answer, an unfinished one as decided room by room.
                    foreach (Dwelling house in v.Houses.Where(h => !h.beingDemolished && h.householdId != Pawn_RelationsTracker.None))
                    {
                        Assert.True(houses.ContainsKey(house));
                        Assert.Equal(house.IsComplete(v.Map), houses[house].HasValue);
                    }
                }
            }
            Assert.True(warms > 0 && not > 0, "warms " + warms + ", not " + not);
            // The unfinished house whose room still stands sealed around a fuelled hearth warms its beds; the one open to
            // the sky does not, nor does the house being pulled down or nobody's house.
            Assert.True(SettlementClimate.WillWarm(v.Map, v.Houses[2].Beds(v.Map).First()));
            Assert.False(SettlementClimate.WillWarm(v.Map, v.Houses[3].Beds(v.Map).First()));
            Assert.False(SettlementClimate.WillWarm(v.Map, v.Houses[4].Beds(v.Map).First()));
            Assert.False(SettlementClimate.WillWarm(v.Map, v.Houses[5].Beds(v.Map).First()));
            Assert.True(SettlementClimate.WillWarm(v.Map, v.Houses[0].Beds(v.Map).First()));
            Assert.False(SettlementClimate.WillWarm(v.Map, v.Houses[1].Beds(v.Map).First()));
        }
    }
}
