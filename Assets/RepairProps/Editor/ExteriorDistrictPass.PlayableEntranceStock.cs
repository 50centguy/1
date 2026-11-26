using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const float WestShelfX = -.99f, WestShelfZ = 4.49f;
        const string RackPath = "TradeCounterV2/ZC_Racking", GoodsPath = "TradeCounterV2/ZC_ShelfGoods";
        const string PlankName = "Plank on blocks under the floor stock", PlankSolid = "Solid - " + PlankName;

        // Both playable scenes must already be open in Edit Mode. The caller owns saving them.
        public static void UpgradeB1EntranceStorage(Scene district, Scene clinic)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !district.isLoaded || !clinic.isLoaded ||
                district.path != PlayableDistrict || clinic.path != Berth04Playable.PlayableClinicScene)
                throw new InvalidOperationException("Open the playable District and Clinic in Edit Mode before upgrading bedroom storage.");
            var holder = district.GetRootGameObjects().Single(g => g.name == "District - moved to meet the clinic door").transform;
            var layout = clinic.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ClinicLayout>(true)).Single();
            var kit = holder.Cast<Transform>().SingleOrDefault(t => t.name.StartsWith(B1KitRoot + " -", StringComparison.Ordinal));
            ValidateZoneStock(layout.zones);
            FitEntranceStock(holder);
            if (kit != null) FitBedroomKitStock(kit);
            UseDistrictStock(layout.zones);
            Physics.SyncTransforms();
            EditorUtility.SetDirty(layout);
            EditorSceneManager.MarkSceneDirty(district);
            EditorSceneManager.MarkSceneDirty(clinic);
        }

        static void ValidateZoneStock(ClinicLayout.Pose[] poses)
        {
            if (poses == null || poses.Count(p => p.path == RackPath) != 1 || poses.Count(p => p.path == GoodsPath) != 1)
                throw new InvalidOperationException("Missing or ambiguous B1 trade rack/goods poses.");
        }

        static void UseDistrictStock(ClinicLayout.Pose[] poses)
        {
            ValidateZoneStock(poses);
            for (int i = 0; i < poses.Length; i++)
                if (poses[i].path == RackPath || poses[i].path == GoodsPath) poses[i].active = false;
        }

        static void FitBedroomKitStock(Transform kit)
        {
            var shelf = kit.Find("PF_Shelf (kit)");
            var boxes = kit.Cast<Transform>().Where(t => t.name == "PF_StorageBoxF (kit)").ToArray();
            var pileA = kit.Find("PF_Boxes3m1 (kit)");
            var pileB = kit.Find("PF_Boxes3m2 (kit)");
            if (!shelf || boxes.Length != 2 || !pileA || !pileB)
                throw new InvalidOperationException("Expected the bedroom kit shelf, both shelf boxes and both floor piles.");
            shelf.rotation = Quaternion.Euler(0, 90, 0);
            shelf.localScale *= 2f / KitBounds(shelf.gameObject).size.y;
            Set(shelf.gameObject, WestShelfX, .005f, WestShelfZ);
            for (int i = 0; i < boxes.Length; i++)
            {
                var t = boxes[i];
                t.rotation = Quaternion.Euler(0, i == 0 ? 90 : 84, 0);
                var size = KitBounds(t.gameObject).size;
                t.localScale *= (i == 0 ? .62f : .56f) / Mathf.Max(size.x, size.z);
                Set(t.gameObject, WestShelfX, .025f, WestShelfZ + (i == 0 ? -.30f : .36f));
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
            PackNightStock(shelf, pileA, WestShelfZ - .35f, 1.46f);
            PackNightStock(shelf, pileB, WestShelfZ + .34f, .95f);
            foreach (var t in new[] { shelf, pileA, pileB })
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                var b = KitBounds(t.gameObject);
                var solid = StockChild(t, "B1 stock collision");
                solid.SetPositionAndRotation(b.center, Quaternion.identity);
                var s = solid.lossyScale;
                StockBox(solid, Vector3.zero, new Vector3(b.size.x / s.x, b.size.y / s.y, b.size.z / s.z));
            }
        }

        static Transform StockChild(Transform parent, string name)
        {
            var child = parent.Find(name);
            if (!child) child = Group(parent, name);
            return child;
        }

        static void StockBox(Transform solid, Vector3 center, Vector3 size)
        {
            solid.gameObject.layer = 2;
            var box = solid.GetComponent<BoxCollider>();
            if (!box) box = solid.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        static void FitEntranceStock(Transform holder)
        {
            var zones = holder.Find(AssetsGroup + "/ClinicZonesV2");
            var rack = zones ? zones.Find(RackPath) : null;
            var goods = zones ? zones.Find(GoodsPath) : null;
            const string floorGroup = "B1 bedroom - plank and dry stock";
            var plank = holder.Find(floorGroup + "/" + PlankName);
            if (!plank) plank = holder.Find("09 Interior pass - B1 clinic/Layout - shelving, dock corner, staff gate/" + PlankName);
            var solid = holder.Find(floorGroup + "/" + PlankSolid);
            if (!solid) solid = holder.Find("B1 collision (generated)/" + PlankSolid);
            if (!rack || !goods || !plank || !solid || !solid.GetComponent<BoxCollider>())
                throw new InvalidOperationException("Missing B1 stock geometry or its independent plank collider.");
            // Use individual imported meshes even if a saved district renderer was batched.
            var prefab = Resources.Load<GameObject>(ClinicZonesV2Runtime.PrefabResource);
            var rackMesh = prefab.transform.Find(RackPath).GetComponent<MeshFilter>().sharedMesh;
            var source = prefab.transform.Find(GoodsPath).GetComponent<MeshFilter>().sharedMesh;
            var onPlank = source.vertices.Select(v => goods.TransformPoint(v))
                .Select(p => p.x < 1.65f && p.y < .60f).ToArray();
            var shelfGoods = StockMesh(source, onPlank, false);
            var floorGoods = StockMesh(source, onPlank, true);

            // Start in the original authored world frame, even on a second invocation.
            var shelfMount = StockChild(holder, "B1 partition - recessed rack");
            var floorMount = StockChild(holder, floorGroup);
            shelfMount.localScale = floorMount.localScale = Vector3.one;
            shelfMount.SetPositionAndRotation(new Vector3(0, 0, -.07f), Quaternion.identity);
            floorMount.SetPositionAndRotation(new Vector3(1.194f, 0, 1.14f), Quaternion.identity);
            plank.SetParent(floorMount, true);
            solid.SetParent(floorMount, true);

            var rackDraw = StockDraw(shelfMount, rack, rackMesh, "ZC_Racking");
            StockBox(StockChild(rackDraw, "ZC_Racking - solid"), rackMesh.bounds.center, rackMesh.bounds.size);

            // Three low cartons are disconnected triangle islands of the same FBX mesh as
            // the merchandise on the shelves. Preserve both sets of UVs, normals and materials.
            StockDraw(shelfMount, goods, shelfGoods, "ZC_ShelfGoods - rack");
            StockDraw(floorMount, goods, floorGoods, "ZC_ShelfGoods - low cartons");

            shelfMount.localScale = new Vector3(1, 1, .74f);
            floorMount.position = new Vector3(-.48f, 0, WestShelfZ);
            floorMount.localScale = new Vector3(1, 1, .86f);
        }

        static Transform StockDraw(Transform mount, Transform source, Mesh mesh, string name)
        {
            var draw = StockChild(mount, name);
            draw.SetPositionAndRotation(source.position, source.rotation);
            draw.localScale = source.lossyScale;
            var filter = draw.GetComponent<MeshFilter>();
            if (!filter) filter = draw.gameObject.AddComponent<MeshFilter>();
            var renderer = draw.GetComponent<MeshRenderer>();
            if (!renderer) renderer = draw.gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            return draw;
        }

        static Mesh StockMesh(Mesh source, bool[] onPlank, bool floor)
        {
            var mesh = Object.Instantiate(source);
            mesh.name = floor ? "B1 bedroom floor cartons" : "B1 partition shelf goods";
            var vertices = source.vertices;
            var bounds = new Bounds();
            bool hasBounds = false;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var input = source.GetTriangles(s);
                var triangles = new List<int>(input.Length);
                for (int i = 0; i < input.Length; i += 3)
                {
                    bool low = onPlank[input[i]];
                    if (low != onPlank[input[i + 1]] || low != onPlank[input[i + 2]])
                        throw new InvalidOperationException("B1 floor-stock cut crosses a triangle of " + source.name);
                    if (low != floor) continue;
                    for (int k = i; k < i + 3; k++)
                    {
                        triangles.Add(input[k]);
                        if (!hasBounds) { bounds = new Bounds(vertices[input[k]], Vector3.zero); hasBounds = true; }
                        else bounds.Encapsulate(vertices[input[k]]);
                    }
                }
                mesh.SetTriangles(triangles, s, false);
            }
            if (!hasBounds) throw new InvalidOperationException("Empty " + mesh.name);
            mesh.bounds = bounds;
            var path = Generated() + "/" + mesh.name + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!saved) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            EditorUtility.CopySerialized(mesh, saved);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(saved);
            AssetDatabase.SaveAssetIfDirty(saved);
            return saved;
        }
    }
}
