using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.FirstOrder;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.UI.Tests
{
    public sealed class RepairPropShopSceneTests
    {
        Scene loaded;
        TwoNightState previous;
        UnifiedClinicDirector clinic;
        RepairPropEconomyController shop;
        RepairPropShopPanel panel;
        Mouse mouse;
        Action cleanupMouse;
        CursorLockMode cursor;
        bool cursorVisible;
#if UNITY_EDITOR
        UiTestGameView gameView;
#endif
        [UnitySetUp] public IEnumerator Setup()
        {
            previous = TwoNightRun.Current; cursor = Cursor.lockState; cursorVisible = Cursor.visible;
            TwoNightRun.Clear();
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(RepairPropEconomyController.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Authored editor scene required."); yield break;
#endif
            loaded = SceneManager.GetSceneByPath(RepairPropEconomyController.ScenePath);
            yield return Until(() => {
                clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
                shop = Object.FindFirstObjectByType<RepairPropEconomyController>();
                return clinic != null && clinic.Initialized && shop != null;
            });
            clinic.Robot.Flow.Rig.Walker.LeaveSystemCursor = true;
            mouse = FirstOrderAcceptanceDriver.CreateVirtualMouse(out cleanupMouse);
            panel = shop.GetComponent<RepairPropShopPanel>();
            Assert.That(panel, Is.Not.Null);
            yield return null;
        }
        [UnityTearDown] public IEnumerator Teardown()
        {
            if (shop != null) shop.Close();
            if (loaded.IsValid() && loaded.isLoaded)
            {
                var cleanup = SceneManager.CreateScene("ShopCleanup_" + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(cleanup); yield return SceneManager.UnloadSceneAsync(loaded);
            }
#if UNITY_EDITOR
            gameView?.Dispose(); gameView = null;
#endif
            cleanupMouse?.Invoke(); cleanupMouse = null;
            TwoNightRun.Set(previous); Cursor.lockState = cursor; Cursor.visible = cursorVisible;
        }
        [UnityTest] public IEnumerator RealMouseCartCheckoutAndCloseRestoreRepairOwnership()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True);
            yield return null;
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            yield return null;
            var flow = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropFlow>();
            var bridge = flow.GetComponent<RepairPropStationBridge>();
            Assert.That(flow.CommandPolicy, Is.Not.Null);
            Assert.That(ClinicSupplies.Available(shop.State, "rx-rf"), Is.Zero);
            Assert.That(bridge.CanInteract, Is.True);
            yield return new WaitForSeconds(1.1f);
            string replacement = flow.Definition.FindCommand("module.install.new").target;
            var stockedVisual = bridge.BenchPresentation.ParkedVisual(replacement);
            Assert.That(stockedVisual.gameObject.activeInHierarchy, Is.False, "No free replacement should appear on the desk.");
            // The shop is a program on a physical screen, opened from the system launcher's menu.
            clinic.Station.SelectTool(BorderRepair.Data.RepairActionType.RemoveFastener);
            Assert.That(RepairPropLauncher.Current, Is.Not.Null);
            yield return Click(RepairPropLauncher.Current.IconButton);
            Assert.That(RepairPropLauncher.Current.MenuOpen, Is.True);
            // At the bench the parts are ordered at the bench computer, and the system menu has no shop entry.
            if (panel.OpenButton.gameObject.activeInHierarchy) yield return Click(panel.OpenButton);
            else
            {
                RepairPropLauncher.Current.Toggle(false);
                System.Linq.Enumerable.First(RepairBenchV2Runtime.Current.Props, p => p.Kind == RepairBenchPropKind.Terminal).Activate(bridge);
                yield return null;
            }
            Assert.That(shop.IsOpen, Is.True);
            Assert.That(clinic.Station.BenchMode, Is.EqualTo(BenchInputMode.Shop));
            Assert.That(clinic.Station.CleaningActive, Is.False);
            clinic.Station.ReleaseBench(this);
            Assert.That(clinic.Station.BenchMode, Is.EqualTo(BenchInputMode.Shop));
            yield return Until(() => panel.DeviceReady);
            Assert.That(panel.OnScreen, Is.True, "The program runs on the screen at the bench.");
            Assert.That(clinic.Station.Inspector.InteractionEnabled, Is.False);
            clinic.Station.SelectTool(null);
            Assert.That(clinic.Station.ActiveTool, Is.EqualTo(BorderRepair.Data.RepairActionType.RemoveFastener));
            Assert.That(bridge.CanInteract, Is.False);
            int idle = panel.DataRefreshCount;
            for (int i = 0; i < 30; i++) yield return null;
            Assert.That(panel.DataRefreshCount, Is.EqualTo(idle), "An idle shop must not refresh its business UI.");
            yield return Click(panel.QuantityButton("rx-rf", true));
            Assert.That(shop.Cart["rx-rf"], Is.EqualTo(1));
            Assert.That(panel.DataRefreshCount, Is.EqualTo(idle + 1));
            Assert.That(HasLabel("采购合计 28　→　采购后余额 472"), Is.True);
            yield return Click(panel.PurchaseButton);
            Assert.That(shop.State.Cash, Is.EqualTo(472));
            Assert.That(ClinicSupplies.Available(shop.State, "rx-rf"), Is.EqualTo(1));
            Assert.That(panel.DataRefreshCount, Is.EqualTo(idle + 2), "One checkout refreshes balance, stock and receipt together.");
            Assert.That(HasLabel("472") && HasLabel("AVL 01  INS 00\nOUT 00"), Is.True);
            Assert.That(panel.PurchaseButton.interactable, Is.False);
            yield return null;
            Assert.That(stockedVisual.gameObject.activeInHierarchy, Is.True, "The purchased part must become pickable on the real desk.");
            yield return Click(panel.PurchaseButton);
            Assert.That(shop.State.Cash, Is.EqualTo(472));
            var pointer = new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, -4) };
            ExecuteEvents.Execute(panel.Scroll.gameObject, pointer, ExecuteEvents.scrollHandler);
            Assert.That(clinic.Station.Inspector.InteractionEnabled, Is.False);
            clinic.Station.Inspector.SetInputBlocked(this, true);
            yield return Click(panel.Window.Find("×").GetComponent<Button>());
            Assert.That(shop.IsOpen, Is.False);
            Assert.That(clinic.Station.CleaningActive, Is.False);
            Assert.That(clinic.Station.Inspector.InteractionEnabled, Is.False, "Closing the shop must preserve another modal's input block.");
            clinic.Station.Inspector.SetInputBlocked(this, false);
            Assert.That(clinic.Station.ActiveTool, Is.EqualTo(BorderRepair.Data.RepairActionType.RemoveFastener));
            Assert.That(clinic.Station.Inspector.InteractionEnabled, Is.True);
            Assert.That(bridge.CanInteract, Is.True);
            Assert.That(shop.State.transactions.Count, Is.EqualTo(1));
        }
        bool HasLabel(string value) => panel.Window.GetComponentsInChildren<Text>().Any(label => label.text == value);

        [UnityTest] public IEnumerator OpenShopTracksExternalStockLedgerAndOrderChanges()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True);
            yield return null;
            clinic.Counter.DismissDialogue();
            Assert.That(clinic.PlaceOnBench(), Is.True);
            yield return null;
            Assert.That(shop.Open(), Is.True);
            yield return Until(() => panel.DeviceReady);
            shop.SetQuantity("rx-rf", 1);
            Assert.That(shop.Purchase(), Is.True);
            panel.ShowTab(1);
            yield return null;
            var state = shop.State;
            var trade = state.ActiveTrade;
            var refund = panel.Scroll.content.Find("rx-rf/退回 1 件").GetComponent<Button>();
            Assert.That(refund.interactable, Is.True);
            Assert.That(ClinicSupplies.Reserve(state, trade.caseId, "rx-rf", out _), Is.True);
            yield return null;
            Assert.That(HasLabel("AVL 00  INS 01\nOUT 00"), Is.True);
            Assert.That(refund.interactable, Is.False);

            Assert.That(ClinicSupplies.Release(state, trade.caseId), Is.True);
            yield return null;
            Assert.That(refund.interactable, Is.True);
            Assert.That(ClinicSupplies.Reserve(state, trade.caseId, "rx-rf", out _), Is.True);
            yield return null;
            ClinicSupplies.Deliver(state, trade.caseId);
            yield return null;
            Assert.That(HasLabel("AVL 00  INS 00\nOUT 01"), Is.True, "Delivery changes the allocation in place.");

            trade.income += 10;
            yield return null;
            var product = ClinicSupplies.Find("rx-rf");
            string expected = "本单兼容：" + product.Name + "　配件 " + product.Price + " / 维修费 " + trade.income +
                " / 预计毛利 " + (trade.income - product.Price);
            Assert.That(HasLabel(expected), Is.True);
            shop.SetQuantity("rx-rf", 1);
            Assert.That(shop.Purchase(), Is.True);
            yield return Click(refund);
            Assert.That(shop.State.supplies.receipts.Last().refund, Is.True);
            Assert.That(refund.interactable, Is.False);
            panel.ShowTab(2);
            Assert.That(HasLabel(state.transactions[0].label), Is.True);
            Assert.That(TwoNightRun.Post(state, "shop-test-fee", 10, "工单补款", state.night), Is.True);
            yield return null;
            Assert.That(HasLabel("工单补款") && HasLabel("482"), Is.True);

            shop.Close();
            int closed = panel.DataRefreshCount;
            Assert.That(TwoNightRun.Post(state, "shop-test-fee-2", 5, "工单尾款", state.night), Is.True);
            yield return null;
            Assert.That(panel.DataRefreshCount, Is.EqualTo(closed));
            Assert.That(shop.Open(), Is.True);
            yield return Until(() => panel.DeviceReady);
            Assert.That(HasLabel("工单尾款") && HasLabel("487"), Is.True);
        }

        [UnityTest] public IEnumerator DestroyedOrderReturnsOnlyItsUnconsumedAllocation()
        {
            Assert.That(clinic.Interact(ClinicTradeAction.Receive), Is.True); yield return null;
            clinic.Counter.DismissDialogue(); Assert.That(clinic.PlaceOnBench(), Is.True); yield return null;
            var flow = clinic.Station.Inspector.CurrentItem.GetComponent<RepairPropFlow>();
            shop.Open(); shop.SetQuantity("rx-rf", 1); Assert.That(shop.Purchase(), Is.True); shop.Close();
            Assert.That(ClinicSupplies.Reserve(shop.State, flow.Definition.repairCase.caseId, "rx-rf", out _), Is.True);
            Object.Destroy(flow.gameObject); yield return null;
            Assert.That(ClinicSupplies.Available(shop.State, "rx-rf"), Is.EqualTo(1));
            Assert.That(shop.State.Cash, Is.EqualTo(472));
        }
        [UnityTest] public IEnumerator ProcurementScreensFitAndRenderAtThreeRealGameViewSizes()
        {
            Assert.That(shop.Open(), Is.True);
            shop.SetQuantity("rx-rf", 1); shop.SetQuantity("mc-interface", 1);
            yield return Until(() => panel.DeviceReady);
#if UNITY_EDITOR
            string gameViewFolder = Environment.GetEnvironmentVariable("BORDER_REPAIR_SHOP_GAMEVIEW_SHOTS");
            if (string.IsNullOrWhiteSpace(gameViewFolder)) gameViewFolder = RepairPropWorkspaceCapture.Folder;
#endif
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(1024, 768) })
            {
#if UNITY_EDITOR
                if (gameView == null) gameView = new UiTestGameView();
                gameView.Set(size.x, size.y);
#endif
                for (int i = 0; i < 8; i++) yield return null;
                Assert.That(new Vector2Int(Screen.width, Screen.height), Is.EqualTo(size));
                foreach (int tab in new[] { 0, 1, 2 })
                {
                    panel.ShowTab(tab);
                    yield return null; // BuildRows destroys the previous page at the end of the frame.
                    Canvas.ForceUpdateCanvases();
                    var labels = panel.Scroll.content.GetComponentsInChildren<Text>();
                    var names = tab == 2 ? new[] { "开业资金" } : ClinicSupplies.Products.Select(p => p.Name).ToArray();
                    var probes = names.Select(name => labels.Single(label => label.text == name)).ToArray();
                    var boots = panel.Window.GetComponentsInChildren<HudBoot>();
                    var typing = panel.Window.GetComponentsInChildren<HudTypeOn>();
                    float deadline = Time.realtimeSinceStartup + 20f;
                    bool Ready() => panel.DeviceReady && panel.Window.gameObject.activeInHierarchy &&
                        boots.All(b => !b.Playing) && typing.All(t => !t.Animating) &&
                        probes.All(label => label.font != null && label.mainTexture != null &&
                            label.cachedTextGenerator.vertexCount >= 4 && !label.canvasRenderer.cull &&
                            label.canvasRenderer.GetInheritedAlpha() > .9f);
                    while (!Ready() && Time.realtimeSinceStartup < deadline) yield return null;
                    // Keep the actual frame for diagnosis even if a label remains culled or has no font geometry.
#if UNITY_EDITOR
                    if (!string.IsNullOrWhiteSpace(gameViewFolder))
                        yield return CaptureShopGameView(gameViewFolder, tab, size, probes);
#endif
                    Assert.That(Ready(), Is.True, $"Tab {tab} at {size}: device, animation or product text did not settle.");
                    var corners = new Vector3[4]; panel.Window.GetWorldCorners(corners);
                    var view = panel.DeviceCamera;
                    if (view != null) for (int i = 0; i < 4; i++) corners[i] = view.WorldToScreenPoint(corners[i]);
                    Assert.That(corners.All(c => c.x >= 0 && c.x <= Screen.width && c.y >= 0 && c.y <= Screen.height), Is.True);
                    foreach (var text in panel.Window.GetComponentsInChildren<Text>())
                    {
                        if (string.IsNullOrEmpty(text.text)) continue;
                        Assert.That(text.preferredHeight, Is.LessThanOrEqualTo(text.rectTransform.rect.height + 2), text.text + " clips vertically");
                    }
                    if (RepairPropWorkspaceCapture.Enabled)
                    {
                        var camera = panel.DeviceCamera != null ? panel.DeviceCamera : Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).First(c => c.isActiveAndEnabled);
                        RepairPropWorkspaceCapture.Capture(camera, "shop-tab-" + tab, size, Array.Empty<Renderer>(), Array.Empty<Transform>());
                    }
                }
            }
        }
