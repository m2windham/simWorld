using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    // Temporary diagnostic for the PR 112 merge; never merged.
    [Collection("GlobalDefs")]
    public class DiagMergeTests : ContentTestBase
    {
        public DiagMergeTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static string Pd(Pawn p) =>
            p.Label + "[" + (p.Dead ? "DEAD" : p.Destroyed ? "GONE" : p.Downed ? "DOWN" : "up")
            + " hp " + (p.Dead ? 0f : p.health.summaryHealth.SummaryHealthPercent).ToString("0.00")
            + " job " + (p.jobs?.curJob?.def.defName ?? "none")
            + " at " + p.Position
            + " mh " + p.mindState?.manhunterUntilTick + " angry " + (p.mindState?.angryAt?.Label ?? "-") + "]";

        [Fact]
        public void Diag_hunt() => Hunt("own skills");

        [Fact]
        public void Diag_hunt_default_skills()
        {
            SimWorld.Combat.ICombatSkills was = SimWorld.Combat.CombatStats.Skills;
            SimWorld.Combat.CombatStats.Skills = new SimWorld.Combat.DefaultCombatSkills();
            try { Hunt("default skills"); }
            finally { SimWorld.Combat.CombatStats.Skills = was; }
        }

        private void Hunt(string label)
        {
            Find.ResearchManager.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed("Tanning"));
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            Pawn hunter = NewHuman("Hunter");
            hunter.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def("Bow_Short")));
            hunter.workSettings.Disable(WorkTypeDefOf.Handling);
            hunter.workSettings.Disable(WorkTypeDefOf.Tailoring);
            hunter.workSettings.Disable(WorkTypeDefOf.Crafting);
            GenSpawn.Spawn(hunter, new IntVec3(2, 0, 2), map);
            var game = new List<Pawn>();
            for (int i = 0; i < 3; i++)
            {
                var a = new Pawn(Def("Husky"), "Husky" + i);
                GenSpawn.Spawn(a, new IntVec3(14 + 2 * i, 0, 16), map);
                game.Add(a);
            }
            float wanted = HuntingInitiative.NutritionWanted(null, map);
            Thing meals = ThingMaker.MakeThing(Def("MealSimple"));
            meals.stackCount = (int)(wanted / Def("MealSimple").ingestible!.nutrition) * 3 + 10;
            GenSpawn.Spawn(meals, new IntVec3(1, 0, 1), map);
            var bench = (ThingWithComps)GenSpawn.Spawn(ThingMaker.MakeThing(Def("TableTailor")), new IntVec3(3, 0, 3), map);
            var bill = new Bill_Production(DefDatabase<RecipeDef>.GetNamed("Make_Apparel_HideArmor")) { repeatMode = BillRepeatMode.TargetCount, targetCount = 3 };
            bench.GetComp<CompBillGiver>()!.BillStack.AddBill(bill);

            var giver = (WorkGiver_Hunt)DefDatabase<WorkGiverDef>.GetNamed("Hunt").Worker;
            var sb = new StringBuilder();
            sb.Append("shooting ").Append(hunter.skills?.GetSkill(SkillDefOf.Shooting)?.Level).Append(" skip ").Append(giver.ShouldSkip(hunter))
              .Append(" hasjob ").Append(giver.HasJobOnThing(hunter, game[0])).Append(" leatherWanted ").Append(LeatherHunting.LeatherWanted(map)).Append('\n');
            sb.Append("think: ").Append(ThinkTreeDefOf.Humanlike.thinkRoot.TryIssueJobPackage(hunter).Job?.def.defName ?? "null").Append('\n');
            var ticking = new List<Pawn> { hunter };
            ticking.AddRange(game);
            foreach (Pawn p in ticking) if (!Find.TickManager.TickListFor(TickerType.Normal)!.Contains(p)) Find.TickManager.RegisterAllTickabilityFor(p);
            for (int t = 0; t < 12000; t++)
            {
                Find.TickManager.DoSingleTick();
                if (t % 250 == 0)
                {
                    sb.Append("t").Append(t).Append(' ').Append(Pd(hunter)).Append(" skip ").Append(giver.ShouldSkip(hunter));
                    foreach (Pawn a in game) sb.Append(' ').Append(Pd(a));
                    sb.Append('\n');
                }
            }
            Assert.Fail("DIAG HUNT " + label + "\n" + sb);
        }

        [Fact]
        public void Diag_night()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "night-sleep", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(home.tile).Outcome);
            List<Pawn> band = home.Citizens.Where(p => p.Spawned && p.RaceProps.Humanlike).ToList();
            var sb = new StringBuilder();
            sb.Append("band: ").Append(string.Join(", ", band.Select(p => p.Label + "/" + p.ageTracker.CurLifeStage?.defName))).Append('\n');
            for (int i = 0; i < GenDate.TicksPerDay * 2; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i < GenDate.TicksPerDay || i % 500 != 0) continue;
                int hour = GenDate.HourOfDay(Find.TickManager.TicksAbs, SimWorld.Building.PlantUtility.AssumedLongitudeDegrees);
                if (hour > 4) continue;
                var awake = band.Where(p => !p.Dead && p.Spawned && !p.Asleep).ToList();
                sb.Append("h").Append(hour).Append(" asleep ").Append(band.Count(p => !p.Dead && p.Spawned && p.Asleep)).Append(" awake: ");
                foreach (var g in awake.GroupBy(p => (p.jobs?.curJob?.def.defName ?? "none") + "/" + p.ageTracker.CurLifeStage?.defName))
                    sb.Append(g.Key).Append('x').Append(g.Count()).Append(' ');
                foreach (Pawn c in awake.Where(p => TurnOut.IsChild(p)))
                    sb.Append(" [").Append(c.Label).Append(" cover ").Append(JobGiver_ChildTakeCover.ShouldTakeCover(c)).Append(" tgt ")
                      .Append(AttackTargetFinder.BestAttackTarget(c, 1000f) is Pawn bt ? bt.Label + "/" + bt.def.defName + "/mh " + AttackTargetsUtility.IsManhunting(bt) + "/angry " + (bt.mindState?.angryAt?.Label ?? "-") : "none").Append(']');
                sb.Append(" rest ").Append(string.Join(",", awake.Select(p => (p.needs.rest?.CurLevel ?? -1f).ToString("0.00"))));
                var mh = home.InteriorMap!.mapPawns.AllPawnsSpawned.Where(p => !p.RaceProps.Humanlike && (AttackTargetsUtility.IsManhunting(p) || p.mindState?.angryAt != null)).ToList();
                sb.Append(" angryAnimals ").Append(mh.Count).Append('\n');
            }
            Assert.Fail("DIAG NIGHT\n" + sb);
        }

        [Fact]
        public void Diag_food()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "night-sleep", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(home.tile).Outcome);
            CoreMap map = home.InteriorMap!;
            List<Pawn> band = home.Citizens.Where(p => p.Spawned && p.RaceProps.Humanlike).ToList();
            var sb = new StringBuilder();
            for (int i = 0; i < GenDate.TicksPerDay * 2; i++)
            {
                Find.TickManager.DoSingleTick();
                if (i % 1250 != 0) continue;
                int hour = GenDate.HourOfDay(Find.TickManager.TicksAbs, SimWorld.Building.PlantUtility.AssumedLongitudeDegrees);
                float onMap = 0f;
                var kinds = new Dictionary<string, int>();
                foreach (Thing t in map.listerThings.AllThings)
                {
                    if (!t.Spawned || t.def.category != ThingCategory.Item || !t.def.IsNutritionGivingIngestible) continue;
                    onMap += t.stackCount * t.def.ingestible!.nutrition;
                    kinds[t.def.defName] = (kinds.TryGetValue(t.def.defName, out int k) ? k : 0) + t.stackCount;
                }
                int berries = map.listerThings.AllThings.Count(t => t.def.defName == "Plant_Berry");
                int ripe = map.listerThings.AllThings.OfType<SimWorld.Building.Plant>().Count(pl => pl.def.defName == "Plant_Berry" && pl.HarvestableNow);
                int comfrey = map.listerThings.AllThings.Count(t => t.def.defName == "Plant_HealrootWild");
                sb.Append("d").Append(i / GenDate.TicksPerDay).Append(" h").Append(hour)
                  .Append(" food ").Append(band.Average(p => p.needs.food?.CurLevelPercentage ?? -1f).ToString("0.00"))
                  .Append(" starving ").Append(band.Count(p => p.needs.food?.Starving == true))
                  .Append(" asleep ").Append(band.Count(p => p.Asleep))
                  .Append(" mapNut ").Append(onMap.ToString("0.0"))
                  .Append(" ledgerNut ").Append(SimWorld.Economy.SettlementLarder.StoredNutrition(home).ToString("0.0"))
                  .Append(" berries ").Append(berries).Append("/ripe ").Append(ripe).Append(" comfrey ").Append(comfrey)
                  .Append(" items ").Append(string.Join(",", kinds.Select(kv => kv.Key + "=" + kv.Value)))
                  .Append(" jobs ");
                foreach (var g in band.GroupBy(p => p.jobs?.curJob?.def.defName ?? "none").OrderByDescending(g => g.Count())) sb.Append(g.Key).Append('x').Append(g.Count()).Append(' ');
                sb.Append('\n');
            }
            Assert.Fail("DIAG FOOD\n" + sb);
        }

        [Fact]
        public void Diag_nights()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "night-sleep", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(home.tile).Outcome);
            List<Pawn> band = home.Citizens.Where(p => p.Spawned && p.RaceProps.Humanlike).ToList();
            var sb = new StringBuilder();
            var wasAsleep = band.ToDictionary(p => p, p => p.Asleep);
            var jobsAwake = new Dictionary<string, int>();
            for (int i = 0; i < GenDate.TicksPerDay * 3; i++)
            {
                Find.TickManager.DoSingleTick();
                int hour = GenDate.HourOfDay(Find.TickManager.TicksAbs, SimWorld.Building.PlantUtility.AssumedLongitudeDegrees);
                if (i >= GenDate.TicksPerDay && i % 100 == 0)
                    foreach (Pawn p in band)
                    {
                        if (p.Dead || !p.Spawned) continue;
                        if (p.Asleep != wasAsleep[p])
                        {
                            sb.Append("d").Append(i / GenDate.TicksPerDay).Append(" h").Append(hour).Append(' ').Append(p.LabelShort)
                              .Append(p.Asleep ? " SLEEPS" : " WAKES").Append(" rest ").Append(p.needs.rest?.CurLevel.ToString("0.00"))
                              .Append(p.Asleep ? "" : " -> " + (p.jobs?.curJob?.def.defName ?? "none")).Append('\n');
                            wasAsleep[p] = p.Asleep;
                        }
                    }
                if (i >= GenDate.TicksPerDay * 2 && i % 500 == 0 && hour <= 4)
                    foreach (Pawn p in band.Where(p => !p.Dead && p.Spawned && !p.Asleep))
                    {
                        string k = (p.jobs?.curJob?.def.defName ?? "none") + " rest" + ((int)((p.needs.rest?.CurLevel ?? 0) * 10) / 10f).ToString("0.0");
                        jobsAwake[k] = jobsAwake.TryGetValue(k, out int c) ? c + 1 : 1;
                    }
            }
            sb.Append("NIGHT 3 awake samples:\n");
            foreach (var kv in jobsAwake.OrderByDescending(k => k.Value)) sb.Append(kv.Value).Append(' ').Append(kv.Key).Append('\n');
            Assert.Fail("DIAG NIGHTS\n" + sb);
        }
    }
}
