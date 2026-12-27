using SimWorld.Sim;

namespace SimWorld.God.View
{
    public sealed partial class GodViewSnapshot
    {
        private bool townLostRead;
        private bool townLost;
        private int townLostDay;
        private string townLostLine = string.Empty;

        /// <summary>
        /// True once the player's town has no one left alive and the short wait after the last death has run
        /// out (<see cref="GameEnder"/>). It does not go back. The world keeps running behind it, so a host can
        /// show its own screen over the town and still let the player look around. False with no game running.
        ///
        /// <para/>The three town-lost values are read together the first time any of them is read, and cached on
        /// this snapshot, the way <see cref="Alerts"/> is, so the three always agree with each other.
        /// </summary>
        public bool TownLost
        {
            get
            {
                ReadTownLost();
                return townLost;
            }
        }

        /// <summary>The day the town was lost, counted from 1 as every day the player reads is; 0 while it is not.</summary>
        public int TownLostDay
        {
            get
            {
                ReadTownLost();
                return townLostDay;
            }
        }

        /// <summary>One plain sentence for the player when the town is lost ("The last of Ashford's people is
        /// gone."), empty while it is not.</summary>
        public string TownLostLine
        {
            get
            {
                ReadTownLost();
                return townLostLine;
            }
        }

        private void ReadTownLost()
        {
            if (townLostRead) return;
            townLostRead = true;
            GameEnder? ender = Find.CurrentGame?.GameEnder;
            if (ender == null || !ender.Lost) return;
            townLost = true;
            townLostDay = ender.LostDay;
            townLostLine = ender.LostLine;
        }
    }
}
