using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Read only: frames of the south row east of the lane (the facade trial, ExteriorDistrictPass.PlayableFacadeTrial.cs)
    // from the street at eye height. The file prefix comes from FACADE_TRIAL_TAG (before / after), default "facade".
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_FacadeTrial()
        {
            for (int i = 0; i < 30; i++) yield return null;
            string tag = System.Environment.GetEnvironmentVariable("FACADE_TRIAL_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "facade";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("row front", new Vector3(30.3f, 2.3f, -9.2f), new Vector3(30.3f, 8.6f, -15f), 76),
                ("row from the west", new Vector3(12f, 2.9f, -7f), new Vector3(32f, 7.5f, -15f), 62),
                ("row from the east", new Vector3(46f, 2.9f, -8f), new Vector3(28f, 7.5f, -15f), 62),
                ("down the street", new Vector3(-2f, 2.9f, -8.5f), new Vector3(30f, 6f, -14f), 62),
                ("lane east wall", new Vector3(16f, 2.9f, -13f), new Vector3(19.5f, 8f, -24f), 62),
                ("corner", new Vector3(45.5f, 2.9f, -11.5f), new Vector3(37f, 8f, -18f), 62),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }

        // Read only: both rows around the clinic door (the module facades, ExteriorDistrictPass.PlayableModuleSlices.cs).
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_ClinicRows()
        {
            for (int i = 0; i < 30; i++) yield return null;
            string tag = System.Environment.GetEnvironmentVariable("FACADE_TRIAL_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "rows";
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            var views = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("south row from the clinic door", new Vector3(0f, 2.7f, -9.6f), new Vector3(0f, 9.5f, -15f), 76),
                ("south row looking west", new Vector3(10f, 2.9f, -6.5f), new Vector3(-16f, 7.5f, -15f), 62),
                ("south row looking east", new Vector3(-14f, 2.9f, -6.5f), new Vector3(12f, 7.5f, -15f), 62),
                ("north row from the far pavement", new Vector3(0f, 2.9f, -12.8f), new Vector3(0f, 11f, -3.7f), 76),
                ("north row looking west", new Vector3(16f, 2.9f, -12.5f), new Vector3(-12f, 10f, -4f), 62),
                ("north row looking east", new Vector3(-16f, 2.9f, -12.5f), new Vector3(16f, 10f, -4f), 62),
                ("street to the east", new Vector3(-24f, 3.1f, -9f), new Vector3(20f, 6.5f, -9.5f), 62),
                ("street to the west", new Vector3(24f, 3.1f, -9f), new Vector3(-20f, 6.5f, -9.5f), 62),
                ("south row, the join west of the clinic", new Vector3(-6f, 2.7f, -9.2f), new Vector3(-9f, 7.5f, -14.5f), 70),
                ("lane corner", new Vector3(16f, 2.7f, -9.5f), new Vector3(11f, 8f, -17f), 70),
            };
            foreach (var v in views)
            {
                m.fieldOfView = v.fov;
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, tag + " - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }
    }
}
