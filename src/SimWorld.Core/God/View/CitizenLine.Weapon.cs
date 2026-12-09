namespace SimWorld.God.View
{
    public sealed partial class CitizenLine
    {
        /// <summary>
        /// The weapon in their hand, or null for someone empty-handed (host request, backlog 11: the roster
        /// wanted to show who is armed with what without calling <see cref="GodViewSnapshot.Citizen"/> once per
        /// row). The same <see cref="Map.View.GearView"/> the drill-down's <see cref="CitizenView.Gear"/> lists
        /// first: <see cref="Map.View.GearView.DefName"/> and <see cref="Map.View.GearView.Label"/> ("bronze
        /// spear") for the row, its stuff, era and wear beside them. Values and defNames only. Apparel stays on
        /// the drill-down: a roster row has no room for a wardrobe, and a weapon is the one item that answers
        /// a question the roster is asked (who can fight, and whether the new metal reached anyone's hands).
        /// </summary>
        public Map.View.GearView? Weapon { get; internal set; }
    }
}
