using System.Collections.Generic;

namespace SimWorld.Tests.Content
{
    /// <summary>
    /// The start tile each of these scenario tests was written on. Backlog 76 moved the game's own founding pick onto
    /// deep soil, which gave these seeds different ground: a different map, a different winter, a different band
    /// layout. What the tests check (a baby kept warm in a cold snap, a direct order carried out, a half-built wall
    /// cancelled) is not about where the band founded, so they name the tile they were written on, as a player choosing
    /// a start site would, and keep testing what they always tested. The tiles were read from the game's pick before
    /// backlog 76 at the same seed and world size.
    /// </summary>
    internal static class WrittenOnSite
    {
        private static readonly Dictionary<string, int> Tiles = new()
        {
            ["armoury-industrial"] = 87,
            ["baby-warmth-bed"] = 98,
            ["baby-warmth-ground"] = 275,
            ["baby-warmth-guest"] = 393,
            ["baby-warmth-home"] = 98,
            ["baby-warmth-left"] = 10,
            ["baby-warmth-opened"] = 563,
            ["cold-bed-dorm-open"] = 41,
            ["cold-bed-nearest"] = 330,
            ["cold-bed-none"] = 283,
            ["cold-bed-open-house"] = 283,
            ["cold-bed-rescue"] = 28,
            ["cold-bed-whole-house"] = 337,
            ["comfort-floor"] = 76,
            ["dorm-hearth"] = 539,
            ["dorm-old-bed"] = 103,
            ["half-built-wall"] = 143,
            ["hearth-for-the-away"] = 160,
            ["paint-a-home-area"] = 156,
            ["player-orders-a-citizen"] = 322,
            ["raise-the-roofs"] = 171,
            ["renewal-homes"] = 143,
            ["sod-probe-a"] = 103,
            ["sod-wild-field"] = 28,
            ["unwise-exclude-everything"] = 157,
        };

        /// <summary>The tile <paramref name="seed"/> was written on, or null to let the game pick.</summary>
        public static int? Of(string seed) => Tiles.TryGetValue(seed, out int tile) ? tile : null;
    }
}
