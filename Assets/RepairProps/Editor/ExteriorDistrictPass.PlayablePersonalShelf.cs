using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        // Each cross section gives the centre x, height, half width and half depth.
        // For the shirt the shallow undulations continue across rows like hanging cloth.
        static Mesh ShelfProfile(string name, Vector4[] sections, float fold)
        {
            const int sides=48;
            var vertices=new List<Vector3>(); var uv=new List<Vector2>(); var triangles=new List<int>();
            for(int row=0;row<sections.Length;row++)
            {
                var s=sections[row];
                for(int col=0;col<=sides;col++)
                {
                    float angle=2*Mathf.PI*col/sides;
                    float ripple=fold*Mathf.Sin(angle*9+s.y*3);
                    vertices.Add(new Vector3(s.x+Mathf.Cos(angle)*s.z,s.y+ripple*.20f,Mathf.Sin(angle)*(s.w+ripple)));
                    uv.Add(new Vector2((float)col/sides,(float)row/(sections.Length-1)));
                    if(row==sections.Length-1 || col==sides) continue;
                    int a=row*(sides+1)+col,b=a+sides+1;
                    triangles.AddRange(new[]{a,b,b+1,a,b+1,a+1});
                }
            }
            return RestMesh(name,vertices,triangles,uv);
        }

        static void DressClerksShelf(Transform group,Material steel,Material wood,Material enamel,Material folded)
        {
            var cotton=RestFinish("Washed slate blue twill",Hex("#658596"),AssetDatabase.LoadAssetAtPath<Texture2D>(RestDir+"/Shift twill.png"));
            cotton.SetTextureScale("_BaseMap",new Vector2(11,6));
            EditorUtility.SetDirty(cotton); AssetDatabase.SaveAssetIfDirty(cotton);
            var binding=RestFinish("Work shirt binding",Hex("#415965"));
            var amber=RestFinish("Amber wash bottle",Hex("#BB783E"));
            var glaze=RestFinish("Seafoam enamel",Hex("#ADCFC6"));
            var ink=RestFinish("Basin rolled rim",Hex("#315958"));
            var bar=new Vector3(.52f,1.833f,5.15f);
            Rod("Wardrobe rail",group,bar+Vector3.left*.33f,bar+Vector3.right*.38f,.012f,steel);
            foreach(float x in new[]{.19f,.90f})
            {
                var bracket=new Vector3(x,bar.y,5.28f);
                Rod("Rail upright",group,new Vector3(x,1.57f,5.28f),bracket,.012f,steel);
                Rod("Rail return",group,bracket,new Vector3(x,bar.y,bar.z),.012f,steel);
            }
            var hem=new Vector3(bar.x,1.054f,bar.z);
            Vector3 At(float x,float y,float z=0) => hem+new Vector3(x,y,z);
            var hook=At(0,.69f);
            Rod("Hanger hook",group,hook,At(0,.763f,-.016f),.005f,steel);
            Rod("Hanger hook crown",group,At(0,.763f,-.016f),At(0,.795f,.002f),.005f,steel);
            Rod("Hanger hook return",group,At(0,.795f,.002f),At(0,.778f,.020f),.005f,steel);
            foreach(int side in new[]{-1,1})
                Rod("Beech hanger shoulder",group,hook,At(side*.196f,.602f),.013f,wood);
            var body=ShelfProfile("Hanging overshirt",new[]{
                new Vector4(-.007f,0,.197f,.058f),new Vector4(-.008f,.015f,.199f,.059f),
                new Vector4(-.007f,.15f,.183f,.055f),new Vector4(-.003f,.37f,.181f,.060f),
                new Vector4(0,.52f,.193f,.068f),new Vector4(0,.596f,.179f,.065f),
                new Vector4(0,.637f,.117f,.055f),new Vector4(0,.661f,.064f,.041f)},.008f);
            MeshObj("Night clerk's overshirt",group,body,cotton,hem,Quaternion.identity);
            foreach(int side in new[]{-1,1})
            {
                var arm=ShelfProfile(side<0?"Left hanging sleeve":"Right hanging sleeve",new[]{
                    new Vector4(side*.241f,.116f,.042f,.040f),new Vector4(side*.243f,.19f,.046f,.043f),
                    new Vector4(side*.239f,.27f,.052f,.052f),new Vector4(side*.226f,.36f,.060f,.058f),
                    new Vector4(side*.201f,.46f,.069f,.065f),new Vector4(side*.174f,.53f,.075f,.064f),
                    new Vector4(side*.151f,.579f,.067f,.055f),new Vector4(side*.128f,.608f,.042f,.05f),
                    new Vector4(side*.124f,.617f,.006f,.008f)},.006f);
                MeshObj("Slack sleeve",group,arm,cotton,hem,Quaternion.identity);
                var cuff=Cyl("Button cuff",group,At(side*.241f,.133f),.045f,.038f,binding);
                cuff.transform.localScale=Vector3.Scale(cuff.transform.localScale,new Vector3(1,1,.95f));
            }
            // Sample the actual cloth front so the sewn pieces follow the folds.
            var verts=body.vertices; var faces=body.triangles;
            Vector3 Face(Vector2 point,float lift)
            {
                float front=0;
                for(int i=0;i<faces.Length;i+=3)
                {
                    var a=verts[faces[i]]; var b=verts[faces[i+1]]-a; var c=verts[faces[i+2]]-a;
                    float det=b.x*c.y-b.y*c.x;
                    if(Mathf.Abs(det)<.0000001f) continue;
                    float x=point.x-a.x,y=point.y-a.y;
                    float u=(x*c.y-y*c.x)/det,v=(b.x*y-b.y*x)/det;
                    if(u>=0 && v>=0 && u+v<=1) front=Mathf.Min(front,a.z+u*b.z+v*c.z);
                }
                return new Vector3(point.x,point.y,front-lift);
            }
            void Panel(string name,Material fabric,float lift,params Vector2[] corners)
            {
                var v=new List<Vector3>(); var uv=new List<Vector2>(); var tris=new List<int>();
                var center=Vector2.zero; foreach(var p in corners) center+=p;
                center/=corners.Length;
                v.Add(Face(center,lift+.002f)); uv.Add(center);
                for(int i=0;i<corners.Length;i++)
                {
                    var start=corners[i]; var end=corners[(i+1)%corners.Length];
                    int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(start,end)/.016f));
                    for(int j=0;j<count;j++)
                    {
                        var p=Vector2.Lerp(start,end,(float)j/count);
                        v.Add(Face(p,lift)); uv.Add(p);
                    }
                }
                for(int i=1;i<v.Count;i++)
                {
                    int next=i==v.Count-1 ? 1 : i+1;
                    if(Vector3.Cross(v[i]-v[0],v[next]-v[0]).z<0) tris.AddRange(new[]{0,i,next});
                    else tris.AddRange(new[]{0,next,i});
                }
                MeshObj(name,group,RestMesh(name,v,tris,uv),fabric,hem,Quaternion.identity);
            }
            foreach(int side in new[]{-1,1})
            {
                Vector2 Lapel(float x,float y) => new Vector2(side*x,y);
                Panel(side<0?"Left collar leaf":"Right collar leaf",binding,.004f,Lapel(.012f,.643f),Lapel(.052f,.651f),Lapel(.094f,.616f),Lapel(.064f,.56f),Lapel(.005f,.606f));
            }
            Panel("Breast patch pocket",cotton,.003f,new Vector2(.050f,.488f),new Vector2(.134f,.486f),new Vector2(.131f,.413f),new Vector2(.094f,.397f),new Vector2(.050f,.411f));
            Panel("Pocket hem",binding,.005f,new Vector2(.050f,.488f),new Vector2(.134f,.486f),new Vector2(.134f,.480f),new Vector2(.050f,.482f));
            Panel("Button stand",binding,.002f,new Vector2(-.010f,.604f),new Vector2(.010f,.604f),new Vector2(.010f,.01f),new Vector2(-.010f,.01f));
            for(int i=0;i<5;i++)
                Sphere("Shirt button",group,hem+Face(new Vector2(0,.071f+i*.107f),.006f),.005f,enamel);

            // The lower shelf is deep enough to keep the basin and the upright bottles on the same deck.
            const float deck=.613f;
            var basin=new Vector3(.51f,deck,5.44f);
            MeshObj("Enamel washbasin",group,ShelfProfile("Washbasin shell",new[]{
                new Vector4(0,0,.079f,.079f),new Vector4(0,.009f,.11f,.11f),
                new Vector4(0,.038f,.144f,.144f),new Vector4(0,.087f,.171f,.171f),
                new Vector4(0,.096f,.177f,.177f),new Vector4(0,.098f,.169f,.169f),
                new Vector4(0,.080f,.160f,.160f),new Vector4(0,.025f,.103f,.103f),
                new Vector4(0,.015f,.001f,.001f)},0),glaze,basin,Quaternion.identity);
            MeshObj("Dark enamel lip",group,ShelfProfile("Washbasin rim",new[]{
                new Vector4(0,.090f,.175f,.175f),new Vector4(0,.095f,.179f,.179f),
                new Vector4(0,.100f,.176f,.176f),new Vector4(0,.098f,.168f,.168f)},0),ink,basin,Quaternion.identity);
            var flask=new Vector3(.035f,deck,5.46f);
            MeshObj("Refillable soap bottle",group,ShelfProfile("Hand soap",new[]{
                new Vector4(0,0,.045f,.032f),new Vector4(0,.014f,.049f,.036f),
                new Vector4(0,.134f,.049f,.036f),new Vector4(0,.158f,.030f,.025f),
                new Vector4(0,.162f,.016f,.016f)},0),amber,flask,Quaternion.identity);
            Cyl("Soap pump collar",group,flask+Vector3.up*.168f,.021f,.024f,ink);
            Rod("Pump stem",group,flask+Vector3.up*.177f,flask+Vector3.up*.202f,.009f,enamel);
            Box("Pump spout",group,flask+new Vector3(.025f,.206f,0),new Vector3(.074f,.013f,.021f),enamel);
            Box("Bottle label",group,flask+new Vector3(0,.085f,-.034f),new Vector3(.058f,.062f,.003f),enamel);
            var tumbler=new Vector3(.202f,deck,5.46f);
            MeshObj("Toothbrush beaker",group,ShelfProfile("Open wash beaker",new[]{
                new Vector4(0,0,.032f,.032f),new Vector4(0,.103f,.045f,.045f),
                new Vector4(0,.105f,.039f,.039f),new Vector4(0,.013f,.029f,.029f)},0),enamel,tumbler,Quaternion.identity);
            var tip=tumbler+new Vector3(.041f,.186f,-.006f);
            Rod("Brush handle",group,tumbler+new Vector3(-.013f,.032f,0),tip,.006f,ink);
            Box("Toothbrush head",group,tip,new Vector3(.013f,.027f,.011f),ink,Quaternion.Euler(0,0,-18));
            Box("Bristles",group,tip+Vector3.back*.007f,new Vector3(.012f,.021f,.006f),enamel,Quaternion.Euler(0,0,-18));
            var soap=Sphere("Used soap",group,basin+new Vector3(.02f,.028f,-.015f),.04f,folded);
            soap.transform.localScale=new Vector3(.076f,.028f,.047f);
        }
    }
}
