using SimWorld.Factions;

namespace SimWorld.Director
{
    /// <summary>
    /// How a raid's letters name an outlaw band. A people has a proper name ("Iron March"), and every raid line is
    /// written around one: "a band of 12 raiders from Iron March", "the Iron March raid on Windcombe", "Warrick of
    /// Iron March". The outlaws have no name but "outlaws", so the same lines read "a band of 12 raiders from
    /// outlaws", "the outlaws raid" and "Warrick of outlaws" (Dec 28 audit, trader seed 101). A real account of a
    /// robber band says "a band of 12 outlaws", "the outlaws' raid" and "Warrick, one of the outlaws".
    /// </summary>
    public static class OutlawWording
    {
        /// <summary>"A band of 12 raiders" for a people, "A band of 12 outlaws" for outlaws.</summary>
        public static string Squad(Faction? faction, int raiders)
        {
            bool outlaws = OutlawBand.Is(faction);
            if (raiders == 1) return outlaws ? "A lone outlaw" : "A lone raider";
            return outlaws ? $"A band of {raiders} outlaws" : $"A band of {raiders} raiders";
        }

        /// <summary>" from Iron March" for a people; nothing for outlaws, whose squad already says who they are.</summary>
        public static string From(Faction? faction) =>
            OutlawBand.Is(faction) || faction == null || string.IsNullOrEmpty(faction.name) ? "" : " from " + faction.name;

        /// <summary>The raid's owner before "raid": "Iron March" for a people, "outlaws'" for outlaws.</summary>
        public static string RaidOwner(Faction? faction, string name) => OutlawBand.Is(faction) ? "outlaws'" : name;

        /// <summary>"Warrick of Iron March", or "Warrick, one of the outlaws".</summary>
        public static string Member(Faction? faction, string label, string side) =>
            OutlawBand.Is(faction) ? label + ", one of the outlaws" : label + " of " + side;
    }
}
