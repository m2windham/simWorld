using System.Collections.Generic;
using System.Linq;

using SimWorld.AI;
using SimWorld.Combat;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Stats;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Thoughts;
using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// Backlog item 8, gear wears out (<see cref="ApparelWear"/>): worn pieces lose hit points by the day and
    /// from the blows they take, never fall off as they do, keep less warmth and stop less once worn, and the
    /// settlement's tailors and smiths replace them. Pinned as behaviour (a day takes the garment's rate, a hit
    /// wears the piece that took it, a worn coat is counted for a new one), not as the tuned figures.
    /// </summary>
    public class ApparelWearTests : ContentTestBase
    {
        public ApparelWearTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingWithComps Make(string def, string? stuff = null) =>
            (ThingWithComps)ThingMaker.MakeThing(Def(def), stuff == null ? null : Def(stuff));

        private static ThingWithComps Wearing(Pawn pawn, string def, string? stuff = null)
        {
            ThingWithComps piece = Make(def, stuff);
            pawn.apparel.Wear(piece);
            return piece;
        }

        private static void SetCondition(Thing thing, float fraction) =>
            thing.HitPoints = (int)System.Math.Round(thing.MaxHitPoints * fraction);

        private static CoreMap NewMap() => new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);

        // ---- Daily wear ----

        [Fact]
        public void Every_day_worn_takes_the_garments_own_rate_off_it()
        {
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            ThingWithComps parka = Wearing(pawn, "Apparel_Parka", "Cloth");
            int shirtMax = shirt.HitPoints, parkaMax = parka.HitPoints;

            for (int day = 0; day < 40; day++) pawn.apparel.TakeWearoutDamageForDay(day);

            float shirtExpected = 40 * Def("Apparel_Shirt").apparel!.wearPerDay;
            Assert.InRange(shirtMax - shirt.HitPoints, shirtExpected - 1f, shirtExpected + 1f);
            float parkaExpected = 40 * Def("Apparel_Parka").apparel!.wearPerDay;
            Assert.InRange(parkaMax - parka.HitPoints, parkaExpected - 1f, parkaExpected + 1f);
            // A shirt wears faster than a heavy coat: cloth worn against the skin every day goes first.
            Assert.True(shirtMax - shirt.HitPoints > parkaMax - parka.HitPoints);
        }

        [Fact]
        public void A_fractional_rate_is_spread_over_the_days_without_drawing_from_the_stream()
        {
            ThingWithComps parka = Make("Apparel_Parka", "Cloth");
            Rand.Current = new RandomStream(7);
            int total = 0;
            for (int day = 0; day < 100; day++) total += ApparelWear.WearForDay(parka, day);
            float drawn = Rand.Value;

            Rand.Current = new RandomStream(7);
            Assert.Equal(Rand.Value, drawn);
            float rate = Def("Apparel_Parka").apparel!.wearPerDay;
            Assert.InRange(total, rate * 100 - 1, rate * 100 + 1);
            // Deterministic: the same piece and day always wear the same.
            Assert.Equal(ApparelWear.WearForDay(parka, 37), ApparelWear.WearForDay(parka, 37));
        }

        [Fact]
        public void A_day_of_ticks_wears_what_a_citizen_has_on()
        {
            CoreMap map = NewMap();
            Pawn pawn = NewHuman();
            GenSpawn.Spawn(pawn, new IntVec3(4, 0, 4), map);
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            int before = shirt.HitPoints;

            RunTicks(3 * GenDate.TicksPerDay, pawn);

            // Three days at the shirt's rate, give or take the one hit point the fractional phase carries.
            float expected = 3 * Def("Apparel_Shirt").apparel!.wearPerDay;
            Assert.InRange(before - shirt.HitPoints, (int)expected, (int)expected + 1);
        }

        [Fact]
        public void Wear_leaves_a_worn_out_piece_on_as_rags_rather_than_destroying_it()
        {
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");

            for (int day = 0; day < 1000; day++) pawn.apparel.TakeWearoutDamageForDay(day);

            Assert.False(shirt.Destroyed);
            Assert.True(pawn.apparel.IsWorn(shirt));
            Assert.Equal(ApparelWear.FloorHitPoints(shirt), shirt.HitPoints);
            Assert.True(ApparelWear.IsRagged(shirt));
            // Rags still keep some warmth: nobody goes bare because a garment wore out.
            Assert.True(shirt.GetStatValue(DefDatabase<StatDef>.GetNamed("Insulation_Cold")) > 0f);
        }

        // ---- Combat wear ----

        [Fact]
        public void A_hit_wears_the_piece_that_took_it_and_spares_one_that_did_not()
        {
            Pawn pawn = NewHuman();
            ThingWithComps vest = Wearing(pawn, "Apparel_FlakVest", "Steel");
            ThingWithComps helmet = Wearing(pawn, "Apparel_SimpleHelmet", "Steel");
            int vestBefore = vest.HitPoints, helmetBefore = helmet.HitPoints;
            BodyPartRecord torso = pawn.RaceProps.body!.corePart!;

            Rand.Current = new RandomStream(3);
            DamageDef dmg = DamageDefOf.Cut;
            ArmorUtility.GetPostArmorDamage(pawn, 20f, 0f, torso, ref dmg, out _, out _);

            Assert.True(vest.HitPoints < vestBefore, "the vest took the blow and was not marked by it");
            Assert.Equal(helmetBefore, helmet.HitPoints);
        }

        [Fact]
        public void A_fight_marks_armour_far_more_than_a_day_of_wearing_it()
        {
            Pawn pawn = NewHuman();
            ThingWithComps mail = Wearing(pawn, "Apparel_ChainShirt", "Steel");
            int max = mail.HitPoints;
            BodyPartRecord torso = pawn.RaceProps.body!.corePart!;

            Rand.Current = new RandomStream(11);
            for (int i = 0; i < 5; i++)
            {
                DamageDef dmg = DamageDefOf.Cut;
                ArmorUtility.GetPostArmorDamage(pawn, 12f, 0f, torso, ref dmg, out _, out _);
            }
            int fromFight = max - mail.HitPoints;

            ThingWithComps idle = Make("Apparel_ChainShirt", "Steel");
            int fromDays = 0;
            for (int day = 0; day < 10; day++) fromDays += ApparelWear.WearForDay(idle, day);

            Assert.True(fromFight > fromDays, "five blows wore " + fromFight + ", ten days " + fromDays);
            Assert.False(mail.Destroyed);
        }

        [Fact]
        public void Battered_armour_is_never_hacked_off_its_wearer()
        {
            Pawn pawn = NewHuman();
            ThingWithComps helmet = Wearing(pawn, "Apparel_SimpleHelmet", "Steel");
            BodyPartRecord head = pawn.RaceProps.body!.AllParts.First(p => helmet.def.apparel!.CoversBodyPart(p));

            Rand.Current = new RandomStream(5);
            for (int i = 0; i < 300; i++)
            {
                DamageDef dmg = DamageDefOf.Blunt;
                ArmorUtility.GetPostArmorDamage(pawn, 30f, 0f, head, ref dmg, out _, out _);
            }

            Assert.False(helmet.Destroyed);
            Assert.True(pawn.apparel.IsWorn(helmet));
            Assert.Equal(ApparelWear.FloorHitPoints(helmet), helmet.HitPoints);
        }

        // ---- Condition ----

        [Fact]
        public void A_worn_coat_keeps_less_warmth_and_stops_less_and_a_sound_one_keeps_all_of_it()
        {
            StatDef cold = DefDatabase<StatDef>.GetNamed("Insulation_Cold");
            StatDef sharp = DefDatabase<StatDef>.GetNamed("ArmorRating_Sharp");
            ThingWithComps parka = Make("Apparel_Parka", "Cloth");
            float fullCold = parka.GetStatValue(cold), fullSharp = parka.GetStatValue(sharp);

            SetCondition(parka, 0.6f);
            Assert.Equal(fullCold, parka.GetStatValue(cold), 3);

            SetCondition(parka, 0.3f);
            float worn = parka.GetStatValue(cold);
            Assert.True(worn < fullCold);
            Assert.True(parka.GetStatValue(sharp) < fullSharp);

            SetCondition(parka, ApparelWear.FloorFraction);
            float rags = parka.GetStatValue(cold);
            Assert.True(rags < worn);
            Assert.True(rags > fullCold / 2f, "rags should still keep a good part of the warmth");
        }

        [Fact]
        public void A_threadbare_coat_leaves_its_wearer_feeling_the_cold_sooner()
        {
            StatDef comfyMin = DefDatabase<StatDef>.GetNamed("ComfyTemperatureMin");
            Pawn pawn = NewHuman();
            ThingWithComps parka = Wearing(pawn, "Apparel_Parka", "Cloth");
            float warm = pawn.GetStatValue(comfyMin);

            SetCondition(parka, ApparelWear.FloorFraction);

            Assert.True(pawn.GetStatValue(comfyMin) > warm);
        }

        [Fact]
        public void Only_rags_weigh_on_the_wearers_mood()
        {
            ThoughtWorker worker = DefDatabase<ThoughtDef>.GetNamed("ApparelThreadbare").Worker!;
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            Assert.False(worker.CurrentState(pawn).Active);

            SetCondition(shirt, 0.3f);
            Assert.False(worker.CurrentState(pawn).Active);

            SetCondition(shirt, 0.15f);
            Assert.True(worker.CurrentState(pawn).Active);
        }

        // ---- Replacement ----

        [Fact]
        public void A_citizen_in_a_worn_out_shirt_or_coat_is_counted_for_a_new_one_and_one_in_a_sound_one_is_not()
        {
            ThingDef shirtDef = Def("Apparel_Shirt"), parkaDef = Def("Apparel_Parka");
            Pawn sound = NewHuman("Sound");
            Wearing(sound, "Apparel_Shirt", "Cloth");
            Wearing(sound, "Apparel_Parka", "Cloth");
            Pawn worn = NewHuman("Worn");
            SetCondition(Wearing(worn, "Apparel_Shirt", "Cloth"), 0.15f);
            SetCondition(Wearing(worn, "Apparel_Parka", "Cloth"), 0.4f);

            Assert.False(OutfittingInitiative.WantsReplacing(sound, shirtDef));
            Assert.False(OutfittingInitiative.WantsReplacing(sound, parkaDef));
            Assert.True(OutfittingInitiative.WantsReplacing(worn, shirtDef));
            Assert.True(OutfittingInitiative.WantsReplacing(worn, parkaDef));
            Assert.Equal(1, OutfittingInitiative.Lacking(DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_Parka"), new[] { sound, worn }));
        }

        [Fact]
        public void A_shirt_under_half_is_replaced_and_changed_out_of_before_it_turns_to_rags()
        {
            ThingDef shirtDef = Def("Apparel_Shirt");
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            ThingWithComps spare = Make("Apparel_Shirt", "Cloth");

            SetCondition(shirt, 0.55f);
            Assert.False(OutfittingInitiative.WantsReplacing(pawn, shirtDef));
            Assert.True(JobGiver_OptimizeApparel.ApparelScoreGain(pawn, spare) < JobGiver_OptimizeApparel.MinScoreGainToCare);

            // Under half, well short of ragged: the tailor starts the new one and the wearer will change into it.
            // A plain shirt's own score would not carry it over the threshold until about a fifth.
            SetCondition(shirt, 0.45f);
            Assert.False(ApparelWear.IsRagged(shirt));
            Assert.True(OutfittingInitiative.WantsReplacing(pawn, shirtDef));
            Assert.True(JobGiver_OptimizeApparel.ApparelScoreGain(pawn, spare) >= JobGiver_OptimizeApparel.MinScoreGainToCare);

            // Never into a piece that is itself worn out.
            SetCondition(spare, 0.4f);
            Assert.True(JobGiver_OptimizeApparel.ApparelScoreGain(pawn, spare) < JobGiver_OptimizeApparel.MinScoreGainToCare);
        }

        [Fact]
        public void Leather_armour_waits_while_a_worn_out_parka_needs_the_same_hides()
        {
            CoreMap map = NewMap();
            var bench = (ThingWithComps)ThingMaker.MakeThing(Def("TableTailor"));
            GenSpawn.Spawn(bench, new IntVec3(8, 0, 8), map);
            Find.ResearchManager.FinishProject(DefDatabase<SimWorld.Research.ResearchProjectDef>.GetNamed("Tanning"));
            Pawn pawn = NewHuman();
            GenSpawn.Spawn(pawn, new IntVec3(2, 0, 2), map);
            ThingWithComps parka = Wearing(pawn, "Apparel_Parka", "Leather_Plain");
            var benches = new List<Thing> { bench };
            var citizens = new List<Pawn> { pawn };
            CoreRecipeDef hideArmour = DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_HideArmor");
            CoreRecipeDef mail = DefDatabase<CoreRecipeDef>.GetNamed("Make_Apparel_ChainShirt");

            Assert.False(ClothesFirst.HoldsBack(hideArmour, ClothesFirst.OwedToClothes(benches, citizens)));

            SetCondition(parka, 0.3f);
            HashSet<ThingDef> owed = ClothesFirst.OwedToClothes(benches, citizens);
            Assert.Contains(Def("Leather_Plain"), owed);
            Assert.True(ClothesFirst.HoldsBack(hideArmour, owed));
            // Mail takes metal, not hides: the coat does not hold the smith up.
            Assert.False(ClothesFirst.HoldsBack(mail, owed));
        }

        [Fact]
        public void Battered_mail_is_counted_for_the_smith_and_sound_mail_is_not()
        {
            ThingDef mailDef = Def("Apparel_ChainShirt");
            Pawn pawn = NewHuman();
            ThingWithComps mail = Wearing(pawn, "Apparel_ChainShirt", "Steel");
            Assert.Equal(0, Armoury.WouldWear(mailDef, new[] { pawn }));

            SetCondition(mail, 0.4f);
            Assert.Equal(1, Armoury.WouldWear(mailDef, new[] { pawn }));
        }

        [Fact]
        public void Changing_out_of_a_worn_out_shirt_cuts_it_up_and_a_sound_robe_is_left_for_someone_else()
        {
            CoreMap map = NewMap();
            Pawn pawn = NewHuman();
            GenSpawn.Spawn(pawn, new IntVec3(2, 0, 2), map);
            ThingWithComps oldShirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            SetCondition(oldShirt, 0.15f);
            ThingWithComps robe = Wearing(pawn, "Apparel_TribalRobe", "Leather_Plain");
            ThingWithComps newShirt = Make("Apparel_Shirt", "Cloth");
            GenSpawn.Spawn(newShirt, new IntVec3(5, 0, 2), map);
            ThingWithComps hideArmour = Make("Apparel_HideArmor", "Leather_Plain");
            GenSpawn.Spawn(hideArmour, new IntVec3(6, 0, 2), map);
            pawn.workSettings.DisableAll();
            pawn.mindState.nextApparelOptimizeTick = 0;

            RunTicks(JobGiver_OptimizeApparel.ApparelOptimizeCheckIntervalMax * 2 + 2000, pawn);

            Assert.True(pawn.apparel.IsWorn(newShirt));
            Assert.True(oldShirt.Destroyed);
            Assert.True(pawn.apparel.IsWorn(hideArmour));
            Assert.False(robe.Destroyed);
            Assert.True(robe.Spawned);
        }

        // ---- Scribe ----

        [Fact]
        public void A_worn_pieces_wear_survives_a_save_and_load()
        {
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth");
            for (int day = 0; day < 30; day++) pawn.apparel.TakeWearoutDamageForDay(day);
            int hp = shirt.HitPoints;

            string xml = Scribe.SaveToString(pawn, "pawn");
            Pawn loaded = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            ThingWithComps back = Assert.Single(loaded.apparel.WornApparel);
            Assert.Equal(hp, back.HitPoints);
            Assert.True(back.HitPoints < back.MaxHitPoints);
        }
    }
}
