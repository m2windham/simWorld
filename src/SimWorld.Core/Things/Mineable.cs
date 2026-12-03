using System;

using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Work;

namespace SimWorld.Things
{
    /// <summary>
    /// Natural rock and ore veins: the things a miner digs out (RimWorld: <c>Verse.Mineable</c>). The
    /// <c>thingClass</c> every Def under <c>BaseNaturalRock</c> now carries, so the yield lives on the thing
    /// being mined rather than in the job driver — the same shape <see cref="Building.Plant.Harvest"/> uses
    /// for crops, and for the same reason: one place spawns the yield, whoever asked for it.
    ///
    /// <para/><b>Scope.</b> RimWorld's <c>Mineable</c> also yields on <c>Kill</c> (a bomb collapsing a vein
    /// pays out, minus the miner's share). That path is deliberately not ported: every shipped mineable Def
    /// sets <c>destroyable=false</c> — natural rock is removed by mining and by nothing else, as
    /// <c>Buildings_Natural.xml</c>'s own comment says — so a <c>Kill</c> arm would be a branch no shipped
    /// content can reach. Map generation's own <c>Destroy()</c> calls (carving caves, replacing rock with a
    /// vein) pass <see cref="DestroyMode.Vanish"/> and so pay nothing, which is what you want: a map should
    /// not generate with the rubble of its own generation lying on it.
    /// </summary>
    public class Mineable : Thing
    {
        /// <summary>
        /// How much of the vein has been credited to its miners so far, 0 to about 1 (RimWorld:
        /// <c>Mineable.yieldPct</c>): the sum over every pick hit of <c>damage ÷ MaxHitPoints × the miner's
        /// MiningYield</c>. A master miner who digs a whole wasteable vein credits about 1 and so recovers it
        /// all; a beginner a bit over a third; two miners each exactly the part they dug. Saved with the rock,
        /// so a vein half-dug when the game is saved is half-credited when it is loaded, the same way its
        /// hit points are.
        /// </summary>
        private float yieldPct;

        /// <summary>What this rock has credited to its miners so far. Only a pick hit adds to it.</summary>
        public float YieldPct => yieldPct;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref yieldPct, "yieldPct", 0f);
        }

        /// <summary>
        /// A pick hit from a pawn is credited before it is applied (RimWorld: <c>Mineable.PreApplyDamage</c>,
        /// where a <c>Mining</c> hit from a <c>Pawn</c> instigator on a vein whose yield is wasteable calls
        /// <see cref="Notify_TookMiningDamage"/>). This port has no <c>PreApplyDamage</c> hook, so the credit
        /// is taken at the top of <see cref="TakeDamage"/> instead.
        /// </summary>
        public override DamageResult TakeDamage(DamageInfo dinfo)
        {
            if (dinfo == null) throw new ArgumentNullException(nameof(dinfo));
            if (!Destroyed
                && def.mineableThing != null
                && def.mineableYieldWasteable
                && dinfo.Def == MiningDamageDefOf.Mining
                && dinfo.Instigator is Pawn miner)
            {
                Notify_TookMiningDamage((int)Math.Round(dinfo.Amount, MidpointRounding.AwayFromZero), miner);
            }
            return base.TakeDamage(dinfo);
        }

        /// <summary>
        /// Credits <paramref name="miner"/> with <paramref name="amount"/> hit points of this rock (RimWorld:
        /// <c>Mineable.Notify_TookMiningDamage</c>): never more than the rock has left, as a fraction of its
        /// full toughness, scaled by how much of a vein that miner recovers.
        /// </summary>
        public void Notify_TookMiningDamage(int amount, Pawn miner)
        {
            if (miner == null) throw new ArgumentNullException(nameof(miner));
            int max = MaxHitPoints;
            if (max <= 0) return;
            int dug = Math.Min(amount, HitPoints);
            if (dug <= 0) return;
            yieldPct += (float)dug / max * miner.GetStatValue(MiningStatDefOf.MiningYield);
        }

        /// <summary>
        /// Removes this as a finished act of mining and drops what it holds (RimWorld:
        /// <c>Mineable.DestroyMined</c>). Position and map are read before the destroy, because destroying
        /// de-spawns first and a de-spawned Thing no longer knows where it was.
        /// <para/>The miner's skill is not credited here: as in RimWorld, mining is learned one tick at a time
        /// while the pick swings (<see cref="AI.JobDriver_Mine.LearnXpPerTick"/>). The yield follows the credit
        /// the pick hits left on the rock; a rock taken out with no hit credited at all (a direct call, with no
        /// job) falls back to <paramref name="miner"/>'s own <c>MiningYield</c>, or the full vein for nobody.
        /// </summary>
        public void DestroyMined(Pawn? miner)
        {
            Map.Map? map = Map;
            IntVec3 pos = Position;
            bool credited = yieldPct > 0f;

            Destroy(DestroyMode.KillFinalize);
            TrySpawnYield(map, pos, credited ? null : miner, credited);
        }

        /// <summary>
        /// Spawns <c>def.mineableThing</c> in the freed cell, in the amount
        /// <see cref="MineableUtility.YieldFromCredit"/> (or, uncredited, <see cref="MineableUtility.YieldFor"/>) decides (RimWorld: <c>Mineable.TrySpawnYield</c>). A def
        /// with no yield, or a drop-chance roll that came up empty, simply leaves the cell clear — mining a
        /// rock out is worth doing for the space either way.
        /// </summary>
        private void TrySpawnYield(Map.Map? map, IntVec3 pos, Pawn? miner, bool credited)
        {
            if (map == null) return;

            int count = credited
                ? MineableUtility.YieldFromCredit(def, yieldPct, Rand.Current)
                : MineableUtility.YieldFor(def, miner, Rand.Current);
            if (count <= 0) return;

            Thing stack = ThingMaker.MakeThing(def.mineableThing!);
            stack.stackCount = count;
            GenSpawn.Spawn(stack, pos, map);
        }
    }
}
