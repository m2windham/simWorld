namespace SimWorld.God.View
{
    /// <summary>The read half of the outlaw seam (<see cref="OutlawBandView"/>); <c>GodCommands.Outlaws.cs</c> is the
    /// write half. Computed on first read and cached, like <see cref="StrikeOptions"/>.</summary>
    public sealed partial class GodViewSnapshot
    {
        private bool outlawsRead;
        private OutlawBandView? outlaws;

        /// <summary>The outlaw band robbing our roads, with the choices short of a posse; null when there is none and
        /// the roads are not being kept quiet.</summary>
        public OutlawBandView? Outlaws
        {
            get
            {
                if (!outlawsRead)
                {
                    outlaws = OutlawBandView.Now();
                    outlawsRead = true;
                }
                return outlaws;
            }
        }
    }
}
