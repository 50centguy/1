#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using BorderRepair.TwoNight;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.Tests
{
    // Each repair item on the B1 bench gets its own surface character, and its parts their own materials.
    // Captures land in EXTERIOR_OUT/ItemFinish: <kind>-before.png (authored materials) and <kind>-after.png.
    public sealed class B1ItemFinishCapture
    {
        readonly Berth04PlayableTests scene = new Berth04PlayableTests();

        [UnitySetUp] public IEnumerator SetUp() { yield return scene.SetUp(); }
        [UnityTearDown] public IEnumerator TearDown() { yield return scene.TearDown(); }

        [UnityTest, Timeout(240000)]
        public IEnumerator EveryItemHasItsOwnFinishOnTheBench()
        {
            var clinic = Object.FindFirstObjectByType<UnifiedClinicDirector>();
            Assert.IsTrue(clinic.Interact(ClinicTradeAction.Receive), clinic.LastMessage);
            clinic.Counter.DismissDialogue();
            Assert.IsTrue(clinic.PlaceOnBench(), "on bench");
            var receiver = clinic.Station.Inspector.CurrentItem;
            var bridge = receiver.GetComponent<RepairPropStationBridge>();
            float until = Time.realtimeSinceStartup + 15;
            while (!bridge.CanInteract) { Assert.Less(Time.realtimeSinceStartup, until); yield return null; }
            for (int i = 0; i < 20; i++) yield return null;
            var folder = Path.Combine(Environment.GetEnvironmentVariable("EXTERIOR_OUT") ?? "Temp", "ItemFinish");
            Directory.CreateDirectory(folder);

            var workshop = Object.FindFirstObjectByType<B1CornerWorkshop>();
            Assert.That(workshop.TunedBenchLights, Is.GreaterThanOrEqualTo(3), "the bench has one key and quieter pools");
            Assert.That(workshop.ItemKey, Is.Not.Null, "a narrow key light on the item's seat");
            var finish = receiver.GetComponent<RepairPropItemFinish>();
            Assert.That(finish, Is.Not.Null, "the bench gives the receiver its finish");
            Assert.That(finish.Finished, Is.GreaterThan(10));
            foreach (var r in receiver.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.shader.name == "BorderRepair/DirtSurface")
                        Assert.That(m.GetFloat("_Roughness"), Is.GreaterThan(.3f), r.name + " is no longer mirror-smooth");
            for (float deskUntil = Time.realtimeSinceStartup + 15f, last = -1; Time.realtimeSinceStartup < deskUntil; )
            {
                int now = workshop.DeskFinished;
                if (now == last && now > 0) break;
                last = now;
                yield return new WaitForSecondsRealtime(1.2f);
            }
            Assert.That(workshop.DeskFinished, Is.GreaterThan(15), "desk dressing has its own surface detail");
            Shoot(clinic, Path.Combine(folder, "Receiver-after.png"));
            foreach (var surface in receiver.GetComponentsInChildren<BorderRepair.Cleaning.CleanableSurface>()) if (surface.Ready) surface.CleanAll();
            foreach (var water in receiver.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("RX_Waterline_"))) water.enabled = false;
            yield return null;
            Shoot(clinic, Path.Combine(folder, "Receiver-cleaned.png"));

            // The other three items, seated where the receiver sits, under the same bench light.
            var hidden = receiver.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var seat = Bounds(null, null, hidden);
            Hide(receiver, true);
            foreach (var kind in new[] { RepairPropKind.Cartridge, RepairPropKind.Power, RepairPropKind.Omamori })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/RepairProps/Prefabs/" + kind + ".prefab");
                Assert.That(prefab, Is.Not.Null, kind.ToString());
                var item = Object.Instantiate(prefab, receiver.transform.parent, false);
                foreach (var behaviour in item.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(behaviour is BorderRepair.Cleaning.CleanableSurface)) behaviour.enabled = false;
                item.transform.localRotation = Quaternion.identity;
                item.transform.localScale = receiver.transform.localScale;
                yield return null;
                var bounds = Bounds(null, item);
                item.transform.localScale *= Mathf.Clamp(seat.size.y / Mathf.Max(.01f, bounds.size.y), .5f, 3f);
                yield return null;
                bounds = Bounds(null, item);
                item.transform.position += new Vector3(seat.center.x - bounds.center.x, seat.min.y - bounds.min.y, seat.center.z - bounds.center.z);
                yield return null;
                Shoot(clinic, Path.Combine(folder, kind + "-before.png"));
                var dressed = RepairPropItemFinish.Apply(item, kind);
                Assert.That(dressed.Finished, Is.GreaterThan(3), kind.ToString());
                yield return null;
                Shoot(clinic, Path.Combine(folder, kind + "-after.png"));
                Object.Destroy(item);
                yield return null;
            }
            Hide(receiver, false);
        }

        // The bench keeps re-enabling parts of the receiver (parked proxies, overlays): keep all of it out of the frame.
        static void Hide(GameObject receiver, bool hide)
        {
            foreach (var r in receiver.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hide;
            foreach (var proxy in Object.FindObjectsByType<RepairPropParkedPart>(FindObjectsSortMode.None))
                foreach (var r in proxy.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hide;
        }

        static Bounds Bounds(GameObject unused, GameObject item, Renderer[] renderers = null)
        {
            var list = renderers ?? item.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            var b = list[0].bounds;
            foreach (var r in list) b.Encapsulate(r.bounds);
            return b;
        }

        static void Shoot(UnifiedClinicDirector clinic, string path)
        {
            var cam = clinic.Station.Inspector.ViewCamera;
            var rt = new RenderTexture(1280, 720, 24);
            var mask = cam.cullingMask;
            cam.cullingMask &= ~(1 << 5);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            cam.cullingMask = mask;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
        }
    }
}
#endif
