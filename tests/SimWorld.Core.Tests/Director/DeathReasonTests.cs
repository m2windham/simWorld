using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A death in the chronicle says why it happened (<see cref="DeathReason"/>, kept on
    /// <see cref="ChronicleEntry.reason"/> and read through <see cref="ChronicleLine.Reason"/>): who struck the
    /// blow and for whom, or what finally finished them and the event that set it going.
    ///
    /// <para/>Asserted on the parts a player reads the sentence for — the dead person's name, the hand behind it,
    /// the event — rather than on whole sentences, so the wording can be improved without these tests
    /// pretending it was a mechanic.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DeathReasonTests : ContentTestBase
    {
        public DeathReasonTests(CoreContentFixture content) : base(content)
        {
            Ablation.Clear();
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private const string RaidersName = "the Rough";

        private static void CivilizationOf(params Pawn[] members)
        {
            var target = new CivilizationTarget(Find.Storyteller);
            target.pawns.AddRange(members);
        }

        private static Faction Raiders() =>
            new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), RaidersName, "F_Rough");

        private static Pawn Raider()
        {
            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            Assert.True(worker.TryExecute(new IncidentParms { target = new CivilizationTarget(), points = 300f, faction = Raiders() }));
            return worker.LastRaidPawns![0];
        }

        private static BodyPartRecord Part(Pawn p, string label) =>
            p.RaceProps.body!.GetPartByLabel(label) ?? throw new InvalidOperationException("no part " + label);

        private static void Hit(Pawn victim, Pawn? by, string damage, float amount, string part)
        {
            DamageDef def = DefDatabase<DamageDef>.GetNamed(damage);
            def.Worker.Apply(new DamageInfo(def, amount, 0f, by, Part(victim, part)), victim);
        }

        private static ChronicleEntry DeathEntryOf(Pawn pawn) =>
            Find.Storyteller.Chronicle.Single(e => e.deathCause != null && e.involvedThingIds != null && e.involvedThingIds.Contains(pawn.thingIDNumber));

        private static string ReasonOf(Pawn pawn)
        {
            string? reason = DeathEntryOf(pawn).reason;
            Assert.False(string.IsNullOrWhiteSpace(reason), "the death of " + pawn.Label + " was kept with no reason");
            Assert.StartsWith(pawn.Label, reason!);
            return reason!;
        }

        [Fact]
        public void A_citizen_shot_dead_by_a_raider_is_said_to_have_been_killed_by_that_raider_and_their_people()
        {
            Pawn victim = NewHuman("Ash");
            CivilizationOf(victim);
            Pawn raider = Raider();

            Hit(victim, raider, "Bullet", 200f, "torso");
            Assert.True(victim.Dead);

            string reason = ReasonOf(victim);
            Assert.Contains("killed by", reason);
            Assert.Contains(raider.Label, reason);
            Assert.Contains(RaidersName, reason);
            Assert.Contains("raid", reason);   // the incident that sent the raider
        }

        /// <summary>The case the reason is for: down in a raid, bled out hours later with no blow at the end
        /// and nobody to ask. The sentence still names the raid.</summary>
        [Fact]
        public void A_citizen_who_bleeds_out_after_a_raid_is_said_to_have_bled_from_wounds_taken_in_it()
        {
            Pawn victim = NewHuman("Bryn");
            CivilizationOf(victim);
            Pawn raider = Raider();
            Hit(victim, raider, "Bullet", 35f, "left leg");
            Hit(victim, raider, "Bullet", 35f, "right leg");
            Assert.False(victim.Dead);

            for (int elapsed = 0; elapsed < 3 * GenDate.TicksPerDay && !victim.Dead; elapsed += 250) RunTicks(250, victim);
            Assert.True(victim.Dead);
            Assert.Same(HediffDefOf.BloodLoss, victim.health.DeathCauseHediff);

            string reason = ReasonOf(victim);
            Assert.Contains("bled to death", reason);
            Assert.Contains("during the raid", reason);
        }

        [Fact]
        public void A_citizen_who_starves_is_said_to_have_starved_and_blamed_on_nobody()
        {
            Pawn victim = NewHuman("Cal");
            CivilizationOf(victim);
            Hediff hunger = HediffMaker.MakeHediff(HediffDefOf.Malnutrition, victim);
            victim.health.AddHediff(hunger);
            victim.health.Kill(null, hunger);

            string reason = ReasonOf(victim);
            Assert.Contains("starved", reason);
            Assert.DoesNotContain("during", reason);
        }

        [Fact]
        public void An_animal_killer_is_named_by_its_kind()
        {
            Pawn dog = new Pawn(Husky, "husky7");
            string phrase = DeathReason.KillerPhrase(dog);
            Assert.DoesNotContain("husky7", phrase);   // a generated tag is not a name anybody gave it
            Assert.Matches("^an? ", phrase);
        }

        /// <summary>An unwatched raid kills with no blow and no wound to read. The resolver names the raid, so
        /// those deaths say who did it rather than "died of their injuries".</summary>
        [Fact]
        public void Everyone_an_unwatched_raid_kills_is_said_to_have_been_killed_in_that_raid()
        {
            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            int deaths = 0;
            for (int seed = 0; seed < 12 && deaths == 0; seed++)
            {
                Find.Storyteller = new global::SimWorld.Director.Storyteller();
                var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hollow" + seed, 0);
                var villagers = new List<Pawn>();
                for (int i = 0; i < 6; i++)
                {
                    Pawn v = NewHuman("Villager" + seed + "_" + i);
                    villagers.Add(v);
                    settlement.AddCitizen(v);
                }
                var target = new CivilizationTarget(Find.Storyteller);
                target.SetSettlements(new[] { settlement });

                Assert.True(worker.TryExecute(new IncidentParms { target = target, points = 800f, faction = Raiders() }));
                foreach (Pawn dead in villagers.Where(v => v.Dead))
                {
                    deaths++;
                    string reason = ReasonOf(dead);
                    Assert.Contains("in a raid by " + RaidersName, reason);
                    Assert.Contains("Hollow" + seed, reason);
                }
            }
            Assert.True(deaths > 0, "no raid in the sweep killed anybody, so the abstract path is untested");
        }

        [Fact]
        public void A_reason_scope_ends_with_its_block_and_the_outer_one_wins()
        {
            Pawn alone = NewHuman("Dov");
            alone.health.Kill(null, null);

            using (DeathReason.During("in the flood"))
            {
                using (DeathReason.During("in the storm"))
                {
                    Assert.Contains("in the flood", DeathReason.Describe(alone, null, null));
                }
                Assert.Contains("in the flood", DeathReason.Describe(alone, null, null));
            }
            Assert.DoesNotContain("in the flood", DeathReason.Describe(alone, null, null));
        }

        [Fact]
        public void The_god_view_chronicle_line_carries_the_reason()
        {
            Pawn victim = NewHuman("Eli");
            CivilizationOf(victim);
            Hit(victim, Raider(), "Bullet", 200f, "torso");

            ChronicleEntry entry = DeathEntryOf(victim);
            ChronicleLine line = ChronicleLine.Of(entry);
            Assert.Equal(entry.reason, line.Reason);

            // An entry from before reasons existed reads as no reason, not as an empty string to show.
            var old = new ChronicleEntry(0, "Death", "x", 0f);
            Assert.Null(ChronicleLine.Of(old).Reason);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_reason()
        {
            Pawn victim = NewHuman("Fen");
            CivilizationOf(victim);
            Hit(victim, Raider(), "Bullet", 200f, "torso");
            ChronicleEntry entry = DeathEntryOf(victim);

            string xml = Scribe.SaveToString(entry, "entry");
            ChronicleEntry loaded = Scribe.Load<ChronicleEntry>(xml, "entry", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(entry.reason, loaded.reason);
        }
    }
}
