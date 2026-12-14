using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// Backlog 120: the rescue giver offers the scan only the downed, where it offered every pawn on the map and let
    /// <see cref="WorkGiver_RescueDowned.HasJobOnThing"/> turn the rest away. These pin that the scan still chooses the
    /// patient the old offer led it to: the nearest that has a job, the earliest on the map's list on a tie.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RescueScanTests : ContentTestBase
    {
        public RescueScanTests(CoreContentFixture content) : base(content)
        {
        }

        private static WorkGiver_RescueDowned Giver() =>
            (WorkGiver_RescueDowned)DefDatabase<WorkGiverDef>.GetNamed("DoctorRescue").Worker;

        private Pawn Spawn(CoreMap map, Faction faction, IntVec3 cell, string name, bool downed = false)
        {
            Pawn p = NewHuman(name);
            p.faction = faction;
            GenSpawn.Spawn(p, cell, map);
            if (downed) p.health.ForceDowned = true;
            return p;
        }

        /// <summary>Three rescuers; patients downed on open ground at equal and unequal distances from them, one already
        /// in a bed, one of another faction; people on their feet among them; a body; three beds.</summary>
        private (CoreMap Map, List<Pawn> Rescuers) Scene()
        {
            var map = new CoreMap(24, 24, TerrainDefOf.Soil);
            var home = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Home", "F_Home");
            var other = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Other", "F_Other");
            Find.FactionManager.Add(home);
            Find.FactionManager.Add(other);

            var rescuers = new List<Pawn>
            {
                Spawn(map, home, new IntVec3(10, 0, 10), "Rescuer A"),
                Spawn(map, home, new IntVec3(2, 0, 20), "Rescuer B"),
                Spawn(map, home, new IntVec3(20, 0, 3), "Rescuer C"),
            };
            Spawn(map, home, new IntVec3(11, 0, 10), "Standing");
            // Equal distances from rescuer A: (12,10)/(10,12)/(8,10) at 4, and (13,11)/(11,13) at 10.
            Spawn(map, home, new IntVec3(12, 0, 10), "Down east", downed: true);
            Spawn(map, home, new IntVec3(10, 0, 12), "Down north", downed: true);
            Spawn(map, other, new IntVec3(8, 0, 10), "Stranger down", downed: true);
            Spawn(map, home, new IntVec3(13, 0, 11), "Down far east", downed: true);
            Spawn(map, home, new IntVec3(11, 0, 13), "Down far north", downed: true);
            Spawn(map, home, new IntVec3(4, 0, 18), "Standing west");
            Pawn body = Spawn(map, home, new IntVec3(15, 0, 15), "Body", downed: true);
            body.health.Kill(null, null);

            foreach (IntVec3 c in new[] { new IntVec3(1, 0, 1), new IntVec3(22, 0, 22), new IntVec3(5, 0, 5) })
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Bed")), c, map);
            }
            // One patient already lies in a bed that is nobody's: carried nowhere further.
            Thing bed = map.listerThings.ThingsOfDef(DefDatabase<ThingDef>.GetNamed("Bed")).First(b => b.Position == new IntVec3(5, 0, 5));
            Spawn(map, home, bed.Position, "Down in bed", downed: true);
            return (map, rescuers);
        }

        /// <summary>The choice the old offer of every pawn led the scan to: the nearest accepted, the earliest-listed on a tie.</summary>
        private static Pawn? OldChoice(CoreMap map, Pawn rescuer, WorkGiver_RescueDowned giver)
        {
            Pawn? best = null;
            int bestDist = int.MaxValue;
            IReadOnlyList<Pawn> all = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < all.Count; i++)
            {
                int d = (all[i].Position - rescuer.Position).LengthHorizontalSquared;
                if (d >= bestDist || !giver.HasJobOnThing(rescuer, all[i])) continue;
                best = all[i];
                bestDist = d;
            }
            return best;
        }

        [Fact]
        public void The_rescue_scan_picks_the_patient_the_old_offer_led_it_to()
        {
            (CoreMap map, List<Pawn> rescuers) = Scene();
            WorkGiver_RescueDowned giver = Giver();
            int chosen = 0;
            foreach (Pawn rescuer in rescuers)
            {
                Pawn? old = OldChoice(map, rescuer, giver);
                Job? job = WorkGiverScanUtility.TryFindJobOnScanner(rescuer, giver);
                Assert.Same(old, job?.GetTarget(TargetIndex.A).Thing);
                if (old != null) chosen++;
            }
            Assert.True(chosen >= 2, "the scene gives most rescuers somebody to carry");
        }

        [Fact]
        public void The_offer_is_the_old_one_less_only_those_it_would_refuse_first()
        {
            (CoreMap map, List<Pawn> rescuers) = Scene();
            WorkGiver_RescueDowned giver = Giver();
            foreach (Pawn rescuer in rescuers)
            {
                List<Thing> offered = giver.PotentialWorkThingsGlobal(rescuer).ToList();
                List<Thing> old = map.mapPawns.AllPawnsSpawned.Cast<Thing>().ToList();
                // In the old order, every pawn left out refused, and every pawn the old offer had a job on kept.
                Assert.Equal(old.Where(offered.Contains).ToList(), offered);
                foreach (Thing t in old.Where(t => !offered.Contains(t))) Assert.False(giver.HasJobOnThing(rescuer, t));
                Assert.Contains(offered, t => giver.HasJobOnThing(rescuer, t));
                Assert.DoesNotContain(rescuer, offered);
            }
        }
    }
}
