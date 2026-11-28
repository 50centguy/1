using UnityEngine;

namespace BorderRepair.RepairProps
{
    // The overhead carriage stays clear of the patient. This two-link service wrist
    // approaches the pin axially and touches the small service points with its distal bit.
    internal sealed class MoritaPrecisionWrist : MonoBehaviour
    {
        Transform link, ferrule, bit, leftJaw, rightJaw;
        Material steel, grip;
        Transform Rod(string name,Material material)
        {
            var o=GameObject.CreatePrimitive(PrimitiveType.Cylinder);o.name=name;
            Destroy(o.GetComponent<Collider>());o.transform.SetParent(transform,false);o.GetComponent<Renderer>().sharedMaterial=material;return o.transform;
        }
        public void Build()
        {
            var sh=Shader.Find("Universal Render Pipeline/Lit");
            steel=new Material(sh);steel.SetColor("_BaseColor",new Color(.32f,.31f,.29f));steel.SetFloat("_Metallic",.62f);
            grip=new Material(sh);grip.SetColor("_BaseColor",new Color(.10f,.13f,.14f));
            link=Rod("Offset wrist",grip);ferrule=Rod("Chuck",steel);bit=Rod("Service tip",steel);leftJaw=Rod("Jaw L",grip);rightJaw=Rod("Jaw R",grip);
        }
        static void Between(Transform rod,Vector3 a,Vector3 b,float radius)
        {
            var v=b-a;rod.SetPositionAndRotation((a+b)*.5f,Quaternion.FromToRotation(Vector3.up,v.normalized));
            rod.localScale=new Vector3(radius*2,Mathf.Max(.00001f,v.magnitude*.5f),radius*2);
        }
        public void Reach(Vector3 mount,Vector3 contact,Vector3 outward,string tool,bool innerKeeper)
        {
            Vector3 rim=contact+outward*(innerKeeper?.011f:.038f);
            Vector3 joint=innerKeeper?rim+Vector3.up*.052f:contact+outward*.070f;
            Between(link,mount,joint,.005f);Between(ferrule,joint,rim,.006f);
            bool clamp=tool=="Gripper";bit.gameObject.SetActive(!clamp);leftJaw.gameObject.SetActive(clamp);rightJaw.gameObject.SetActive(clamp);
            if(!clamp){Between(bit,rim,contact,tool=="Drill"?.0018f:.0013f);return;}
            var side=Vector3.Cross(outward,Vector3.up);
            if(side.sqrMagnitude<.01f)side=Vector3.Cross(outward,Vector3.right);side.Normalize();
            Between(leftJaw,rim+side*.005f,contact+side*.003f,.0018f);Between(rightJaw,rim-side*.005f,contact-side*.003f,.0018f);
        }
        void OnDestroy(){Destroy(steel);Destroy(grip);}
    }
}
