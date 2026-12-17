using System.Collections;
using System.Collections.Generic;
using BorderRepair.FirstOrder;
using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    // The left-hand system launcher of the desktop clinic: one small tab ("SYS 系统菜单", the title of the window it
    // opens) in the top left corner, under the director's leave / return-to-bench button while there is one. It is
    // there when the pointer can reach it - at the bench, or with the cursor released (Tab / Esc) - and slides in and
    // out; walking, nothing stands in that corner. Clicking it opens a small menu window with the rarely used
    // entries — the parts terminal and the main menu — instead of keeping them as permanent buttons. The director's
    // own main-menu button stays in the scene (hidden, not removed) and the menu entry clicks it, so its behaviour is
    // unchanged.
    [AddComponentMenu("")]
    public sealed class RepairPropLauncher : MonoBehaviour
    {
        public const string ScenePath = RepairBenchV2Runtime.ScenePath;
        public static RepairPropLauncher Current { get; private set; }

        Canvas canvas;
        RectTransform menu;
        Button icon, shopEntry, menuEntry;
        Text shopNote;
        RepairPropEconomyController shop;
        Button directorMenu, nightEnd;
        UnifiedClinicDirector director;
        CanvasGroup directorMenuGroup, iconGroup;
        RectTransform iconRect;
        Image iconImage;
        Text iconCode, iconName;
        readonly List<Image> iconBars = new List<Image>();
        Button[] corner = System.Array.Empty<Button>();
        Vector2 menuHome;
        float iconIn;   // 0 out, 1 in
        bool open;
        const float TabTop = -16, TabBelowButton = -68, TabHeight = 32;

        public Button IconButton => icon;
        public Button ShopEntry => shopEntry;
        public Button MenuEntry => menuEntry;
        public bool MenuOpen => open;

        /// <summary>The desktop clinic the player left for the main menu; the menu's "back to the clinic" returns here.</summary>
        public static string ReturnScenePath { get; private set; }

        static string resumeClinic;
        static TwoNightState newStoryRun;
        public static bool ConsumeNewStory(Scene scene)
        {
            if (scene.path != Berth04Playable.PlayableClinicScene) return false;
            bool requested = newStoryRun != null && newStoryRun == TwoNightRun.Current;
            newStoryRun = null;
            return requested;
        }

        static void OpenNewBerth()
        {
            newStoryRun = TwoNightRun.Current;
            Return(Berth04Playable.EntryScene);
        }
        readonly List<Behaviour> pausedInputs = new List<Behaviour>();
        FirstPersonWalker menuWalker;
        System.Func<bool> menuCursorRequest;
        bool visitingMenu, leavingMenu;
        float playSpeed;
        CursorLockMode playCursor;
        bool playCursorVisible;

        internal static bool ResumedNight => TwoNightRun.Current?.night >= 2;

        public static bool Resuming(Scene scene) => scene.path == resumeClinic && ResumedNight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            TwoNightMenu.LoadClinicVariant = null;
            Current = null;
            ReturnScenePath = resumeClinic = null;
            newStoryRun = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            TwoNightMenu.LoadClinicVariant = LoadFromMenu;
        }

        static bool LoadFromMenu(bool checkpoint)
        {
            string path = ReturnScenePath;
            if (checkpoint)
            {
                // A checkpoint has its own origin. The live room belongs only to the menu visit.
                ReturnScenePath = null;
                resumeClinic = null;
                path = TwoNightRun.Current.clinicOrigin switch
                {
                    ClinicOrigin.Berth04 => Berth04Playable.EntryScene,
                    ClinicOrigin.RepairProps => ScenePath,
                    _ => null // Let TwoNightMenu load its original scene for legacy saves.
                };
            }
            if (path == null || !CanLoad(path) || (path == Berth04Playable.EntryScene &&
                (!CanLoad(Berth04Playable.PlayableClinicScene) || !CanLoad(Berth04Playable.DistrictScene)))) return false;

            resumeClinic = checkpoint ? (path == Berth04Playable.EntryScene ? Berth04Playable.PlayableClinicScene : path) : null;
            ReturnScenePath = null;
            if (!checkpoint && path == Berth04Playable.EntryScene) OpenNewBerth();
            else Return(path);
            return true;
        }

        static bool CanLoad(string path)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(path) != null;
#else
            return SceneUtility.GetBuildIndexByScenePath(path) >= 0;
