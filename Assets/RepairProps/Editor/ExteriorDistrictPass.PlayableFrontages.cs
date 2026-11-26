using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string NeighbourFrontages = "Neighbour frontages - Berth 04";

        static Material StreetFinish(string name)
        {
            var path = PlayableDir + "/Materials/" + name + ".mat";
            return AssetDatabase.LoadAssetAtPath<Material>(path)
                ?? throw new InvalidOperationException("Missing frontage material: " + path);
        }

        static void BuildNeighbourFrontages(Transform holder)
        {
            var surfaces = holder.GetComponentsInChildren<MeshRenderer>();
            var root = Group(holder, NeighbourFrontages);
            var enamel = StreetFinish("Street_detail_-_faded_enamel");
            var teal = StreetFinish("Street_detail_-_old_teal_frame");
            var metal = StreetFinish("Street_detail_-_brushed_edge");
            var dark = StreetFinish("Street_wall_-_cornice__dark_concrete");
            var glass = StreetFinish("Residential_glass_-_unlit");
            var curtain = StreetFinish("Residential_glass_-_curtain_drawn");
            var room = StreetFinish("Residential_glass_-_lamp_inside");
            var snow = surfaces.First(r => r.name == "Snow on the parapet").sharedMaterial;
            var brick = surfaces.First(r => r.name == "Adjacent apartment mass").sharedMaterial;

            // At the existing residents' door. Only the windward return is enclosed.
            var porch = Group(root, "Residents - snow porch and letterboxes");
            var door = surfaces.Single(r => r.name == "Housing service door" && Mathf.Abs(r.bounds.min.z - StreetLine) < .4f).bounds;
            float x = door.center.x;
            const float floor = 1.35f;
            void PorchPart(string name, float dx, float h, float dz, float width, float height, float depth, Material mat, bool solid = false)
            {
                var part = Box(name, porch, new Vector3(x + dx, floor + h, StreetLine - dz), new Vector3(width,height,depth), mat);
                if (solid) part.AddComponent<BoxCollider>();
            }
            PorchPart("Folded canopy", 0, 2.68f, .85f, 3.08f, .15f, 1.86f, teal, true);
            PorchPart("Snow held by roof lip", 0, 2.77f, .85f, 3.02f, .055f, 1.80f, snow);
            PorchPart("Front gutter", 0, 2.63f, 1.78f, 3.11f, .13f, .09f, metal);
            PorchPart("Windbreak kick panel", -1.28f,.43f,.81f,.12f,.86f,1.64f,teal,true);
            PorchPart("Windbreak glass", -1.28f,1.72f,.81f,.055f,1.73f,1.56f,glass,true);
            foreach(float dz in new[]{.04f,.82f,1.60f})
                PorchPart("Windbreak mullion",-1.28f,1.32f,dz,.09f,2.64f,.065f,metal);
            PorchPart("Roof post",1.32f,1.32f,1.57f,.085f,2.64f,.085f,teal,true);
            PorchPart("Mail cabinet",.96f,1.22f,.17f,.61f,.75f,.29f,enamel,true);
            for(int row=0;row<3;row++)
            for(int col=0;col<2;col++)
            {
                float dx=.81f+col*.29f, h=1.01f+row*.23f;
                PorchPart("Individual letter door",dx,h,.322f,.276f,.212f,.02f,teal);
                PorchPart("Letter slot",dx,h+.035f,.34f,.18f,.028f,.018f,metal);
            }
            BatchFrontage(porch,"ResidentsPorch");

            // A closed delivery hatch occupies the dead stretch between the covered scooter and the corner.
            var hatch = Group(root, "Neighbour - parcel receiving room");
            const float hx=18.3f, front=StreetLine-1.83f;
            void HatchPart(string name, float dx, float h, float z, float width,float height,float depth, Material mat,bool solid=false)
            {
                var part=Box(name,hatch,new Vector3(hx+dx,floor+h,z),new Vector3(width,height,depth),mat);
                if(solid) part.AddComponent<BoxCollider>();
            }
            HatchPart("Masonry plinth",0,.24f,StreetLine-.90f,4.38f,.48f,1.86f,dark,true);
            HatchPart("Enclosed service room",0,1.50f,StreetLine-.90f,4.29f,2.04f,1.84f,brick,true);
            HatchPart("Sheet roof",0,2.58f,StreetLine-1.12f,4.62f,.16f,2.36f,teal,true);
            HatchPart("Roof snow",0,2.686f,StreetLine-1.12f,4.56f,.055f,2.30f,snow);
            HatchPart("Receiving counter",-.34f,.89f,front-.17f,2.9f,.12f,.43f,metal,true);
            HatchPart("Shutter reveal",-.34f,1.60f,front-.02f,2.91f,1.34f,.10f,dark);
            HatchPart("Painted roller shutter",-.34f,1.60f,front-.08f,2.75f,1.22f,.06f,enamel);
            for(int i=0;i<9;i++)
                HatchPart("Rolled seam",-.34f,1.06f+i*.13f,front-.12f,2.75f,.026f,.028f,teal);
            HatchPart("Shutter hood",-.34f,2.29f,front-.13f,2.99f,.16f,.28f,teal);
            HatchPart("Delivery docket frame",1.65f,1.48f,front-.036f,.48f,.61f,.085f,teal);
            Decal("Delivery docket",hatch,new Vector3(hx+1.65f,floor+1.48f,front-.085f),Vector3.back,.40f,.49f,StreetFinish("Street_print_-_ShopNotice"));
            // Side light is readable when approaching along the pavement.
            foreach(int side in new[]{-1,1})
            {
                HatchPart("Side light frame",side*2.16f,1.76f,StreetLine-1f,.10f,.93f,1.16f,teal);
                HatchPart("Obscured side light",side*2.22f,1.76f,StreetLine-1f,.035f,.80f,1.03f,curtain);
                HatchPart("Side light bar",side*2.245f,1.76f,StreetLine-1f,.038f,.82f,.05f,metal);
            }
            BatchFrontage(hatch,"ParcelHatch");

            // Work from real terrace bays and their sash axes. There is no bay over the side street.
            var blocks=surfaces.Where(r=>r.name=="Tenement upper floor" && Mathf.Abs(r.bounds.max.z+14.54f)<.08f
                && r.bounds.center.x < 33f && r.bounds.center.x > -24f).OrderBy(r=>r.bounds.center.x).ToArray();
            for(int i=0;i<blocks.Length;i++)
            {
                var b=blocks[i].bounds;
                bool OnFace(MeshRenderer r)=>Mathf.Abs(r.bounds.center.z-b.max.z)<.35f
                    && r.bounds.center.x>b.min.x && r.bounds.center.x<b.max.x;
                var axes=surfaces.Where(r=>r.name=="Recessed sash frame" && OnFace(r) && r.bounds.center.y<6.5f)
                    .OrderBy(r=>r.bounds.center.x).Select(r=>r.bounds).ToArray();
                if(axes.Length==0) throw new InvalidOperationException("Missing housing sash axes at "+b.center);
                Material Pane(int col,int row)
                {
                    int key=(i*13+col*7+row*11)%13;
                    return key<8 ? glass : key<12 ? curtain : room;
                }
                foreach(var pane in surfaces.Where(r=>r.name=="Clouded glazing" && OnFace(r)))
                {
                    int col=Array.FindIndex(axes,a=>Mathf.Abs(a.center.x-pane.bounds.center.x)<.08f);
                    if(col>=0) pane.sharedMaterial=Pane(col,pane.bounds.center.y<6.5f?0:1);
                }

                var bay=Group(root,"Shop housing - "+i);
                float face=b.max.z-.32f, top=b.max.y, width=b.size.x;
                int floors=i%5==1 || i%5==2 ? 2 : 1;
                float roof=top+floors*FloorPitch;
                const float depth=3.65f;
                Box("Rear return beneath setback",bay,new Vector3(b.center.x,(floor+top)*.5f,(face-depth+b.min.z)*.5f),
                    new Vector3(width,top-floor,b.min.z-(face-depth)),brick);
                Box("Upper masonry",bay,new Vector3(b.center.x,(roof+top)*.5f,face-depth*.5f),new Vector3(width,roof-top,depth),brick);
                foreach(float level in new[]{top,roof})
                {
                    float z=level==top?b.max.z:face;
                    Box("Coping",bay,new Vector3(b.center.x,level+.04f,z),new Vector3(width,.14f,.28f),dark);
                    Box("Snow on coping",bay,new Vector3(b.center.x,level+.13f,z),new Vector3(width-.035f,.045f,.26f),snow);
                }
                for(int row=0;row<floors;row++)
                {
                    float y=top+FloorPitch*(row+.5f);
                    for(int col=0;col<axes.Length;col++)
                    {
                        var axis=axes[col];
                        Window(new Vector3(axis.center.x,y,face),Quaternion.identity,axis.size.x,Pane(col,row+2));
                    }
                    // Gable windows overlook the lane only where the neighbouring mass leaves the return exposed.
                    foreach(int side in new[]{-1,1})
                    {
                        int neighbour=i+side;
                        if(neighbour>=0 && neighbour<blocks.Length && Mathf.Abs(blocks[neighbour].bounds.center.x-b.center.x)<width+.25f
                            && y<blocks[neighbour].bounds.max.y+((neighbour%5==1 || neighbour%5==2)?2:1)*FloorPitch) continue;
                        Window(new Vector3(b.center.x+side*width*.5f,y,face-depth*.52f),Quaternion.Euler(0,side*90f,0),1.16f,glass);
                    }
                }
                void Window(Vector3 at,Quaternion facing,float widthOfFrame,Material pane)
                {
                    void Part(string name,float dy,float dz,float w,float h,float thick,Material mat)
                        =>Box(name,bay,at+facing*new Vector3(0,dy,dz),new Vector3(w,h,thick),mat,facing);
                    Part("Sash reveal",0,.055f,widthOfFrame,1.45f,.14f,dark);
                    Part("Room behind sash",0,.135f,widthOfFrame-.14f,1.30f,.033f,pane);
                    Part("Meeting rail",.23f,.16f,widthOfFrame-.13f,.045f,.055f,enamel);
                    Part("Mullion",0,.163f,.049f,1.33f,.06f,enamel);
                    Part("Sill",-.74f,.10f,widthOfFrame+.12f,.105f,.32f,dark);
                    Part("Sill snow",-.674f,.12f,widthOfFrame+.09f,.034f,.30f,snow);
                }
                BatchFrontage(bay,"ShopHousing"+i);
            }
        }

        // One saved renderer per frontage, with a submesh per finish. Keep physical parts and colliders together.
        static void BatchFrontage(Transform root,string assetName)
        {
            var renderers=root.GetComponentsInChildren<MeshRenderer>();
            var groups=renderers.GroupBy(r=>r.sharedMaterial).ToArray();
            var parts=groups.Select(g=>
            {
                var mesh=new Mesh();
                mesh.CombineMeshes(g.Select(r=>new CombineInstance{mesh=r.GetComponent<MeshFilter>().sharedMesh,
                    transform=root.worldToLocalMatrix*r.localToWorldMatrix}).ToArray());
                return new CombineInstance{mesh=mesh};
            }).ToArray();
            var combined=new Mesh{name="Frontage_"+assetName};
            combined.CombineMeshes(parts,false,false);
            foreach(var part in parts) Object.DestroyImmediate(part.mesh);
            string path=PlayableDir+"/"+combined.name+".asset";
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!saved){AssetDatabase.CreateAsset(combined,path);saved=combined;}
            else {EditorUtility.CopySerialized(combined,saved);EditorUtility.SetDirty(saved);Object.DestroyImmediate(combined);}
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=saved;
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials=groups.Select(g=>g.Key).ToArray();
            foreach(var r in renderers)
            {
                if(!r.GetComponent<Collider>()) Object.DestroyImmediate(r.gameObject);
                else {Object.DestroyImmediate(r.GetComponent<MeshFilter>());Object.DestroyImmediate(r);}
            }
        }
    }
}

