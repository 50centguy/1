using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        // Same world-space lens and pose for both revisions, independent of the furniture pivot.
        [UnityTest, Explicit("Matched repair counter design captures")]
        public IEnumerator CaptureLDeskAtPlayerEye()
        {
            var join = Berth04Playable.Current.Join;
            var cam = join.Eye;
            join.Walker.PlaceAt(new Vector3(1.28f, .05f, .53f), 270);
            for (int i = 0; i < 30; i++) yield return null;
            var oldPose = new Pose(cam.transform.position, cam.transform.rotation);
            float oldFov = cam.fieldOfView;
            bool asyncShaders = Berth04Measure.SyncShaders();
            try
            {
                CaptureView("LDesk-front", new Vector3(1.28f, 1.64f, .53f), new Vector3(-1.29f, .85f, 1.02f), 57);
                CaptureView("LDesk-corner", new Vector3(.94f, 1.66f, -.85f), new Vector3(-1.27f, .83f, 1.18f), 61);
            }
            finally
            {
                cam.transform.SetPositionAndRotation(oldPose.position, oldPose.rotation);
                cam.fieldOfView = oldFov;
                join.Evaluate(cam);
                Berth04Measure.RestoreShaders(asyncShaders);
            }

            void CaptureView(string name, Vector3 eye, Vector3 look, float fov)
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
                cam.fieldOfView = fov;
                join.Evaluate(cam);
                Berth04Measure.Frame(cam, name + ".jpg");
                File.WriteAllText(Path.Combine(Berth04Measure.OutDir, name + ".txt"),
                    $"eye {eye:F5} look {look:F5} up (0,1,0) vertical FOV {fov} 1280x720\n");
            }
        }
    }
}

