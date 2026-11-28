using System.Collections.Generic;
using BorderRepair.TwoNight;
using BorderRepair.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    public sealed class B1NightShiftBreak : MonoBehaviour
    {
        NightShiftProps props;
        UnifiedClinicDirector clinic;
        AudioSource music;
        Text prompt;
        GameObject strip;
        Camera eye;
        Collider cupCollider;
        readonly List<Renderer> retired = new List<Renderer>();
        readonly List<Collider> retiredColliders = new List<Collider>();
        float coasterHeight, lift, sipStarted = -10f, water = .72f;
        bool tapeStarted;
        Vector3 Home => Coaster.position + Vector3.up * coasterHeight;
        Quaternion HomeRotation => Coaster.rotation * Quaternion.Euler(0, -15, 0);
        public bool MusicPlaying => music != null && music.isPlaying;
        public bool CupHeld { get; private set; }
        public int SipCount { get; private set; }
        public Transform Deck => props.Deck;
        public Transform Cup => props.Cup;
        public Transform Coaster => props.Coaster;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded -= InstallRoom;
            SceneManager.sceneLoaded += InstallRoom;
        }

        static void InstallRoom(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.InteriorArtScene &&
                (scene.path != Berth04Playable.DistrictScene || Berth04Playable.IsInteriorArtLoaded)) return;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var table in root.GetComponentsInChildren<Transform>(true))
            {
                if (table.name != "Bedside top" || !table.gameObject.activeInHierarchy) continue;
                var host = new GameObject("Night shift listening corner");
                host.transform.SetParent(table.parent, false);
                host.AddComponent<B1NightShiftBreak>().Install(table);
                return;
            }
        }

        void Install(Transform table)
        {
            var bounds = table.GetComponent<Renderer>().bounds;
            transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z), table.rotation);
            foreach (Transform child in table.parent)
            {
                if (child.gameObject.activeSelf && (child.name == "Enamel cup" || child.name == "Tea" || child.name == "Cup handle"))
                {
                    foreach (var r in child.GetComponents<Renderer>())
                        if (!r.forceRenderingOff) { r.forceRenderingOff = true; retired.Add(r); }
                    foreach (var c in child.GetComponents<Collider>())
                        if (c.enabled) { c.enabled = false; retiredColliders.Add(c); }
                }
            }
            props = gameObject.AddComponent<NightShiftProps>();
            props.Build();
            Deck.localPosition = new Vector3(.112f, 0, -.085f);
            Deck.localRotation = Quaternion.Euler(0, 201, 0);
            Coaster.localPosition = new Vector3(-.10f, 0, -.10f);
            foreach (var r in Coaster.GetComponentsInChildren<Renderer>())
                coasterHeight = Mathf.Max(coasterHeight, r.bounds.max.y - Coaster.position.y);
            Cup.SetPositionAndRotation(Home, HomeRotation);
            cupCollider = Cup.GetComponent<Collider>();
            music = Deck.gameObject.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = true;
            music.clip = Resources.Load<AudioClip>("NightShift/NightFerry");
            music.volume = .36f;
            music.spatialBlend = 1;
            music.dopplerLevel = 0;
            music.minDistance = .65f;
            music.maxDistance = 7f;
            music.rolloffMode = AudioRolloffMode.Linear;
            MakePrompt();
        }

        void MakePrompt()
        {
            var canvasObj = new GameObject("Night shift cues",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvasObj.transform.SetParent(transform,false);
            var canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 115;
            var scale = canvasObj.GetComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1280,720);
            scale.matchWidthOrHeight = .5f;
            strip = new GameObject("Listening corner",typeof(RectTransform),typeof(Image));
            strip.transform.SetParent(canvasObj.transform,false);
            var rect = (RectTransform)strip.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f,.5f);
            rect.pivot = new Vector2(.5f,0);
            rect.sizeDelta = new Vector2(340,27);
            rect.anchoredPosition = new Vector2(0,-63);
            var bg = strip.GetComponent<Image>();
            bg.color = new Color(.045f,.078f,.077f,.93f);
            bg.raycastTarget = false;
            var label = new GameObject("Action",typeof(RectTransform),typeof(Text));
            label.transform.SetParent(strip.transform,false);
            prompt = label.GetComponent<Text>();
            prompt.rectTransform.anchorMin = Vector2.zero;
            prompt.rectTransform.anchorMax = Vector2.one;
            prompt.rectTransform.sizeDelta = Vector2.zero;
            prompt.alignment = TextAnchor.MiddleCenter;
            prompt.font = RepairPropCyberStyle.UiFontOr(UIFontProvider.GetCjkFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")));
            prompt.fontSize = 15;
            prompt.color = new Color(.93f,.89f,.74f);
            prompt.raycastTarget = false;
            strip.SetActive(false);
        }

        void Update()
        {
            if (clinic == null) clinic = FindFirstObjectByType<UnifiedClinicDirector>();
            bool roaming = clinic != null && clinic.Initialized && clinic.CanAimAtWorkSurface && !clinic.HandlingWorkItem &&
                RepairPropLauncher.Current?.MenuOpen != true && ClinicCallRuntime.Current?.Active != true;
            if (!roaming)
            {
                if (CupHeld || lift > 0) Seat(true);
                if (strip.activeSelf) strip.SetActive(false);
                return;
            }
            var rig = clinic.Robot.Flow.Rig;
            eye = rig.Cam;
            float reach = rig.Walker.Reach;
            bool near = Vector3.Distance(eye.transform.position, Home) <= reach + .13f;
            bool deck = false, cup = false;
            if (near || Vector3.Distance(eye.transform.position, Deck.position) <= reach + .13f)
            {
                var ray = eye.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                if (Physics.Raycast(ray, out var hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    deck = hit.transform.IsChildOf(Deck);
                    cup = hit.transform.IsChildOf(Cup);
                }
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (deck && kb.mKey.wasPressedThisFrame && music.clip != null)
                {
                    if (MusicPlaying) music.Pause();
                    else if (tapeStarted) music.UnPause();
                    else { music.Play(); tapeStarted = true; }
                    props.SetPlaying(MusicPlaying);
                }
                if (CupHeld && near && kb.kKey.wasPressedThisFrame) Seat(false);
                else if (kb.jKey.wasPressedThisFrame)
                {
                    if (CupHeld) Sip();
                    else if (cup && lift <= 0)
                    {
                        if (water <= 0) { water = .72f; props.SetWater(water); }
                        else
                        {
                            CupHeld = true;
                            if (cupCollider != null) cupCollider.enabled = false;
                            props.SetGripped(true);
                        }
                    }
                }
            }
            string line = CupHeld
                ? (near ? (water > 0 ? "J  喝一口     ·     K  放回杯垫" : "杯子空了     ·     K  放回杯垫") : null)
                : deck ? (MusicPlaying ? "M  停播   ·   夜渡 / A 面" : "M  播放   ·   夜渡 / A 面")
                : cup ? (water <= 0 ? "J  用保温壶添水" : "J  拿起搪瓷杯") : null;
            if (line != null) prompt.text = line;
            if (strip.activeSelf != (line != null)) strip.SetActive(line != null);
        }

        void Sip()
        {
            if (!CupHeld || water <= 0 || Time.unscaledTime - sipStarted < 1.15f) return;
            sipStarted = Time.unscaledTime;
            water = Mathf.Max(0, water - .13f);
            props.SetWater(water);
            SipCount++;
        }

        void Seat(bool immediate)
        {
            CupHeld = false;
            sipStarted = -10f;
            if (!immediate && lift > 0) return;
            lift = 0;
            Cup.SetPositionAndRotation(Home, HomeRotation);
            if (cupCollider != null) cupCollider.enabled = true;
            props.SetGripped(false);
        }

        void LateUpdate()
        {
            if (!CupHeld && lift <= 0) return;
            lift = Mathf.MoveTowards(lift,CupHeld ? 1 : 0,Time.unscaledDeltaTime * 3.4f);
            if (lift <= 0 || eye == null) { Seat(true); return; }
            float phase = Mathf.Clamp01((Time.unscaledTime - sipStarted) / 1.12f);
            float sip = Mathf.Sin(Mathf.PI * phase);
            float depth = Mathf.Max(eye.nearClipPlane + .12f, .34f - .055f * sip);
            var held = eye.ViewportToWorldPoint(new Vector3(.59f - .045f * sip,.22f + .13f * sip,depth));
            var rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up),Vector3.up);
            var tilt = rotation * Quaternion.Euler(-5f - 36f*sip, -12f, -4f);
            float blend = Mathf.SmoothStep(0,1,lift);
            Cup.SetPositionAndRotation(Vector3.Lerp(Home,held,blend) + Vector3.up*(.036f*Mathf.Sin(Mathf.PI*blend)),
                Quaternion.Slerp(HomeRotation,tilt,blend));
        }

        void OnDisable()
        {
            if (props != null && props.Cup != null && props.Coaster != null) Seat(true);
            if (strip != null) strip.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var r in retired) if (r != null) r.forceRenderingOff = false;
            foreach (var c in retiredColliders) if (c != null) c.enabled = true;
        }
    }
}
