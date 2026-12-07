using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Thoughts;

namespace SimWorld.God
{
    /// <summary>
    /// The mood half of an era's path (<see cref="EraPathDef.moodThought"/>): active for one of the civilization's
    /// people exactly while the path in force (<see cref="EraPaths.Current"/>) names this thought. Situational, as
    /// <see cref="ThoughtWorker_UnderEdict"/> is, so it ends the moment the next era's path replaces it and leaves
    /// no memory behind.
    /// </summary>
    public sealed class ThoughtWorker_UnderEraPath : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            EraPathDef? path = Find.God.EraPaths.Current;
            if (path == null || path.moodThought != def || !EraPaths.Reaches(pawn)) return ThoughtState.Inactive;
            return ThoughtState.ActiveDefault;
        }
    }
}
