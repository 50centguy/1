using System.Linq;
using BorderRepair.TwoNight;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BorderRepair.RepairProps
{
    /// <summary>
    /// Puts StartMenuView over the two-night menu. The menu keeps its own buttons, save rules and scene routing: here they
    /// are only moved, unseen, over the lines the view draws. Starting with a save on disk asks first (the menu's own
    /// confirm); the scene changes when the view has finished leaving. The plain menu stays if the picture is missing.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class StartMenu : MonoBehaviour
    {
        TwoNightMenu menu;
        StartMenuView view;
        GameObject confirm;
        Button quit;
        readonly Button[] languages = new Button[3];
        AudioSource audioSource;
        Vector2 lastPointer = new(-1, -1);
        GameLanguage shown;

        public StartMenuView View => view;
        public static StartMenu Current { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() => SceneManager.sceneLoaded -= OnSceneLoaded;

        // After the first scene: RepairPropLauncher's hook, which offers the B1 entry and the return button, has gone first.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Single);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != TwoNightScenes.Menu && scene.name != TwoNightScenes.ClinicMenu) return;
            if (!scene.isLoaded || UnityEngine.XR.XRSettings.isDeviceActive) return;
            var menu = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TwoNightMenu>()).FirstOrDefault();
            if (menu == null || menu.NewButton == null || menu.GetComponent<StartMenu>() != null) return;
            // The first player scene can already be loaded when the launcher attaches.
            if (mode == LoadSceneMode.Single) RepairPropLauncher.OfferBerthIfAvailable(menu);
            // only where a night starts in the B1, or over a live B1
            if (menu.ReturnButton == null && menu.NewButton.transform.parent.Find("EnterBerthClinic") == null) return;
            menu.gameObject.AddComponent<StartMenu>().Build(menu);
        }

        void Build(TwoNightMenu target)
        {
            Current = this;
            menu = target;
            menu.Refresh();
            shown = GameLocalization.Language;
            var panel = (RectTransform)menu.NewButton.transform.parent;
            var canvas = (RectTransform)panel.parent;
            confirm = menu.ConfirmYes.transform.parent.gameObject;

            var scaler = canvas.GetComponent<CanvasScaler>();
            Vector2 reference = scaler.referenceResolution;
            float match = scaler.matchWidthOrHeight;
            Rescale(scaler, new Vector2(1280, 720), .5f);

            var host = new GameObject("Start menu", typeof(RectTransform));
            host.transform.SetParent(canvas, false);
            host.transform.SetSiblingIndex(panel.GetSiblingIndex());
            Stretch((RectTransform)host.transform);
            Canvas.ForceUpdateCanvases();
            view = host.AddComponent<StartMenuView>();
            view.Build(menu.ReturnButton != null, ReadSave());
            if (!view.Ready)
            {
                Destroy(host);
                Rescale(scaler, reference, match);
                view = null;
                Destroy(this);
                return;
            }

            Unseen(panel);
            Unseen((RectTransform)confirm.transform);
            var berth = panel.Find("EnterBerthClinic");
            if (berth != null) { Over(berth, StartMenuView.Row.New); berth.SetAsFirstSibling(); }
            Over(menu.NewButton.transform, StartMenuView.Row.New);
            Over(menu.ContinueButton.transform, StartMenuView.Row.Continue);
            quit = panel.Find("Quit").GetComponent<Button>();
            Over(quit.transform, StartMenuView.Row.Quit);
            if (menu.ReturnButton != null) Over(menu.ReturnButton.transform, StartMenuView.Row.Return);
            menu.RestartButton.gameObject.SetActive(false);   // starting over is the first line now
            for (int i = 0; i < languages.Length; i++)
            {
                var found = panel.Find("Language" + (GameLanguage)i);
                if (found == null) continue;
                languages[i] = found.GetComponent<Button>();
                var row = view.RectOf(StartMenuView.Row.Language);
                var chip = view.LanguageRect(i);
                Place((RectTransform)found, new Vector2(0, .5f), new Vector2(StartMenuView.Left + chip.anchoredPosition.x, row.anchoredPosition.y), chip.sizeDelta);
            }
            Copy((RectTransform)menu.ConfirmYes.transform, view.YesRect);
            Copy((RectTransform)menu.ConfirmNo.transform, view.NoRect);
            foreach (var button in panel.GetComponentsInChildren<Button>(true).Concat(confirm.GetComponentsInChildren<Button>(true)))
                button.navigation = new Navigation { mode = Navigation.Mode.None };
            // the old labels are gone from sight; only the buttons may catch the pointer
            foreach (var text in panel.GetComponentsInChildren<Text>(true).Concat(confirm.GetComponentsInChildren<Text>(true))) text.raycastTarget = false;
            var sheet = panel.GetComponent<Image>();
            if (sheet != null) sheet.raycastTarget = false;

            Replace(menu.NewButton, Begin);
            if (berth != null) Replace(berth.GetComponent<Button>(), Begin);
            Replace(menu.ContinueButton, Resume);
            Replace(menu.ConfirmYes, StartOver);
            Replace(quit, Quit);

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.spatialBlend = 0; audioSource.ignoreListenerPause = true;
        }

        StartMenuView.Save ReadSave()
        {
            var read = menu.LastRead;
            if (read.status == SaveStatus.None) return new StartMenuView.Save { kind = StartMenuView.SaveKind.None };
            if (read.status != SaveStatus.Ok || read.state == null)
                return new StartMenuView.Save { kind = StartMenuView.SaveKind.Broken, message = GameLocalization.Display(read.message ?? "") };
            var s = read.state;
            string time = System.DateTime.TryParse(s.savedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at.ToLocalTime().ToString("MM-dd HH:mm") : "";
            return new StartMenuView.Save
            {
                kind = StartMenuView.SaveKind.Ok, phase = s.phase, privateRepair = s.privateRepair,
                order = s.unit07WorkOrderId, time = time, cash = s.Cash, rent = s.rent, due = s.rentDueNight, shortfall = s.RentShortfall,
            };
        }

        // ---- what the lines do ----------------------------------------------------------------------------------

        void Begin()
        {
            if (view.Leaving) return;
            if (menu.LastRead.status != SaveStatus.None) { menu.AskRestart(); return; }
            Leave(StartMenuView.Exit.Night, menu.NewGame);
        }

        void StartOver()
        {
            if (view.Leaving) return;
            confirm.SetActive(false);
            TwoNightSave.Delete();
            Leave(StartMenuView.Exit.Night, menu.NewGame);
        }

        void Resume()
        {
            if (view.Leaving) return;
            Leave(StartMenuView.Exit.Door, () =>
            {
                string before = menu.StatusText.text;
                menu.Continue();
                string why = menu.StatusText.text;
                if (why == before) return;
                // it said why not instead of leaving
                var save = ReadSave();
                if (save.kind == StartMenuView.SaveKind.Ok) save = new StartMenuView.Save { kind = StartMenuView.SaveKind.Broken, message = GameLocalization.Display(why) };
                view.Stay();
                view.SetSave(save);
            });
        }

        void Quit()
        {
            if (view.Leaving) return;
            view.Leave(StartMenuView.Exit.Off, () => { Application.Quit(); if (Application.isEditor) view.Stay(); });
        }

        void Leave(StartMenuView.Exit exit, System.Action done)
        {
            Play(exit == StartMenuView.Exit.Night ? OpticBootSounds.Fault : OpticBootSounds.Locked, .5f);
            view.Leave(exit, done);
        }

        void Press(StartMenuView.Row row)
        {
            switch (row)
            {
                case StartMenuView.Row.Return: menu.ReturnButton.onClick.Invoke(); break;
                case StartMenuView.Row.New: menu.NewButton.onClick.Invoke(); break;
                case StartMenuView.Row.Continue: if (menu.ContinueButton.interactable) menu.ContinueButton.onClick.Invoke(); break;
                case StartMenuView.Row.Language: Language(1); break;
                default: quit.onClick.Invoke(); break;
            }
        }

        void Language(int step)
        {
            var button = languages[((int)GameLocalization.Language + step + languages.Length) % languages.Length];
            if (button != null) button.onClick.Invoke();
        }

        // ---- every frame ----------------------------------------------------------------------------------------

        void Update()
        {
            if (view == null) return;
            if (!view.Leaving) { Pointer(); Keys(); }
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null && events.currentSelectedGameObject.transform.IsChildOf(transform))
                events.SetSelectedGameObject(null);   // Enter belongs to Keys
        }

        void LateUpdate()
        {
            if (view == null) return;
            if (view.Confirming != confirm.activeSelf) { view.ShowConfirm(confirm.activeSelf); Play(OpticBootSounds.Tick, .35f); }
            if (shown != GameLocalization.Language)
            {
                shown = GameLocalization.Language;
                view.SetSave(ReadSave());
                Play(OpticBootSounds.Tick, .35f);
            }
            view.Advance(Mathf.Min(Time.unscaledDeltaTime, .05f));
        }

        void Pointer()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 at = mouse.position.ReadValue();
            if (Screen.width > 0 && Screen.height > 0)
                view.Look(new Vector2(at.x / Screen.width * 2 - 1, at.y / Screen.height * 2 - 1));
            if ((at - lastPointer).sqrMagnitude < 1) return;   // the keyboard keeps its choice while the mouse lies still
            bool first = lastPointer.x < 0;
            lastPointer = at;
            if (first) return;
            if (view.Confirming)
            {
                if (Inside(view.YesRect, at)) Chosen(view.SelectConfirm(true));
                else if (Inside(view.NoRect, at)) Chosen(view.SelectConfirm(false));
                return;
            }
            foreach (var row in view.Rows)
                if (Inside(view.RectOf(row), at)) { Chosen(view.Select(row)); return; }
        }

        void Keys()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            bool enter = keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame;
            bool left = keys.leftArrowKey.wasPressedThisFrame || keys.aKey.wasPressedThisFrame, right = keys.rightArrowKey.wasPressedThisFrame || keys.dKey.wasPressedThisFrame;
            if (view.Confirming)
            {
                if (left) Chosen(view.SelectConfirm(true));
                if (right) Chosen(view.SelectConfirm(false));
                if (enter) (view.ConfirmYes ? menu.ConfirmYes : menu.ConfirmNo).onClick.Invoke();
                else if (keys.escapeKey.wasPressedThisFrame) menu.ConfirmNo.onClick.Invoke();
                return;
            }
            int step = keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame ? 1 : keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame ? -1 : 0;
            if (step != 0)
            {
                var rows = view.Rows.Where(view.Enabled).ToArray();
                int i = System.Array.IndexOf(rows, view.Selected);
                Chosen(view.Select(rows[(i + step + rows.Length) % rows.Length]));
            }
            if (view.Selected == StartMenuView.Row.Language && (left || right)) Language(right ? 1 : -1);
            if (enter) Press(view.Selected);
        }

        void Chosen(bool changed) { if (changed) Play(OpticBootSounds.Tick, .22f); }
        void Play(AudioClip clip, float volume) { if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume); }
        static bool Inside(RectTransform rect, Vector2 screen) => rect != null && rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, screen, null);

        // ---- small parts ----------------------------------------------------------------------------------------

        static void Rescale(CanvasScaler scaler, Vector2 reference, float match)
        {
            scaler.referenceResolution = reference; scaler.matchWidthOrHeight = match;
            scaler.enabled = false; scaler.enabled = true;   // now, not next frame: the first click may already be on its way
        }

        static void Unseen(RectTransform panel)
        {
            Stretch(panel);
            if (!panel.TryGetComponent<CanvasGroup>(out var group)) group = panel.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, .5f);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        void Over(Transform button, StartMenuView.Row row)
        {
            var line = view.RectOf(row);
            Place((RectTransform)button, new Vector2(0, .5f), new Vector2(StartMenuView.Left, line.anchoredPosition.y), line.sizeDelta);
        }

        // the confirm's buttons sit in a box in the middle of the screen
        static void Copy(RectTransform button, RectTransform chip)
        {
            var box = (RectTransform)chip.parent;
            float y = box.anchoredPosition.y - box.sizeDelta.y * .5f + chip.anchoredPosition.y + chip.sizeDelta.y * .5f;
            Place(button, new Vector2(.5f, .5f), new Vector2(box.anchoredPosition.x + chip.anchoredPosition.x, y), chip.sizeDelta);
        }

        static void Place(RectTransform r, Vector2 anchor, Vector2 at, Vector2 size)
        {
            r.anchorMin = r.anchorMax = r.pivot = anchor; r.anchoredPosition = at; r.sizeDelta = size;
        }

        static void Replace(Button button, UnityEngine.Events.UnityAction action)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(action);
        }
    }
}
