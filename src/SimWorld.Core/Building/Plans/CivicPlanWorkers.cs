using System.Collections.Generic;

using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Things;
using SimWorld.World;

namespace SimWorld.Building
{
    /// <summary>
    /// The hall family is wanted once somebody in the town holds an office (buildings lane B7; content in
    /// <c>Plans_Hall.xml</c>).
    ///
    /// <para/><b>Real-world reason.</b> A seat of government is built for a government that already exists. The
    /// chief's longhouse of Bronze Age and early medieval Europe was the chief's own house made big enough to feast
    /// the people who owed him; the Roman forum basilica housed magistrates the town had already elected; a guild
    /// built its hall once its masters met and kept accounts; a Victorian borough raised its town hall for the
    /// council it had. Nobody builds a council chamber for a council that does not meet. So the hall waits for a
    /// held seat (<see cref="OfficeManager.OfficeOf"/>): a steward who speaks for the town, or the civilization's
    /// elder living here. Stateless, like the office module: the seat is read off the citizen who carries it.
    /// </summary>
    public class PlanWantWorker_OfficeHeld : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def) => OfficeHolderIn(settlement) != null;

        /// <summary>The first living citizen of <paramref name="settlement"/> who holds any office, or null.</summary>
        public static Pawn? OfficeHolderIn(Settlement settlement)
        {
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                Pawn p = citizens[i];
                if (!p.Dead && OfficeManager.OfficeOf(p) != null) return p;
            }
            return null;
        }
    }

    /// <summary>
    /// The faith family is wanted once the town is as big as the form asks (buildings lane B7; content in
    /// <c>Plans_Faith.xml</c>).
    ///
    /// <para/><b>Real-world reason.</b> Every age had its house of worship, and the size of it followed the size of
    /// the community rather than any particular event: the household and village shrine of the first farmers, the
    /// city temple of Eridu and Uruk once a town could feed a priesthood, the great churches of medieval towns
    /// built over generations by a town large and rich enough to afford them. So nothing else gates it: the town's
    /// own living people, counted against <see cref="BuildingPlanDef.minPopulation"/>. The initiative makes the
    /// same check; this one states it so the worker answers the same on its own.
    /// </summary>
    public class PlanWantWorker_TownSize : PlanWantWorker
    {
        public override bool Wants(Settlement settlement, Map.Map map, BuildingPlanDef def)
        {
            int living = 0;
            IReadOnlyList<Pawn> citizens = settlement.Citizens;
            for (int i = 0; i < citizens.Count; i++)
            {
                if (!citizens[i].Dead) living++;
            }
            return living > 0 && living >= def.minPopulation;
        }
    }

    /// <summary>
    /// Fits a hall's seats and a temple's altar (buildings lane B7): a table at every seat (<c>s</c>), a carved
    /// figure at every altar (<c>a</c>). Both things the town already builds, so the building is used through
    /// machinery that already exists rather than new mechanics:
    /// <list type="bullet">
    /// <item>A hall's tables are tables: a citizen carrying a meal eats at the nearest one
    /// (<c>IngestThoughtUtility.TableFor</c>), and a meal eaten in a room better than ordinary leaves a memory of
    /// it. The chief's hall was where the chief's people were fed; the guild feasted in its hall.</item>
    /// <item>An altar's figure is the cult image: the seated god at the back of a Sumerian cella, the image over a
    /// later temple's altar. It is art (<c>Buildings_Art.xml</c>), so it makes the room beautiful to everyone who
    /// comes in.</item>
    /// </list>
    /// A spot with anything already on it, planned or built, is left alone; nothing is drawn from <c>Rand</c>.
    /// </summary>
    public class PlanFitOutWorker_SeatsAndAltars : PlanFitOutWorker
    {
        public override int FitOut(Settlement settlement, Map.Map map, PublicBuilding building)
        {
            int placed = 0;
            ThingDef table = FurnitureThingDefOf.DiningTable;
            foreach (IntVec3 cell in building.Spots(PlanPartKind.Seat))
            {
                if (Holds(map, cell, table)) continue;
                if (CivicWorksInitiative.TryPlace(map, table, GenStuff.AffordableStuffFor(map, table, StuffDefOf.WoodLog), cell, building.rot)) placed++;
            }
            ThingDef figure = ArtThingDefOf.Sculpture;
            foreach (IntVec3 cell in building.Spots(PlanPartKind.Altar))
            {
                if (Holds(map, cell, figure)) continue;
                if (CivicWorksInitiative.TryPlace(map, figure, figure.MadeFromStuff ? GenStuff.AffordableStuffFor(map, figure) : null, cell, building.rot)) placed++;
            }
            return placed;
        }

        /// <summary>Whether a <paramref name="def"/> already stands on <paramref name="cell"/>.</summary>
        internal static bool Holds(Map.Map map, IntVec3 cell, ThingDef def)
        {
            if (!GenGrid.InBounds(cell, map)) return false;
            IReadOnlyList<Thing> here = map.thingGrid.ThingsListAt(cell);
            for (int i = 0; i < here.Count; i++)
            {
                if (ReferenceEquals(here[i].def, def)) return true;
            }
            return false;
        }
    }
}
