using UnityEngine;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // The authored waiting wall and the two devices on the district sill arrive in separate additive scenes.
    internal static class B1WaitingRoomEquipment
    {
        const string Folder = "B1WaitingRoom/";
        const string Waiting = "货架与布景/Customer side - entrance and waiting chairs";
        const string Window = "09 Interior pass - B1 clinic/Street window - right of the gate/Under the window - low cabinets";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        static void Install(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.InteriorArtScene && scene.path != Berth04Playable.DistrictScene) return;
            var finish = Resources.Load<Material>(Folder + "EquipmentFinish");
            if (!finish) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (scene.path == Berth04Playable.InteriorArtScene)
                {
                    var waiting = root.transform.Find(Waiting);
                    if (!waiting) continue;
                    FitDispenser(waiting.Find("Water dispenser"), finish);
                    var wall = waiting.Find("Walls - notices and clock");
                    if (!wall) continue;
                    FitClock(wall, finish);
                    SetPrint(wall, "Notice board", "NightIntakePrint");
                    SetPrint(wall, "Care poster", "WinterCarePrint");
                }
                else if (root.name == "District - moved to meet the clinic door")
                {
                    FitTerminal(root.transform.Find("B1 cyber (generated)/CRT - port notice channel, on the sill cabinet"), finish);
                    var sill = root.transform.Find(Window);
                    var sillFinish = Resources.Load<Material>(Folder + "SillFinish");
                    if (sill && sillFinish)
                    {
                        FitCabinet(sill, sillFinish);
                        FitPlant(sill, sillFinish);
                        FitTuner(root.transform, sill, sillFinish);
                    }
                }
            }
        }

        static void FitDispenser(Transform water, Material finish)
        {
            if (!water || water.Find("FilterDispenser")) return;
            var body = RendererAt(water, "Body");
            var tap = RendererAt(water, "Tap cold");
            var bottle = RendererAt(water, "Bottle");
            var indicator = Resources.Load<Mesh>(Folder + "FilterIndicator");
            if (!body || !tap || !bottle || !indicator) return;
            // Taps and cups keep their exact geometry: B1Fiddle has already cached the spout from the cold tap bounds.
            var hotTap = RendererAt(water, "Tap hot");
            if (!hotTap) return;
            var front = Vector3.ProjectOnPlane((tap.bounds.center + hotTap.bounds.center) * .5f - body.bounds.center, Vector3.up);
            if (front.sqrMagnitude < .0001f) return;
            var rotation = Quaternion.LookRotation(front, Vector3.up);
            var floor = new Vector3(body.bounds.center.x, body.bounds.min.y, body.bounds.center.z);
            var shell = AddModel(water, "FilterDispenser", floor, rotation, finish, body);
            if (!shell) return;
            // The filter's sight glass follows the existing gurgle animation of the internal reservoir.
            var sight = floor + rotation * new Vector3(-.102f, .313f, .17f);
            PlaceMesh(bottle.transform, indicator, sight, rotation, finish, bottle);
            body.enabled = false;
            bottle.enabled = false;
            hotTap.enabled = false;
            Hide(water, "Drip tray");
            FitColliderTop(water.Find("Solid - Water dispenser"), shell.bounds.max.y);
            FitColliderTop(water.Find("Fiddle - WaterDispenser (Tap cold)"), shell.bounds.max.y + .02f);
        }

        static void FitClock(Transform wall, Material finish)
        {
            if (wall.Find("ShiftClock")) return;
            var face = RendererAt(wall, "Clock face");
            if (!face || !AddModel(wall, "ShiftClock", face.bounds.center, Quaternion.LookRotation(-face.transform.forward, face.transform.up), finish, face)) return;
            face.enabled = false;
            Hide(wall, "Clock body");
        }

        static void FitTerminal(Transform tv, Material finish)
        {
            if (!tv || tv.Find("PortTerminal")) return;
            var casing = RendererAt(tv, "Casing");
            var screen = RendererAt(tv, "Screen - 北坂港務局 告知");
            if (!casing || !screen) return;
            var p = casing.bounds.center;
            p.y = casing.bounds.min.y;
            var rotation = Quaternion.LookRotation(-screen.transform.forward, screen.transform.up);
            var old = tv.GetComponentsInChildren<Renderer>();
            if (!AddModel(tv, "PortTerminal", p, rotation, finish, casing)) return;
            foreach (var renderer in old) renderer.enabled = false;
        }

        static void FitCabinet(Transform sill, Material finish)
        {
            if (sill.Find("SillCabinet")) return;
            var top = RendererAt(sill, "Worktop");
            if (!top) return;
            var frame = top.transform;
            var mesh = Resources.Load<Mesh>(Folder + "SillCabinet");
            if (!mesh) return;
            // LowCabinets places its 30 mm top at its midpoint. Use that authored frame even in a statically batched player.
            var floor = frame.TransformPoint(Vector3.up * (.015f - .89f));
            var cabinet = PlaceMesh(sill, mesh, floor, frame.rotation, finish, top);
            cabinet.transform.localScale = Vector3.Scale(cabinet.transform.localScale, frame.lossyScale);
            foreach (Transform part in sill)
            {
                switch (part.name)
                {
                    case "Cabinet":
                    case "Cabinet door split":
                    case "Cabinet handle":
                    case "Kick plate":
                    case "Worktop":
                        if (part.TryGetComponent<Renderer>(out var original)) original.enabled = false;
                        break;
                }
            }
        }

        static void FitPlant(Transform sill, Material finish)
        {
            if (sill.Find("SillCactus")) return;
            var pot = RendererAt(sill, "Tin planter");
            var plant = RendererAt(sill, "Cactus");
            if (!pot || !plant) return;
            var foot = pot.bounds.center;
            foot.y = pot.bounds.min.y;
            if (!AddModel(sill, "SillCactus", foot, sill.rotation, finish, pot)) return;
            pot.enabled = false;
            plant.enabled = false;
        }

        static void FitTuner(Transform district, Transform sill, Material finish)
        {
            var radio = sill.Find("Radio - transistor, on the sill cabinet");
            if (!radio || radio.Find("PortTuner")) return;
            var body = RendererAt(radio, "Body");
            var dial = RendererAt(radio, "Dial");
            if (!body || !dial) return;
            var p = body.bounds.center;
            p.y = body.bounds.min.y;
            var old = radio.GetComponentsInChildren<Renderer>();
            var tuner = AddModel(radio, "PortTuner", p, body.transform.rotation, finish, body);
            if (!tuner) return;
            // This strip is also B1Fiddle.glows[0]; it keeps the original off/on property block.
            foreach (var renderer in old) if (renderer != dial) renderer.enabled = false;
            var pick = district.Find("B1 fiddles (generated)/Fiddle - Radio (Radio - transistor, on the sill cabinet)");
            FitColliderTop(pick, tuner.bounds.max.y + .02f);
        }

        // Keep the original pick owner and horizontal clearance. The bottle and radio aerial no longer protrude above the cases.
        static void FitColliderTop(Transform target, float worldTop)
        {
            if (!target || !target.TryGetComponent<BoxCollider>(out var box)) return;
            var top = box.bounds.center;
            top.y = worldTop;
            var center = box.center;
            var size = box.size;
            float bottom = center.y - size.y * .5f;
            size.y = Mathf.Max(.01f, target.InverseTransformPoint(top).y - bottom);
            center.y = bottom + size.y * .5f;
            box.size = size;
            box.center = center;
        }

        static void SetPrint(Transform wall, string face, string material)
        {
            var r = RendererAt(wall, face);
            var print = Resources.Load<Material>(Folder + material);
            if (r && print) r.sharedMaterial = print;
        }

        static Renderer RendererAt(Transform parent, string name)
        {
            var child = parent.Find(name);
            return child ? child.GetComponent<Renderer>() : null;
        }

        static void Hide(Transform parent, string name)
        {
            var r = RendererAt(parent, name);
            if (r) r.enabled = false;
        }

        static Renderer AddModel(Transform parent, string name, Vector3 position, Quaternion rotation, Material finish, Renderer source)
        {
            var mesh = Resources.Load<Mesh>(Folder + name);
            return mesh ? PlaceMesh(parent, mesh, position, rotation, finish, source) : null;
        }

        static Renderer PlaceMesh(Transform parent, Mesh mesh, Vector3 position, Quaternion rotation, Material finish, Renderer source)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.SetParent(parent, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = finish;
            renderer.renderingLayerMask = source.renderingLayerMask;
            return renderer;
        }
    }
}