#endif
        }

        internal static void OfferBerthIfAvailable(TwoNightMenu menu)
        {
            if (menu == null || menu.NewButton == null || menu.ReturnButton != null ||
                menu.NewButton.transform.parent.Find("EnterBerthClinic") != null) return;
            if (CanLoad(Berth04Playable.EntryScene) && CanLoad(Berth04Playable.PlayableClinicScene) &&
                CanLoad(Berth04Playable.DistrictScene))
                menu.OfferBerthClinic(OpenNewBerth);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == TwoNightScenes.ClinicMenu && mode == LoadSceneMode.Additive && Current != null && Current.visitingMenu)
            {
                // This visit adds only the menu UI. The clinic remains the active scene and keeps
                // its cameras, listeners, lighting settings and URP renderer bindings throughout.
                var roots = scene.GetRootGameObjects();
                foreach (var root in roots)
                {
                    foreach (var camera in root.GetComponentsInChildren<Camera>()) camera.enabled = false;
                    foreach (var listener in root.GetComponentsInChildren<AudioListener>()) listener.enabled = false;
                }
                var menu = roots.SelectMany(g => g.GetComponentsInChildren<TwoNightMenu>()).First();
                var overlay = menu.NewButton.GetComponentInParent<Canvas>().rootCanvas;
                overlay.sortingOrder = short.MaxValue;
                TwoNightUi.Shade(overlay.transform, "MenuBackdrop", 1f).SetAsFirstSibling();
                menu.OfferReturn(Current.ResumeOrder);
                return;
            }
            if (mode == LoadSceneMode.Single &&
                (scene.name == TwoNightScenes.Menu || scene.name == TwoNightScenes.ClinicMenu))
            {
                var menu = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TwoNightMenu>()).FirstOrDefault();
                OfferBerthIfAvailable(menu);
            }
            // Also support callers that load the shared clinic directly from its menu.
            if (scene.name == TwoNightScenes.Clinic && ReturnScenePath != null && CanLoad(ReturnScenePath))
            {
                if (LoadFromMenu(ResumedNight))
                    return;
            }
            if (mode == LoadSceneMode.Single && scene.name != TwoNightScenes.ClinicMenu)
                ReturnScenePath = null;
            if (scene.path == resumeClinic) resumeClinic = null; // the clinic bootstrap has completed Awake
            if (!RepairBenchV2Runtime.IsClinicScene(scene.path)) return;
            if (UnityEngine.XR.XRSettings.isDeviceActive) return;
            var host = new GameObject("SystemLauncher (runtime only)");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<RepairPropLauncher>();
        }

        void Awake()
        {
            Current = this;
            global::BorderRepair.Controls.EscapeRouter.Register(global::BorderRepair.Controls.EscapeRouter.Layer.Menu, this, () => open);
            var font = RepairPropCyberStyle.UiFontOr(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var host = new GameObject("LauncherCanvas", typeof(RectTransform));
            host.transform.SetParent(transform, false);
            canvas = host.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 85;
            var scaler = host.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900); scaler.matchWidthOrHeight = 0;   // the director HUD scaling (TwoNightUi.Canvas), so the left column lines up
            host.AddComponent<GraphicRaycaster>();

            // The tab: same left edge as the director's buttons (x 16).
            iconRect = Rect("SystemIcon", host.transform, 16, TabTop, 150, TabHeight);
            iconImage = iconRect.gameObject.AddComponent<Image>();
            var frame = RepairPropCyberStyle.Framed(iconImage, RepairPropCyberStyle.Field, RepairPropCyberStyle.Amber);
            icon = iconRect.gameObject.AddComponent<Button>(); icon.targetGraphic = frame;
            var tint = icon.colors;
            tint.normalColor = tint.selectedColor = new Color(1, 1, 1, .42f); tint.highlightedColor = tint.pressedColor = Color.white; tint.colorMultiplier = 1;
            icon.colors = tint;
            icon.onClick.AddListener(() => Toggle(!open));
            iconGroup = iconRect.gameObject.AddComponent<CanvasGroup>();
            iconGroup.alpha = 0; iconGroup.blocksRaycasts = false;
            for (int i = 0; i < 3; i++) iconBars.Add(Bar(iconRect, 12, -10 - i * 5, i == 1 ? 9 : 14, 2));
            iconCode = TabText("SYS", font, RepairPropCyberStyle.Amber);
            iconName = TabText("系统菜单", font, RepairPropCyberStyle.Dim);

            // Menu window: title bar, two entries, the shop entry's availability note.
            menuHome = new Vector2(16, TabTop - TabHeight - 26);
            menu = Rect("SystemMenu", host.transform, menuHome.x, menuHome.y, 220, 116);
            RepairPropCyberStyle.Framed(menu.gameObject.AddComponent<Image>(), RepairPropCyberStyle.FieldDeep, RepairPropCyberStyle.Amber);
            RepairPropCyberStyle.Texture(menu, RepairPropCyberStyle.Dither, new Color(1f, .42f, .10f, .05f), "Dither");
            HudWindowDrag.Attach(RepairPropCyberStyle.TitleBar(menu, "SYS // 系统菜单", font), menu, "launcher");
            HudMotion.Boot(menu.gameObject);
            shopEntry = Entry(menu, "01  配件采购", -8, font, OpenShop); shopEntry.name = "配件采购";
            shopNote = RepairPropCyberStyle.Caption(shopEntry.transform, "", font, 12, RepairPropCyberStyle.Dim, TextAnchor.MiddleRight);
            var noteRect = shopNote.rectTransform; noteRect.anchorMin = Vector2.zero; noteRect.anchorMax = Vector2.one; noteRect.offsetMin = Vector2.zero; noteRect.offsetMax = new Vector2(-10, 0);
            menuEntry = Entry(menu, "02  主菜单", -44, font, OpenMainMenu); menuEntry.name = "主菜单";
            // A player built without the clinic menu scene has nowhere to go: no entry, and the window closes up around the shop.
            if (!Application.CanStreamedLevelBeLoaded(TwoNightScenes.ClinicMenu))
            {
                menuEntry.gameObject.SetActive(false);
                menu.sizeDelta = new Vector2(220, 80);
            }
            RepairPropCyberStyle.Caption(menu, "ESC / 再点图标收起", font, 12, RepairPropCyberStyle.AmberDim, TextAnchor.MiddleLeft).rectTransform.anchoredPosition = new Vector2(0, 0);
            var hint = menu.GetChild(menu.childCount - 1) as RectTransform;
            hint.anchorMin = hint.anchorMax = new Vector2(0, 0); hint.pivot = new Vector2(0, 0); hint.anchoredPosition = new Vector2(10, 6); hint.sizeDelta = new Vector2(200, 16);
            menu.gameObject.SetActive(false);
        }

        void Start()
        {
            shop = FindObjectsByType<RepairPropEconomyController>(FindObjectsSortMode.None).FirstOrDefault(c => c.gameObject.scene == gameObject.scene);
            director = FindObjectsByType<UnifiedClinicDirector>(FindObjectsSortMode.None).FirstOrDefault(c => c.gameObject.scene == gameObject.scene);
            if (director != null)
            {
                directorMenu = director.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Menu");
                corner = director.GetComponentsInChildren<Button>(true).Where(b => b.name == "Console" || b.name == "Room").ToArray();
                if (directorMenu != null)
                {
                    directorMenuGroup = directorMenu.GetComponent<CanvasGroup>();
                    if (directorMenuGroup == null) directorMenuGroup = directorMenu.gameObject.AddComponent<CanvasGroup>();
                    directorMenuGroup.alpha = 0; directorMenuGroup.blocksRaycasts = false; directorMenuGroup.interactable = false;
                }
            }
        }

        public void Toggle(bool value)
        {
            open = value;
            if (open)
            {
                var bench = RepairBenchV2Runtime.Current;
                var bridge = FindFirstObjectByType<RepairPropStationBridge>();
                // The computer stands where the column docks: only when the column tucks away is it always in reach.
                bool terminal = bench != null && bench.Props.Any(p => p.Kind == RepairBenchPropKind.Terminal) && bridge != null && bridge.WorkspaceVisible
                    && RepairPropWorkspaceLayout.AutoHide && !RepairPropWorkspaceLayout.Pinned;
                bool mainMenu = Application.CanStreamedLevelBeLoaded(TwoNightScenes.ClinicMenu);
                shopEntry.gameObject.SetActive(!terminal);
                ((RectTransform)menuEntry.transform).anchoredPosition = new Vector2(((RectTransform)menuEntry.transform).anchoredPosition.x, terminal ? -8 : -44);
                menu.sizeDelta = new Vector2(220, 44 + (terminal ? 0 : 36) + (mainMenu ? 36 : 0));
            }
            menu.gameObject.SetActive(open);
            if (open)
            {
                menu.SetAsLastSibling();
                if (menu.anchoredPosition == menuHome)   // not dragged elsewhere: it hangs from the tab
                    menu.anchoredPosition = menuHome = new Vector2(16, TabPlace() - TabHeight - 26);
            }
            // Open, the tab is the window's own lit title.
            iconImage.color = open ? RepairPropCyberStyle.Amber : RepairPropCyberStyle.Field;
            iconCode.color = open ? Color.black : RepairPropCyberStyle.Amber;
            iconName.color = open ? Color.black : RepairPropCyberStyle.Dim;
            foreach (var bar in iconBars) bar.color = iconCode.color;
        }

        float TabPlace()
        {
            foreach (var button in corner) if (button != null && button.gameObject.activeInHierarchy) return TabBelowButton;
            return TabTop;
        }

        /// <summary>The pointer is free for it: at the bench, or the player let the cursor go. Not merely for a customer's line.</summary>
        bool Reachable()
        {
            if (open || director == null || director.ConsoleOpen) return true;
            var rig = director.Robot != null && director.Robot.Flow != null ? director.Robot.Flow.Rig : null;
            var walker = rig != null ? rig.Walker : null;
            return walker == null || walker.CursorReleased || walker.LeaveSystemCursor;
        }

        // Slides in from the screen's edge and back out; it is clickable from the first frame.
        void Tab()
        {
            bool want = Reachable();
            if (want && iconIn <= 0)
            {
                float code = iconCode.preferredWidth;
                iconCode.rectTransform.anchoredPosition = new Vector2(36, 0);
                iconName.rectTransform.anchoredPosition = new Vector2(36 + code + 10, 0);
                iconRect.sizeDelta = new Vector2(36 + code + 10 + iconName.preferredWidth + 14, TabHeight);
            }
            iconIn = Mathf.Clamp01(iconIn + (want ? Time.unscaledDeltaTime / .22f : -Time.unscaledDeltaTime / .14f));
            if (want && iconIn <= 0) iconIn = .01f;
            float k = HudMotion.EaseOut(iconIn);
            iconRect.anchoredPosition = new Vector2(16 - 18 * (1 - k), TabPlace());
            iconGroup.alpha = k;
            iconGroup.blocksRaycasts = want;
        }

        Text TabText(string words, Font font, Color color)
        {
            var text = RepairPropCyberStyle.Caption(iconRect, words, font, 15, color, TextAnchor.MiddleLeft);
            var r = text.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, .5f); r.sizeDelta = new Vector2(20, 20);
            return text;
        }

        void OpenShop()
        {
            Toggle(false);
            if (shop != null) shop.Open();
        }

        static void Return(string path)
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            int index = SceneUtility.GetBuildIndexByScenePath(path);
            if (index >= 0) SceneManager.LoadScene(index);
            else Debug.LogWarning("[Launcher] " + path + " is not in the build; staying in the main clinic.");
