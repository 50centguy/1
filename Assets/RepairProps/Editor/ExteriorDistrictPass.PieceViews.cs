using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BorderRepair.RepairProps.EditorTools
{
    // Read only: a closer look at chosen kit pieces before placing them. PIECES lists them (paths under Assets/ThirdParty,
    // prefab or model, separated by ';'); each is drawn from its front (+z), its back, its side (+x) and three-quarters, to
    // pieces/<index>_<view>.png under EXTERIOR_OUT, with its size and triangles in pieces.txt. Saves no scene or asset.
    public static partial class ExteriorDistrictPass
    {
        public static void CatalogPieces()
        {
            var list = (System.Environment.GetEnvironmentVariable("PIECES") ?? "").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            var outDir = Path.Combine(OutDir, "pieces");
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.42f, .44f, .48f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.16f, .17f, .19f);
            cam.fieldOfView = 30; cam.nearClipPlane = .02f; cam.farClipPlane = 2000;
            const int px = 400;
            var rt = new RenderTexture(px, px, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tex = new Texture2D(px, px, TextureFormat.RGB24, false);
            var views = new (string name, Vector3 euler)[] { ("front", new Vector3(8, 180, 0)), ("back", new Vector3(8, 0, 0)), ("side", new Vector3(8, 270, 0)), ("three-quarter", new Vector3(20, 215, 0)) };
            for (int i = 0; i < list.Length; i++)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(KitRoot + "/" + list[i]);
                if (asset == null) { sb.Append(i.ToString("D2")).Append(" | ").Append(list[i]).Append(" | missing\n"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
                if (rs.Length == 0) { Object.DestroyImmediate(go); continue; }
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float radius = Mathf.Max(b.extents.magnitude, .05f);
                foreach (var v in views)
                {
                    // the camera looks along `dir`; "front" looks back at the piece's +z face
                    var dir = Quaternion.Euler(v.euler) * Vector3.forward;
                    cam.transform.position = b.center - dir * radius / Mathf.Sin(cam.fieldOfView * .5f * Mathf.Deg2Rad) * 1.02f;
                    cam.transform.rotation = Quaternion.LookRotation(dir);
                    cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, px, px), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, i.ToString("D2") + "_" + v.name + ".png"), tex.EncodeToPNG());
                }
                int tris = go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => (int)m.sharedMesh.GetIndexCount(0) / 3);
                var mats = rs.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name + (m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") ? "(emits " + m.GetColor("_EmissionColor").maxColorComponent.ToString("F2") + ")" : "")).Distinct();
                sb.Append(i.ToString("D2")).Append(" | ").Append(list[i]).Append(" | size ").Append(b.size.ToString("F2")).Append(" centre ").Append(b.center.ToString("F2"))
                  .Append(" | tris ").Append(tris).Append(" | ").Append(string.Join(", ", mats)).Append('\n');
                Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(OutDir, "pieces.txt"), sb.ToString());
            Debug.Log("[Exterior] pieces drawn\n" + sb);
        }
        // Read only: materials (MATS, paths under Assets/ThirdParty, ';') each on a lit quad and a sphere, at a few moments of
        // their animation (the shader clock set by hand), to mats/<index>_<t>.png under EXTERIOR_OUT.
        public static void CatalogMaterials()
        {
            var list = (System.Environment.GetEnvironmentVariable("MATS") ?? "").Split(';').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            var outDir = Path.Combine(OutDir, "mats");
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = .5f; sun.transform.rotation = Quaternion.Euler(35, -150, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.12f, .13f, .15f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.05f, .05f, .06f);
            cam.fieldOfView = 30; cam.transform.position = new Vector3(.55f, 0, -4.2f); cam.transform.LookAt(new Vector3(.55f, 0, 0));
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); quad.transform.position = new Vector3(0, 0, 0); quad.transform.localScale = new Vector3(1.6f, 1.6f, 1); quad.transform.rotation = Quaternion.Euler(0, 0, 0);
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); ball.transform.position = new Vector3(1.55f, 0, 0); ball.transform.localScale = Vector3.one * 1.1f;
            bool async = EditorSettings.asyncShaderCompilation; EditorSettings.asyncShaderCompilation = false;   // the first frame drawn, not the cyan stand-in
            const int w = 480, h = 300;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            for (int i = 0; i < list.Length; i++)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(KitRoot + "/" + list[i]);
                if (m == null) { sb.Append(i.ToString("D2")).Append(" | ").Append(list[i]).Append(" | missing\n"); continue; }
                quad.GetComponent<Renderer>().sharedMaterial = m; ball.GetComponent<Renderer>().sharedMaterial = m;
                foreach (var t in new[] { .4f, 2.3f })
                {
                    Shader.SetGlobalVector("_Time", new Vector4(t / 20, t, t * 2, t * 3));
                    Shader.SetGlobalVector("_SinTime", new Vector4(Mathf.Sin(t / 8), Mathf.Sin(t / 4), Mathf.Sin(t / 2), Mathf.Sin(t)));
                    cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, i.ToString("D2") + "_" + t.ToString("F1") + ".png"), tex.EncodeToPNG());
                }
                sb.Append(i.ToString("D2")).Append(" | ").Append(list[i]).Append(" | ").Append(m.shader.name).Append(m.shader.isSupported ? "" : " UNSUPPORTED").Append('\n');
            }
            EditorSettings.asyncShaderCompilation = async;
            File.WriteAllText(Path.Combine(OutDir, "mats.txt"), sb.ToString());
            Debug.Log("[Exterior] materials drawn\n" + sb);
        }
    }
}
