using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;

namespace SimWorld.AI.Group
{
    /// <summary>
    /// Field burning (backlog 82, tension blueprint C3; SimWorld's own). The band has come to hurt the town, not to
    /// take it: it goes for the standing crops with torches (<see cref="JobDriver_TorchCrop"/>, the ordinary fire
    /// code, so the town's firefighters can beat it out and the wind can carry it), and once the fields are alight it
    /// runs. The loss is food: a burned field shows up months later as a hungry spring.
    /// <para/>
    /// <b>The real-world shape.</b> The chevauchées of the Hundred Years' War (Edward III in 1346, the Black Prince in
    /// 1355) burned crops, mills and barns across whole provinces to break a lord's revenue and his people's will,
    /// and Thucydides' Spartans cut and burned Attica's grain year after year. A small band did the same on a smaller
    /// scale: a torch in a ripe field costs one man a moment and a town its winter.
    /// <para/>
    /// Phases: <see cref="RaidShapeDutyDefOf.RaidBurnFields"/> until the band has set <see cref="TorchesWanted"/>
    /// fires, there is nothing standing left to burn, or <see cref="BurnTicks"/> pass; then
    /// <see cref="LordToil_ExitMap"/>. A band that loses half its number still breaks and runs.
    /// </summary>
    public sealed class LordJob_BurnFields : LordJob_RaidShape
    {
        /// <summary>The band gives itself this long among the fields before it goes, torches set or not: two hours.</summary>
        public const int BurnTicks = 2 * GenDate.TicksPerHour;

        private int cropsAtStart;
        private int torched;

        /// <summary>For Scribe.</summary>
        public LordJob_BurnFields()
        {
        }

        public LordJob_BurnFields(Faction raiders, Faction? town, Map.Map map) : base(raiders, town)
        {
            cropsAtStart = Director.RaidShapes.StandingCropCount(map);
        }

        /// <summary>Fires the band has set.</summary>
        public int Torched => torched;

        /// <summary>Standing crop plants when the band arrived.</summary>
        public int CropsAtStart => cropsAtStart;

        /// <summary>Fires the band means to set before it runs: one a raider, at least two.</summary>
        public static int TorchesWanted(int came) => System.Math.Max(2, came);

        /// <summary>A raider put a torch to a crop (<see cref="JobDriver_TorchCrop"/>).</summary>
        public void Notify_Torched() => torched++;

        public override StateGraph CreateGraph()
        {
            var graph = new StateGraph();
            var burn = new LordToil_RaidDuty(RaidShapeDutyDefOf.RaidBurnFields);
            graph.AddToil(burn);
            var exit = new LordToil_ExitMap();
            graph.AddToil(exit);

            var away = new Transition(burn, exit);
            away.AddTrigger(new Trigger_Check(l => torched >= TorchesWanted(l.numPawnsEverGained)
                || (l.Map != null && Director.RaidShapes.StandingCropCount(l.Map, unburntOnly: true) == 0)));
            away.AddTrigger(new Trigger_TicksPassed(BurnTicks));
            graph.AddTransition(away);
            return graph;
        }

        protected override string? TakenSentence(Lord lord)
        {
            if (torched == 0) return "They never got a torch to the fields.";
            int standing = lord.Map == null ? cropsAtStart : Director.RaidShapes.StandingCropCount(lord.Map);
            int lost = System.Math.Max(0, cropsAtStart - standing);
            string places = torched == 1 ? "in one place" : "in " + torched + " places";
            return lost > 0
                ? "They set the fields alight " + places + "; " + lost + " of " + cropsAtStart + " crop plants had burned by the time they were gone."
                : "They set the fields alight " + places + ", but no crop had burned by the time they were gone.";
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cropsAtStart, "cropsAtStart");
            Scribe_Values.Look(ref torched, "torched");
        }
    }
}
