using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BorderRepair.RepairProps.EditorTools
{
    public static partial class ExteriorDistrictPass
    {
        const string MealProps = "Takeaway order (kit)";
        const string NewsProp = "Port newspaper (kit)";

        static GameObject FitCounterProp(GameObject prefab, Transform parent, Vector3 foot, float yaw, float size)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0, yaw, 0));
            var b = KitBounds(go);
            go.transform.localScale *= size / Mathf.Max(b.size.x, b.size.y, b.size.z);
            b = KitBounds(go);
            go.transform.position += foot - new Vector3(b.center.x, b.min.y, b.center.z);
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            return go;
        }

        static void DressTakeawayCounter(Transform holder)
        {
            var bar = holder.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Shop across - noodle bar");
            var group = bar.Find(MealProps);
            if (group)
            {
                ApplyTakeawayMaterials(group);
                return;
            }
            var box = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/CyberpunkLab/Art/Prefabs/PF_Food_Box_02.prefab");
            var bottle = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/CyberpunkLab/Art/Prefabs/PF_Bottle_01.prefab");
            if (!box || !bottle) return;
            var bowl = bar.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.name == "Bowl")
                .OrderBy(r => r.bounds.center.x).FirstOrDefault();
            if (!bowl) return;
            var top = bar.Find("Counter top").GetComponent<Renderer>().bounds;
            var seat = bowl.bounds.center;
            group = Group(bar, MealProps);
            FitCounterProp(box, group, new Vector3(seat.x, top.max.y, seat.z), -12, .22f);
            FitCounterProp(bottle, group, new Vector3(seat.x + .22f, top.max.y, seat.z - .06f), 18, .24f);
            bowl.enabled = false;
            ApplyTakeawayMaterials(group);
        }

        static void ApplyTakeawayMaterials(Transform group)
        {
            Apply("PF_Food_Box_02", "T_Food/TX_Food", .22f);
            Apply("PF_Bottle_01", "T_Bottles/TX_bottles", .42f);
            void Apply(string model, string textures, float smoothness)
            {
                string path = KitRoot + "/CyberpunkLab/Art/Textures/" + textures;
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_B.TGA");
                if (!albedo) throw new InvalidOperationException("Missing colour texture for " + model);
                var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetTexture("_BaseMap", albedo);
                material.SetFloat("_Smoothness", smoothness);
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_N.TGA");
                if (normal)
                {
                    material.SetTexture("_BumpMap", normal);
                    material.EnableKeyword("_NORMALMAP");
                }
                material = OwnMaterial("Noodle counter - " + model, material);
                foreach (var r in group.Find(model).GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterial = material;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }
            }
        }

        static void SeatNewspaper(Transform holder, GameObject bench)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/CyberpunkCityKit/Prefabs/Decal/Newspaper/Newspaper_2.prefab");
            if (!prefab) return;
            var fiddle = holder.GetComponentsInChildren<B1Fiddle>(true).Single(f => f.kind == B1FiddleKind.Newspaper);
            // A sibling of the bench keeps the moving newspaper out of its static batching pass.
            var existing = bench.transform.parent.Find(NewsProp);
            if (existing) return;
            var b = KitBounds(bench);
            var ray = new Ray(new Vector3(b.center.x - b.extents.x * .28f, b.max.y + .1f, b.center.z + .52f * b.extents.z), Vector3.down);
            float height = float.NegativeInfinity;
            foreach (var mf in bench.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.sharedMesh) continue;
                var probe = mf.gameObject.AddComponent<MeshCollider>();
                try
                {
                    probe.sharedMesh = mf.sharedMesh;
                    Physics.SyncTransforms();
                    if (probe.Raycast(ray, out var hit, b.size.y + .15f)) height = Mathf.Max(height, hit.point.y);
                }
                finally { Object.DestroyImmediate(probe); }
            }
            if (float.IsNegativeInfinity(height)) throw new InvalidOperationException("Newspaper has no seat beneath it");
            var paper = FitCounterProp(prefab, bench.transform.parent, new Vector3(ray.origin.x, height + .003f, ray.origin.z), -13, .33f);
            paper.name = NewsProp;
            foreach (var t in paper.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            var bounds = KitBounds(paper);
            fiddle.item = paper.transform;
            fiddle.transform.position = bounds.center;
            fiddle.GetComponent<BoxCollider>().size = bounds.size + new Vector3(.025f, .055f, .025f);
            Debug.Log("Seated newspaper at " + bounds.center);
        }

        public static void ApplyCounterAndSeatProps()
        {
            var scene = EditorSceneManager.OpenScene(PlayableDistrict);
            var holder = scene.GetRootGameObjects().Single(g => g.name == "District - moved to meet the clinic door").transform;
            DressTakeawayCounter(holder);
            var bench = holder.GetComponentsInChildren<Transform>().SingleOrDefault(t => t.name == "Bench2 (kit)" && t.parent.name == "B1 - waiting bench and cartons");
            if (bench) SeatNewspaper(holder, bench.gameObject);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("District scene save failed");
        }
    }
}

