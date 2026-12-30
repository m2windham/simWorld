using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Sim;

namespace SimWorld.World
{
    /// <summary>
    /// Something sitting on one world tile — a settlement, later a caravan or site (RimWorld:
    /// <c>RimWorld.Planet.WorldObject</c>). Saved as part of <see cref="World.worldObjects"/>; unlike the
    /// tile grid itself, these are not regenerated from the seed (see <see cref="World.RegenerateGrid"/>).
    /// </summary>
    public class WorldObject : IExposable
    {
        public WorldObjectDef def = null!;
        public int tile;
        public Faction? faction;

        /// <summary>For Scribe's deep-load construction.</summary>
        public WorldObject()
        {
        }

        public WorldObject(WorldObjectDef def, int tile, Faction? faction)
        {
            this.def = def;
            this.tile = tile;
            this.faction = faction;
        }

        /// <summary>Called once per game tick by <see cref="World.WorldTick"/>. Base does nothing; <c>Caravan</c> advances its journey.</summary>
        public virtual void Tick(World world)
        {
        }

        /// <summary>
        /// Living people kept here off every settlement's roster: a captive held by another people, the members of a
        /// caravan on the road. Read by <see cref="Pawns.TownNames"/>, so a child born at home is not given the name of
        /// a brother held captive over the hills, who may yet walk back in (backlog 105). Base holds nobody.
        /// </summary>
        public virtual IEnumerable<Pawns.Pawn> PeopleHeldHere => System.Array.Empty<Pawns.Pawn>();

        public virtual void ExposeData()
        {
            WorldObjectDef? d = def;
            Scribe_Defs.Look(ref d, "def");
            def = d!;
            Scribe_Values.Look(ref tile, "tile", 0);
            Scribe_References.Look(ref faction, "faction");
        }

        public override string ToString() => def?.defName + "@" + tile;
    }
}
