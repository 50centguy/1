using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string RestDir = PlayableDir + "/NightRest";
        const string RestGroup = "Night clerk - off shift";

        [MenuItem("Border Repair/Berth 04/Refresh night clerk bedroom")]
        public static void RefreshNightRest()
        {
            if (InteriorArtIsRegistered())
            {
                Debug.Log("The night-shift dressing is now editable in B1_InteriorArt. Use Open B1 Interior for Editing.");
                return;
            }
            var scene = EditorSceneManager.OpenScene(PlayableDistrict);
            var holder = scene.GetRootGameObjects().Single(o => o.name == "District - moved to meet the clinic door").transform;
            var room = holder.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Back room - store and night shift (generated)");
            DressNightRest(room);
            var kit = holder.Cast<Transform>().Single(t => t.name.StartsWith(B1KitRoot + " -", StringComparison.Ordinal));
            FitBedroomKitStock(kit);
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Bedroom scene was not saved.");
        }

        static void PackNightStock(Transform rack, Transform carton, float z, float preferredHeight)
        {
            var b = KitBounds(carton.gameObject);
            carton.localScale *= Mathf.Min(.33f/b.size.x, .54f/b.size.z);
            // Find the actual shelf deck under this box, rather than guessing the kit's shelf spacing.
            float best = float.NaN;
            foreach (var filter in rack.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var v = mesh.vertices.Select(filter.transform.TransformPoint).ToArray();
                var triangles = mesh.triangles;
                for (int i=0; i<triangles.Length; i+=3)
                {
                    var a=v[triangles[i]]; var u=v[triangles[i+1]]-a; var w=v[triangles[i+2]]-a;
                    float det=u.x*w.z-u.z*w.x;
                    if (Mathf.Abs(det)<.00001f || Vector3.Cross(u,w).normalized.y<.98f) continue;
                    float dx=WestShelfX-a.x, dz=z-a.z;
                    float s=(dx*w.z-dz*w.x)/det, t=(u.x*dz-u.z*dx)/det;
                    if (s<0 || t<0 || s+t>1) continue;
                    float y=a.y+s*u.y+t*w.y;
                    if (y<.2f || y>1.85f) continue;
                    if (float.IsNaN(best) || Mathf.Abs(y-preferredHeight)<Mathf.Abs(best-preferredHeight)) best=y;
                }
            }
            if (float.IsNaN(best)) throw new InvalidOperationException("Missing west shelf deck for " + carton.name);
            // Only upward-facing deck triangles support stock.
            Set(carton.gameObject, WestShelfX,best+.003f,z);
        }

        static Material RestFinish(string name, Color colour, Texture texture = null, bool glow = false)
        {
            string path=RestDir+"/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,path); }
            m.SetColor("_BaseColor",colour);
            m.SetTexture("_BaseMap",texture);
            m.SetFloat("_Smoothness", glow ? .42f : .15f);
            if (glow)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(1.65f,.98f,.45f));
                m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        // Baked meshes with stable asset IDs let a focused refresh and a full district rebuild use the same art.
        static Mesh RestMesh(string name, List<Vector3> vertices, List<int> triangles, List<Vector2> uv)
        {
            string path=RestDir+"/"+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh=new Mesh {name=name}; AssetDatabase.CreateAsset(mesh,path); }
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.SetUVs(0,uv);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssetIfDirty(mesh);
            return mesh;
        }

        // A single length of wool across the foot of the cot, sagging over both mattress edges.
        static Mesh CotThrow()
        {
            var v=new List<Vector3>(); var uv=new List<Vector2>(); var tri=new List<int>();
            const int nx=32, nz=24;
            for (int j=0;j<=nz;j++) for (int i=0;i<=nx;i++)
            {
                float u=(float)i/nx, t=(float)j/nz;
                float q=t*1.24f-.62f, drop=Mathf.Max(0,Mathf.Abs(q)-.337f);
                float wave=Mathf.Sin(17*u+2*t)+.55f*Mathf.Sin(30*u-3*t);
                float z=Mathf.Sign(q)*(Mathf.Min(.337f,Mathf.Abs(q))+.04f*(1-Mathf.Exp(-drop*32))+.008f*wave*drop*3);
                float y=.012f+.009f*wave+.008f*Mathf.Cos(t*9+u*5)-drop*.82f;
                float x=(u-.5f)*1.17f+.014f*Mathf.Sin(9*t+u*4);
                v.Add(new Vector3(x,y,z)); uv.Add(new Vector2(u,t));
                if(i==nx || j==nz) continue;
                int a=j*(nx+1)+i, b=a+nx+1;
                tri.AddRange(new[]{a,b,b+1,a,b+1,a+1});
            }
            return RestMesh("Wool throw",v,tri,uv);
        }

        static Mesh BedLinen()
        {
            // Sewn rectangular envelope with full corners, a pinched hem and a gently creased crown.
            var vertices=new List<Vector3>(); var indices=new List<int>(); var uv=new List<Vector2>();
            const int nx=20,nz=26;
            for (int side=0;side<2;side++)
            for (int j=0;j<=nz;j++) for (int i=0;i<=nx;i++)
            {
                float u=(float)i/nx,t=(float)j/nz,x=2*u-1,z=2*t-1;
                float fullness=Mathf.Pow(Mathf.Max(0,(1-x*x)*(1-z*z)),.46f);
                float wrinkle=.09f*Mathf.Sin(z*16+x*5)*Mathf.Abs(x);
                float height=side==0 ? (.51f+wrinkle-.06f*Mathf.Cos(z*5))*fullness : -.39f*fullness;
                vertices.Add(new Vector3(x*(.5f-.033f*Mathf.Pow(Mathf.Abs(z),6)),height,z*(.5f-.038f*Mathf.Pow(Mathf.Abs(x),5))));
                uv.Add(new Vector2(u,t));
                if (i==nx || j==nz) continue;
                int a=vertices.Count-1,b=a+nx+1;
                indices.AddRange(side==0 ? new[]{a,b,b+1,a,b+1,a+1} : new[]{a,b+1,b,a,a+1,b+1});
            }
            return RestMesh("Stitched linen cushion",vertices,indices,uv);
        }

        // Personal shelves above waist height and the wash shelf at the bed end.
        static bool IsLinenShelf(Vector3 position) => position.y>.96f || position.x>-.30f;

        static Mesh BedLampShade()
        {
            var v=new List<Vector3>(); var uv=new List<Vector2>(); var indices=new List<int>();
            var rings=new[]{new Vector2(.042f,.09f),new Vector2(.059f,.084f),new Vector2(.119f,.003f),
                new Vector2(.123f,-.012f),new Vector2(.120f,-.019f),new Vector2(.115f,-.017f),new Vector2(.054f,.078f)};
            const int n=28;
            for (int j=0;j<rings.Length;j++) for (int i=0;i<=n;i++)
            {
                float a=2*Mathf.PI*i/n;
                v.Add(new Vector3(rings[j].x*Mathf.Cos(a),rings[j].y,rings[j].x*Mathf.Sin(a)));
                uv.Add(new Vector2((float)i/n,(float)j/(rings.Length-1)));
                if(i==n || j==rings.Length-1) continue;
                int k=j*(n+1)+i, b=k+n+1;
                indices.AddRange(new[]{k,k+1,b+1,k,b+1,b});
            }
            return RestMesh("Enamel reading shade",v,indices,uv);
        }

        static void DressNightRest(Transform room)
        {
            var old=room.Find(RestGroup);
            if(old) Object.DestroyImmediate(old.gameObject);
            var g=Group(room,RestGroup);
            var cot=room.Find("Cot - the night clerk's");
            // Put the long side of the bed towards the door, head in the quiet north-east corner.
            var turn=Quaternion.Euler(0,90,0);
            cot.SetPositionAndRotation(new Vector3(2.14f,0,5.20f)-turn*new Vector3(3.02f,0,4.67f),turn);
            Material From(string path) => AssetDatabase.LoadAssetAtPath<Material>(path);
            string interior="Assets/RepairProps/Scenes/Temp_InteriorPass/Materials/";
            var steel=cot.Find("Cot leg").GetComponent<Renderer>().sharedMaterial;
            var wood=cot.Find("Crate, bedside").GetComponent<Renderer>().sharedMaterial;
            var cream=From(interior+"Int_-_mug__white.mat");
            var red=From(interior+"Int_-_thermos__dull_red.mat");
            var green=cot.parent.Find("Door/Door leaf, open").GetComponent<Renderer>().sharedMaterial;
            var cloth=RestFinish("Woven blanket",Color.white,AssetDatabase.LoadAssetAtPath<Texture2D>(RestDir+"/Night shift wool.png"));
            var linen=RestFinish("Linen",Hex("#C6BA98"), AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/BorderRepair/Art/UnifiedClinic/Textures/T_UC_Fabric.png"));
            var paper=RestFinish("Warm paper",Hex("#DFD0A6"));
            var diffuser=RestFinish("Reading diffuser",Hex("#F8C986"),null,true);
            cot.Find("Blanket, folded back").gameObject.SetActive(false);
            cot.Find("Blanket, fold").gameObject.SetActive(false);
            cot.Find("Pillow").gameObject.SetActive(false);
            MeshObj("Striped wool throw",g,CotThrow(),cloth,new Vector3(1.81f,.511f,5.20f),Quaternion.identity);
            var cushion=BedLinen();
            var pillow=MeshObj("Linen pillow",g,cushion,linen,new Vector3(2.82f,.548f,5.19f),Quaternion.Euler(-3,5,-3));
            pillow.transform.localScale=new Vector3(.40f,.147f,.59f);
            var shelf=room.Find("Shelving - stock and parts");
            foreach (Transform item in shelf)
                if ((item.name=="Carton" || item.name=="Parts bin" || item.name=="Cable coil" || item.name=="Robot head shell, spare") && IsLinenShelf(item.position))
                    item.gameObject.SetActive(false);
            var kitShelf=room.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="B1 - waiting bench and cartons");
            if (kitShelf)
                foreach (Transform item in kitShelf)
                    if (item.gameObject.activeSelf && item.name.StartsWith("Box",StringComparison.Ordinal) && IsLinenShelf(KitBounds(item.gameObject).center))
                    {
                        item.gameObject.SetActive(false);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(item.gameObject);
                    }
            var faded=RestFinish("Folded cotton",Hex("#899685"));
            foreach(var layer in new[]{0,1})
            {
                var towel=MeshObj("Clean folded linen",g,cushion,layer==0 ? faded : linen,new Vector3(-.17f,1.126f+.061f*layer,5.48f),Quaternion.Euler(0,3-7*layer,0));
                towel.transform.localScale=new Vector3(.43f,.083f,.32f);
            }
            DressClerksShelf(g,steel,wood,cream,faded);
            // Bound canvas roll behind the pillow; the two rail uprights join the bed frame.
            foreach(float z in new[]{4.88f,5.52f}) Rod("Cot head rail",g,new Vector3(3.054f,.36f,z),new Vector3(3.054f,.76f,z),.013f,steel);
            Rod("Cot head rail top",g,new Vector3(3.054f,.76f,4.88f),new Vector3(3.054f,.76f,5.52f),.013f,steel);
            Box("Canvas sling",g,new Vector3(3.051f,.635f,5.20f),new Vector3(.023f,.19f,.59f),linen);

            var crate=cot.Find("Crate, bedside");
            crate.SetPositionAndRotation(new Vector3(3.12f,.22f,4.50f),Quaternion.identity);
            Box("Bedside top",g,new Vector3(3.12f,.454f,4.50f),new Vector3(.52f,.028f,.46f),wood);
            Box("Bedside drawer",g,new Vector3(2.894f,.342f,4.50f),new Vector3(.022f,.145f,.347f),wood);
            Rod("Drawer pull",g,new Vector3(2.864f,.367f,4.45f),new Vector3(2.864f,.367f,4.55f),.009f,steel);
            var flask=cot.Find("Thermos");
            flask.position=new Vector3(3.27f,.588f,4.58f);
            flask.GetComponent<Renderer>().sharedMaterial=red;
            Cyl("Flask steel lid",g,new Vector3(3.27f,.725f,4.58f),.044f,.035f,steel);
            var cup=new Vector3(3.023f,.510f,4.40f);
            Cyl("Enamel cup",g,cup,.045f,.085f,cream);
            Cyl("Tea",g,cup+Vector3.up*.044f,.040f,.002f,wood);
            Rod("Cup handle",g,cup+new Vector3(-.038f,.024f,0),cup+new Vector3(-.069f,.019f,0),.006f,cream);
            Rod("Cup handle",g,cup+new Vector3(-.069f,.019f,0),cup+new Vector3(-.069f,-.014f,0),.006f,cream);
            Rod("Cup handle",g,cup+new Vector3(-.069f,-.014f,0),cup+new Vector3(-.038f,-.022f,0),.006f,cream);
            var book=cot.Find("Paperback");
            book.SetPositionAndRotation(new Vector3(3.05f,.481f,4.61f),Quaternion.Euler(0,-9,0));
            Box("Paperback pages",g,book.position+Vector3.up*.015f,new Vector3(.116f,.011f,.171f),paper,book.rotation);
            Box("Worn cover",g,book.position+Vector3.up*.022f,new Vector3(.125f,.003f,.18f),green,book.rotation);
            Box("Ribbon bookmark",g,book.position+new Vector3(-.018f,.018f,-.091f),new Vector3(.010f,.003f,.039f),red,book.rotation);

            var wall=Vector3.back;
            Box("Reader wall plate",g,new Vector3(2.76f,1.46f,5.723f),new Vector3(.095f,.15f,.04f),green);
            var hinge=new Vector3(2.75f,1.48f,5.69f);
            var joint=new Vector3(2.71f,1.58f,5.47f);
            var top=new Vector3(2.65f,1.47f,5.35f);
            Rod("Reading lamp arm",g,hinge,joint,.016f,steel);
            Rod("Reading lamp arm",g,joint,top,.017f,green);
            Sphere("Lamp joint",g,joint,.027f,steel);
            var shadeRot=Quaternion.Euler(14,0,-14);
            var shadeCentre=top-shadeRot*Vector3.up*.09f;
            MeshObj("Reading lamp shade",g,BedLampShade(),green,shadeCentre,shadeRot);
            var lens=Cyl("Reading lamp lens",g,shadeCentre-shadeRot*Vector3.up*.01f,.108f,.012f,diffuser,shadeRot);
            var lamp=new GameObject("Bedside reading pool").AddComponent<Light>();
            lamp.transform.SetParent(g,false);
            lamp.transform.position=lens.transform.position+Vector3.down*.065f;
            lamp.type=LightType.Spot; lamp.color=new Color(1,.82f,.63f); lamp.intensity=3.2f; lamp.range=2.8f;
            lamp.spotAngle=122f; lamp.innerSpotAngle=58f;
            lamp.transform.rotation=Quaternion.LookRotation(new Vector3(.10f,-1f,-.19f));
            lamp.shadows=LightShadows.Soft;
            var calendar=From(interior+"Int_-_calendar.mat");
            Decal("Clerk's calendar",g,new Vector3(2.12f,1.31f,5.742f),wall,.285f,.39f,calendar);
            Box("Calendar clip",g,new Vector3(2.12f,1.508f,5.715f),new Vector3(.086f,.020f,.015f),steel);
            var rim=RestFinish("Rug border",Hex("#514943"));
            Box("Bedside mat binding",g,new Vector3(2.14f,.006f,4.38f),new Vector3(1.32f,.012f,.54f),rim);
            var rug=RestFinish("Worn floor mat",Hex("#8C876E"),AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/BorderRepair/Art/UnifiedClinic/Textures/T_UC_Fabric.png"));
            Box("Woven bedside mat",g,new Vector3(2.14f,.014f,4.38f),new Vector3(1.28f,.005f,.50f),rug);
        }
    }
}