#endif
        }

        void OpenMainMenu()
        {
            if (visitingMenu || director == null) return;
            Toggle(false);
            RememberOrigin();
            // Keep the repair session, its physical item and the street loaded for the return button.
            visitingMenu = true;
            playSpeed = Time.timeScale;
            playCursor = Cursor.lockState;
            playCursorVisible = Cursor.visible;
            Time.timeScale = 0;
            director.Station.Inspector.SetInputBlocked(this, true);
            menuWalker = director.Robot.Flow.Rig.Walker;
            menuCursorRequest = () => visitingMenu;
            menuWalker?.CursorRequests.Add(menuCursorRequest);
            PauseClinicInputs();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(TwoNightScenes.ClinicMenu, LoadSceneMode.Additive);
        }

        void RememberOrigin()
        {
            ReturnScenePath = director?.State?.clinicOrigin == ClinicOrigin.Berth04
                ? Berth04Playable.EntryScene : gameObject.scene.path;
        }

        void PauseClinicInputs()
        {
            // The menu owns pointer events. These clinic controls also poll the mouse or keyboard
            // directly, independently of uGUI. Street interactions already check walker.Aiming.
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var input in root.GetComponentsInChildren<MonoBehaviour>())
                    if (input != null && input.isActiveAndEnabled &&
                        (input is EventSystem || input is BaseInputModule || input is FirstOrderInput ||
                         input is BorderRepair.Dock.Unit07DockInput || input is RepairStationController ||
                         input is UnifiedClinicDirector || input is BorderRepair.Narrative.NarrativeHud ||
                         input is ClinicAssistantRuntime || input is ClinicDevKeysRuntime || input is ClinicCallRuntime ||
                         input is ClinicHelpRuntime || input is SurgeryPatientRuntime || input is SurgeryCloseupRuntime ||
                         input is RepairPropGesture || input is ClinicCleaningController))
                        pausedInputs.Add(input);
            foreach (var input in pausedInputs) input.enabled = false;
        }

        void ResumeOrder()
        {
            if (leavingMenu || !visitingMenu) return;
            leavingMenu = true;
            StartCoroutine(CloseMenu());
        }

        IEnumerator CloseMenu()
        {
            // Leave the pointer-up dispatch before removing its EventSystem.
            yield return null;
            yield return SceneManager.UnloadSceneAsync(TwoNightScenes.ClinicMenu);
            foreach (var input in pausedInputs)
                if (input != null) input.enabled = true;
            pausedInputs.Clear();
            RestoreClockAndCursor();
            leavingMenu = false;
            ReturnScenePath = null;
        }

        void RestoreClockAndCursor()
        {
            if (director != null && director.Station != null && director.Station.Inspector != null)
                director.Station.Inspector.SetInputBlocked(this, false);
            visitingMenu = false;
            if (menuWalker != null) menuWalker.CursorRequests.Remove(menuCursorRequest);
            Time.timeScale = playSpeed;
            Cursor.lockState = playCursor;
            Cursor.visible = playCursorVisible;
        }

        void Update()
        {
            if (visitingMenu) return;
            // Night 1 ends with "back to the main menu" on the robot director's end panel (built only once the robot
            // part of the night starts); its "continue" then returns here for night 2 instead of the main game's clinic.
            if (nightEnd == null && director != null && director.Robot != null && director.Robot.MenuButton != null)
            {
                nightEnd = director.Robot.MenuButton;
                nightEnd.onClick.AddListener(RememberOrigin);
            }
            // The launcher follows the director's HUD: shown while that HUD is (the trade phases), hidden in the shop.
            bool hud = directorMenu == null || directorMenu.gameObject.activeInHierarchy;
            bool show = hud && (shop == null || !shop.IsOpen);
            if (canvas.enabled != show) { canvas.enabled = show; if (!show) Toggle(false); }
            if (directorMenuGroup != null && directorMenuGroup.alpha > 0) directorMenuGroup.alpha = 0;
            if (show) Tab(); else iconIn = 0;
            if (!open) return;
            bool can = shop != null && shop.CanOpen && !Berth04Opening.Active;   // the opening keeps the parts terminal's window hidden
            shopEntry.interactable = can;
            shopNote.text = can ? "▶" : "暂不可用";
            if (open && global::BorderRepair.Controls.EscapeRouter.Pressed(global::BorderRepair.Controls.EscapeRouter.Layer.Menu)) Toggle(false);
        }

        Button Entry(RectTransform parent, string label, float y, Font font, UnityEngine.Events.UnityAction action)
        {
            var r = Rect(label, parent, 8, y, 204, 32);
            var img = r.gameObject.AddComponent<Image>();
            RepairPropCyberStyle.Framed(img, new Color(1f, .62f, .16f, .06f), RepairPropCyberStyle.AmberDim);
            var button = r.gameObject.AddComponent<Button>(); button.targetGraphic = img;
            var colors = button.colors; colors.highlightedColor = new Color(1.6f, 1.4f, 1.1f, 1); colors.disabledColor = new Color(.6f, .6f, .6f, .6f); button.colors = colors;
            button.onClick.AddListener(action);
            var text = RepairPropCyberStyle.Caption(r, label, font, 12, RepairPropCyberStyle.Ink, TextAnchor.MiddleLeft);
            var tr = text.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(16, 0); tr.offsetMax = Vector2.zero;
            return button;
        }

        static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Image Bar(RectTransform parent, float x, float y, float w, float h)
        {
            var r = Rect("Glyph", parent, x, y, w, h);
            var img = r.gameObject.AddComponent<Image>(); img.color = RepairPropCyberStyle.Amber; img.raycastTarget = false;
            return img;
        }

        void OnDestroy()
        {
            if (visitingMenu) RestoreClockAndCursor();
            if (Current == this) Current = null;
        }
    }
}
