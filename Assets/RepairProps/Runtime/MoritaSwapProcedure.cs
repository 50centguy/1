using System;
using UnityEngine;
using UnityEngine.UI;
using BorderRepair.UI;
using BorderRepair.Controls;

namespace BorderRepair.RepairProps
{
    // B1 reuses the table's patient, close-up camera and procedure state. The actuator
    // accepts work only while the player holds its service point, one operation per press.
    internal sealed class MoritaSwapProcedure : MonoBehaviour
    {
        internal const string Old="Forearm_Old", New="Used / Forearm_New", Tool="Used / Grip test | tool handle";
        const string Pin="Elbow drive spindle - withdraw outboard", Keeper="Inner spindle locking screw", Palm="Used / Palm rotary seat";
        internal sealed class Step
        {
            public readonly string id, label, tool, part;
            public readonly Vector3 surface;
            public readonly int start,end;
            public Step(string id,string label,string tool,string part,int start,int end,float x=0,float y=0,float z=0)
            { this.id="swap."+id;this.label=label;this.tool=tool;this.part=part;this.start=start;this.end=end;surface=new Vector3(x,y,z); }
        }
        internal static readonly Step[] Steps={
            new Step("screw1","卸下检修盖第一颗螺钉","Drill","CoverScrew_01",1,23),
            new Step("screw2","卸下检修盖第二颗螺钉","Drill","CoverScrew_02",1,23),
            new Step("cover","夹起并移开检修盖","Gripper","ServiceCover",20,36),
            new Step("isolate","拔出电池服务插头 · 确认红灯熄灭","Probe","BatteryPlug",36,49),
            new Step("disconnect","拔出信号接头，留在肘侧","Probe","NeuralPlug",49,67),
            new Step("unlock","松开肘轴内侧止退螺钉","Drill",Keeper,67,77),
            new Step("withdraw","向外抽出横向肘轴","Gripper",Pin,77,87,.018f),
            new Step("remove","托住叉耳，取下旧前臂","Gripper",Old,87,110,0,-.045f,.018f),
            new Step("fit","取黑色二手臂，对齐叉耳轴孔","Gripper",New,110,133,0,-.05f,.018f),
            new Step("insert","从外侧穿入肘轴","Gripper",Pin,133,144,.018f),
            new Step("lock","拧紧止退螺钉","Drill",Keeper,144,153),
            new Step("connect","接回信号线 · 检查绿灯","Probe","NeuralPlug",153,175),
            new Step("offer","将套筒工具送入张开的右手","Gripper",Tool,175,191,0,-.018f),
            new Step("grip","发出握持指令，观察五指闭合","Probe","NeuralPlug",191,211,0,-.026f)
        };
        SurgeryProcedureRuntime op;
        MoritaSwapModel model;
        Canvas hud;
        Light inspectionLamp;
        Text title, guide, hint, marker;
        Image fill;
        Matrix4x4 previousRoot,previousTray;
        bool latch, hasFocus, activeLast;
        // Normalized positions on the existing spindle and replacement-arm tracks.
        internal const float PinBinds = .18f, PinFree = .42f, EarHangs = .84f, HolesAligned = .98f;
        Vector2 dragOrigin;
        int visualStage=-1;
        float sampled=-1;
        float toolReturn;
        Transform hiddenSpare;
        public int Stage { get { for(int i=0;i<Steps.Length;i++) if(!op.Did(Steps[i].id))return i;return Steps.Length; } }
        Step Current => Steps[Mathf.Min(Stage,Steps.Length-1)];
        internal string CurrentPart => Current.part;
        public bool Mounted => model!=null;
        MoritaPrecisionWrist wrist;
        public Vector3 Outward => Current.part==Pin?model.Part(Pin).right:Current.part==Keeper?-model.Part(Keeper).right:model.transform.forward;
        int contactStage=-1;
        Vector3 contactLocal, contactNormalLocal, supportLocal;
        bool supportCached;
        public Vector3 Aim
        {
            get
            {
                var part=model.Part(Current.part);
                if(contactStage!=Stage)
                {
                    bool axial = Current.part == Pin || Current.part == Keeper;
                    var line = axial ? part.position : Current.part == "ServiceCover" ? model.Center(Current.part) : model.Point(Current.part, Current.surface);
                    var anchor = Current.part == Tool ? model.Center(Tool) : model.Outside(Current.part, line, Outward);
                    contactLocal = part.InverseTransformPoint(anchor);
                    contactNormalLocal = part.InverseTransformDirection(Outward);
                    contactStage = Stage;
                }
                return part.TransformPoint(contactLocal);
            }
        }
        internal bool RayHit(Ray ray,out Vector3 at,out string part) => model.Intersect(ray,null,out at,out part);
        internal Transform VisiblePart(string id)=>model.Part(id==SurgeryProcedureRuntime.Whole?Old:id);
        internal Bounds ScanBounds => model.OldBounds;
        internal Vector3 ScanTarget(string part) => part==SurgeryProcedureRuntime.Whole?model.Point(Old,new Vector3(0,-.065f,.012f)):model.Outside(part,model.Center(part),model.transform.forward);
        string selectedServiceTool;
        bool serviceReady;
        internal bool PlaceTip(string tool, bool ready)
        {
            selectedServiceTool = tool == "Drill" || tool == "Gripper" || tool == "Probe" ? tool : null;
            serviceReady = ready;
            if (selectedServiceTool == null || op.Complete) return ready;
            var gantry = SurgeryGantryV2Runtime.Current;
            if (gantry == null) return false;
            gantry.AimAt(Aim + (Current.part == Keeper ? model.transform.right * .045f : Outward * .09f) + Vector3.up * .17f);
            return ready && (wrist == null || wrist.ReadyFor(selectedServiceTool, Stage));
        }

