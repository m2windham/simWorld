using System.Collections.Generic;

using SimWorld.Building;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Things;

namespace SimWorld.Bench.Suites
{
    /// <summary>
    /// Where a settlement's dead are (backlog item 50 follow-up: the graves port from main brought the thought a
    /// body lying in the open gives whoever sees it, and the first long runs after it showed most citizens carrying
    /// it). Counts the humanlike bodies still lying on the map, the settlement's own and strangers', how many of
    /// those lie in the dump and how many are past fresh, and the graves standing and filled. Read straight off
    /// the map at each arc sample; a build without graves prints only the bodies.
    /// </summary>
    internal static class DeadReading
    {
        public static string Line(SimWorld.World.Settlement settlement)
        {
            Map.Map? map = settlement.InteriorMap;
            if (map == null) return "dead: -";
            Zone_Stockpile? dump = GraveyardInitiative.DumpOf(map);
            int own = 0, strangers = 0, inDump = 0, rotting = 0;
            IReadOnlyList<Thing> bodies = map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (!(bodies[i] is Corpse body) || body.InnerPawn == null || !body.InnerPawn.RaceProps.Humanlike) continue;
                if (PawnUtility.IsColonist(body.InnerPawn)) own++; else strangers++;
                if (dump != null && ReferenceEquals(map.zoneManager.ZoneAt(body.Position), dump)) inDump++;
                if (body.RotStageNow != RotStage.Fresh) rotting++;
            }
            int graves = 0, filled = 0;
            foreach (Thing t in map.listerThings.ThingsOfDef(GraveDefOf.Grave))
            {
                graves++;
                if (t is Building_Grave g && g.HasCorpse) filled++;
            }
            return "dead: lying " + (own + strangers) + " (own " + own + ", strangers " + strangers + "; in the dump " + inDump
                + ", past fresh " + rotting + "); graves " + filled + "/" + graves + " filled; dump cells "
                + (dump == null ? "-" : dump.Cells.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
