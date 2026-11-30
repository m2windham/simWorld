using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using SimWorld.Defs;
using SimWorld.God.View;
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
    /// Every order the host offers, aimed at every kind of thing a player can click. The host sends an order at
    /// whoever or whatever stands on the clicked cell (<c>OrdersPanel</c>: "a Thing job takes someone other than
    /// the subject standing there"), so a misclick aims "mine" at a neighbour and "hunt" at a child. The command
    /// takes any target on purpose and leaves the job to fail if it cannot be done; this checks that it does
    /// fail, rather than doing something to the wrong kind of thing.
    /// </summary>
    [Collection("GlobalDefs")]
    public class OrderTargetMatrixTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public OrderTargetMatrixTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        internal static Dictionary<string, Thing> TargetsOn(CoreMap map, Settlement home, Pawn subject)
        {
            var targets = new Dictionary<string, Thing>();
            List<Pawn> others = home.Citizens.Where(p => p.Spawned && p.Map == map && p != subject && !p.Dead).ToList();
            targets["self"] = subject;
            if (others.Count > 0) targets["citizen"] = others.OrderBy(p => p.Position.DistanceToSquared(subject.Position)).First();
            Pawn? child = others.FirstOrDefault(p => p.ageTracker?.CurLifeStage?.developmentalStage != DevelopmentalStage.Adult);
            if (child != null) targets["child"] = child;
            IReadOnlyList<Thing> all = map.listerThings.AllThings;
            Thing? animal = all.OfType<Pawn>().FirstOrDefault(p => !p.RaceProps.Humanlike && !p.Dead);
            if (animal != null) targets["animal"] = animal;
            Thing? plant = all.Where(t => t.def.plant != null).OrderBy(t => t.Position.DistanceToSquared(subject.Position)).FirstOrDefault();
            if (plant != null) targets["plant"] = plant;
            Thing? item = all.Where(t => t.def.category == ThingCategory.Item).OrderBy(t => t.Position.DistanceToSquared(subject.Position)).FirstOrDefault();
            if (item != null) targets["item"] = item;
            Thing? built = all.Where(t => t.def.category == ThingCategory.Building && !t.def.mineable && t.Faction != null && !(t is global::SimWorld.Building.Blueprint) && !(t is global::SimWorld.Building.Frame))
                .OrderBy(t => t.Position.DistanceToSquared(subject.Position)).FirstOrDefault();
            if (built != null) targets["building"] = built;
            Thing? rock = all.Where(t => t.def.mineable).OrderBy(t => t.Position.DistanceToSquared(subject.Position)).FirstOrDefault();
            if (rock != null) targets["rock"] = rock;
            return targets;
        }

        /// <summary>The only pairings where the order's whole point is to remove its target.</summary>
        private static readonly HashSet<string> MeantToRemove = new HashSet<string>
        {
            "Mine -> rock", "CutPlant -> plant", "Harvest -> plant", "Hunt -> animal",
        };

        [Fact]
        public void Every_offered_order_at_every_kind_of_target_harms_only_what_it_is_for()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "order-matrix", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement home = game.CivilizationTarget.Seat!;
            GodCommands.OpenSettlement(home.tile);
            CoreMap map = home.InteriorMap!;
            // The settlement's own hunters stay home, so the only hunting on this map is the order under test.
            // Since the town hunts for hides as well as meat (LeatherHunting), a hunter out for leather shot the
            // matrix's animal inside a later order's window and the death was read as that order's doing.
            map.designationManager.SetSettlementInitiative(global::SimWorld.Designations.PlayerDesignationDefOf.Hunt, false);
            for (int i = 0; i < 200; i++) game.TickManager.DoSingleTick();

            var sb = new StringBuilder();
            var wrong = new List<string>();
            int k = 0;
            Func<Pawn> nextSubject = () =>
            {
                List<Pawn> adults = home.Citizens.Where(p => p.Spawned && !p.Dead && !p.Destroyed && !p.Downed
                    && p.ageTracker?.CurLifeStage?.developmentalStage == DevelopmentalStage.Adult).ToList();
                return adults[k++ % adults.Count];
            };
            foreach (OrderableJob job in LeverCatalogue.OrderableJobs())
            {
                if (job.Target != OrderTargetKind.Thing) continue;
                Pawn subject0 = nextSubject();
                foreach (KeyValuePair<string, Thing> kv in TargetsOn(map, home, subject0))
                {
                    Pawn subject = kv.Key == "self" ? subject0 : nextSubject();
                    Thing t = kv.Key == "self" ? subject : kv.Value;
                    if (t.Destroyed) continue;
                    var before = home.Citizens.ToDictionary(p => p, p => (p.Dead, p.Destroyed, p.health.hediffSet.hediffs.Count));
                    int hediffs = t is Pawn tp ? tp.health.hediffSet.hediffs.Count : 0;
                    MapCommandResult r = MapCommands.OrderJob(subject.thingIDNumber, job.DefName, t.thingIDNumber);
                    for (int i = 0; i < 2000; i++) game.TickManager.DoSingleTick();
                    string after = t.Destroyed ? "DESTROYED" : t is Pawn p2 && p2.Dead ? "DEAD" : t is Pawn p3 && p3.health.hediffSet.hediffs.Count > hediffs ? "HURT(+" + (p3.health.hediffSet.hediffs.Count - hediffs) + ")" : "ok";
                    var harmed = home.Citizens.Where(p => before.ContainsKey(p) && ((p.Dead && !before[p].Dead) || (p.Destroyed && !before[p].Destroyed))).Select(p => p.Label).ToList();
                    List<string> bad = SimInvariants.Check(map, home);
                    sb.Append(job.DefName).Append(" -> ").Append(kv.Key).Append(" (").Append(t.def.defName).Append("): ")
                        .Append(r.Outcome).Append(", ").Append(after)
                        .Append(", subject job now ").Append(subject.jobs?.curJob?.def.defName ?? "none")
                        .Append(harmed.Count > 0 ? " LOST: " + string.Join(",", harmed) : "")
                        .Append(bad.Count > 0 ? " INVARIANT: " + string.Join("; ", bad.Take(3)) : "").Append('\n');
                    string pair = job.DefName + " -> " + kv.Key;
                    bool removed = after == "DESTROYED" || after == "DEAD";
                    // An item can leave by ordinary means within the window (eaten, hauled into another stack);
                    // the cell is still checked for invariants and lost citizens.
                    // A refused order did nothing, so nothing that happened in its window is its doing.
                    bool refused = r.Outcome == MapCommandOutcome.Refused;
                    if (removed && !refused && kv.Key != "item" && !MeantToRemove.Contains(pair)) wrong.Add(pair + ": " + after);
                    if (harmed.Count > 0) wrong.Add(pair + ": lost " + string.Join(",", harmed));
                    if (bad.Count > 0) wrong.Add(pair + ": " + string.Join("; ", bad.Take(3)));
                    MapCommands.CancelOrder(subject.thingIDNumber);
                }
            }
            output.WriteLine(sb.ToString());
            Assert.True(wrong.Count == 0, "Orders that did something to the wrong kind of thing:\n" + string.Join("\n", wrong) + "\n\nAll:\n" + sb);
        }
    }
}
