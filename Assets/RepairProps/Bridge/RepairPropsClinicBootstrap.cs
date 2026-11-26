using BorderRepair.TwoNight;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The opt-in acceptance scene must not inherit an unrelated night's in-memory progress. The one exception is the
    // menu's "continue" into night 2 after night 1 ended here: that run is resumed in this clinic, not reset.
    [DefaultExecutionOrder(-2000)]
    public sealed class RepairPropsClinicBootstrap : MonoBehaviour
    {
        void Awake()
        {
            var run = RepairPropLauncher.Resuming(gameObject.scene) ? TwoNightRun.Current : TwoNightRun.NewGame(null, true);
            run.clinicOrigin = gameObject.scene.path == Berth04Playable.PlayableClinicScene && Berth04Playable.Current != null
                ? ClinicOrigin.Berth04 : ClinicOrigin.RepairProps;
        }
    }
}
