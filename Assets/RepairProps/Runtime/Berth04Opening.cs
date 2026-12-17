using System.Collections;
using System.Collections.Generic;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    public sealed class Berth04Opening : MonoBehaviour
    {
        public enum Beat { Black, Street, Pulling, DarkRoom, LitRoom, Arrival, Finished }
        static Berth04Opening current;
        public static bool Active => current && current.Stage != Beat.Finished;
        public static bool HoldsCustomers => Active && current.Stage < Beat.Arrival;
        public static bool FirstArrival => Active && current.Stage == Beat.Arrival;
        public Beat Stage { get; private set; }
        public Transform Door { get; private set; }
        public Transform Switch { get; private set; }
        public Transform Sign { get; private set; }
        public Transform OpenButton { get; private set; }

        Canvas overlay;
        Image veil, captionBar;
        Text boot, hint, cross;
        Text signText, buttonLegend;
        Transform statusDrum;
        AudioSource audioSource;
        Berth04Join join;
        UnifiedClinicDirector clinic;
        readonly List<(CanvasGroup group, float alpha, bool raycast, bool interact, bool added)> hiddenHud = new();
        readonly List<(Light lamp, bool enabled)> lamps = new();
        readonly List<(Renderer renderer, Material[] original)> fixtures = new();
        readonly List<Material> owned = new();
        Material enamel, trim, brass, pilot, dark;
        Transform toggle;
        BoxCollider gateBlock;
        Transform leadingRail, gateLatch;
        AudioSource gateSound;
        Light switchLocator;
        float timeInside;
        bool gateSoundPaused;
        const int GateColumns = 5;
        const float ClosedGateWidth = 2f * (Berth04Join.DoorHalfWidth + .025f);
        readonly Transform[] steelPanels = new Transform[GateColumns * 2];
        readonly List<(Transform slat,int column,int row,bool rising)> links = new();
        readonly RaycastHit[] hits = new RaycastHit[32];
        Berth04EntranceCue entranceCue;
        GameObject receiver;
        bool receiverWasActive;
        float pull;
        System.Func<bool> holdInput;

        void Awake()
        {
            current = this;
            overlay = ClinicHelpRuntime.OverlayCanvas("Optic startup", transform);
            overlay.sortingOrder = short.MaxValue - 1;
            overlay.gameObject.AddComponent<GraphicRaycaster>();
            veil = TwoNightUi.Shade(overlay.transform, "Black", 1f).GetComponent<Image>();
            veil.color = Color.black;
            var font = UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            boot = Caption(veil.transform, font, 26, new Vector2(.5f,.53f), new Vector2(820,110));
            boot.color = new Color(.65f,.87f,.79f);
            captionBar = TwoNightUi.Panel(overlay.transform, "Opening hint", Vector2.zero, Vector2.zero,
                new Vector2(610,42), new Color(.02f,.025f,.03f,.83f)).GetComponent<Image>();
            captionBar.raycastTarget = false;
            var rect = captionBar.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f,.13f);
            rect.pivot = new Vector2(.5f,.5f);
            hint = Caption(captionBar.transform, font, 20, new Vector2(.5f,.5f), rect.sizeDelta);
            cross = Caption(overlay.transform, font, 17, new Vector2(.5f,.5f), new Vector2(40,40));
            cross.text = "·";
            captionBar.gameObject.SetActive(false);
            cross.enabled = false;
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0;
            SceneManager.sceneLoaded += RoomLoaded;
        }

        static Text Caption(Transform parent, Font font, int size, Vector2 anchor, Vector2 box)
        {
            var text = TwoNightUi.Label(parent,"Caption","",font,size,Vector2.zero,box,Color.white,TextAnchor.MiddleCenter);
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            return text;
        }

        void RoomLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.PlayableClinicScene) return;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<UnifiedClinicDirector>(true) is { } director)
                {
                    clinic = director;
                    clinic.WaitingForOpening = true;
                    break;
                }
        }

        public void Begin(Berth04Join joined)
        {
            join = joined;
            holdInput = () => Stage == Beat.Black;
            join.Walker.CursorRequests.Add(holdInput);
            // Look west along the street from the eastern storefronts. B1 is ahead on the right.
            var street = new Vector3(15.75f, join.Outdoor.respawn.y, -11.7f);
            if (Physics.Raycast(street + Vector3.up*2.5f,Vector3.down,out var ground,5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                street.y = ground.point.y;
            join.Walker.PlaceAt(street + Vector3.up*.09f,284f,-8f);
            CreateShopFront();
            entranceCue = gameObject.AddComponent<Berth04EntranceCue>();
            entranceCue.Bind();
            receiver = clinic.PendingReceiveItem;
            if (receiver) { receiverWasActive = receiver.activeSelf; receiver.SetActive(false); }
            SetPowerOff();
            HideHud();
            StartCoroutine(Reboot());
        }

        IEnumerator Reboot()
        {
            audioSource.clip = Resources.Load<AudioClip>("VisorColdStart");
            audioSource.Play();
            yield return new WaitForSeconds(4.05f);
            boot.text = "OPTIC  /  01\n义眼离线";
            yield return new WaitForSeconds(.68f);
            boot.text = "OPTIC  /  01\n视觉链路重启";
            yield return new WaitForSeconds(.80f);
            boot.text = "";
            while (OpticBoot.Holding) yield return null;
            entranceCue.PassOverShop();
            for (float t = 0; t < .42f; t += Time.deltaTime)
            {
                veil.color = new Color(0,0,0,1 - Mathf.SmoothStep(0,1,t / .42f));
                yield return null;
            }
            veil.gameObject.SetActive(false);
            Stage = Beat.Street;
            cross.enabled = true;
            captionBar.gameObject.SetActive(true);
        }

        void HideHud()
        {
            var launcher = RepairPropLauncher.Current?.IconButton;
            var system = launcher ? launcher.GetComponentInParent<Canvas>()?.rootCanvas : null;
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas == overlay || canvas == system || canvas.renderMode == RenderMode.WorldSpace) continue;
                var group = canvas.GetComponent<CanvasGroup>();
                bool added = !group;
                if (added) group = canvas.gameObject.AddComponent<CanvasGroup>();
                hiddenHud.Add((group,group.alpha,group.blocksRaycasts,group.interactable,added));
                group.alpha = 0;
                group.blocksRaycasts = group.interactable = false;
            }
        }

        void RestoreHud()
        {
            foreach (var item in hiddenHud)
                if (item.group)
                {
                    item.group.alpha = item.alpha;
                    item.group.blocksRaycasts = item.raycast;
                    item.group.interactable = item.interact;
                    if (item.added) Destroy(item.group);
                }
            hiddenHud.Clear();
        }

        Material Finish(string name, Color color, bool lit = true)
        {
            var shader = Shader.Find(lit ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit");
            var material = new Material(shader) { name = name, color = color };
            owned.Add(material);
            return material;
        }

        Transform Box(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool solid = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent,false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.GetComponent<Collider>().enabled = solid;
            return go.transform;
        }

        Transform Mount(string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform,false);
            go.transform.position = at;
            return go.transform;
        }

        void CreateShopFront()
        {
            enamel = Finish("Shop door enamel", new Color(.17f,.25f,.25f));
            trim = Finish("Steel edge",new Color(.28f,.31f,.30f));
            brass = Finish("Worn brass",new Color(.66f,.45f,.19f));
            pilot = Finish("Pilot light",new Color(.78f,.48f,.18f),false);
            dark = Finish("Unpowered face",new Color(.045f,.052f,.055f));
            Door = Mount("B1 folding chain gate",new Vector3(0,0,Berth04Join.DoorZ));
            gateBlock = Door.gameObject.AddComponent<BoxCollider>();
            // The gate spans the existing folded leaves. Its leading stile and lattice travel as one.
            leadingRail = Mount("Gate leading stile",Door.position);
            leadingRail.SetParent(Door,true);
            Box(leadingRail,"Steel stile",new Vector3(0,1.1f,0),new Vector3(.055f,2.19f,.07f),trim);
            foreach (float y in new[]{.98f,1.27f})
                Box(leadingRail,"Handle foot",new Vector3(-.085f,y,-.058f),new Vector3(.20f,.035f,.09f),brass);
            Box(leadingRail,"Gate pull",new Vector3(-.17f,1.125f,-.10f),new Vector3(.035f,.32f,.035f),brass);
            gateLatch = new GameObject("Gate thumb latch").transform;
            gateLatch.SetParent(leadingRail, false);
            gateLatch.localPosition = new Vector3(-.10f, 1.34f, -.10f);
            Box(leadingRail, "Latch bracket", new Vector3(-.05f, 1.34f, -.06f), new Vector3(.12f, .035f, .09f), trim);
            Box(gateLatch, "Latch paddle", new Vector3(-.075f, 0, 0), new Vector3(.15f, .034f, .048f), brass);
            gateSound = gateLatch.gameObject.AddComponent<AudioSource>();
            gateSound.playOnAwake = false;
            gateSound.spatialBlend = .8f;
            gateSound.dopplerLevel = 0;
            gateSound.minDistance = 1.5f;
            gateSound.maxDistance = 8f;
            gateSound.volume = .8f;
            gateSound.clip = Resources.Load<AudioClip>("ChainGatePull");
            // Deep jamb returns close the sightline around the ends of the folded sheet.
            foreach (float side in new[] { -1f, 1f })
                Box(Door, "Steel jamb return", new Vector3(side * ClosedGateWidth * .5f, Berth04Join.DoorHeight * .5f, .055f),
                    new Vector3(.024f, Berth04Join.DoorHeight + .12f, .16f), trim);
            Box(Door, "Head track", new Vector3(0, Berth04Join.DoorHeight + .02f, .055f),
                new Vector3(ClosedGateWidth + .024f, .052f, .16f), trim);
            Box(Door, "Threshold track", new Vector3(0, -.005f, .055f),
                new Vector3(ClosedGateWidth + .024f, .025f, .16f), trim);
            // Each pair folds behind one bay of the original scissor lattice.
            for (int i = 0; i < steelPanels.Length; i++)
                steelPanels[i] = Box(Door, "Folding enamel panel", Vector3.zero, Vector3.one, enamel);
            for (int col=0;col<GateColumns;col++)
                for (int row=0;row<4;row++)
                    foreach (bool rising in new[]{false,true})
                    {
                        var link = Box(Door,"Hinged steel link",Vector3.zero,Vector3.one,trim);
                        links.Add((link,col,row,rising));
                    }
            PoseGate(0);
            CreateLightSwitch();
            CreateCounterSign();
        }

        void CreateLightSwitch()
        {
            Switch = Mount("Interior light switch", new Vector3(-.94f, 1.40f, -3.26f));
            var ivory = Finish("Aged ivory enamel", new Color(.74f, .70f, .57f));
            Box(Switch, "Cast back box", Vector3.zero, new Vector3(.22f, .32f, .08f), enamel, true);
            Box(Switch, "Ivory faceplate", new Vector3(0, 0, .044f), new Vector3(.204f, .301f, .014f), ivory);
            foreach (float x in new[] { -.082f, .082f })
                foreach (float y in new[] { -.13f, .13f })
                    RoundPart(Switch, "Slotted fixing", new Vector3(x, y, .053f), .011f, .003f, trim);

            Box(Switch, "Lever slot", new Vector3(0, -.025f, .054f), new Vector3(.087f, .118f, .008f), dark);
            toggle = new GameObject("Light lever pivot").transform;
            toggle.SetParent(Switch, false);
            toggle.localPosition = new Vector3(0, -.03f, .071f);
            var spindle = RoundPart(toggle, "Brass spindle", Vector3.zero, .034f, .086f, brass);
            spindle.localRotation = Quaternion.Euler(0, 0, 90);
            Box(toggle, "Bakelite lever", new Vector3(0, 0, .064f), new Vector3(.067f, .036f, .133f), ivory, true);
            for (int i = 0; i < 3; i++)
                Box(toggle, "Grip rib", new Vector3(0, .018f, .092f + i * .012f), new Vector3(.060f, .004f, .004f), trim);
            toggle.localRotation = Quaternion.Euler(53, 0, 0);

            RoundPart(Switch, "Lamp socket", new Vector3(0, .107f, .057f), .049f, .012f, brass);
            var lens = RoundPart(Switch, "Amber locator", new Vector3(0, .107f, .067f), .032f, .012f, pilot);
            Box(Switch, "Lens hood", new Vector3(0, .132f, .073f), new Vector3(.064f, .008f, .048f), enamel);
            RoundPart(Switch, "Bulb marking", new Vector3(0, .054f, .052f), .026f, .002f, trim);
            Box(Switch, "Bulb marking base", new Vector3(0, .039f, .052f), new Vector3(.012f, .010f, .002f), trim);
            switchLocator = lens.gameObject.AddComponent<Light>();
            switchLocator.type = LightType.Point;
            switchLocator.color = pilot.color;
            switchLocator.intensity = .45f;
            switchLocator.range = .55f;
            switchLocator.shadows = LightShadows.None;
            switchLocator.enabled = false;
        }

        // Shallow circular fittings face out from the plate along its local Z axis.
        Transform RoundPart(Transform parent, string name, Vector3 at, float diameter, float depth, Material finish)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.transform.localRotation = Quaternion.Euler(90, 0, 0);
            part.transform.localScale = new Vector3(diameter, depth * .5f, diameter);
            part.GetComponent<Renderer>().sharedMaterial = finish;
            part.GetComponent<Collider>().enabled = false;
            return part.transform;
        }

        void CreateCounterSign()
        {
            var anchor = clinic.ReceiveAnchor;
            var top = anchor.position;
            top.y = clinic.TradeSupportWorldY(anchor);
            // The model's hook crowns sit 148 mm above its origin, over the front lip of the counter rail.
            Sign = Mount("Business sign", top + new Vector3(-.76f, .88f, .066f));
            Sign.rotation = Quaternion.Euler(0, 180, 0);
            var paint = Finish("Counter sign paint", Color.white);
            paint.SetTexture("_BaseMap", Resources.Load<Texture2D>("CounterOpenButton/Paint"));
            paint.SetFloat("_Smoothness", .35f);
            paint.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            Transform Part(string name, Vector3 pivot, bool solid)
            {
                var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(Sign, false);
                part.transform.localPosition = pivot;
                var mesh = Resources.Load<Mesh>("CounterOpenButton/" + name);
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                part.GetComponent<MeshRenderer>().sharedMaterial = paint;
                if (solid)
                {
                    var box = part.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = mesh.bounds.size;
                }
                return part.transform;
            }
            Part("Housing", Vector3.zero, true);
            // Pivot translations are from the metre-scale GLB with its X axis mirrored into Unity space.
            OpenButton = Part("PressPlate", new Vector3(.00090021f, -.1189247f, .04456181f), true);
            statusDrum = Part("FlipCard", new Vector3(.00008489f, .01314219f, .03321047f), false);
            signText = PanelLegend(statusDrum, "Hours", "休息中", .005f, new Vector2(390, 104), 59,
                new Color(.97f, .81f, .54f));
            buttonLegend = PanelLegend(OpenButton, "Button legend", "开业", .029f, new Vector2(315, 76), 40, Color.white);
            signText.enabled = buttonLegend.enabled = false;
        }

        Text PanelLegend(Transform parent, string name, string caption, float depth, Vector2 size, int fontSize, Color color)
        {
            var canvas = new GameObject(name, typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var face = (RectTransform)canvas.transform;
            face.SetParent(parent, false);
            face.localPosition = Vector3.forward * depth;
            face.localRotation = Quaternion.Euler(0, 180, 0);
            face.localScale = Vector3.one * .001f;
            face.sizeDelta = size;
            return TwoNightUi.Label(face, "Label", caption, hint.font, fontSize, Vector2.zero, size, color, TextAnchor.MiddleCenter);
        }

        IEnumerator FlipToOpen()
        {
            var legend = signText.canvas.transform;
            bool reverse = false;
            void ShowOpenFace()
            {
                signText.text = "营业中";
                legend.localPosition = Vector3.back * .005f;
                legend.localRotation = Quaternion.Euler(180, 180, 0);
            }
            for (float t = 0; t < .24f; t += Time.deltaTime)
            {
                float progress = t / .24f;
                statusDrum.localRotation = Quaternion.Euler(180f * progress, 0, 0);
                if (progress >= .5f && !reverse)
                {
                    ShowOpenFace();
                    reverse = true;
                }
                yield return null;
            }
            statusDrum.localRotation = Quaternion.Euler(180, 0, 0);
            if (!reverse) ShowOpenFace();
        }

        void PoseGate(float fraction)
        {
            const float left = -ClosedGateWidth * .5f;
            float width = Mathf.Lerp(ClosedGateWidth, .14f, fraction);
            float dx = width / GateColumns;
            leadingRail.localPosition = Vector3.right * (left + width);

            // The steel skin closes the entire jamb and lintel. Its hinged leaves keep their length
            // and fold into the room as the pull travels left. Adjacent edges overlap at each hinge.
            float pitch = width / steelPanels.Length;
            float leafLength = ClosedGateWidth / steelPanels.Length + .004f;
            float foldDepth = Mathf.Sqrt(leafLength * leafLength - pitch * pitch);
            float angle = Mathf.Atan2(foldDepth, pitch) * Mathf.Rad2Deg;
            float back = .061f + foldDepth;
            const float front = -.045f;
            gateBlock.center = new Vector3(left + width * .5f, Berth04Join.DoorHeight * .5f, (front + back) * .5f);
            gateBlock.size = new Vector3(width, Berth04Join.DoorHeight + .12f, back - front);
            for (int i = 0; i < steelPanels.Length; i++)
            {
                var panel = steelPanels[i];
                panel.localPosition = new Vector3(left + (i + .5f) * pitch, Berth04Join.DoorHeight * .5f, .055f + foldDepth * .5f);
                panel.localRotation = Quaternion.Euler(0, i % 2 == 0 ? -angle : angle, 0);
                panel.localScale = new Vector3(leafLength + .004f, Berth04Join.DoorHeight + .12f, .012f);
            }
            // Each crossed pair pivots about its centre; the steel slats keep their length.
            float dy = Mathf.Sqrt(.59f*.59f - dx*dx);
            foreach (var link in links)
            {
                float x = left + (link.column + .5f)*dx;
                float y = 1.10f + (link.row-1.5f)*dy;
                link.slat.localPosition = new Vector3(x,y,link.rising ? -.018f : .018f);
                link.slat.localScale = new Vector3(.026f,.59f,.023f);
                link.slat.localRotation = Quaternion.Euler(0,0,(link.rising ? -1 : 1)*Mathf.Atan2(dx,dy)*Mathf.Rad2Deg);
            }
        }

        void SetPowerOff()
        {
            var room = ClinicLayout.Active.room;
            room.Expand(.18f);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l != switchLocator && l.type != LightType.Directional && room.Contains(l.transform.position))
                {
                    lamps.Add((l,l.enabled));
                    l.enabled = false;
                }
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!room.Contains(r.bounds.center) || r.transform.IsChildOf(transform)) continue;
                var original = r.sharedMaterials;
                Material[] off = null;
                for (int i=0;i<original.Length;i++)
                {
                    var m = original[i];
                    if (!m || !m.IsKeywordEnabled("_EMISSION")) continue;
                    off ??= (Material[])original.Clone();
                    off[i] = dark;
                }
                if (off != null) { fixtures.Add((r,original)); r.sharedMaterials = off; }
            }
            join.SetInteriorPower(false);
        }

        void RestorePower()
        {
            foreach (var l in lamps) if (l.lamp) l.lamp.enabled = l.enabled;
            lamps.Clear();
            foreach (var f in fixtures) if (f.renderer) f.renderer.sharedMaterials = f.original;
            fixtures.Clear();
            if (switchLocator) switchLocator.enabled = false;
            if (join) join.SetInteriorPower(true);
        }

        bool LookingAt(Transform target)
        {
            var eye = join.Eye.transform;
            if (!join.Walker.Aiming) return false;
            int count = Physics.RaycastNonAlloc(eye.position,eye.forward,hits,1.65f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Transform picked = null;
            for (int i=0;i<count;i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(join.Walker.transform) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                picked = hit.transform;
            }
            return picked && picked.IsChildOf(target);
        }

        void Update()
        {
            if (!join) return;
            bool paused = Time.timeScale == 0;
            if (Stage == Beat.Pulling && gateSoundPaused != paused)
            {
                gateSoundPaused = paused;
                if (paused) gateSound.Pause();
                else gateSound.UnPause();
            }
            if (paused) return;
            if (Stage == Beat.Black || Stage == Beat.Finished) return;
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !join.Walker.ClickConsumedThisFrame;
            switch (Stage)
            {
                case Beat.Street:
                    bool atDoor = LookingAt(Door);
                    hint.text = atDoor ? "左键拉开店门" : "沿雪地走到 B1 维修所门口";
                    if (click && atDoor)
                    {
                        Stage = Beat.Pulling;
                        captionBar.gameObject.SetActive(false);
                        gateSound.Play();
                    }
                    break;
                case Beat.Pulling:
                    pull += Time.deltaTime;
                    // The latch clicks at .04 s, the runners catch at .13 s, and the folded stack lands at .81 s.
                    float press = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .08f, pull));
                    float release = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.71f, .94f, pull));
                    gateLatch.localRotation = Quaternion.Euler(0, 0, 24f * press * (1f - release));
                    PoseGate(Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.10f, .81f, pull)));
                    if (pull >= .94f)
                    {
                        switchLocator.enabled = true;
                        Stage = Beat.DarkRoom;
                    }
                    break;
                case Beat.DarkRoom:
                    bool inside = join.Walker.transform.position.z > Berth04Join.DoorZ + .15f;
                    bool atSwitch = inside && LookingAt(Switch);
                    timeInside = inside ? timeInside + Time.deltaTime : 0f;
                    if (atSwitch) hint.text = "左键打开总灯";
                    else hint.text = inside ? "总灯开关在进门左手边，找琥珀色指示灯" : "走进维修所";
                    bool showHint = atSwitch || !inside || timeInside >= 1.2f;
                    if (captionBar.gameObject.activeSelf != showHint) captionBar.gameObject.SetActive(showHint);
                    if (atSwitch && click)
                    {
                        RestorePower();
                        toggle.localRotation = Quaternion.Euler(-53, 0, 0);
                        signText.enabled = buttonLegend.enabled = true;
                        audioSource.PlayOneShot(B1HandSounds.Get(B1HandSound.Switch));
                        Stage = Beat.LitRoom;
                    }
                    break;
                case Beat.LitRoom:
                    bool atButton = join.Walker.transform.position.z > Berth04Join.DoorZ && LookingAt(OpenButton);
                    hint.text = atButton ? "左键开业" : "到收件柜台旁，按营业牌下方的开业按钮";
                    if (atButton && click)
                    {
                        OpenButton.localPosition += Vector3.back * .018f;
                        buttonLegend.enabled = false;
                        StartCoroutine(FlipToOpen());
                        entranceCue.OpenForBusiness();
                        if (receiver) receiver.SetActive(receiverWasActive);
                        audioSource.PlayOneShot(B1HandSounds.Get(B1HandSound.Switch),.7f);
                        Stage = Beat.Arrival;
                    }
                    break;
                case Beat.Arrival:
                    hint.text = "开业了。客人正走向柜台";
                    var customer = ClinicNpcRuntime.Current?.Customer;
                    if (customer && !customer.Walking)
                    {
                        Stage = Beat.Finished;
                        clinic.WaitingForOpening = false;
                        RestoreHud();
                        overlay.gameObject.SetActive(false);
                        join.Walker.CursorRequests.Remove(holdInput);
                        ClinicTutorialRuntime.Begin();
                    }
                    break;
            }
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= RoomLoaded;
            if (current == this) current = null;
            if (join && join.Walker) join.Walker.CursorRequests.Remove(holdInput);
            if (clinic) clinic.WaitingForOpening = false;
            if (receiver && Stage < Beat.Arrival) receiver.SetActive(receiverWasActive);
            if (lamps.Count > 0 || fixtures.Count > 0) RestorePower();
            RestoreHud();
            foreach (var m in owned) if (m) Destroy(m);
        }
    }
}
