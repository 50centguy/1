using System.Collections;
using System.Linq;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.TestTools;
using NUnit.Framework;
using BorderRepair.TwoNight;

namespace BorderRepair.RepairProps.Tests
{
    public sealed partial class Berth04PlayableTests
    {
        [UnityTest] public IEnumerator InteriorWorkbenchArtViews()
        {
            var join = Berth04Playable.Current.Join;
            var bench = RepairBenchV2Runtime.Current;
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            var targetDir=Berth04Measure.OutDir;
            Directory.CreateDirectory(targetDir);
            var list=new StringBuilder();
            foreach(var t in bench.Bench.GetComponentsInChildren<Transform>(true))
            {
                var rend=t.GetComponent<Renderer>();
                list.AppendLine(t.name+" world "+t.position.ToString("F3")+" local "+bench.Bench.transform.InverseTransformPoint(t.position).ToString("F3")+(rend?" bounds "+rend.bounds.min.ToString("F3")+".."+rend.bounds.max.ToString("F3"):""));
            }
            File.WriteAllText(Path.Combine(targetDir,"bench-layout.txt"),list.ToString());
            list.Clear();
            foreach(var s in new[]{UnityEngine.SceneManagement.SceneManager.GetSceneByPath(Berth04Playable.DistrictScene),UnityEngine.SceneManagement.SceneManager.GetSceneByPath(Berth04Playable.PlayableClinicScene)})
                foreach(var root in s.GetRootGameObjects())
                    foreach(var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.gameObject.activeInHierarchy && ClinicLayout.Active.room.Contains(t.position))
                        {
                            var r=t.GetComponent<Renderer>(); if(r!=null)list.AppendLine(t.name+" @ "+t.position.ToString("F2")+" bounds "+r.bounds.min.ToString("F2")+".."+r.bounds.max.ToString("F2"));
                        }
            File.WriteAllText(Path.Combine(targetDir,"indoor-layout.txt"),list.ToString());
            bool shaders=Berth04Measure.SyncShaders();
            try {
                foreach (var s in new[]{
                    ("01-entry",new Vector3(.08f,.05f,-3.12f),12f,4f),
                    ("02-counter",new Vector3(1.64f,.05f,-2.49f),314f,9f),
                    ("03-workwall",new Vector3(.69f,.05f,.26f),278f,13f),
                    ("04-surgery",new Vector3(2.67f,.05f,-1.18f),25f,8f),
                    ("05-waiting",new Vector3(1.46f,.05f,-1.62f),106f,10f)})
                {
                    join.Walker.PlaceAt(s.Item2,s.Item3,s.Item4);
                    for(int i=0;i<6;i++) yield return null;
                    Berth04Measure.WarmUp(join.Eye,()=>join.Evaluate(join.Eye));
                    Berth04Measure.Frame(join.Eye,s.Item1+".jpg",()=>join.Evaluate(join.Eye));
                }
                Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive),clinic.LastMessage);
                clinic.Counter.DismissDialogue();
                Assert.IsTrue(clinic.PlaceOnBench(),clinic.LastMessage);
                for(int i=0;i<14;i++)yield return null;
                var eye=clinic.Station.Inspector.ViewCamera;
                Berth04Measure.WarmUp(eye,()=>join.Evaluate(eye));
                Berth04Measure.Frame(eye,"06-active-bench.jpg",()=>join.Evaluate(eye));
            }finally{Berth04Measure.RestoreShaders(shaders);}
        }
    }
}
