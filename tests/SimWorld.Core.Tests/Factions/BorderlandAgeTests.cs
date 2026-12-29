using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using Xunit;

namespace SimWorld.Tests.Factions
{
    /// <summary>
    /// Every people lives in the world's age (<see cref="FactionAdvancement.TechLevelOf"/>). The borderland people's
    /// def says Industrial, and that used to be a floor under its tech: in the Bronze age its raiders carried guns,
    /// its caravans sold revolvers and steel, it could dig in and bombard, and it crossed open sea. Now it is a more
    /// worldly, trading neighbour in its own age: bows and bronze in the Bronze age, guns once the world has them.
    /// </summary>
    public class BorderlandAgeTests : ContentTestBase
    {
        public BorderlandAgeTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
        }

        private static FactionDef Def(string name) => DefDatabase<FactionDef>.GetNamed(name);

        private static EraDef Era(string name) => DefDatabase<EraDef>.GetNamed(name);

        private static Faction Borderland() => new Faction(Def("OutlanderCivilization"), "Borderers", "F_Borderers");

        private static void SetDay(float day) => Find.TickManager.DebugSetTicksGame((int)(day * GenDate.TicksPerDay));

        private static void PlayerIn(string era)
        {
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
            {
                if (p.era != null && p.era.order < Era(era).order) Find.ResearchManager.SetProjectFinishedForSetup(p);
            }
            Assert.Same(Era(era), Find.ResearchManager.CurrentEra);
        }

        /// <summary>The world, and the player with it, in <paramref name="era"/>.</summary>
        private static void WorldIn(string era)
        {
            SetDay(FactionAdvancement.DayReached(Era(era)) + 1f);
            PlayerIn(era);
            Assert.Same(Era(era), FactionAdvancement.EraOf(Borderland()));
        }

        private static List<Pawn> Squad(Faction faction, float points, int seed)
        {
            Rand.Current = new RandomStream(seed);
            NameUseChecker.Clear();
            var parms = new PawnGroupMakerParms { faction = faction, groupKind = PawnGroupKindDefOf.Combat, points = points };
            return PawnGroupMakerUtility.GeneratePawns(parms);
        }

        private static IEnumerable<ThingDef> Gear(Pawn pawn)
        {
            if (pawn.equipment.Primary != null) yield return pawn.equipment.Primary.def;
            foreach (ThingWithComps a in pawn.apparel.WornApparel) yield return a.def;
        }

        private static bool IsGun(ThingDef def) => def.weaponTags != null && def.weaponTags.Contains("IndustrialRangedWeapon");

        /// <summary>The goods of caravans the real arrival incident sends from <paramref name="faction"/>, one per seed.</summary>
        private static List<List<(ThingDef def, int count)>> Caravans(Faction faction, int count)
        {
            Find.FactionManager.Add(faction);
            var def = new IncidentDef
            {
                defName = "TestBorderlandCaravan",
                category = IncidentCategoryDefOf.Misc,
                workerClass = typeof(IncidentWorker_TraderCaravanArrival),
            };
            var worker = (IncidentWorker_TraderCaravanArrival)def.Worker;
            var caravans = new List<List<(ThingDef def, int count)>>();
            for (int seed = 0; seed < count; seed++)
            {
                Rand.Current = new RandomStream(700 + seed);
                var parms = new IncidentParms { target = new CivilizationTarget(), faction = faction };
                Assert.True(worker.TryExecute(parms));
                caravans.Add(worker.LastTrader!.Goods.ToList());
            }
            return caravans;
        }

        // ---- the Bronze age ----

        [Fact]
        public void In_the_bronze_age_borderland_raiders_carry_nothing_past_the_age()
        {
            WorldIn("Bronze");
            Faction borderers = Borderland();
            TechLevel level = FactionAdvancement.TechLevelOf(borderers);
            Assert.True(level <= Era("Bronze").techLevel, $"{level} is past the Bronze age's {Era("Bronze").techLevel}");
            Assert.True(level < Def("OutlanderCivilization").techLevel, "the def's Industrial is no longer a floor");

            int armed = 0, raiders = 0;
            for (int seed = 0; seed < 8; seed++)
            {
                List<Pawn> squad = Squad(borderers, 800f, 310 + seed);
                Assert.NotEmpty(squad);
                foreach (Pawn raider in squad)
                {
                    raiders++;
                    if (raider.equipment.Primary != null) armed++;
                    Assert.All(Gear(raider), d => Assert.True(d.techLevel <= level, $"{raider.kindDef!.defName} carries {d.defName} ({d.techLevel})"));
                    Assert.DoesNotContain(Gear(raider), IsGun);
                }
            }
            // A war party of its age, armed, not a band of unarmed men whose guns were taken away.
            Assert.Equal(raiders, armed);
        }