        void PoseWrist(bool active)
        {
            var gantry = SurgeryGantryV2Runtime.Current;
            if (wrist == null || gantry == null) return;
            var s = Current;
            string tool = active && !op.Complete ? selectedServiceTool : null;
            if (tool == null && !wrist.NeedsPose) return;
            var contact = Aim;
            var part = model.Part(s.part);
            var side = part.right;
            var axis = s.part == New || s.part == Old ? part.TransformDirection(contactNormalLocal) : Outward;
            bool work = op.Manual && op.RunningCommand?.id == s.id && s.tool == tool;
            bool unload = work && s.part == Pin && s.id == "swap.withdraw" && op.Progress <= PinFree;
            Vector3 heel = Vector3.zero;
            if (unload)
            {
                var old = model.Part(Old);
                if (!supportCached)
                {
                    var surface = model.Outside(Old, model.Point(Old, new Vector3(0, -.035f, .008f)), -old.up);
                    supportLocal = old.InverseTransformPoint(surface);
                }
                heel = old.TransformPoint(supportLocal);
            }
            supportCached = unload;
            wrist.Pose(gantry, tool, Stage, serviceReady, contact, axis, side, s.part == Keeper, work, unload, heel);
        }
        public void Mount(SurgeryProcedureRuntime procedure)
        {
            op=procedure;
            var bone=SurgeryPatientRuntime.Current.BoneTransform(SurgeryPatientRuntime.Bone.RightLowerArm);
            var root=new GameObject("Morita v15 • service mechanism");root.transform.SetParent(bone,false);
            var upper=SurgeryPatientRuntime.Current.BoneTransform(SurgeryPatientRuntime.Bone.RightUpperArm);
            var placeholder=upper.Find("RightUpperArm_Mesh");
            if(placeholder!=null)placeholder.gameObject.SetActive(false);
            const float artScale=1.77f;
            bone.localPosition = Vector3.down*(.143914f*artScale);
            root.transform.localScale=Vector3.one*artScale;
            foreach(var renderer in bone.GetComponentsInChildren<Renderer>(true))renderer.forceRenderingOff=true;
            var chair = SurgeryTableV2Runtime.Current?.FittedChair;
            var fittedElbow = chair != null ? chair.JointRotation(SurgeryPatientRuntime.Bone.RightLowerArm, 0f) : Quaternion.identity;
            model=root.AddComponent<MoritaSwapModel>();model.Load(fittedElbow);model.BindUpper(upper,bone);
            var body=Array.Find(SurgeryPatientRuntime.Current.Patient.GetComponentsInChildren<SkinnedMeshRenderer>(true),r=>r.name=="Morita_Body");
            var fitted=Resources.Load<Mesh>("MoritaSwap/MoritaBodySocket");
            if(body!=null && fitted!=null)body.sharedMesh=fitted;
            wrist=new GameObject("Morita service wrist").AddComponent<MoritaPrecisionWrist>();wrist.transform.SetParent(transform,false);wrist.Build();wrist.gameObject.SetActive(false);
            HideSpare();UpdateParts(true);BuildHud();
            var illuminator=new GameObject("Bedside inspection fill");illuminator.transform.SetParent(transform,false);
            inspectionLamp=illuminator.AddComponent<Light>();inspectionLamp.type=LightType.Point;inspectionLamp.range=.82f;
            inspectionLamp.color=new Color(.90f,.94f,1);inspectionLamp.intensity=.035f;inspectionLamp.shadows=LightShadows.None;
        }
        void HideSpare()
        {
            if(op.NewArm==null || hiddenSpare==op.NewArm)return;
            hiddenSpare=op.NewArm;
            foreach(var renderer in hiddenSpare.GetComponentsInChildren<Renderer>(true))renderer.forceRenderingOff=true;
        }
        public void UpdateParts(bool force=false)
        {
            if(model==null)return;
            model.AlignHinge();
            HideSpare();int stage=Stage;
            var s=Current;float t=stage==Steps.Length?1:op.RunningCommand?.id==s.id?op.Progress:0;
            float frame=Mathf.Lerp(s.start,s.end,t);
            // Once the final belt opens, let go of the calibration handle and put it
            // back in its tray pocket before Morita tries the unladen arm.
            if (op.Complete && SurgeryPatientRuntime.Current?.PhaseNow == SurgeryPatientRuntime.Phase.SitUp)
                toolReturn = Mathf.MoveTowards(toolReturn, 1, Time.deltaTime / 1.05f);
            if (op.Complete)
                frame = Mathf.Lerp(frame, Steps[Steps.Length - 2].start, Mathf.SmoothStep(0, 1, toolReturn));
            var tray=SurgeryTableV2Runtime.Current?.Tray;
            var rootMatrix=model.transform.localToWorldMatrix;
            var trayMatrix=tray!=null?tray.localToWorldMatrix:Matrix4x4.identity;
            bool trayMoving=rootMatrix!=previousRoot || trayMatrix!=previousTray;
            previousRoot=rootMatrix;previousTray=trayMatrix;
            if(force || visualStage!=stage || !Mathf.Approximately(frame,sampled) || trayMoving)
                model.Sample(frame,stage,t,op);
            visualStage=stage;sampled=frame;
        }
        MoritaBedsideView patientView;
        internal bool PatientViewContains(Vector2 point) => patientView != null && patientView.Contains(point);

