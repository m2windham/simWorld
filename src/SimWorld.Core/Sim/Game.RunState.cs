using System;
using System.Collections.Generic;

using SimWorld.Quests;
using SimWorld.Things;

namespace SimWorld.Sim
{
    /// <summary>
    /// The parts of a running game that live outside any one object: the shared random stream behind
    /// <see cref="Rand"/> and the counters that hand out new ids (RimWorld: <c>UniqueIDsManager</c>, which
    /// RimWorld's <c>Game</c> saves for the ids; RimWorld does not save its random state).
    ///
    /// <para/><b>Why this is saved.</b> Without it a loaded game started from a fresh stream — seeded from the
    /// clock in a new process, or from whatever the last game on the thread left behind — so loading the same
    /// save twice played out two different stories, and a player's bug report from a save could not be
    /// replayed. With the stream and the counters saved, a loaded game draws the same next number and makes the
    /// same next thing the saved game would have, and loading a save twice plays out the same.
    ///
    /// <para/><b>Restored last.</b> The values are put back once the whole load has finished
    /// (<see cref="ScribeLoader.ExecuteWhenFinished"/>), after every object's PostLoadInit, so nothing a later
    /// object does while loading can move the stream or the counters off the saved values.
    ///
    /// <para/>A save from before this existed has no run state. It loads as it always did, except that the
    /// stream is seeded from the world's own seed and the tick the save was made on rather than left to chance, so
    /// even an old save plays out the same each time it is loaded.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>
        /// At the start of a load, before anything is built: the id counters start again from zero, as
        /// <see cref="NewGame"/> starts them, so the things and maps the load builds raise them to exactly what
        /// the save holds (<see cref="Thing.ExposeData"/> and <see cref="Map.Map.ExposeData"/> each raise their
        /// counter past every loaded id). A counter left high by a game played earlier on the same thread would
        /// otherwise make this load differ from the same load in a fresh process. A save with a run state then
        /// sets the counters to their saved values once the load has finished.
        /// </summary>
        private static void BeginLoadingRunState()
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars) return;
            Thing.ResetThingIdCounter();
            Map.Map.ResetMapIdCounter();
        }

        private void ExposeRunState()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (!Scribe.EnterNode("runState")) return;
                RandomStream rand = Rand.Current;
                int seed = rand.Seed;
                // Saved as the int with the same bits: the counter is unsigned and only ever compared for equality.
                int iterations = unchecked((int)rand.Iterations);
                int nextThing = Thing.NextThingId;
                int nextMap = Map.Map.NextMapId;
                int lastQuest = QuestGen.LastId;
                Scribe_Values.Look(ref seed, "randSeed", forceSave: true);
                Scribe_Values.Look(ref iterations, "randIterations", forceSave: true);
                Scribe_Values.Look(ref nextThing, "nextThingId", forceSave: true);
                Scribe_Values.Look(ref nextMap, "nextMapId", forceSave: true);
                Scribe_Values.Look(ref lastQuest, "lastQuestId", forceSave: true);
                Scribe.ExitNode();
                return;
            }

            if (Scribe.mode != LoadSaveMode.LoadingVars) return;

            ScribeLoader loader = Scribe.loader;
            if (!Scribe.EnterNode("runState"))
            {
                // A save from before the run state was saved: seed from what the save does know, so the same
                // old save still loads into the same game every time.
                loader.ExecuteWhenFinished(() =>
                {
                    int tick = tickManager?.TicksGame ?? 0;
                    Rand.Current = NamedRand.For(world?.info?.seedString ?? string.Empty, "load" + NamedRand.Separator + tick);
                    // The next quest after the highest one in the save, not the counter this thread happened to hold.
                    int last = 0;
                    IReadOnlyList<Quest> quests = QuestManager.QuestsListForReading;
                    for (int i = 0; i < quests.Count; i++) last = Math.Max(last, quests[i].id);
                    QuestGen.LastId = last;
                });
                return;
            }

            int s = 0, it = 0, thing = -1, map = -1, quest = -1;
            Scribe_Values.Look(ref s, "randSeed");
            Scribe_Values.Look(ref it, "randIterations");
            Scribe_Values.Look(ref thing, "nextThingId", -1);
            Scribe_Values.Look(ref map, "nextMapId", -1);
            Scribe_Values.Look(ref quest, "lastQuestId", -1);
            Scribe.ExitNode();

            loader.ExecuteWhenFinished(() =>
            {
                var stream = new RandomStream(s);
                stream.SetState(s, unchecked((uint)it));
                Rand.Current = stream;
                // Exactly the saved values, not the larger of saved and current: a counter left high by a game
                // played earlier on this thread would otherwise make this load differ from the same load in a
                // fresh process.
                if (thing >= 0) Thing.ResetThingIdCounter(thing);
                if (map >= 0) Map.Map.NextMapId = map;
                if (quest >= 0) QuestGen.LastId = quest;
            });
        }
    }
}
