using SimWorld.Health;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>
    /// In killing heat, break off whatever outdoor job is running and get into the shade (backlog 94 and 107). The
    /// constant think tree's second tier, below the fight tier.
    /// <para/>
    /// <b>Why.</b> <see cref="JobGiver_SeekShade"/> sits in the main tree, and the main tree is only asked when a job
    /// ends. A woodcutter who started a long felling job in the cool of the morning was still felling at noon in
    /// 54 °C, and the shade tier never heard about it until the tree was down. The Dec 18 round-6 playtests logged 38
    /// people with heatstroke out in the open, 20 of them on a wander and the rest at work or asleep, while the shade
    /// giver above them waited for their jobs to finish.
    /// <para/>
    /// <b>The blueprint is real life.</b> Field workers in the hottest countries stop at midday: the siesta, and the
    /// midday bans on outdoor work that Gulf states and southern Europe enforce in summer. Nobody waits to finish the
    /// row first. So a pawn standing out under the sky breaks off when the air alone would build heatstroke even in
    /// the shade (past its safe maximum by <see cref="HeatRelief.ShadeDegrees"/>, about 40 °C for an unclothed
    /// adult), or once heatstroke has reached <see cref="TemperatureInjuryStage.Minor"/>. It then does what the shade
    /// tier would have given it (<see cref="JobGiver_SeekShade.ShadeJob"/>): the coolest room or roof within reach,
    /// or a rest where it stands.
    /// <para/>
    /// <b>Why that line and not the shade tier's own.</b> The shade tier keeps a pawn in the shade while the air less
    /// the shade is past the safe maximum, so a pawn this breaks off stays off. Between the safe maximum and that
    /// line a pawn in the shade feels it cool enough to work and goes out again, and the main tree sends it back in
    /// when the job ends: the work-and-rest cycle field workers keep in the merely hot hours. Breaking off there too
    /// would send the pawn in and out every second. Above the line, people rest out the worst hours, then go back
    /// to work as the evening cools, as they do.
    /// <para/>
    /// <b>What it leaves alone.</b> Eating, sleeping and already resting (those rest the body,
    /// <see cref="HeatRelief.IsResting"/>); the walk to shade itself; fire, urgent tending, rescue, feeding the
    /// helpless and keeping a child warm or cooling one (<see cref="JobDriver_CoolChild"/> carries the child into the
    /// shade first, so the two are there together), which outrank the heat in the main tree too; carrying anybody; anyone
    /// under a roof (the shade tier handles them when their job ends); anyone in a mental state (their own tier
    /// sends them to shade); and a pawn on a band's duty, a raider or a visitor, which the main tree never sends to
    /// shade either. The constant tree's own gate already keeps jobs that may not be thrown away.
    /// <para/>
    /// <b>Era.</b> None: shade under a roof is there from the first hut.
    /// </summary>
    public sealed class JobGiver_HeatBreak : ThinkNode_JobGiver
    {
        protected override Job? TryGiveJob(Pawn pawn) => ShouldBreak(pawn) ? JobGiver_SeekShade.ShadeJob(pawn) : null;

        /// <summary>Whether <paramref name="pawn"/> should break off what it is doing for the shade now.</summary>
        public static bool ShouldBreak(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Downed || pawn.Dead || TemperatureDefOf.Heatstroke == null) return false;
            Map.Map map = pawn.Map!;
            // Cheapest first: this runs for every pawn every ConstantThinkTreeTuning.IntervalTicks.
            if (map.roofGrid.Roofed(pawn.Position)) return false;
            // Heat builds heatstroke from the first interval past the safe maximum, so a body with none is not
            // heating: nothing below costs anything on an ordinary day.
            Hediff? heatstroke = pawn.health.hediffSet.GetFirstHediffOfDef(TemperatureDefOf.Heatstroke);
            if (heatstroke == null) return false;
            if (pawn.InMentalState || pawn.mindState?.duty != null) return false;
            if (pawn.carryTracker?.CarriedThing is Pawn) return false;
            if (!MayBreakOff(pawn.jobs?.curJob?.def)) return false;

            if (heatstroke.CurStageIndex >= (int)TemperatureInjuryStage.Minor) return true;
            float air = TemperatureInjuryUtility.AmbientTemperature(pawn);
            return air - HeatRelief.ShadeDegrees > TemperatureInjuryUtility.SafeTemperatureRange(pawn).max;
        }

        /// <summary>Whether a job may be broken off for the heat: none (nothing to break), or anything that is not
        /// rest, the walk to shade, or one of the duties that outrank the heat.</summary>
        public static bool MayBreakOff(JobDef? job)
        {
            if (job == null) return true;
            return job != JobDefOf.LayDown
                && job != JobDefOf.Ingest
                && job != SafeTemperatureJobDefOf.Wait_SafeTemperature
                && job != SafeTemperatureJobDefOf.GotoSafeTemperature
                && job != TakeCoverJobDefOf.GotoTakeCover
                && job != TakeCoverJobDefOf.Wait_TakeCover
                && job != FireJobDefOf.BeatFire
                && job != JobDefOf.TendPatient
                && job != JobDefOf.FeedPatient
                && job != JobDefOf.Rescue
                && job != KeptCloseDefOf.KeepChildWarm
                && job != ChildCoolingDefOf.CoolChild
                && job != CombatAIDefOf.AttackMelee
                && job != CombatAIDefOf.AttackStatic;
        }
    }
}