        void LateUpdate()
        {
            UpdateParts();
            if(hud==null)return;
            bool active=op.Get("scanned")==1 && SurgeryCloseupRuntime.Current?.ShowsInterface==true;
            PoseWrist(active);
            hud.enabled=active;
            bool showPatient = active && Stage < 2;
            if (showPatient && patientView == null) patientView = new MoritaBedsideView(hud);
            patientView?.Show(showPatient, SurgeryPatientRuntime.Current);
            inspectionLamp.enabled=active && SurgeryGantryV2Runtime.Current.LampOn;
            if(active)inspectionLamp.transform.position=Vector3.Lerp(SurgeryCloseupRuntime.Current.View.transform.position,Aim,.33f)+model.transform.right*.045f;
            if(!active) { selectedServiceTool=null; serviceReady=false; activeLast=false;hasFocus=false;latch=false;return; }
            activeLast=true;
            int i=Stage;bool done=i==Steps.Length;
            var next=op.Next();var s=Current;
            title.text="B1  /  义体检修     森田  03";
            guide.text=done?"联调通过　黑色二手臂握持稳定":(i+1).ToString("D2")+" / "+Steps.Length+"    "+s.label;
            hint.text=done?op.FinishHint:next!=null && next.table?
                (next.id=="lamp.on"?"L  打开手术灯":next.id=="tray.out"?"T  展开器械托盘":next.label):
                (SurgeryCloseupRuntime.Current.Tool!=s.tool?"按 "+(Array.IndexOf(SurgeryProcedureRuntime.ToolOrder,s.tool)+1)+" 选择"+SurgeryProcedureRuntime.ToolName(s.tool):GripHint())+(op.Manual?"　"+Mathf.RoundToInt(100*op.Progress)+"%":"")+"　　 Esc  返回";
            FitPrompt();
            fill.fillAmount=done?1:(i+(op.Manual?op.Progress:0))/Steps.Length;
            var view=SurgeryCloseupRuntime.Current.View;
            Vector3 v=view.WorldToViewportPoint(Aim);
            marker.gameObject.SetActive(!done && v.z>0 && v.x>.01f && v.x<.99f && v.y>.02f && v.y<.98f);
            marker.rectTransform.anchorMin=marker.rectTransform.anchorMax=new Vector2(v.x,v.y);
            marker.color=op.Manual?new Color(.99f,.75f,.34f):new Color(.64f,1,.88f);
        }
        string GripHint()
        {
            if (op.Manual && Current.id == "swap.withdraw" && op.Progress >= PinBinds && op.Progress < PinFree)
                return "按住左键，向上轻抬";
            if (op.Manual && Current.id == "swap.fit" && op.Progress >= EarHangs && op.Progress < HolesAligned)
                return "按住左键，向右轻摆";
            if (op.Manual && (Current.id == "swap.withdraw" || Current.id == "swap.fit"))
                return "按住左键";
            return "对准方框，按住左键";
        }

