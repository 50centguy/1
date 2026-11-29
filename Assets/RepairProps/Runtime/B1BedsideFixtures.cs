using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BorderRepair.RepairProps
{
    // Art-only dressing. The chair, controls, aisle and authored cart collision belong to the existing bay.
    [AddComponentMenu("")]
    public sealed class B1BedsideFixtures : MonoBehaviour
    {
        const string Folder = "B1Bedside/";
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Object> owned = new List<Object>();
        Material vitals;
        SurgeryPatientRuntime patient;
        SurgeryProcedureRuntime procedure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHook() => SceneManager.sceneLoaded -= OnSceneLoaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => SceneManager.sceneLoaded += OnSceneLoaded;

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != Berth04Playable.DistrictScene || Berth04Playable.Current == null) return;
            var host = new GameObject("B1 bedside fixtures");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<B1BedsideFixtures>();
        }

        IEnumerator Start()
        {
            yield return new WaitUntil(() => Berth04Playable.Current == null || Berth04Playable.Current.Ready);
            if (Berth04Playable.Current == null) yield break;
            var art = SceneManager.GetSceneByPath(Berth04Playable.InteriorArtScene);
            if (!art.isLoaded) yield break;
            var bay = art.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == "Surgery bay - curtain, tile, cart");
            if (bay == null) yield break;
            var wall = bay.Find("Wall tile to 1.8 m");
            var cart = bay.Find("Instrument cart");
            var shelf = cart.GetComponentsInChildren<Renderer>().Where(r => r.name == "Shelf")
                .OrderByDescending(r => r.bounds.center.y).First().bounds;
            var back = wall.Find("Tile - back wall").GetComponent<Renderer>().bounds;
            var side = wall.Find("Tile - right wall").GetComponent<Renderer>().bounds;
            var partition = wall.Find("Tile - partition").GetComponent<Renderer>().bounds;
            var table = SurgeryTableV2Runtime.Current;
            if (table == null || table.Table == null) yield break;

            var cartPos = new Vector3(shelf.center.x, back.min.y, shelf.center.z);
            if (Place("01-instrument-cart", cartPos, Vector3.left, new Vector3(1.09f,1.015f,.865f)))
                Hide(cart);

            // Both wall fixtures mount by their back plates, clear of the retained leased forearm on its hook.
            float railZ = side.center.z + .68f;
            Place("04-bedhead-rail", new Vector3(side.min.x-.055f, back.min.y+1.02f, railZ),
                Vector3.left, new Vector3(1.41f,1.20f,.65f));
            Place("02-medicine-cabinet", new Vector3(side.min.x-.091f, back.min.y+1.37f, railZ),
                Vector3.left, new Vector3(.77f,.77f,.38f));

            var headParts = table.Table.GetComponentsInChildren<Renderer>(true);
            var legacy = headParts.FirstOrDefault(r => r.name == "BST_Monitor_Screen");
            if (legacy != null)
            {
                var old = legacy.bounds.center;
                // Keep the screen centre at the old diagnostic readout, with its arm reaching the wall.
                var foot = old + new Vector3(0,-.38086f*.45f,.21509f*.38f);
                if (Place("03-bedside-monitor", foot, Vector3.back, new Vector3(.45f,.45f,.38f)))
                {
                    var mount = foot + new Vector3(-.4304f*.45f,.2954f*.45f,.2336f*.38f);
                    var socket = new Vector3(mount.x,mount.y,back.min.z-.012f);
                    var steel = MakeMaterial(null,"Universal Render Pipeline/Lit",.48f);
                    steel.SetColor("_BaseColor",new Color(.26f,.29f,.28f));
                    steel.SetFloat("_Metallic",.62f);
                    MountBlock("Rear wall plate",socket,new Vector3(.094f,.156f,.024f),steel);
                    MountBlock("Monitor extension arm",(mount+socket)*.5f,
                        new Vector3(.044f,.052f,Mathf.Abs(socket.z-mount.z)),steel);
                    foreach (var r in headParts.Where(r => r.name == "BST_Monitor" || r.name == "BST_Monitor_Screen")) Hide(r);
                    var duplicate = gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                        .FirstOrDefault(t => t.name == "Biomonitor - surgery bay wall");
                    if (duplicate != null) Hide(duplicate);
                }
            }
            DressWall(back, Vector3.back, back.size.x);
            DressWall(side, Vector3.left, side.size.z);
            DressWall(partition, Vector3.right, partition.size.z);
            var folds = bay.Find("Curtain - drawn back/Curtain folds").GetComponent<Renderer>();
            DressCurtain(folds);
            var floorMark = MakeMaterial("FloorMarks", "Universal Render Pipeline/Lit", .19f);
            Transparent(floorMark);
            Panel("Worn floor marks", cartPos+new Vector3(.32f,.004f,.40f),Quaternion.Euler(90,0,0),
                new Vector2(.76f,.56f), Vector2.one, floorMark);
            var light = new GameObject("Cabinet task light");
            light.transform.SetParent(transform);
            light.transform.position = new Vector3(side.min.x-.62f,1.43f,railZ+.32f);
            var source = light.AddComponent<Light>();
            source.type = LightType.Point;
            source.color = new Color(1f,.83f,.64f);
            source.range = 2.55f;
            source.intensity = .54f;
            patient = SurgeryPatientRuntime.Current;
            procedure = SurgeryProcedureRuntime.Current;
            if (patient != null) patient.PhaseChanged += PhaseChanged;
            if (procedure != null) procedure.Changed += UpdateVitals;
            UpdateVitals();
        }

        bool Place(string id, Vector3 origin, Vector3 facing, Vector3 scale)
        {
            var prefab = Resources.Load<GameObject>(Folder + id);
            if (prefab == null) { Debug.LogError("Missing bedside fixture " + id,this); return false; }
            var frame = new GameObject(id).transform;
            frame.SetParent(transform);
            var model = Instantiate(prefab,frame);
            var marks = model.GetComponentsInChildren<Transform>(true);
            Transform Mark(string label) => marks.First(t => t.name == label);
            var zero = Mark("Ref_Origin");
            var front = Mark("Ref_Front").position-zero.position;
            var up = Mark("Ref_Up").position-zero.position;
            model.transform.rotation = Quaternion.LookRotation(Vector3.back) * Quaternion.Inverse(Quaternion.LookRotation(front,up)) * model.transform.rotation;
            model.transform.localScale /= up.magnitude;
            model.transform.position += frame.position-zero.position;
            frame.position = origin;
            frame.rotation = Quaternion.LookRotation(-facing,Vector3.up);
            frame.localScale = scale;
            var body = MakeMaterial(id+"-albedo", "Universal Render Pipeline/Lit", .37f);
            body.SetFloat("_Metallic",.13f);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "VitalsPane")
                {
                    vitals = MakeMaterial("MonitorEmpty","Universal Render Pipeline/Unlit",0f);
                    r.sharedMaterial = vitals;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
                else if (r.name == "DoorGlass")
                {
                    var glass = MakeMaterial(null,"Universal Render Pipeline/Lit",.93f);
                    glass.SetColor("_BaseColor",new Color(.63f,.82f,.80f,.105f));
                    Transparent(glass);
                    r.sharedMaterial = glass;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
                else r.sharedMaterial = body;
            }
            return true;
        }

        Material MakeMaterial(string texture, string shader, float smoothness)
        {
            var mat = new Material(Shader.Find(shader));
            owned.Add(mat);
            if (texture != null) mat.mainTexture = Resources.Load<Texture2D>(Folder+texture);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",smoothness);
            return mat;
        }

        static void Transparent(Material mat)
        {
            mat.SetOverrideTag("RenderType","Transparent");
            mat.SetFloat("_Surface",1);
            mat.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite",0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        void DressWall(Bounds bounds, Vector3 normal, float width)
        {
            float offset = normal.x != 0 ? bounds.extents.x : bounds.extents.z;
            Vector3 face = bounds.center + normal*(offset+.002f);
            float split = 1.12f;
            var rotation = Quaternion.LookRotation(-normal);
            void Finish(string name, float bottom, float top, float repeat, float smoothness)
            {
                var size = new Vector2(width,top-bottom);
                Vector3 center = new Vector3(face.x,bounds.min.y+(bottom+top)*.5f,face.z);
                Panel(name,center,rotation,size,size/repeat,MakeMaterial(name,"Universal Render Pipeline/Lit",smoothness));
            }
            Finish("teal-tile",0,split,1.04f,.48f);
            Finish("painted-plaster",split,bounds.size.y,1.38f,.15f);
        }

        void DressCurtain(Renderer original)
        {
            // Use the installed pleats and their UVs. The texture includes the woven hem and tie.
            var mr = original as MeshRenderer;
            if (mr == null) return;
            var cloth = new GameObject("Tied theatre curtain");
            cloth.transform.SetParent(original.transform,false);
            owned.Add(cloth);
            var mesh = original.GetComponent<MeshFilter>().sharedMesh;
            cloth.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = MakeMaterial("CurtainWeave","Universal Render Pipeline/Lit",.12f);
            material.SetFloat("_Cull",0);
            cloth.AddComponent<MeshRenderer>().sharedMaterial = material;
            Hide(original);
        }

        void MountBlock(string name, Vector3 center, Vector3 size, Material mat)
        {
            var block = new GameObject(name);
            block.transform.SetParent(transform);
            block.transform.position = center;
            block.transform.localScale = size;
            block.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            block.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        void Panel(string name, Vector3 center, Quaternion facing, Vector2 size, Vector2 repeat, Material mat)
        {
            var panel = new GameObject(name);
            panel.transform.SetParent(transform);
            panel.transform.SetPositionAndRotation(center,facing);
            panel.transform.localScale = new Vector3(size.x,size.y,1);
            var mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            panel.AddComponent<MeshFilter>().sharedMesh = mesh;
            mat.mainTextureScale = repeat;
            var renderer = panel.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void Hide(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) Hide(r);
        }

        void Hide(Renderer renderer)
        {
            if (renderer.forceRenderingOff) return;
            renderer.forceRenderingOff = true;
            hidden.Add(renderer);
        }

        void PhaseChanged(SurgeryPatientRuntime.Phase phase) => UpdateVitals();

        void UpdateVitals()
        {
            if (vitals == null) return;
            var phase = patient != null ? patient.PhaseNow : SurgeryPatientRuntime.Phase.Idle;
            bool onBed = phase >= SurgeryPatientRuntime.Phase.LieBack && phase <= SurgeryPatientRuntime.Phase.SitUp;
            string texture = "MonitorLinked";
            if (!onBed) texture = "MonitorEmpty";
            else if (procedure != null && procedure.Did("swap.grip")) texture = "MonitorTested";
            else if (procedure != null && procedure.Did("swap.disconnect") && !procedure.Did("swap.connect")) texture = "MonitorOpen";
            if (vitals.mainTexture == null || vitals.mainTexture.name != texture)
                vitals.mainTexture = Resources.Load<Texture2D>(Folder+texture);
        }

        void OnDestroy()
        {
            if (patient != null) patient.PhaseChanged -= PhaseChanged;
            if (procedure != null) procedure.Changed -= UpdateVitals;
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            foreach (var asset in owned) if (asset != null) Destroy(asset);
        }
    }
}

