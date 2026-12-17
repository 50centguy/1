using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The authored height of a widget HudFitBox may grow.
    [DisallowMultipleComponent]
    public sealed class HudFitFloor : MonoBehaviour
    {
        public float Height;
        public bool Grown, RowKnown, RowExpands;
    }
}
