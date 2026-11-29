using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.PlayerIntervention
{
    /// <summary>
    /// A job driver is handed a target and has to cope with it being the wrong kind of thing: "that is the job
    /// driver's business, in the simulation, where it fails honestly and the citizen moves on". The player's
    /// order command used to take any job at all, which is how these were found; it now takes only the listed
    /// orders (<see cref="Only_the_orders_a_person_can_be_given_are_accepted"/>), but a wrong target can still
    /// reach a driver by a misclick or from the simulation's own job givers. So every job a content pack defines
    /// is started at every kind of thing a player can click, or at a bare cell, and the tick must not throw and
    /// nobody may be lifted out of the world.
    /// </summary>
    [Collection("GlobalDefs")]
    public class AnyJobAnyTargetTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public AnyJobAnyTargetTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private const int TicksPerOrder = 600;

        [Fact]
        public void Every_job_ordered_at_every_kind_of_target_fails_without_throwing()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "any-job-any-target", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            for (int i = 0; i < 200; i++) game.TickManager.DoSingleTick();

            var thrown = new List<string>();
            var harmed = new List<string>();
            var seen = new HashSet<string>();
            var sb = new StringBuilder();
            int k = 0;
            Func<Pawn> nextSubject = () =>
            {
                List<Pawn> adults = home.Citizens.Where(p => p.Spawned && !p.Dead && !p.Destroyed && !p.Downed
                    && p.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult).ToList();
                return adults[k++ % adults.Count];
            };

            foreach (JobDef job in DefDatabase<JobDef>.AllDefsListForReading.OrderBy(j => j.defName, StringComparer.Ordinal))
            {
                Pawn first = nextSubject();
                var targets = OrderTargetMatrixTests.TargetsOn(map, home, first).ToList();
                targets.Add(new KeyValuePair<string, Thing>("cell", null!));
                foreach (KeyValuePair<string, Thing> kv in targets)
                {
                    Pawn subject = kv.Key == "self" ? first : nextSubject();
                    Thing? t = kv.Key == "self" ? subject : kv.Value;
                    if (t != null && t.Destroyed) continue;
                    string pair = job.defName + " -> " + kv.Key;
                    List<Pawn> present = home.Citizens.Where(p => p.Spawned && !p.Dead).ToList();
                    try
                    {
                        // Straight into the job tracker: only the listed orders come through the command now,
                        // but every driver still has to survive whatever target reaches it.
                        Start(subject, job, t != null ? new LocalTargetInfo(t) : new LocalTargetInfo(NearbyOpenCell(map, subject)));
                        for (int i = 0; i < TicksPerOrder; i++) game.TickManager.DoSingleTick();
                        sb.Append(pair).Append(": ran\n");
                        foreach (string h in Vanished(map, present)) harmed.Add(pair + ": " + h);
                        // Only what this order broke: one wrong pairing must not be blamed on every one after it.
                        foreach (string b in SimInvariants.Check(map, home)) if (seen.Add(b)) harmed.Add(pair + ": " + b);
                    }
                    catch (Exception e)
                    {
                        string where = e.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
                        thrown.Add(pair + ": " + e.GetType().Name + " " + where);
                        sb.Append(pair).Append(": THREW ").Append(e.GetType().Name).Append('\n');
                        // Leave the world as a player would find it after a crash was caught: nobody still
                        // holding the order that threw.
                        subject.jobs?.EndCurrentJob(JobCondition.Errored, startNewJob: false);
                    }
                    MapCommands.CancelOrder(subject.thingIDNumber);
                }
            }
            output.WriteLine(sb.ToString());
            Assert.True(thrown.Count == 0 && harmed.Count == 0,
                "Orders that crashed the tick:\n" + string.Join("\n", thrown)
                + "\n\nOrders that left the world wrong:\n" + string.Join("\n", harmed));
        }

        private static void Start(Pawn subject, JobDef job, LocalTargetInfo target) =>
            subject.jobs.StartJob(new Job(job, target) { playerForced = true }, JobCondition.InterruptForced);

        /// <summary>
        /// The order command takes the orders a person can be given and nothing else. A job outside that list
        /// is the simulation's name for something a pawn does (being sick, a raider leaving over the edge), and
        /// reaching it through the order command is how "leave the map" lost a citizen for good and "eat" aimed
        /// at a neighbour removed them from the world. Each is refused, with the orders there are in its reason.
        /// </summary>
        [Fact]
        public void Only_the_orders_a_person_can_be_given_are_accepted()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "only-real-orders", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            Pawn subject = home.Citizens.First(p => p.Spawned && !p.Dead
                && p.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult);
            Pawn other = home.Citizens.First(p => p.Spawned && !p.Dead && p != subject);
            var offered = new HashSet<string>(LeverCatalogue.OrderableJobs().Select(j => j.DefName));
            Assert.NotEmpty(offered);

            var wrong = new List<string>();
            foreach (JobDef job in DefDatabase<JobDef>.AllDefsListForReading)
            {
                MapCommandResult r = MapCommands.OrderJob(subject.thingIDNumber, job.defName, other.thingIDNumber);
                bool accepted = r.Outcome == MapCommandOutcome.Done;
                if (offered.Contains(job.defName) != accepted) wrong.Add(job.defName + ": " + r.Outcome + " " + r.Reason);
                if (!accepted && !r.Reason.Contains("not something a person can be told to do")) wrong.Add(job.defName + ": reason " + r.Reason);
                MapCommands.CancelOrder(subject.thingIDNumber);
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.Equal(MapCommandOutcome.Refused, MapCommands.OrderJob(subject.thingIDNumber, "ExitMap", subject.Position).Outcome);
            Assert.True(subject.Spawned && other.Spawned);
        }

        /// <summary>Citizens neither on the map, nor dead, nor carried by someone on it: lifted out of the world
        /// by an order that took them for something it could pick up.</summary>
        private static IEnumerable<string> Vanished(CoreMap map, List<Pawn> present)
        {
            var carried = new HashSet<Thing>(map.mapPawns.AllPawnsSpawned
                .Select(p => p.carryTracker?.CarriedThing).Where(t => t != null)!);
            foreach (Pawn p in present)
            {
                if (p.Dead || p.Spawned || carried.Contains(p)) continue;
                if (p.Map == null && p.Destroyed) yield return p.Label + " destroyed though alive";
                else yield return p.Label + " is nowhere: not on the map, not dead, not carried";
            }
        }

        /// <summary>
        /// Leaving the map is how a raid ends, and the job that does it took whoever reached its cell off the map
        /// with no way back. A player's order to "leave" walked a citizen to the edge and lost them for good: not
        /// dead, not anywhere, and with no caravan to bring them home. The order command no longer takes it, and
        /// the job itself, handed to a citizen as an order, now walks there and stops.
        /// </summary>
        [Fact]
        public void A_citizen_ordered_off_the_edge_of_the_map_stays_in_the_settlement()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "ordered-off-the-edge", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            Pawn walker = home.Citizens.First(p => p.Spawned && !p.Dead
                && p.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult);
            IntVec3 edge = global::SimWorld.AI.ApproachUtility.BestExitCell(walker, map, 40);
            Assert.True(edge.IsValid, "test setup: no reachable edge cell");

            Start(walker, DefDatabase<JobDef>.GetNamed("ExitMap"), new LocalTargetInfo(edge));
            bool arrived = false;
            for (int i = 0; i < 12000 && walker.Spawned; i++)
            {
                game.TickManager.DoSingleTick();
                if (walker.Spawned && walker.Position == edge) arrived = true;
            }
            for (int i = 0; i < 60; i++) game.TickManager.DoSingleTick();

            Assert.True(walker.Spawned && walker.Map == map, walker.Label + " walked off the map on the player's order and is gone");
            Assert.True(arrived, "test setup: the walker never reached the edge, now at " + walker.Position + " doing "
                + (walker.jobs?.curJob?.def.defName ?? "nothing") + ", edge " + edge);
        }

        private static IntVec3 NearbyOpenCell(CoreMap map, Pawn near)
        {
            for (int r = 2; r < 20; r++)
            {
                foreach (IntVec3 c in GenRadial.RadialCellsAround(near.Position, r, true))
                {
                    if (GenGrid.InBounds(c, map) && GenGrid.Standable(c, map) && map.thingGrid.ThingsListAt(c).Count == 0) return c;
                }
            }
            return near.Position;
        }
    }
}