#if UNITY_EDITOR
        IEnumerator CaptureShopGameView(string folder, int tab, Vector2Int size, Text[] labels)
        {
            string path = Path.Combine(folder, $"shop-gameview-tab-{tab}-{size.x}x{size.y}.png");
            yield return gameView.Capture(path);
            Texture2D image = null;
            try
            {
                image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True, path);
                Assert.That(new Vector2Int(image.width, image.height), Is.EqualTo(size), path);
                foreach (var label in labels) AssertLabelInk(image, label, path);
                TestContext.WriteLine("Game view with visible labels: " + path);
            }
            finally
            {
                if (image != null) Object.Destroy(image);
            }
        }

        static void AssertLabelInk(Texture2D image, Text label, string path)
        {
            // The product-name and opening-balance labels each sit alone on a dark, borderless rectangle.
            // Look for multiple stroke edges on two scanlines inside it. A blank row or a single outline fails.
            var canvas = label.canvas.rootCanvas;
            var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            label.rectTransform.GetWorldCorners(corners);
            var points = corners.Select(c => RectTransformUtility.WorldToScreenPoint(eye, c)).ToArray();
            int left = Mathf.Max(0, Mathf.CeilToInt(points.Min(p => p.x)) + 1);
            int bottom = Mathf.Max(0, Mathf.CeilToInt(points.Min(p => p.y)) + 1);
            int width = Mathf.Min(image.width, Mathf.FloorToInt(points.Max(p => p.x)) - 1) - left;
            int height = Mathf.Min(image.height, Mathf.FloorToInt(points.Max(p => p.y)) - 1) - bottom;
            string location = $"{label.text} ({left},{bottom} {width}x{height}) in {path}";
            Assert.That(width > 1 && height > 1, Is.True, "Label outside screenshot: " + location);
            var pixels = image.GetPixels(left, bottom, width, height);
            int lines = 0;
            for (int y = 0; y < height; y++)
            {
                int edges = 0;
                for (int x = 1; x < width; x++)
                {
                    int i = y * width + x;
                    if (Mathf.Abs(pixels[i].r - pixels[i - 1].r) > .10f) edges++;
                }
                if (edges >= 4 && ++lines >= 2) return;
            }
            Assert.Fail("No visible lettering in Game view: " + location);
        }

#endif

        IEnumerator Click(Button button)
        {
            Assert.That(button, Is.Not.Null); Canvas.ForceUpdateCanvases();
            var r = (RectTransform)button.transform;
            var root = button.GetComponentInParent<Canvas>().rootCanvas;
            var eye = root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
            Vector2 position = RectTransformUtility.WorldToScreenPoint(eye, r.TransformPoint(r.rect.center));
            var down = new MouseState { position = position }.WithButton(MouseButton.Left, true);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }); yield return null;
            InputSystem.QueueStateEvent(mouse, down); yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }); yield return null; yield return null;
        }
        static IEnumerator Until(Func<bool> ready)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ready(), Is.True);
        }
    }
}
