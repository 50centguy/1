using System.Collections.Generic;
using UnityEngine;

namespace BorderRepair.RepairProps
{
    public sealed partial class B1CornerWorkshop
    {
        readonly List<Transform> benchObstacles = new List<Transform>();

        void DressRepairQueue(Transform store)
        {
            Transform Model(string id,float x,float y,float z,float w,float h,float d,float yaw=0)
                => PlaceDeskModel(store,"v16-"+id,new Vector3(x,y,z),new Vector3(w,h,d),180f+yaw);

            // Incoming equipment is kept on the raised side cabinet, behind the operator's meal.
            Model("01-intake-bin",-1.39f,.062f,.317f,.417f,.30f,.236f,-12);
            Model("02-fan-housing",-1.146f,.052f,.077f,.202f,.143f,.161f,-13);
            Model("03-headphones",-1.39f,-.53f,-.359f,.174f,.232f,.08f,7);
            Box(store,"Headset hook",-1.39f,-.301f,-.316f,.017f,.021f,.094f,steel);
            AddPinnedPrint(store,"v16-service-intake",new Vector3(-1.128f,.478f,.541f),.231f,.366f,1.5f);

            // The two instrument cases share a shelf but have different heights, catches and angles.
            Model("04-instrument-bag",.012f,.76f,.426f,.341f,.132f,.213f,-3);
            Model("04-instrument-bag",-.011f,.892f,.429f,.300f,.125f,.190f,5);
            Model("05-foam-carton",.450f,.76f,.421f,.357f,.300f,.222f,4);
            Model("12-plier-rack",.216f,.423f,.501f,.228f,.176f,.048f,-1);
            Model("10-parts-rail",.758f,.435f,.475f,.477f,.131f,.132f);
            Model("11-caliper-case",-.177f,.207f,.501f,.261f,.131f,.055f);
            var rail=Node(store,"Socket strip",new Vector3(-.661f,.589f,.497f));
            Box(rail,"Folded socket carrier",0,0,.015f,.225f,.023f,.046f,graphite);
            for(int i=0;i<8;i++)
            {
                float radius=.008f+.0007f*i;
                var foot=new Vector3(-.092f+.025f*i,.025f,0);
                Disc(rail,"Socket",foot,radius,.034f,steel);
                Disc(rail,"Socket recess",foot+Vector3.up*.0175f,radius*.64f,.0015f,rubber);
            }
            var solder=Model("06-solder-stand",-.83f,0,.092f,.198f,.174f,.151f,-12);
            var vise=Model("07-board-vise",.900f,0,.375f,.206f,.159f,.151f,-5);
            if(solder) benchObstacles.Add(solder);
            if(vise) benchObstacles.Add(vise);

            var paint=Node(boothShell,"Spray finishing supplies",Vector3.zero);
            PlaceDeskModel(paint,"v16-09-cleaning-pot",new Vector3(-.580f,-.004f,-.204f),new Vector3(.117f,.154f,.105f),165);
            PlaceDeskModel(paint,"v16-08-respirator",new Vector3(.598f,.258f,.288f),new Vector3(.175f,.265f,.089f),175);
            Box(paint,"Mask strap peg",.598f,.514f,.335f,.015f,.016f,.106f,steel);
            // Spread the lacquer samples over the left pad where their finishes can be compared.
            var fan=Node(paint,"Paint test coupons",new Vector3(-.709f,-.004f,-.228f));
            var finishes = new[] { new Color(.82f,.76f,.59f),new Color(.34f,.47f,.24f),
                new Color(.63f,.19f,.12f),new Color(.23f,.39f,.54f) };
            for(int i=0;i<finishes.Length;i++)
            {
                var pivot=Node(fan,"Sample",new Vector3(0,i*.0027f,0));
                pivot.localRotation=Quaternion.Euler(0,142f+i*20f,0);
                var coat = new Material(liner) {name="Spray coupon", mainTexture=null,color=finishes[i]};
                owned.Add(coat);
                Box(pivot,"Coated strip",.061f,.001f,0,.138f,.002f,.041f,coat);
            }
            Disc(fan,"Sample ring",new Vector3(0,.012f,0),.006f,.004f,steel);
            var cupMaterial = new Material(liner) {name="Graduated cup",mainTexture=null,color=new Color(.77f,.73f,.65f)};
            owned.Add(cupMaterial);
            for(int i=0;i<2;i++)
            {
                float x=.231f+i*.071f;
                Disc(paint,"Mixing cup",new Vector3(x,.032f,-.310f),.028f,.073f,cupMaterial);
                Disc(paint,"Paint in cup",new Vector3(x,.069f,-.310f),.024f,.001f,i==0?enamel:graphite);
                for(int mark=0;mark<3;mark++)
                    Box(paint,"Graduation",x,.021f+mark*.012f,-.338f,.017f-mark*.003f,.0015f,.001f,graphite);
                var stick=Box(paint,"Mixing stick",x+.010f,.084f,-.310f,.006f,.056f,.003f,liner);
                stick.transform.localRotation=Quaternion.Euler(0,0,-14f);
            }
            foreach(var mesh in paint.GetComponentsInChildren<MeshFilter>())
                if(!mesh.GetComponent<Collider>()) mesh.gameObject.AddComponent<BoxCollider>().enabled=false;
        }

        internal void SeatQueueOnFurniture(Transform body)
        {
            if(!body) return;
            float top=body.TransformPoint(new Vector3(0,.9f,0)).y;
            foreach(var item in benchObstacles)
            {
                float lowest=float.PositiveInfinity;
                foreach(var mesh in item.GetComponentsInChildren<MeshRenderer>())
                    lowest=Mathf.Min(lowest,mesh.bounds.min.y);
                if(!float.IsInfinity(lowest)) item.position+=Vector3.up*(top+.0003f-lowest);
            }
            var bag=PlaceDeskModel(body,"v16-04-instrument-bag",new Vector3(1.033f,.095f,-.731f),
                new Vector3(.321f,.245f,.234f),156);
            if(bag)
                foreach(var mesh in bag.GetComponentsInChildren<MeshFilter>())
                    if(!mesh.GetComponent<Collider>()) mesh.gameObject.AddComponent<BoxCollider>().enabled=false;
        }

        internal void ReserveRepairQueue(List<Bounds> bounds)
        {
            foreach(var item in benchObstacles)
                foreach(var r in item.GetComponentsInChildren<MeshRenderer>())
                    if(r.enabled) bounds.Add(r.bounds);
        }
    }
}