        [Fact]
        public void In_the_bronze_age_a_borderland_caravan_sells_bronze_and_nothing_past_the_age()
        {
            WorldIn("Bronze");
            Faction borderers = Borderland();
            TechLevel level = FactionAdvancement.TechLevelOf(borderers);
            List<List<(ThingDef def, int count)>> caravans = Caravans(borderers, 12);

            foreach (List<(ThingDef def, int count)> goods in caravans)
            {
                Assert.Contains(goods, g => g.def != EconomyThingDefOf.Silver);
                Assert.All(goods, g => Assert.True(g.def.techLevel <= level, $"{g.def.defName} ({g.def.techLevel}) is past {level}"));
                Assert.All(goods, g => Assert.True((EraAvailability.EraOf(g.def)?.order ?? -1) <= Era("Bronze").order,
                    $"{g.def.defName} belongs to the {EraAvailability.EraOf(g.def)?.defName} age"));
            }
            List<string> sold = caravans.SelectMany(c => c).Select(g => g.def.defName).Distinct().ToList();
            Assert.Contains("Bronze", sold);
            Assert.DoesNotContain("Steel", sold);
            Assert.DoesNotContain("Gun_Revolver", sold);
        }

        [Fact]
        public void In_the_bronze_age_a_borderland_people_cannot_siege_or_cross_open_sea()
        {
            WorldIn("Bronze");
            Faction borderers = Borderland();
            Assert.False(DefDatabase<RaidStrategyDef>.GetNamed("Siege").Worker.CanUseWith(borderers));
            Assert.Equal(SeaReach.Coastal, RaidReach.SeaReachOf(borderers));
            Assert.False(float.IsPositiveInfinity(RaidReach.MaxTravelDays(borderers)));
        }

        // ---- once the world has guns ----

        [Fact]
        public void Once_the_world_has_mastered_the_industrial_age_the_same_people_carry_and_sell_guns()
        {
            // Rivals arm with the age they have mastered: guns in the age after the industrial one's turn, as the
            // player's own arms are its mastered era's.
            WorldIn("Information");
            Faction borderers = Borderland();
            Assert.Equal(Era("Industrial").techLevel, FactionAdvancement.TechLevelOf(borderers));

            bool gun = false;
            for (int seed = 0; seed < 8 && !gun; seed++)
            {
                gun = Squad(borderers, 800f, 510 + seed).Any(p => p.equipment.Primary != null && IsGun(p.equipment.Primary.def));
            }
            Assert.True(gun, "no borderland raider carried a gun in a world that has mastered the industrial age");

            List<string> sold = Caravans(borderers, 30).SelectMany(c => c).Select(g => g.def.defName).Distinct().ToList();
            Assert.Contains("Steel", sold);
            Assert.Contains("Gun_Revolver", sold);
            Assert.True(DefDatabase<RaidStrategyDef>.GetNamed("Siege").Worker.CanUseWith(borderers));
            Assert.Equal(SeaReach.Open, RaidReach.SeaReachOf(borderers));
        }

        // ---- the player's bound ----

        [Fact]
        public void A_town_far_behind_the_clock_meets_borderers_only_one_age_ahead()
        {
            // The clock says the information age; the town is still in sticks and stones. Its borderland neighbours
            // are one age ahead of it, in the agrarian age, armed with stone-age weapons: no guns.
            SetDay(FactionAdvancement.DayReached(Era("Information")) + 1f);
            Assert.Same(Era("SticksAndStones"), Find.ResearchManager.CurrentEra);
            Faction borderers = Borderland();
            Assert.Same(Era("Agrarian"), FactionAdvancement.EraOf(borderers));
            Assert.Equal(Era("SticksAndStones").techLevel, FactionAdvancement.TechLevelOf(borderers));
            for (int seed = 0; seed < 4; seed++)
            {
                Assert.All(Squad(borderers, 800f, 610 + seed), p => Assert.DoesNotContain(Gear(p), IsGun));
            }
        }

        [Fact]
        public void Every_people_fields_armed_raiders_in_every_age()
        {
            foreach (EraDef era in DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order))
            {
                Find.ResearchManager = new ResearchManager();
                SetDay(FactionAdvancement.DayReached(era) + 1f);
                PlayerIn(era.defName);
                foreach (FactionDef def in DefDatabase<FactionDef>.AllDefsListForReading)
                {
                    if (def.isPlayer || def.GetGroupMaker(PawnGroupKindDefOf.Combat) == null) continue;
                    var faction = new Faction(def, def.defName, "F_" + def.defName);
                    TechLevel level = FactionAdvancement.TechLevelOf(faction);
                    List<Pawn> squad = Squad(faction, 800f, 40 + era.order);
                    Assert.True(squad.Count > 0, $"{def.defName} fields no one in the {era.defName} age");
                    Assert.All(squad, p => Assert.True(p.equipment.Primary != null, $"{def.defName}'s {p.kindDef!.defName} is unarmed in the {era.defName} age"));
                    Assert.All(squad, p => Assert.All(Gear(p), d => Assert.True(d.techLevel <= level)));
                }
            }
        }
    }
}
