using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        void FillServiceWall()
        {
            var dressing = workshop.Find("B1 desk accessories/Night shift shelf and desk dressing");
            var retired = transform.Find("Retired B1 desk dressing").GetComponentsInChildren<MeshRenderer>(true);
            var store = Node(dressing, "Shift supplies", Vector3.zero);
            void Salvage(string sourceName, string displayName, Vector3 foot, Vector3 size, float yaw)
            {
                var original = System.Array.Find(retired, r => r.name == sourceName);
                if (!original) return;
                var pivot = Node(store, displayName, foot);
                var art = Node(pivot, sourceName, Vector3.zero);
                art.gameObject.AddComponent<MeshFilter>().sharedMesh = original.GetComponent<MeshFilter>().sharedMesh;
                var r = art.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = original.sharedMaterials;
                pivot.rotation = Quaternion.identity;
                art.rotation = original.transform.rotation;
                art.localScale = original.transform.lossyScale;
                var b = r.bounds;
                art.position += pivot.position - new Vector3(b.center.x, b.min.y, b.center.z);
                pivot.localScale = new Vector3(size.x / b.size.x, size.y / b.size.y, size.z / b.size.z);
                pivot.localRotation = Quaternion.Euler(0, yaw, 0);
            }

            Salvage("BV2_CartReader", "Retired cartridge reader", new Vector3(1.12f,.76f,.42f), new Vector3(.065f,.124f,.098f), -4);
            Salvage("BV2_Clipboard", "Shift clipboard", new Vector3(-1.75f,.052f,-.103f), new Vector3(.22f,.008f,.146f), 8);
            Salvage("BV2_SealTapeWrap", "Spare sealing tape", new Vector3(-.79f,.002f,.257f), new Vector3(.09f,.045f,.078f), 7);
            Salvage("BV2_CleaningSupplies", "Cleaning refills", new Vector3(-.83f,.002f,.32f), new Vector3(.215f,.12f,.08f), -6);
            Place(store, "D26", new Vector3(.70f,.002f,.30f), new Vector3(.115f,.008f,.068f), new Vector3(0,12,0));
            Place(store, "D28", new Vector3(-.49f,.002f,.286f), new Vector3(.151f,.004f,.103f), new Vector3(0,-12,0));
            PlaceDeskModel(store,"10-parts-chest",new Vector3(-.695f,.002f,.402f),new Vector3(.27f,.147f,.115f),6);
            // The service drawer holds a stack of small parts envelopes within reach of the tester.
            Place(store,"D26",new Vector3(-.687f,.149f,.394f),new Vector3(.138f,.009f,.073f),new Vector3(0,-9,0));
            Place(store,"D26",new Vector3(-.679f,.158f,.398f),new Vector3(.129f,.007f,.070f),new Vector3(0,10,0));
            AddPinnedPrint(store, "concert-stub", new Vector3(.065f,.487f,.517f), .14f,.061f, -6f);
            AddPinnedPrint(store, "calibration-slip", new Vector3(1.50f,.39f,.518f), .136f,.17f, 3f);
            // A long spare lead hangs in loose turns at the end of the backboard.
            var hook = new Vector3(-.94f,.61f,.51f);
            Box(store,"Cable hook",hook.x,hook.y,hook.z,.024f,.014f,.067f,steel);
            var cable = Node(store,"Spare mains lead",hook).gameObject.AddComponent<LineRenderer>();
            cable.sharedMaterial = rubber;
            cable.useWorldSpace = false;
            cable.widthMultiplier = .009f;
            cable.numCornerVertices = 1;
            const int segments = 60;
            cable.positionCount = segments+3;
            for (int i=0;i<=segments;i++)
            {
                float t=i/(float)segments, angle=t*4*Mathf.PI;
                cable.SetPosition(i,new Vector3(.077f*Mathf.Sin(angle)+.012f*t, .152f*(Mathf.Cos(angle)-1), -.018f-.015f*t));
            }
            cable.SetPosition(segments+1,new Vector3(.045f,-.22f,-.046f));
            cable.SetPosition(segments+2,new Vector3(.033f,-.39f,-.046f));
            Box(store,"Cable plug",hook.x+.033f,hook.y-.40f,hook.z-.046f,.021f,.032f,.020f,rubber);
            var fill=Node(store,"Reflected work light",new Vector3(-.11f,.52f,-.11f)).gameObject.AddComponent<Light>();
            fill.type=LightType.Point;
            fill.color=new Color(1f,.78f,.55f);
            fill.range=1.55f;
            fill.intensity=.85f;
            DressRepairQueue(store);
            foreach(var mesh in store.GetComponentsInChildren<MeshFilter>())
                if(!mesh.GetComponent<Collider>()) mesh.gameObject.AddComponent<BoxCollider>().enabled=false;
        }

        void AddPinnedPrint(Transform store,string key,Vector3 center,float width,float height,float tilt)
        {
            var texture=Resources.Load<Texture2D>("B1DeskDressing/"+key);
            if(!texture) return;
            var material=new Material(liner) {name=key,mainTexture=texture,color=Color.white};
            material.mainTextureScale=Vector2.one;
            material.mainTextureOffset=Vector2.zero;
            owned.Add(material);
            var mount=Node(store,key,center);
            mount.localRotation=Quaternion.Euler(0,0,tilt);
            Piece(mount,"Print",PrimitiveType.Quad,Vector3.zero,new Vector3(width,height,1),material,false);
            Box(mount,"Paper clip",0,height*.49f,-.002f,.013f,.008f,.004f,steel);
        }
    }
}
