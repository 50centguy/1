using System;
using BorderRepair.Controls;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class NightFerryHandheld : MonoBehaviour
    {
        [SerializeField] MeshRenderer screen;
        [SerializeField] Transform upper;
        [SerializeField] Transform dock;
        Vector3 restPosition;
        Quaternion restRotation;
        Camera eyeCamera;
        Transform hand;
        public Transform Upper => upper;
        public Transform Dock => dock;
        public NightFerryVoyage Voyage => voyage;
        public void Bind(Transform unit, Transform baseUnit, MeshRenderer display)
        { upper = unit; dock = baseUnit; screen = display; }

        const int Width = 96, Height = 72, ShipY = 15;
        static readonly Color32 Glass = new Color32(42, 25, 12, 255);
        static readonly Color32 Dim = new Color32(135, 83, 33, 255);
        static readonly Color32 Amber = new Color32(255, 191, 91, 255);
        readonly NightFerryVoyage voyage = new NightFerryVoyage();
        readonly Color32[] pixels = new Color32[Width * Height];
        Texture2D lcd;
        B1HandTarget target;
        BoxCollider pickup;
        FirstPersonWalker walker;
        UnifiedClinicDirector clinic;
        Func<bool> cursorRequest;
        GameObject overlay;
        Text help, status;
        int drawnTick = -1;
        bool playing;
        public bool Playing => playing;

        static string L(string zh, string ja, string en)
        {
            switch (GameLocalization.Language)
            {
                case GameLanguage.Japanese: return ja;
                case GameLanguage.English: return en;
                default: return zh;
            }
        }

        void Start()
        {
            if (!screen || !upper || !dock) { enabled = false; return; }
            restPosition = upper.localPosition;
            restRotation = upper.localRotation;
            target = gameObject.AddComponent<B1HandTarget>();
            target.kind = B1TargetKind.Handheld;
            pickup = GetComponent<BoxCollider>();
            target.Hint = held => isActiveAndEnabled && held == null
                ? L("左键：夜航掌机", "左クリック：夜航ゲーム", "Click: Night Ferry") : null;
            target.Use = Use;
            cursorRequest = () => playing;
            EscapeRouter.Register(EscapeRouter.Layer.Panel, this, () => playing);
            lcd = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                { name = "Night Ferry LCD", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var block = new MaterialPropertyBlock();
            screen.GetPropertyBlock(block);
            block.SetTexture("_BaseMap", lcd);
            block.SetTexture("_MainTex", lcd);
            screen.SetPropertyBlock(block);
            Draw();
        }

        bool Interrupted() => ClinicStartScreenRuntime.Blocking || FirstOrderInput.TextInputFocused || !clinic || !clinic.RoomWalking || clinic.HandlingWorkItem ||
            RepairPropLauncher.Current?.MenuOpen == true || ClinicCallRuntime.Current?.Active == true;

        string Use(B1Holdable held)
        {
            if (!isActiveAndEnabled || playing || held || B1Hand.Instance == null || B1Hand.Instance.Held) return null;
            walker = Berth04Playable.Current?.Join?.Walker;
            if (!clinic) clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            if (!walker || Interrupted() || !clinic.CanAimAtWorkSurface ||
                Vector3.Distance(walker.Eye.position, transform.position) > B1Hand.Instance.Reach + .08f) return null;
            eyeCamera = Berth04Playable.Current.Join.Eye;
            if (!eyeCamera) return null;
            if (!overlay) BuildOverlay();
            if (!hand) MakeHand();
            hand.gameObject.SetActive(true);
            pickup.enabled = false;
            voyage.Launch();
            playing = true;
            walker.CursorRequests.Add(cursorRequest);
            PoseInHand();
            overlay.SetActive(true);
            drawnTick = -1;
            Draw();
            return null;
        }

        void Update()
        {
            if (!playing) return;
            if (!walker || Interrupted() || OtherCursorOwnerActive() || EscapeRouter.Pressed(EscapeRouter.Layer.Panel))
            {
                Leave();
                return;
            }
            var keys = Keyboard.current;
            if (keys == null) { Leave(); return; }
            if (voyage.State == NightFerryVoyage.Phase.Sailing)
            {
                float steer = (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1 : 0) -
                              (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1 : 0);
                voyage.Sail(Time.unscaledDeltaTime, steer, keys.spaceKey.isPressed);
            }
            else if (keys.enterKey.wasPressedThisFrame) voyage.Launch();
            int tick = (int)(Time.unscaledTime * 24);
            if (tick != drawnTick) { drawnTick = tick; Draw(); }
        }

        bool OtherCursorOwnerActive()
        {
            foreach (var request in walker.CursorRequests)
                if (request != null && request != cursorRequest && request()) return true;
            return false;
        }

        void Leave()
        {
            if (!playing) return;
            playing = false;
            if (walker) walker.CursorRequests.Remove(cursorRequest);
            if (upper) { upper.localPosition = restPosition; upper.localRotation = restRotation; }
            if (hand) hand.gameObject.SetActive(false);
            if (pickup) pickup.enabled = true;
            if (overlay) overlay.SetActive(false);
            if (lcd) Draw();
        }

        void LateUpdate()
        {
            if (playing && eyeCamera) PoseInHand();
        }

        void PoseInHand()
        {
            // Keep the unit in its owning additive scene even while it follows the player's eye.
            float distance = Mathf.Max(.18f, eyeCamera.nearClipPlane + .05f);
            var eye = eyeCamera.transform;
            upper.SetPositionAndRotation(eye.TransformPoint(new Vector3(.012f, -.056f, distance)),
                eye.rotation * Quaternion.Euler(-3, -4, 1.5f));
        }

        void MakeHand()
        {
            hand = B1HandProps.Child(upper, "Right glove");
            var owned = B1HandProps.Owner(hand.gameObject);
            var leather = B1HandProps.Finish(owned, "Glove leather", 0x403831, .02f, .29f);
            var cuff = B1HandProps.Finish(owned, "Glove knitted cuff", 0x414B48, 0, .18f);
            var mesh = new NightShiftProps.Geometry();
            for (int i=0; i<4; i++)
            {
                float y=46-i*11;
                mesh.Sweep(leather,Vector3.up,.95f,new Vector4(47,y,11,7),new Vector4(40,y,17,6),
                    new Vector4(25,y+1,17,5),new Vector4(15,y+2,15,3));
            }
            mesh.Sweep(leather,Vector3.forward,1.4f,new Vector4(54,-3,6,11),new Vector4(49,20,8,12),new Vector4(46,43,6,9));
            mesh.Sweep(leather,Vector3.up,.85f,new Vector4(52,26,5,8),new Vector4(44,40,-7,7),
                new Vector4(33,42,-13,6),new Vector4(25,43,-14,4));
            mesh.Sweep(cuff,Vector3.forward,1.05f,new Vector4(58,-5,8,14),new Vector4(75,-32,12,19));
            B1HandProps.Render(hand,mesh,owned,false);
        }

        void OnDisable() => Leave();
        void OnApplicationFocus(bool focus) { if (!focus) Leave(); }
        void OnDestroy()
        {
            Leave();
            if (overlay) Destroy(overlay);
            if (lcd) Destroy(lcd);
        }

        void BuildOverlay()
        {
            overlay = new GameObject("Night Ferry screen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            var scale = overlay.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(960, 600);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var panel = Widget<Image>("Bakelite bezel", overlay.transform, Vector2.zero, new Vector2(620, 96));
            panel.rectTransform.anchorMin = panel.rectTransform.anchorMax = new Vector2(.5f, 0);
            panel.rectTransform.pivot = new Vector2(.5f,0);
            panel.rectTransform.anchoredPosition = new Vector2(0,12);
            panel.color = new Color32(32, 30, 27, 236);
            status = Label(panel.transform, "Route", new Vector2(0, 25), 20);
            help = Label(panel.transform, "Keys", new Vector2(0, -15), 17);
            help.rectTransform.sizeDelta = new Vector2(560, 75);
        }

        static T Widget<T>(string label, Transform parent, Vector2 center, Vector2 size) where T : Graphic
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(T));
            go.transform.SetParent(parent, false);
            var widget = go.GetComponent<T>();
            widget.rectTransform.anchoredPosition = center;
            widget.rectTransform.sizeDelta = size;
            widget.raycastTarget = false;
            return widget;
        }

        static Text Label(Transform parent, string label, Vector2 center, int size)
        {
            var text = Widget<Text>(label, parent, center, new Vector2(560, 42));
            text.font = UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Amber;
            return text;
        }

        void Rect(int x, int y, int w, int h, Color32 c)
        {
            for (int row = Math.Max(0,y); row < Math.Min(Height,y+h); row++)
                for (int col = Math.Max(0,x); col < Math.Min(Width,x+w); col++) pixels[row*Width+col] = c;
        }

        void Draw()
        {
            Array.Fill(pixels, Glass);
            if (!playing)
            {
                Rect(22,27,54,5,Amber); Rect(27,23,44,4,Amber); Rect(29,32,36,8,Amber);
                Rect(39,40,15,5,Amber); Rect(46,45,2,7,Amber);
                for (int i=0;i<5;i++) Rect(32+6*i,34,3,3,Glass);
                for (int i=0;i<4;i++) Rect(17+i*17,18,10,1,Dim);
            }
            else
            {
                int scroll = (int)voyage.Distance;
                for (int y=0; y<Height; y++)
                {
                    int bank = 2 + (int)(1.6*Math.Sin((scroll+y)*.11)+1.6);
                    Rect(0,y,bank,1,Dim); Rect(Width-bank,y,bank,1,Dim);
                    if ((y+scroll)%12==0) Rect(11+(y+scroll)*17%69,y,3,1,Dim);
                }
                for (int i=0;i<NightFerryVoyage.Marks;i++)
                {
                    int y = ShipY + Mathf.RoundToInt(NightFerryVoyage.MarkDistance(i)-voyage.Distance);
                    int center = (int)NightFerryVoyage.Channel(i);
                    foreach (int x in new[]{center-13,center+13})
                    { Rect(x-2,y,5,2,Amber); Rect(x,y+2,1,3,Amber); }
                }
                int pier = ShipY + Mathf.RoundToInt(NightFerryVoyage.Harbour - voyage.Distance);
                Rect(48,pier+3,28,3,Amber); Rect(48,pier-5,2,9,Amber); Rect(74,pier-5,2,9,Amber);
                int ship = Mathf.RoundToInt(voyage.X);
                Rect(ship-2,ShipY-4,5,6,Amber); Rect(ship-1,ShipY+2,3,3,Amber);
                Rect(ship,ShipY,1,2,Glass);
                for (int i=0; i<voyage.Hull; i++) Rect(8+5*i,Height-5,3,2,Amber);
                UpdateText();
            }
            lcd.SetPixels32(pixels); lcd.Apply(false,false);
        }

        void UpdateText()
        {
            bool sailing = voyage.State == NightFerryVoyage.Phase.Sailing;
            string line;
            if (sailing)
                line = voyage.Distance >= NightFerryVoyage.PierStart
                    ? L("港口在前：对准泊位，按住空格减速", "入港：桟橋に合わせ、スペース長押しで減速", "Harbour ahead. Line up and hold SPACE to slow down.")
                    : L("从成对的浮标之间穿过", "二つのブイの間を通過", "Pass between each pair of buoys.");
            else line = voyage.State == NightFerryVoyage.Phase.Docked
                    ? L("靠泊成功", "接岸成功", "Safely docked")
                    : L("船体搁浅", "座礁", "Ran aground");
            status.text = L("夜航", "夜航", "NIGHT FERRY") + "    " + voyage.Passed + " / 5";
            help.text = line + "\n" + (sailing
                ? L("← → 操舵　空格 减速　Esc 放下", "← → 操舵　スペース 減速　Esc 戻る", "← → Steer     SPACE Slow     Esc Put down")
                : L("Enter 再来一局　Esc 放下", "Enter 再出航　Esc 戻る", "Enter Sail again     Esc Put down"));
        }
    }
}
