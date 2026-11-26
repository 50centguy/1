using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Read only: frames of the kit trial (third-party pieces on the street, ExteriorDistrictPass.PlayableKit.cs) from the
    // street at eye height.
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest, Explicit("diagnostic dump; run by name"), Timeout(600000)]
        public IEnumerator Diagnose_KitTrial()
        {
            for (int i = 0; i < 30; i++) yield return null;
            var join = Berth04Playable.Current.Join;
            var m = Berth04Measure.MeasuringCamera();
            m.fieldOfView = 62;
            var views = new (string name, Vector3 at, Vector3 look)[]
            {
                ("lane from the street", new Vector3(16f, 2.9f, -12.2f), new Vector3(16f, 2.6f, -28f)),
                ("lane walls", new Vector3(14.2f, 2.8f, -16.5f), new Vector3(17.5f, 3.0f, -24f)),
                ("lane end", new Vector3(16.2f, 2.8f, -23.5f), new Vector3(14.2f, 1.6f, -30f)),
                ("east works", new Vector3(21.5f, 2.9f, -9.5f), new Vector3(29f, 2.6f, -5.5f)),
                ("stairs west", new Vector3(-6.5f, 2.9f, -6.5f), new Vector3(-9.2f, 7.6f, -14.5f)),
                ("stairs east and roofs", new Vector3(21f, 2.9f, -5.5f), new Vector3(25.6f, 8.5f, -14.5f)),
                ("roof line", new Vector3(-2f, 2.9f, -5f), new Vector3(-9f, 13f, -16f)),
                ("down the street east", new Vector3(8f, 2.9f, -8.5f), new Vector3(32f, 3.5f, -9f)),
            };
            foreach (var v in views)
            {
                m.transform.SetPositionAndRotation(v.at, Quaternion.LookRotation(v.look - v.at));
                join.Evaluate(m);
                yield return null;
                Berth04Measure.Frame(m, "kit - " + v.name + ".jpg", () => join.Evaluate(m));
            }
            Object.Destroy(m.gameObject);
        }
    }
}
