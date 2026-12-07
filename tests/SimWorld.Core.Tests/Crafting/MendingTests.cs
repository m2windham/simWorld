using System.Collections.Generic;

using SimWorld.AI;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreRecipeDef = SimWorld.Crafting.RecipeDef;

namespace SimWorld.Tests.Crafting
{
    /// <summary>
    /// Backlog item 34, mending (<see cref="Mending"/>): a citizen in a worn shirt patches it at the tailor's
    /// bench with a few cloth rather than the town cutting a new one, a dented helmet is beaten out at the smithy,
    /// each mend costs the piece a quality step, an awful piece is past mending, and the planners count a piece
    /// for replacing only when it cannot be mended now. Pinned by behaviour and bands (a mend costs much less
    /// than a new piece), not by the tuned shares.
    /// </summary>
    public class MendingTests : ContentTestBase
    {
        public MendingTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(16, 16, SimWorld.Map.TerrainDefOf.Soil);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static CoreRecipeDef Recipe(string name) => DefDatabase<CoreRecipeDef>.GetNamed(name);

        private static Pawn SpawnHuman(CoreMap map, IntVec3 cell)
        {
            Pawn p = NewHuman();
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        private static Thing SpawnBench(CoreMap map, string defName, IntVec3 cell)
        {
            Thing bench = ThingMaker.MakeThing(Def(defName));
            GenSpawn.Spawn(bench, cell, map);
            return bench;
        }

        private static Thing SpawnStack(CoreMap map, string defName, int count, IntVec3 cell)
        {
            Thing stack = ThingMaker.MakeThing(Def(defName));
            stack.stackCount = count;
            GenSpawn.Spawn(stack, cell, map);
            return stack;
        }

        private static ThingWithComps Wearing(Pawn pawn, string def, string stuff, float condition, QualityCategory quality = QualityCategory.Normal)
        {
            var piece = (ThingWithComps)ThingMaker.MakeThing(Def(def), Def(stuff));
            piece.GetComp<CompQuality>()!.SetQuality(quality);
            piece.HitPoints = (int)System.Math.Round(piece.MaxHitPoints * condition);
            pawn.apparel.Wear(piece);
            return piece;
        }

        private static QualityCategory QualityOf(ThingWithComps piece) => piece.GetComp<CompQuality>()!.Quality;

        [Fact]
        public void The_job_binds_and_the_humanlike_tree_carries_the_giver()
        {
            Assert.Empty(Content.Result.Errors);
            Assert.NotNull(MendingDefOf.MendApparel);
            string tree = System.IO.File.ReadAllText(System.IO.Path.Combine(
                SimWorld.Content.CoreContent.DataDirectory!, "Core", "Defs", "ThinkTreeDefs", "ThinkTrees_Humanlike.xml"));
            Assert.Contains("SimWorld.Crafting.JobGiver_MendApparel", tree);
        }

        [Fact]
        public void A_worn_shirt_is_patched_whole_at_the_tailors_bench_with_a_few_cloth()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "TableTailor", new IntVec3(8, 0, 8));
            Thing cloth = SpawnStack(map, "Cloth", 75, new IntVec3(12, 0, 3));
            Pawn citizen = SpawnHuman(map, new IntVec3(2, 0, 2));
            ThingWithComps shirt = Wearing(citizen, "Apparel_Shirt", "Cloth", 0.3f);

            RunTicks(4000, citizen);

            Assert.True(citizen.apparel.IsWorn(shirt), "the shirt was changed out of, not mended");
            Assert.False(ApparelWear.IsWorn(shirt));
            Assert.True(ApparelWear.Condition(shirt) > 0.95f);
            // A patch costs the patched piece a quality step.
            Assert.Equal(QualityCategory.Poor, QualityOf(shirt));
            // A few cloth, far less than the forty a new shirt takes.
            int spent = 75 - LeftOf(map, "Cloth");
            int newShirt = (int)Recipe("Make_Apparel_Shirt").ingredients![0].GetBaseCount();
            Assert.InRange(spent, 1, newShirt / 2);
            Assert.Null(citizen.carryTracker.CarriedThing);
        }

