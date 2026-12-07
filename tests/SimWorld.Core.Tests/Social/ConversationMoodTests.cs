using System.Collections.Generic;
using System.Linq;

using SimWorld.MindState;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Social;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;

using Xunit;

namespace SimWorld.Tests.Social
{
    /// <summary>
    /// A conversation moves opinion, and a heart-to-heart leaves a small, short lift behind (backlog 23). Both kinds
    /// of talk used to lift mood for up to a day and a half, stacked, and because people talk all day the two were
    /// held at full stack by nearly every citizen all game: +12 to +15 of the town's mood on four 900-day seeds,
    /// the same for everyone whatever their day had been.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ConversationMoodTests : ContentTestBase
    {
        public ConversationMoodTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void Small_talk_and_a_heart_to_heart_carry_opinion_and_no_mood()
        {
            foreach (ThoughtDef def in new[] { SocialThoughtDefOf.HadChitchat, SocialThoughtDefOf.HadDeepTalk })
            {
                Assert.True(def.IsSocial, def.defName);
                Assert.All(def.stages!, stage =>
                {
                    Assert.Equal(0f, stage.baseMoodEffect);
                    Assert.True(stage.baseOpinionOffset > 0f, def.defName);
                });
            }
        }

        [Fact]
        public void Small_talk_warms_people_and_leaves_mood_as_it_was()
        {
            Pawn a = NewHuman("A");
            Pawn b = NewHuman("B");
            float moodA = a.needs.mood!.thoughts.TotalMoodOffset();
            int opinionAB = a.relations.OpinionOf(b);

            for (int i = 0; i < 4; i++) InteractionDefOf.Chitchat.Worker.Interacted(a, b);

            Assert.True(a.relations.OpinionOf(b) > opinionAB);
            Assert.Equal(moodA, a.needs.mood.thoughts.TotalMoodOffset());
        }

        [Fact]
        public void A_day_of_heart_to_hearts_lifts_mood_a_little_and_no_more_than_one_does()
        {
            Pawn a = NewHuman("A");
            Pawn b = NewHuman("B");
            Pawn c = NewHuman("C");
            float before = a.needs.mood!.thoughts.TotalMoodOffset();

            InteractionDefOf.DeepTalk.Worker.Interacted(a, b);
            float afterOne = a.needs.mood.thoughts.TotalMoodOffset();
            for (int i = 0; i < 4; i++)
            {
                InteractionDefOf.DeepTalk.Worker.Interacted(a, b);
                InteractionDefOf.DeepTalk.Worker.Interacted(c, a);
            }
            float afterMany = a.needs.mood.thoughts.TotalMoodOffset();

            Assert.True(afterOne > before, "a heart-to-heart lifts the day a little");
            Assert.InRange(afterOne - before, 0.5f, 5f);
            Assert.Equal(afterOne, afterMany, 3);
            Assert.True(b.needs.mood!.thoughts.TotalMoodOffset() > 0f, "both people share the lift");
        }

        [Fact]
        public void The_lift_from_a_good_talk_is_gone_by_the_next_day()
        {
            Pawn a = NewHuman("A");
            Pawn b = NewHuman("B");
            InteractionDefOf.DeepTalk.Worker.Interacted(a, b);
            Assert.Contains(a.needs.mood!.thoughts.memories.Memories, m => m.def == TalkThoughtDefOf.HadGoodTalk);

            for (int t = 0; t < GenDate.TicksPerDay; t += SocialTuning.InteractionIntervalTicks)
            {
                a.needs.mood.thoughts.memories.MemoryThoughtIntervalBulk(SocialTuning.InteractionIntervalTicks);
            }

            Assert.DoesNotContain(a.needs.mood.thoughts.memories.Memories, m => m.def == TalkThoughtDefOf.HadGoodTalk);
            Assert.Contains(a.needs.mood.thoughts.memories.Memories, m => m.def == SocialThoughtDefOf.HadDeepTalk);
        }

        [Fact]
        public void The_break_tally_moves_only_when_a_mood_break_starts()
        {
            Pawn content = NewHuman("Content");
            long before = BreakTally.MoodBreaks;
            Assert.False(content.mindState.mentalBreaker.TryDoRandomMoodCausedMentalBreak());
            Assert.Equal(before, BreakTally.MoodBreaks);
        }

        [Fact]
        public void Scribe_round_trip_keeps_the_talk_and_its_lift()
        {
            Pawn a = NewHuman("A");
            Pawn b = NewHuman("B");
            InteractionDefOf.DeepTalk.Worker.Interacted(a, b);
            int opinion = a.relations.OpinionOf(b);

            var holder = new Holder { pawns = new List<Pawn> { a, b } };
            string xml = Scribe.SaveToString(holder, "game");
            Pawn.ResetThingIdCounter();
            Holder loaded = Scribe.Load<Holder>(xml, "game", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Pawn la = loaded.pawns![0];
            Pawn lb = loaded.pawns[1];
            Assert.Equal(opinion, la.relations.OpinionOf(lb));
            Assert.Contains(la.needs.mood!.thoughts.memories.Memories, m => m.def == SocialThoughtDefOf.HadDeepTalk);
            Assert.Equal(0f, la.needs.mood.thoughts.memories.Memories.Where(m => m.def == SocialThoughtDefOf.HadDeepTalk).Sum(m => m.MoodOffset()));
            Assert.Single(la.needs.mood.thoughts.memories.Memories, m => m.def == TalkThoughtDefOf.HadGoodTalk);
        }

        private sealed class Holder : IExposable
        {
            public List<Pawn>? pawns;

            public void ExposeData() => Scribe_Collections.Look(ref pawns, "pawns", LookMode.Deep);
        }
    }
}
