using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Sim;

namespace SimWorld.Building
{
    /// <summary>The compound's public buildings (buildings lane B1), kept in their own file so the compound's own
    /// layout code is not edited for them.</summary>
    public sealed partial class SettlementCompound
    {
        /// <summary>The town's public buildings, in the order they were planned (<see cref="PublicBuilding"/>).</summary>
        internal List<PublicBuilding> publicBuildings = new List<PublicBuilding>();

        private int nextPublicBuildingId = 1;

        /// <summary>Gives every public building without an id the next one, in plan order.</summary>
        internal void EnsurePublicBuildingIds()
        {
            for (int i = 0; i < publicBuildings.Count; i++)
            {
                if (publicBuildings[i].id == 0) publicBuildings[i].id = nextPublicBuildingId++;
            }
        }

        /// <summary>The public building with <paramref name="id"/>, or null.</summary>
        internal PublicBuilding? PublicBuildingById(int id)
        {
            if (id == 0) return null;
            for (int i = 0; i < publicBuildings.Count; i++)
            {
                if (publicBuildings[i].id == id) return publicBuildings[i];
            }
            return null;
        }

        /// <summary>Whether <paramref name="rect"/> touches a public building's ground or the path of one cell kept
        /// round it. The compound keeps it as it keeps the village: a field is never sown across a workshop's floor
        /// nor a fold fenced across its door, and nothing is set down in it but the building's own parts.</summary>
        internal bool OverlapsPublicBuilding(CellRect rect)
        {
            for (int i = 0; i < publicBuildings.Count; i++)
            {
                if (!rect.ClipInsideRect(publicBuildings[i].Grounds).IsEmpty) return true;
            }
            return false;
        }

        /// <summary>A save from before public buildings simply has none.</summary>
        private void ExposePublicBuildings()
        {
            List<PublicBuilding>? list = publicBuildings;
            Scribe_Collections.Look(ref list, "publicBuildings", LookMode.Deep);
            publicBuildings = list ?? new List<PublicBuilding>();
            Scribe_Values.Look(ref nextPublicBuildingId, "nextPublicBuildingId", 1);
        }
    }
}