        // Capture the pointer when the joint first takes the load. A small drag
        // drives the joint directly; holding still at contact keeps the pose.
        internal static float GripProgress(float current, float advance, float contact, float seated,
            float displacement, float travel)
        {
            if (current < contact) return Mathf.Min(contact, current + advance);
            if (current >= seated) return Mathf.Min(1f, current + advance);
            return Mathf.Max(current, Mathf.Lerp(contact, seated, Mathf.Clamp01(displacement / travel)));
        }

        Vector2 screwPressPoint;

        internal bool OnPoint(Camera cam,Vector2 pointer)
        {
            var screen=cam.WorldToScreenPoint(Aim);
            return screen.z>0 && Vector2.Distance(pointer,screen)<=Mathf.Max(16,Screen.height*.035f);
        }
        public void Drive(Camera cam,Vector2 pointer,bool down,bool pressed)
        {
            if(!activeLast || op.Complete)return;
            if(!down) { latch=false;if(op.Manual && op.Progress<1)op.Abort();return; }
            if(latch)return;
            if(!op.Manual)
            {
                if(!pressed || !SurgeryCloseupRuntime.Current.ArmReady || SurgeryCloseupRuntime.Current.Tool!=Current.tool)return;
                var s=Current;var screen=cam.WorldToScreenPoint(Aim);
                if(screen.z<=0 || Vector2.Distance(pointer,screen)>Mathf.Max(16,Screen.height*.035f))return;
                if(!op.BeginManual(s.id))return;
                screwPressPoint = pointer;
            }
            // Once captured, a screw, plug or forearm travels with the end effector.
            // Releasing the mouse still cancels. The drill on a fixed keeper and the
            // electrical grip command need a steady pointer throughout.
            bool stationary=Current.part==Keeper || Current.id=="swap.grip";
            if (!SurgeryCloseupRuntime.Current.ArmReady || wrist?.HasContact == false ||
                stationary && !OnPoint(cam, pointer)) return;
            // The bit follows a screw as it backs out. Keep a steady press or track its live point.
            if (Stage < 2 && Vector2.Distance(pointer,screwPressPoint) > Mathf.Max(16, cam.pixelHeight*.035f) &&
                !OnPoint(cam,pointer)) return;
            float advance = Time.deltaTime / Mathf.Max(.1f, op.RunningCommand.seconds);
            bool unload = Current.id == "swap.withdraw";
            if (unload || Current.id == "swap.fit")
            {
                float contact = unload ? PinBinds : EarHangs;
                if (op.Progress < contact) dragOrigin = pointer;
                Vector2 drag = pointer - dragOrigin;
                float travel = Mathf.Clamp(cam.pixelHeight * .035f, 12f, 42f);
                op.SetProgress(GripProgress(op.Progress, advance, contact, unload ? PinFree : HolesAligned,
                    unload ? drag.y : drag.x, travel));
            }
            else
            {
                if (Stage < 2 && advance > 0 && op.Progress < 1)
                    SurgeryPatientRuntime.Current?.FeelToolContact();
                op.Advance(advance);
            }
            if(op.Progress>=1)latch=true;
        }
        Renderer[] gantryMeshes;
        int viewSide,viewStage=-1;
        static readonly float[] CameraAzimuth={0,-40,40,-72,72,-115,115,165};
        Vector3 ClearView(Vector3 point,Vector3 preferred,float distance)
        {
            if(viewStage==Stage)return Quaternion.AngleAxis(CameraAzimuth[viewSide],Vector3.up)*preferred;
            viewStage=Stage;
            if(gantryMeshes==null)gantryMeshes=SurgeryGantryV2Runtime.Current.Gantry.GetComponentsInChildren<MeshRenderer>(true);
            var axis=Vector3.up;
            float best=float.PositiveInfinity;
            int choice=0;
            for(int i=0;i<CameraAzimuth.Length;i++)
            {
                var dir=Quaternion.AngleAxis(CameraAzimuth[i],axis)*preferred;
                var ray=new Ray(point+dir*distance,-dir);
                float score=Mathf.Abs(CameraAzimuth[i])*.0004f+(i==viewSide?0:.12f);
                foreach(var renderer in gantryMeshes)
                {
                    if(!renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy)continue;
                    var matrix=renderer.worldToLocalMatrix;
                    var local=new Ray(matrix.MultiplyPoint3x4(ray.origin),matrix.MultiplyVector(ray.direction));
                    if(!renderer.localBounds.IntersectRay(local,out float at))continue;
                    var h=renderer.localToWorldMatrix.MultiplyPoint3x4(local.GetPoint(at));
                    float t=Vector3.Dot(h-ray.origin,ray.direction);
                    if(t<distance-.028f)score+=1+(distance-t);
                }
                if(score<best){choice=i;best=score;}
            }
            viewSide=choice;return Quaternion.AngleAxis(CameraAzimuth[choice],axis)*preferred;
        }
        public void Frame(Camera cam)
        {
            int i=Stage;var s=Current;
            Vector3 point=Aim;
            if(i>=13)point=op.Complete?model.Center(Palm):Vector3.Lerp(Aim,model.Center(Palm),.45f);
            Vector3 dir=model.transform.TransformDirection(new Vector3(i==5||i==10?-.52f:.92f,.18f,1).normalized);
            bool carrying=i==7||i==8||i==12 || op.Manual && (i<=2 || i==6 || i==9);
            float distance=carrying?.92f:i>=12?.77f:.45f;
            // A high approach keeps the adjacent tray and table visible during transport.
            if(carrying)
            {
                dir=Vector3.Slerp(dir,Vector3.up,.63f).normalized;
                // Keep the actual work point in the free area between the HUD and the controls.
            }
            dir=ClearView(point,dir,distance);
            var rotation=Quaternion.LookRotation(-dir,Vector3.ProjectOnPlane(model.transform.up,dir).normalized);
            float k=hasFocus?1-Mathf.Exp(-13*Time.unscaledDeltaTime):1;hasFocus=true;
            cam.fieldOfView=40;
            rotation=Quaternion.Slerp(cam.transform.rotation,rotation,k);
            cam.transform.SetPositionAndRotation(point+rotation*(Vector3.back*distance+Vector3.right*(distance*.18f)),rotation);
        }
        // The prompt is as wide as its longest line, in whichever language.
        void FitPrompt()
        {
            float width=Mathf.Ceil(Mathf.Clamp(Mathf.Max(title.preferredWidth,Mathf.Max(guide.preferredWidth,hint.preferredWidth))+28,485,840));
            var box=(RectTransform)guide.transform.parent;
            if(Mathf.Abs(box.sizeDelta.x-width)<.5f) return;
            box.sizeDelta=new Vector2(width,box.sizeDelta.y);
            foreach(var line in new[]{title,guide,hint}) line.rectTransform.sizeDelta=new Vector2(width-25,line.rectTransform.sizeDelta.y);
        }
        void BuildHud()
        {
            var go=new GameObject("Morita service HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));go.transform.SetParent(transform,false);
            hud=go.GetComponent<Canvas>();hud.renderMode=RenderMode.ScreenSpaceOverlay;hud.sortingOrder=65;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=.5f;
            var panel=new GameObject("Service prompt",typeof(RectTransform),typeof(Image));panel.transform.SetParent(go.transform,false);
            var box=(RectTransform)panel.transform;box.anchorMin=box.anchorMax=box.pivot=new Vector2(0,1);box.anchoredPosition=new Vector2(18,-62);box.sizeDelta=new Vector2(485,101);
            panel.GetComponent<Image>().raycastTarget=false;panel.GetComponent<Image>().color=new Color(.035f,.067f,.075f,.94f);
            var font=UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            Text Label(string n,int size,Vector2 pos,Color color)
            {
                var obj=new GameObject(n,typeof(RectTransform),typeof(global::BorderRepair.LocalizedText));var rt=(RectTransform)obj.transform;rt.SetParent(box,false);rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,0);rt.anchoredPosition=pos;rt.sizeDelta=new Vector2(460,32);
                var t=obj.GetComponent<Text>();t.font=font;t.fontSize=size;t.color=color;t.raycastTarget=false;t.alignment=TextAnchor.MiddleLeft;return t;
            }
            title=Label("Patient",14,new Vector2(14,65),new Color(.60f,.83f,.79f));guide=Label("Step",21,new Vector2(14,34),Color.white);hint=Label("Control",15,new Vector2(14,5),new Color(.85f,.88f,.88f));
            var bar=new GameObject("Progress",typeof(RectTransform),typeof(Image));var br=(RectTransform)bar.transform;br.SetParent(box,false);br.anchorMin=new Vector2(0,0);br.anchorMax=new Vector2(1,0);br.pivot=Vector2.zero;br.sizeDelta=new Vector2(0,3);fill=bar.GetComponent<Image>();fill.raycastTarget=false;fill.type=Image.Type.Filled;fill.fillMethod=Image.FillMethod.Horizontal;fill.color=new Color(.49f,.83f,.71f);
            marker=Label("Contact",26,Vector2.zero,Color.white);marker.rectTransform.SetParent(go.transform,false);marker.rectTransform.pivot=new Vector2(.5f,.5f);marker.rectTransform.sizeDelta=new Vector2(46,40);marker.alignment=TextAnchor.MiddleCenter;marker.text="□";hud.enabled=false;
        }
        void OnDestroy() {if(wrist!=null)Destroy(wrist.gameObject);patientView?.Dispose();if(model!=null)Destroy(model.gameObject);if(hud!=null)Destroy(hud.gameObject);}
    }
}
