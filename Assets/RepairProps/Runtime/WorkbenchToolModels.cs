using UnityEngine;

namespace BorderRepair.RepairProps
{
    internal static class WorkbenchToolModels
    {
        internal static void Install(Transform bench)
        {
            foreach (var prop in bench.GetComponentsInChildren<RepairBenchProp>(true))
            {
                string key;
                switch(prop.name)
                {
                    case "BV2_Tool_Screwdriver": key="driver"; break;
                    case "BV2_Tool_Spudger": key="pick"; break;
                    case "BV2_Tool_Cleaner": key="brush"; break;
                    case "BV2_Tool_Solvent": key="pump"; break;
                    case "BV2_Tool_Scraper": key="scraper"; break;
                    default: continue;
                }
                var original = prop.GetComponent<MeshRenderer>();
                var tip = prop.transform.Find(prop.name + "_Tip");
                var art = Resources.Load<GameObject>("WorkbenchV4/"+key);
                if (original == null || art == null || tip == null) continue;
                var center = original.bounds.center;
                var direction = Vector3.ProjectOnPlane(tip.position-center,Vector3.up).normalized;
                var model = Object.Instantiate(art);
                var b = model.GetComponent<MeshFilter>().sharedMesh.bounds;
                if(key=="pump")
                {
                    model.transform.position=new Vector3(center.x,original.bounds.min.y-b.min.y,center.z);
                    model.transform.rotation=Quaternion.identity;
                }
                else
                {
                    // World dimensions first: the old FBX tool parents carry their authoring scale and rotations.
                    var angle=Quaternion.LookRotation(Vector3.Cross(direction,Vector3.up),Vector3.up);
                    model.transform.SetPositionAndRotation(tip.position-angle*(Vector3.right*b.max.x), angle);
                    if (key=="brush")
                    {
                        var bulb=Resources.Load<GameObject>("WorkbenchV4/blower");
                        if(bulb!=null)
                        {
                            var tail=Object.Instantiate(bulb,model.transform,false);
                            float nose=tail.GetComponent<MeshFilter>().sharedMesh.bounds.max.x;
                            tail.transform.localPosition=Vector3.right*(b.min.x-nose+.012f);
                        }
                    }
                }
                model.name="V4 "+key;
                model.transform.SetParent(prop.transform,true);
                original.forceRenderingOff=true;
            }
        }
    }
}
