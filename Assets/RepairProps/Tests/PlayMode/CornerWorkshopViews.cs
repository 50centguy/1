using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.TestTools;
using NUnit.Framework;
namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest] public IEnumerator CornerWorkshopViews()
        {
            var join = Berth04Playable.Current.Join;
            bool old = Berth04Measure.SyncShaders();
            try
            {
                foreach (var s in new[] {
                    ("01-corner", new Vector3(1.32f,.05f,-.38f), 307f, 10f),
                    ("02-side", new Vector3(.53f,.05f,-.53f), 319f, 10f),
                    ("03-paint", new Vector3(.17f,.05f,.28f), 339f, 11f),
                    ("04-dock", new Vector3(.38f,.05f,-.14f), 15f, 9f)
                })
                {
                    join.Walker.PlaceAt(s.Item2,s.Item3,s.Item4);
                    for (int i=0; i<5; i++) yield return null;
                    // Hold the recorded eye height for the single exposure while the capsule settles.
                    var measured=join.Eye.transform.position;
                    var matchedEye=new Vector3(s.Item2.x,s.Item1=="01-corner"?1.5875f:1.5690f,s.Item2.z);
                    join.Eye.transform.position=matchedEye;
                    Berth04Measure.WarmUp(join.Eye,()=>join.Evaluate(join.Eye));
                    Berth04Measure.Frame(join.Eye,s.Item1+".jpg",()=>join.Evaluate(join.Eye));
                    File.AppendAllText(Path.Combine(Berth04Measure.OutDir,"poses.txt"),
                        s.Item1+" "+join.Eye.transform.position.ToString("F4")+" "+join.Eye.transform.rotation.ToString("F4")+" fov "+join.Eye.fieldOfView+"\n");
                    join.Eye.transform.position=measured;
                }
            }
            finally {Berth04Measure.RestoreShaders(old);}
        }
    }
}
