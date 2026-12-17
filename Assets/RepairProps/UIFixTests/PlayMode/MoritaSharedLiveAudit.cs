#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class MoritaSharedLiveAudit
    {
        readonly B1SurgeryIntegrationTests fixture = new B1SurgeryIntegrationTests();
        readonly string dir = Environment.GetEnvironmentVariable("MORITA_SHARED_RUN");
        GameLanguage language;
        bool hadLanguage, oldEnabled;
        int oldRate;
        Mouse mouse, native;
        bool nativeOn, captured, held;
        Vector2 pointer;
        EditorWindow window;
        FieldInfo tex;
        int frame;
        Texture2D photo;
        RenderTexture small;
        SurgeryCloseupRuntime view;
        SurgeryProcedureRuntime op;
        SurgeryGantryV2Runtime gantry;
        Camera eye;
        Renderer[] links;
        Dictionary<Transform,float[]> rest = new Dictionary<Transform,float[]>();
        float maxStretch;
        string worstPart;
        string csv;
        void Note(string s) {File.AppendAllText(Path.Combine(dir,"events.txt"),s+"\n");UnityEngine.Debug.Log("[ArmLive] "+s);}
        static float[] Metric(Transform t) {
            var m=t.localToWorldMatrix;
            Vector3 a=m.GetColumn(0), b=m.GetColumn(1), c=m.GetColumn(2);
            return new[]{a.sqrMagnitude,b.sqrMagnitude,c.sqrMagnitude,Vector3.Dot(a,b),Vector3.Dot(b,c),Vector3.Dot(c,a)};
        }
        void CheckRig() {
            foreach(var entry in rest) {
                var val=Metric(entry.Key);
                for(int i=0;i<6;i++){float error=Mathf.Abs(val[i]-entry.Value[i])/Mathf.Max(.00000001f,entry.Value.Take(3).Max());
                    if(error>maxStretch){maxStretch=error;worstPart=entry.Key.name;}}
            }
        }
        void Snap(string tag) {
            var original=(RenderTexture)tex.GetValue(window);
            if(original==null || !original.IsCreated())return;
            var previous=RenderTexture.active;
            Graphics.Blit(original,small);RenderTexture.active=small;
            photo.ReadPixels(new Rect(0,0,small.width,small.height),0,0,false);photo.Apply(false,false);
            RenderTexture.active=previous;
            File.WriteAllBytes(Path.Combine(dir,"frames",frame.ToString("D5")+".jpg"),photo.EncodeToJPG(85));
            File.AppendAllText(Path.Combine(dir,"movie.csv"),frame+","+Time.unscaledTime.ToString("R",CultureInfo.InvariantCulture)+","+tag+"\n");frame++;
        }
        IEnumerator Clip(int count,string tag,Action each=null) {
            for(int i=0;i<count;i++){each?.Invoke();window.Repaint();yield return null;Snap(tag);CheckRig();}
        }
        IEnumerator Wait(Func<bool> ok,string what,int limit=1400) {
            for(int i=0;i<limit && !ok();i++){window.Repaint();yield return null;}
            Assert.IsTrue(ok(),what);
        }
        void SendPointer() {
            if(captured && (InputState.currentUpdateType & InputUpdateType.Dynamic)!=0) {
                mouse.MakeCurrent();
                InputSystem.QueueStateEvent(mouse,new MouseState{position=pointer}.WithButton(MouseButton.Left,held));
            }
        }
        [UnitySetUp] public IEnumerator Setup(){
            Directory.CreateDirectory(dir);Directory.CreateDirectory(Path.Combine(dir,"frames"));
            language=GameLocalization.Language;hadLanguage=PlayerPrefs.HasKey(GameLocalization.PreferenceKey);
            oldEnabled=SurgeryLinkRuntime.Enabled;oldRate=Time.captureFramerate;
            GameLocalization.Select(GameLanguage.Japanese);
            yield return fixture.SetUp();
            SurgeryLinkRuntime.Enabled=true;
            window=Resources.FindObjectsOfTypeAll<EditorWindow>().First(w=>w.GetType().Name=="GameView");
            tex=window.GetType().BaseType.GetField("m_TargetTexture",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
            Assert.IsNotNull(tex);
            small=new RenderTexture(1600,900,0,RenderTextureFormat.ARGB32);small.Create();
            photo=new Texture2D(small.width,small.height,TextureFormat.RGB24,false);
            mouse=(Mouse)typeof(B1SurgeryIntegrationTests).GetField("mouse",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(fixture);
            native=InputSystem.devices.OfType<Mouse>().FirstOrDefault(m=>m!=mouse && m.native);
            nativeOn=native!=null && native.enabled;
            if(nativeOn)InputSystem.DisableDevice(native);mouse.MakeCurrent();
            InputSystem.onBeforeUpdate+=SendPointer;
            view=SurgeryCloseupRuntime.Current;op=SurgeryProcedureRuntime.Current;gantry=SurgeryGantryV2Runtime.Current;
            eye=Berth04Playable.Current.Join.Eye;
            Note("device="+SystemInfo.graphicsDeviceName+" api="+SystemInfo.graphicsDeviceType+" cpu="+SystemInfo.processorType+
                " resolution="+Screen.width+"x"+Screen.height+" unity="+Application.unityVersion+" language="+GameLocalization.Language+
                " vsync="+QualitySettings.vSyncCount+" target="+Application.targetFrameRate+" uvFlip="+SystemInfo.graphicsUVStartsAtTop);
        }
        [UnityTearDown] public IEnumerator Teardown(){
            captured=false;InputSystem.onBeforeUpdate-=SendPointer;
            if(nativeOn)InputSystem.EnableDevice(native);
            if(photo!=null)Object.DestroyImmediate(photo);if(small!=null){small.Release();Object.DestroyImmediate(small);}
            Time.captureFramerate=oldRate;SurgeryLinkRuntime.Enabled=oldEnabled;
            GameLocalization.Select(language);if(!hadLanguage){PlayerPrefs.DeleteKey(GameLocalization.PreferenceKey);PlayerPrefs.Save();}
            Note("rig_max_metric_delta="+maxStretch.ToString("R")+" part="+worstPart);
            yield return fixture.TearDown();
        }
        int[] Visibility(Camera cam) {
            var previous=cam.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(640,360,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(640,360,TextureFormat.RGB24,false);
            var black=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var white=new Material(black);
            black.SetColor("_BaseColor",Color.black);white.SetColor("_BaseColor",Color.white);
            var originals=links.Select(r=>r.sharedMaterial).ToArray();
            Color32[] Read(){cam.Render();RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,640,360),0,0,false);pixels.Apply();return pixels.GetPixels32();}
            try {
                cam.targetTexture=rt;
                foreach(var r in links)r.sharedMaterial=black;
                var blank=Read();var counts=new int[links.Length];
                for(int i=0;i<links.Length;i++){
                    links[i].sharedMaterial=white;var image=Read();
                    for(int j=0;j<blank.Length;j++)if(image[j].r-blank[j].r>70 && image[j].g-blank[j].g>70 && image[j].b-blank[j].b>70)counts[i]++;
                    links[i].sharedMaterial=black;
                }
                return counts;
            } finally {
                for(int i=0;i<links.Length;i++)links[i].sharedMaterial=originals[i];
                cam.targetTexture=previous;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(black);Object.DestroyImmediate(white);Object.DestroyImmediate(pixels);
            }
        }
        void Dump(string phase){
            using var writer=new BinaryWriter(File.Create(Path.Combine(dir,phase+".bin")));
            void Save(string label, Mesh mesh, Matrix4x4 matrix,int start,int count){
                using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);var md=data[0];
                var name=System.Text.Encoding.UTF8.GetBytes(label);writer.Write(name.Length);writer.Write(name);
                using var verts=new Unity.Collections.NativeArray<Vector3>(md.vertexCount,Unity.Collections.Allocator.Temp);md.GetVertices(verts);
                writer.Write(verts.Length);foreach(var raw in verts){var v=matrix.MultiplyPoint3x4(raw);writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}
                int end=Math.Min(md.subMeshCount,start+count);int n=0;
                for(int j=start;j<end;j++){var sub=md.GetSubMesh(j);if(sub.topology==MeshTopology.Triangles)n+=sub.indexCount;}writer.Write(n);
                for(int j=start;j<end;j++){var sub=md.GetSubMesh(j);if(sub.topology!=MeshTopology.Triangles)continue;using var idx=new Unity.Collections.NativeArray<int>(sub.indexCount,Unity.Collections.Allocator.Temp);md.GetIndices(idx,j);foreach(int v in idx)writer.Write(v);}
            }
            void Group(Transform root,string key){
                if(root==null)return;
                foreach(var r in root.GetComponentsInChildren<MeshRenderer>()){
                    if(!r.enabled || r.forceRenderingOff || !r.TryGetComponent<MeshFilter>(out var mf)||mf.sharedMesh==null)continue;
                    string tag=key;
                    if(key=="gantry"){
                        var station=SurgeryProcedureRuntime.ToolOrder.FirstOrDefault(tool=>r.GetComponentsInParent<Transform>().Any(t=>t.name.Contains("_"+tool)));
                        if(station==null)continue;tag="arm/"+station;
                    }
                    Save(tag+"|"+r.transform.parent.name+"/"+r.name,mf.sharedMesh,r.localToWorldMatrix,r.isPartOfStaticBatch?r.subMeshStartIndex:0,r.sharedMaterials.Length);
                }
            }
            Group(gantry.Gantry.transform,"gantry");Group(op.transform.Find("Morita service wrist"),"wrist");
            var patient=SurgeryPatientRuntime.Current;Group(patient.Patient.transform,"patientPart");
            foreach(var skin in patient.Patient.GetComponentsInChildren<SkinnedMeshRenderer>()){
                if(!skin.enabled || skin.forceRenderingOff || skin.name!="Morita_Body")continue;
                var m=new Mesh();skin.BakeMesh(m);Save("skin|body",m,skin.localToWorldMatrix,0,m.subMeshCount);Object.DestroyImmediate(m);
            }
            Group(SurgeryTableV2Runtime.Current.Table.transform,"table");writer.Write(0);
        }
        IEnumerator Timing() {
            var timing=new FrameTiming[1];var sb=new System.Text.StringBuilder("i,wall_ms,cpu_ms,gpu_ms,frame_stamp,rendered,batches,tris\n");
            int renders=0;void End(ScriptableRenderContext context, Camera c){if(c==eye)renders++;}
            RenderPipelineManager.endCameraRendering+=End;
            try{
                for(int i=0;i<30;i++){window.Repaint();yield return null;}
                var watch=Stopwatch.StartNew();double old=watch.Elapsed.TotalMilliseconds;
                for(int i=0;i<180;i++){
                    int last=renders;FrameTimingManager.CaptureFrameTimings();window.Repaint();yield return null;
                    double now=watch.Elapsed.TotalMilliseconds;
                    uint n=FrameTimingManager.GetLatestTimings(1,timing);
                    sb.AppendFormat(CultureInfo.InvariantCulture,"{0},{1:F4},{2:F4},{3:F4},{4},{5},{6},{7}\n",i,now-old,n>0?timing[0].cpuFrameTime:0,n>0?timing[0].gpuFrameTime:0,n>0?timing[0].frameStartTimestamp:0,renders-last,UnityStats.batches,UnityStats.triangles);old=now;
                }
            }finally{RenderPipelineManager.endCameraRendering-=End;}
            File.WriteAllText(Path.Combine(dir,"timing.csv"),sb.ToString());Note("timing done");
        }
        [UnityTest,Timeout(600000)] public IEnumerator BedsidePoseAndTimings(){
            var table=SurgeryTableV2Runtime.Current;var patient=SurgeryPatientRuntime.Current;var walker=Berth04Playable.Current.Join.Walker;
            links=SurgeryProcedureRuntime.ToolOrder.Select(t=>gantry.ToolTip(t).GetComponentsInChildren<MeshRenderer>(true).Single(r=>r.name=="ForeLink")).Cast<Renderer>().ToArray();
            foreach(var r in gantry.Gantry.GetComponentsInChildren<MeshRenderer>(true))
                if(!r.forceRenderingOff && r.enabled && r.gameObject.activeInHierarchy)rest[r.transform]=Metric(r.transform);
            Note("six installed; mesh count="+rest.Count);
            Assert.IsTrue(patient.Begin());yield return Wait(()=>patient.PhaseNow==SurgeryPatientRuntime.Phase.AwaitStraps,"patient on chair");
            foreach(var s in table.Controls.Where(s=>s.Kind==SurgeryControlKind.Strap))table.Activate(s);
            yield return Wait(()=>patient.PhaseNow==SurgeryPatientRuntime.Phase.Secured,"secured");
            var centre=links.Select(r=>r.bounds.center).Aggregate(Vector3.zero,(v,p)=>v+p)/6;
            var wristRoot=op.transform.Find("Morita service wrist");
            foreach(var r in wristRoot.GetComponentsInChildren<MeshRenderer>(true))rest[r.transform]=Metric(r.transform);
            Note("gantry and wrist tracked="+rest.Count);
            bool all=false;int[] visible=null;
            foreach(float radius in new[]{2.0f,2.6f,1.7f,3.0f})
            {
                foreach(float az in new[]{0f,28f,-28f,65f,-65f,140f,180f}){
                    var feet=table.Floor+Quaternion.AngleAxis(az,Vector3.up)*(-table.Right)*radius;
                    walker.PlaceAt(feet+Vector3.up*.05f,0);walker.LookAt(centre);yield return null;yield return null;
                    if(!links.All(r=>{var v=eye.WorldToViewportPoint(r.bounds.center);return v.z>0&&v.x>.025&&v.x<.975&&v.y>.025&&v.y<.975;}))continue;
                    visible=Visibility(eye);if(visible.All(v=>v>20)){all=true;break;}
                }if(all)break;
            }
            Note("sixMasks="+(visible==null?"none":string.Join(",",visible))+" all="+all+" eye="+eye.transform.position);
            if(all){Dump("six");yield return Timing();Time.captureFramerate=15;yield return Clip(15,"six");}
            var dock=table.GetComponentsInChildren<SurgeryTableControl>(true).Single(x=>x.Kind==SurgeryControlKind.NeuralDock);
            var at=dock.GetComponent<BoxCollider>().bounds.center;
            foreach(float az in new[]{0f,30f,-30f,65f,-65f,110f,180f}){
                foreach(float radius in new[]{.75f,.58f,.93f}){
                    var feet=at+Quaternion.AngleAxis(az,Vector3.up)*(-table.Right)*radius;
                    walker.PlaceAt(new Vector3(feet.x,table.Floor.y+.05f,feet.z),0);walker.LookAt(at);
                    yield return null;yield return null;if(table.Aimed==dock)break;
                }if(table.Aimed==dock)break;
            }
            Assert.AreSame(dock,table.Aimed,"dock ray");Time.captureFramerate=15;
            pointer=new Vector2(Screen.width*.5f,Screen.height*.5f);captured=true;held=false;
            yield return Clip(12,"dock",()=>walker.LookAt(at));
            Note("before click aim="+table.Aimed?.Kind+" phase="+patient.PhaseNow+" mouse="+mouse.deviceId);
            var errors=new List<string>();
            void Collect(string msg,string trace,LogType kind){if(kind==LogType.Error || kind==LogType.Exception || kind==LogType.Assert)errors.Add(msg);}
            LogAssert.ignoreFailingMessages=true;Application.logMessageReceived+=Collect;
            try {
            held=true;
            for(int i=0;i<3;i++){if(!view.Active)walker.LookAt(at);yield return null;Snap("link");Note("click "+i+" active="+view.Active+" holds="+SurgeryLinkRuntime.Holds+" aim="+table.Aimed?.Kind+" pressed="+mouse.leftButton.wasPressedThisFrame+" down="+mouse.leftButton.isPressed+" consumed="+walker.ClickConsumedThisFrame+" current="+Mouse.current.deviceId);}
            held=false;yield return null;captured=false;
            if(!view.Active){Note("diagnostic fallback after click");table.Activate(dock);}
            for(int i=0;i<400 && (i<7 || SurgeryLinkRuntime.Holds);i++){window.Repaint();yield return null;Snap("link");CheckRig();}
            yield return Clip(6,"linked");
            } finally { LogAssert.ignoreFailingMessages=false; Application.logMessageReceived-=Collect; }
            foreach(var message in errors.Distinct())Note("linkEngineError="+message);
            Assert.IsTrue(errors.All(msg=>msg=="Can't remove AudioListener because AudioLowPassFilter depends on it"),"unclassified engine error");
            Note("dockClick active="+view.Active+" holds="+SurgeryLinkRuntime.Holds);
            Assert.IsTrue(view.Active);yield return Wait(()=>!SurgeryLinkRuntime.Holds,"link hands off");
            if(op.Get("lamp")==0)view.ToggleLamp();
            view.SelectTool("Scanner");var middle=op.TargetPoint(SurgeryProcedureRuntime.Whole);
            Action<bool> scan=down=>view.Script(view.View.WorldToScreenPoint(middle),down);
            for(int i=0;i<110 && (!view.ArmReady || !view.Aligned);i++){scan(false);yield return null;Snap("scanApproach");CheckRig();} Assert.IsTrue(view.ArmReady && view.Aligned,"scanner arrives");
            scan(true);yield return Wait(()=>view.Working,"scanner starts");
            yield return Clip(6,"scan");Dump("scan");
            var beam=op.GetComponentInChildren<LineRenderer>();
            var head=gantry.ToolTip("Scanner").Find("ScannerHead");
            var mf=head.GetComponent<MeshFilter>();var mesh=mf.sharedMesh;
            using(var md=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh)){
                using(var verts=new Unity.Collections.NativeArray<Vector3>(mesh.vertexCount,Unity.Collections.Allocator.Temp)){
                    md[0].GetVertices(verts);
                    var savedTip=gantry.TipPoint("Scanner");var outDir=(savedTip-gantry.ToolTip("Scanner").position).normalized;
                    var world=verts.ToArray().Select(v=>head.TransformPoint(v)).ToArray();
                    float far=world.Max(v=>Vector3.Dot(v-savedTip,outDir));
                    var rim=world.Where(v=>far-Vector3.Dot(v-savedTip,outDir)<.00014f).ToArray();var lens=rim.Aggregate(Vector3.zero,(a,b)=>a+b)/rim.Length;
                    Note("scanner aperture_to_beam_mm="+(1000*Vector3.Distance(lens,beam.GetPosition(0))).ToString("F3")+" beam_to_landing_mm="+(1000*Vector3.Distance(beam.GetPosition(1),view.Tip)).ToString("F3")+" lit="+beam.enabled);
                }
            }
            Assert.IsTrue(view.ScanSpan(out var from,out var to));
            for(int pass=0;pass<6&&!op.Did("scan");pass++) for(int i=0;i<=40&&!op.Did("scan");i++){
                middle=Vector3.LerpUnclamped(from,to,-.12f+1.24f*(pass%2==0?i/40f:1-i/40f));scan(true);
                window.Repaint();yield return null;yield return null;if(pass==0 && i%2==0)Snap("scanSweep");CheckRig();
            }
            view.Unscript();Note("scanComplete="+op.Did("scan"));Assert.IsTrue(op.Did("scan"));
            if(!table.TrayOut)view.ToggleTray();view.SelectTool("Drill");yield return Wait(()=>view.ArmReady,"drill ready");
            var next=op.Next();Assert.AreEqual("swap.screw1",next.id);
            pointer=view.View.WorldToScreenPoint(op.TargetPoint(next.target));captured=true;held=false;
            yield return Clip(9,"drillReady");Dump("approach");held=true;
            var gap=new List<float>();
            for(int i=0;i<150&&!op.Did(next.id);i++){
                if(i>3 && !op.Manual && i%8==0){held=false;yield return null;held=true;}
                pointer=view.View.WorldToScreenPoint(op.TargetPoint(next.target));window.Repaint();yield return null;Snap("drill");CheckRig();
                var bit=Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t=>t.name=="Service tip");
                if(bit!=null && op.Manual && op.Progress>.03f)
                    {gap.Add(1000*Vector3.Distance(bit.TransformPoint(Vector3.up),op.TargetPoint(next.target)));if(gap.Count==2)Dump("contact");}
            }
            held=false;yield return Clip(10,"release");Dump("release");Note("drillDone="+op.Did(next.id));
            Note("drillSamples="+gap.Count+" toolTipToAim_mm="+string.Join(",",gap.Select(x=>x.ToString("F2",CultureInfo.InvariantCulture))));
            Assert.IsTrue(op.Did(next.id),"drill did not finish "+op.LastMessage+" "+view.DebugState);
            foreach(var id in new[]{"swap.screw2","swap.cover","swap.isolate","swap.disconnect","swap.unlock","swap.withdraw","swap.remove","swap.fit"}){
                var cmd=op.Next(); Assert.AreEqual(id,cmd.id); view.SelectTool(cmd.tool);
                held=false;
                for(int i=0;i<100 && (i<10 || !view.ArmReady);i++){pointer=view.View.WorldToScreenPoint(op.TargetPoint(cmd.target));yield return null;Snap(id+".approach");CheckRig();}
                var aim=(Vector2)view.View.WorldToScreenPoint(op.TargetPoint(cmd.target));var drag=id=="swap.withdraw" || id=="swap.fit";
                var dx=(id=="swap.withdraw"?Vector2.up:Vector2.right)*Mathf.Clamp(view.View.pixelHeight*.035f,12f,42f);
                int workingFrames=0, stage=0;
                for(int i=0;i<160 && !op.Did(id);i++){
                    if(i>3 && !op.Manual && i%8==0){held=false;yield return null;}
                    held=true;pointer=drag?aim+dx*(workingFrames<18?0:workingFrames<25?.5f:1.08f):(Vector2)view.View.WorldToScreenPoint(op.TargetPoint(cmd.target));
                    yield return null;Snap(id);CheckRig();
                    if(op.Manual){workingFrames++;
                        if(stage==0 && op.Progress>.06f){if(id=="swap.cover" || id=="swap.isolate" || id=="swap.withdraw" || id=="swap.fit")Dump(id+".start");stage++;}
                        if(stage==1 && op.Progress>.48f){if(id=="swap.withdraw" || id=="swap.fit")Dump(id+".late");stage++;}
                    }
                }
                held=false;yield return Clip(4,id+".release");Note(id+"="+op.Did(id)+" workingFrames="+workingFrames);
                if(!op.Did(id)){Note("incomplete="+op.LastMessage+" / "+view.DebugState);break;}
            }
            File.WriteAllText(Path.Combine(dir,"completed.txt"),"Japanese dock and tool sequence executed.");
        }
    }
}
#endif
