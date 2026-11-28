#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BorderRepair.RepairProps.UI.Tests
{
    // Reads the actual Game View target, including the player HUD, with one image
    // per simulation tick. A separate encoder handles platform-dependent row order.
    sealed class MoritaGameCapture : IDisposable
    {
        readonly string directory;
        readonly EditorWindow view;
        readonly FieldInfo target;
        readonly Texture2D pixels;
        readonly BinaryWriter poses;
        readonly BinaryWriter tools;
        readonly Transform[] heads;
        readonly StreamWriter steps;
        readonly Transform[] tracks;
        int number;
        public MoritaGameCapture(string directory,Transform model)
        {
            this.directory=directory;
            Directory.CreateDirectory(directory);
            var type=typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeView",true);
            var flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
            view=(EditorWindow)type.GetMethod("GetMainPlayModeView",flags).Invoke(null,null);
            target=type.GetField("m_TargetTexture",flags);
            pixels=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            var upper=model.parent.parent.Find("Morita • shoulder to fixed elbow bearing");
            tracks=model.Cast<Transform>().Concat(upper.Cast<Transform>()).Concat(upper.parent.parent.Find("Morita • fixed chest socket").Cast<Transform>()).ToArray();
            heads=SurgeryProcedureRuntime.Current.transform.Find("Morita service wrist").Cast<Transform>().ToArray();
            tools=new BinaryWriter(File.Create(Path.Combine(directory,"service-tools.bin")));
            tools.Write(heads.Length);
            foreach(var t in heads){byte[] bytes=Encoding.UTF8.GetBytes(t.name);tools.Write(bytes.Length);tools.Write(bytes);}
            DumpSurfaces("bedside");
            poses=new BinaryWriter(File.Create(Path.Combine(directory,"poses.bin")));
            poses.Write(tracks.Length);
            foreach(var t in tracks){byte[] b=Encoding.UTF8.GetBytes(t.name);poses.Write(b.Length);poses.Write(b);}
            steps=new StreamWriter(Path.Combine(directory,"steps.csv"));
            steps.WriteLine("frame,action,progress");
            File.WriteAllText(Path.Combine(directory,"image-origin.txt"),SystemInfo.graphicsUVStartsAtTop?"flip":"upright");
        }
        bool sentTray;
        void DumpSurfaces(string name)
        {
            using var writer=new BinaryWriter(File.Create(Path.Combine(directory,name+".bin")));
            var surfaces=SurgeryTableV2Runtime.Current.Table.GetComponentsInChildren<MeshRenderer>(true);
            void Save(string label, Mesh mesh, Matrix4x4 matrix,int start=0,int count=int.MaxValue)
            {
                using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
                var src=data[0];
                byte[] text=Encoding.UTF8.GetBytes(label);writer.Write(text.Length);writer.Write(text);
                using var pos=new Unity.Collections.NativeArray<Vector3>(src.vertexCount,Unity.Collections.Allocator.Temp);
                src.GetVertices(pos);writer.Write(pos.Length);
                for(int j=0;j<pos.Length;j++){var v=matrix.MultiplyPoint3x4(pos[j]);writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}
                int n=0;for(int j=start;j<src.subMeshCount && j-start<count;j++)if(src.GetSubMesh(j).topology==MeshTopology.Triangles)n+=src.GetSubMesh(j).indexCount;
                writer.Write(n);
                for(int j=start;j<src.subMeshCount && j-start<count;j++)
                {
                    var sub=src.GetSubMesh(j);if(sub.topology!=MeshTopology.Triangles)continue;
                    using var idx=new Unity.Collections.NativeArray<int>(sub.indexCount,Unity.Collections.Allocator.Temp);
                    src.GetIndices(idx,j);foreach(var i in idx)writer.Write(i);
                }
            }
            foreach(var v in surfaces)
                if(v.enabled && !v.forceRenderingOff && v.gameObject.activeInHierarchy && v.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh!=null)
                    Save(v.name,mf.sharedMesh,v.localToWorldMatrix,v.isPartOfStaticBatch?v.subMeshStartIndex:0,v.sharedMaterials.Length);
            foreach(var skin in SurgeryPatientRuntime.Current.Patient.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if(skin.forceRenderingOff || !skin.enabled || skin.name!="Morita_Body")continue;
                var mesh=new Mesh();skin.BakeMesh(mesh,true);Save("Patient body",mesh,skin.localToWorldMatrix);UnityEngine.Object.DestroyImmediate(mesh);
            }
            writer.Write(0);
        }

        public void Frame(string action,float progress)
        {
            if(!sentTray && action=="swap.remove" && progress>.01f){DumpSurfaces("tray-open");sentTray=true;}
            view.Repaint();
            var rt=(RenderTexture)target.GetValue(view);
            if(rt==null||rt.width!=pixels.width||rt.height!=pixels.height)throw new InvalidOperationException("Game View changed during capture");
            var prev=RenderTexture.active;
            try
            {
                RenderTexture.active=rt; pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                File.WriteAllBytes(Path.Combine(directory,number.ToString("D5")+".jpg"),pixels.EncodeToJPG(88));
            }
            finally{RenderTexture.active=prev;}
            steps.WriteLine(FormattableString.Invariant($"{number},{action},{progress:F5}"));
            foreach(var t in tracks)
            {
                poses.Write(t.gameObject.activeInHierarchy);
                var m=t.localToWorldMatrix;
                for(int i=0;i<3;i++)for(int j=0;j<4;j++)poses.Write(m[i,j]);
            }
            foreach(var t in heads)
            {
                tools.Write(t.gameObject.activeInHierarchy);
                var m=t.localToWorldMatrix;
                for(int i=0;i<3;i++)for(int j=0;j<4;j++)tools.Write(m[i,j]);
            }
            number++;
        }
        public void Dispose(){steps.Dispose();poses.Dispose();tools.Dispose();UnityEngine.Object.DestroyImmediate(pixels);}
    }
}
#endif