        [Fact]
        public void A_dented_helmet_is_beaten_out_at_the_smithy_with_a_little_of_its_own_metal()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "Smithy", new IntVec3(8, 0, 8));
            SpawnStack(map, "Iron", 50, new IntVec3(12, 0, 3));
            SpawnStack(map, "Steel", 50, new IntVec3(3, 0, 12));
            Pawn citizen = SpawnHuman(map, new IntVec3(2, 0, 2));
            ThingWithComps helmet = Wearing(citizen, "Apparel_SimpleHelmet", "Steel", 0.15f);

            RunTicks(6000, citizen);

            Assert.True(citizen.apparel.IsWorn(helmet));
            Assert.True(ApparelWear.Condition(helmet) > 0.95f);
            Assert.Equal(QualityCategory.Poor, QualityOf(helmet));
            // Steel for a steel helmet, and less than the fifteen a new one takes; the iron is untouched.
            Assert.Equal(50, LeftOf(map, "Iron"));
            int spent = 50 - LeftOf(map, "Steel");
            Assert.InRange(spent, 1, (int)Recipe("Make_Apparel_SimpleHelmet").ingredients![0].GetBaseCount() / 2);
        }

        [Fact]
        public void A_sound_piece_and_an_awful_one_are_left_alone()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "TableTailor", new IntVec3(8, 0, 8));
            SpawnStack(map, "Cloth", 75, new IntVec3(12, 0, 3));
            Pawn sound = SpawnHuman(map, new IntVec3(2, 0, 2));
            ThingWithComps soundShirt = Wearing(sound, "Apparel_Shirt", "Cloth", 0.7f);
            Pawn ragged = SpawnHuman(map, new IntVec3(3, 0, 2));
            ThingWithComps awful = Wearing(ragged, "Apparel_Shirt", "Cloth", 0.3f, QualityCategory.Awful);

            RunTicks(4000, sound, ragged);

            Assert.Equal(75, LeftOf(map, "Cloth"));
            Assert.Equal(QualityCategory.Normal, QualityOf(soundShirt));
            Assert.True(ApparelWear.IsWorn(awful));
            // Past mending, it is due a new one.
            Assert.True(Mending.DueForReplacing(ragged, awful));
        }

        [Fact]
        public void Nobody_is_counted_for_a_new_shirt_while_the_old_one_can_be_mended()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "TableTailor", new IntVec3(8, 0, 8));
            Pawn citizen = SpawnHuman(map, new IntVec3(2, 0, 2));
            ThingWithComps shirt = Wearing(citizen, "Apparel_Shirt", "Cloth", 0.3f);
            ThingDef shirtDef = Def("Apparel_Shirt");

            // No cloth to patch it with: the tailor makes a new one, as before mending.
            Assert.True(Mending.DueForReplacing(citizen, shirt));
            Assert.True(OutfittingInitiative.WantsReplacing(citizen, shirtDef));

            // Cloth in store: the wearer will patch it, so it is not a gap.
            SpawnStack(map, "Cloth", 75, new IntVec3(12, 0, 3));
            Assert.False(Mending.DueForReplacing(citizen, shirt));
            Assert.False(OutfittingInitiative.WantsReplacing(citizen, shirtDef));
            Assert.Equal(0, OutfittingInitiative.Lacking(Recipe("Make_Apparel_Shirt"), new[] { citizen }));
        }

        [Fact]
        public void A_dented_helmet_that_can_be_mended_is_not_counted_for_the_smith()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "Smithy", new IntVec3(8, 0, 8));
            Pawn citizen = SpawnHuman(map, new IntVec3(2, 0, 2));
            Wearing(citizen, "Apparel_SimpleHelmet", "Steel", 0.3f);
            ThingDef helmetDef = Def("Apparel_SimpleHelmet");
            Assert.Equal(1, Armoury.WouldWear(helmetDef, new[] { citizen }));

            SpawnStack(map, "Steel", 50, new IntVec3(12, 0, 3));
            Assert.Equal(0, Armoury.WouldWear(helmetDef, new[] { citizen }));
        }

        [Fact]
        public void Someone_who_cannot_craft_does_not_mend_and_their_piece_is_replaced()
        {
            CoreMap map = NewMap();
            SpawnBench(map, "TableTailor", new IntVec3(8, 0, 8));
            SpawnStack(map, "Cloth", 75, new IntVec3(12, 0, 3));
            Pawn citizen = SpawnHuman(map, new IntVec3(2, 0, 2));
            ThingWithComps shirt = Wearing(citizen, "Apparel_Shirt", "Cloth", 0.3f);
            bool canCraft = !citizen.WorkTagIsDisabled(WorkTags.Crafting);
            Assert.Equal(canCraft, Mending.WantsMending(citizen, shirt));
            Assert.Equal(!canCraft, Mending.DueForReplacing(citizen, shirt));
        }

        [Fact]
        public void A_mend_costs_a_share_of_a_new_piece_that_grows_with_the_wear()
        {
            CoreRecipeDef recipe = Recipe("Make_Apparel_Shirt");
            Pawn pawn = NewHuman();
            ThingWithComps thin = Wearing(pawn, "Apparel_Shirt", "Cloth", 0.45f);
            Pawn other = NewHuman();
            ThingWithComps rag = Wearing(other, "Apparel_Shirt", "Cloth", 0.12f);
            int full = (int)recipe.ingredients![0].GetBaseCount();

            Assert.True(Mending.MaterialCount(thin, recipe) < Mending.MaterialCount(rag, recipe));
            Assert.True(Mending.WorkAmount(thin, recipe) < Mending.WorkAmount(rag, recipe));
            Assert.InRange(Mending.MaterialCount(rag, recipe), 1, full / 2);
            Assert.True(Mending.WorkAmount(rag, recipe) < recipe.workAmount);
        }

        [Fact]
        public void A_mended_pieces_hit_points_and_quality_survive_a_save_and_load()
        {
            Pawn pawn = NewHuman();
            ThingWithComps shirt = Wearing(pawn, "Apparel_Shirt", "Cloth", 0.3f, QualityCategory.Good);
            Mending.Mend(shirt);
            Assert.Equal(QualityCategory.Normal, QualityOf(shirt));

            string xml = Scribe.SaveToString(pawn, "pawn");
            Pawn loaded = Scribe.Load<Pawn>(xml, "pawn", out IReadOnlyList<string> errors, Content.Database);

            Assert.Empty(errors);
            ThingWithComps back = Assert.Single(loaded.apparel.WornApparel);
            Assert.Equal(back.MaxHitPoints, back.HitPoints);
            Assert.Equal(QualityCategory.Normal, QualityOf(back));
        }

        private static int LeftOf(CoreMap map, string defName)
        {
            int n = 0;
            foreach (Thing t in map.listerThings.ThingsOfDef(Def(defName)))
            {
                if (t.Spawned) n += t.stackCount;
            }
            return n;
        }
    }
}
