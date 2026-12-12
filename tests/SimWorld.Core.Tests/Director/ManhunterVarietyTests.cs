using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Lane L7, boredom C4: a maddened pack is not always the heaviest animal in content. Every pack in every run
    /// used to be woolly oxen.
    /// </summary>
    public class ManhunterVarietyTests : ContentTestBase
    {
        public ManhunterVarietyTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            CorpseDefGenerator.EnsureGenerated();
        }

        private static IncidentDef Manhunter => DefDatabase<IncidentDef>.GetNamed("ManhunterPack");

        private static PawnKindDef PackKindAt(int tick, float points)
        {
            Find.TickManager.DebugSetTicksGame(tick);
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Assert.True(Manhunter.Worker.TryExecute(new IncidentParms { target = new CivilizationTarget { Map = map }, points = points }));
            IReadOnlyList<Pawn> pack = ((IncidentWorker_ManhunterPack)Manhunter.Worker).LastPack!;
            Assert.Single(pack.Select(p => p.kindDef).Distinct().ToList());
            return pack[0].kindDef!;
        }

        [Fact]
        public void Packs_with_budget_for_any_animal_are_not_all_the_same_animal()
        {
            var kinds = new HashSet<PawnKindDef>();
            for (int i = 0; i < 20; i++) kinds.Add(PackKindAt(1000 + i * 2500, 400f));
            Assert.True(kinds.Count >= 2, "Every pack was " + string.Join(", ", kinds.Select(k => k.defName)));
        }

        [Fact]
        public void A_poor_civilization_meets_the_lighter_animal()
        {
            PawnKindDef lightest = DefDatabase<PawnKindDef>.AllDefsListForReading
                .Where(k => k.race?.race != null && !k.race.race.Humanlike && k.combatPower >= 10f)
                .OrderBy(k => k.combatPower).First();
            for (int i = 0; i < 5; i++) Assert.Same(lightest, PackKindAt(1000 + i * 2500, 30f));
        }
    }
}
