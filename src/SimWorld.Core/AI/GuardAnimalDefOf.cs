using SimWorld.Defs;
using SimWorld.Pawns;

namespace SimWorld.AI
{
    /// <summary>The life stage a guard dog must have reached (<see cref="AttackTargetsUtility.IsGuardAnimal"/>), bound by
    /// defName after content loads. Its own class so the guard rule adds a file rather than editing a shared DefOf.</summary>
    [DefOf]
    public static class GuardAnimalDefOf
    {
        public static LifeStageDef AnimalAdult = null!;
    }
}
