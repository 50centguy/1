using System.Collections;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest]
        public IEnumerator CaptureRebuiltDressing()
        {
            var join = Berth04Playable.Current.Join;
            var camera = Berth04Measure.MeasuringCamera();
            var previous = Berth04Measure.SyncShaders();
            try
            {
                for (int i = 0; i < 20; i++) yield return null;
                foreach (var view in join.Outdoor.reviewViews)
                {
                    if (view.name.StartsWith("District plan")) continue;
                    camera.transform.SetPositionAndRotation(view.position, view.rotation);
                    camera.fieldOfView = view.fov;
                    Berth04Measure.WarmUp(camera, () => join.Evaluate(camera));
                    Berth04Measure.Frame(camera, "dressing-" + Berth04Measure.Safe(view.name) + ".jpg", () => join.Evaluate(camera));
                }
            }
            finally { Berth04Measure.RestoreShaders(previous); Object.Destroy(camera.gameObject); }
        }
    }
}
